using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using PharmaFlow.Wpf.Messages;
using PharmaFlow.Wpf.Models;
using PharmaFlow.Wpf.Services;
using PharmaFlow.Wpf.Services.Printing;

namespace PharmaFlow.Wpf.ViewModels
{
    public class CartItemViewModel : ObservableObject
    {
        public Guid ProductId { get; set; }
        public string ProductName { get; set; } = string.Empty;
        public Guid BatchId { get; set; }
        public string BatchNumber { get; set; } = string.Empty;
        public DateTime ExpiryDate { get; set; }
        public int Quantity { get; set; }
        public decimal UnitSalePrice { get; set; }
        public decimal Subtotal => Quantity * UnitSalePrice;

        /// <summary>Call after mutating Quantity to refresh Subtotal in the UI.</summary>
        public void NotifySubtotalChanged() => OnPropertyChanged(nameof(Subtotal));
    }

    public partial class SaleViewModel : ViewModelBase,
        IRecipient<ScanReceivedMessage>
    {
        private readonly InventoryService _inventory;
        private readonly SalesService _sales;
        private readonly WebSocketServerService _wsServer;
        private readonly IReceiptRendererFactory _receiptFactory;
        private readonly SettingsService _settings;
        private readonly IDialogService _dialogs;

        /// <summary>
        /// Rule 3: Only process scan messages when this ViewModel is the active screen.
        /// MainViewModel sets this via IsActive = true/false on navigation.
        /// </summary>
        public bool IsActive { get; set; }

        [ObservableProperty] private string _scanInput = string.Empty;
        [ObservableProperty] private string _statusMessage = string.Empty;
        [ObservableProperty] private bool _hasStatusMessage;
        [ObservableProperty] private bool _isStatusError;

        // Current item being added
        [ObservableProperty] private Product? _currentProduct;
        [ObservableProperty] private Batch? _selectedBatch;
        [ObservableProperty] private int _quantity = 1;
        [ObservableProperty] private decimal _unitPrice;
        [ObservableProperty] private List<Batch> _availableBatches = new();
        [ObservableProperty] private bool _showFifoAlert;
        [ObservableProperty] private string _fifoAlertMessage = string.Empty;

        // Cart
        public ObservableCollection<CartItemViewModel> CartItems { get; } = new();
        [ObservableProperty] private decimal _cartTotal;

        // Checkout
        [ObservableProperty] private PaymentMethod _paymentMethod = PaymentMethod.Cash;
        [ObservableProperty] private decimal _amountPaid;
        [ObservableProperty] private decimal _changeGiven;
        [ObservableProperty] private string? _customerSearch;
        [ObservableProperty] private Customer? _selectedCustomer;
        [ObservableProperty] private ObservableCollection<Customer> _customerResults = new();

        // Last completed sale (for receipt printing)
        public Sale? LastCompletedSale { get; private set; }
        public ReceiptData? LastReceiptData { get; private set; }

        public SaleViewModel(
            InventoryService inventory,
            SalesService sales,
            WebSocketServerService wsServer,
            IReceiptRendererFactory receiptFactory,
            SettingsService settings,
            IDialogService dialogs)
        {
            _inventory = inventory;
            _sales = sales;
            _wsServer = wsServer;
            _receiptFactory = receiptFactory;
            _settings = settings;
            _dialogs = dialogs;

            // Rule 3: Subscribe via WeakReferenceMessenger instead of raw event
            WeakReferenceMessenger.Default.Register(this);

            CartItems.CollectionChanged += (_, _) => RecalculateTotal();
        }

        /// <summary>IRecipient implementation — called by Messenger on scan from phone.</summary>
        public void Receive(ScanReceivedMessage message)
        {
            if (!IsActive) return;  // Only handle if Sale screen is active
            Application.Current.Dispatcher.InvokeAsync(() => ProcessScanAsync(message.RawGs1));
        }

        // ────────────────────────────── SCAN HANDLING ──────────────────────────────

        [RelayCommand]
        public async Task ProcessScanAsync(string rawInput)
        {
            if (string.IsNullOrWhiteSpace(rawInput)) return;

            var parsed = GS1Parser.ParseGS1(rawInput.Trim());
            bool hasUsableIdentity = !string.IsNullOrWhiteSpace(parsed.GTIN)
                || !string.IsNullOrWhiteSpace(parsed.ProductName);
            if (parsed.HasFatalErrors || !hasUsableIdentity)
            {
                var error = parsed.Diagnostics.FirstOrDefault(d => d.Severity == GS1DiagnosticSeverity.Error);
                ShowStatus(error?.Message ?? "The scan is not a valid GS1 message.", isError: true);
                _wsServer.SendInvalidScan(error?.Message ?? "The scan is not a valid GS1 message.");
                return;
            }
            Product? product = null;

            if (parsed.GTIN != null)
                product = await _inventory.GetProductByGTINAsync(parsed.GTIN);

            if (product == null)
            {
                var created = await _dialogs.ShowNewProductDialogAsync(parsed);
                if (created == null)
                {
                    ShowStatus($"Product not found for scan: {rawInput}. Registration cancelled.", isError: true);
                    _wsServer.SendAck("UNKNOWN");
                    return;
                }
                product = created;
            }

            // Check total stock — Business Rule 3
            int totalStock = await _inventory.GetTotalStockAsync(product.ProductId);
            if (totalStock == 0)
            {
                ShowStatus($"❌ OUT OF STOCK: {product.Name}", isError: true);
                return;
            }

            CurrentProduct = product;
            var discount = await _settings.GetDecimalAsync(SettingKeys.GlobalDiscountPercent, 0);
            var unitPrice = product.MRP ?? product.SalePrice;
            if (product.Unit.Equals("Strip", StringComparison.OrdinalIgnoreCase)
                && product.StripsPerBox is > 0)
                unitPrice /= product.StripsPerBox.Value;
            else if ((product.Unit.Equals("Tablet", StringComparison.OrdinalIgnoreCase)
                      || product.Unit.Equals("Capsule", StringComparison.OrdinalIgnoreCase))
                     && product.StripsPerBox is > 0 && product.UnitsPerStrip is > 0)
                unitPrice /= product.StripsPerBox.Value * product.UnitsPerStrip.Value;

            // Price path: Product.MRP is the box price; the selected sale unit converts it
            // to box, strip, or tablet price before the global discount is applied.
            UnitPrice = Math.Round(unitPrice * (1 - discount / 100), 2);

            // FIFO batch selection
            var fifoBatches = await _inventory.GetFifoBatchesAsync(product.ProductId);
            AvailableBatches = fifoBatches;

            if (fifoBatches.Count == 0)
            {
                ShowStatus($"No valid stock available for {product.Name}", isError: true);
                return;
            }

            var recommended = parsed.BatchNumber != null
                ? fifoBatches.FirstOrDefault(batch => string.Equals(
                    batch.BatchNumber, parsed.BatchNumber, StringComparison.OrdinalIgnoreCase))
                    ?? fifoBatches[0]
                : fifoBatches[0];

            // Check if there's a newer batch being requested but older stock exists
            if (parsed.BatchNumber != null && parsed.BatchNumber != recommended.BatchNumber)
            {
                var scannedBatch = fifoBatches.FirstOrDefault(b => b.BatchNumber == parsed.BatchNumber);
                if (scannedBatch != null && scannedBatch.ExpiryDate > recommended.ExpiryDate)
                {
                    TriggerFifoAlert(product.Name, recommended, scannedBatch);
                }
            }

            SelectedBatch = recommended;
            Quantity = parsed.Quantity is > 0 ? parsed.Quantity.Value : 1;

            // Send ACK to phone with product name
            _wsServer.SendAck(product.Name);
            ShowStatus($"{product.Name} - Batch: {recommended.BatchNumber} | Stock: {recommended.QuantityInStock}", isError: false);
        }

        private void TriggerFifoAlert(string productName, Batch older, Batch newer)
        {
            FifoAlertMessage = $"OLDER BATCH ALERT: You have {older.QuantityInStock} units of {productName} " +
                $"in Batch {older.BatchNumber} expiring on {older.ExpiryDate:dd-MMM-yyyy}. " +
                $"Please use that batch first.";
            ShowFifoAlert = true;
        }

        [RelayCommand]
        public void DismissFifoAlert() => ShowFifoAlert = false;

        [RelayCommand]
        public void UseOlderBatch()
        {
            if (AvailableBatches.Count > 0)
                SelectedBatch = AvailableBatches[0];
            ShowFifoAlert = false;
        }

        // ────────────────────────────── CART ──────────────────────────────

        [RelayCommand]
        public void AddToCart()
        {
            if (CurrentProduct == null || SelectedBatch == null || Quantity <= 0) return;

            if (Quantity > SelectedBatch.QuantityInStock)
            {
                ShowStatus($"❌ Quantity {Quantity} exceeds available stock {SelectedBatch.QuantityInStock}", isError: true);
                return;
            }

            // Check if same batch already in cart
            var existing = CartItems.FirstOrDefault(c => c.BatchId == SelectedBatch.BatchId);
            if (existing != null)
            {
                if (existing.Quantity + Quantity > SelectedBatch.QuantityInStock)
                {
                    ShowStatus($"❌ Total quantity would exceed stock", isError: true);
                    return;
                }
                existing.Quantity += Quantity;
                existing.NotifySubtotalChanged();
            }
            else
            {
                CartItems.Add(new CartItemViewModel
                {
                    ProductId = CurrentProduct.ProductId,
                    ProductName = CurrentProduct.Name,
                    BatchId = SelectedBatch.BatchId,
                    BatchNumber = SelectedBatch.BatchNumber,
                    ExpiryDate = SelectedBatch.ExpiryDate,
                    Quantity = Quantity,
                    UnitSalePrice = UnitPrice
                });
            }

            RecalculateTotal();
            ClearCurrentItem();
            ScanInput = string.Empty;
            ShowStatus($"Added to cart. Total: {CartItems.Count} item(s)", isError: false);
        }

        [RelayCommand]
        public void RemoveCartItem(CartItemViewModel item)
        {
            CartItems.Remove(item);
            RecalculateTotal();
        }

        private void RecalculateTotal()
        {
            CartTotal = CartItems.Sum(c => c.Subtotal);
            if (PaymentMethod == PaymentMethod.Cash && AmountPaid > 0)
                ChangeGiven = Math.Max(0, AmountPaid - CartTotal);
        }

        partial void OnAmountPaidChanged(decimal value)
        {
            if (PaymentMethod == PaymentMethod.Cash)
                ChangeGiven = Math.Max(0, value - CartTotal);
        }

        // ────────────────────────────── CUSTOMER SEARCH ──────────────────────────────

        [RelayCommand]
        public async Task SearchCustomersAsync()
        {
            if (string.IsNullOrWhiteSpace(CustomerSearch)) return;
            var results = await _sales.GetCustomersAsync(CustomerSearch);
            CustomerResults.Clear();
            foreach (var c in results) CustomerResults.Add(c);
        }

        [RelayCommand]
        public async Task AddNewCustomerAsync()
        {
            var created = await _dialogs.ShowNewCustomerDialogAsync(CustomerSearch);
            if (created == null) return;

            CustomerResults.Clear();
            CustomerResults.Add(created);
            SelectedCustomer = created;
            ShowStatus($"Customer '{created.Name}' added.", isError: false);
        }

        // ────────────────────────────── CHECKOUT ──────────────────────────────

        [RelayCommand]
        public async Task CompleteSaleAsync()
        {
            if (CartItems.Count == 0)
            {
                ShowStatus("Cart is empty!", isError: true);
                return;
            }

            if (PaymentMethod == PaymentMethod.Cash && AmountPaid < CartTotal)
            {
                ShowStatus($"❌ Amount paid (Rs.{AmountPaid:F0}) is less than total (Rs.{CartTotal:F0})", isError: true);
                return;
            }

            if (PaymentMethod == PaymentMethod.Credit && SelectedCustomer == null)
            {
                ShowStatus("Please select a customer for Credit/Udhaar sales.", isError: true);
                return;
            }

            SetBusy("Processing sale...");
            try
            {
                var cartItemsList = CartItems.Select(c => new CartItem(
                    c.ProductId, c.ProductName, c.BatchId, c.BatchNumber,
                    c.ExpiryDate, c.Quantity, c.UnitSalePrice, c.Subtotal)).ToList();

                var sale = await _sales.CompleteSaleAsync(
                    cartItemsList,
                    PaymentMethod,
                    AmountPaid,
                    SelectedCustomer?.CustomerId,
                    SelectedCustomer?.Name);

                LastCompletedSale = sale;
                LastReceiptData = await BuildReceiptDataAsync(sale, cartItemsList);
                await PrintReceiptAsync(LastReceiptData);

                CartItems.Clear();
                RecalculateTotal();
                ClearCurrentItem();
                AmountPaid = 0;
                SelectedCustomer = null;
                ShowStatus("Sale completed! Receipt ready.", isError: false);
            }
            catch (Exception ex)
            {
                ShowStatus($"❌ Sale failed: {ex.Message}", isError: true);
            }
            finally
            {
                SetIdle();
            }
        }

        [RelayCommand]
        public async Task PrintLastReceiptAsync()
        {
            if (LastReceiptData == null)
            {
                ShowStatus("No receipt available to print.", isError: true);
                return;
            }

            var printed = await PrintReceiptAsync(LastReceiptData);
            ShowStatus(printed ? "Receipt sent to printer." : "Print cancelled or failed.", isError: !printed);
        }

        private async Task<bool> PrintReceiptAsync(ReceiptData data)
        {
            var printerName = await _settings.GetAsync(SettingKeys.SelectedPrinter);
            var renderer = _receiptFactory.GetRenderer(printerName);
            return await renderer.PrintAsync(data);
        }

        private async Task<ReceiptData> BuildReceiptDataAsync(Sale sale, List<CartItem> cartItems)
        {
            decimal? outstanding = null;
            if (sale.PaymentMethod == PaymentMethod.Credit && sale.CustomerId.HasValue)
                outstanding = await _sales.GetComputedOutstandingAsync(sale.CustomerId.Value);

            return new ReceiptData
            {
                StoreName = await _settings.GetAsync(SettingKeys.StoreName, "PharmaFlow"),
                StoreAddress = await _settings.GetAsync(SettingKeys.StoreAddress),
                StorePhone = await _settings.GetAsync(SettingKeys.StorePhone),
                SaleDate = sale.SaleDate.ToLocalTime(),
                SaleId = sale.SaleId,
                PaymentMethod = sale.PaymentMethod.ToString(),
                IsCredit = sale.PaymentMethod == PaymentMethod.Credit,
                TotalAmount = sale.TotalAmount,
                AmountPaid = sale.AmountPaid,
                Change = sale.ChangeGiven,
                CustomerName = sale.CustomerName,
                CustomerOutstanding = outstanding,
                Items = cartItems.Select(c => new ReceiptLineItem
                {
                    ProductName = c.ProductName,
                    BatchNumber = c.BatchNumber,
                    ExpiryDate = c.ExpiryDate,
                    Quantity = c.Quantity,
                    UnitPrice = c.UnitSalePrice,
                    Subtotal = c.Subtotal
                }).ToList()
            };
        }

        [RelayCommand]
        public void ClearCart()
        {
            CartItems.Clear();
            RecalculateTotal();
            ClearCurrentItem();
        }

        private void ClearCurrentItem()
        {
            CurrentProduct = null;
            SelectedBatch = null;
            Quantity = 1;
            UnitPrice = 0;
            AvailableBatches = new();
            ShowFifoAlert = false;
        }

        private void ShowStatus(string message, bool isError)
        {
            StatusMessage = message;
            IsStatusError = isError;
            HasStatusMessage = true;
        }
    }
}

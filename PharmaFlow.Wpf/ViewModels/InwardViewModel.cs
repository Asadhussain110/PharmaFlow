using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using PharmaFlow.Wpf.Messages;
using PharmaFlow.Wpf.Models;
using PharmaFlow.Wpf.Services;

namespace PharmaFlow.Wpf.ViewModels
{
    public partial class InwardViewModel : ViewModelBase,
        IRecipient<ScanReceivedMessage>
    {
        private readonly InventoryService _inventory;
        private readonly IDialogService _dialogs;
        private readonly WebSocketServerService _wsServer;

        /// <summary>Rule 3: only process scans when Inward screen is active.</summary>
        public bool IsActive { get; set; }

        [ObservableProperty] private string _scanInput = string.Empty;
        [ObservableProperty] private string _statusMessage = string.Empty;
        [ObservableProperty] private bool _hasStatus;
        [ObservableProperty] private bool _isError;

        // Form fields
        [ObservableProperty] private Product? _currentProduct;
        [ObservableProperty] private Guid _productId;
        [ObservableProperty] private string _productName = string.Empty;
        [ObservableProperty] private string _batchNumber = string.Empty;
        [ObservableProperty] private string? _rawGs1;
        [ObservableProperty] private DateTime? _manufactureDate;
        [ObservableProperty] private DateTime? _expiryDate;
        [ObservableProperty] private string? _serialNumber;
        [ObservableProperty] private decimal _purchasePrice;
        [ObservableProperty] private int _quantityReceived;
        [ObservableProperty] private string? _notes;

        // FIFO inward alert
        [ObservableProperty] private bool _showFifoWarning;
        [ObservableProperty] private string _fifoWarningMessage = string.Empty;

        // Result
        [ObservableProperty] private bool _showSuccess;
        [ObservableProperty] private string _successMessage = string.Empty;

        public InwardViewModel(
            InventoryService inventory,
            IDialogService dialogs,
            WebSocketServerService wsServer)
        {
            _inventory = inventory;
            _dialogs = dialogs;
            _wsServer = wsServer;
            WeakReferenceMessenger.Default.Register(this);
        }

        public void Receive(ScanReceivedMessage message)
        {
            System.Diagnostics.Debug.WriteLine($"[Inward] Receive() called. IsActive={IsActive}, gs1='{message.RawGs1}'");
            if (!IsActive) return;
            Application.Current.Dispatcher.InvokeAsync(() => ProcessScanAsync(message.RawGs1));
        }

        [RelayCommand]
        public async Task ProcessScanAsync(string rawInput)
        {
            System.Diagnostics.Debug.WriteLine($"[Inward] ProcessScanAsync: '{rawInput}'");
            if (string.IsNullOrWhiteSpace(rawInput)) return;

            var parsed = GS1Parser.ParseGS1(rawInput.Trim());
            System.Diagnostics.Debug.WriteLine($"[Inward] Parsed: GTIN={parsed.GTIN}, Batch={parsed.BatchNumber}, Expiry={parsed.ExpiryDate}, MfgDate={parsed.ManufactureDate}, Serial={parsed.SerialNumber}, Product={parsed.ProductName}, Strength={parsed.Strength}, Form={parsed.DosageForm}, Release={parsed.ReleaseProfile}, Pack={parsed.PackLayout}, Qty={parsed.Quantity}, MRP={parsed.MRP}, Confidence={parsed.DescriptorConfidence}");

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
                    ShowStatus("Product not found. Registration cancelled.", isError: true);
                    _wsServer.SendAck("UNKNOWN");
                    return;
                }
                product = created;
            }

            CurrentProduct = product;
            ProductId = product.ProductId;
            ProductName = product.Name;

            BatchNumber = parsed.BatchNumber ?? string.Empty;
            RawGs1 = parsed.RawInput;
            ManufactureDate = parsed.ManufactureDate;
            ExpiryDate = parsed.ExpiryDate ?? parsed.BestBeforeDate;
            SerialNumber = parsed.SerialNumber;
            QuantityReceived = parsed.Quantity ?? 0;
            if (parsed.MRP.HasValue)
                PurchasePrice = parsed.MRP.Value;

            // Check FIFO warning: if existing stock has same or older expiry
            var existingBatches = await _inventory.GetBatchesForProductAsync(product.ProductId);
            foreach (var existing in existingBatches)
            {
                if (ExpiryDate.HasValue && existing.QuantityInStock > 0 && existing.ExpiryDate <= ExpiryDate.Value
                    && existing.BatchNumber != BatchNumber)
                {
                    FifoWarningMessage = $"Existing stock of {product.Name} expires on {existing.ExpiryDate:dd-MMM-yyyy}. " +
                        $"New batch will be stored separately. FIFO rules apply on dispensing.";
                    ShowFifoWarning = true;
                    break;
                }
            }

            // Send ACK to phone with product name
            _wsServer.SendAck(product.Name);
            ShowStatus($"Scanned: {product.Name}", isError: false);
        }

        [RelayCommand]
        public async Task ConfirmInwardAsync()
        {
            if (ProductId == Guid.Empty)
            {
                ShowStatus("Please scan a product first.", isError: true);
                return;
            }
            if (string.IsNullOrWhiteSpace(BatchNumber))
            {
                ShowStatus("Batch number is required.", isError: true);
                return;
            }
            if (!ExpiryDate.HasValue)
            {
                ShowStatus("Expiry date is required; the scan did not provide AI 17.", isError: true);
                return;
            }
            if (QuantityReceived <= 0)
            {
                ShowStatus("Quantity must be greater than 0.", isError: true);
                return;
            }
            if (PurchasePrice <= 0)
            {
                ShowStatus("Purchase price must be greater than 0.", isError: true);
                return;
            }
            if (ExpiryDate.Value.Date <= DateTime.Today)
            {
                ShowStatus("Expiry date must be later than today.", isError: true);
                return;
            }
            if (ExpiryDate.Value.Date <= DateTime.Today.AddDays(90)
                && !await _dialogs.ShowExpiryWarningAsync(ExpiryDate.Value.Date))
            {
                ShowStatus("Inward cancelled.", isError: false);
                return;
            }

            SetBusy("Saving stock...");
            try
            {
                var (batch, isNew) = await _inventory.ProcessInwardAsync(
                    ProductId, BatchNumber, ManufactureDate, ExpiryDate.Value, PurchasePrice, QuantityReceived,
                    Notes, RawGs1, SerialNumber);

                SuccessMessage = isNew
                    ? $"New batch created: {batch.BatchNumber} | Qty: {QuantityReceived}"
                    : $"Stock updated: {batch.BatchNumber} | New Total: {batch.QuantityInStock}";
                ShowSuccess = true;
                ClearForm();
            }
            catch (Exception ex)
            {
                ShowStatus($"Error: {ex.Message}", isError: true);
            }
            finally
            {
                SetIdle();
            }
        }

        [RelayCommand]
        public void DismissFifoWarning() => ShowFifoWarning = false;

        [RelayCommand]
        public void ClearForm()
        {
            ScanInput = string.Empty;
            CurrentProduct = null;
            ProductId = Guid.Empty;
            ProductName = string.Empty;
            BatchNumber = string.Empty;
            RawGs1 = null;
            ManufactureDate = null;
            ExpiryDate = null;
            SerialNumber = null;
            PurchasePrice = 0;
            QuantityReceived = 0;
            Notes = null;
            ShowFifoWarning = false;
            ShowSuccess = false;
        }

        private void ShowStatus(string msg, bool isError)
        {
            StatusMessage = msg;
            IsError = isError;
            HasStatus = true;
        }
    }
}

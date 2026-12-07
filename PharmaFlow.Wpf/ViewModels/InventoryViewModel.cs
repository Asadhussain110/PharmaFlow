using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PharmaFlow.Wpf.Models;
using PharmaFlow.Wpf.Services;

namespace PharmaFlow.Wpf.ViewModels
{
    public class ProductInventoryRow : ObservableObject
    {
        public Product Product { get; set; } = null!;
        public int TotalStock { get; set; }
        public DateTime? NearestExpiry { get; set; }
        public string NearestExpiryStr => NearestExpiry?.ToString("dd-MMM-yyyy") ?? "—";
        public bool IsLowStock { get; set; }
        public bool HasExpiredBatch { get; set; }
        public string StockStatus => IsLowStock ? "Low" : "OK";
    }

    public partial class InventoryViewModel : ViewModelBase
    {
        private readonly InventoryService _inventory;
        private readonly ICurrentUserSession _session;

        [ObservableProperty] private string _searchQuery = string.Empty;
        [ObservableProperty] private ObservableCollection<ProductInventoryRow> _products = new();
        [ObservableProperty] private ProductInventoryRow? _selectedProduct;
        [ObservableProperty] private ObservableCollection<Batch> _selectedProductBatches = new();
        [ObservableProperty] private ObservableCollection<Batch> _quarantinedBatches = new();

        // Write-off flow (Admin only — Feedback #8)
        [ObservableProperty] private Batch? _selectedBatchForWriteOff;
        [ObservableProperty] private string _writeOffReason = string.Empty;
        [ObservableProperty] private bool _showWriteOffPanel;
        [ObservableProperty] private string _writeOffStatusMessage = string.Empty;
        [ObservableProperty] private bool _hasWriteOffStatus;
        [ObservableProperty] private bool _isWriteOffError;

        partial void OnSelectedBatchForWriteOffChanged(Batch? value)
        {
            WriteOffReason = string.Empty;
            HasWriteOffStatus = false;
            // Only show panel for active batches with stock remaining
            ShowWriteOffPanel = value != null && value.IsActive && value.QuantityInStock > 0;
        }

        public InventoryViewModel(InventoryService inventory, ICurrentUserSession session)
        {
            _inventory = inventory;
            _session = session;
        }

        [RelayCommand]
        public async Task LoadAsync()
        {
            SetBusy("Loading inventory...");
            try
            {
                var allProducts = await _inventory.GetAllProductsAsync();
                Products.Clear();
                foreach (var p in allProducts)
                {
                    int stock = await _inventory.GetTotalStockAsync(p.ProductId);
                    var expiry = await _inventory.GetNearestExpiryAsync(p.ProductId);
                    Products.Add(new ProductInventoryRow
                    {
                        Product = p,
                        TotalStock = stock,
                        NearestExpiry = expiry,
                        IsLowStock = stock < p.ReorderLevel,
                        HasExpiredBatch = expiry.HasValue && expiry.Value < DateTime.Today
                    });
                }
                QuarantinedBatches.Clear();
                foreach (var batch in await _inventory.GetQuarantinedBatchesAsync())
                    QuarantinedBatches.Add(batch);
            }
            finally
            {
                SetIdle();
            }
        }

        [RelayCommand]
        public async Task SearchAsync()
        {
            SetBusy("Searching...");
            try
            {
                var results = await _inventory.SearchProductsAsync(SearchQuery);
                Products.Clear();
                foreach (var p in results)
                {
                    int stock = await _inventory.GetTotalStockAsync(p.ProductId);
                    var expiry = await _inventory.GetNearestExpiryAsync(p.ProductId);
                    Products.Add(new ProductInventoryRow
                    {
                        Product = p,
                        TotalStock = stock,
                        NearestExpiry = expiry,
                        IsLowStock = stock < p.ReorderLevel
                    });
                }
            }
            finally
            {
                SetIdle();
            }
        }

        [RelayCommand]
        public async Task SelectProductAsync(ProductInventoryRow row)
        {
            SelectedProduct = row;
            var batches = await _inventory.GetBatchesForProductAsync(row.Product.ProductId, activeOnly: false);
            SelectedProductBatches.Clear();
            foreach (var b in batches)
                SelectedProductBatches.Add(b);
        }

        partial void OnSearchQueryChanged(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
                _ = LoadAsync();
        }

        // ── Batch Write-Off (Admin only — Feedback #8) ───────────────────────

        [RelayCommand]
        public async Task ConfirmWriteOffAsync()
        {
            if (SelectedBatchForWriteOff == null) return;
            if (string.IsNullOrWhiteSpace(WriteOffReason))
            {
                WriteOffStatusMessage = "Please enter a reason for the write-off.";
                IsWriteOffError = true;
                HasWriteOffStatus = true;
                return;
            }

            // Admin guard via injected ICurrentUserSession (Rule 5 — no service locator)
            if (!_session.IsAdmin)
            {
                WriteOffStatusMessage = "❌ Admin access required for batch write-off.";
                IsWriteOffError = true;
                HasWriteOffStatus = true;
                return;
            }

            SetBusy("Writing off batch...");
            try
            {
                await _inventory.WriteOffBatchAsync(
                    SelectedBatchForWriteOff.BatchId,
                    _session.CurrentUser!.UserId,
                    WriteOffReason);

                WriteOffStatusMessage = $"Batch {SelectedBatchForWriteOff.BatchNumber} written off successfully.";
                IsWriteOffError = false;
                HasWriteOffStatus = true;
                ShowWriteOffPanel = false;
                SelectedBatchForWriteOff = null;

                // Reload batches for this product
                if (SelectedProduct != null)
                    await SelectProductAsync(SelectedProduct);
            }
            catch (Exception ex)
            {
                WriteOffStatusMessage = $"❌ {ex.Message}";
                IsWriteOffError = true;
                HasWriteOffStatus = true;
            }
            finally
            {
                SetIdle();
            }
        }

        [RelayCommand]
        public void CancelWriteOff()
        {
            SelectedBatchForWriteOff = null;
            ShowWriteOffPanel = false;
            HasWriteOffStatus = false;
        }
    }
}

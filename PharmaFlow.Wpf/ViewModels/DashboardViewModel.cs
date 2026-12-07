using System;
using System.Collections.ObjectModel;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using PharmaFlow.Wpf.Messages;
using PharmaFlow.Wpf.Models;
using PharmaFlow.Wpf.Services;

namespace PharmaFlow.Wpf.ViewModels
{
    public class ExpiryAlertItem
    {
        public string ProductName { get; set; } = string.Empty;
        public string BatchNumber { get; set; } = string.Empty;
        public DateTime ExpiryDate { get; set; }
        public int QuantityInStock { get; set; }
        public int DaysRemaining { get; set; }

        // Color indicator for UI binding
        public string AlertLevel => DaysRemaining <= 30 ? "Red"
            : DaysRemaining <= 60 ? "Orange"
            : "Yellow";
    }

    public class LowStockItem
    {
        public string ProductName { get; set; } = string.Empty;
        public int CurrentStock { get; set; }
        public int ReorderLevel { get; set; }
        public int Deficit { get; set; }
    }

    public partial class DashboardViewModel : ViewModelBase,
        IRecipient<SaleCompletedMessage>,
        IRecipient<BatchesQuarantinedMessage>
    {
        private readonly InventoryService _inventory;
        private readonly SalesService _sales;
        private readonly SettingsService _settings;
        private readonly ICurrentUserSession _session;
        private readonly IAuditService _audit;

        // KPI Cards
        [ObservableProperty] private int _totalProducts;
        [ObservableProperty] private decimal _totalStockValue;
        [ObservableProperty] private int _lowStockCount;
        [ObservableProperty] private int _expiringSoonCount;

        // Today stats
        [ObservableProperty] private int _todaySalesCount;
        [ObservableProperty] private decimal _todayRevenue;
    [ObservableProperty] private decimal _globalDiscountPercent;
    [ObservableProperty] private string _discountStatus = string.Empty;
    [ObservableProperty] private string _quarantineAlert = string.Empty;

        // Lists
        public ObservableCollection<ExpiryAlertItem> ExpiringBatches { get; } = new();
        public ObservableCollection<LowStockItem> LowStockProducts { get; } = new();

        public DashboardViewModel(InventoryService inventory, SalesService sales, SettingsService settings,
            ICurrentUserSession session, IAuditService audit)
        {
            _inventory = inventory;
            _sales = sales;
            _settings = settings;
            _session = session;
            _audit = audit;
            // Rule 3: Subscribe to sale completions for live KPI refresh
            WeakReferenceMessenger.Default.Register<SaleCompletedMessage>(this);
            WeakReferenceMessenger.Default.Register<BatchesQuarantinedMessage>(this);
        }

        /// <summary>
        /// Triggered by SalesService after each completed sale.
        /// Payload is a DTO — not the EF entity — so no cross-thread DbContext risk.
        /// </summary>
        public void Receive(SaleCompletedMessage message)
        {
            // Re-run KPI load on UI thread — lightweight, only runs when a sale happens
            System.Windows.Application.Current.Dispatcher.InvokeAsync(async () =>
                await LoadAsync());
        }

        public void Receive(BatchesQuarantinedMessage message)
        {
            System.Windows.Application.Current.Dispatcher.Invoke(() =>
                QuarantineAlert = $"{message.Count} expired batch(es) moved to quarantine.");
        }

        [RelayCommand]
        public async Task LoadAsync()
        {
            SetBusy("Loading dashboard...");
            try
            {
                TotalProducts = await _inventory.GetTotalProductCountAsync();
                TotalStockValue = await _inventory.GetTotalStockValueAsync();
                LowStockCount = await _inventory.GetLowStockCountAsync();
                ExpiringSoonCount = await _inventory.GetExpiringSoonCountAsync(60);

                var (count, revenue) = await _sales.GetTodayStatsAsync();
                TodaySalesCount = count;
                TodayRevenue = revenue;
                GlobalDiscountPercent = await _settings.GetDecimalAsync(SettingKeys.GlobalDiscountPercent, 0);
                var quarantinedCount = (await _inventory.GetQuarantinedBatchesAsync()).Count;
                if (quarantinedCount > 0 && string.IsNullOrWhiteSpace(QuarantineAlert))
                    QuarantineAlert = $"{quarantinedCount} batch(es) are in quarantine.";

                // Expiry alerts
                ExpiringBatches.Clear();
                var expiring = await _inventory.GetExpiringBatchesAsync(90);
                foreach (var (batch, product, days) in expiring)
                {
                    ExpiringBatches.Add(new ExpiryAlertItem
                    {
                        ProductName = product.Name,
                        BatchNumber = batch.BatchNumber,
                        ExpiryDate = batch.ExpiryDate,
                        QuantityInStock = batch.QuantityInStock,
                        DaysRemaining = days
                    });
                }

                // Low stock
                LowStockProducts.Clear();
                var lowStock = await _inventory.GetLowStockProductsAsync();
                foreach (var (product, stock, deficit) in lowStock)
                {
                    LowStockProducts.Add(new LowStockItem
                    {
                        ProductName = product.Name,
                        CurrentStock = stock,
                        ReorderLevel = product.ReorderLevel,
                        Deficit = deficit
                    });
                }
            }
            finally
            {
                SetIdle();
            }
        }
        [RelayCommand]
        public async Task SetDiscountAsync(string password)
        {
            DiscountStatus = string.Empty;
            if (GlobalDiscountPercent < 0 || GlobalDiscountPercent > 100)
            {
                DiscountStatus = "Discount must be between 0 and 100%.";
                return;
            }

            var user = _session.CurrentUser;
            if (user == null || string.IsNullOrWhiteSpace(password) ||
                !BCrypt.Net.BCrypt.Verify(password, user.PasswordHash))
            {
                DiscountStatus = "Password is incorrect.";
                return;
            }

            var oldValue = await _settings.GetDecimalAsync(SettingKeys.GlobalDiscountPercent, 0);
            await _settings.SetAsync(SettingKeys.GlobalDiscountPercent, GlobalDiscountPercent.ToString(System.Globalization.CultureInfo.InvariantCulture));
            await _audit.LogDiscountChangeAsync(user.UserId, user.Username, oldValue, GlobalDiscountPercent);
            DiscountStatus = "Discount updated.";
        }
    }
}

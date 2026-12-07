using System;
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
    public partial class MainViewModel : ViewModelBase,
        IRecipient<ConnectionChangedMessage>,
        IRecipient<LowStockAlertMessage>
    {
        private readonly DashboardViewModel _dashboard;
        private readonly SaleViewModel _sale;
        private readonly InwardViewModel _inward;
        private readonly InventoryViewModel _inventory;
        private readonly PurchaseOrderViewModel _purchaseOrders;
        private readonly ReportsViewModel _reports;
        private readonly ReorderViewModel _reorder;
        private readonly UdhaarViewModel _udhaar;
        private readonly SettingsViewModel _settings;
        private readonly WebSocketServerService _wsServer;

        // Low stock toast — shown in main toolbar
        [ObservableProperty] private string _lowStockAlert = string.Empty;
        [ObservableProperty] private bool _hasLowStockAlert;

        [ObservableProperty] private ViewModelBase _currentView;
        [ObservableProperty] private string _currentViewName = "Dashboard";
        [ObservableProperty] private User? _currentUser;

        // Status bar
        [ObservableProperty] private string _scannerStatus = "Scanner: Starting…";
        [ObservableProperty] private string _scannerStatusColor = "Gray";
        [ObservableProperty] private string _appVersion = "PharmaFlow v1.0";

        public bool IsAdmin => CurrentUser?.Role == UserRole.Admin;

        public MainViewModel(
            DashboardViewModel dashboard,
            SaleViewModel sale,
            InwardViewModel inward,
            InventoryViewModel inventory,
            PurchaseOrderViewModel purchaseOrders,
            ReportsViewModel reports,
            ReorderViewModel reorder,
            UdhaarViewModel udhaar,
            SettingsViewModel settings,
            WebSocketServerService wsServer)
        {
            _dashboard = dashboard;
            _sale = sale;
            _inward = inward;
            _inventory = inventory;
            _purchaseOrders = purchaseOrders;
            _reports = reports;
            _reorder = reorder;
            _udhaar = udhaar;
            _settings = settings;
            _wsServer = wsServer;
            _currentView = dashboard;

            RefreshScannerStatus(connected: _wsServer.IsConnected, clientIp: _wsServer.ConnectedClientIp);

            // Rule 3: Subscribe to connection + low stock via WeakReferenceMessenger
            WeakReferenceMessenger.Default.Register<ConnectionChangedMessage>(this);
            WeakReferenceMessenger.Default.Register<LowStockAlertMessage>(this);
        }

        public void SetUser(User user)
        {
            CurrentUser = user;
            OnPropertyChanged(nameof(IsAdmin));
        }

        // ── Messenger Handlers (Rule 3) ────────────────────────────────────────

        public void Receive(ConnectionChangedMessage message)
        {
            Application.Current.Dispatcher.Invoke(() =>
                RefreshScannerStatus(message.IsConnected, message.ClientIp));
        }

        private void RefreshScannerStatus(bool connected, string? clientIp)
        {
            if (connected)
            {
                ScannerStatus = $"Phone: {clientIp}";
                ScannerStatusColor = "#00BFA5";
                return;
            }

            if (!_wsServer.IsListening)
            {
                ScannerStatus = string.IsNullOrWhiteSpace(_wsServer.LastError)
                    ? "Scanner: Offline"
                    : $"Scanner: Offline ({_wsServer.LastError})";
                ScannerStatusColor = "#E53935";
                return;
            }

            ScannerStatus = $"Scanner: Listening :{_wsServer.Port}";
            ScannerStatusColor = "#888888";
        }

        public void Receive(LowStockAlertMessage message)
        {
            Application.Current.Dispatcher.Invoke(() =>
            {
                LowStockAlert = $"Low Stock: {message.ProductName} - {message.StockAfter} left (min {message.ReorderLevel})";
                HasLowStockAlert = true;
            });
        }


        /// <summary>
        /// Only Sale / Inward consume phone scans. Clear both on every navigation,
        /// then activate the target screen when applicable.
        /// </summary>
        private void SetScanConsumersActive(bool saleActive, bool inwardActive)
        {
            _sale.IsActive = saleActive;
            _inward.IsActive = inwardActive;
        }

        [RelayCommand]
        public async Task NavigateToDashboard()
        {
            SetScanConsumersActive(saleActive: false, inwardActive: false);
            CurrentViewName = "Dashboard";
            CurrentView = _dashboard;
            await _dashboard.LoadCommand.ExecuteAsync(null);
        }

        [RelayCommand]
        public async Task NavigateToNewSale()
        {
            SetScanConsumersActive(saleActive: true, inwardActive: false);
            CurrentViewName = "New Sale";
            CurrentView = _sale;
            await Task.CompletedTask;
        }

        [RelayCommand]
        public async Task NavigateToReceiveStock()
        {
            SetScanConsumersActive(saleActive: false, inwardActive: true);
            CurrentViewName = "Receive Stock";
            CurrentView = _inward;
            await Task.CompletedTask;
        }

        [RelayCommand]
        public async Task NavigateToInventory()
        {
            SetScanConsumersActive(saleActive: false, inwardActive: false);
            CurrentViewName = "Inventory";
            CurrentView = _inventory;
            await _inventory.LoadCommand.ExecuteAsync(null);
        }

        [RelayCommand]
        public async Task NavigateToPurchaseOrders()
        {
            SetScanConsumersActive(saleActive: false, inwardActive: false);
            CurrentViewName = "Purchase Orders";
            CurrentView = _purchaseOrders;
            await _purchaseOrders.LoadAsync();
        }

        [RelayCommand]
        public async Task NavigateToReports()
        {
            if (!IsAdmin) return;
            SetScanConsumersActive(saleActive: false, inwardActive: false);
            CurrentViewName = "Reports";
            CurrentView = _reports;
            await Task.CompletedTask;
        }

        [RelayCommand]
        public async Task NavigateToReorder()
        {
            SetScanConsumersActive(saleActive: false, inwardActive: false);
            CurrentViewName = "Reorder";
            CurrentView = _reorder;
            await _reorder.LoadCommand.ExecuteAsync(null);
        }

        [RelayCommand]
        public async Task NavigateToUdhaar()
        {
            SetScanConsumersActive(saleActive: false, inwardActive: false);
            CurrentViewName = "Udhaar";
            CurrentView = _udhaar;
            await _udhaar.LoadCommand.ExecuteAsync(null);
        }

        [RelayCommand]
        public async Task NavigateToSettings()
        {
            if (!IsAdmin) return;
            SetScanConsumersActive(saleActive: false, inwardActive: false);
            CurrentViewName = "Settings";
            CurrentView = _settings;
            await _settings.LoadCommand.ExecuteAsync(null);
        }

        // ── Keyboard shortcuts (F2, F3, F5) ────────────────────────────────

        [RelayCommand]
        public async Task HandleF2() => await NavigateToNewSaleCommand.ExecuteAsync(null);

        [RelayCommand]
        public async Task HandleF3() => await NavigateToReceiveStockCommand.ExecuteAsync(null);

        [RelayCommand]
        public async Task HandleF5()
        {
            // Refresh current view
            if (CurrentView is DashboardViewModel) await _dashboard.LoadCommand.ExecuteAsync(null);
            else if (CurrentView is InventoryViewModel) await _inventory.LoadCommand.ExecuteAsync(null);
            else if (CurrentView is ReorderViewModel) await _reorder.LoadCommand.ExecuteAsync(null);
            else if (CurrentView is UdhaarViewModel) await _udhaar.LoadCommand.ExecuteAsync(null);
        }

        [RelayCommand]
        public async Task HandleCtrlP()
        {
            if (CurrentView is SaleViewModel saleVm)
                await saleVm.PrintLastReceiptCommand.ExecuteAsync(null);
        }

        public void Dispose()
        {
        }
    }
}

using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PharmaFlow.Wpf.Models;
using PharmaFlow.Wpf.Services;
using PharmaFlow.Wpf.Repositories;

namespace PharmaFlow.Wpf.ViewModels
{
    public partial class PurchaseOrderViewModel : ViewModelBase
    {
        private readonly PurchaseOrderService _poService;
        private readonly ISupplierRepository _suppliers;
        private readonly IDialogService _dialogs;

        [ObservableProperty]
        private List<PurchaseOrder> _purchaseOrders = new List<PurchaseOrder>();

        [ObservableProperty]
        private PurchaseOrder? _selectedPurchaseOrder;

        public PurchaseOrderViewModel(PurchaseOrderService poService, ISupplierRepository suppliers, IDialogService dialogs)
        {
            _poService = poService;
            _suppliers = suppliers;
            _dialogs = dialogs;
        }

        [RelayCommand]
        public async Task CreateNewPurchaseOrderAsync()
        {
            var (ok, id) = await _dialogs.ShowNewPurchaseOrderDialogAsync();
            if (ok)
            {
                await LoadAsync();
            }
        }

        [RelayCommand]
        public async Task LoadAsync()
        {
            SetBusy("Loading purchase orders...");
            try
            {
                // Load all suppliers' POs (simple approach: load by status Draft/Ordered)
                var orders = await _poService.GetByStatusAsync(PurchaseOrderStatus.Ordered);
                PurchaseOrders = orders;
            }
            finally
            {
                SetIdle();
            }
        }

        [RelayCommand]
        public async Task OpenReceiveDialogAsync()
        {
            if (SelectedPurchaseOrder == null) return;

            var ok = await _dialogs.ShowReceivePurchaseOrderDialogAsync(SelectedPurchaseOrder);
            if (ok)
            {
                await LoadAsync();
            }
        }
    }
}

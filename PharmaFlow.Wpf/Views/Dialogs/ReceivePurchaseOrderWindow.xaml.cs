using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using PharmaFlow.Wpf.Models;
using POModel = PharmaFlow.Wpf.Models.PurchaseOrder;
using PharmaFlow.Wpf.Services;

namespace PharmaFlow.Wpf.Views.Dialogs
{
    public partial class ReceivePurchaseOrderWindow : Window
    {
        private POModel? _purchaseOrder;
        private readonly PurchaseOrderService _poService;

        public ReceivePurchaseOrderWindow(PurchaseOrderService poService)
        {
            InitializeComponent();
            _poService = poService;
            ReceiveButton.Click += async (_, _) => await OnReceiveAsync();
            CancelButton.Click += (_, _) => DialogResult = false;
        }

        public void Initialize(POModel purchaseOrder)
        {
            _purchaseOrder = purchaseOrder;
            PoInfo.Text = $"PO: {_purchaseOrder.PurchaseOrderId} | Supplier: {_purchaseOrder.Supplier?.Name ?? _purchaseOrder.SupplierId.ToString()} | Items: {_purchaseOrder.Items?.Count ?? 0}";
            ItemsGrid.ItemsSource = _purchaseOrder.Items?.Select(i => new {
                Product = i.Product,
                Quantity = i.Quantity,
                UnitCost = i.UnitCost,
                ExpectedDeliveryDate = i.ExpectedDeliveryDate
            });
        }

        private async Task OnReceiveAsync()
        {
            if (_purchaseOrder == null) return;
            try
            {
                ReceiveButton.IsEnabled = false;
                await _poService.ReceivePurchaseOrderAsync(_purchaseOrder.PurchaseOrderId);
                DialogResult = true;
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, $"Receive failed: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                DialogResult = false;
            }
            finally
            {
                ReceiveButton.IsEnabled = true;
            }
        }
    }
}

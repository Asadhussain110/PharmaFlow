using System.Windows;
using System.Windows.Controls;
using PharmaFlow.Wpf.ViewModels;
using PharmaFlow.Wpf.Models;
using POModel = PharmaFlow.Wpf.Models.PurchaseOrder;
using System.Linq;

namespace PharmaFlow.Wpf.Views.PurchaseOrder
{
    public partial class PurchaseOrderView : UserControl
    {
        public PurchaseOrderView()
        {
            InitializeComponent();
        }

        private async void UserControl_Loaded(object sender, RoutedEventArgs e)
        {
            if (DataContext is not PurchaseOrderViewModel vm) return;
            await vm.LoadAsync();
            PoGrid.ItemsSource = vm.PurchaseOrders;
        }

        private async void Refresh_Click(object sender, RoutedEventArgs e)
        {
            if (DataContext is not PurchaseOrderViewModel vm) return;
            await vm.LoadAsync();
            PoGrid.ItemsSource = vm.PurchaseOrders;
        }

        private async void Receive_Click(object sender, RoutedEventArgs e)
        {
            if (DataContext is not PurchaseOrderViewModel vm) return;
            if (PoGrid.SelectedItem is POModel po)
            {
                await vm.OpenReceiveDialogAsync();
                await vm.LoadAsync();
                PoGrid.ItemsSource = vm.PurchaseOrders;
            }
        }

        private async void Create_Click(object sender, RoutedEventArgs e)
        {
            if (DataContext is not PurchaseOrderViewModel vm) return;
            await vm.CreateNewPurchaseOrderAsync();
            PoGrid.ItemsSource = vm.PurchaseOrders;
        }
    }
}

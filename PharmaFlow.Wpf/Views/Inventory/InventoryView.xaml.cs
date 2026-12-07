using System.Windows.Controls;

namespace PharmaFlow.Wpf.Views.Inventory
{
    public partial class InventoryView : UserControl
    {
        public InventoryView() { InitializeComponent(); }

        private async void UserControl_Loaded(object sender, System.Windows.RoutedEventArgs e)
        {
            if (DataContext is ViewModels.InventoryViewModel vm)
                await vm.LoadCommand.ExecuteAsync(null);
        }

        private async void DataGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (DataContext is ViewModels.InventoryViewModel vm && vm.SelectedProduct != null)
                await vm.SelectProductCommand.ExecuteAsync(vm.SelectedProduct);
        }
    }
}

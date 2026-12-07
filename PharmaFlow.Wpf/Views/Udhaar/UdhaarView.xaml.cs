using System.Windows.Controls;
namespace PharmaFlow.Wpf.Views.Udhaar
{
    public partial class UdhaarView : UserControl
    {
        public UdhaarView() { InitializeComponent(); }
        private async void UserControl_Loaded(object sender, System.Windows.RoutedEventArgs e)
        {
            if (DataContext is ViewModels.UdhaarViewModel vm)
                await vm.LoadCommand.ExecuteAsync(null);
        }
        private async void Customers_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (DataContext is ViewModels.UdhaarViewModel vm && vm.SelectedCustomer != null)
                await vm.SelectCustomerCommand.ExecuteAsync(vm.SelectedCustomer);
        }
    }
}

using System.Windows.Controls;
using System.Windows;

namespace PharmaFlow.Wpf.Views.Dashboard
{
    public partial class DashboardView : UserControl
    {
        public DashboardView()
        {
            InitializeComponent();
        }

        private async void UserControl_Loaded(object sender, System.Windows.RoutedEventArgs e)
        {
            if (DataContext is ViewModels.DashboardViewModel vm)
                await vm.LoadCommand.ExecuteAsync(null);
        }

        private async void SaveDiscount_Click(object sender, RoutedEventArgs e)
        {
            if (DataContext is not ViewModels.DashboardViewModel vm) return;
            await vm.SetDiscountCommand.ExecuteAsync(DiscountPassword.Password);
            DiscountPassword.Clear();
        }
    }
}

using System.Windows.Controls;
using System.Windows.Input;
using PharmaFlow.Wpf.Models;

namespace PharmaFlow.Wpf.Views.Sale
{
    public partial class SaleView : UserControl
    {
        public SaleView()
        {
            InitializeComponent();
        }

        private void UserControl_Loaded(object sender, System.Windows.RoutedEventArgs e)
        {
            ScanBox.Focus();
            WirePaymentMethod();
        }

        private void WirePaymentMethod()
        {
            if (DataContext is not ViewModels.SaleViewModel vm) return;

            CashRb.Checked += (_, _) => { if (CashRb.IsChecked == true) vm.PaymentMethod = PaymentMethod.Cash; };
            CardRb.Checked += (_, _) => { if (CardRb.IsChecked == true) vm.PaymentMethod = PaymentMethod.Card; };
            CreditRb.Checked += (_, _) => { if (CreditRb.IsChecked == true) vm.PaymentMethod = PaymentMethod.Credit; };
        }

        private async void ScanBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter && DataContext is ViewModels.SaleViewModel vm)
            {
                await vm.ProcessScanCommand.ExecuteAsync(vm.ScanInput);
                e.Handled = true;
            }
        }
    }
}

using System.Windows.Controls;
using System.Windows.Input;

namespace PharmaFlow.Wpf.Views.Inward
{
    public partial class InwardView : UserControl
    {
        public InwardView()
        {
            InitializeComponent();
        }

        private void UserControl_Loaded(object sender, System.Windows.RoutedEventArgs e)
            => ScanBox.Focus();

        private async void ScanBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter && DataContext is ViewModels.InwardViewModel vm)
            {
                await vm.ProcessScanCommand.ExecuteAsync(vm.ScanInput);
                e.Handled = true;
            }
        }
    }
}

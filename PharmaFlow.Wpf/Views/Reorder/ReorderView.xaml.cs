using System.Windows.Controls;
namespace PharmaFlow.Wpf.Views.Reorder
{
    public partial class ReorderView : UserControl
    {
        public ReorderView() { InitializeComponent(); }
        private async void UserControl_Loaded(object sender, System.Windows.RoutedEventArgs e)
        {
            if (DataContext is ViewModels.ReorderViewModel vm)
                await vm.LoadCommand.ExecuteAsync(null);
        }
    }
}

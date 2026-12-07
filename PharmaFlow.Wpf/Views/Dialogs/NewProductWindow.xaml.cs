using System.Threading.Tasks;
using System.Windows;
using PharmaFlow.Wpf.Models;
using PharmaFlow.Wpf.Services;
using PharmaFlow.Wpf.ViewModels;

namespace PharmaFlow.Wpf.Views.Dialogs
{
    public partial class NewProductWindow : Window
    {
        private readonly NewProductViewModel _vm;

        public Product? CreatedProduct => _vm.CreatedProduct;

        public NewProductWindow(NewProductViewModel vm)
        {
            InitializeComponent();
            _vm = vm;
            DataContext = vm;
        }

        public Task InitializeAsync(GS1ParseResult? prefill)
            => _vm.InitializeAsync(prefill);

        private async void Save_Click(object sender, RoutedEventArgs e)
        {
            await _vm.SaveCommand.ExecuteAsync(null);
            if (_vm.CreatedProduct != null)
            {
                DialogResult = true;
                Close();
            }
        }

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }
    }
}

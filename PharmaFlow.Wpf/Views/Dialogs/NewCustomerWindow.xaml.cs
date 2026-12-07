using System.Windows;
using PharmaFlow.Wpf.Models;
using PharmaFlow.Wpf.ViewModels;

namespace PharmaFlow.Wpf.Views.Dialogs
{
    public partial class NewCustomerWindow : Window
    {
        private readonly NewCustomerViewModel _vm;

        public Customer? CreatedCustomer => _vm.CreatedCustomer;

        public NewCustomerWindow(NewCustomerViewModel vm)
        {
            InitializeComponent();
            _vm = vm;
            DataContext = vm;
        }

        public void Initialize(string? defaultName, string? defaultPhone)
        {
            if (!string.IsNullOrWhiteSpace(defaultName))
                _vm.Name = defaultName;
            if (!string.IsNullOrWhiteSpace(defaultPhone))
                _vm.Phone = defaultPhone;
        }

        private async void Save_Click(object sender, RoutedEventArgs e)
        {
            await _vm.SaveCommand.ExecuteAsync(null);
            if (_vm.CreatedCustomer != null)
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

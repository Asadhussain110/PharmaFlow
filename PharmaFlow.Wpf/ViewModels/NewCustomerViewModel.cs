using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PharmaFlow.Wpf.Models;
using PharmaFlow.Wpf.Services;

namespace PharmaFlow.Wpf.ViewModels
{
    public partial class NewCustomerViewModel : ViewModelBase
    {
        private readonly SalesService _sales;

        [ObservableProperty] private string _name = string.Empty;
        [ObservableProperty] private string _phone = string.Empty;
        [ObservableProperty] private string _errorMessage = string.Empty;
        [ObservableProperty] private bool _hasError;

        public Customer? CreatedCustomer { get; private set; }

        public NewCustomerViewModel(SalesService sales) => _sales = sales;

        [RelayCommand]
        public async Task SaveAsync()
        {
            HasError = false;
            ErrorMessage = string.Empty;

            if (string.IsNullOrWhiteSpace(Name))
            {
                ErrorMessage = "Customer name is required.";
                HasError = true;
                return;
            }

            if (string.IsNullOrWhiteSpace(Phone))
            {
                ErrorMessage = "Phone number is required.";
                HasError = true;
                return;
            }

            var customer = new Customer
            {
                Name = Name.Trim(),
                Phone = Phone.Trim()
            };

            await _sales.AddCustomerAsync(customer);
            CreatedCustomer = customer;
        }
    }
}

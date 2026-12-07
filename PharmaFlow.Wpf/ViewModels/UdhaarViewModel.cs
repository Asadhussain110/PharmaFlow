using System;
using System.Collections.ObjectModel;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PharmaFlow.Wpf.Models;
using PharmaFlow.Wpf.Services;

namespace PharmaFlow.Wpf.ViewModels
{
    public class CustomerLedgerRow : ObservableObject
    {
        public Customer Customer { get; set; } = null!;
        public decimal TotalCreditSales { get; set; }
        public decimal TotalPaid { get; set; }
        public decimal Outstanding { get; set; }
        public void NotifyPropertyChanged(string propertyName)
        {
            // ObservableObject.OnPropertyChanged is protected; expose a safe wrapper
            OnPropertyChanged(propertyName);
        }
    }

    public partial class UdhaarViewModel : ViewModelBase
    {
        private readonly SalesService _sales;

        [ObservableProperty] private string _searchQuery = string.Empty;
        public ObservableCollection<CustomerLedgerRow> Customers { get; } = new();

        [ObservableProperty] private CustomerLedgerRow? _selectedCustomer;
        public ObservableCollection<Sale> CustomerSales { get; } = new();
        public ObservableCollection<UdhaarPayment> CustomerPayments { get; } = new();

        // Payment form
        [ObservableProperty] private decimal _paymentAmount;
        [ObservableProperty] private string? _paymentNotes;
        [ObservableProperty] private string _statusMessage = string.Empty;
        [ObservableProperty] private bool _hasStatus;

        public UdhaarViewModel(SalesService sales)
        {
            _sales = sales;
        }

        [RelayCommand]
        public async Task LoadAsync()
        {
            SetBusy("Loading ledger...");
            try
            {
                var customers = await _sales.GetCustomersAsync(
                    string.IsNullOrWhiteSpace(SearchQuery) ? null : SearchQuery);
                Customers.Clear();
                foreach (var c in customers)
                {
                    var outstanding = await _sales.GetComputedOutstandingAsync(c.CustomerId);
                    Customers.Add(new CustomerLedgerRow
                    {
                        Customer = c,
                        Outstanding = outstanding
                    });
                }
            }
            finally
            {
                SetIdle();
            }
        }

        [RelayCommand]
        public async Task SelectCustomerAsync(CustomerLedgerRow row)
        {
            SelectedCustomer = row;
            SetBusy("Loading customer history...");
            try
            {
                var creditSales = await _sales.GetCreditSalesForCustomerAsync(row.Customer.CustomerId);
                CustomerSales.Clear();
                decimal totalSales = 0;
                foreach (var s in creditSales) { CustomerSales.Add(s); totalSales += s.TotalAmount; }
                row.TotalCreditSales = totalSales;

                var payments = await _sales.GetUdhaarPaymentsAsync(row.Customer.CustomerId);
                CustomerPayments.Clear();
                decimal totalPaid = 0;
                foreach (var p in payments) { CustomerPayments.Add(p); totalPaid += p.AmountPaid; }
                row.TotalPaid = totalPaid;
                row.Outstanding = await _sales.GetComputedOutstandingAsync(row.Customer.CustomerId);
                row.NotifyPropertyChanged(nameof(CustomerLedgerRow.Outstanding));
            }
            finally
            {
                SetIdle();
            }
        }

        [RelayCommand]
        public async Task RecordPaymentAsync()
        {
            if (SelectedCustomer == null)
            {
                ShowStatus("Please select a customer.");
                return;
            }
            if (PaymentAmount <= 0)
            {
                ShowStatus("Payment amount must be greater than 0.");
                return;
            }

            SetBusy("Recording payment...");
            try
            {
                await _sales.RecordUdhaarPaymentAsync(
                    SelectedCustomer.Customer.CustomerId, PaymentAmount, PaymentNotes);

                ShowStatus($"Payment of Rs.{PaymentAmount:N0} recorded.");
                PaymentAmount = 0;
                PaymentNotes = null;
                await SelectCustomerAsync(SelectedCustomer);
            }
            catch (Exception ex)
            {
                ShowStatus($"Error: {ex.Message}");
            }
            finally
            {
                SetIdle();
            }
        }

        private void ShowStatus(string msg)
        {
            StatusMessage = msg;
            HasStatus = true;
        }

        partial void OnSearchQueryChanged(string value) => _ = LoadAsync();
    }
}

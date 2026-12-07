using System;
using System.Threading.Tasks;
using System.Windows;
using Microsoft.Extensions.DependencyInjection;
using PharmaFlow.Wpf.Models;
using PharmaFlow.Wpf.Views.Dialogs;

namespace PharmaFlow.Wpf.Services
{
    public sealed class DialogService : IDialogService
    {
        private readonly IServiceProvider _services;

        public DialogService(IServiceProvider services) => _services = services;

        public Task<bool> ShowExpiryWarningAsync(DateTime expiryDate)
        {
            return Application.Current.Dispatcher.InvokeAsync(() =>
                MessageBox.Show(
                    $"This batch expires on {expiryDate:dd-MMM-yyyy}, within the next 90 days. Continue inward?",
                    "Expiry warning",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Warning) == MessageBoxResult.Yes).Task;
        }

        public Task<Product?> ShowNewProductDialogAsync(GS1ParseResult? prefill)
        {
            return Application.Current.Dispatcher.InvokeAsync(async () =>
            {
                var window = _services.GetRequiredService<NewProductWindow>();
                await window.InitializeAsync(prefill);
                return window.ShowDialog() == true ? window.CreatedProduct : null;
            }).Task.Unwrap();
        }

        public Task<Customer?> ShowNewCustomerDialogAsync(string? defaultName = null, string? defaultPhone = null)
        {
            return Application.Current.Dispatcher.InvokeAsync(() =>
            {
                var window = _services.GetRequiredService<NewCustomerWindow>();
                window.Initialize(defaultName, defaultPhone);
                return window.ShowDialog() == true ? window.CreatedCustomer : null;
            }).Task;
        }

        public Task<bool> ShowChangePasswordDialogAsync(Guid userId)
        {
            return Application.Current.Dispatcher.InvokeAsync(() =>
            {
                var window = _services.GetRequiredService<ChangePasswordWindow>();
                window.Initialize(userId);
                return window.ShowDialog() == true;
            }).Task;
        }

        public Task<(bool Confirmed, string? Secret, bool StoreAsGlobal)> ShowSeedKeyDialogAsync()
        {
            return Application.Current.Dispatcher.InvokeAsync(() =>
            {
                var window = _services.GetRequiredService<Views.Dialogs.SeedKeyWindow>();
                var ok = window.ShowDialog() == true;
                return (ok, ok ? window.Secret : null, ok && window.StoreAsGlobal);
            }).Task;
        }

        public Task<bool> ShowReceivePurchaseOrderDialogAsync(PharmaFlow.Wpf.Models.PurchaseOrder purchaseOrder)
        {
            return Application.Current.Dispatcher.InvokeAsync(() =>
            {
                var window = _services.GetRequiredService<Views.Dialogs.ReceivePurchaseOrderWindow>();
                window.Initialize(purchaseOrder);
                return window.ShowDialog() == true;
            }).Task;
        }

        public Task<(bool Confirmed, Guid? PurchaseOrderId)> ShowNewPurchaseOrderDialogAsync()
        {
            return Application.Current.Dispatcher.InvokeAsync(() =>
            {
                // Window ctor receives a fresh NewPurchaseOrderViewModel via DI
                var window = _services.GetRequiredService<NewPurchaseOrderWindow>();
                var ok = window.ShowDialog() == true;
                return (ok, ok ? window.CreatedPurchaseOrderId : (Guid?)null);
            }).Task;
        }
    }
}

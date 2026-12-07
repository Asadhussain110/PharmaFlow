using System;
using System.Threading.Tasks;
using PharmaFlow.Wpf.Models;

namespace PharmaFlow.Wpf.Services
{
    public interface IDialogService
    {
        Task<bool> ShowExpiryWarningAsync(DateTime expiryDate);
        Task<Product?> ShowNewProductDialogAsync(GS1ParseResult? prefill);
        Task<Customer?> ShowNewCustomerDialogAsync(string? defaultName = null, string? defaultPhone = null);
        Task<bool> ShowChangePasswordDialogAsync(Guid userId);
        Task<(bool Confirmed, string? Secret, bool StoreAsGlobal)> ShowSeedKeyDialogAsync();
        Task<bool> ShowReceivePurchaseOrderDialogAsync(PharmaFlow.Wpf.Models.PurchaseOrder purchaseOrder);
        Task<(bool Confirmed, Guid? PurchaseOrderId)> ShowNewPurchaseOrderDialogAsync();
    }
}

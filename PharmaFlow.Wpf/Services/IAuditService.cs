using System;
using System.Threading.Tasks;

namespace PharmaFlow.Wpf.Services
{
    public interface IAuditService
    {
        Task LogDiscountChangeAsync(Guid? userId, string? username, decimal oldValue, decimal newValue);
        Task LogQuarantineAsync(Guid? userId, string? username, Guid batchId, string productName,
            string batchNumber, DateTime expiryDate, int quantity);
        Task LogDuplicateOverrideAsync(Guid? userId, string? username, Guid matchedProductId, string reason);
        Task LogSeedEventAsync(Guid? userId, string? username, string keyName, bool success, string? details = null);
        Task LogHealthCheckAsync(Guid? userId, string? keyName, bool success, string? details = null);
    }
}

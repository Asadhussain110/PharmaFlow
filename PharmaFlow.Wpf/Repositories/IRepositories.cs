using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using PharmaFlow.Wpf.Models;

namespace PharmaFlow.Wpf.Repositories
{
    // ─────────────────────────────────────────────────────────────────────────
    // Rule 2: One repository per aggregate root.
    // Rule 6: Repositories NEVER call SaveChangesAsync — Services own the commit.
    // ─────────────────────────────────────────────────────────────────────────

    public interface IProductRepository
    {
        Task<List<Product>> GetAllAsync();
        Task<Product?> GetByIdAsync(Guid productId);
        Task<Product?> GetByGtinAsync(string gtin);
        Task<List<Product>> SearchAsync(string query, int take = 50);
        void Add(Product product);
        void Update(Product product);
    }

    public interface IBatchRepository
    {
        Task<List<Batch>> GetByProductAsync(Guid productId, bool activeOnly = true);
        Task<Batch?> GetByIdAsync(Guid batchId);
        /// <summary>Returns batches ordered by ExpiryDate ASC (FIFO).</summary>
        Task<List<Batch>> GetFifoAsync(Guid productId);
        Task<int> GetTotalStockAsync(Guid productId);
        Task<DateTime?> GetNearestExpiryAsync(Guid productId);
        Task<List<(Batch Batch, Product Product, int DaysRemaining)>> GetExpiringAsync(int withinDays);
        Task<List<(Product Product, int TotalStock, int Deficit)>> GetLowStockAsync();
        Task<List<Batch>> GetInactiveAsync();
        Task<List<Batch>> QuarantineExpiredAsync(DateTime today);
        void Add(Batch batch);
        void Update(Batch batch);
        void AddWriteOff(BatchWriteOff writeOff);
    }

    public interface ISaleRepository
    {
        Task<List<Sale>> GetByDateRangeAsync(DateTime from, DateTime to);
        Task<List<Sale>> GetByCustomerAsync(Guid customerId);
        Task<(int Count, decimal Revenue)> GetTodayStatsAsync();
        void Add(Sale sale);
    }

    public interface ICustomerRepository
    {
        Task<List<Customer>> GetAllAsync();
        Task<Customer?> GetByIdAsync(Guid customerId);
        Task<List<Customer>> SearchAsync(string query);
        Task<List<UdhaarPayment>> GetPaymentsAsync(Guid customerId);
        Task<decimal> GetComputedOutstandingAsync(Guid customerId);
        void Add(Customer customer);
        void Update(Customer customer);
        void AddPayment(UdhaarPayment payment);
    }

    public interface ISupplierRepository
    {
        Task<List<Supplier>> GetAllAsync();
        Task<Supplier?> GetByIdAsync(Guid supplierId);
        Task<List<Supplier>> SearchAsync(string query);
        void Add(Supplier supplier);
        void Update(Supplier supplier);
    }

    public interface IPurchaseOrderRepository
    {
        Task<PurchaseOrder?> GetByIdAsync(Guid purchaseOrderId);
        Task<List<PurchaseOrder>> GetBySupplierAsync(Guid supplierId);
        Task<List<PurchaseOrder>> GetByStatusAsync(PurchaseOrderStatus status);
        void Add(PurchaseOrder order);
        void Update(PurchaseOrder order);
    }
}

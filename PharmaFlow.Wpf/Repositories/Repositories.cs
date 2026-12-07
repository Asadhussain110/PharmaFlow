using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PharmaFlow.Wpf.Data;
using PharmaFlow.Wpf.Models;

namespace PharmaFlow.Wpf.Repositories
{
    // ─────────────────────────────────────────────────────────────────────────
    // RULE: No SaveChangesAsync calls in any Repository.
    //       Services call _db.SaveChangesAsync() after all mutations.
    // ─────────────────────────────────────────────────────────────────────────

    public sealed class ProductRepository : IProductRepository
    {
        private readonly AppDbContext _db;
        public ProductRepository(AppDbContext db) => _db = db;

        public Task<List<Product>> GetAllAsync()
            => _db.Products.OrderBy(p => p.Name).ToListAsync();

        public Task<Product?> GetByIdAsync(Guid productId)
            => _db.Products.FindAsync(productId).AsTask()!;

        public Task<Product?> GetByGtinAsync(string gtin)
            => _db.Products.FirstOrDefaultAsync(p => p.GTIN == gtin);

        public Task<List<Product>> SearchAsync(string query, int take = 50)
        {
            query = query.Trim().ToLower();
            return _db.Products
                .Where(p =>
                    p.Name.ToLower().Contains(query) ||
                    (p.GTIN != null && p.GTIN.Contains(query)) ||
                    (p.GenericName != null && p.GenericName.ToLower().Contains(query)))
                .OrderBy(p => p.Name)
                .Take(take)
                .ToListAsync();
        }

        public void Add(Product product) => _db.Products.Add(product);
        public void Update(Product product) => _db.Products.Update(product);
    }

    public sealed class BatchRepository : IBatchRepository
    {
        private readonly AppDbContext _db;
        public BatchRepository(AppDbContext db) => _db = db;

        public Task<List<Batch>> GetByProductAsync(Guid productId, bool activeOnly = true)
        {
            var q = _db.Batches.Where(b => b.ProductId == productId);
            if (activeOnly) q = q.Where(b => b.IsActive && b.QuantityInStock > 0);
            return q.OrderBy(b => b.ExpiryDate).ToListAsync();
        }

        public Task<Batch?> GetByIdAsync(Guid batchId)
            => _db.Batches.FindAsync(batchId).AsTask()!;

        public Task<List<Batch>> GetFifoAsync(Guid productId)
            => _db.Batches
                .Where(b => b.ProductId == productId && b.IsActive && b.QuantityInStock > 0)
                .OrderBy(b => b.ExpiryDate)   // Oldest expiry first (FIFO)
                .ToListAsync();

        public async Task<int> GetTotalStockAsync(Guid productId)
            => await _db.Batches
                .Where(b => b.ProductId == productId && b.IsActive)
                .SumAsync(b => (int?)b.QuantityInStock) ?? 0;

        public Task<DateTime?> GetNearestExpiryAsync(Guid productId)
            => _db.Batches
                .Where(b => b.ProductId == productId && b.IsActive && b.QuantityInStock > 0)
                .OrderBy(b => b.ExpiryDate)
                .Select(b => (DateTime?)b.ExpiryDate)
                .FirstOrDefaultAsync();

        public async Task<List<(Batch Batch, Product Product, int DaysRemaining)>> GetExpiringAsync(int withinDays)
        {
            var threshold = DateTime.Today.AddDays(withinDays);
            var batches = await _db.Batches
                .Include(b => b.Product)
                .Where(b => b.IsActive && b.QuantityInStock > 0 && b.ExpiryDate <= threshold)
                .OrderBy(b => b.ExpiryDate)
                .ToListAsync();

            return batches.Select(b =>
                (b, b.Product!, (b.ExpiryDate.Date - DateTime.Today).Days))
                .ToList();
        }

        public async Task<List<(Product Product, int TotalStock, int Deficit)>> GetLowStockAsync()
        {
            var products = await _db.Products.ToListAsync();
            var result = new List<(Product, int, int)>();

            foreach (var p in products)
            {
                var stock = await _db.Batches
                    .Where(b => b.ProductId == p.ProductId && b.IsActive)
                    .SumAsync(b => (int?)b.QuantityInStock) ?? 0;

                if (stock < p.ReorderLevel)
                    result.Add((p, stock, p.ReorderLevel - stock));
            }
            return result;
        }

        public Task<List<Batch>> GetInactiveAsync()
            => _db.Batches.Include(b => b.Product)
                .Where(b => !b.IsActive)
                .OrderByDescending(b => b.ExpiryDate)
                .ToListAsync();

        public Task<List<Batch>> QuarantineExpiredAsync(DateTime today)
            => _db.Batches.Include(b => b.Product)
                .Where(b => b.IsActive && b.ExpiryDate.Date <= today.Date)
                .ToListAsync();

        public void Add(Batch batch) => _db.Batches.Add(batch);
        public void Update(Batch batch) => _db.Batches.Update(batch);
        public void AddWriteOff(BatchWriteOff writeOff) => _db.BatchWriteOffs.Add(writeOff);
    }

    public sealed class SaleRepository : ISaleRepository
    {
        private readonly AppDbContext _db;
        public SaleRepository(AppDbContext db) => _db = db;

        public Task<List<Sale>> GetByDateRangeAsync(DateTime from, DateTime to)
            => _db.Sales
                .Include(s => s.SaleItems).ThenInclude(si => si.Product)
                .Include(s => s.SaleItems).ThenInclude(si => si.Batch)
                .Where(s => s.SaleDate >= from && s.SaleDate <= to)
                .OrderByDescending(s => s.SaleDate)
                .ToListAsync();

        public Task<List<Sale>> GetByCustomerAsync(Guid customerId)
            => _db.Sales
                .Where(s => s.CustomerId == customerId && s.PaymentMethod == PaymentMethod.Credit)
                .OrderByDescending(s => s.SaleDate)
                .ToListAsync();

        public async Task<(int Count, decimal Revenue)> GetTodayStatsAsync()
        {
            var today = DateTime.Today;
            var tomorrow = today.AddDays(1);
            var sales = await _db.Sales
                .Where(s => s.SaleDate >= today && s.SaleDate < tomorrow)
                .ToListAsync();
            return (sales.Count, sales.Sum(s => s.TotalAmount));
        }

        public void Add(Sale sale) => _db.Sales.Add(sale);
    }

    public sealed class CustomerRepository : ICustomerRepository
    {
        private readonly AppDbContext _db;
        public CustomerRepository(AppDbContext db) => _db = db;

        public Task<List<Customer>> GetAllAsync()
            => _db.Customers.OrderBy(c => c.Name).ToListAsync();

        public Task<Customer?> GetByIdAsync(Guid customerId)
            => _db.Customers.FindAsync(customerId).AsTask()!;

        public Task<List<Customer>> SearchAsync(string query)
        {
            query = query.Trim().ToLower();
            return _db.Customers
                .Where(c => c.Name.ToLower().Contains(query) ||
                            (c.Phone != null && c.Phone.Contains(query)))
                .OrderBy(c => c.Name)
                .ToListAsync();
        }

        public Task<List<UdhaarPayment>> GetPaymentsAsync(Guid customerId)
            => _db.UdhaarPayments
                .Where(p => p.CustomerId == customerId)
                .OrderByDescending(p => p.PaidAt)
                .ToListAsync();

        /// <summary>
        /// Feedback #7: Always computed from DB — never trust Customer.TotalOutstanding cache.
        /// </summary>
        public async Task<decimal> GetComputedOutstandingAsync(Guid customerId)
        {
            var totalCredit = await _db.Sales
                .Where(s => s.CustomerId == customerId && s.PaymentMethod == PaymentMethod.Credit)
                .SumAsync(s => (decimal?)s.TotalAmount) ?? 0m;

            var totalPaid = await _db.UdhaarPayments
                .Where(p => p.CustomerId == customerId)
                .SumAsync(p => (decimal?)p.AmountPaid) ?? 0m;

            return Math.Max(0m, totalCredit - totalPaid);
        }

        public void Add(Customer customer) => _db.Customers.Add(customer);
        public void Update(Customer customer) => _db.Customers.Update(customer);
        public void AddPayment(UdhaarPayment payment) => _db.UdhaarPayments.Add(payment);
    }

    public sealed class SupplierRepository : ISupplierRepository
    {
        private readonly AppDbContext _db;
        public SupplierRepository(AppDbContext db) => _db = db;

        public Task<List<Supplier>> GetAllAsync()
            => _db.Suppliers.OrderBy(s => s.Name).ToListAsync();

        public Task<Supplier?> GetByIdAsync(Guid supplierId)
            => _db.Suppliers.FindAsync(supplierId).AsTask()!;

        public Task<List<Supplier>> SearchAsync(string query)
        {
            query = query.Trim().ToLower();
            return _db.Suppliers
                .Where(s => s.Name.ToLower().Contains(query) || (s.ContactName != null && s.ContactName.ToLower().Contains(query)))
                .OrderBy(s => s.Name)
                .ToListAsync();
        }

        public void Add(Supplier supplier) => _db.Suppliers.Add(supplier);
        public void Update(Supplier supplier) => _db.Suppliers.Update(supplier);
    }

    public sealed class PurchaseOrderRepository : IPurchaseOrderRepository
    {
        private readonly AppDbContext _db;
        public PurchaseOrderRepository(AppDbContext db) => _db = db;

        public Task<PurchaseOrder?> GetByIdAsync(Guid purchaseOrderId)
            => _db.PurchaseOrders
                .Include(po => po.Items)!
                .ThenInclude(i => i.Product)
                .FirstOrDefaultAsync(po => po.PurchaseOrderId == purchaseOrderId);

        public Task<List<PurchaseOrder>> GetBySupplierAsync(Guid supplierId)
            => _db.PurchaseOrders
                .Where(po => po.SupplierId == supplierId)
                .OrderByDescending(po => po.OrderDate)
                .ToListAsync();

        public Task<List<PurchaseOrder>> GetByStatusAsync(PurchaseOrderStatus status)
            => _db.PurchaseOrders
                .Where(po => po.Status == status)
                .OrderByDescending(po => po.OrderDate)
                .ToListAsync();

        public void Add(PurchaseOrder order) => _db.PurchaseOrders.Add(order);
        public void Update(PurchaseOrder order) => _db.PurchaseOrders.Update(order);
    }
}

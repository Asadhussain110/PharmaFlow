using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.EntityFrameworkCore;
using PharmaFlow.Wpf.Data;
using PharmaFlow.Wpf.Messages;
using PharmaFlow.Wpf.Models;
using PharmaFlow.Wpf.Repositories;

namespace PharmaFlow.Wpf.Services
{
    public record CartItem(
        Guid ProductId,
        string ProductName,
        Guid BatchId,
        string BatchNumber,
        DateTime ExpiryDate,
        int Quantity,
        decimal UnitSalePrice,
        decimal Subtotal
    );

    public class SalesService
    {
        private readonly AppDbContext _db;
        private readonly ISaleRepository _sales;
        private readonly IBatchRepository _batches;
        private readonly ICustomerRepository _customers;
        private readonly IProductRepository _products;

        public SalesService(
            AppDbContext db,
            ISaleRepository sales,
            IBatchRepository batches,
            ICustomerRepository customers,
            IProductRepository products)
        {
            _db = db;
            _sales = sales;
            _batches = batches;
            _customers = customers;
            _products = products;
        }

        // ────────────────────── SALE COMPLETION ──────────────────────────────

        /// <summary>
        /// Completes a sale atomically inside an EF Core transaction.
        /// If any step fails the entire operation is rolled back.
        ///
        /// After commit:
        ///   • Publishes SaleCompletedMessage (lightweight DTO) for DashboardViewModel.
        ///   • Publishes LowStockAlertMessage ONLY when a batch deduction causes stock
        ///     to cross BELOW the product's ReorderLevel for the first time in that sale
        ///     (stockBefore >= ReorderLevel &amp;&amp; stockAfter &lt; ReorderLevel).
        /// </summary>
        public async Task<Sale> CompleteSaleAsync(
            List<CartItem> cartItems,
            PaymentMethod paymentMethod,
            decimal amountPaid,
            Guid? customerId = null,
            string? customerName = null)
        {
            if (cartItems.Count == 0)
                throw new InvalidOperationException("Cart is empty.");

            // ── 1. Pre-validate stock + capture product stock before sale ────
            var productStockBefore = new Dictionary<Guid, int>();
            foreach (var productId in cartItems.Select(c => c.ProductId).Distinct())
                productStockBefore[productId] = await _batches.GetTotalStockAsync(productId);

            foreach (var item in cartItems)
            {
                var batch = await _batches.GetByIdAsync(item.BatchId)
                    ?? throw new InvalidOperationException($"Batch {item.BatchId} not found.");
                if (batch.QuantityInStock < item.Quantity)
                    throw new InvalidOperationException(
                        $"Insufficient stock in batch {batch.BatchNumber}. " +
                        $"Available: {batch.QuantityInStock}, Requested: {item.Quantity}");
            }

            decimal total = cartItems.Sum(c => c.Subtotal);
            decimal change = paymentMethod == PaymentMethod.Cash
                ? Math.Max(0, amountPaid - total) : 0;

            // ── 2. Open explicit transaction ──────────────────────────────
            await using var tx = await _db.Database.BeginTransactionAsync();
            Sale sale;
            var productQtyDeducted = cartItems
                .GroupBy(c => c.ProductId)
                .ToDictionary(g => g.Key, g => g.Sum(c => c.Quantity));
            var thresholdCrossings = new List<(Guid ProductId, string ProductName, int StockAfter, int ReorderLevel)>();

            try
            {
                sale = new Sale
                {
                    SaleDate = DateTime.UtcNow,
                    PaymentMethod = paymentMethod,
                    TotalAmount = total,
                    AmountPaid = paymentMethod == PaymentMethod.Credit ? 0 : amountPaid,
                    ChangeGiven = change,
                    CustomerName = customerName,
                    CustomerId = customerId
                };
                _sales.Add(sale);

                // ── 3. Deduct stock per batch + record SaleItems ──────────
                foreach (var item in cartItems)
                {
                    var saleItem = new SaleItem
                    {
                        SaleId = sale.SaleId,
                        BatchId = item.BatchId,
                        ProductId = item.ProductId,
                        QuantityDispensed = item.Quantity,
                        UnitSalePrice = item.UnitSalePrice,
                        Subtotal = item.Subtotal
                    };
                    _db.SaleItems.Add(saleItem);

                    var batch = await _batches.GetByIdAsync(item.BatchId);
                    if (batch != null)
                    {
                        batch.QuantityInStock -= item.Quantity;
                        _batches.Update(batch);
                    }
                }

                // ── 4. Update credit customer outstanding (cached column) ──
                // Note: Customer.TotalOutstanding is a display cache — always
                //       recompute from GetComputedOutstandingAsync for balances.
                if (paymentMethod == PaymentMethod.Credit && customerId.HasValue)
                {
                    var customer = await _customers.GetByIdAsync(customerId.Value);
                    if (customer != null)
                    {
                        customer.TotalOutstanding += total;
                        _customers.Update(customer);
                    }
                }

                // ── 5. Commit — all or nothing ────────────────────────────
                await _db.SaveChangesAsync();   // Service layer owns SaveChanges (Rule 6)
                await tx.CommitAsync();
            }
            catch
            {
                await tx.RollbackAsync();
                throw;
            }

            // Product-level low stock threshold crossing (once per product per sale)
            foreach (var (productId, stockBefore) in productStockBefore)
            {
                var deducted = productQtyDeducted.GetValueOrDefault(productId, 0);
                var stockAfter = stockBefore - deducted;
                var product = await _products.GetByIdAsync(productId);
                if (product != null
                    && stockBefore >= product.ReorderLevel
                    && stockAfter < product.ReorderLevel)
                {
                    thresholdCrossings.Add((
                        product.ProductId,
                        product.Name,
                        stockAfter,
                        product.ReorderLevel));
                }
            }

            // ── 6. Publish messages AFTER commit (fire-and-forget) ────────
            WeakReferenceMessenger.Default.Send(new SaleCompletedMessage(
                sale.SaleId,
                sale.TotalAmount,
                sale.SaleDate,
                paymentMethod.ToString()));

            foreach (var (productId, name, stockAfter, reorderLevel) in thresholdCrossings)
            {
                WeakReferenceMessenger.Default.Send(
                    new LowStockAlertMessage(productId, name, stockAfter, reorderLevel));
            }

            return sale;
        }

        // ────────────────────── QUERIES (delegate to repos) ──────────────────

        public Task<List<Sale>> GetSalesAsync(DateTime from, DateTime to)
            => _sales.GetByDateRangeAsync(from, to);

        public Task<List<Sale>> GetCreditSalesForCustomerAsync(Guid customerId)
            => _sales.GetByCustomerAsync(customerId);

        public Task<(int Count, decimal Revenue)> GetTodayStatsAsync()
            => _sales.GetTodayStatsAsync();

        // ────────────────────── CUSTOMERS ────────────────────────────────────

        public Task<List<Customer>> GetCustomersAsync(string? search = null)
            => string.IsNullOrWhiteSpace(search)
                ? _customers.GetAllAsync()
                : _customers.SearchAsync(search);

        public Task<Customer?> GetCustomerByIdAsync(Guid customerId)
            => _customers.GetByIdAsync(customerId);

        public async Task<Guid> AddCustomerAsync(Customer customer)
        {
            _customers.Add(customer);
            await _db.SaveChangesAsync();   // Service owns SaveChanges
            return customer.CustomerId;
        }

        public async Task RecordUdhaarPaymentAsync(Guid customerId, decimal amount, string? notes = null)
        {
            var customer = await _customers.GetByIdAsync(customerId)
                ?? throw new InvalidOperationException("Customer not found.");

            _customers.AddPayment(new UdhaarPayment
            {
                CustomerId = customerId,
                AmountPaid = amount,
                PaidAt = DateTime.UtcNow,
                Notes = notes
            });

            // Update display cache (not source of truth — see GetComputedOutstandingAsync)
            customer.TotalOutstanding = Math.Max(0, customer.TotalOutstanding - amount);
            _customers.Update(customer);

            await _db.SaveChangesAsync();
        }

        public Task<List<UdhaarPayment>> GetUdhaarPaymentsAsync(Guid customerId)
            => _customers.GetPaymentsAsync(customerId);

        /// <summary>
        /// Feedback #7: Always recompute from raw transactions — never trust cached column.
        /// </summary>
        public Task<decimal> GetComputedOutstandingAsync(Guid customerId)
            => _customers.GetComputedOutstandingAsync(customerId);
    }
}

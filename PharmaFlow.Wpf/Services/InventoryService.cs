using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using PharmaFlow.Wpf.Data;
using PharmaFlow.Wpf.Models;
using PharmaFlow.Wpf.Repositories;

namespace PharmaFlow.Wpf.Services
{
    /// <summary>
    /// All inventory queries and mutations delegate to IBatchRepository and IProductRepository.
    /// This service owns all SaveChangesAsync calls — repositories never do.
    /// </summary>
    public class InventoryService
    {
        private readonly AppDbContext _db;
        private readonly IProductRepository _products;
        private readonly IBatchRepository _batches;

        public InventoryService(
            AppDbContext db,
            IProductRepository products,
            IBatchRepository batches)
        {
            _db = db;
            _products = products;
            _batches = batches;
        }

        // ── Products ─────────────────────────────────────────────────────────

        public Task<List<Product>> GetAllProductsAsync() => _products.GetAllAsync();
        public Task<Product?> GetProductByIdAsync(Guid id) => _products.GetByIdAsync(id);
        public Task<Product?> GetProductByGTINAsync(string gtin) => _products.GetByGtinAsync(gtin);
        public Task<List<Product>> SearchProductsAsync(string query) => _products.SearchAsync(query);

        public async Task<Product?> SearchProductAsync(string nameOrGtin)
        {
            var results = await _products.SearchAsync(nameOrGtin.Trim(), take: 1);
            return results.Count > 0 ? results[0] : null;
        }

        public async Task<Guid> AddProductAsync(Product product)
        {
            _products.Add(product);
            await _db.SaveChangesAsync();   // Service owns commit
            return product.ProductId;
        }

        public async Task UpdateProductAsync(Product product)
        {
            _products.Update(product);
            await _db.SaveChangesAsync();
        }

        // ── Batches ──────────────────────────────────────────────────────────

        public Task<List<Batch>> GetBatchesForProductAsync(Guid productId, bool activeOnly = true)
            => _batches.GetByProductAsync(productId, activeOnly);

        public Task<List<Batch>> GetFifoBatchesAsync(Guid productId)
            => _batches.GetFifoAsync(productId);

        public Task<int> GetTotalStockAsync(Guid productId)
            => _batches.GetTotalStockAsync(productId);

        public async Task<int> GetTotalProductCountAsync()
            => (await _products.GetAllAsync()).Count;

        public async Task<decimal> GetTotalStockValueAsync()
        {
            var products = await _products.GetAllAsync();
            decimal total = 0;
            foreach (var p in products)
            {
                var batches = await _batches.GetByProductAsync(p.ProductId, activeOnly: true);
                total += batches.Sum(b => b.QuantityInStock * b.PurchasePrice);
            }
            return total;
        }

        public async Task<int> GetLowStockCountAsync()
            => (await _batches.GetLowStockAsync()).Count;

        public Task<int> GetExpiringSoonCountAsync(int withinDays)
            => _batches.GetExpiringAsync(withinDays)
                .ContinueWith(t => t.Result.Count);

        public Task<DateTime?> GetNearestExpiryAsync(Guid productId)
            => _batches.GetNearestExpiryAsync(productId);

        public Task<List<(Batch Batch, Product Product, int DaysRemaining)>> GetExpiringBatchesAsync(int withinDays)
            => _batches.GetExpiringAsync(withinDays);

        public Task<List<(Product Product, int TotalStock, int Deficit)>> GetLowStockProductsAsync()
            => _batches.GetLowStockAsync();

        public Task<List<Batch>> GetQuarantinedBatchesAsync() => _batches.GetInactiveAsync();

        public async Task<List<Batch>> QuarantineExpiredBatchesAsync()
        {
            var batches = await _batches.QuarantineExpiredAsync(DateTime.Today);
            foreach (var batch in batches)
                batch.IsActive = false;
            if (batches.Count > 0)
                await _db.SaveChangesAsync();
            return batches;
        }

        public async Task<Guid> AddBatchAsync(Batch batch)
        {
            _batches.Add(batch);
            await _db.SaveChangesAsync();
            return batch.BatchId;
        }

        public async Task UpdateBatchAsync(Batch batch)
        {
            _batches.Update(batch);
            await _db.SaveChangesAsync();
        }

        /// <summary>
        /// Admin-only. Zeros QuantityInStock and logs to BatchWriteOff.
        /// Feedback #8: expired/damaged batches are never auto-removed — they are written off.
        /// </summary>
        public async Task WriteOffBatchAsync(Guid batchId, Guid performedByUserId, string reason)
        {
            var batch = await _batches.GetByIdAsync(batchId)
                ?? throw new InvalidOperationException($"Batch {batchId} not found.");

            var writeOff = new BatchWriteOff
            {
                BatchId = batchId,
                WrittenOffAt = DateTime.UtcNow,
                WrittenOffByUserId = performedByUserId,
                Reason = reason,
                QuantityWrittenOff = batch.QuantityInStock
            };

            batch.QuantityInStock = 0;
            batch.IsActive = false;

            _batches.Update(batch);
            _batches.AddWriteOff(writeOff);

            await _db.SaveChangesAsync();   // Service owns commit
        }

        /// <summary>
        /// Processes a stock inward (goods receipt). Creates a new Batch or adds to existing
        /// if BatchNumber matches an existing active batch for the product.
        /// Returns (batch, isNewBatch).
        /// </summary>
        public async Task<(Batch batch, bool isNew)> ProcessInwardAsync(
            Guid productId,
            string batchNumber,
            DateTime? manufactureDate,
            DateTime expiryDate,
            decimal purchasePrice,
            int quantityReceived,
            string? notes = null,
            string? rawGs1 = null,
            string? serialNumber = null)
        {
            if (quantityReceived <= 0)
                throw new InvalidOperationException("Quantity must be greater than zero.");
            if (expiryDate.Date <= DateTime.Today)
                throw new InvalidOperationException("Expiry date must be later than today.");

            // Check if batch already exists
            var existing = (await _batches.GetByProductAsync(productId, activeOnly: false))
                .FirstOrDefault(b => b.BatchNumber == batchNumber);

            if (existing != null)
            {
                existing.QuantityInStock += quantityReceived;
                if (manufactureDate.HasValue)
                    existing.ManufactureDate = manufactureDate.Value;
                if (!string.IsNullOrWhiteSpace(rawGs1))
                    existing.RawGs1 = rawGs1;
                existing.IsActive = true;
                _batches.Update(existing);

                _db.InwardTransactions.Add(new InwardTransaction
                {
                    BatchId = existing.BatchId,
                    QuantityAdded = quantityReceived,
                    Timestamp = DateTime.UtcNow,
                    Notes = notes
                });

                AddSerializedItem(productId, existing.BatchId, serialNumber, rawGs1);

                await _db.SaveChangesAsync();
                return (existing, false);
            }

            var newBatch = new Batch
            {
                ProductId = productId,
                BatchNumber = batchNumber,
                RawGs1 = rawGs1,
                ManufactureDate = manufactureDate,
                ExpiryDate = expiryDate,
                PurchasePrice = purchasePrice,
                QuantityInStock = quantityReceived,
                IsActive = true
            };
            _batches.Add(newBatch);
            await _db.SaveChangesAsync();

            AddSerializedItem(productId, newBatch.BatchId, serialNumber, rawGs1);

            _db.InwardTransactions.Add(new InwardTransaction
            {
                BatchId = newBatch.BatchId,
                QuantityAdded = quantityReceived,
                Timestamp = DateTime.UtcNow,
                Notes = notes
            });
            await _db.SaveChangesAsync();

            return (newBatch, true);
        }

        private void AddSerializedItem(Guid productId, Guid batchId, string? serialNumber, string? rawGs1)
        {
            if (string.IsNullOrWhiteSpace(serialNumber))
                return;

            _db.SerializedTradeItems.Add(new SerializedTradeItem
            {
                ProductId = productId,
                BatchId = batchId,
                SerialNumber = serialNumber,
                RawGs1 = rawGs1
            });
        }
    }
}

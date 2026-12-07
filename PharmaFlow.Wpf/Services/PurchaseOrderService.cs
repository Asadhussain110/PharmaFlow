using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PharmaFlow.Wpf.Data;
using PharmaFlow.Wpf.Models;
using PharmaFlow.Wpf.Repositories;

namespace PharmaFlow.Wpf.Services
{
    public class PurchaseOrderService
    {
        private readonly AppDbContext _db;
        private readonly IPurchaseOrderRepository _orders;
        private readonly ISupplierRepository _suppliers;
        private readonly IBatchRepository _batches;
        private readonly IProductRepository _products;
        private readonly ICurrentUserSession _session;

        public PurchaseOrderService(
            AppDbContext db,
            IPurchaseOrderRepository orders,
            ISupplierRepository suppliers,
            IBatchRepository batches,
            IProductRepository products,
            ICurrentUserSession session)
        {
            _db = db;
            _orders = orders;
            _suppliers = suppliers;
            _batches = batches;
            _products = products;
            _session = session;
        }

        public async Task<Guid> CreatePurchaseOrderAsync(PurchaseOrder order)
        {
            // Basic validation
            var supplier = await _suppliers.GetByIdAsync(order.SupplierId)
                ?? throw new InvalidOperationException("Supplier not found.");

            // Attach CreatedBy if available
            if (_session.CurrentUser != null)
                order.CreatedByUserId = _session.CurrentUser.UserId;

            _orders.Add(order);
            await _db.SaveChangesAsync();
            return order.PurchaseOrderId;
        }

        public Task<PurchaseOrder?> GetByIdAsync(Guid id)
            => _orders.GetByIdAsync(id);

        public Task<List<PurchaseOrder>> GetBySupplierAsync(Guid supplierId)
            => _orders.GetBySupplierAsync(supplierId);

        public Task<List<PurchaseOrder>> GetByStatusAsync(PurchaseOrderStatus status)
            => _orders.GetByStatusAsync(status);

        /// <summary>
        /// Marks the PO as Received and creates batches + inward transactions
        /// for each PurchaseOrderItem. Operation is atomic.
        /// </summary>
        public async Task ReceivePurchaseOrderAsync(Guid purchaseOrderId)
        {
            var order = await _orders.GetByIdAsync(purchaseOrderId)
                ?? throw new InvalidOperationException("Purchase order not found.");

            if (order.Status == PurchaseOrderStatus.Received)
                throw new InvalidOperationException("Purchase order already received.");

            var items = order.Items ?? Array.Empty<PurchaseOrderItem>();

            await using var tx = await _db.Database.BeginTransactionAsync();
            try
            {
                foreach (var item in items)
                {
                    // Determine expiry and batch number
                    var expiry = item.ExpectedDeliveryDate ?? DateTime.UtcNow.AddYears(2);
                    var batchNumber = string.IsNullOrWhiteSpace(item.PurchaseOrderItemId.ToString())
                        ? $"PO-{order.PurchaseOrderId:N}-{item.ProductId:N}"
                        : $"PO-{order.PurchaseOrderId:N}-{item.PurchaseOrderItemId:N}";

                    var batch = new Batch
                    {
                        ProductId = item.ProductId,
                        BatchNumber = batchNumber,
                        ExpiryDate = expiry,
                        PurchasePrice = item.UnitCost,
                        QuantityInStock = item.Quantity,
                        ReceivedDate = DateTime.UtcNow,
                        IsActive = true
                    };

                    _batches.Add(batch);

                    _db.InwardTransactions.Add(new InwardTransaction
                    {
                        BatchId = batch.BatchId,
                        QuantityAdded = item.Quantity,
                        Timestamp = DateTime.UtcNow,
                        Notes = $"Received from PO {order.PurchaseOrderId}"
                    });
                }

                order.Status = PurchaseOrderStatus.Received;
                order.ReceivedDate = DateTime.UtcNow;
                _orders.Update(order);

                await _db.SaveChangesAsync();
                await tx.CommitAsync();
            }
            catch
            {
                await tx.RollbackAsync();
                throw;
            }
        }
    }
}

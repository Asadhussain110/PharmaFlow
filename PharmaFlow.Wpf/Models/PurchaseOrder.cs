using System;
using System.Collections.Generic;

namespace PharmaFlow.Wpf.Models
{
    public enum PurchaseOrderStatus
    {
        Draft = 0,
        Ordered = 1,
        Received = 2,
        Cancelled = 3
    }

    public class PurchaseOrder
    {
        public Guid PurchaseOrderId { get; set; } = Guid.NewGuid();
        public Guid SupplierId { get; set; }
        public Supplier? Supplier { get; set; }
        public DateTime OrderDate { get; set; } = DateTime.UtcNow;
        public PurchaseOrderStatus Status { get; set; } = PurchaseOrderStatus.Draft;
        public decimal TotalAmount { get; set; }
        public Guid? CreatedByUserId { get; set; }
        public DateTime? ReceivedDate { get; set; }

        public ICollection<PurchaseOrderItem>? Items { get; set; }
    }

    public class PurchaseOrderItem
    {
        public Guid PurchaseOrderItemId { get; set; } = Guid.NewGuid();
        public Guid PurchaseOrderId { get; set; }
        public PurchaseOrder? PurchaseOrder { get; set; }
        public Guid ProductId { get; set; }
        public Product? Product { get; set; }
        public int Quantity { get; set; }
        public decimal UnitCost { get; set; }
        public DateTime? ExpectedDeliveryDate { get; set; }
    }
}

using System;
using System.Collections.Generic;

namespace PharmaFlow.Wpf.Models
{
    public class Supplier
    {
        public Guid SupplierId { get; set; } = Guid.NewGuid();
        public string Name { get; set; } = string.Empty;
        public string ContactName { get; set; } = string.Empty;
        public string Phone { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string Address { get; set; } = string.Empty;
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        public ICollection<PurchaseOrder>? PurchaseOrders { get; set; }
    }
}

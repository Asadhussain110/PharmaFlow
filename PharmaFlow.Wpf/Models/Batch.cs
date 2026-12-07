using System;
using System.Collections.Generic;

namespace PharmaFlow.Wpf.Models
{
    public class Batch
    {
        public Guid BatchId { get; set; } = Guid.NewGuid();
        public Guid ProductId { get; set; }
        public string BatchNumber { get; set; } = string.Empty;
        public string? RawGs1 { get; set; }
        public DateTime? ManufactureDate { get; set; }
        public DateTime ExpiryDate { get; set; }
        public decimal PurchasePrice { get; set; }
        public int QuantityInStock { get; set; }
        public DateTime ReceivedDate { get; set; } = DateTime.UtcNow;
        public bool IsActive { get; set; } = true;

        // Navigation
        public Product? Product { get; set; }
        public ICollection<InwardTransaction> InwardTransactions { get; set; } = new List<InwardTransaction>();
        public ICollection<SaleItem> SaleItems { get; set; } = new List<SaleItem>();
        public ICollection<SerializedTradeItem> SerializedTradeItems { get; set; } = new List<SerializedTradeItem>();
    }
}

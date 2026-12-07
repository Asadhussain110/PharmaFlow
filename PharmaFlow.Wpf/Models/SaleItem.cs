using System;

namespace PharmaFlow.Wpf.Models
{
    public class SaleItem
    {
        public Guid SaleItemId { get; set; } = Guid.NewGuid();
        public Guid SaleId { get; set; }
        public Guid BatchId { get; set; }
        public Guid ProductId { get; set; }
        public int QuantityDispensed { get; set; }
        public decimal UnitSalePrice { get; set; }
        public decimal Subtotal { get; set; }

        // Navigation
        public Sale? Sale { get; set; }
        public Batch? Batch { get; set; }
        public Product? Product { get; set; }
    }
}

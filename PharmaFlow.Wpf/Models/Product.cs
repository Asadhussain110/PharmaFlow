using System;
using System.Collections.Generic;

namespace PharmaFlow.Wpf.Models
{
    public class Product
    {
        public Guid ProductId { get; set; } = Guid.NewGuid();
        public string Name { get; set; } = string.Empty;
        public string? GenericName { get; set; }
        public string? Manufacturer { get; set; }
        public string? GTIN { get; set; }
        public string? RawGs1 { get; set; }
        public string? ProductDescriptor { get; set; }
        public string? Strength { get; set; }
        public List<StrengthComponent> StrengthComponents { get; set; } = new();
        public string? DosageForm { get; set; }
        public string? ReleaseProfile { get; set; }
        public string PackagingType { get; set; } = "Strip";
        public int? UnitsPerStrip { get; set; }
        public int? StripsPerBox { get; set; }
        public string? PackLayout { get; set; }
        public string Unit { get; set; } = "Strip";
        public decimal? MRP { get; set; }
        public decimal SalePrice { get; set; }
        public int ReorderLevel { get; set; } = 10;
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        // Navigation
        public ICollection<Batch> Batches { get; set; } = new List<Batch>();
        public ICollection<SerializedTradeItem> SerializedTradeItems { get; set; } = new List<SerializedTradeItem>();
        public ICollection<SaleItem> SaleItems { get; set; } = new List<SaleItem>();
    }
}

using System;

namespace PharmaFlow.Wpf.Models
{
    public class SerializedTradeItem
    {
        public Guid SerializedTradeItemId { get; set; } = Guid.NewGuid();
        public Guid ProductId { get; set; }
        public Guid? BatchId { get; set; }
        public string SerialNumber { get; set; } = string.Empty;
        public string? RawGs1 { get; set; }
        public DateTime RecordedAt { get; set; } = DateTime.UtcNow;

        public Product? Product { get; set; }
        public Batch? Batch { get; set; }
    }
}

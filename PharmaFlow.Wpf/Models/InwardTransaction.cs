using System;

namespace PharmaFlow.Wpf.Models
{
    public class InwardTransaction
    {
        public Guid InwardId { get; set; } = Guid.NewGuid();
        public Guid BatchId { get; set; }
        public int QuantityAdded { get; set; }
        public DateTime Timestamp { get; set; } = DateTime.UtcNow;
        public string? Notes { get; set; }

        // Navigation
        public Batch? Batch { get; set; }
    }
}

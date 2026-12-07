using System;

namespace PharmaFlow.Wpf.Models
{
    /// <summary>
    /// Tracks expired/damaged batch write-offs.
    /// Only Admins can create these. Zeroes QuantityInStock on the target Batch.
    /// Business Rule 4: Expired batches are never auto-removed — manager must manually write off.
    /// </summary>
    public class BatchWriteOff
    {
        public Guid WriteOffId { get; set; } = Guid.NewGuid();
        public Guid BatchId { get; set; }
        public Guid WrittenOffByUserId { get; set; }
        public int QuantityWrittenOff { get; set; }
        public string Reason { get; set; } = string.Empty;
        public DateTime WrittenOffAt { get; set; } = DateTime.UtcNow;

        // Navigation
        public Batch? Batch { get; set; }
        public User? WrittenOffByUser { get; set; }
    }
}

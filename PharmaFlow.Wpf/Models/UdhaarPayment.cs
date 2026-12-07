using System;

namespace PharmaFlow.Wpf.Models
{
    public class UdhaarPayment
    {
        public Guid PaymentId { get; set; } = Guid.NewGuid();
        public Guid CustomerId { get; set; }
        public decimal AmountPaid { get; set; }
        public DateTime PaidAt { get; set; } = DateTime.UtcNow;
        public string? Notes { get; set; }

        // Navigation
        public Customer? Customer { get; set; }
    }
}

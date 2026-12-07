using System;
using System.Collections.Generic;

namespace PharmaFlow.Wpf.Models
{
    public class Customer
    {
        public Guid CustomerId { get; set; } = Guid.NewGuid();
        public string Name { get; set; } = string.Empty;
        public string Phone { get; set; } = string.Empty;
        public decimal TotalOutstanding { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        // Navigation
        public ICollection<Sale> Sales { get; set; } = new List<Sale>();
        public ICollection<UdhaarPayment> UdhaarPayments { get; set; } = new List<UdhaarPayment>();
    }
}

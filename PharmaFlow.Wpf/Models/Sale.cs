using System;
using System.Collections.Generic;

namespace PharmaFlow.Wpf.Models
{
    public enum PaymentMethod
    {
        Cash = 0,
        Card = 1,
        Credit = 2
    }

    public class Sale
    {
        public Guid SaleId { get; set; } = Guid.NewGuid();
        public DateTime SaleDate { get; set; } = DateTime.UtcNow;
        public PaymentMethod PaymentMethod { get; set; } = PaymentMethod.Cash;
        public decimal TotalAmount { get; set; }
        public decimal AmountPaid { get; set; }
        public decimal ChangeGiven { get; set; }
        public string? CustomerName { get; set; }
        public Guid? CustomerId { get; set; }

        // Navigation
        public Customer? Customer { get; set; }
        public ICollection<SaleItem> SaleItems { get; set; } = new List<SaleItem>();
    }
}

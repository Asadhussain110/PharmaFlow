using System;
using System.Collections.Generic;

namespace PharmaFlow.Wpf.Services.Printing
{
    /// <summary>
    /// Lightweight DTO passed to receipt renderers.
    /// Decouples the rendering layer from EF Core entities.
    /// </summary>
    public class ReceiptData
    {
        public string StoreName { get; init; } = string.Empty;
        public string StoreAddress { get; init; } = string.Empty;
        public string StorePhone { get; init; } = string.Empty;
        public DateTime SaleDate { get; init; }
        public Guid SaleId { get; init; }
        public string PaymentMethod { get; init; } = string.Empty;
        public List<ReceiptLineItem> Items { get; init; } = new();
        public decimal TotalAmount { get; init; }
        public decimal AmountPaid { get; init; }
        public decimal Change { get; init; }
        public string? CustomerName { get; init; }
        public decimal? CustomerOutstanding { get; init; }
        public bool IsCredit { get; init; }
    }

    public class ReceiptLineItem
    {
        public string ProductName { get; init; } = string.Empty;
        public string BatchNumber { get; init; } = string.Empty;
        public DateTime ExpiryDate { get; init; }
        public int Quantity { get; init; }
        public decimal UnitPrice { get; init; }
        public decimal Subtotal { get; init; }
    }
}

using System;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace PharmaFlow.Wpf.Services.Printing
{
    /// <summary>
    /// Fallback renderer: renders a fixed-width receipt layout as a WPF FixedDocument
    /// and sends it to the system print dialog. Matches thermal proportions so it
    /// looks like a receipt even on a laser printer.
    /// </summary>
    public sealed class PrintDialogReceiptRenderer : IReceiptRenderer
    {
        // Always available — Windows always has a print dialog
        public bool IsAvailable => true;

        public Task<bool> PrintAsync(ReceiptData data)
        {
            try
            {
                var dialog = new PrintDialog();
                if (dialog.ShowDialog() != true)
                    return Task.FromResult(false);

                var doc = BuildDocument(data);
                dialog.PrintDocument(
                    ((IDocumentPaginatorSource)doc).DocumentPaginator,
                    $"PharmaFlow Receipt {data.SaleId.ToString()[..8]}");

                return Task.FromResult(true);
            }
            catch
            {
                return Task.FromResult(false);
            }
        }

        private static FlowDocument BuildDocument(ReceiptData data)
        {
            const string font = "Courier New"; // monospace to mirror thermal
            const double size = 10;

            var doc = new FlowDocument
            {
                FontFamily = new FontFamily(font),
                FontSize = size,
                PageWidth = 230,  // ~80mm in WPF units
                PagePadding = new Thickness(10),
                ColumnWidth = 210
            };

            void Line(string text, bool bold = false, TextAlignment align = TextAlignment.Left)
            {
                doc.Blocks.Add(new Paragraph(new Run(text))
                {
                    TextAlignment = align,
                    FontWeight = bold ? FontWeights.Bold : FontWeights.Normal,
                    Margin = new Thickness(0)
                });
            }

            void Rule() => Line(new string('-', 38));
            void DblRule() => Line(new string('=', 38));

            Line(data.StoreName, bold: true, align: TextAlignment.Center);
            if (!string.IsNullOrEmpty(data.StoreAddress))
                Line(data.StoreAddress, align: TextAlignment.Center);
            if (!string.IsNullOrEmpty(data.StorePhone))
                Line(data.StorePhone, align: TextAlignment.Center);
            Rule();
            Line($"Date: {data.SaleDate:dd-MMM-yyyy HH:mm}");
            Line($"Ref#: {data.SaleId.ToString()[..8].ToUpper()}");
            if (!string.IsNullOrEmpty(data.CustomerName))
                Line($"Customer: {data.CustomerName}");
            Rule();
            Line($"{"Item",-20} {"Qty",4} {"Price",6} {"Tot",6}");
            Rule();

            foreach (var item in data.Items)
            {
                var name = item.ProductName.Length > 18 ? item.ProductName[..18] : item.ProductName;
                Line($"{name,-20} {item.Quantity,4} {item.UnitPrice,6:N0} {item.Subtotal,6:N0}");
                Line($"  Batch: {item.BatchNumber} | Exp: {item.ExpiryDate:dd/MM/yyyy}");
            }

            DblRule();
            if (data.IsCredit)
            {
                Line($"{"CREDIT (Udhaar):",-28} Rs.{data.TotalAmount,6:N0}", bold: true);
                if (!string.IsNullOrEmpty(data.CustomerName))
                    Line($"{"Customer:",-28} {data.CustomerName}");
                if (data.CustomerOutstanding.HasValue)
                    Line($"{"Outstanding:",-28} Rs.{data.CustomerOutstanding.Value,6:N0}");
            }
            else
            {
                Line($"{"TOTAL:",-28} Rs.{data.TotalAmount,6:N0}", bold: true);
                Line($"{"Paid:",-28} Rs.{data.AmountPaid,6:N0}");
                if (data.Change > 0)
                    Line($"{"Change:",-28} Rs.{data.Change,6:N0}");
            }
            Rule();
            Line($"Payment: {data.PaymentMethod}", align: TextAlignment.Center);
            Line("Thank you!", align: TextAlignment.Center);

            return doc;
        }
    }
}

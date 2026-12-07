using System;
using System.Drawing.Printing;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace PharmaFlow.Wpf.Services.Printing
{
    /// <summary>
    /// ESC/POS thermal renderer. Delegates actual printing to ReceiptPrinter (raw Win32).
    /// IsAvailable: checks PrinterSettings.InstalledPrinters — NO connection opened.
    /// FIX (Feedback #4): Static list check avoids the open/close overhead on every sale.
    /// </summary>
    public sealed class ThermalReceiptRenderer : IReceiptRenderer
    {
        private readonly ReceiptPrinter _printer;
        private readonly string? _printerName;

        public ThermalReceiptRenderer(ReceiptPrinter printer, string? printerName)
        {
            _printer = printer;
            _printerName = printerName;
        }

        /// <summary>
        /// Checks the OS-level installed printer list without opening any connection.
        /// </summary>
        public bool IsAvailable =>
            !string.IsNullOrWhiteSpace(_printerName) &&
            PrinterSettings.InstalledPrinters
                .Cast<string>()
                .Contains(_printerName, StringComparer.OrdinalIgnoreCase);

        public Task<bool> PrintAsync(ReceiptData data)
        {
            try
            {
                var bytes = BuildEscPos(data);
                return Task.FromResult(_printer.PrintRaw(_printerName!, bytes));
            }
            catch
            {
                return Task.FromResult(false);
            }
        }

        private static byte[] BuildEscPos(ReceiptData data)
        {
            const int W = 42; // 80mm at 42 chars
            var sb = new StringBuilder();

            // Header
            sb.AppendLine(Center(data.StoreName, W));
            if (!string.IsNullOrEmpty(data.StoreAddress))
                sb.AppendLine(Center(data.StoreAddress, W));
            if (!string.IsNullOrEmpty(data.StorePhone))
                sb.AppendLine(Center(data.StorePhone, W));
            sb.AppendLine(new string('-', W));
            sb.AppendLine($"Date: {data.SaleDate:dd-MMM-yyyy HH:mm}");
            sb.AppendLine($"Ref#: {data.SaleId.ToString()[..8].ToUpper()}");
            if (!string.IsNullOrEmpty(data.CustomerName))
                sb.AppendLine($"Customer: {data.CustomerName}");
            sb.AppendLine(new string('-', W));

            // Items
            sb.AppendLine($"{"Item",-22} {"Qty",4} {"Price",6} {"Total",7}");
            sb.AppendLine(new string('-', W));
            foreach (var item in data.Items)
            {
                var name = item.ProductName.Length > 20
                    ? item.ProductName[..20]
                    : item.ProductName;
                sb.AppendLine($"{name,-22} {item.Quantity,4} {item.UnitPrice,6:N0} {item.Subtotal,7:N0}");
                sb.AppendLine($"  Batch: {item.BatchNumber} | Exp: {item.ExpiryDate:dd/MM/yyyy}");
            }

            // Footer
            sb.AppendLine(new string('=', W));
            if (data.IsCredit)
            {
                sb.AppendLine(RightAlign($"CREDIT (Udhaar): Rs.{data.TotalAmount:N0}", W));
                if (!string.IsNullOrEmpty(data.CustomerName))
                    sb.AppendLine($"Customer:           {data.CustomerName}");
                if (data.CustomerOutstanding.HasValue)
                    sb.AppendLine($"Outstanding:        Rs.{data.CustomerOutstanding.Value:N0}");
            }
            else
            {
                sb.AppendLine(RightAlign($"TOTAL: Rs.{data.TotalAmount:N0}", W));
                sb.AppendLine(RightAlign($"Paid:  Rs.{data.AmountPaid:N0}", W));
                if (data.Change > 0)
                    sb.AppendLine(RightAlign($"Change: Rs.{data.Change:N0}", W));
            }
            sb.AppendLine(new string('-', W));
            sb.AppendLine(Center($"Payment: {data.PaymentMethod}", W));
            sb.AppendLine(Center("Thank you!", W));
            sb.AppendLine("\n\n\n\n"); // feed before cut

            return Encoding.GetEncoding("ibm437").GetBytes(sb.ToString());
        }

        private static string Center(string s, int w)
            => s.Length >= w ? s : s.PadLeft((w + s.Length) / 2).PadRight(w);

        private static string RightAlign(string s, int w)
            => s.Length >= w ? s : s.PadLeft(w);
    }
}

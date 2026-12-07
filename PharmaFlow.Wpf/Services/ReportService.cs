using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PharmaFlow.Wpf.Data;
using PharmaFlow.Wpf.Models;

namespace PharmaFlow.Wpf.Services
{
    public class SalesReportRow
    {
        public DateTime Date { get; set; }
        public int TransactionCount { get; set; }
        public decimal TotalRevenue { get; set; }
        public decimal CashRevenue { get; set; }
        public decimal CardRevenue { get; set; }
        public decimal CreditRevenue { get; set; }
    }

    public class ProfitLossRow
    {
        public string ProductName { get; set; } = string.Empty;
        public int TotalUnits { get; set; }
        public decimal TotalRevenue { get; set; }
        public decimal TotalCost { get; set; }
        public decimal GrossProfit => TotalRevenue - TotalCost;
        public decimal MarginPercent => TotalRevenue > 0
            ? Math.Round((GrossProfit / TotalRevenue) * 100, 2)
            : 0;
    }

    public class ReportService
    {
        private readonly AppDbContext _db;

        public ReportService(AppDbContext db)
        {
            _db = db;
        }

        public async Task<List<SalesReportRow>> GetSalesReportAsync(
            DateTime from, DateTime to, string groupBy = "Day")
        {
            var sales = await _db.Sales
                .Where(s => s.SaleDate >= from && s.SaleDate <= to)
                .ToListAsync();

            IEnumerable<IGrouping<DateTime, Sale>> grouped = groupBy switch
            {
                "Month" => sales.GroupBy(s => new DateTime(s.SaleDate.Year, s.SaleDate.Month, 1)),
                "Week" => sales.GroupBy(s => s.SaleDate.Date.AddDays(
                    -(int)s.SaleDate.DayOfWeek)),
                _ => sales.GroupBy(s => s.SaleDate.Date)
            };

            return grouped.Select(g => new SalesReportRow
            {
                Date = g.Key,
                TransactionCount = g.Count(),
                TotalRevenue = g.Sum(s => s.TotalAmount),
                CashRevenue = g.Where(s => s.PaymentMethod == PaymentMethod.Cash).Sum(s => s.TotalAmount),
                CardRevenue = g.Where(s => s.PaymentMethod == PaymentMethod.Card).Sum(s => s.TotalAmount),
                CreditRevenue = g.Where(s => s.PaymentMethod == PaymentMethod.Credit).Sum(s => s.TotalAmount),
            }).OrderBy(r => r.Date).ToList();
        }

        public async Task<List<ProfitLossRow>> GetProfitLossReportAsync(DateTime from, DateTime to)
        {
            var items = await _db.SaleItems
                .Include(si => si.Product)
                .Include(si => si.Batch)
                .Include(si => si.Sale)
                .Where(si => si.Sale!.SaleDate >= from && si.Sale.SaleDate <= to)
                .ToListAsync();

            return items
                .GroupBy(si => si.ProductId)
                .Select(g =>
                {
                    var first = g.First();
                    return new ProfitLossRow
                    {
                        ProductName = first.Product?.Name ?? "Unknown",
                        TotalUnits = g.Sum(si => si.QuantityDispensed),
                        TotalRevenue = g.Sum(si => si.Subtotal),
                        TotalCost = g.Sum(si => si.QuantityDispensed * (si.Batch?.PurchasePrice ?? 0))
                    };
                })
                .OrderByDescending(r => r.GrossProfit)
                .ToList();
        }

        public string ExportSalesReportToCsv(List<SalesReportRow> rows)
        {
            var sb = new StringBuilder();
            sb.AppendLine("Date,Transactions,Total Revenue,Cash,Card,Credit");
            foreach (var r in rows)
                sb.AppendLine($"{r.Date:yyyy-MM-dd},{r.TransactionCount},{r.TotalRevenue:F2},{r.CashRevenue:F2},{r.CardRevenue:F2},{r.CreditRevenue:F2}");
            return sb.ToString();
        }

        public string ExportProfitLossToCsv(List<ProfitLossRow> rows)
        {
            var sb = new StringBuilder();
            sb.AppendLine("Product,Units Sold,Revenue,Cost,Gross Profit,Margin %");
            foreach (var r in rows)
                sb.AppendLine($"\"{r.ProductName}\",{r.TotalUnits},{r.TotalRevenue:F2},{r.TotalCost:F2},{r.GrossProfit:F2},{r.MarginPercent:F2}%");
            return sb.ToString();
        }

        public async Task SaveCsvAsync(string csv, string fileName)
        {
            var path = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                "PharmaFlow", "Reports");
            Directory.CreateDirectory(path);
            var filePath = Path.Combine(path, fileName);
            await File.WriteAllTextAsync(filePath, csv, Encoding.UTF8);
        }
    }
}

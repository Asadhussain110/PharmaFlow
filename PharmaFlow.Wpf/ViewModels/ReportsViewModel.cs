using System;
using System.Collections.ObjectModel;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PharmaFlow.Wpf.Services;

namespace PharmaFlow.Wpf.ViewModels
{
    public partial class ReportsViewModel : ViewModelBase
    {
        private readonly ReportService _reports;

        [ObservableProperty] private DateTime _fromDate = DateTime.Today.AddDays(-30);
        [ObservableProperty] private DateTime _toDate = DateTime.Today;
        [ObservableProperty] private string _groupBy = "Day";
        [ObservableProperty] private string _activeReport = "Sales";
        [ObservableProperty] private bool _isSalesReportActive = true;
        [ObservableProperty] private bool _isPLReportActive;

        // Sales Report
        public ObservableCollection<SalesReportRow> SalesRows { get; } = new();

        // P&L Report
        public ObservableCollection<ProfitLossRow> PLRows { get; } = new();

        [ObservableProperty] private decimal _totalRevenue;
        [ObservableProperty] private decimal _totalProfit;
        [ObservableProperty] private decimal _totalCost;
        [ObservableProperty] private string _statusMessage = string.Empty;

        public ReportsViewModel(ReportService reports)
        {
            _reports = reports;
        }

        [RelayCommand]
        public async Task GenerateSalesReportAsync()
        {
            ActiveReport = "Sales";
            IsSalesReportActive = true;
            IsPLReportActive = false;
            SetBusy("Generating sales report...");
            try
            {
                var rows = await _reports.GetSalesReportAsync(FromDate, ToDate.AddDays(1), GroupBy);
                SalesRows.Clear();
                decimal total = 0;
                foreach (var r in rows)
                {
                    SalesRows.Add(r);
                    total += r.TotalRevenue;
                }
                TotalRevenue = total;
                StatusMessage = $"{rows.Count} period(s) | Total Revenue: Rs.{total:N0}";
            }
            finally
            {
                SetIdle();
            }
        }

        [RelayCommand]
        public async Task GenerateProfitLossAsync()
        {
            ActiveReport = "ProfitLoss";
            IsSalesReportActive = false;
            IsPLReportActive = true;
            SetBusy("Generating P&L report...");
            try
            {
                var rows = await _reports.GetProfitLossReportAsync(FromDate, ToDate.AddDays(1));
                PLRows.Clear();
                decimal revenue = 0, cost = 0;
                foreach (var r in rows)
                {
                    PLRows.Add(r);
                    revenue += r.TotalRevenue;
                    cost += r.TotalCost;
                }
                TotalRevenue = revenue;
                TotalCost = cost;
                TotalProfit = revenue - cost;
                StatusMessage = $"{rows.Count} product(s) | Revenue: Rs.{revenue:N0} | Profit: Rs.{TotalProfit:N0}";
            }
            finally
            {
                SetIdle();
            }
        }

        [RelayCommand]
        public async Task ExportSalesCsvAsync()
        {
            var rows = await _reports.GetSalesReportAsync(FromDate, ToDate.AddDays(1), GroupBy);
            var csv = _reports.ExportSalesReportToCsv(rows);
            var fileName = $"SalesReport_{FromDate:yyyyMMdd}_{ToDate:yyyyMMdd}.csv";
            await _reports.SaveCsvAsync(csv, fileName);
            StatusMessage = $"Exported to Documents\\PharmaFlow\\Reports\\{fileName}";
        }

        [RelayCommand]
        public async Task ExportPLCsvAsync()
        {
            var rows = await _reports.GetProfitLossReportAsync(FromDate, ToDate.AddDays(1));
            var csv = _reports.ExportProfitLossToCsv(rows);
            var fileName = $"ProfitLoss_{FromDate:yyyyMMdd}_{ToDate:yyyyMMdd}.csv";
            await _reports.SaveCsvAsync(csv, fileName);
            StatusMessage = $"Exported to Documents\\PharmaFlow\\Reports\\{fileName}";
        }
    }
}

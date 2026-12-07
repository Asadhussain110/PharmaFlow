using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PharmaFlow.Wpf.Services;

namespace PharmaFlow.Wpf.ViewModels
{
    public class ReorderRowViewModel : ObservableObject
    {
        private readonly ReorderSuggestion _suggestion;

        public ReorderRowViewModel(ReorderSuggestion s) => _suggestion = s;

        public string ProductName => _suggestion.Product.Name;
        public int CurrentStock => _suggestion.CurrentStock;
        public int ProjectedNeed => _suggestion.ProjectedMonthlyDemand;
        public int SuggestedOrderQty => _suggestion.RecommendedOrderQty;
        public double DaysRemaining => _suggestion.DaysOfStockRemaining;
        public string? AiInsight => _suggestion.AiInsight;
        public bool HasAiInsight => !string.IsNullOrWhiteSpace(AiInsight);

        private bool _isOrdered;
        public bool IsOrdered
        {
            get => _isOrdered;
            set => SetProperty(ref _isOrdered, value);
        }

        public string UrgencyLevel => DaysRemaining switch
        {
            < 3 => "Critical",
            < 7 => "High",
            < 14 => "Medium",
            _ => "Low"
        };
    }

    public partial class ReorderViewModel : ViewModelBase
    {
        private readonly TrendService _trend;

        public ObservableCollection<ReorderRowViewModel> Suggestions { get; } = new();

        [ObservableProperty] private bool _hasAiInsights;
        [ObservableProperty] private string _statusMessage = string.Empty;

        public ReorderViewModel(TrendService trend)
        {
            _trend = trend;
        }

        [RelayCommand]
        public async Task LoadAsync()
        {
            SetBusy("Analyzing trends...");
            try
            {
                var suggestions = await _trend.GetReorderSuggestionsAsync();
                Suggestions.Clear();
                foreach (var s in suggestions)
                    Suggestions.Add(new ReorderRowViewModel(s));

                HasAiInsights = suggestions.Any(s => s.AiInsight != null);
                StatusMessage = $"{suggestions.Count} product(s) need reordering";
            }
            finally
            {
                SetIdle();
            }
        }

        [RelayCommand]
        public void MarkAsOrdered(ReorderRowViewModel row)
        {
            row.IsOrdered = true;
            StatusMessage = $"Marked '{row.ProductName}' as ordered.";
        }

        [RelayCommand]
        public void PrintReorderList()
        {
            var pending = Suggestions.Where(s => !s.IsOrdered).ToList();
            if (pending.Count == 0)
            {
                StatusMessage = "No pending items to print.";
                return;
            }

            var dialog = new PrintDialog();
            if (dialog.ShowDialog() != true)
            {
                StatusMessage = "Print cancelled.";
                return;
            }

            var doc = new FlowDocument
            {
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 11,
                PagePadding = new Thickness(40),
                ColumnWidth = 500
            };

            doc.Blocks.Add(new Paragraph(new Run("PharmaFlow — Reorder List"))
            {
                FontSize = 16,
                FontWeight = FontWeights.Bold,
                Margin = new Thickness(0, 0, 0, 8)
            });
            doc.Blocks.Add(new Paragraph(new Run($"Generated: {DateTime.Now:dd-MMM-yyyy HH:mm}"))
            {
                Foreground = Brushes.Gray,
                Margin = new Thickness(0, 0, 0, 16)
            });

            var table = new Table { CellSpacing = 0 };
            table.Columns.Add(new TableColumn { Width = new GridLength(200) });
            table.Columns.Add(new TableColumn { Width = new GridLength(70) });
            table.Columns.Add(new TableColumn { Width = new GridLength(70) });
            table.Columns.Add(new TableColumn { Width = new GridLength(70) });
            table.Columns.Add(new TableColumn { Width = new GridLength(70) });

            var header = new TableRowGroup();
            var headerRow = new TableRow { FontWeight = FontWeights.Bold, Background = Brushes.LightGray };
            foreach (var col in new[] { "Product", "Stock", "Need", "Order Qty", "Days Left" })
                headerRow.Cells.Add(new TableCell(new Paragraph(new Run(col))) { Padding = new Thickness(4) });
            header.Rows.Add(headerRow);
            table.RowGroups.Add(header);

            var body = new TableRowGroup();
            foreach (var row in pending)
            {
                var tr = new TableRow();
                foreach (var val in new[]
                {
                    row.ProductName,
                    row.CurrentStock.ToString(),
                    row.ProjectedNeed.ToString(),
                    row.SuggestedOrderQty.ToString(),
                    row.DaysRemaining.ToString("N1")
                })
                    tr.Cells.Add(new TableCell(new Paragraph(new Run(val))) { Padding = new Thickness(4) });
                body.Rows.Add(tr);
            }
            table.RowGroups.Add(body);
            doc.Blocks.Add(table);

            dialog.PrintDocument(((IDocumentPaginatorSource)doc).DocumentPaginator, "PharmaFlow Reorder List");
            StatusMessage = $"Printed {pending.Count} item(s).";
        }
    }
}

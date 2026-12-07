using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PharmaFlow.Wpf.Data;
using PharmaFlow.Wpf.Models;

namespace PharmaFlow.Wpf.Services
{
    public class ReorderSuggestion
    {
        public Product Product { get; set; } = null!;
        public int CurrentStock { get; set; }
        public int Last30DaysSales { get; set; }
        public int SamePeriodLastYearSales { get; set; }
        public int ProjectedMonthlyDemand { get; set; }
        public int RecommendedOrderQty { get; set; }
        public double DaysOfStockRemaining { get; set; }
        public string? AiInsight { get; set; }
        public bool IsOrdered { get; set; }
    }

    public class TrendService
    {
        private readonly AppDbContext _db;
        private readonly InventoryService _inventory;
        private readonly SettingsService _settings;
        private readonly ISecureSettingsService _secure;
        private readonly ICurrentUserSession _session;
        private static readonly HttpClient _http = new HttpClient();

        public TrendService(AppDbContext db, InventoryService inventory, SettingsService settings, ISecureSettingsService secure, ICurrentUserSession session)
        {
            _db = db;
            _inventory = inventory;
            _settings = settings;
            _secure = secure;
            _session = session;
        }

        /// <summary>
        /// Computes rule-based reorder suggestions for all products.
        /// Optionally overlays Groq AI narratives (cached 24h, graceful fallback).
        /// </summary>
        public async Task<List<ReorderSuggestion>> GetReorderSuggestionsAsync()
        {
            var products = await _db.Products.ToListAsync();
            var today = DateTime.Today;
            var suggestions = new List<ReorderSuggestion>();

            // Preload all SaleItems from last 30 days and same period last year
            var last30Start = today.AddDays(-30);
            var lyStart = today.AddYears(-1).AddDays(-15);
            var lyEnd = today.AddYears(-1).AddDays(15);

            var recent = await _db.SaleItems
                .Include(si => si.Sale)
                .Where(si => si.Sale!.SaleDate >= last30Start)
                .ToListAsync();

            var lastYear = await _db.SaleItems
                .Include(si => si.Sale)
                .Where(si => si.Sale!.SaleDate >= lyStart && si.Sale.SaleDate <= lyEnd)
                .ToListAsync();

            foreach (var product in products)
            {
                int currentStock = await _inventory.GetTotalStockAsync(product.ProductId);

                int last30Sales = recent
                    .Where(si => si.ProductId == product.ProductId)
                    .Sum(si => si.QuantityDispensed);

                int lastYearSales = lastYear
                    .Where(si => si.ProductId == product.ProductId)
                    .Sum(si => si.QuantityDispensed);

                // ProjectedMonthlyDemand = MAX(samePeriodLastYear, last30Days * 1.1)
                int projected = (int)Math.Max(lastYearSales, Math.Ceiling(last30Sales * 1.1));
                int recommended = Math.Max(0, projected - currentStock);

                if (recommended <= 0) continue;

                double dailySales = last30Sales / 30.0;
                double daysRemaining = dailySales > 0 ? currentStock / dailySales : double.MaxValue;

                suggestions.Add(new ReorderSuggestion
                {
                    Product = product,
                    CurrentStock = currentStock,
                    Last30DaysSales = last30Sales,
                    SamePeriodLastYearSales = lastYearSales,
                    ProjectedMonthlyDemand = projected,
                    RecommendedOrderQty = recommended,
                    DaysOfStockRemaining = Math.Round(daysRemaining, 1)
                });
            }

            // Sort by urgency (fewest days of stock first)
            suggestions = suggestions
                .OrderBy(s => s.DaysOfStockRemaining)
                .ToList();

            // Try AI overlay (graceful fallback — Business Rule 7)
            await TryOverlayAiInsightsAsync(suggestions, today);

            return suggestions;
        }

        private async Task TryOverlayAiInsightsAsync(List<ReorderSuggestion> suggestions, DateTime today)
        {
            try
            {
                // Prefer per-user secure key, then global secure key. Fall back to DB setting only if present.
                string? groqKey = null;
                if (_session?.CurrentUser != null)
                {
                    groqKey = await _secure.GetSecureForUserAsync(_session.CurrentUser.UserId, "GroqApiKey");
                }
                if (string.IsNullOrWhiteSpace(groqKey))
                    groqKey = await _secure.GetSecureAsync("GroqApiKey");
                if (string.IsNullOrWhiteSpace(groqKey))
                {
                    // last-resort: check DB setting (legacy)
                    groqKey = await _settings.GetAsync(SettingKeys.GroqApiKey);
                }
                if (string.IsNullOrWhiteSpace(groqKey)) return;

                // Check 24-hour cache
                var lastCallStr = await _settings.GetAsync(SettingKeys.LastAIInsightTime);
                var cachedJson = await _settings.GetAsync(SettingKeys.LastAIInsightCache);

                if (!string.IsNullOrWhiteSpace(lastCallStr) &&
                    DateTime.TryParse(lastCallStr, out var lastCall) &&
                    (DateTime.UtcNow - lastCall).TotalHours < 24 &&
                    !string.IsNullOrWhiteSpace(cachedJson))
                {
                    ApplyCachedInsights(suggestions, cachedJson);
                    return;
                }

                // Build top-10 list
                var top10 = suggestions.Take(10).ToList();
                var productList = string.Join("\n", top10.Select((s, i) =>
                    $"{i + 1}. {s.Product.Name}: Current Stock={s.CurrentStock}, " +
                    $"Projected Monthly Demand={s.ProjectedMonthlyDemand}, " +
                    $"Same Period Last Year={s.SamePeriodLastYearSales}, " +
                    $"Suggested Order={s.RecommendedOrderQty}"));

                var userMessage = $"Here are this store's top reorder needs based on last year's same-period " +
                    $"sales vs current stock. Today is {today:dd MMMM yyyy}.\n\n{productList}\n\n" +
                    $"Generate a brief insight for each, mentioning any seasonal or calendar patterns " +
                    $"(e.g., upcoming Eid, winter flu season, monsoon, summer heat-related medicines). " +
                    $"Respond with a JSON array of objects: [{{\"product\": \"name\", \"insight\": \"...\"}}, ...]. " +
                    $"Keep each insight to 2-3 sentences max. Roman Urdu is fine.";

                var requestBody = new
                {
                    model = "llama-3.3-70b-versatile",
                    messages = new[]
                    {
                        new { role = "system", content = "You are a pharmacy inventory advisor for a medical store in Pakistan. Analyze the sales trends and generate brief, actionable reorder recommendations in plain Urdu-English (Roman Urdu is fine). Be specific about product names, quantities, and seasonal reasoning. Keep each recommendation to 2-3 sentences max. Always respond with valid JSON only." },
                        new { role = "user", content = userMessage }
                    },
                    temperature = 0.7,
                    max_tokens = 1500
                };

                using var request = new HttpRequestMessage(HttpMethod.Post,
                    "https://api.groq.com/openai/v1/chat/completions");
                request.Headers.Add("Authorization", $"Bearer {groqKey}");
                request.Content = new StringContent(
                    JsonSerializer.Serialize(requestBody), Encoding.UTF8, "application/json");

                using var cts = new System.Threading.CancellationTokenSource(TimeSpan.FromSeconds(30));
                var response = await _http.SendAsync(request, cts.Token);

                if (!response.IsSuccessStatusCode) return;

                var responseJson = await response.Content.ReadAsStringAsync();
                using var doc = JsonDocument.Parse(responseJson);
                var content = doc.RootElement
                    .GetProperty("choices")[0]
                    .GetProperty("message")
                    .GetProperty("content")
                    .GetString() ?? "";

                // Cache the raw content
                await _settings.SetAsync(SettingKeys.LastAIInsightTime, DateTime.UtcNow.ToString("O"));
                await _settings.SetAsync(SettingKeys.LastAIInsightCache, content);

                ApplyCachedInsights(suggestions, content);
            }
            catch
            {
                // Graceful fallback — Business Rule 7: AI is cosmetic, never break on error
            }
        }

        private static void ApplyCachedInsights(List<ReorderSuggestion> suggestions, string json)
        {
            try
            {
                // Extract JSON array from the content (may have markdown code fences)
                var start = json.IndexOf('[');
                var end = json.LastIndexOf(']');
                if (start < 0 || end < 0) return;
                json = json[start..(end + 1)];

                using var doc = JsonDocument.Parse(json);
                foreach (var item in doc.RootElement.EnumerateArray())
                {
                    var productName = item.GetProperty("product").GetString()?.ToLower();
                    var insight = item.GetProperty("insight").GetString();
                    if (productName == null || insight == null) continue;

                    var match = suggestions.FirstOrDefault(s =>
                        s.Product.Name.ToLower().Contains(productName) ||
                        productName.Contains(s.Product.Name.ToLower()));
                    if (match != null)
                        match.AiInsight = insight;
                }
            }
            catch
            {
                // Ignore parse errors — AI content is optional
            }
        }
    }
}

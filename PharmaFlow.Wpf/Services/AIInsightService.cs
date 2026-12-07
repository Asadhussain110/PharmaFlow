using System;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Newtonsoft.Json;
using PharmaFlow.Wpf.Data;

namespace PharmaFlow.Wpf.Services
{
    public class AIInsightService : IAIInsightService
    {
        private readonly AppDbContext _db;
        private readonly HttpClient _http;

        private readonly ISecureSettingsService _secure;
        private readonly ICurrentUserSession _session;

        public AIInsightService(AppDbContext db, ISecureSettingsService secure, ICurrentUserSession session)
        {
            _db = db;
            _secure = secure;
            _session = session;
            _http = new HttpClient();
        }

        public async Task<string?> GetCachedInsightAsync()
        {
            var setting = await _db.AppSettings.FindAsync("AiInsightCache");
            return setting?.Value;
        }

        public async Task<string?> RunDailyInsightAsync()
        {
            // Build rule-based top 10 reorder list
            var now = DateTime.UtcNow;
            var thirtyDaysAgo = now.AddDays(-30);
            var lastYearFrom = now.AddYears(-1).AddDays(-15);
            var lastYearTo = now.AddYears(-1).AddDays(15);

            var products = await _db.Products.Include(p => p.Batches).ToListAsync();

            var list = products.Select(p =>
            {
                var currentStock = p.Batches?.Where(b => b.IsActive && b.ExpiryDate > now).Sum(b => b.QuantityInStock) ?? 0;
                var last30 = _db.SaleItems.Include(si => si.Sale).Where(si => si.ProductId == p.ProductId && si.Sale!.SaleDate >= thirtyDaysAgo).Sum(si => (int?)si.QuantityDispensed) ?? 0;
                var samePeriodLastYear = _db.SaleItems.Include(si => si.Sale).Where(si => si.ProductId == p.ProductId && si.Sale!.SaleDate >= lastYearFrom && si.Sale.SaleDate <= lastYearTo).Sum(si => (int?)si.QuantityDispensed) ?? 0;
                var projected = Math.Max(samePeriodLastYear, (int)Math.Ceiling(last30 * 1.1));
                var recommended = Math.Max(0, projected - currentStock);
                double daysOfStockLeft = 0;
                if (last30 > 0) daysOfStockLeft = currentStock / (last30 / 30.0);
                return new
                {
                    Product = p,
                    CurrentStock = currentStock,
                    Last30 = last30,
                    SamePeriodLastYear = samePeriodLastYear,
                    Projected = projected,
                    Recommended = recommended,
                    DaysOfStockLeft = daysOfStockLeft
                };
            })
            .OrderBy(x => x.DaysOfStockLeft == 0 ? double.MaxValue : x.DaysOfStockLeft)
            .ThenByDescending(x => x.Recommended)
            .Take(10)
            .ToList();

            // Prepare prompt
            var system = "You are a pharmacy inventory advisor for a medical store in Pakistan. Analyze sales trends and generate brief, actionable reorder recommendations in plain Urdu-English (Roman Urdu is fine). Keep each recommendation to 2–3 sentences max.";
            var userSb = new StringBuilder();
            userSb.AppendLine($"Date: {now:yyyy-MM-dd}");
            userSb.AppendLine("Top 10 reorder candidates:");
            foreach (var item in list)
            {
                userSb.AppendLine($"- {item.Product.Name} | CurrentStock: {item.CurrentStock} | Projected: {item.Projected} | SamePeriodLastYear: {item.SamePeriodLastYear}");
            }

            string? apiKey = null;
            // Prefer per-app-user key if available
            if (_session?.CurrentUser != null)
            {
                apiKey = await _secure.GetSecureForUserAsync(_session.CurrentUser.UserId, "GroqApiKey");
            }
            if (string.IsNullOrWhiteSpace(apiKey))
            {
                apiKey = await _secure.GetSecureAsync("GroqApiKey");
            }
            if (string.IsNullOrWhiteSpace(apiKey))
            {
                // No key configured: return rule-based summary only
                var summary = string.Join("\n", list.Select(i => $"{i.Product.Name}: recommend {i.Recommended} units (stock {i.CurrentStock})"));
                return summary;
            }

            // Choose model for daily run: llama3-8b-8192 (fast, high quota)
            var model = "llama3-8b-8192";

            var body = new
            {
                model,
                messages = new[] {
                    new { role = "system", content = system },
                    new { role = "user", content = userSb.ToString() }
                }
            };

            var req = new HttpRequestMessage(HttpMethod.Post, "https://api.groq.com/openai/v1/chat/completions");
            req.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", apiKey);
            req.Content = new StringContent(JsonConvert.SerializeObject(body), Encoding.UTF8, "application/json");

            try
            {
                var resp = await _http.SendAsync(req);
                if (!resp.IsSuccessStatusCode)
                {
                    // fallback to rule-based summary
                    var summary = string.Join("\n", list.Select(i => $"{i.Product.Name}: recommend {i.Recommended} units (stock {i.CurrentStock})"));
                    return summary;
                }

                var text = await resp.Content.ReadAsStringAsync();
                // store raw response in cache
                var cacheSetting = await _db.AppSettings.FindAsync("AiInsightCache");
                if (cacheSetting != null)
                {
                    cacheSetting.Value = text;
                }
                var lastAt = await _db.AppSettings.FindAsync("LastAiInsightAt");
                if (lastAt != null) lastAt.Value = DateTime.UtcNow.ToString("o");
                await _db.SaveChangesAsync();

                return text;
            }
            catch
            {
                var summary = string.Join("\n", list.Select(i => $"{i.Product.Name}: recommend {i.Recommended} units (stock {i.CurrentStock})"));
                return summary;
            }
        }
    }
}

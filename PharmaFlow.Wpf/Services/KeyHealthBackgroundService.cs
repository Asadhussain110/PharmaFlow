using System;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using PharmaFlow.Wpf.Models;

namespace PharmaFlow.Wpf.Services
{
    /// <summary>
    /// Periodically verifies the configured Groq API key (per-user then global) by making
    /// a lightweight authenticated probe. Results are written to AppSettings so the UI
    /// or logs can display key health. Runs once per day by default.
    /// </summary>
    public class KeyHealthBackgroundService : BackgroundService
    {
        private readonly ILogger<KeyHealthBackgroundService> _logger;
        private readonly ISecureSettingsService _secure;
        private readonly ICurrentUserSession _session;
        private readonly SettingsService _settings;
        private readonly IAuditService _audit;
        private static readonly HttpClient _http = new HttpClient();

        public KeyHealthBackgroundService(ILogger<KeyHealthBackgroundService> logger,
            ISecureSettingsService secure, ICurrentUserSession session, SettingsService settings, IAuditService audit)
        {
            _logger = logger;
            _secure = secure;
            _session = session;
            _settings = settings;
            _audit = audit;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            // initial delay before first check (allow app to finish startup)
            await Task.Delay(TimeSpan.FromSeconds(15), stoppingToken).ContinueWith(_ => { });

            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    await CheckKeyAsync(stoppingToken);
                }
                catch (OperationCanceledException) { break; }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Key health check failed");
                }

                // default interval: 24 hours
                await Task.Delay(TimeSpan.FromHours(24), stoppingToken).ContinueWith(_ => { });
            }
        }

        private async Task CheckKeyAsync(CancellationToken ct)
        {
            string? apiKey = null;
            if (_session?.CurrentUser != null)
            {
                apiKey = await _secure.GetSecureForUserAsync(_session.CurrentUser.UserId, "GroqApiKey");
            }
            if (string.IsNullOrWhiteSpace(apiKey))
                apiKey = await _secure.GetSecureAsync("GroqApiKey");

            if (string.IsNullOrWhiteSpace(apiKey))
            {
                await _settings.SetAsync(SettingKeys.LastAiKeyCheck, DateTime.UtcNow.ToString("O"));
                await _settings.SetAsync(SettingKeys.LastAiKeyStatus, "Missing");
                _logger.LogInformation("No Groq API key configured");
                return;
            }

            // perform a lightweight POST to verify key (short timeout)
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(10));

            var payload = new { model = "llama-3.3-70b-versatile", messages = new[] { new { role = "user", content = "healthcheck" } } };
            var req = new HttpRequestMessage(HttpMethod.Post, "https://api.groq.com/openai/v1/chat/completions");
            req.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", apiKey);
            req.Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");

            try
            {
                var resp = await _http.SendAsync(req, cts.Token);
                var status = resp.IsSuccessStatusCode ? "OK" : $"HTTP {((int)resp.StatusCode)}";
                await _settings.SetAsync(SettingKeys.LastAiKeyCheck, DateTime.UtcNow.ToString("O"));
                await _settings.SetAsync(SettingKeys.LastAiKeyStatus, status);
                _logger.LogInformation("Groq API key health: {status}", status);
                // audit log the health check
                var keyName = SettingKeys.GroqApiKey;
                await _audit.LogHealthCheckAsync(_session?.CurrentUser?.UserId, keyName, resp.IsSuccessStatusCode, status);
            }
            catch (Exception ex)
            {
                await _settings.SetAsync(SettingKeys.LastAiKeyCheck, DateTime.UtcNow.ToString("O"));
                await _settings.SetAsync(SettingKeys.LastAiKeyStatus, "Error");
                _logger.LogWarning(ex, "Error checking Groq API key");
                await _audit.LogHealthCheckAsync(_session?.CurrentUser?.UserId, SettingKeys.GroqApiKey, false, ex.Message);
            }
        }
    }
}

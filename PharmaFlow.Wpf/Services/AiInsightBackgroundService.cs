using Microsoft.Extensions.Hosting;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace PharmaFlow.Wpf.Services
{
    public class AiInsightBackgroundService : BackgroundService
    {
        private readonly IAIInsightService _ai;

        public AiInsightBackgroundService(IAIInsightService ai)
        {
            _ai = ai;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            // On startup, attempt to run if last run >24h
            await TryRunOnceAsync();

            // then run daily at midnight UTC (simple loop with delay)
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    await Task.Delay(TimeSpan.FromHours(24), stoppingToken);
                    await TryRunOnceAsync();
                }
                catch (TaskCanceledException) { }
            }
        }

        private async Task TryRunOnceAsync()
        {
            await _ai.RunDailyInsightAsync();
        }
    }
}

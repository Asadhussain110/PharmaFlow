using System;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using PharmaFlow.Wpf.Messages;

namespace PharmaFlow.Wpf.Services
{
    public sealed class ExpiryQuarantineBackgroundService : BackgroundService
    {
        private readonly InventoryService _inventory;
        private readonly IAuditService _audit;
        private readonly ICurrentUserSession _session;
        private readonly ILogger<ExpiryQuarantineBackgroundService> _logger;

        public ExpiryQuarantineBackgroundService(InventoryService inventory, IAuditService audit,
            ICurrentUserSession session, ILogger<ExpiryQuarantineBackgroundService> logger)
        {
            _inventory = inventory;
            _audit = audit;
            _session = session;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            await Task.Delay(TimeSpan.FromSeconds(15), stoppingToken).ContinueWith(_ => { });
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    var batches = await _inventory.QuarantineExpiredBatchesAsync();
                    foreach (var batch in batches)
                        await _audit.LogQuarantineAsync(_session.CurrentUser?.UserId,
                            _session.CurrentUser?.Username, batch.BatchId, batch.Product?.Name ?? "",
                            batch.BatchNumber, batch.ExpiryDate, batch.QuantityInStock);
                    if (batches.Count > 0)
                        WeakReferenceMessenger.Default.Send(new BatchesQuarantinedMessage(batches.Count));
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Expiry quarantine run failed");
                }

                await Task.Delay(TimeSpan.FromMinutes(60), stoppingToken).ContinueWith(_ => { });
            }
        }
    }
}
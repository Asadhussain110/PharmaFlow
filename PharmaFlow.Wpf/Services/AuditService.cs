using System;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;
using PharmaFlow.Wpf;

namespace PharmaFlow.Wpf.Services
{
    public class AuditService : IAuditService
    {
        private readonly string _path;
        private readonly object _lock = new object();
        private const long MaxBytes = 5 * 1024 * 1024; // 5 MB
        private const int MaxRotatedFiles = 3;

        public AuditService()
        {
            AppPaths.EnsureAppDataFolder();
            _path = AppPaths.AuditLogPath;
        }

        public Task LogDiscountChangeAsync(Guid? userId, string? username, decimal oldValue, decimal newValue)
            => AppendAsync(new
            {
                Timestamp = DateTime.UtcNow,
                UserId = userId,
                Username = username,
                Action = "GlobalDiscountChanged",
                OldValue = oldValue,
                NewValue = newValue
            });

        public Task LogQuarantineAsync(Guid? userId, string? username, Guid batchId, string productName,
            string batchNumber, DateTime expiryDate, int quantity)
            => AppendAsync(new
            {
                Timestamp = DateTime.UtcNow,
                UserId = userId,
                Username = username,
                Action = "BatchQuarantined",
                BatchId = batchId,
                ProductName = productName,
                BatchNumber = batchNumber,
                ExpiryDate = expiryDate,
                Quantity = quantity
            });

        public Task LogDuplicateOverrideAsync(Guid? userId, string? username, Guid matchedProductId, string reason)
            => AppendAsync(new
            {
                Timestamp = DateTime.UtcNow,
                UserId = userId,
                Username = username,
                Action = "DuplicateProductOverride",
                MatchedProductId = matchedProductId,
                Reason = reason
            });

        public async Task LogSeedEventAsync(Guid? userId, string? username, string keyName, bool success, string? details = null)
        {
            var entry = new
            {
                Timestamp = DateTime.UtcNow,
                UserId = userId,
                Username = username,
                Action = "SeedKey",
                Key = keyName,
                Success = success,
                Details = details
            };

            var line = JsonSerializer.Serialize(entry) + Environment.NewLine;
            try
            {
                lock (_lock)
                {
                    RotateIfNeeded();
                    File.AppendAllText(_path, line);
                }
            }
            catch
            {
                // swallow - auditing should not crash the app
            }
        }

        public async Task LogHealthCheckAsync(Guid? userId, string? keyName, bool success, string? details = null)
        {
            var entry = new
            {
                Timestamp = DateTime.UtcNow,
                UserId = userId,
                Username = (string?)null,
                Action = "HealthCheck",
                Key = keyName,
                Success = success,
                Details = details
            };

            var line = JsonSerializer.Serialize(entry) + Environment.NewLine;
            try
            {
                lock (_lock)
                {
                    RotateIfNeeded();
                    File.AppendAllText(_path, line);
                }
            }
            catch
            {
            }
        }

        private Task AppendAsync(object entry)
        {
            var line = JsonSerializer.Serialize(entry) + Environment.NewLine;
            try
            {
                lock (_lock)
                {
                    RotateIfNeeded();
                    File.AppendAllText(_path, line);
                }
            }
            catch
            {
            }

            return Task.CompletedTask;
        }

        private void RotateIfNeeded()
        {
            try
            {
                if (!File.Exists(_path)) return;
                var info = new FileInfo(_path);
                if (info.Length < MaxBytes) return;

                // delete oldest
                var oldest = _path + "." + MaxRotatedFiles;
                if (File.Exists(oldest))
                {
                    File.Delete(oldest);
                }

                // shift rotated files up
                for (int i = MaxRotatedFiles - 1; i >= 1; i--)
                {
                    var src = _path + "." + i;
                    var dst = _path + "." + (i + 1);
                    if (File.Exists(src))
                    {
                        File.Move(src, dst, true);
                    }
                }

                // move current to .1
                var first = _path + ".1";
                File.Move(_path, first, true);
            }
            catch
            {
                // rotation errors should not crash app; skip rotation on failure
            }
        }
    }
}

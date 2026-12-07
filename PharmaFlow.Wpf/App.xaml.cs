using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using PharmaFlow.Wpf.Data;
using PharmaFlow.Wpf.Models;
using PharmaFlow.Wpf.Repositories;
using PharmaFlow.Wpf.Services;
using PharmaFlow.Wpf.Services.Printing;
using PharmaFlow.Wpf.ViewModels;
using PharmaFlow.Wpf.Views;

namespace PharmaFlow.Wpf
{
    public partial class App : Application
    {
        private IHost? _host;
        private DispatcherTimer? _dailyBackupTimer;
        private DateTime _lastScheduledBackupDate = DateTime.MinValue;

        // App.CurrentUser: the ONLY permitted static accessor (session identity)
        // All other access must go through constructor-injected ICurrentUserSession.
        public static ICurrentUserSession? CurrentUserSession { get; private set; }

        protected override async void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            AppPaths.EnsureAppDataFolder();
            var dbPath = AppPaths.DatabasePath;

            _host = Host.CreateDefaultBuilder()
                .ConfigureServices(services =>
                {
                    // ── Database — Singleton for single-PC pharmacy app ────────────
                    services.AddDbContext<AppDbContext>(opts =>
                        opts.UseSqlite($"Data Source={dbPath}"),
                        ServiceLifetime.Singleton);

                    // ── Repositories (Rule 2: one per aggregate root) ──────────────
                    services.AddSingleton<IProductRepository, ProductRepository>();
                    services.AddSingleton<IBatchRepository, BatchRepository>();
                    services.AddSingleton<ISaleRepository, SaleRepository>();
                    services.AddSingleton<ICustomerRepository, CustomerRepository>();
                    services.AddSingleton<ISupplierRepository, SupplierRepository>();
                    services.AddSingleton<IPurchaseOrderRepository, PurchaseOrderRepository>();

                    // ── Session (Rule 5: no service locator) ──────────────────────
                    services.AddSingleton<ICurrentUserSession, CurrentUserSession>();

                    // ── Services ──────────────────────────────────────────────────
                    services.AddSingleton<SettingsService>();
                    services.AddSingleton<InventoryService>();
                    services.AddSingleton<SalesService>();
                    services.AddSingleton<ReportService>();
                    services.AddSingleton<TrendService>();
                    services.AddSingleton<IGoogleDriveBackupService, GoogleDriveBackupService>();
                    services.AddSingleton<WebSocketServerService>();
                    services.AddSingleton<IDialogService, DialogService>();
                    services.AddSingleton<PurchaseOrderService>();

                    // Secure settings: prefer Windows Credential Manager with DPAPI file fallback
                    services.AddSingleton<FileProtectedSecureSettingsService>();
                    services.AddSingleton<ISecureSettingsService, WindowsCredentialManagerSecureSettingsService>();
                    // Background health-check for API key
                    services.AddHostedService<KeyHealthBackgroundService>();
                    services.AddHostedService<ExpiryQuarantineBackgroundService>();
                    // Audit logging (file-backed)
                    services.AddSingleton<IAuditService, AuditService>();

                    // ── Receipt Rendering (Rule 4: factory pattern) ───────────────
                    services.AddSingleton<ReceiptPrinter>();
                    services.AddSingleton<IReceiptRendererFactory, ReceiptRendererFactory>();

                    // ── ViewModels ────────────────────────────────────────────────
                    services.AddSingleton<LoginViewModel>();
                    services.AddSingleton<DashboardViewModel>();
                    services.AddSingleton<SaleViewModel>();
                    services.AddSingleton<InwardViewModel>();
                    services.AddSingleton<InventoryViewModel>();
                    services.AddSingleton<ReportsViewModel>();
                    services.AddSingleton<ReorderViewModel>();
                    services.AddSingleton<UdhaarViewModel>();
                    services.AddSingleton<SettingsViewModel>();
                    services.AddSingleton<PurchaseOrderViewModel>();
                    services.AddSingleton<MainViewModel>();

                    // ── Dialogs (transient) ───────────────────────────────────────
                    services.AddTransient<NewProductViewModel>();
                    services.AddTransient<NewCustomerViewModel>();
                    services.AddTransient<ChangePasswordViewModel>();
                    services.AddTransient<NewPurchaseOrderViewModel>();
                    services.AddTransient<Views.Dialogs.NewProductWindow>();
                    services.AddTransient<Views.Dialogs.NewCustomerWindow>();
                    services.AddTransient<Views.Dialogs.ChangePasswordWindow>();
                    services.AddTransient<Views.Dialogs.SeedKeyWindow>();
                    services.AddTransient<Views.Dialogs.ReceivePurchaseOrderWindow>();
                    services.AddTransient<Views.Dialogs.NewPurchaseOrderWindow>();

                    // ── Windows (transient — new instance each time) ──────────────
                    services.AddTransient<LoginWindow>();
                    services.AddTransient<MainWindow>();
                })
                .Build();

            await _host.StartAsync();

            // Expose session singleton for LoginWindow to call SetUser after login
            CurrentUserSession = _host.Services.GetRequiredService<ICurrentUserSession>();

            // Run EF Core migrations
            var db = _host.Services.GetRequiredService<AppDbContext>();
            await db.Database.MigrateAsync();

            // Start WebSocket scanner server (non-fatal if port already in use)
            var wsServer = _host.Services.GetRequiredService<WebSocketServerService>();
            try
            {
                wsServer.Start();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"WebSocket startup error: {ex}");
                // Surface later via MainViewModel / Settings status using wsServer.LastError
            }

            // Silently check Google Drive connection (token refresh if present)
            try
            {
                var backup = _host.Services.GetRequiredService<IGoogleDriveBackupService>();
                await backup.IsConnectedAsync();
            }
            catch { }

            StartDailyBackupTimer();

            // Show login window
            var loginWindow = _host.Services.GetRequiredService<LoginWindow>();
            loginWindow.Show();
        }

        private void StartDailyBackupTimer()
        {
            _dailyBackupTimer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(1) };
            _dailyBackupTimer.Tick += async (_, _) =>
            {
                var now = DateTime.Now;
                if (now.Hour != 23 || now.Minute != 30)
                    return;
                if (_lastScheduledBackupDate.Date == now.Date)
                    return;

                _lastScheduledBackupDate = now.Date;
                await TryScheduledBackupAsync().ConfigureAwait(true);
            };
            _dailyBackupTimer.Start();
        }

        private async Task TryScheduledBackupAsync()
        {
            try
            {
                if (_host == null) return;

                var backup = _host.Services.GetRequiredService<IGoogleDriveBackupService>();
                var settings = _host.Services.GetRequiredService<SettingsService>();

                if (!await backup.IsConnectedAsync())
                    return;

                var lastStr = await settings.GetAsync(SettingKeys.LastBackupTimestamp);
                if (!string.IsNullOrWhiteSpace(lastStr)
                    && DateTime.TryParse(lastStr, null,
                        System.Globalization.DateTimeStyles.RoundtripKind, out var last)
                    && last.Date == DateTime.UtcNow.Date)
                {
                    return; // already backed up today
                }

                await backup.BackupAsync();
            }
            catch { }
        }

        protected override async void OnExit(ExitEventArgs e)
        {
            _dailyBackupTimer?.Stop();

            try
            {
                if (_host != null)
                {
                    var backupService = _host.Services.GetRequiredService<IGoogleDriveBackupService>();
                    var settings = _host.Services.GetRequiredService<SettingsService>();
                    var isConnected = await backupService.IsConnectedAsync();

                    if (isConnected)
                    {
                        var lastStr = await settings.GetAsync(SettingKeys.LastBackupTimestamp);
                        var needsBackup = true;
                        if (!string.IsNullOrWhiteSpace(lastStr)
                            && DateTime.TryParse(lastStr, null,
                                System.Globalization.DateTimeStyles.RoundtripKind, out var lastBackup))
                        {
                            needsBackup = lastBackup < DateTime.UtcNow.AddHours(-12);
                        }

                        if (needsBackup)
                        {
                            var success = await backupService.BackupAsync();
                            if (!success)
                            {
                                // Non-blocking toast for 5 seconds, then continue exit
                                var toast = new Window
                                {
                                    Title = "PharmaFlow",
                                    Width = 420,
                                    Height = 110,
                                    WindowStartupLocation = WindowStartupLocation.CenterScreen,
                                    WindowStyle = WindowStyle.ToolWindow,
                                    ResizeMode = ResizeMode.NoResize,
                                    Topmost = true,
                                    ShowInTaskbar = false,
                                    Content = new System.Windows.Controls.Border
                                    {
                                        Padding = new Thickness(16),
                                        Child = new System.Windows.Controls.TextBlock
                                        {
                                            Text = "Backup to Google Drive failed. Data is saved locally.",
                                            TextWrapping = TextWrapping.Wrap,
                                            VerticalAlignment = VerticalAlignment.Center
                                        }
                                    }
                                };
                                toast.Show();
                                await Task.Delay(5000);
                                try { toast.Close(); } catch { }
                            }
                        }
                    }
                }
            }
            catch { }

            if (_host != null)
            {
                await _host.StopAsync(TimeSpan.FromSeconds(5));
                _host.Dispose();
            }

            base.OnExit(e);
        }
    }
}

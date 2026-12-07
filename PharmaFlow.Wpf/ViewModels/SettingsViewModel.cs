using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PharmaFlow.Wpf.Models;
using PharmaFlow.Wpf.Services;

namespace PharmaFlow.Wpf.ViewModels
{
    public partial class SettingsViewModel : ViewModelBase
    {
        private readonly SettingsService _settings;
        private readonly IGoogleDriveBackupService _googleDriveService;
        private readonly WebSocketServerService _wsServer;
        private readonly ReceiptPrinter _printer;
        private readonly IDialogService _dialogs;
        private readonly ISecureSettingsService _secureSettings;
        private readonly ICurrentUserSession _session;
        private readonly System.Net.Http.HttpClient _http;
        private readonly IAuditService _audit;

        [ObservableProperty] private bool _canSeed;

        [ObservableProperty] private string _storeName = string.Empty;
        [ObservableProperty] private string _storeAddress = string.Empty;
        [ObservableProperty] private string _storePhone = string.Empty;
        [ObservableProperty] private string _storeId = string.Empty;
        [ObservableProperty] private string _groqApiKey = string.Empty;
        [ObservableProperty] private int _expiryAlert1 = 30;
        [ObservableProperty] private int _expiryAlert2 = 60;
        [ObservableProperty] private int _expiryAlert3 = 90;
        [ObservableProperty] private int _defaultReorderLevel = 10;

        [ObservableProperty] private string _selectedPrinter = string.Empty;
        [ObservableProperty] private List<string> _availablePrinters = new();

        [ObservableProperty] private string _pairingUrl = string.Empty;
        [ObservableProperty] private string _localIpAddress = string.Empty;
        [ObservableProperty] private string _scannerServerStatus = string.Empty;
        [ObservableProperty] private string _lanAddressesHint = string.Empty;

        [ObservableProperty] private string _statusMessage = string.Empty;
        [ObservableProperty] private bool _hasStatus;

        // Google Drive backup
        [ObservableProperty] private string? _connectedGoogleEmail;
        [ObservableProperty] private bool _isGoogleConnected;
        [ObservableProperty] private bool _isBackingUp;
        [ObservableProperty] private bool _isRestoring;
        [ObservableProperty] private string? _backupStatusMessage;
        [ObservableProperty] private string _lastBackupDisplay = "Never";

        public SettingsViewModel(
            SettingsService settings,
            IGoogleDriveBackupService googleDriveService,
            WebSocketServerService wsServer,
            ReceiptPrinter printer,
            ISecureSettingsService secureSettings,
            IDialogService dialogs,
            ICurrentUserSession session,
            IAuditService audit)
        {
            _settings = settings;
            _googleDriveService = googleDriveService;
            _wsServer = wsServer;
            _printer = printer;
            _secureSettings = secureSettings;
            _dialogs = dialogs;
            _session = session;
            _http = new System.Net.Http.HttpClient();
            _audit = audit;
        }

        [RelayCommand]
        public async Task LoadAsync()
        {
            SetBusy("Loading settings...");
            try
            {
                StoreName = await _settings.GetAsync(SettingKeys.StoreName, "My Pharmacy");
                StoreAddress = await _settings.GetAsync(SettingKeys.StoreAddress);
                StorePhone = await _settings.GetAsync(SettingKeys.StorePhone);
                StoreId = await _settings.GetAsync(SettingKeys.StoreId, Guid.NewGuid().ToString());
                GroqApiKey = await _settings.GetAsync(SettingKeys.GroqApiKey);
                ExpiryAlert1 = await _settings.GetIntAsync(SettingKeys.ExpiryAlertDays1, 30);
                ExpiryAlert2 = await _settings.GetIntAsync(SettingKeys.ExpiryAlertDays2, 60);
                ExpiryAlert3 = await _settings.GetIntAsync(SettingKeys.ExpiryAlertDays3, 90);
                DefaultReorderLevel = await _settings.GetIntAsync(SettingKeys.DefaultReorderLevel, 10);
                SelectedPrinter = await _settings.GetAsync(SettingKeys.SelectedPrinter);

                AvailablePrinters = _printer.GetInstalledPrinters();

                RefreshPairingInfo();

                CanSeed = _session?.IsAdmin ?? false;

                IsGoogleConnected = await _googleDriveService.IsConnectedAsync();
                ConnectedGoogleEmail = IsGoogleConnected
                    ? await _googleDriveService.GetConnectedEmailAsync()
                    : null;

                await RefreshLastBackupDisplayAsync();
            }
            finally
            {
                SetIdle();
            }
        }

        [RelayCommand]
        public async Task SaveAsync()
        {
            SetBusy("Saving...");
            try
            {
                await _settings.SetAsync(SettingKeys.StoreName, StoreName);
                await _settings.SetAsync(SettingKeys.StoreAddress, StoreAddress);
                await _settings.SetAsync(SettingKeys.StorePhone, StorePhone);
                await _settings.SetAsync(SettingKeys.ExpiryAlertDays1, ExpiryAlert1.ToString());
                await _settings.SetAsync(SettingKeys.ExpiryAlertDays2, ExpiryAlert2.ToString());
                await _settings.SetAsync(SettingKeys.ExpiryAlertDays3, ExpiryAlert3.ToString());
                await _settings.SetAsync(SettingKeys.DefaultReorderLevel, DefaultReorderLevel.ToString());
                await _settings.SetAsync(SettingKeys.SelectedPrinter, SelectedPrinter);

                ShowStatus("Settings saved successfully.");
            }
            finally
            {
                SetIdle();
            }
        }

        [RelayCommand]
        public async Task ConnectGoogleDriveAsync()
        {
            BackupStatusMessage = null;
            SetBusy("Connecting to Google Drive...");
            try
            {
                var ok = await _googleDriveService.AuthorizeAsync();
                if (!ok)
                {
                    IsGoogleConnected = false;
                    ConnectedGoogleEmail = null;
                    BackupStatusMessage = "❌ Google Drive connection cancelled or failed.";
                    return;
                }

                ConnectedGoogleEmail = await _googleDriveService.GetConnectedEmailAsync();
                IsGoogleConnected = true;
                BackupStatusMessage = "Connected to Google Drive.";
            }
            finally
            {
                SetIdle();
            }
        }

        [RelayCommand]
        public async Task DisconnectGoogleDriveAsync()
        {
            await _googleDriveService.DisconnectAsync();
            ConnectedGoogleEmail = null;
            IsGoogleConnected = false;
            BackupStatusMessage = "Disconnected from Google Drive.";
        }

        [RelayCommand]
        public async Task BackupNowAsync()
        {
            if (!IsGoogleConnected) return;

            IsBackingUp = true;
            BackupStatusMessage = null;
            try
            {
                var success = await _googleDriveService.BackupAsync();
                BackupStatusMessage = success
                    ? "Backup successful"
                    : "❌ Backup failed. Check your internet connection.";
                if (success)
                    await RefreshLastBackupDisplayAsync();
            }
            finally
            {
                IsBackingUp = false;
            }
        }

        [RelayCommand]
        public async Task RestoreFromDriveAsync()
        {
            if (!IsGoogleConnected) return;

            var confirmed = MessageBox.Show(
                "This will replace all local data with the latest cloud backup.\nThis cannot be undone. Continue?",
                "Restore from Google Drive",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning) == MessageBoxResult.Yes;

            if (!confirmed) return;

            IsRestoring = true;
            BackupStatusMessage = null;
            try
            {
                var success = await _googleDriveService.RestoreAsync();
                BackupStatusMessage = success
                    ? "Restore successful. Please restart PharmaFlow."
                    : "❌ Restore failed.";
            }
            finally
            {
                IsRestoring = false;
            }
        }

        [RelayCommand]
        public async Task SeedAndVerifyAsync()
        {
            SetBusy("Seeding API key...");
            try
            {
                var result = await _dialogs.ShowSeedKeyDialogAsync();
                if (!result.Confirmed || string.IsNullOrEmpty(result.Secret))
                {
                    ShowStatus("Seed cancelled.");
                    return;
                }

                var keyName = SettingKeys.GroqApiKey;
                if (result.StoreAsGlobal)
                {
                    await _secureSettings.SetSecureAsync(keyName, result.Secret);
                }
                else
                {
                    var userGuid = App.CurrentUserSession?.CurrentUser?.UserId;
                    if (userGuid == null || userGuid == Guid.Empty)
                        await _secureSettings.SetSecureAsync(keyName, result.Secret);
                    else
                        await _secureSettings.SetSecureForUserAsync(userGuid.Value, keyName, result.Secret);
                }

                _http.DefaultRequestHeaders.Authorization =
                    new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", result.Secret);
                _http.DefaultRequestHeaders.Accept.Clear();
                _http.DefaultRequestHeaders.Accept.Add(
                    new System.Net.Http.Headers.MediaTypeWithQualityHeaderValue("application/json"));
                var url = "https://api.groq.com/openai/v1/chat/completions";
                var payload = new
                {
                    model = "llama-3.3-70b-versatile",
                    messages = new[] { new { role = "user", content = "Hello" } }
                };
                var json = System.Text.Json.JsonSerializer.Serialize(payload);
                using var content = new System.Net.Http.StringContent(json, System.Text.Encoding.UTF8, "application/json");
                var resp = await _http.PostAsync(url, content);
                if (resp.IsSuccessStatusCode)
                {
                    ShowStatus("API key seeded and verified successfully.");
                    await _audit.LogSeedEventAsync(
                        App.CurrentUserSession?.CurrentUser?.UserId,
                        App.CurrentUserSession?.CurrentUser?.Username,
                        keyName, true, "Verified HTTP 200");
                }
                else
                {
                    ShowStatus($"Seeded but verification failed: HTTP {(int)resp.StatusCode}");
                    await _audit.LogSeedEventAsync(
                        App.CurrentUserSession?.CurrentUser?.UserId,
                        App.CurrentUserSession?.CurrentUser?.Username,
                        keyName, false, $"HTTP {(int)resp.StatusCode}");
                }
            }
            catch (Exception ex)
            {
                ShowStatus("Seed/verify error: " + ex.Message);
                await _audit.LogSeedEventAsync(
                    App.CurrentUserSession?.CurrentUser?.UserId,
                    App.CurrentUserSession?.CurrentUser?.Username,
                    SettingKeys.GroqApiKey, false, ex.Message);
            }
            finally
            {
                SetIdle();
            }
        }

        [RelayCommand]
        public void RefreshPairingInfo()
        {
            LocalIpAddress = WebSocketServerService.GetLocalIpAddress();
            var port = _wsServer.Port > 0 ? _wsServer.Port : WebSocketServerService.DefaultPort;
            PairingUrl = $"pharmaflow://{LocalIpAddress}:{port}";

            var candidates = WebSocketServerService.GetCandidateLanAddresses();
            LanAddressesHint = candidates.Count <= 1
                ? string.Empty
                : "Other LAN IPs on this PC: " + string.Join(", ", candidates.Where(a => a != LocalIpAddress));

            if (_wsServer.IsConnected)
                ScannerServerStatus = $"Phone connected ({_wsServer.ConnectedClientIp})";
            else if (_wsServer.IsListening)
                ScannerServerStatus = $"Listening on port {port} — ready for scanner app";
            else
                ScannerServerStatus = string.IsNullOrWhiteSpace(_wsServer.LastError)
                    ? "Scanner server is not running"
                    : $"Scanner server failed: {_wsServer.LastError}";
        }

        [RelayCommand]
        public void RestartScannerServer()
        {
            try
            {
                _wsServer.Restart();
                RefreshPairingInfo();
                ShowStatus("Scanner server restarted.");
            }
            catch (Exception ex)
            {
                RefreshPairingInfo();
                ShowStatus("Could not restart scanner server: " + ex.Message);
            }
        }

        private async Task RefreshLastBackupDisplayAsync()
        {
            var lastStr = await _settings.GetAsync(SettingKeys.LastBackupTimestamp);
            if (string.IsNullOrWhiteSpace(lastStr) || !DateTime.TryParse(lastStr, null,
                    System.Globalization.DateTimeStyles.RoundtripKind, out var last))
            {
                LastBackupDisplay = "Never";
                return;
            }

            var local = last.ToLocalTime();
            LastBackupDisplay = local.ToString("d MMM yyyy, h:mm tt");
        }

        private void ShowStatus(string msg)
        {
            StatusMessage = msg;
            HasStatus = true;
        }
    }
}

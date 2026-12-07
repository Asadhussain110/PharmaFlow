using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Google.Apis.Auth.OAuth2;
using Google.Apis.Auth.OAuth2.Flows;
using Google.Apis.Auth.OAuth2.Responses;
using Google.Apis.Drive.v3;
using Google.Apis.Services;
using Google.Apis.Upload;
using Google.Apis.Util.Store;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using PharmaFlow.Wpf;
using PharmaFlow.Wpf.Data;
using PharmaFlow.Wpf.Models;
using DriveFile = Google.Apis.Drive.v3.Data.File;

namespace PharmaFlow.Wpf.Services
{
    public interface IGoogleDriveBackupService
    {
        Task<bool> IsConnectedAsync();
        Task<bool> AuthorizeAsync();
        Task DisconnectAsync();
        Task<string?> GetConnectedEmailAsync();
        Task<bool> BackupAsync();
        Task<bool> RestoreAsync();
    }

    public sealed class GoogleDriveBackupService : IGoogleDriveBackupService
    {
        private const string BackupFolderName = "PharmaFlow Backups";
        private const string ResourceName = "PharmaFlow.Wpf.google_credentials.json";

        private static readonly string[] Scopes = { DriveService.Scope.DriveFile };

        private readonly AppDbContext _db;
        private readonly SettingsService _settings;

        private DriveService? _driveService;
        private string? _cachedEmail;

        public GoogleDriveBackupService(AppDbContext db, SettingsService settings)
        {
            _db = db;
            _settings = settings;
        }

        /// <summary>
        /// FileDataStore uses this as a folder (full path). Token files live inside it.
        /// </summary>
        private static string TokenStorePath => AppPaths.TokenPath;

        private static string DbPath => AppPaths.DatabasePath;

        private static bool TokenExists()
        {
            if (!Directory.Exists(TokenStorePath))
                return false;

            // Google FileDataStore names the token file after the key ("user")
            var tokenFile = Path.Combine(
                TokenStorePath,
                "Google.Apis.Auth.OAuth2.Responses.TokenResponse-user");
            return File.Exists(tokenFile);
        }

        public async Task<bool> IsConnectedAsync()
        {
            if (!TokenExists())
            {
                _driveService = null;
                _cachedEmail = null;
                return false;
            }

            try
            {
                await EnsureDriveServiceAsync(openBrowserIfNeeded: false).ConfigureAwait(false);
                return _driveService != null;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[GoogleDrive] IsConnectedAsync failed: {ex.Message}");
                _driveService = null;
                _cachedEmail = null;
                return false;
            }
        }

        public async Task<bool> AuthorizeAsync()
        {
            try
            {
                await EnsureDriveServiceAsync(openBrowserIfNeeded: true).ConfigureAwait(false);
                return _driveService != null;
            }
            catch (OperationCanceledException)
            {
                Debug.WriteLine("[GoogleDrive] AuthorizeAsync cancelled by user.");
                return false;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[GoogleDrive] AuthorizeAsync failed: {ex.Message}");
                return false;
            }
        }

        public Task DisconnectAsync()
        {
            _driveService?.Dispose();
            _driveService = null;
            _cachedEmail = null;

            try
            {
                if (Directory.Exists(TokenStorePath))
                    Directory.Delete(TokenStorePath, recursive: true);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[GoogleDrive] DisconnectAsync delete failed: {ex.Message}");
            }

            return Task.CompletedTask;
        }

        public Task<string?> GetConnectedEmailAsync()
        {
            return Task.FromResult(_driveService != null ? _cachedEmail : null);
        }

        public async Task<bool> BackupAsync()
        {
            string? tempPath = null;
            try
            {
                if (!await IsConnectedAsync().ConfigureAwait(false))
                    return false;

                if (!File.Exists(DbPath))
                    return false;

                tempPath = Path.GetTempFileName();
                File.Copy(DbPath, tempPath, overwrite: true);

                var folderId = await GetOrCreateBackupFolderAsync().ConfigureAwait(false);
                if (string.IsNullOrEmpty(folderId))
                    return false;

                var fileName = $"pharmaflow_backup_{DateTime.UtcNow:yyyy-MM-dd}.db";
                var existingId = await FindFileInFolderAsync(folderId, fileName).ConfigureAwait(false);

                await using (var stream = new FileStream(tempPath, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    if (!string.IsNullOrEmpty(existingId))
                    {
                        var updateMeta = new DriveFile { Name = fileName };
                        var updateRequest = _driveService!.Files.Update(updateMeta, existingId, stream, "application/octet-stream");
                        updateRequest.Fields = "id, name";
                        var updateProgress = await updateRequest.UploadAsync().ConfigureAwait(false);
                        if (updateProgress.Status != UploadStatus.Completed)
                        {
                            Debug.WriteLine($"[GoogleDrive] Backup update failed: {updateProgress.Exception?.Message}");
                            return false;
                        }
                    }
                    else
                    {
                        var createMeta = new DriveFile
                        {
                            Name = fileName,
                            Parents = new[] { folderId }
                        };
                        var createRequest = _driveService!.Files.Create(createMeta, stream, "application/octet-stream");
                        createRequest.Fields = "id, name";
                        var createProgress = await createRequest.UploadAsync().ConfigureAwait(false);
                        if (createProgress.Status != UploadStatus.Completed)
                        {
                            Debug.WriteLine($"[GoogleDrive] Backup create failed: {createProgress.Exception?.Message}");
                            return false;
                        }
                    }
                }

                await _settings.SetAsync(SettingKeys.LastBackupTimestamp, DateTime.UtcNow.ToString("O")).ConfigureAwait(false);
                await _settings.SetAsync(SettingKeys.LastBackupFileName, fileName).ConfigureAwait(false);
                return true;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[GoogleDrive] BackupAsync failed: {ex.Message}");
                return false;
            }
            finally
            {
                if (tempPath != null)
                {
                    try { File.Delete(tempPath); } catch { /* ignore */ }
                }
            }
        }

        public async Task<bool> RestoreAsync()
        {
            string? tempPath = null;
            try
            {
                if (!await IsConnectedAsync().ConfigureAwait(false))
                    return false;

                var folderId = await FindBackupFolderIdAsync().ConfigureAwait(false);
                if (string.IsNullOrEmpty(folderId))
                {
                    Debug.WriteLine("[GoogleDrive] No backups found in Google Drive");
                    return false;
                }

                var listRequest = _driveService!.Files.List();
                listRequest.Q = $"'{folderId}' in parents and trashed=false";
                listRequest.OrderBy = "createdTime desc";
                listRequest.PageSize = 1;
                listRequest.Fields = "files(id, name, createdTime)";

                var list = await listRequest.ExecuteAsync().ConfigureAwait(false);
                var latestFile = list.Files?.Count > 0 ? list.Files[0] : null;
                if (latestFile == null || string.IsNullOrEmpty(latestFile.Id))
                    return false;

                tempPath = Path.GetTempFileName();
                var downloadRequest = _driveService.Files.Get(latestFile.Id);
                await using (var tempStream = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    await downloadRequest.DownloadAsync(tempStream).ConfigureAwait(false);
                }

                // Close SQLite (singleton DbContext) so the file can be replaced
                await _db.Database.CloseConnectionAsync().ConfigureAwait(false);
                SqliteConnection.ClearAllPools();

                Directory.CreateDirectory(Path.GetDirectoryName(DbPath)!);
                File.Copy(tempPath, DbPath, overwrite: true);

                await _db.Database.OpenConnectionAsync().ConfigureAwait(false);
                await _db.Database.MigrateAsync().ConfigureAwait(false);
                _db.ChangeTracker.Clear();

                return true;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[GoogleDrive] RestoreAsync failed: {ex.Message}");
                return false;
            }
            finally
            {
                if (tempPath != null)
                {
                    try { File.Delete(tempPath); } catch { /* ignore */ }
                }
            }
        }

        private async Task EnsureDriveServiceAsync(bool openBrowserIfNeeded)
        {
            if (_driveService != null)
                return;

            if (!openBrowserIfNeeded && !TokenExists())
                return;

            var googleSecrets = LoadClientSecrets();
            Directory.CreateDirectory(TokenStorePath);
            var dataStore = new FileDataStore(TokenStorePath, fullPath: true);

            UserCredential credential;
            if (openBrowserIfNeeded)
            {
                credential = await GoogleWebAuthorizationBroker.AuthorizeAsync(
                    googleSecrets.Secrets,
                    Scopes,
                    "user",
                    CancellationToken.None,
                    dataStore).ConfigureAwait(false);
            }
            else
            {
                // Silent: load + refresh stored token only — never open a browser
                var flow = new GoogleAuthorizationCodeFlow(new GoogleAuthorizationCodeFlow.Initializer
                {
                    ClientSecrets = googleSecrets.Secrets,
                    Scopes = Scopes,
                    DataStore = dataStore
                });

                var token = await dataStore.GetAsync<TokenResponse>("user")
                    .ConfigureAwait(false);
                if (token == null)
                    return;

                credential = new UserCredential(flow, "user", token);
                if (credential.Token.IsStale)
                {
                    var refreshed = await credential.RefreshTokenAsync(CancellationToken.None).ConfigureAwait(false);
                    if (!refreshed)
                        return;
                }
            }

            _driveService = new DriveService(new BaseClientService.Initializer
            {
                HttpClientInitializer = credential,
                ApplicationName = "PharmaFlow"
            });

            await CacheEmailAsync().ConfigureAwait(false);
        }

        private async Task CacheEmailAsync()
        {
            if (_driveService == null) return;

            try
            {
                var aboutRequest = _driveService.About.Get();
                aboutRequest.Fields = "user";
                var about = await aboutRequest.ExecuteAsync().ConfigureAwait(false);
                _cachedEmail = about.User?.EmailAddress;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[GoogleDrive] CacheEmailAsync failed: {ex.Message}");
                _cachedEmail = null;
            }
        }

        private static GoogleClientSecrets LoadClientSecrets()
        {
            var assembly = Assembly.GetExecutingAssembly();
            using var stream = assembly.GetManifestResourceStream(ResourceName)
                ?? throw new InvalidOperationException(
                    $"Embedded resource '{ResourceName}' not found. Place google_credentials.json in PharmaFlow.Wpf/.");

            return GoogleClientSecrets.FromStream(stream);
        }

        private async Task<string?> GetOrCreateBackupFolderAsync()
        {
            var existing = await FindBackupFolderIdAsync().ConfigureAwait(false);
            if (!string.IsNullOrEmpty(existing))
                return existing;

            var folderMeta = new DriveFile
            {
                Name = BackupFolderName,
                MimeType = "application/vnd.google-apps.folder"
            };
            var create = _driveService!.Files.Create(folderMeta);
            create.Fields = "id";
            var created = await create.ExecuteAsync().ConfigureAwait(false);
            return created.Id;
        }

        private async Task<string?> FindBackupFolderIdAsync()
        {
            var listRequest = _driveService!.Files.List();
            listRequest.Q =
                $"name='{BackupFolderName}' and mimeType='application/vnd.google-apps.folder' and trashed=false";
            listRequest.Spaces = "drive";
            listRequest.Fields = "files(id, name)";
            listRequest.PageSize = 1;

            var result = await listRequest.ExecuteAsync().ConfigureAwait(false);
            return result.Files?.Count > 0 ? result.Files[0].Id : null;
        }

        private async Task<string?> FindFileInFolderAsync(string folderId, string fileName)
        {
            var escapedName = fileName.Replace("'", "\\'");
            var listRequest = _driveService!.Files.List();
            listRequest.Q = $"name='{escapedName}' and '{folderId}' in parents and trashed=false";
            listRequest.Fields = "files(id, name)";
            listRequest.PageSize = 1;

            var result = await listRequest.ExecuteAsync().ConfigureAwait(false);
            return result.Files?.Count > 0 ? result.Files[0].Id : null;
        }
    }
}

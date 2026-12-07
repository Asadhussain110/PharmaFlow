using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using PharmaFlow.Wpf;

namespace PharmaFlow.Wpf.Services
{
    public class FileProtectedSecureSettingsService : ISecureSettingsService
    {
        private readonly string _secretsDir;

        public FileProtectedSecureSettingsService()
        {
            _secretsDir = AppPaths.SecretsFolder;
            Directory.CreateDirectory(_secretsDir);
        }

        private string PathFor(Guid? userId, string key)
        {
            if (userId == null)
                return Path.Combine(_secretsDir, Uri.EscapeDataString(key) + ".secret");
            return Path.Combine(_secretsDir, $"user-{userId}-{Uri.EscapeDataString(key)}.secret");
        }

        public async Task SetSecureAsync(string key, string plainText)
        {
            if (plainText == null) throw new ArgumentNullException(nameof(plainText));
            var bytes = Encoding.UTF8.GetBytes(plainText);
            var protectedBytes = ProtectedData.Protect(bytes, null, DataProtectionScope.CurrentUser);
            var base64 = Convert.ToBase64String(protectedBytes);
            var path = PathFor(null, key);
            await File.WriteAllTextAsync(path, base64);
        }

        public async Task<string?> GetSecureAsync(string key)
        {
            var path = PathFor(null, key);
            if (!File.Exists(path)) return null;
            try
            {
                var base64 = await File.ReadAllTextAsync(path);
                var protectedBytes = Convert.FromBase64String(base64);
                var bytes = ProtectedData.Unprotect(protectedBytes, null, DataProtectionScope.CurrentUser);
                return Encoding.UTF8.GetString(bytes);
            }
            catch
            {
                return null;
            }
        }

        public async Task SetSecureForUserAsync(Guid userId, string key, string plainText)
        {
            if (plainText == null) throw new ArgumentNullException(nameof(plainText));
            var bytes = Encoding.UTF8.GetBytes(plainText);
            var protectedBytes = ProtectedData.Protect(bytes, null, DataProtectionScope.CurrentUser);
            var base64 = Convert.ToBase64String(protectedBytes);
            var path = PathFor(userId, key);
            await File.WriteAllTextAsync(path, base64);
        }

        public async Task<string?> GetSecureForUserAsync(Guid userId, string key)
        {
            var path = PathFor(userId, key);
            if (!File.Exists(path)) return null;
            try
            {
                var base64 = await File.ReadAllTextAsync(path);
                var protectedBytes = Convert.FromBase64String(base64);
                var bytes = ProtectedData.Unprotect(protectedBytes, null, DataProtectionScope.CurrentUser);
                return Encoding.UTF8.GetString(bytes);
            }
            catch
            {
                return null;
            }
        }

        public Task RemoveForUserAsync(Guid userId, string key)
        {
            var path = PathFor(userId, key);
            try { if (File.Exists(path)) File.Delete(path); } catch { }
            return Task.CompletedTask;
        }
    }
}

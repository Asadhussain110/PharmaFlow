using System;
using System.Threading.Tasks;

namespace PharmaFlow.Wpf.Services
{
    public class WindowsCredentialManagerSecureSettingsService : ISecureSettingsService
    {
        private readonly FileProtectedSecureSettingsService _fallback;

        public WindowsCredentialManagerSecureSettingsService(FileProtectedSecureSettingsService fallback)
        {
            _fallback = fallback;
        }

        private static string TargetFor(Guid? userId, string key)
            => userId == null ? $"PharmaFlow:global:{key}" : $"PharmaFlow:user:{userId}:{key}";

        public Task SetSecureAsync(string key, string plainText)
        {
            var target = TargetFor(null, key);
            var ok = WindowsCredentialManager.WriteCredential(target, plainText);
            if (!ok) return _fallback.SetSecureAsync(key, plainText);
            return Task.CompletedTask;
        }

        public Task<string?> GetSecureAsync(string key)
        {
            var target = TargetFor(null, key);
            var val = WindowsCredentialManager.ReadCredential(target);
            if (val != null) return Task.FromResult<string?>(val);
            return _fallback.GetSecureAsync(key);
        }

        public Task SetSecureForUserAsync(Guid userId, string key, string plainText)
        {
            var target = TargetFor(userId, key);
            var ok = WindowsCredentialManager.WriteCredential(target, plainText);
            if (!ok) return _fallback.SetSecureForUserAsync(userId, key, plainText);
            return Task.CompletedTask;
        }

        public Task<string?> GetSecureForUserAsync(Guid userId, string key)
        {
            var target = TargetFor(userId, key);
            var val = WindowsCredentialManager.ReadCredential(target);
            if (val != null) return Task.FromResult<string?>(val);
            return _fallback.GetSecureForUserAsync(userId, key);
        }

        public Task RemoveForUserAsync(Guid userId, string key)
        {
            var target = TargetFor(userId, key);
            var ok = WindowsCredentialManager.DeleteCredential(target);
            if (!ok) return _fallback.RemoveForUserAsync(userId, key);
            return Task.CompletedTask;
        }
    }
}

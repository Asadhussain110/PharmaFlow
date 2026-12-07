using System;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PharmaFlow.Wpf.Data;

namespace PharmaFlow.Wpf.Services
{
    public interface ISecureSettingsService
    {
        Task SetSecureAsync(string key, string plainText);
        Task<string?> GetSecureAsync(string key);

        Task SetSecureForUserAsync(Guid userId, string key, string plainText);
        Task<string?> GetSecureForUserAsync(Guid userId, string key);
        Task RemoveForUserAsync(Guid userId, string key);
    }

    public class SecureSettingsService : ISecureSettingsService
    {
        private readonly AppDbContext _db;
        public SecureSettingsService(AppDbContext db)
        {
            _db = db;
        }

        public async Task SetSecureAsync(string key, string plainText)
        {
            if (plainText == null) throw new ArgumentNullException(nameof(plainText));
            var bytes = Encoding.UTF8.GetBytes(plainText);
            var protectedBytes = ProtectedData.Protect(bytes, null, DataProtectionScope.CurrentUser);
            var base64 = Convert.ToBase64String(protectedBytes);

            var setting = await _db.AppSettings.FindAsync(key);
            if (setting == null)
            {
                setting = new Models.AppSetting { Key = key, Value = base64 };
                await _db.AppSettings.AddAsync(setting);
            }
            else
            {
                setting.Value = base64;
                _db.AppSettings.Update(setting);
            }
            await _db.SaveChangesAsync();
        }

        public async Task SetSecureForUserAsync(Guid userId, string key, string plainText)
        {
            if (plainText == null) throw new ArgumentNullException(nameof(plainText));
            var bytes = Encoding.UTF8.GetBytes(plainText);
            var protectedBytes = ProtectedData.Protect(bytes, null, DataProtectionScope.CurrentUser);
            var base64 = Convert.ToBase64String(protectedBytes);

            var existing = await _db.UserSecrets.FirstOrDefaultAsync(u => u.UserId == userId && u.Key == key);
            if (existing == null)
            {
                existing = new Models.UserSecret { Id = Guid.NewGuid(), UserId = userId, Key = key, EncryptedValue = base64 };
                await _db.UserSecrets.AddAsync(existing);
            }
            else
            {
                existing.EncryptedValue = base64;
                _db.UserSecrets.Update(existing);
            }
            await _db.SaveChangesAsync();
        }

        public async Task<string?> GetSecureForUserAsync(Guid userId, string key)
        {
            var existing = await _db.UserSecrets.FirstOrDefaultAsync(u => u.UserId == userId && u.Key == key);
            if (existing == null) return null;
            try
            {
                var protectedBytes = Convert.FromBase64String(existing.EncryptedValue);
                var bytes = ProtectedData.Unprotect(protectedBytes, null, DataProtectionScope.CurrentUser);
                return Encoding.UTF8.GetString(bytes);
            }
            catch
            {
                return null;
            }
        }

        public async Task<string?> GetSecureAsync(string key)
        {
            var setting = await _db.AppSettings.FindAsync(key);
            if (setting == null || string.IsNullOrEmpty(setting.Value)) return null;
            try
            {
                var protectedBytes = Convert.FromBase64String(setting.Value);
                var bytes = ProtectedData.Unprotect(protectedBytes, null, DataProtectionScope.CurrentUser);
                return Encoding.UTF8.GetString(bytes);
            }
            catch
            {
                return null;
            }
        }

        public async Task RemoveForUserAsync(Guid userId, string key)
        {
            var existing = await _db.UserSecrets.FirstOrDefaultAsync(u => u.UserId == userId && u.Key == key);
            if (existing != null)
            {
                _db.UserSecrets.Remove(existing);
                await _db.SaveChangesAsync();
            }
        }
    }
}

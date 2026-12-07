using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using PharmaFlow.Wpf.Data;
using PharmaFlow.Wpf.Models;
using System.Globalization;

namespace PharmaFlow.Wpf.Services
{
    /// <summary>
    /// Simple key-value settings service backed by the AppSettings table.
    /// </summary>
    public class SettingsService
    {
        private readonly AppDbContext _db;

        public SettingsService(AppDbContext db)
        {
            _db = db;
        }

        public async Task<string> GetAsync(string key, string defaultValue = "")
        {
            var setting = await _db.AppSettings.FindAsync(key);
            return setting?.Value ?? defaultValue;
        }

        public async Task SetAsync(string key, string value)
        {
            var setting = await _db.AppSettings.FindAsync(key);
            if (setting == null)
            {
                _db.AppSettings.Add(new AppSetting { Key = key, Value = value });
            }
            else
            {
                setting.Value = value;
                _db.AppSettings.Update(setting);
            }
            await _db.SaveChangesAsync();
        }

        public async Task<int> GetIntAsync(string key, int defaultValue = 0)
        {
            var val = await GetAsync(key);
            return int.TryParse(val, out var result) ? result : defaultValue;
        }

        public async Task<decimal> GetDecimalAsync(string key, decimal defaultValue = 0)
        {
            var value = await GetAsync(key);
            return decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out var result)
                ? result : defaultValue;
        }
    }
}

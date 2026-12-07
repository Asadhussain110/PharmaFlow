using System;
using System.Linq;
using BCrypt.Net;
using Microsoft.EntityFrameworkCore;
using PharmaFlow.Wpf.Models;

namespace PharmaFlow.Wpf.Data
{
    public static class DbInitializer
    {
        public static void Seed(AppDbContext db)
        {
            if (db.Users.Any()) return;

            var admin = new User
            {
                UserId = Guid.NewGuid(),
                Username = "admin",
                PasswordHash = BCrypt.Net.BCrypt.HashPassword("admin123"),
                Role = UserRole.Admin,
                CreatedAt = DateTime.UtcNow
            };

            db.Users.Add(admin);

            var settings = new[]
            {
                new AppSetting { Key = "StoreName", Value = "My PharmaStore" },
                new AppSetting { Key = "StoreAddress", Value = "" },
                new AppSetting { Key = "StorePhone", Value = "" },
                new AppSetting { Key = "GroqApiKey", Value = "" },
                new AppSetting { Key = "StoreId", Value = Guid.NewGuid().ToString() },
                new AppSetting { Key = "LastBackupTimestamp", Value = "" },
                new AppSetting { Key = "LastBackupFileName", Value = "" },
                new AppSetting { Key = "LastAiInsightAt", Value = "" },
                new AppSetting { Key = "AiInsightCache", Value = "" },
                new AppSetting { Key = "ThermalPrinterName", Value = "" },
                new AppSetting { Key = "ExpiryAlertDays", Value = "30,60,90" },
                new AppSetting { Key = "DefaultReorderLevel", Value = "10" },
                new AppSetting { Key = "LastUsername", Value = "" }
            };

            db.AppSettings.AddRange(settings);
            db.SaveChanges();
        }
    }
}

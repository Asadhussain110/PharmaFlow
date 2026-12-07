using System;
using System.IO;

namespace PharmaFlow.Wpf
{
    /// <summary>
    /// Single source of truth for PharmaFlow user-data paths under %AppData%\Roaming\PharmaFlow.
    /// </summary>
    public static class AppPaths
    {
        public static string AppDataFolder => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "PharmaFlow");

        public static string DatabasePath => Path.Combine(AppDataFolder, "pharmaflow.db");

        /// <summary>
        /// Folder used by Google FileDataStore for OAuth tokens (path ends with google_token.json by convention).
        /// </summary>
        public static string TokenPath => Path.Combine(AppDataFolder, "google_token.json");

        public static string SecretsFolder => Path.Combine(AppDataFolder, "secrets");

        public static string AuditLogPath => Path.Combine(AppDataFolder, "audit.log");

        public static void EnsureAppDataFolder() => Directory.CreateDirectory(AppDataFolder);
    }
}

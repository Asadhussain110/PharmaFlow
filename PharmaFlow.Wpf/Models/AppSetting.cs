namespace PharmaFlow.Wpf.Models
{
    public class AppSetting
    {
        public string Key { get; set; } = string.Empty;
        public string Value { get; set; } = string.Empty;
    }

    // Well-known setting keys as constants
    public static class SettingKeys
    {
        public const string StoreName = "StoreName";
        public const string StoreAddress = "StoreAddress";
        public const string StorePhone = "StorePhone";
        public const string StoreId = "StoreId";
        public const string GroqApiKey = "GroqApiKey";
        public const string LastBackupTimestamp = "LastBackupTimestamp";
        public const string LastBackupFileName = "LastBackupFileName";
        public const string LastAIInsightTime = "LastAIInsightTime";
        public const string LastAIInsightCache = "LastAIInsightCache";
        public const string LastAiKeyCheck = "LastAiKeyCheck";
        public const string LastAiKeyStatus = "LastAiKeyStatus";
        public const string LastUsername = "LastUsername";
        public const string ExpiryAlertDays1 = "ExpiryAlertDays1"; // default 30
        public const string ExpiryAlertDays2 = "ExpiryAlertDays2"; // default 60
        public const string ExpiryAlertDays3 = "ExpiryAlertDays3"; // default 90
        public const string DefaultReorderLevel = "DefaultReorderLevel"; // default 10
        public const string SelectedPrinter = "SelectedPrinter";
        public const string GlobalDiscountPercent = "GlobalDiscountPercent";
    }
}

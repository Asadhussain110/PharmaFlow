using System;

namespace PharmaFlow.Wpf.Models
{
    public class UserSecret
    {
        public Guid Id { get; set; }
        public Guid UserId { get; set; }
        public string Key { get; set; } = null!;
        public string EncryptedValue { get; set; } = null!;
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }
}

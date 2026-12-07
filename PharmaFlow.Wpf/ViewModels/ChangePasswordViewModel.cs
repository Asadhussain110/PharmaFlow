using System;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.EntityFrameworkCore;
using PharmaFlow.Wpf.Data;

namespace PharmaFlow.Wpf.ViewModels
{
    public partial class ChangePasswordViewModel : ViewModelBase
    {
        private readonly AppDbContext _db;
        private Guid _userId;

        [ObservableProperty] private string _errorMessage = string.Empty;
        [ObservableProperty] private bool _hasError;
        [ObservableProperty] private bool _saveSuccess;

        public ChangePasswordViewModel(AppDbContext db) => _db = db;

        public void SetUserId(Guid userId) => _userId = userId;

        public async Task SaveAsync(string newPassword, string confirmPassword)
        {
            HasError = false;
            ErrorMessage = string.Empty;
            SaveSuccess = false;

            if (string.IsNullOrWhiteSpace(newPassword) || newPassword.Length < 6)
            {
                ErrorMessage = "Password must be at least 6 characters.";
                HasError = true;
                return;
            }

            if (newPassword != confirmPassword)
            {
                ErrorMessage = "Passwords do not match.";
                HasError = true;
                return;
            }

            var user = await _db.Users.FirstOrDefaultAsync(u => u.UserId == _userId);
            if (user == null)
            {
                ErrorMessage = "User not found.";
                HasError = true;
                return;
            }

            user.PasswordHash = BCrypt.Net.BCrypt.HashPassword(newPassword);
            await _db.SaveChangesAsync();
            SaveSuccess = true;
        }
    }
}

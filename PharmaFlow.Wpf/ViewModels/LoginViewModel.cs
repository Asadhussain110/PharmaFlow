using System;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.EntityFrameworkCore;
using PharmaFlow.Wpf.Data;
using PharmaFlow.Wpf.Models;
using PharmaFlow.Wpf.Services;

namespace PharmaFlow.Wpf.ViewModels
{
    public partial class LoginViewModel : ViewModelBase
    {
        private readonly AppDbContext _db;
        private readonly SettingsService _settings;

        [ObservableProperty] private string _username = string.Empty;
        [ObservableProperty] private string _errorMessage = string.Empty;
        [ObservableProperty] private bool _hasError;
        [ObservableProperty] private bool _loginSuccess;

        public User? LoggedInUser { get; private set; }

        public LoginViewModel(AppDbContext db, SettingsService settings)
        {
            _db = db;
            _settings = settings;
        }

        public async Task InitializeAsync()
        {
            Username = await _settings.GetAsync(SettingKeys.LastUsername);
        }

        [RelayCommand]
        public async Task LoginAsync(string password)
        {
            HasError = false;
            ErrorMessage = string.Empty;

            if (string.IsNullOrWhiteSpace(Username))
            {
                ErrorMessage = "Please enter your username.";
                HasError = true;
                return;
            }

            if (string.IsNullOrWhiteSpace(password))
            {
                ErrorMessage = "Please enter your password.";
                HasError = true;
                return;
            }

            SetBusy("Authenticating...");
            try
            {
                var user = await _db.Users
                    .FirstOrDefaultAsync(u => u.Username == Username && u.IsActive);

                if (user == null || !BCrypt.Net.BCrypt.Verify(password, user.PasswordHash))
                {
                    ErrorMessage = "Invalid username or password.";
                    HasError = true;
                    return;
                }

                // Remember last username
                await _settings.SetAsync(SettingKeys.LastUsername, Username);

                LoggedInUser = user;
                LoginSuccess = true;
            }
            catch (Exception ex)
            {
                ErrorMessage = $"Login error: {ex.Message}";
                HasError = true;
            }
            finally
            {
                SetIdle();
            }
        }
    }
}

using System.Windows;
using System.Windows.Input;
using Microsoft.Extensions.DependencyInjection;
using PharmaFlow.Wpf.Services;
using PharmaFlow.Wpf.ViewModels;

namespace PharmaFlow.Wpf.Views
{
    /// <summary>
    /// LoginWindow code-behind — permitted UI wiring only:
    ///   • PasswordBox.Password read (cannot bind in XAML)
    ///   • DragMove for frameless window
    ///   • Enter-key focus transfer Username→Password
    ///   • Session SetUser after login (pure UI coordination, not business logic)
    /// </summary>
    public partial class LoginWindow : Window
    {
        private readonly LoginViewModel _vm;
        private readonly MainViewModel _mainVm;
        private readonly MainWindow _mainWindow;
        private readonly IDialogService _dialogs;

        public LoginWindow(
            LoginViewModel vm,
            MainViewModel mainVm,
            MainWindow mainWindow,
            IDialogService dialogs)
        {
            InitializeComponent();
            _vm = vm;
            _mainVm = mainVm;
            _mainWindow = mainWindow;
            _dialogs = dialogs;
            DataContext = vm;
            Loaded += async (_, _) => await vm.InitializeAsync();
        }

        private void Header_MouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.LeftButton == MouseButtonState.Pressed)
                DragMove();
        }

        private void UsernameBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
                PasswordBox.Focus();
        }

        private async void PasswordBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
                await DoLoginAsync();
        }

        private async void LoginBtn_Click(object sender, RoutedEventArgs e)
            => await DoLoginAsync();

        private async System.Threading.Tasks.Task DoLoginAsync()
        {
            await _vm.LoginCommand.ExecuteAsync(PasswordBox.Password);

            if (_vm.LoginSuccess && _vm.LoggedInUser != null)
            {
                // Prompt default admin to change password on first run
                if (_vm.LoggedInUser.Username == "admin"
                    && BCrypt.Net.BCrypt.Verify("admin123", _vm.LoggedInUser.PasswordHash))
                {
                    MessageBox.Show(
                        "You are using the default admin password.\nPlease change it now for security.",
                        "Change Password Required",
                        MessageBoxButton.OK,
                        MessageBoxImage.Warning);
                    await _dialogs.ShowChangePasswordDialogAsync(_vm.LoggedInUser.UserId);
                }

                App.CurrentUserSession!.SetUser(_vm.LoggedInUser);

                _mainVm.SetUser(_vm.LoggedInUser);
                _mainWindow.DataContext = _mainVm;
                _mainWindow.Show();
                await _mainVm.NavigateToDashboardCommand.ExecuteAsync(null);
                Close();
            }
        }
    }
}

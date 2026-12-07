using System;
using System.Windows;
using PharmaFlow.Wpf.ViewModels;

namespace PharmaFlow.Wpf.Views.Dialogs
{
    public partial class ChangePasswordWindow : Window
    {
        private readonly ChangePasswordViewModel _vm;

        public ChangePasswordWindow(ChangePasswordViewModel vm)
        {
            InitializeComponent();
            _vm = vm;
            DataContext = vm;
        }

        public void Initialize(Guid userId) => _vm.SetUserId(userId);

        private async void Save_Click(object sender, RoutedEventArgs e)
        {
            await _vm.SaveAsync(NewPasswordBox.Password, ConfirmPasswordBox.Password);
            if (_vm.SaveSuccess)
            {
                DialogResult = true;
                Close();
            }
        }
    }
}

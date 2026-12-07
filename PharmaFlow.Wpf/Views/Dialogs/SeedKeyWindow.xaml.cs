using System;
using System.Windows;

namespace PharmaFlow.Wpf.Views.Dialogs
{
    public partial class SeedKeyWindow : Window
    {
        public string? Secret { get; private set; }
        public bool StoreAsGlobal => RbGlobal.IsChecked == true;

        public SeedKeyWindow()
        {
            InitializeComponent();
        }

        private void OnSeedClick(object sender, RoutedEventArgs e)
        {
            // Read password once and clear box
            Secret = PasswordBox.Password?.Trim();
            PasswordBox.Clear();

            if (string.IsNullOrEmpty(Secret))
            {
                MessageBox.Show("Please enter a non-empty API key.", "Input Required", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            DialogResult = true;
            Close();
        }
    }
}

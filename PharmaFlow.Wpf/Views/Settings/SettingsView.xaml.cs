using System;
using System.Drawing;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using QRCoder;
using PharmaFlow.Wpf.ViewModels;

namespace PharmaFlow.Wpf.Views.Settings
{
    public partial class SettingsView : UserControl
    {
        public SettingsView()
        {
            InitializeComponent();
        }

        private async void UserControl_Loaded(object sender, RoutedEventArgs e)
        {
            if (DataContext is SettingsViewModel vm)
            {
                await vm.LoadCommand.ExecuteAsync(null);
                GeneratePairingQR(vm.PairingUrl);
                vm.PropertyChanged += (_, args) =>
                {
                    if (args.PropertyName is nameof(SettingsViewModel.PairingUrl))
                        GeneratePairingQR(vm.PairingUrl);
                };

                // Populate masked Groq key placeholder
                GroqKeyBox.Password = string.IsNullOrWhiteSpace(vm.GroqApiKey)
                    ? ""
                    : new string('•', 20); // mask existing key
            }
        }

        /// <summary>
        /// FIX (Feedback #5): Generates the pharmaflow://[IP]:5051 QR code
        /// using QRCoder and displays it as a WPF BitmapImage.
        /// </summary>
        private void GeneratePairingQR(string url)
        {
            if (string.IsNullOrWhiteSpace(url)) return;

            try
            {
                using var qrGenerator = new QRCodeGenerator();
                var qrData = qrGenerator.CreateQrCode(url, QRCodeGenerator.ECCLevel.M);
                using var qrCode = new PngByteQRCode(qrData);
                byte[] pngBytes = qrCode.GetGraphic(6); // 6px per module

                var bitmapImage = new BitmapImage();
                bitmapImage.BeginInit();
                bitmapImage.StreamSource = new System.IO.MemoryStream(pngBytes);
                bitmapImage.CacheOption = BitmapCacheOption.OnLoad;
                bitmapImage.EndInit();
                bitmapImage.Freeze();

                QrCodeImage.Source = bitmapImage;
            }
            catch
            {
                // QR generation is non-critical — fail silently
            }
        }

        private void GroqKeyBox_Changed(object sender, RoutedEventArgs e)
        {
            // Only update VM if the user actually typed (not our placeholder)
            if (DataContext is SettingsViewModel vm)
            {
                var password = GroqKeyBox.Password;
                // Don't overwrite with placeholder mask chars
                if (!password.Contains('•'))
                    vm.GroqApiKey = password;
            }
        }
    }
}

using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using System.ComponentModel;
using PharmaFlow.Wpf.ViewModels;

namespace PharmaFlow.Wpf.Views
{
    public partial class MainWindow : Window, INotifyPropertyChanged
    {
        private readonly DispatcherTimer _clockTimer;
        public DateTime CurrentDateTime { get; private set; } = DateTime.Now;
        public event PropertyChangedEventHandler? PropertyChanged;

        public MainWindow()
        {
            InitializeComponent();
            _clockTimer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(1) };
            _clockTimer.Tick += (_, _) =>
            {
                CurrentDateTime = DateTime.Now;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CurrentDateTime)));
            };
            _clockTimer.Start();
        }

        private void TitleBar_MouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.LeftButton == MouseButtonState.Pressed)
                DragMove();
        }

        private void Minimize_Click(object sender, RoutedEventArgs e)
            => WindowState = WindowState.Minimized;

        private void MaxRestore_Click(object sender, RoutedEventArgs e)
            => WindowState = WindowState == WindowState.Maximized
                ? WindowState.Normal
                : WindowState.Maximized;

        private void Close_Click(object sender, RoutedEventArgs e)
            => Close();

        /// <summary>
        /// Keyboard shortcuts: F2 New Sale, F3 Receive Stock, F5 Refresh, Ctrl+P Print, Escape
        /// </summary>
        private async void Window_KeyDown(object sender, KeyEventArgs e)
        {
            if (DataContext is not MainViewModel vm) return;

            switch (e.Key)
            {
                case Key.F2:
                    await vm.HandleF2Command.ExecuteAsync(null);
                    e.Handled = true;
                    break;
                case Key.F3:
                    await vm.HandleF3Command.ExecuteAsync(null);
                    e.Handled = true;
                    break;
                case Key.F5:
                    await vm.HandleF5Command.ExecuteAsync(null);
                    e.Handled = true;
                    break;
                case Key.P when Keyboard.Modifiers == ModifierKeys.Control:
                    await vm.HandleCtrlPCommand.ExecuteAsync(null);
                    e.Handled = true;
                    break;
                case Key.Escape:
                    // Dismiss any open overlays (handled per-view)
                    e.Handled = false;
                    break;
            }
        }
    }
}
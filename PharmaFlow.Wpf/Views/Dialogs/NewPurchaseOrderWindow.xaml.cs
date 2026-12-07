using System;
using System.Windows;
using PharmaFlow.Wpf.ViewModels;

namespace PharmaFlow.Wpf.Views.Dialogs
{
    public partial class NewPurchaseOrderWindow : Window
    {
        private readonly NewPurchaseOrderViewModel _vm;

        public NewPurchaseOrderWindow(NewPurchaseOrderViewModel vm)
        {
            InitializeComponent();
            _vm = vm ?? throw new ArgumentNullException(nameof(vm));
            DataContext = _vm;

            Loaded += async (_, _) => await _vm.LoadAsync();
            _vm.RequestClose += (_, result) =>
            {
                if (result.HasValue)
                    DialogResult = result.Value;
                else
                    MessageBox.Show(this, "Please fix validation errors before creating the purchase order.", "Validation", MessageBoxButton.OK, MessageBoxImage.Warning);
            };
        }

        public Guid? CreatedPurchaseOrderId => _vm.CreatedPurchaseOrderId;
    }
}

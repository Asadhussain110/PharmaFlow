using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PharmaFlow.Wpf.Models;
using PharmaFlow.Wpf.Repositories;
using PharmaFlow.Wpf.Services;

namespace PharmaFlow.Wpf.ViewModels
{
    public class NewPoRowViewModel : System.ComponentModel.INotifyPropertyChanged, System.ComponentModel.INotifyDataErrorInfo
    {
        private Product? _product;
        public Product? Product
        {
            get => _product;
            set
            {
                if (_product != value)
                {
                    _product = value;
                    OnPropertyChanged(nameof(Product));
                    OnPropertyChanged(nameof(ProductId));
                }
            }
        }

        public Guid ProductId => Product?.ProductId ?? Guid.Empty;

        private int _quantity = 1;
        public int Quantity
        {
            get => _quantity;
            set
            {
                if (_quantity != value)
                {
                    _quantity = value;
                    OnPropertyChanged(nameof(Quantity));
                    Validate();
                }
            }
        }

        private decimal _unitCost = 0m;
        public decimal UnitCost
        {
            get => _unitCost;
            set
            {
                if (_unitCost != value)
                {
                    _unitCost = value;
                    OnPropertyChanged(nameof(UnitCost));
                    Validate();
                }
            }
        }

        private DateTime _expectedDeliveryDate = DateTime.UtcNow.AddDays(7);
        public DateTime ExpectedDeliveryDate
        {
            get => _expectedDeliveryDate;
            set
            {
                if (_expectedDeliveryDate != value)
                {
                    _expectedDeliveryDate = value;
                    OnPropertyChanged(nameof(ExpectedDeliveryDate));
                }
            }
        }

        private readonly System.Collections.Generic.Dictionary<string, System.Collections.Generic.List<string>> _errors = new();

        public bool HasErrors => _errors.Count > 0;

        public event EventHandler<DataErrorsChangedEventArgs>? ErrorsChanged;

        public System.Collections.IEnumerable GetErrors(string? propertyName)
        {
            if (string.IsNullOrEmpty(propertyName))
                return _errors.SelectMany(kv => kv.Value).ToList();
            if (_errors.TryGetValue(propertyName!, out var list))
                return list;
            return Array.Empty<string>();
        }

        public void Validate()
        {
            _errors.Clear();
            if (Quantity <= 0)
                _errors[nameof(Quantity)] = new System.Collections.Generic.List<string> { "Quantity must be greater than 0." };
            if (UnitCost < 0)
                _errors[nameof(UnitCost)] = new System.Collections.Generic.List<string> { "Unit cost cannot be negative." };
            ErrorsChanged?.Invoke(this, new DataErrorsChangedEventArgs(nameof(Quantity)));
            ErrorsChanged?.Invoke(this, new DataErrorsChangedEventArgs(nameof(UnitCost)));
        }

        public void ValidateAllProperties() => Validate();

        public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
        protected void OnPropertyChanged(string name) => PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(name));
    }

    public class NewPurchaseOrderViewModel : ObservableObject
    {
        private readonly ISupplierRepository _supplierRepo;
        private readonly IProductRepository _productRepo;
        private readonly PurchaseOrderService _poService;

        public ObservableCollection<NewPoRowViewModel> Rows { get; } = new();
        public List<Product> Products { get; private set; } = new();
        public List<Supplier> Suppliers { get; private set; } = new();

        private Supplier? _selectedSupplier;
        public Supplier? SelectedSupplier
        {
            get => _selectedSupplier;
            set => SetProperty(ref _selectedSupplier, value);
        }

        private DateTime _orderDate = DateTime.UtcNow;
        public DateTime OrderDate
        {
            get => _orderDate;
            set => SetProperty(ref _orderDate, value);
        }

        public Guid? CreatedPurchaseOrderId { get; private set; }

        public event EventHandler<bool?>? RequestClose;

        public IRelayCommand AddRowCommand { get; }
        public IAsyncRelayCommand CreateCommand { get; }
        public IRelayCommand CancelCommand { get; }

        public NewPurchaseOrderViewModel(ISupplierRepository supplierRepo, IProductRepository productRepo, PurchaseOrderService poService)
        {
            _supplierRepo = supplierRepo;
            _productRepo = productRepo;
            _poService = poService;

            AddRowCommand = new RelayCommand(AddRow);
            CreateCommand = new AsyncRelayCommand(CreateAsync);
            CancelCommand = new RelayCommand(() => RequestClose?.Invoke(this, false));
        }

        public async Task LoadAsync()
        {
            Suppliers = (await _supplierRepo.GetAllAsync())?.ToList() ?? new List<Supplier>();
            Products = (await _productRepo.GetAllAsync())?.ToList() ?? new List<Product>();
            OrderDate = DateTime.UtcNow;
            if (Rows.Count == 0) AddRow();
            OnPropertyChanged(nameof(Suppliers));
            OnPropertyChanged(nameof(Products));
        }

        private void AddRow()
        {
            Rows.Add(new NewPoRowViewModel());
        }

        private async Task CreateAsync()
        {
            if (SelectedSupplier == null)
            {
                // surface validation - callers (view) can show a messagebox
                RequestClose?.Invoke(this, null);
                return;
            }

            var validRows = Rows.Where(r => r.Product != null).ToList();
            if (validRows.Count == 0)
            {
                RequestClose?.Invoke(this, null);
                return;
            }

            // Validate rows
            foreach (var r in validRows)
            {
                r.ValidateAllProperties();
                if (r.HasErrors)
                {
                    RequestClose?.Invoke(this, null);
                    return;
                }
            }

            var order = new PharmaFlow.Wpf.Models.PurchaseOrder
            {
                SupplierId = SelectedSupplier!.SupplierId,
                OrderDate = OrderDate,
                Status = PharmaFlow.Wpf.Models.PurchaseOrderStatus.Ordered,
                TotalAmount = 0m,
                Items = new List<PharmaFlow.Wpf.Models.PurchaseOrderItem>()
            };

            foreach (var r in validRows)
            {
                var item = new PharmaFlow.Wpf.Models.PurchaseOrderItem
                {
                    ProductId = r.Product!.ProductId,
                    Quantity = r.Quantity,
                    UnitCost = r.UnitCost,
                    ExpectedDeliveryDate = r.ExpectedDeliveryDate
                };
                order.Items.Add(item);
                order.TotalAmount += r.UnitCost * r.Quantity;
            }

            try
            {
                CreatedPurchaseOrderId = await _poService.CreatePurchaseOrderAsync(order);
                RequestClose?.Invoke(this, true);
            }
            catch
            {
                RequestClose?.Invoke(this, null);
            }
        }
    }
}

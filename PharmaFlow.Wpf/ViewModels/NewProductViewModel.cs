using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PharmaFlow.Wpf.Models;
using PharmaFlow.Wpf.Services;

namespace PharmaFlow.Wpf.ViewModels
{
    public partial class NewProductViewModel : ViewModelBase
    {
        private readonly InventoryService _inventory;
        private readonly SettingsService _settings;
        private readonly ICurrentUserSession _session;
        private readonly IAuditService _audit;

        [ObservableProperty] private string _name = string.Empty;
        [ObservableProperty] private string? _genericName;
        [ObservableProperty] private string? _manufacturer;
        [ObservableProperty] private string? _gtin;
        [ObservableProperty] private string? _rawGs1;
        [ObservableProperty] private string? _productDescriptor;
        [ObservableProperty] private string? _strength;
        [ObservableProperty] private string? _dosageForm;
        [ObservableProperty] private string? _releaseProfile;
        [ObservableProperty] private string _packagingType = "Strip";
        [ObservableProperty] private int? _unitsPerStrip;
        [ObservableProperty] private int? _stripsPerBox;
        [ObservableProperty] private string? _packLayout;
        [ObservableProperty] private string? _scannedProductId;
        [ObservableProperty] private string? _scannedBatchNumber;
        [ObservableProperty] private string? _scannedSerialNumber;
        [ObservableProperty] private int? _scannedQuantity;
        [ObservableProperty] private DateTime? _scannedManufactureDate;
        [ObservableProperty] private DateTime? _scannedExpiryDate;
        [ObservableProperty] private decimal? _mrp;
        [ObservableProperty] private string _unit = string.Empty;
        [ObservableProperty] private decimal _salePrice;
        [ObservableProperty] private int _reorderLevel = 10;
        [ObservableProperty] private string _errorMessage = string.Empty;
        [ObservableProperty] private bool _hasError;
        [ObservableProperty] private bool _hasDuplicate;
        [ObservableProperty] private string _duplicateMessage = string.Empty;
        [ObservableProperty] private string _duplicateReason = string.Empty;
        private List<Product> _duplicateMatches = new();

        [ObservableProperty] private bool _showLowConfidence;
        [ObservableProperty] private string _lowConfidenceMessage = string.Empty;
        private List<StrengthComponent> _strengthComponents = new();

        public Product? CreatedProduct { get; private set; }

        public string[] Units { get; } = { "Box", "Strip", "Tablet", "Capsule", "Bottle" };

        public NewProductViewModel(InventoryService inventory, SettingsService settings,
            ICurrentUserSession session, IAuditService audit)
        {
            _inventory = inventory;
            _settings = settings;
            _session = session;
            _audit = audit;
        }

        public async Task InitializeAsync(GS1ParseResult? prefill)
        {
            ReorderLevel = await _settings.GetIntAsync(SettingKeys.DefaultReorderLevel, 10);
            bool hasUsableIdentity = !string.IsNullOrWhiteSpace(prefill?.GTIN)
                || !string.IsNullOrWhiteSpace(prefill?.ProductName);
            if (prefill != null && (prefill.HasFatalErrors || !hasUsableIdentity))
                return;
            if (prefill?.GTIN != null)
                Gtin = prefill.GTIN;
            RawGs1 = prefill?.RawInput;
            ProductDescriptor = prefill?.ProductDescriptor;
            Name = prefill?.ProductName ?? prefill?.ProductDescriptor ?? Name;
            Strength = prefill?.Strength;
            _strengthComponents = prefill?.StrengthComponents?.ToList() ?? new List<StrengthComponent>();
            DosageForm = prefill?.DosageForm;
            ReleaseProfile = prefill?.ReleaseProfile;
            UnitsPerStrip = prefill?.UnitsPerStrip;
            StripsPerBox = prefill?.StripsPerBox;
            PackLayout = prefill?.PackLayout;
            if (!string.IsNullOrWhiteSpace(prefill?.DosageForm))
                PackagingType = IsStripForm(prefill.DosageForm) ? "Strip" : "Bottle";
            Unit = string.IsNullOrWhiteSpace(prefill?.UnitType) ? Unit : prefill.UnitType;
            ScannedProductId = prefill?.AdditionalProductId;
            ScannedBatchNumber = prefill?.BatchNumber;
            ScannedSerialNumber = prefill?.SerialNumber;
            ScannedQuantity = prefill?.Quantity;
            ScannedManufactureDate = prefill?.ManufactureDate;
            ScannedExpiryDate = prefill?.ExpiryDate ?? prefill?.BestBeforeDate;
            Mrp = prefill?.MRP;
            SalePrice = prefill?.MRP ?? 0;

            if (prefill?.DescriptorConfidence is DescriptorConfidence confidence
                && confidence != DescriptorConfidence.High
                && prefill.LowConfidenceFields.Count > 0)
            {
                ShowLowConfidence = true;
                LowConfidenceMessage = "Auto-extracted from the scan — please verify: "
                    + string.Join(", ", prefill.LowConfidenceFields) + ".";
            }
        }

        [RelayCommand]
        public async Task SaveAsync()
        {
            HasError = false;
            ErrorMessage = string.Empty;

            if (string.IsNullOrWhiteSpace(Name))
            {
                ErrorMessage = "Product name is required.";
                HasError = true;
                return;
            }

            if (SalePrice <= 0)
            {
                ErrorMessage = "Sale price must be greater than 0.";
                HasError = true;
                return;
            }

            if (!string.IsNullOrWhiteSpace(Gtin) && !GS1Parser.IsValidGtin(Gtin.Trim()))
            {
                ErrorMessage = "GTIN must be 14 digits with a valid GS1 check digit.";
                HasError = true;
                return;
            }

            var allProducts = await _inventory.GetAllProductsAsync();
            _duplicateMatches = allProducts.Where(existing =>
                (!string.IsNullOrWhiteSpace(Gtin) && existing.GTIN == Gtin.Trim()) ||
                (Similarity(existing.Name, Name) > 0.90 &&
                 string.Equals(existing.Strength?.Trim(), Strength?.Trim(), StringComparison.OrdinalIgnoreCase) &&
                 string.Equals(existing.DosageForm?.Trim(), DosageForm?.Trim(), StringComparison.OrdinalIgnoreCase))).ToList();

            if (_duplicateMatches.Count > 0 && !HasDuplicate)
            {
                DuplicateMessage = "Possible duplicate: " + string.Join("; ", _duplicateMatches.Select(p =>
                    $"{p.Name} | {p.Strength} | GTIN {p.GTIN} | {p.Manufacturer}"));
                HasDuplicate = true;
                return;
            }
            if (_duplicateMatches.Count > 0 && string.IsNullOrWhiteSpace(DuplicateReason))
            {
                ErrorMessage = "Enter a reason to confirm saving despite the duplicate.";
                HasError = true;
                return;
            }

            var product = new Product
            {
                Name = Name.Trim(),
                GenericName = string.IsNullOrWhiteSpace(GenericName) ? null : GenericName.Trim(),
                Manufacturer = string.IsNullOrWhiteSpace(Manufacturer) ? null : Manufacturer.Trim(),
                GTIN = string.IsNullOrWhiteSpace(Gtin) ? null : Gtin.Trim(),
                RawGs1 = RawGs1,
                ProductDescriptor = ProductDescriptor,
                Strength = Strength,
                StrengthComponents = _strengthComponents,
                DosageForm = DosageForm,
                ReleaseProfile = string.IsNullOrWhiteSpace(ReleaseProfile) ? null : ReleaseProfile.Trim(),
                PackagingType = PackagingType,
                UnitsPerStrip = UnitsPerStrip,
                StripsPerBox = StripsPerBox,
                PackLayout = string.IsNullOrWhiteSpace(PackLayout) ? null : PackLayout.Trim(),
                Unit = Unit,
                MRP = Mrp,
                SalePrice = SalePrice,
                ReorderLevel = ReorderLevel
            };

            await _inventory.AddProductAsync(product);
            foreach (var match in _duplicateMatches)
                await _audit.LogDuplicateOverrideAsync(_session.CurrentUser?.UserId,
                    _session.CurrentUser?.Username, match.ProductId, DuplicateReason.Trim());
            CreatedProduct = product;
        }

        private static double Similarity(string left, string right)
        {
            left = new string(left.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();
            right = new string(right.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();
            if (left.Length == 0 && right.Length == 0) return 1;
            var distance = new int[left.Length + 1, right.Length + 1];
            for (var i = 0; i <= left.Length; i++) distance[i, 0] = i;
            for (var j = 0; j <= right.Length; j++) distance[0, j] = j;
            for (var i = 1; i <= left.Length; i++)
                for (var j = 1; j <= right.Length; j++)
                    distance[i, j] = Math.Min(Math.Min(distance[i - 1, j] + 1, distance[i, j - 1] + 1),
                        distance[i - 1, j - 1] + (left[i - 1] == right[j - 1] ? 0 : 1));
            return 1 - (double)distance[left.Length, right.Length] / Math.Max(left.Length, right.Length);
        }

        private static bool IsStripForm(string? form)
            => form != null && (form.Equals("tabs", StringComparison.OrdinalIgnoreCase) ||
                form.Equals("tab", StringComparison.OrdinalIgnoreCase) ||
                form.Equals("cap", StringComparison.OrdinalIgnoreCase) ||
                form.Equals("caps", StringComparison.OrdinalIgnoreCase));
    }
}

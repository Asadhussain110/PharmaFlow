using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Newtonsoft.Json;
using PharmaFlow.Wpf.Models;

namespace PharmaFlow.Wpf.Data
{
    public class AppDbContext : DbContext
    {
        public DbSet<Product> Products => Set<Product>();
        public DbSet<Batch> Batches => Set<Batch>();
        public DbSet<InwardTransaction> InwardTransactions => Set<InwardTransaction>();
        public DbSet<Sale> Sales => Set<Sale>();
        public DbSet<SaleItem> SaleItems => Set<SaleItem>();
        public DbSet<Customer> Customers => Set<Customer>();
        public DbSet<UdhaarPayment> UdhaarPayments => Set<UdhaarPayment>();
        public DbSet<User> Users => Set<User>();
        public DbSet<AppSetting> AppSettings => Set<AppSetting>();
        public DbSet<UserSecret> UserSecrets => Set<UserSecret>();
        public DbSet<BatchWriteOff> BatchWriteOffs => Set<BatchWriteOff>();
        public DbSet<Supplier> Suppliers => Set<Supplier>();
        public DbSet<PurchaseOrder> PurchaseOrders => Set<PurchaseOrder>();
        public DbSet<PurchaseOrderItem> PurchaseOrderItems => Set<PurchaseOrderItem>();
        public DbSet<SerializedTradeItem> SerializedTradeItems => Set<SerializedTradeItem>();

        public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            // StrengthComponents is stored as a JSON document in a single TEXT column.
            var strengthConverter = new ValueConverter<List<StrengthComponent>, string>(
                v => JsonConvert.SerializeObject(v ?? new List<StrengthComponent>()),
                v => string.IsNullOrWhiteSpace(v)
                    ? new List<StrengthComponent>()
                    : JsonConvert.DeserializeObject<List<StrengthComponent>>(v) ?? new List<StrengthComponent>());

            var strengthComparer = new ValueComparer<List<StrengthComponent>>(
                (a, b) => JsonConvert.SerializeObject(a) == JsonConvert.SerializeObject(b),
                v => v == null ? 0 : JsonConvert.SerializeObject(v).GetHashCode(),
                v => v == null
                    ? new List<StrengthComponent>()
                    : JsonConvert.DeserializeObject<List<StrengthComponent>>(JsonConvert.SerializeObject(v))
                        ?? new List<StrengthComponent>());

            // Product
            modelBuilder.Entity<Product>(e =>
            {
                e.HasKey(p => p.ProductId);
                e.Property(p => p.Name).IsRequired().HasMaxLength(200);
                e.Property(p => p.GenericName).HasMaxLength(200);
                e.Property(p => p.Manufacturer).HasMaxLength(200);
                e.Property(p => p.GTIN).HasMaxLength(14);
                e.Property(p => p.Unit).HasMaxLength(50);
                e.Property(p => p.MRP).HasColumnType("decimal(18,2)");
                e.Property(p => p.RawGs1).HasMaxLength(2000);
                e.Property(p => p.ProductDescriptor).HasMaxLength(2000);
                e.Property(p => p.Strength).HasMaxLength(100);
                e.Property(p => p.StrengthComponents)
                    .HasConversion(strengthConverter, strengthComparer)
                    .HasColumnType("TEXT");
                e.Property(p => p.DosageForm).HasMaxLength(50);
                e.Property(p => p.ReleaseProfile).HasMaxLength(20);
                e.Property(p => p.PackLayout).HasMaxLength(30);
                e.Property(p => p.PackagingType).HasMaxLength(20);
                e.Property(p => p.SalePrice).HasColumnType("decimal(18,2)");
                e.HasIndex(p => p.GTIN);
                e.HasIndex(p => p.Name);
            });

            modelBuilder.Entity<SerializedTradeItem>(e =>
            {
                e.HasKey(item => item.SerializedTradeItemId);
                e.Property(item => item.SerialNumber).IsRequired().HasMaxLength(20);
                e.Property(item => item.RawGs1).HasMaxLength(2000);
                e.HasIndex(item => new { item.ProductId, item.SerialNumber }).IsUnique();
                e.HasOne(item => item.Product)
                    .WithMany(product => product.SerializedTradeItems)
                    .HasForeignKey(item => item.ProductId)
                    .OnDelete(DeleteBehavior.Restrict);
                e.HasOne(item => item.Batch)
                    .WithMany(batch => batch.SerializedTradeItems)
                    .HasForeignKey(item => item.BatchId)
                    .IsRequired(false)
                    .OnDelete(DeleteBehavior.SetNull);
            });

            // Batch
            modelBuilder.Entity<Batch>(e =>
            {
                e.HasKey(b => b.BatchId);
                e.Property(b => b.BatchNumber).IsRequired().HasMaxLength(50);
                e.Property(b => b.RawGs1).HasMaxLength(2000);
                e.Property(b => b.PurchasePrice).HasColumnType("decimal(18,2)");
                e.HasOne(b => b.Product)
                    .WithMany(p => p.Batches)
                    .HasForeignKey(b => b.ProductId)
                    .OnDelete(DeleteBehavior.Restrict);
                e.HasIndex(b => new { b.ProductId, b.BatchNumber });
            });

            // InwardTransaction — InwardId is not EF's default {Type}Id convention
            modelBuilder.Entity<InwardTransaction>(e =>
            {
                e.HasKey(i => i.InwardId);
                e.HasOne(i => i.Batch)
                    .WithMany(b => b.InwardTransactions)
                    .HasForeignKey(i => i.BatchId)
                    .OnDelete(DeleteBehavior.Restrict);
                e.HasIndex(i => i.BatchId);
            });

            // Sale
            modelBuilder.Entity<Sale>(e =>
            {
                e.HasKey(s => s.SaleId);
                e.Property(s => s.TotalAmount).HasColumnType("decimal(18,2)");
                e.Property(s => s.AmountPaid).HasColumnType("decimal(18,2)");
                e.Property(s => s.ChangeGiven).HasColumnType("decimal(18,2)");
                e.Property(s => s.CustomerName).HasMaxLength(200);
                e.Property(s => s.PaymentMethod).HasConversion<int>();
                e.HasOne(s => s.Customer)
                    .WithMany(c => c.Sales)
                    .HasForeignKey(s => s.CustomerId)
                    .IsRequired(false)
                    .OnDelete(DeleteBehavior.SetNull);
                e.HasIndex(s => s.SaleDate);
            });

            // SaleItem
            modelBuilder.Entity<SaleItem>(e =>
            {
                e.HasKey(si => si.SaleItemId);
                e.Property(si => si.UnitSalePrice).HasColumnType("decimal(18,2)");
                e.Property(si => si.Subtotal).HasColumnType("decimal(18,2)");
                e.HasOne(si => si.Sale)
                    .WithMany(s => s.SaleItems)
                    .HasForeignKey(si => si.SaleId)
                    .OnDelete(DeleteBehavior.Cascade);
                e.HasOne(si => si.Batch)
                    .WithMany(b => b.SaleItems)
                    .HasForeignKey(si => si.BatchId)
                    .OnDelete(DeleteBehavior.Restrict);
                e.HasOne(si => si.Product)
                    .WithMany(p => p.SaleItems)
                    .HasForeignKey(si => si.ProductId)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            // Customer
            // FIX: TotalOutstanding is a CACHED convenience field updated by SalesService/UdhaarService.
            // It is ALWAYS recomputed via GetComputedOutstandingAsync() when displaying ledger data.
            // SalesService.RecordUdhaarPaymentAsync and CompleteSaleAsync keep it in sync.
            // Never trust it as the source of truth — always verify with the computed query.
            modelBuilder.Entity<Customer>(e =>
            {
                e.HasKey(c => c.CustomerId);
                e.Property(c => c.Name).IsRequired().HasMaxLength(200);
                e.Property(c => c.Phone).HasMaxLength(20);
                e.Property(c => c.TotalOutstanding).HasColumnType("decimal(18,2)");
                e.HasIndex(c => c.Phone);
            });

            // UdhaarPayment
            modelBuilder.Entity<UdhaarPayment>(e =>
            {
                e.HasKey(u => u.PaymentId);
                e.Property(u => u.AmountPaid).HasColumnType("decimal(18,2)");
                e.HasOne(u => u.Customer)
                    .WithMany(c => c.UdhaarPayments)
                    .HasForeignKey(u => u.CustomerId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            // User
            modelBuilder.Entity<User>(e =>
            {
                e.HasKey(u => u.UserId);
                e.Property(u => u.Username).IsRequired().HasMaxLength(100);
                e.Property(u => u.PasswordHash).IsRequired();
                e.Property(u => u.Role).HasConversion<int>();
                e.HasIndex(u => u.Username).IsUnique();
            });

            // BatchWriteOff
            modelBuilder.Entity<BatchWriteOff>(e =>
            {
                e.HasKey(w => w.WriteOffId);
                e.Property(w => w.Reason).HasMaxLength(500);
                e.HasOne(w => w.Batch)
                    .WithMany()
                    .HasForeignKey(w => w.BatchId)
                    .OnDelete(DeleteBehavior.Restrict);
                e.HasOne(w => w.WrittenOffByUser)
                    .WithMany()
                    .HasForeignKey(w => w.WrittenOffByUserId)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            // Supplier
            modelBuilder.Entity<Supplier>(e =>
            {
                e.HasKey(s => s.SupplierId);
                e.Property(s => s.Name).IsRequired().HasMaxLength(250);
                e.Property(s => s.ContactName).HasMaxLength(200);
                e.Property(s => s.Phone).HasMaxLength(50);
                e.Property(s => s.Email).HasMaxLength(200);
                e.Property(s => s.Address).HasMaxLength(1000);
                e.HasIndex(s => s.Name);
            });

            // PurchaseOrder
            modelBuilder.Entity<PurchaseOrder>(e =>
            {
                e.HasKey(po => po.PurchaseOrderId);
                e.Property(po => po.OrderDate);
                e.Property(po => po.Status).HasConversion<int>();
                e.Property(po => po.TotalAmount).HasColumnType("decimal(18,2)");
                e.HasOne(po => po.Supplier).WithMany(s => s.PurchaseOrders).HasForeignKey(po => po.SupplierId).OnDelete(DeleteBehavior.Restrict);
                e.HasMany(po => po.Items).WithOne(i => i.PurchaseOrder).HasForeignKey(i => i.PurchaseOrderId).OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<PurchaseOrderItem>(e =>
            {
                e.HasKey(i => i.PurchaseOrderItemId);
                e.Property(i => i.Quantity).IsRequired();
                e.Property(i => i.UnitCost).HasColumnType("decimal(18,2)");
                e.HasOne(i => i.Product).WithMany().HasForeignKey(i => i.ProductId).OnDelete(DeleteBehavior.Restrict);
            });

            // AppSetting
            modelBuilder.Entity<AppSetting>(e =>
            {
                e.HasKey(a => a.Key);
                e.Property(a => a.Key).HasMaxLength(100);
                e.Property(a => a.Value).HasMaxLength(4000);
            });

            // Seed default Admin user
            modelBuilder.Entity<User>().HasData(new User
            {
                UserId = Guid.Parse("00000000-0000-0000-0000-000000000001"),
                Username = "admin",
                PasswordHash = "$2a$11$HPY0tGXf/UL7XT60/ebWs..oqJK20XDFd0vLWIatEG1Uv7095nrIy", // admin123
                Role = UserRole.Admin,
                CreatedAt = new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc),
                IsActive = true
            });

            // Seed default AppSettings
            modelBuilder.Entity<AppSetting>().HasData(
                new AppSetting { Key = SettingKeys.StoreName, Value = "My Pharmacy" },
                new AppSetting { Key = SettingKeys.StoreAddress, Value = "123 Main Street, Lahore" },
                new AppSetting { Key = SettingKeys.StorePhone, Value = "0300-0000000" },
                new AppSetting { Key = SettingKeys.StoreId, Value = "a1b2c3d4-e5f6-7890-abcd-ef1234567890" },
                new AppSetting { Key = SettingKeys.GroqApiKey, Value = "" },
                new AppSetting { Key = SettingKeys.LastBackupTimestamp, Value = "" },
                new AppSetting { Key = SettingKeys.LastBackupFileName, Value = "" },
                new AppSetting { Key = SettingKeys.ExpiryAlertDays1, Value = "30" },
                new AppSetting { Key = SettingKeys.ExpiryAlertDays2, Value = "60" },
                new AppSetting { Key = SettingKeys.ExpiryAlertDays3, Value = "90" },
                new AppSetting { Key = SettingKeys.DefaultReorderLevel, Value = "10" }
            );
        }
    }
}

using BookHaven.Web.Models;
using BookHaven.Web.Models.Catalog;
using BookHaven.Web.Models.Ordering;
using BookHaven.Web.Models.Accounts;
using Microsoft.EntityFrameworkCore;

namespace BookHaven.Web.Data;

// Module giỏ hàng / checkout / đơn hàng / phí (Quý).
public partial class ApplicationDbContext
{
    public DbSet<Product> Products => Set<Product>();
    public DbSet<Sku> Skus => Set<Sku>();
    public DbSet<CartItem> CartItems => Set<CartItem>();
    public DbSet<OrderGroup> OrderGroups => Set<OrderGroup>();
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<OrderItem> OrderItems => Set<OrderItem>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<OrderEvent> OrderEvents => Set<OrderEvent>();
    public DbSet<FeeVersion> FeeVersions => Set<FeeVersion>();
    public DbSet<CategoryCommission> CategoryCommissions => Set<CategoryCommission>();

    private void ConfigureOrdering(ModelBuilder builder)
    {
        // --- Bản giả Product/SKU (Thắng sẽ thay bằng SEL-02) ---
        var product = builder.Entity<Product>();
        product.HasOne<Category>().WithMany().HasForeignKey(x => x.CategoryId).OnDelete(DeleteBehavior.Restrict);
        product.HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.SellerId).OnDelete(DeleteBehavior.Restrict);
        // ADM-02: trạng thái kiểm duyệt lưu dạng chuỗi; dòng cũ mặc định Approved (migration AddProductModeration).
        product.Property(x => x.ModerationStatus).HasConversion<string>().HasMaxLength(20).HasDefaultValue(ModerationStatus.Approved).HasSentinel((ModerationStatus)(-1));
        product.HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.ReviewedById).OnDelete(DeleteBehavior.Restrict);
        product.HasIndex(x => x.ModerationStatus);
        var sku = builder.Entity<Sku>();
        sku.Property(x => x.Format).HasConversion<string>().HasMaxLength(20);
        sku.ToTable(t => t.HasCheckConstraint("CK_Sku_Stock", "[Stock] IS NULL OR [Stock] >= 0"));
        if (Database.IsSqlite())
            sku.Property(x => x.RowVersion).IsConcurrencyToken().HasDefaultValueSql("randomblob(8)");
        else
            sku.Property(x => x.RowVersion).IsRowVersion();

        var cart = builder.Entity<CartItem>();
        cart.HasIndex(x => new { x.BuyerId, x.SkuId }).IsUnique();
        cart.HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.BuyerId).OnDelete(DeleteBehavior.Cascade);
        cart.HasOne(x => x.Sku).WithMany().HasForeignKey(x => x.SkuId).OnDelete(DeleteBehavior.Cascade);

        var group = builder.Entity<OrderGroup>();
        group.HasIndex(x => x.Code).IsUnique();
        group.HasIndex(x => new { x.BuyerId, x.CreatedAt });
        group.HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.BuyerId).OnDelete(DeleteBehavior.Restrict);
        group.Property(x => x.PaymentMethod).HasConversion<string>().HasMaxLength(20);

        var order = builder.Entity<Order>();
        order.HasIndex(x => x.Code).IsUnique();
        order.HasIndex(x => new { x.Status, x.CreatedAt });
        order.HasIndex(x => x.SellerId);
        order.HasOne(x => x.Group).WithMany(x => x.Orders).HasForeignKey(x => x.OrderGroupId).OnDelete(DeleteBehavior.Cascade);
        order.HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.SellerId).OnDelete(DeleteBehavior.Restrict);
        order.Property(x => x.Status).HasConversion<string>().HasMaxLength(30);
        order.Property(x => x.CancelledBy).HasConversion<string>().HasMaxLength(20);
        order.Property(x => x.RefundStatus).HasConversion<string>().HasMaxLength(20);
        order.Property(x => x.PaymentFeeRate).HasPrecision(5, 2);
        order.Property(x => x.Version).IsConcurrencyToken();
        order.HasMany(x => x.Items).WithOne().HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Cascade);
        order.HasMany(x => x.Events).WithOne().HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Cascade);

        var item = builder.Entity<OrderItem>();
        item.HasOne<Sku>().WithMany().HasForeignKey(x => x.SkuId).OnDelete(DeleteBehavior.Restrict);
        item.Property(x => x.Format).HasConversion<string>().HasMaxLength(20);
        item.Property(x => x.CommissionRate).HasPrecision(5, 2);
        item.ToTable(t => t.HasCheckConstraint("CK_OrderItem_Quantity", "[Quantity] > 0"));

        var payment = builder.Entity<Payment>();
        payment.HasIndex(x => x.TxnRef).IsUnique();
        payment.HasOne(x => x.Group).WithMany(x => x.Payments).HasForeignKey(x => x.OrderGroupId).OnDelete(DeleteBehavior.Cascade);
        payment.Property(x => x.Method).HasConversion<string>().HasMaxLength(20);
        payment.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);

        var orderEvent = builder.Entity<OrderEvent>();
        orderEvent.Property(x => x.FromStatus).HasConversion<string>().HasMaxLength(30);
        orderEvent.Property(x => x.ToStatus).HasConversion<string>().HasMaxLength(30);
        orderEvent.Property(x => x.Actor).HasConversion<string>().HasMaxLength(20);

        var fee = builder.Entity<FeeVersion>();
        fee.HasIndex(x => x.EffectiveFrom);
        fee.Property(x => x.DefaultCommissionPercent).HasPrecision(5, 2);
        fee.Property(x => x.PaymentFeePercent).HasPrecision(5, 2);
        fee.HasMany(x => x.CategoryRates).WithOne().HasForeignKey(x => x.FeeVersionId).OnDelete(DeleteBehavior.Cascade);
        order.HasOne<FeeVersion>().WithMany().HasForeignKey(x => x.FeeVersionId).OnDelete(DeleteBehavior.Restrict);

        var commission = builder.Entity<CategoryCommission>();
        commission.HasKey(x => new { x.FeeVersionId, x.CategoryId });
        commission.Property(x => x.Percent).HasPrecision(5, 2);
        commission.HasOne<Category>().WithMany().HasForeignKey(x => x.CategoryId).OnDelete(DeleteBehavior.Cascade);
    }
}

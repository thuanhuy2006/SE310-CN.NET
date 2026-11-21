using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using BookHaven.Web.Models;

namespace BookHaven.Web.Data;

public class ApplicationDbContext(DbContextOptions<ApplicationDbContext> options) : IdentityDbContext(options)
{
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<Shipment> Shipments => Set<Shipment>();
    public DbSet<ShipmentEvent> ShipmentEvents => Set<ShipmentEvent>();
    public DbSet<ReturnRequest> ReturnRequests => Set<ReturnRequest>();
    public DbSet<ReturnEvidence> ReturnEvidence => Set<ReturnEvidence>();
    public DbSet<LedgerEntry> LedgerEntries => Set<LedgerEntry>();
    public DbSet<SellerWallet> SellerWallets => Set<SellerWallet>();
    public DbSet<Payout> Payouts => Set<Payout>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        var category = builder.Entity<Category>();
        category.HasOne<Category>().WithMany().HasForeignKey(x => x.ParentId).OnDelete(DeleteBehavior.Restrict);
        category.HasIndex(x => new { x.ParentId, x.NormalizedName }).IsUnique().HasFilter("[ParentId] IS NOT NULL");
        category.HasIndex(x => x.NormalizedName).IsUnique().HasFilter("[ParentId] IS NULL");
        category.Property(x => x.Version).IsConcurrencyToken();
        category.ToTable(t => t.HasCheckConstraint("CK_Category_NotSelf", "[ParentId] IS NULL OR [ParentId] <> [Id]"));
        ConfigureFulfillment(builder);
        ConfigureFinance(builder);
    }

    // Module Thuận. OrderId/ShopId chưa có FK vì Order (Quý) và Shop (Hiệp) chưa có entity.
    private static void ConfigureFulfillment(ModelBuilder builder)
    {
        var shipment = builder.Entity<Shipment>();
        shipment.HasIndex(x => x.OrderId).IsUnique();
        shipment.HasIndex(x => x.TrackingCode).IsUnique();
        shipment.Property(x => x.Carrier).HasMaxLength(100);
        shipment.Property(x => x.TrackingCode).HasMaxLength(20);
        shipment.Property(x => x.Fee).HasPrecision(18, 0);
        shipment.Property(x => x.CodAmount).HasPrecision(18, 0);
        shipment.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        shipment.Property(x => x.Version).IsConcurrencyToken();
        shipment.HasMany(x => x.Events).WithOne().HasForeignKey(x => x.ShipmentId).OnDelete(DeleteBehavior.Cascade);

        var shipmentEvent = builder.Entity<ShipmentEvent>();
        shipmentEvent.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        shipmentEvent.Property(x => x.Note).HasMaxLength(500);

        var request = builder.Entity<ReturnRequest>();
        request.HasIndex(x => x.OrderId);
        request.HasIndex(x => new { x.Status, x.SellerDeadlineUtc });
        request.Property(x => x.BuyerId).HasMaxLength(450);
        request.Property(x => x.Reason).HasConversion<string>().HasMaxLength(20);
        request.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        request.Property(x => x.Description).HasMaxLength(2000);
        request.Property(x => x.SellerNote).HasMaxLength(2000);
        request.Property(x => x.AdminNote).HasMaxLength(2000);
        request.Property(x => x.RefundAmount).HasPrecision(18, 0);
        request.Property(x => x.Version).IsConcurrencyToken();
        request.HasMany(x => x.Evidence).WithOne().HasForeignKey(x => x.ReturnRequestId).OnDelete(DeleteBehavior.Cascade);

        var evidence = builder.Entity<ReturnEvidence>();
        evidence.Property(x => x.UploadedBy).HasMaxLength(10);
        evidence.Property(x => x.FilePath).HasMaxLength(260);
    }

    private static void ConfigureFinance(ModelBuilder builder)
    {
        var entry = builder.Entity<LedgerEntry>();
        entry.HasIndex(x => x.IdempotencyKey).IsUnique();
        entry.HasIndex(x => new { x.ShopId, x.CreatedAtUtc });
        entry.HasIndex(x => x.OrderId);
        entry.Property(x => x.DebitAccount).HasConversion<string>().HasMaxLength(30);
        entry.Property(x => x.CreditAccount).HasConversion<string>().HasMaxLength(30);
        entry.Property(x => x.Type).HasConversion<string>().HasMaxLength(20);
        entry.Property(x => x.Amount).HasPrecision(18, 0);
        entry.Property(x => x.IdempotencyKey).HasMaxLength(100);
        entry.Property(x => x.Note).HasMaxLength(500);
        entry.ToTable(t =>
        {
            t.HasCheckConstraint("CK_LedgerEntry_Amount", "[Amount] > 0");
            t.HasCheckConstraint("CK_LedgerEntry_Accounts", "[DebitAccount] <> [CreditAccount]");
        });

        var wallet = builder.Entity<SellerWallet>();
        wallet.HasKey(x => x.ShopId);
        wallet.Property(x => x.ShopId).ValueGeneratedNever();
        wallet.Property(x => x.AvailableBalance).HasPrecision(18, 0);
        wallet.Property(x => x.Version).IsConcurrencyToken();
        wallet.ToTable(t => t.HasCheckConstraint("CK_SellerWallet_Balance", "[AvailableBalance] >= 0"));

        var payout = builder.Entity<Payout>();
        payout.HasIndex(x => new { x.ShopId, x.PeriodStart }).IsUnique();
        payout.Property(x => x.Amount).HasPrecision(18, 0);
        payout.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        payout.Property(x => x.Note).HasMaxLength(500);
        payout.Property(x => x.Version).IsConcurrencyToken();
    }
}

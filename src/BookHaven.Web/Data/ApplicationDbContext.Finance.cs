using BookHaven.Web.Models.Finance;
using BookHaven.Web.Models.Ordering;
using BookHaven.Web.Models.Accounts;
using Microsoft.EntityFrameworkCore;

namespace BookHaven.Web.Data;

// Module vận chuyển, đổi trả, tranh chấp, ví & chi trả (Thuận).
public partial class ApplicationDbContext
{
    public DbSet<Shipment> Shipments => Set<Shipment>();
    public DbSet<ShipmentEvent> ShipmentEvents => Set<ShipmentEvent>();
    public DbSet<ReturnRequest> ReturnRequests => Set<ReturnRequest>();
    public DbSet<SellerWallet> SellerWallets => Set<SellerWallet>();
    public DbSet<LedgerEntry> LedgerEntries => Set<LedgerEntry>();
    public DbSet<Payout> Payouts => Set<Payout>();

    private void ConfigureFinance(ModelBuilder builder)
    {
        var shipment = builder.Entity<Shipment>();
        shipment.HasIndex(x => x.OrderId).IsUnique();
        shipment.HasIndex(x => x.TrackingCode).IsUnique();
        shipment.HasOne(x => x.Order).WithOne().HasForeignKey<Shipment>(x => x.OrderId).OnDelete(DeleteBehavior.Cascade);
        shipment.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        shipment.HasMany(x => x.Events).WithOne().HasForeignKey(x => x.ShipmentId).OnDelete(DeleteBehavior.Cascade);

        var shipmentEvent = builder.Entity<ShipmentEvent>();
        shipmentEvent.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        shipmentEvent.Property(x => x.Actor).HasConversion<string>().HasMaxLength(20);

        var returnReq = builder.Entity<ReturnRequest>();
        returnReq.HasIndex(x => x.OrderId).IsUnique();
        returnReq.HasIndex(x => new { x.Status, x.CreatedAt });
        returnReq.HasIndex(x => x.SellerId);
        returnReq.HasIndex(x => x.BuyerId);
        returnReq.HasOne(x => x.Order).WithOne().HasForeignKey<ReturnRequest>(x => x.OrderId).OnDelete(DeleteBehavior.Cascade);
        returnReq.HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.BuyerId).OnDelete(DeleteBehavior.Restrict);
        returnReq.HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.SellerId).OnDelete(DeleteBehavior.Restrict);
        returnReq.HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.AdminId).OnDelete(DeleteBehavior.Restrict);
        returnReq.Property(x => x.ReasonCategory).HasConversion<string>().HasMaxLength(30);
        returnReq.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        returnReq.Property(x => x.AdminDecision).HasConversion<string>().HasMaxLength(20);
        returnReq.Property(x => x.Version).IsConcurrencyToken();

        var wallet = builder.Entity<SellerWallet>();
        wallet.HasKey(x => x.SellerId);
        wallet.HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.SellerId).OnDelete(DeleteBehavior.Restrict);
        wallet.Property(x => x.Version).IsConcurrencyToken();
        wallet.ToTable(t => t.HasCheckConstraint("CK_SellerWallet_Balance", "[AvailableBalance] >= 0"));

        var payout = builder.Entity<Payout>();
        payout.HasIndex(x => new { x.SellerId, x.RequestedAt });
        payout.HasIndex(x => new { x.Status, x.RequestedAt });
        payout.HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.SellerId).OnDelete(DeleteBehavior.Restrict);
        payout.HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.ApprovedBy).OnDelete(DeleteBehavior.Restrict);
        payout.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        payout.Property(x => x.Version).IsConcurrencyToken();
        payout.ToTable(t => t.HasCheckConstraint("CK_Payout_Amount", "[Amount] > 0"));

        var ledger = builder.Entity<LedgerEntry>();
        ledger.HasIndex(x => x.IdempotencyKey).IsUnique();
        ledger.HasIndex(x => new { x.SellerId, x.CreatedAt });
        ledger.HasIndex(x => x.OrderId);
        ledger.HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.SellerId).OnDelete(DeleteBehavior.Restrict);
        ledger.HasOne<Order>().WithMany().HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Restrict);
        ledger.HasOne<Payout>().WithMany().HasForeignKey(x => x.PayoutId).OnDelete(DeleteBehavior.Restrict);
        ledger.Property(x => x.Type).HasConversion<string>().HasMaxLength(20);
    }
}

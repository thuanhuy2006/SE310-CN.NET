using BookHaven.Web.Models.Accounts;
using Microsoft.EntityFrameworkCore;

namespace BookHaven.Web.Data;

// Module tài khoản & onboarding seller (Hiệp).
public partial class ApplicationDbContext
{
    public DbSet<Shop> Shops => Set<Shop>();

    private void ConfigureAccounts(ModelBuilder builder)
    {
        var shop = builder.Entity<Shop>();
        shop.HasIndex(x => x.OwnerId).IsUnique();            // mỗi tài khoản 1 shop
        shop.HasIndex(x => new { x.Status, x.SubmittedAt });  // hàng chờ duyệt của Admin
        shop.HasOne(x => x.Owner).WithMany().HasForeignKey(x => x.OwnerId).OnDelete(DeleteBehavior.Restrict);
        shop.HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.ReviewedById).OnDelete(DeleteBehavior.Restrict);
        shop.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        shop.Property(x => x.BusinessType).HasConversion<string>().HasMaxLength(30);
    }
}
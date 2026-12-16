using BookHaven.Web.Models.Accounts;
using Microsoft.EntityFrameworkCore;

namespace BookHaven.Web.Data;

// Module tài khoản & onboarding seller (Hiệp).
public partial class ApplicationDbContext
{
    public DbSet<Shop> Shops => Set<Shop>();
    public DbSet<Address> Addresses => Set<Address>();   // BUY-09
    public DbSet<Notification> Notifications => Set<Notification>();   // BUY-13

    private void ConfigureAccounts(ModelBuilder builder)
    {
        var shop = builder.Entity<Shop>();
        shop.HasIndex(x => x.OwnerId).IsUnique();            // mỗi tài khoản 1 shop
        shop.HasIndex(x => new { x.Status, x.SubmittedAt });  // hàng chờ duyệt của Admin
        shop.HasOne(x => x.Owner).WithMany().HasForeignKey(x => x.OwnerId).OnDelete(DeleteBehavior.Restrict);
        shop.HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.ReviewedById).OnDelete(DeleteBehavior.Restrict);
        shop.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        shop.Property(x => x.BusinessType).HasConversion<string>().HasMaxLength(30);

        // BUY-09: sổ địa chỉ. Không dùng unique index lọc "IsDefault = 1" vì khi đổi mặc định, SQLite kiểm tra từng dòng
        // và có thể báo trùng giữa chừng; AddressService bảo đảm chỉ 1 địa chỉ mặc định trong cùng 1 lần SaveChanges.
        var address = builder.Entity<Address>();
        address.HasIndex(x => new { x.UserId, x.IsDefault });
        address.HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);

        // BUY-13: thông báo web. Index phục vụ chuông (đếm chưa đọc) và trang danh sách (mới nhất trước).
        var notification = builder.Entity<Notification>();
        notification.HasIndex(x => new { x.UserId, x.IsRead });
        notification.HasIndex(x => new { x.UserId, x.CreatedAt });
        notification.Property(x => x.Type).HasConversion<string>().HasMaxLength(40);
        notification.HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}
using BookHaven.Web.Models.Accounts;
using BookHaven.Web.Models.Catalog;
using BookHaven.Web.Models.Ordering;
using BookHaven.Web.Models.Storefront;
using Microsoft.EntityFrameworkCore;

namespace BookHaven.Web.Data;

// Module storefront / tìm kiếm / đánh giá / nội dung (Tài).
public partial class ApplicationDbContext
{
    public DbSet<Review> Reviews => Set<Review>();
    public DbSet<Banner> Banners => Set<Banner>();
    public DbSet<StaticPage> StaticPages => Set<StaticPage>();

    private void ConfigureStorefront(ModelBuilder builder)
    {
        var review = builder.Entity<Review>();
        review.HasIndex(x => new { x.OrderId, x.ProductId }).IsUnique(); // BR-13: 1 lần/sản phẩm/đơn
        review.HasIndex(x => x.ProductId);
        review.HasIndex(x => x.SellerId);
        review.HasOne<Order>().WithMany().HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Restrict);
        review.HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.BuyerId).OnDelete(DeleteBehavior.Restrict);

        var banner = builder.Entity<Banner>();
        banner.HasIndex(x => new { x.IsActive, x.DisplayOrder });

        var page = builder.Entity<StaticPage>();
        page.HasIndex(x => x.Slug).IsUnique();

        builder.Entity<Product>().HasIndex(x => x.NormalizedTitle);
        builder.Entity<Product>().HasIndex(x => new { x.IsFeatured, x.FeaturedSortOrder });
    }
}

using BookHaven.Web.Models;
using BookHaven.Web.Models.Accounts;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace BookHaven.Web.Data;

public partial class ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
    : IdentityDbContext<ApplicationUser>(options)
{
    public DbSet<Category> Categories => Set<Category>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        var category = builder.Entity<Category>();
        category.HasOne<Category>().WithMany().HasForeignKey(x => x.ParentId).OnDelete(DeleteBehavior.Restrict);
        category.HasIndex(x => new { x.ParentId, x.NormalizedName }).IsUnique().HasFilter("[ParentId] IS NOT NULL");
        category.HasIndex(x => x.NormalizedName).IsUnique().HasFilter("[ParentId] IS NULL");
        category.Property(x => x.Version).IsConcurrencyToken();
        category.ToTable(t => t.HasCheckConstraint("CK_Category_NotSelf", "[ParentId] IS NULL OR [ParentId] <> [Id]"));
        builder.ApplyConfigurationsFromAssembly(typeof(ApplicationDbContext).Assembly);
        ConfigureAccounts(builder);   // Hiệp: hồ sơ shop (ApplicationDbContext.Accounts.cs)
        ConfigureOrdering(builder); // Quý: giỏ hàng, đơn hàng, thanh toán, phí (ApplicationDbContext.Ordering.cs)
        ConfigureFinance(builder);  // Thuận: vận chuyển, đổi trả, ví, chi trả (ApplicationDbContext.Finance.cs)
        ConfigureStorefront(builder); // Tài: storefront, tìm kiếm, đánh giá, nội dung (ApplicationDbContext.Storefront.cs)
        ConfigureCatalog(builder);  // SEL-11 & BUY-18: tệp PDF ebook & quyền đọc/tải (ApplicationDbContext.Catalog.cs)
    }
}

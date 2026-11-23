using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using BookHaven.Web.Models;

namespace BookHaven.Web.Data;

public partial class ApplicationDbContext(DbContextOptions<ApplicationDbContext> options) : IdentityDbContext(options)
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
        ConfigureOrdering(builder); // Quý: giỏ hàng, đơn hàng, thanh toán, phí (ApplicationDbContext.Ordering.cs)
        ConfigureFinance(builder);  // Thuận: vận chuyển, đổi trả, ví, chi trả (ApplicationDbContext.Finance.cs)
    }
}

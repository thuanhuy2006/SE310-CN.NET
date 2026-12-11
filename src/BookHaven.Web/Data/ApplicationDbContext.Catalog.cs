using BookHaven.Web.Models.Accounts;
using BookHaven.Web.Models.Catalog;
using BookHaven.Web.Models.Ordering;
using Microsoft.EntityFrameworkCore;

namespace BookHaven.Web.Data;

// SEL-11 & BUY-18: Tệp PDF ebook và bản quyền đọc/tải theo đơn hàng.
public partial class ApplicationDbContext
{
    public DbSet<EbookFile> EbookFiles => Set<EbookFile>();
    public DbSet<EbookLicense> EbookLicenses => Set<EbookLicense>();

    private void ConfigureCatalog(ModelBuilder builder)
    {
        var ebookFile = builder.Entity<EbookFile>();
        ebookFile.HasIndex(x => x.SkuId).IsUnique();
        ebookFile.HasOne(x => x.Sku).WithOne().HasForeignKey<EbookFile>(x => x.SkuId).OnDelete(DeleteBehavior.Cascade);
        ebookFile.ToTable(t => t.HasCheckConstraint("CK_EbookFile_SizeBytes", "[SizeBytes] > 0"));

        var license = builder.Entity<EbookLicense>();
        license.HasIndex(x => new { x.OrderId, x.SkuId }).IsUnique();
        license.HasIndex(x => new { x.BuyerId, x.SkuId });
        license.HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.BuyerId).OnDelete(DeleteBehavior.Restrict);
        license.HasOne<Sku>().WithMany().HasForeignKey(x => x.SkuId).OnDelete(DeleteBehavior.Restrict);
        license.HasOne<Order>().WithMany().HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Restrict);
        license.ToTable(t => t.HasCheckConstraint("CK_EbookLicense_DownloadCount", "[DownloadCount] >= 0 AND [DownloadCount] <= 5"));
    }
}

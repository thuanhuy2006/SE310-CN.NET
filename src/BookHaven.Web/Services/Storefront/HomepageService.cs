using BookHaven.Web.Data;
using BookHaven.Web.Models;
using BookHaven.Web.Models.Storefront;
using Microsoft.EntityFrameworkCore;

namespace BookHaven.Web.Services.Storefront;

public record HomepageViewModel(
    IReadOnlyList<Banner> Banners,
    IReadOnlyList<ProductCard> Featured,
    IReadOnlyList<Category> TopCategories);

/// <summary>BUY-02: trang chủ — banner, sách nổi bật, danh mục nhanh (ADM-09 quản trị nội dung).</summary>
public interface IHomepageService
{
    Task<HomepageViewModel> GetAsync(CancellationToken ct = default);
}

public class HomepageService(ApplicationDbContext db, IStorefrontCatalogService catalog) : IHomepageService
{
    private const int FeaturedLimit = 8;

    public async Task<HomepageViewModel> GetAsync(CancellationToken ct = default)
    {
        var banners = await db.Banners.AsNoTracking().Where(b => b.IsActive)
            .OrderBy(b => b.DisplayOrder).ThenBy(b => b.Id).ToListAsync(ct);

        var featuredIds = await db.Products.AsNoTracking()
            .Where(p => p.IsPublished && p.IsFeatured)
            .OrderBy(p => p.FeaturedSortOrder).ThenByDescending(p => p.Id)
            .Select(p => p.Id)
            .Take(FeaturedLimit)
            .ToListAsync(ct);

        // GetByIdsAsync giữ đúng thứ tự FeaturedSortOrder và không bị giới hạn bởi phân trang của SearchAsync.
        var featured = await catalog.GetByIdsAsync(featuredIds, ct);

        var topCategories = await db.Categories.AsNoTracking()
            .Where(c => c.ParentId == null).OrderBy(c => c.Name).ToListAsync(ct);

        return new HomepageViewModel(banners, featured, topCategories);
    }
}

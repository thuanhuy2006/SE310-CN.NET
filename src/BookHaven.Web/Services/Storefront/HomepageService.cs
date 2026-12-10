using BookHaven.Web.Models.Catalog;
using BookHaven.Web.Data;
using BookHaven.Web.Models;
using Microsoft.EntityFrameworkCore;

namespace BookHaven.Web.Services.Storefront;

/// <summary>
/// UI-03 (Hiệp): trang chủ mới — hero lấy từ sách nổi bật (bỏ banner), khối "Danh mục sách" lọc theo thể loại + sắp xếp.
/// Categories: thể loại cha rồi đến thể loại con (dùng cho các nút lọc).
/// </summary>
public record HomepageViewModel(
    IReadOnlyList<ProductCard> Featured,
    IReadOnlyList<Category> Categories,
    IReadOnlyList<ProductCard> Books,
    int TotalBooks,
    int? CategoryId,
    StorefrontSort Sort);

/// <summary>BUY-02: trang chủ — sách nổi bật (ADM-09), danh mục, sách theo thể loại.</summary>
public interface IHomepageService
{
    Task<HomepageViewModel> GetAsync(int? categoryId = null, StorefrontSort sort = StorefrontSort.Newest, CancellationToken ct = default);
}

public class HomepageService(ApplicationDbContext db, IStorefrontCatalogService catalog) : IHomepageService
{
    private const int FeaturedLimit = 6;
    public const int HomeBookLimit = 8;
    /// <summary>Các kiểu sắp xếp cho khối "Danh mục sách" ở trang chủ.</summary>
    public static readonly StorefrontSort[] HomeSorts = [StorefrontSort.Newest, StorefrontSort.BestSelling, StorefrontSort.PriceAsc];

    public async Task<HomepageViewModel> GetAsync(int? categoryId = null, StorefrontSort sort = StorefrontSort.Newest, CancellationToken ct = default)
    {
        if (!HomeSorts.Contains(sort)) sort = StorefrontSort.Newest;

        var featuredIds = await db.Products.AsNoTracking()
            .WhereVisible().Where(p => p.IsFeatured)   // ADM-02
            .OrderBy(p => p.FeaturedSortOrder).ThenByDescending(p => p.Id)
            .Select(p => p.Id)
            .Take(FeaturedLimit)
            .ToListAsync(ct);

        // GetByIdsAsync giữ đúng thứ tự FeaturedSortOrder và không bị giới hạn bởi phân trang của SearchAsync.
        var featured = await catalog.GetByIdsAsync(featuredIds, ct);

        var all = await db.Categories.AsNoTracking().ToListAsync(ct);
        var categories = all.Where(c => c.ParentId == null).OrderBy(c => c.Name)
            .SelectMany(top => new[] { top }.Concat(all.Where(c => c.ParentId == top.Id).OrderBy(c => c.Name)))
            .ToList();
        if (categoryId is int id && all.All(c => c.Id != id)) categoryId = null;

        var books = await catalog.SearchAsync(new StorefrontSearchQuery { CategoryId = categoryId, Sort = sort, Page = 1 }, ct);
        return new HomepageViewModel(featured, categories, books.Items.Take(HomeBookLimit).ToList(), books.TotalCount, categoryId, sort);
    }
}

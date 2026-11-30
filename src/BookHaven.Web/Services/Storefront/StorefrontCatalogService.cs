using BookHaven.Web.Data;
using BookHaven.Web.Models.Catalog;
using Microsoft.EntityFrameworkCore;

namespace BookHaven.Web.Services.Storefront;

public enum StorefrontSort { Relevance, PriceAsc, PriceDesc, Newest }

/// <summary>BUY-03/04: tham số tìm kiếm + lọc. Bind trực tiếp từ query string ([FromQuery]).</summary>
public class StorefrontSearchQuery
{
    public string? Q { get; set; }
    public int? CategoryId { get; set; }
    public BookFormat? Format { get; set; }
    public long? MinPrice { get; set; }
    public long? MaxPrice { get; set; }
    public StorefrontSort Sort { get; set; } = StorefrontSort.Relevance;
    public int Page { get; set; } = 1;
    /// <summary>Chỉ ShopController gán (không bind từ form công khai) để giới hạn theo 1 seller.</summary>
    public string? SellerId { get; set; }
}

public record SkuOption(int SkuId, string Name, BookFormat Format, long Price, int? Stock);

public record ProductCard(
    int ProductId, string Title, string SellerId, string SellerLabel,
    int CategoryId, string CategoryName, long MinPrice, bool HasPhysical, bool HasEbook,
    bool AnyInStock, double? AvgRating, int ReviewCount, DateTime CreatedAt,
    IReadOnlyList<SkuOption> Skus,
    string? Author = null, string? CoverUrl = null);   // UI-02 (Hiệp): tác giả + ảnh bìa cho thẻ sách

public record PagedResult<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount)
{
    public int TotalPages => TotalCount == 0 ? 0 : (int)Math.Ceiling(TotalCount / (double)PageSize);
}

public static class StorefrontSearchQueryExtensions
{
    /// <summary>Dùng cho asp-all-route-data khi dựng link phân trang (giữ nguyên bộ lọc hiện tại, chỉ đổi page).</summary>
    public static Dictionary<string, string?> ToRouteValues(this StorefrontSearchQuery q) => new()
    {
        ["q"] = q.Q,
        ["categoryId"] = q.CategoryId?.ToString(),
        ["format"] = q.Format?.ToString(),
        ["minPrice"] = q.MinPrice?.ToString(),
        ["maxPrice"] = q.MaxPrice?.ToString(),
        ["sort"] = q.Sort.ToString(),
        ["sellerId"] = q.SellerId
    };
}

public interface IStorefrontCatalogService
{
    Task<PagedResult<ProductCard>> SearchAsync(StorefrontSearchQuery query, CancellationToken ct = default);

    /// <summary>Lấy đúng tập sản phẩm theo Id, giữ nguyên thứ tự truyền vào (dùng cho ADM-09 sách nổi bật — không qua phân trang/lọc).</summary>
    Task<IReadOnlyList<ProductCard>> GetByIdsAsync(IReadOnlyList<int> productIds, CancellationToken ct = default);
}

/// <summary>
/// BUY-03 (tìm không dấu qua Product.NormalizedTitle) + BUY-04 (lọc thể loại/định dạng/giá) + phân trang.
/// NFR-01/02: luôn AsNoTracking, luôn phân trang (PageSize cố định, không nhận từ client), gộp 1 truy vấn
/// đánh giá trung bình cho cả trang thay vì 1 truy vấn/thẻ sản phẩm.
/// </summary>
public class StorefrontCatalogService(ApplicationDbContext db, IReviewService reviews) : IStorefrontCatalogService
{
    public const int PageSize = 12;

    public async Task<PagedResult<ProductCard>> SearchAsync(StorefrontSearchQuery query, CancellationToken ct = default)
    {
        var page = query.Page < 1 ? 1 : query.Page;
        IQueryable<Product> products = db.Products.AsNoTracking().Include(p => p.Skus).Where(p => p.IsPublished);

        if (!string.IsNullOrWhiteSpace(query.SellerId))
            products = products.Where(p => p.SellerId == query.SellerId);

        var normalizedQ = VietnameseSearch.Normalize(query.Q);
        if (normalizedQ.Length > 0)
            products = products.Where(p => p.NormalizedTitle.Contains(normalizedQ));

        if (query.CategoryId is int categoryId)
        {
            var childIds = await db.Categories.AsNoTracking()
                .Where(c => c.ParentId == categoryId).Select(c => c.Id).ToListAsync(ct);
            var categoryIds = new List<int> { categoryId };
            categoryIds.AddRange(childIds);
            products = products.Where(p => categoryIds.Contains(p.CategoryId));
        }

        if (query.Format is BookFormat format)
            products = products.Where(p => p.Skus.Any(s => s.Format == format));

        if (query.MinPrice is not null || query.MaxPrice is not null)
        {
            // Một SKU duy nhất phải thỏa cả 2 chặn — không phải "có SKU >= min" và (riêng) "có SKU <= max"
            // vốn có thể khớp 2 SKU khác nhau của cùng sản phẩm và lọt qua khoảng giá không hề chứa SKU nào.
            var minPrice = query.MinPrice;
            var maxPrice = query.MaxPrice;
            products = products.Where(p => p.Skus.Any(s =>
                (minPrice == null || s.Price >= minPrice) && (maxPrice == null || s.Price <= maxPrice)));
        }

        var totalCount = await products.CountAsync(ct);

        products = query.Sort switch
        {
            StorefrontSort.PriceAsc => products.OrderBy(p => p.Skus.Min(s => s.Price)),
            StorefrontSort.PriceDesc => products.OrderByDescending(p => p.Skus.Min(s => s.Price)),
            StorefrontSort.Newest => products.OrderByDescending(p => p.CreatedAt).ThenByDescending(p => p.Id),
            _ => normalizedQ.Length > 0
                ? products.OrderByDescending(p => p.NormalizedTitle == normalizedQ).ThenByDescending(p => p.Id)
                : products.OrderByDescending(p => p.Id)
        };

        var pageItems = await products.Skip((page - 1) * PageSize).Take(PageSize).ToListAsync(ct);
        var cards = await BuildCardsAsync(pageItems, ct);
        return new PagedResult<ProductCard>(cards, page, PageSize, totalCount);
    }

    public async Task<IReadOnlyList<ProductCard>> GetByIdsAsync(IReadOnlyList<int> productIds, CancellationToken ct = default)
    {
        if (productIds.Count == 0) return [];
        var items = await db.Products.AsNoTracking().Include(p => p.Skus)
            .Where(p => p.IsPublished && productIds.Contains(p.Id)).ToListAsync(ct);
        var cards = await BuildCardsAsync(items, ct);
        var byId = cards.ToDictionary(c => c.ProductId);
        // Giữ nguyên thứ tự productIds truyền vào (ví dụ FeaturedSortOrder), bỏ qua id không còn tồn tại/chưa publish.
        return productIds.Where(byId.ContainsKey).Select(id => byId[id]).ToList();
    }

    private async Task<List<ProductCard>> BuildCardsAsync(List<Product> pageItems, CancellationToken ct)
    {
        if (pageItems.Count == 0) return [];

        var categoryNames = await db.Categories.AsNoTracking().ToDictionaryAsync(c => c.Id, c => c.Name, ct);
        var sellerIds = pageItems.Select(p => p.SellerId).Distinct().ToList();
        var sellerNames = await SellerDisplay.LoadNamesAsync(db, sellerIds, ct);
        var ratings = await reviews.GetAverageRatingsAsync(pageItems.Select(p => p.Id), ct);

        return pageItems.Select(p =>
        {
            var rating = ratings.TryGetValue(p.Id, out var agg) ? agg : new ReviewAggregate(null, 0);
            return new ProductCard(
                p.Id, p.Title, p.SellerId, sellerNames.GetValueOrDefault(p.SellerId, "Người bán"),
                p.CategoryId, categoryNames.TryGetValue(p.CategoryId, out var name) ? name : "",
                p.Skus.Count == 0 ? 0 : p.Skus.Min(s => s.Price),
                p.Skus.Any(s => s.Format == BookFormat.Physical),
                p.Skus.Any(s => s.Format == BookFormat.Ebook),
                p.Skus.Any(s => s.Stock is null || s.Stock > 0),
                rating.Avg, rating.Count, p.CreatedAt,
                p.Skus.Select(s => new SkuOption(s.Id, s.Name, s.Format, s.Price, s.Stock)).ToList(),
                p.Author, p.CoverImagePath);
        }).ToList();
    }
}

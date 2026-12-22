using BookHaven.Web.Data;
using BookHaven.Web.Models.Catalog;
using BookHaven.Web.Models.Ordering;
using Microsoft.EntityFrameworkCore;

namespace BookHaven.Web.Services.Storefront;

public enum StorefrontSort { Relevance, PriceAsc, PriceDesc, Newest, BestSelling }   // UI-03: thêm BestSelling (BUY-04 "bán chạy")

/// <summary>BUY-03/04: tham số tìm kiếm + lọc. Bind trực tiếp từ query string ([FromQuery]).</summary>
public class StorefrontSearchQuery
{
    public string? Q { get; set; }
    public int? CategoryId { get; set; }
    public BookFormat? Format { get; set; }
    public long? MinPrice { get; set; }
    public long? MaxPrice { get; set; }
    /// <summary>UI-03 (BUY-04): lọc theo tác giả (không dấu), nhà xuất bản, đánh giá trung bình tối thiểu (1–5).</summary>
    public string? Author { get; set; }
    public string? Publisher { get; set; }
    public int? MinRating { get; set; }
    public StorefrontSort Sort { get; set; } = StorefrontSort.Relevance;
    public int Page { get; set; } = 1;
    /// <summary>Chỉ ShopController gán (không bind từ form công khai) để giới hạn theo 1 seller.</summary>
    public string? SellerId { get; set; }
}

public record SkuOption(int SkuId, string Name, BookFormat Format, long Price, int? Stock, bool HasEbookFile = true);

public record ProductCard(
    int ProductId, string Title, string SellerId, string SellerLabel,
    int CategoryId, string CategoryName, long MinPrice, bool HasPhysical, bool HasEbook,
    bool AnyInStock, double? AvgRating, int ReviewCount, DateTime CreatedAt,
    IReadOnlyList<SkuOption> Skus,
    string? Author = null, string? CoverUrl = null,   // UI-02 (Hiệp): tác giả + ảnh bìa cho thẻ sách
    string? Description = null);                      // UI-03 (Hiệp): mô tả ngắn cho hero trang chủ

/// <summary>UI-03 (Hiệp): model cho partial _AddToCart (nút "+ Giỏ" dùng chung ở thẻ sách và hero trang chủ).</summary>
public record AddToCartButton(ProductCard Card, bool Large = false);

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
        ["author"] = q.Author,
        ["publisher"] = q.Publisher,
        ["minRating"] = q.MinRating?.ToString(),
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

    private static readonly OrderStatus[] SoldStatuses =
        [OrderStatus.AwaitingConfirmation, OrderStatus.Shipping, OrderStatus.Delivered, OrderStatus.ReturnRequested, OrderStatus.Completed];

    public async Task<PagedResult<ProductCard>> SearchAsync(StorefrontSearchQuery query, CancellationToken ct = default)
    {
        var page = Paging.Clamp(query.Page);
        IQueryable<Product> products = db.Products.AsNoTracking().Include(p => p.Skus).WhereVisible();   // ADM-02: đang bán + đã duyệt

        if (!string.IsNullOrWhiteSpace(query.SellerId))
            products = products.Where(p => p.SellerId == query.SellerId);

        // UI-03 (BUY-03): 1 ô tìm cho tên sách, tác giả (đều không dấu) hoặc ISBN (gõ kèm dấu gạch được).
        var normalizedQ = VietnameseSearch.Normalize(query.Q);
        if (normalizedQ.Length > 0)
        {
            var isbnQ = new string((query.Q ?? "").Where(c => char.IsAsciiDigit(c) || c is 'x' or 'X').ToArray()).ToUpperInvariant();
            var matchIsbn = isbnQ.Length is 10 or 13;
            products = products.Where(p => p.NormalizedTitle.Contains(normalizedQ)
                || (p.NormalizedAuthor != null && p.NormalizedAuthor.Contains(normalizedQ))
                || (matchIsbn && p.Isbn == isbnQ));
        }

        var normalizedAuthor = VietnameseSearch.Normalize(query.Author);
        if (normalizedAuthor.Length > 0)
            products = products.Where(p => p.NormalizedAuthor != null && p.NormalizedAuthor.Contains(normalizedAuthor));

        // Lọc NXB cũng không dấu, không phân biệt hoa thường (gõ "kim dong" ra "NXB Kim Đồng").
        var normalizedPublisher = VietnameseSearch.Normalize(query.Publisher);
        if (normalizedPublisher.Length > 0)
            products = products.Where(p => p.NormalizedPublisher != null && p.NormalizedPublisher.Contains(normalizedPublisher));

        if (query.MinRating is int minRating and >= 1 and <= 5)
            products = products.Where(p => db.Reviews.Where(r => r.ProductId == p.Id).Average(r => (double?)r.Rating) >= minRating);

        if (query.CategoryId is int categoryId)
        {
            var childIds = await db.Categories.AsNoTracking()
                .Where(c => c.ParentId == categoryId).Select(c => c.Id).ToListAsync(ct);
            var categoryIds = new List<int> { categoryId };
            categoryIds.AddRange(childIds);
            products = products.Where(p => categoryIds.Contains(p.CategoryId));
        }

        var (format, minPrice, maxPrice) = (query.Format, query.MinPrice, query.MaxPrice);
        if (query.Format is not null || query.MinPrice is not null || query.MaxPrice is not null)
        {
            // Một SKU duy nhất phải thỏa cả định dạng lẫn 2 chặn giá: lọc "Ebook, dưới 50.000đ"
            // không được ra sách có ebook 80.000đ chỉ vì bản giấy giá 45.000đ.
            products = products.Where(p => p.Skus.Any(s => (format == null || s.Format == format)
                && (minPrice == null || s.Price >= minPrice) && (maxPrice == null || s.Price <= maxPrice)));
        }

        var totalCount = await products.CountAsync(ct);

        products = query.Sort switch
        {
            // Sắp theo giá của phiên bản khớp bộ lọc, cùng giá hiện trên thẻ: đang lọc "Ebook" thì không sắp theo giá bản giấy.
            StorefrontSort.PriceAsc => products.OrderBy(p => p.Skus.Where(s => (format == null || s.Format == format)
                && (minPrice == null || s.Price >= minPrice) && (maxPrice == null || s.Price <= maxPrice)).Min(s => s.Price)),
            StorefrontSort.PriceDesc => products.OrderByDescending(p => p.Skus.Where(s => (format == null || s.Format == format)
                && (minPrice == null || s.Price >= minPrice) && (maxPrice == null || s.Price <= maxPrice)).Min(s => s.Price)),
            StorefrontSort.Newest => products.OrderByDescending(p => p.CreatedAt).ThenByDescending(p => p.Id),
            // UI-03: bán chạy = tổng số lượng trong các đơn còn hiệu lực (bỏ đơn chờ thanh toán, đã hủy, đã hoàn tiền).
            StorefrontSort.BestSelling => products
                .OrderByDescending(p => db.Orders.Where(o => SoldStatuses.Contains(o.Status))
                    .SelectMany(o => o.Items).Where(i => i.ProductId == p.Id).Sum(i => (int?)i.Quantity) ?? 0)
                .ThenByDescending(p => p.Id),
            _ => normalizedQ.Length > 0
                ? products.OrderByDescending(p => p.NormalizedTitle == normalizedQ).ThenByDescending(p => p.Id)
                : products.OrderByDescending(p => p.Id)
        };

        var pageItems = await products.Skip((page - 1) * PageSize).Take(PageSize).ToListAsync(ct);
        var cards = await BuildCardsAsync(pageItems, s => (format == null || s.Format == format)
            && (minPrice == null || s.Price >= minPrice) && (maxPrice == null || s.Price <= maxPrice), ct);
        return new PagedResult<ProductCard>(cards, page, PageSize, totalCount);
    }

    public async Task<IReadOnlyList<ProductCard>> GetByIdsAsync(IReadOnlyList<int> productIds, CancellationToken ct = default)
    {
        if (productIds.Count == 0) return [];
        var items = await db.Products.AsNoTracking().Include(p => p.Skus)
            .WhereVisible().Where(p => productIds.Contains(p.Id)).ToListAsync(ct);
        var cards = await BuildCardsAsync(items, _ => true, ct);
        var byId = cards.ToDictionary(c => c.ProductId);
        // Giữ nguyên thứ tự productIds truyền vào (ví dụ FeaturedSortOrder), bỏ qua id không còn tồn tại/chưa publish.
        return productIds.Where(byId.ContainsKey).Select(id => byId[id]).ToList();
    }

    private async Task<List<ProductCard>> BuildCardsAsync(List<Product> pageItems, Func<Sku, bool> priced, CancellationToken ct)
    {
        if (pageItems.Count == 0) return [];

        var categoryNames = await db.Categories.AsNoTracking().ToDictionaryAsync(c => c.Id, c => c.Name, ct);
        var sellerIds = pageItems.Select(p => p.SellerId).Distinct().ToList();
        var sellerNames = await SellerDisplay.LoadNamesAsync(db, sellerIds, ct);
        var ebookSkuIds = pageItems.SelectMany(p => p.Skus).Where(s => s.Format == BookFormat.Ebook).Select(s => s.Id).ToList();
        var withFile = ebookSkuIds.Count == 0 ? [] : await db.EbookFiles.AsNoTracking()
            .Where(f => ebookSkuIds.Contains(f.SkuId)).Select(f => f.SkuId).ToHashSetAsync(ct);
        var ratings = await reviews.GetAverageRatingsAsync(pageItems.Select(p => p.Id), ct);

        return pageItems.Select(p =>
        {
            var rating = ratings.TryGetValue(p.Id, out var agg) ? agg : new ReviewAggregate(null, 0);
            return new ProductCard(
                p.Id, p.Title, p.SellerId, sellerNames.GetValueOrDefault(p.SellerId, "Người bán"),
                p.CategoryId, categoryNames.TryGetValue(p.CategoryId, out var name) ? name : "",
                p.Skus.Where(priced).Select(s => s.Price).DefaultIfEmpty().Min(),
                p.Skus.Any(s => s.Format == BookFormat.Physical),
                p.Skus.Any(s => s.Format == BookFormat.Ebook),
                p.Skus.Any(s => s.Stock is null || s.Stock > 0),
                rating.Avg, rating.Count, p.CreatedAt,
                p.Skus.Select(s => new SkuOption(s.Id, s.Name, s.Format, s.Price, s.Stock, s.Format != BookFormat.Ebook || withFile.Contains(s.Id))).ToList(),
                p.Author, p.CoverImagePath, p.Description);
        }).ToList();
    }
}

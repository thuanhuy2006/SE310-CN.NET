using BookHaven.Web.Data;
using BookHaven.Web.Models.Catalog;
using Microsoft.EntityFrameworkCore;

namespace BookHaven.Web.Services.Storefront;

public record BookCategoryCrumb(int Id, string Name);

/// <summary>UI-04 (Hiệp, BUY-05): dữ liệu trang chi tiết sách.</summary>
public record BookDetail(
    int ProductId, string Title, string Slug,
    string? Author, string? Publisher, int? PublishYear, int? PageCount, string? Isbn, string? Description, string? CoverUrl,
    string SellerId, string SellerName,
    IReadOnlyList<BookCategoryCrumb> Categories,    // thể loại cha → con (để làm breadcrumb + dòng "Thể loại")
    ReviewAggregate Rating,
    IReadOnlyList<SkuOption> Skus,
    PagedResult<ProductReview> Reviews)
{
    public bool HasPhysical => Skus.Any(s => s.Format == BookFormat.Physical);
    public bool HasEbook => Skus.Any(s => s.Format == BookFormat.Ebook);
    /// <summary>SKU ebook đầu tiên (chỉ hiện nút Đọc thử cho các sách có nội dung chương mẫu trong DemoEditions).</summary>
    public int? PreviewSkuId => DemoEditions.HasChapters(Title)
        ? Skus.Where(s => s.Format == BookFormat.Ebook).OrderBy(s => s.Price).Select(s => (int?)s.SkuId).FirstOrDefault()
        : null;
    public string CategoryName => Categories.Count == 0 ? "" : Categories[^1].Name;

    /// <summary>Thẻ sách tương ứng — để dùng lại partial _AddToCart / bìa vẽ sẵn.</summary>
    public ProductCard ToCard() => new(ProductId, Title, SellerId, SellerName, Categories.Count == 0 ? 0 : Categories[^1].Id,
        CategoryName, Skus.Count == 0 ? 0 : Skus.Min(s => s.Price), HasPhysical, HasEbook,
        Skus.Any(s => s.Stock is null || s.Stock > 0), Rating.Avg, Rating.Count, default, Skus, Author, CoverUrl, Description);
}

public interface IBookDetailService
{
    /// <summary>Null nếu không có sách hoặc sách chưa công bố (trang trả 404).</summary>
    Task<BookDetail?> GetAsync(int productId, int reviewPage = 1, CancellationToken ct = default);
}

public class BookDetailService(ApplicationDbContext db, IReviewService reviews) : IBookDetailService
{
    public async Task<BookDetail?> GetAsync(int productId, int reviewPage = 1, CancellationToken ct = default)
    {
        var product = await db.Products.AsNoTracking().Include(p => p.Skus).WhereVisible()   // ADM-02: chưa duyệt / bị gỡ → 404
            .SingleOrDefaultAsync(p => p.Id == productId, ct);
        if (product is null) return null;

        var crumbs = new List<BookCategoryCrumb>();
        var category = await db.Categories.AsNoTracking().SingleOrDefaultAsync(c => c.Id == product.CategoryId, ct);
        if (category is not null)
        {
            if (category.ParentId is int parentId
                && await db.Categories.AsNoTracking().SingleOrDefaultAsync(c => c.Id == parentId, ct) is { } parent)
                crumbs.Add(new BookCategoryCrumb(parent.Id, parent.Name));
            crumbs.Add(new BookCategoryCrumb(category.Id, category.Name));
        }

        var sellerNames = await SellerDisplay.LoadNamesAsync(db, [product.SellerId], ct);
        var ebookSkuIds = product.Skus.Where(s => s.Format == BookFormat.Ebook).Select(s => s.Id).ToList();
        var fileSkuIds = ebookSkuIds.Count == 0
            ? new HashSet<int>()
            : await db.EbookFiles.AsNoTracking().Where(f => ebookSkuIds.Contains(f.SkuId)).Select(f => f.SkuId).ToHashSetAsync(ct);
        var skus = product.Skus
            .OrderBy(s => s.Format).ThenBy(s => s.Price).ThenBy(s => s.Id)
            .Select(s => new SkuOption(s.Id, s.Name, s.Format, s.Price, s.Stock, s.Format != BookFormat.Ebook || fileSkuIds.Contains(s.Id)))
            .ToList();

        return new BookDetail(
            product.Id, product.Title,
            BookLinks.FromNormalized(string.IsNullOrEmpty(product.NormalizedTitle) ? VietnameseSearch.Normalize(product.Title) : product.NormalizedTitle),
            product.Author, product.Publisher, product.PublishYear, product.PageCount, product.Isbn, product.Description, product.CoverImagePath,
            product.SellerId, sellerNames.GetValueOrDefault(product.SellerId, "Người bán"),
            crumbs,
            await reviews.GetAverageRatingAsync(product.Id, ct),
            skus,
            await reviews.GetProductReviewsAsync(product.Id, reviewPage, ct));
    }
}

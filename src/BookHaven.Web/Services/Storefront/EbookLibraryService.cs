using BookHaven.Web.Data;
using BookHaven.Web.Models.Catalog;
using BookHaven.Web.Models.Ordering;
using Microsoft.EntityFrameworkCore;

namespace BookHaven.Web.Services.Storefront;

/// <summary>1 ebook trong Tủ ebook: mỗi SKU 1 dòng, lấy đơn mua gần nhất.</summary>
public record LibraryBook(
    int SkuId, int ProductId, string Title, string Slug, string? Author, string? CoverUrl, string CategoryName,
    string SkuName, string OrderCode, DateTime PurchasedAt);

public record ReaderChapter(int Number, string Title, bool Locked);

/// <summary>Dữ liệu 1 lần mở trình đọc. Paragraphs rỗng khi chương đang mở bị khóa (không bao giờ gửi chữ của chương khóa).</summary>
public record ReaderPage(
    int SkuId, int ProductId, string Title, string Slug, string? Author, string SkuName, long Price, int? Stock,
    bool HasFullAccess, string? Watermark,
    IReadOnlyList<ReaderChapter> Chapters, ReaderChapter Current, IReadOnlyList<string> Paragraphs)
{
    public int TotalChapters => Chapters.Count;
    public ReaderChapter? Previous => Chapters.LastOrDefault(c => c.Number < Current.Number);
    public ReaderChapter? Next => Chapters.FirstOrDefault(c => c.Number > Current.Number);
}

public enum LibrarySort { Recent, Title }

/// <summary>
/// UI-04 (Hiệp, BUY-18): Tủ ebook + trình đọc trên Razor — chuyển từ API React cũ (Controllers/ShopController, đã xóa).
/// Quyền đọc: người mua có đơn Delivered/Completed chứa đúng SKU ebook. Đơn bị hoàn tiền/đang trả hàng thì không còn quyền.
/// Chưa mua (kể cả khách chưa đăng nhập): chỉ đọc thử <see cref="FreePreviewChapters"/> chương đầu.
/// </summary>
public interface IEbookLibraryService
{
    Task<IReadOnlyList<LibraryBook>> GetLibraryAsync(string buyerId, LibrarySort sort = LibrarySort.Recent, CancellationToken ct = default);

    /// <summary>Null nếu SKU không phải ebook của sách đã công bố.</summary>
    Task<ReaderPage?> OpenAsync(int skuId, int chapter, string? userId, string? userEmail, CancellationToken ct = default);
}

public class EbookLibraryService(ApplicationDbContext db) : IEbookLibraryService
{
    public const int FreePreviewChapters = 2;

    private static readonly OrderStatus[] OwnedStatuses = [OrderStatus.Delivered, OrderStatus.Completed];

    public async Task<IReadOnlyList<LibraryBook>> GetLibraryAsync(string buyerId, LibrarySort sort = LibrarySort.Recent, CancellationToken ct = default)
    {
        var rows = await (from order in db.Orders.AsNoTracking()
                          where order.Group.BuyerId == buyerId && OwnedStatuses.Contains(order.Status)
                          from item in order.Items
                          where item.Format == BookFormat.Ebook
                          join sku in db.Skus.AsNoTracking() on item.SkuId equals sku.Id
                          join category in db.Categories.AsNoTracking() on sku.Product.CategoryId equals category.Id into categories
                          from category in categories.DefaultIfEmpty()
                          select new
                          {
                              SkuId = sku.Id,
                              sku.ProductId,
                              sku.Product.Title,
                              sku.Product.NormalizedTitle,
                              sku.Product.Author,
                              sku.Product.CoverImagePath,
                              CategoryName = category == null ? "" : category.Name,
                              SkuName = sku.Name,
                              order.Code,
                              PurchasedAt = order.PaidAt ?? order.CreatedAt
                          }).ToListAsync(ct);

        var books = rows
            .GroupBy(r => r.SkuId)
            .Select(g => g.OrderByDescending(r => r.PurchasedAt).First())
            .Select(r => new LibraryBook(r.SkuId, r.ProductId, r.Title, SlugOf(r.NormalizedTitle, r.Title), r.Author, r.CoverImagePath,
                r.CategoryName, r.SkuName, r.Code, r.PurchasedAt));
        return (sort == LibrarySort.Title
                ? books.OrderBy(b => VietnameseSearch.Normalize(b.Title), StringComparer.Ordinal)
                : books.OrderByDescending(b => b.PurchasedAt).ThenByDescending(b => b.SkuId))
            .ToList();
    }

    public async Task<ReaderPage?> OpenAsync(int skuId, int chapter, string? userId, string? userEmail, CancellationToken ct = default)
    {
        var row = await db.Skus.AsNoTracking()
            .Where(s => s.Id == skuId && s.Format == BookFormat.Ebook && s.Product.IsPublished)
            .Select(s => new
            {
                s.Id, s.ProductId, s.Name, s.Price, s.Stock,
                s.Product.Title, s.Product.NormalizedTitle, s.Product.Author, s.Product.Description
            })
            .SingleOrDefaultAsync(ct);
        if (row is null) return null;

        var ownedOrderCode = string.IsNullOrEmpty(userId)
            ? null
            : await db.Orders.AsNoTracking()
                .Where(o => o.Group.BuyerId == userId && OwnedStatuses.Contains(o.Status)
                    && o.Items.Any(i => i.SkuId == skuId && i.Format == BookFormat.Ebook))
                .OrderByDescending(o => o.PaidAt ?? o.CreatedAt)
                .Select(o => o.Code)
                .FirstOrDefaultAsync(ct);
        var hasFullAccess = ownedOrderCode is not null;

        // Nội dung chương: dữ liệu demo (Data/DemoEditions). Khi có tệp ebook thật (SEL-11) thì thay nguồn ở đây.
        var all = DemoEditions.GetChapters(row.Title, row.Author, row.Description);
        var chapters = all.Select((c, index) => new ReaderChapter(c.Number, c.Title, !hasFullAccess && index >= FreePreviewChapters)).ToList();
        var current = chapters.FirstOrDefault(c => c.Number == chapter) ?? chapters[0];
        var paragraphs = current.Locked ? [] : all.First(c => c.Number == current.Number).Paragraphs;

        return new ReaderPage(row.Id, row.ProductId, row.Title, SlugOf(row.NormalizedTitle, row.Title), row.Author, row.Name, row.Price, row.Stock,
            hasFullAccess, hasFullAccess ? $"{userEmail ?? "Người mua"} · #{ownedOrderCode}" : null,
            chapters, current, paragraphs);
    }

    private static string SlugOf(string? normalizedTitle, string title) =>
        string.IsNullOrEmpty(normalizedTitle) ? BookLinks.Slug(title) : BookLinks.FromNormalized(normalizedTitle);
}

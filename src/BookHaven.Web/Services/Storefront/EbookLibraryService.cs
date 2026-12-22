using BookHaven.Web.Data;
using BookHaven.Web.Models.Catalog;
using BookHaven.Web.Models.Ordering;
using BookHaven.Web.Services.Catalog;
using BookHaven.Web.Services.Integration;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BookHaven.Web.Services.Storefront;

/// <summary>1 ebook trong Tủ ebook: mỗi SKU 1 dòng, lấy đơn mua gần nhất (hoặc license còn lượt tải).</summary>
public record LibraryBook(
    int SkuId, int ProductId, string Title, string Slug, string? Author, string? CoverUrl, string CategoryName,
    string SkuName, string OrderCode, DateTime PurchasedAt,
    bool HasPdf = false, long? FileSizeBytes = null, int DownloadCount = 0,
    int MaxDownloads = EbookLicenseService.MaxDownloads, bool HasChapterReader = false);

public record ReaderChapter(int Number, string Title, bool Locked);

/// <summary>Dữ liệu 1 lần mở trình đọc theo chương. Paragraphs rỗng khi chương đang mở bị khóa.</summary>
public record ReaderPage(
    int SkuId, int ProductId, string Title, string Slug, string? Author, string SkuName, long Price, int? Stock,
    bool HasFullAccess, string? Watermark,
    IReadOnlyList<ReaderChapter> Chapters, ReaderChapter Current, IReadOnlyList<string> Paragraphs)
{
    public int TotalChapters => Chapters.Count;
    public ReaderChapter? Previous => Chapters.LastOrDefault(c => c.Number < Current.Number);
    public ReaderChapter? Next => Chapters.FirstOrDefault(c => c.Number > Current.Number);
}

public record EbookPdfViewer(
    int SkuId, int ProductId, string Title, string Slug, string? Author, string SkuName,
    string OriginalName, long SizeBytes, string OrderCode, string Watermark,
    int DownloadCount, int MaxDownloads, bool HasChapterReader);

public record EbookPdfFileAccess(
    string StoredName, string OriginalName, long SizeBytes, int DownloadCount, int MaxDownloads);

public enum EbookDownloadFailure { None, Forbidden, FileMissing, LimitReached }

public record EbookDownloadOutcome(EbookDownloadFailure Failure, EbookPdfFileAccess? File = null);

public enum LibrarySort { Recent, Title }

/// <summary>
/// BUY-18: Tủ ebook, trình đọc PDF trực tuyến, tải tệp giới hạn 5 lượt và trình đọc thử theo chương (DemoEditions).
/// </summary>
public interface IEbookLibraryService
{
    Task<IReadOnlyList<LibraryBook>> GetLibraryAsync(string buyerId, LibrarySort sort = LibrarySort.Recent, CancellationToken ct = default);

    /// <summary>Trình đọc theo chương (chỉ cho 6 ấn bản trong DemoEditions). Người đã mua luôn đọc được kể cả khi sách bị ẩn/gỡ.</summary>
    Task<ReaderPage?> OpenAsync(int skuId, int chapter, string? userId, string? userEmail, CancellationToken ct = default);

    /// <summary>Trang xem PDF trực tuyến cho người mua đang có license hợp lệ.</summary>
    Task<EbookPdfViewer?> OpenPdfViewerAsync(int skuId, string buyerId, string? userEmail, CancellationToken ct = default);

    /// <summary>Kiểm tra quyền mở luồng PDF inline (không tăng DownloadCount).</summary>
    Task<EbookPdfFileAccess?> OpenPdfFileAsync(int skuId, string buyerId, CancellationToken ct = default);

    /// <summary>Tăng lượt tải bằng UPDATE có điều kiện DownloadCount &lt; 5 và trả thông tin tệp để tải về.</summary>
    Task<EbookDownloadOutcome> DownloadPdfAsync(int skuId, string buyerId, CancellationToken ct = default);
}

public class EbookLibraryService : IEbookLibraryService
{
    public const int FreePreviewChapters = 2;

    private static readonly OrderStatus[] OwnedStatuses = [OrderStatus.Delivered, OrderStatus.Completed];

    private readonly ApplicationDbContext db;
    private readonly IEbookLicenseService licenses;

    public EbookLibraryService(ApplicationDbContext db) : this(db, new EbookLicenseService(db, TimeProvider.System)) { }

    [ActivatorUtilitiesConstructor]
    public EbookLibraryService(ApplicationDbContext db, IEbookLicenseService licenses)
    {
        this.db = db;
        this.licenses = licenses;
    }

    public async Task<IReadOnlyList<LibraryBook>> GetLibraryAsync(string buyerId, LibrarySort sort = LibrarySort.Recent, CancellationToken ct = default)
    {
        await EnsureLicensesForBuyerAsync(buyerId, null, ct);

        var rows = await (from lic in db.EbookLicenses.AsNoTracking()
                          join order in db.Orders.AsNoTracking() on lic.OrderId equals order.Id
                          join sku in db.Skus.AsNoTracking() on lic.SkuId equals sku.Id
                          join category in db.Categories.AsNoTracking() on sku.Product.CategoryId equals category.Id into categories
                          from category in categories.DefaultIfEmpty()
                          join file in db.EbookFiles.AsNoTracking() on sku.Id equals file.SkuId into files
                          from file in files.DefaultIfEmpty()
                          where lic.BuyerId == buyerId
                              && !lic.IsRevoked
                              && OwnedStatuses.Contains(order.Status)
                              && sku.Format == BookFormat.Ebook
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
                              PurchasedAt = order.PaidAt ?? order.CreatedAt,
                              lic.Id,
                              lic.DownloadCount,
                              HasPdf = file != null,
                              FileSizeBytes = file == null ? (long?)null : file.ApprovedSizeBytes ?? file.SizeBytes
                          }).ToListAsync(ct);

        var books = rows
            .GroupBy(r => r.SkuId)
            .Select(g =>
            {
                var latest = g.OrderByDescending(r => r.PurchasedAt).ThenByDescending(r => r.Id).First();
                var activeDownloadCount = g.OrderBy(r => r.DownloadCount).ThenByDescending(r => r.Id).First().DownloadCount;
                return new LibraryBook(
                    latest.SkuId,
                    latest.ProductId,
                    latest.Title,
                    SlugOf(latest.NormalizedTitle, latest.Title),
                    latest.Author,
                    latest.CoverImagePath,
                    latest.CategoryName,
                    latest.SkuName,
                    latest.Code,
                    latest.PurchasedAt,
                    latest.HasPdf,
                    latest.FileSizeBytes,
                    activeDownloadCount,
                    EbookLicenseService.MaxDownloads,
                    DemoEditions.HasChapters(latest.Title));
            });

        return (sort == LibrarySort.Title
                ? books.OrderBy(b => VietnameseSearch.Normalize(b.Title), StringComparer.Ordinal)
                : books.OrderByDescending(b => b.PurchasedAt).ThenByDescending(b => b.SkuId))
            .ToList();
    }

    public async Task<ReaderPage?> OpenAsync(int skuId, int chapter, string? userId, string? userEmail, CancellationToken ct = default)
    {
        var row = await db.Skus.AsNoTracking()
            .Where(s => s.Id == skuId && s.Format == BookFormat.Ebook)
            .Select(s => new
            {
                s.Id,
                s.ProductId,
                s.Name,
                s.Price,
                s.Stock,
                s.Product.Title,
                s.Product.NormalizedTitle,
                s.Product.Author,
                s.Product.IsPublished,
                s.Product.ModerationStatus
            })
            .SingleOrDefaultAsync(ct);
        if (row is null) return null;

        var all = DemoEditions.TryGetChapters(row.Title);
        if (all is null || all.Count == 0) return null;

        string? ownedOrderCode = null;
        if (!string.IsNullOrEmpty(userId))
        {
            await EnsureLicensesForBuyerAsync(userId, skuId, ct);
            ownedOrderCode = await (from lic in db.EbookLicenses.AsNoTracking()
                                    join order in db.Orders.AsNoTracking() on lic.OrderId equals order.Id
                                    where lic.BuyerId == userId
                                        && lic.SkuId == skuId
                                        && !lic.IsRevoked
                                        && OwnedStatuses.Contains(order.Status)
                                    orderby (order.PaidAt ?? order.CreatedAt) descending, lic.Id descending
                                    select order.Code)
                .FirstOrDefaultAsync(ct);
        }

        var hasFullAccess = ownedOrderCode is not null;
        // P2-09: người đã mua luôn đọc được kể cả khi sách bị ẩn hoặc bị Admin gỡ; khách/chưa mua thì 404.
        if (!hasFullAccess && !(row.IsPublished && row.ModerationStatus == ModerationStatus.Approved))
            return null;

        var chapters = all.Select((c, index) => new ReaderChapter(c.Number, c.Title, !hasFullAccess && index >= FreePreviewChapters)).ToList();
        var current = chapters.FirstOrDefault(c => c.Number == chapter) ?? chapters[0];
        var paragraphs = current.Locked ? [] : all.First(c => c.Number == current.Number).Paragraphs;

        return new ReaderPage(
            row.Id,
            row.ProductId,
            row.Title,
            SlugOf(row.NormalizedTitle, row.Title),
            row.Author,
            row.Name,
            row.Price,
            row.Stock,
            hasFullAccess,
            hasFullAccess ? $"{userEmail ?? "Người mua"} · #{ownedOrderCode}" : null,
            chapters,
            current,
            paragraphs);
    }

    public async Task<EbookPdfViewer?> OpenPdfViewerAsync(int skuId, string buyerId, string? userEmail, CancellationToken ct = default)
    {
        if (string.IsNullOrEmpty(buyerId)) return null;
        await EnsureLicensesForBuyerAsync(buyerId, skuId, ct);

        var owned = await (from lic in db.EbookLicenses.AsNoTracking()
                           join order in db.Orders.AsNoTracking() on lic.OrderId equals order.Id
                           join sku in db.Skus.AsNoTracking() on lic.SkuId equals sku.Id
                           join file in db.EbookFiles.AsNoTracking() on sku.Id equals file.SkuId
                           where lic.BuyerId == buyerId
                               && lic.SkuId == skuId
                               && !lic.IsRevoked
                               && OwnedStatuses.Contains(order.Status)
                               && sku.Format == BookFormat.Ebook
                           orderby lic.DownloadCount ascending, (order.PaidAt ?? order.CreatedAt) descending, lic.Id descending
                           select new
                           {
                               sku.Id,
                               sku.ProductId,
                               sku.Product.Title,
                               sku.Product.NormalizedTitle,
                               sku.Product.Author,
                               SkuName = sku.Name,
                               OriginalName = file.ApprovedOriginalName ?? file.OriginalName,
                               SizeBytes = file.ApprovedSizeBytes ?? file.SizeBytes,
                               OrderCode = order.Code,
                               lic.DownloadCount
                           }).FirstOrDefaultAsync(ct);

        if (owned is null) return null;

        return new EbookPdfViewer(
            owned.Id,
            owned.ProductId,
            owned.Title,
            SlugOf(owned.NormalizedTitle, owned.Title),
            owned.Author,
            owned.SkuName,
            owned.OriginalName,
            owned.SizeBytes,
            owned.OrderCode,
            $"{userEmail ?? "Người mua"} · #{owned.OrderCode}",
            owned.DownloadCount,
            EbookLicenseService.MaxDownloads,
            DemoEditions.HasChapters(owned.Title));
    }

    public async Task<EbookPdfFileAccess?> OpenPdfFileAsync(int skuId, string buyerId, CancellationToken ct = default)
    {
        if (string.IsNullOrEmpty(buyerId)) return null;
        await EnsureLicensesForBuyerAsync(buyerId, skuId, ct);

        var owned = await (from lic in db.EbookLicenses.AsNoTracking()
                           join order in db.Orders.AsNoTracking() on lic.OrderId equals order.Id
                           join sku in db.Skus.AsNoTracking() on lic.SkuId equals sku.Id
                           join file in db.EbookFiles.AsNoTracking() on sku.Id equals file.SkuId
                           where lic.BuyerId == buyerId
                               && lic.SkuId == skuId
                               && !lic.IsRevoked
                               && OwnedStatuses.Contains(order.Status)
                               && sku.Format == BookFormat.Ebook
                           orderby lic.DownloadCount ascending, lic.Id descending
                           select new EbookPdfFileAccess(
                               file.ApprovedStoredName ?? file.StoredName,
                               file.ApprovedOriginalName ?? file.OriginalName,
                               file.ApprovedSizeBytes ?? file.SizeBytes,
                               lic.DownloadCount,
                               EbookLicenseService.MaxDownloads))
            .FirstOrDefaultAsync(ct);

        return owned;
    }

    public async Task<EbookDownloadOutcome> DownloadPdfAsync(int skuId, string buyerId, CancellationToken ct = default)
    {
        if (string.IsNullOrEmpty(buyerId)) return new EbookDownloadOutcome(EbookDownloadFailure.Forbidden);
        await EnsureLicensesForBuyerAsync(buyerId, skuId, ct);

        var activeLicenses = await (from lic in db.EbookLicenses.AsNoTracking()
                                    join order in db.Orders.AsNoTracking() on lic.OrderId equals order.Id
                                    join sku in db.Skus.AsNoTracking() on lic.SkuId equals sku.Id
                                    where lic.BuyerId == buyerId
                                        && lic.SkuId == skuId
                                        && !lic.IsRevoked
                                        && OwnedStatuses.Contains(order.Status)
                                        && sku.Format == BookFormat.Ebook
                                    orderby lic.DownloadCount ascending, lic.Id descending
                                    select new { lic.Id, lic.DownloadCount })
            .ToListAsync(ct);

        if (activeLicenses.Count == 0)
            return new EbookDownloadOutcome(EbookDownloadFailure.Forbidden);

        var file = await db.EbookFiles.AsNoTracking().SingleOrDefaultAsync(f => f.SkuId == skuId, ct);
        if (file is null)
            return new EbookDownloadOutcome(EbookDownloadFailure.FileMissing);

        foreach (var candidate in activeLicenses.Where(l => l.DownloadCount < EbookLicenseService.MaxDownloads))
        {
            var updated = await db.EbookLicenses
                .Where(l => l.Id == candidate.Id
                    && !l.IsRevoked
                    && l.DownloadCount < EbookLicenseService.MaxDownloads
                    && db.Orders.Any(o => o.Id == l.OrderId && OwnedStatuses.Contains(o.Status)))
                .ExecuteUpdateAsync(s => s.SetProperty(l => l.DownloadCount, l => l.DownloadCount + 1), ct);
            if (updated > 0)
            {
                return new EbookDownloadOutcome(
                    EbookDownloadFailure.None,
                    new EbookPdfFileAccess(file.ApprovedStoredName ?? file.StoredName, file.ApprovedOriginalName ?? file.OriginalName, file.ApprovedSizeBytes ?? file.SizeBytes, candidate.DownloadCount + 1, EbookLicenseService.MaxDownloads));
            }
        }

        return new EbookDownloadOutcome(EbookDownloadFailure.LimitReached);
    }

    /// <summary>Bù EbookLicense cho đơn ebook cũ (ví dụ DEMO-EBOOK-1) đã Delivered/Completed trước khi có bảng EbookLicenses.</summary>
    private async Task EnsureLicensesForBuyerAsync(string buyerId, int? skuId, CancellationToken ct)
    {
        var missingOrderIds = await (from order in db.Orders.AsNoTracking()
                                     where order.Group.BuyerId == buyerId && OwnedStatuses.Contains(order.Status)
                                     from item in order.Items
                                     where item.Format == BookFormat.Ebook
                                         && (skuId == null || item.SkuId == skuId.Value)
                                         && !db.EbookLicenses.Any(l => l.OrderId == order.Id && l.SkuId == item.SkuId)
                                     select order.Id)
            .Distinct()
            .ToListAsync(ct);

        foreach (var orderId in missingOrderIds)
            await licenses.GrantForOrderAsync(orderId, ct);
    }

    private static string SlugOf(string? normalizedTitle, string title) =>
        string.IsNullOrEmpty(normalizedTitle) ? BookLinks.Slug(title) : BookLinks.FromNormalized(normalizedTitle);
}

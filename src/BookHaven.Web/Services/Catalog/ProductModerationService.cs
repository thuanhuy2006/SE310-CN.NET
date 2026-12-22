using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using BookHaven.Web.Data;
using BookHaven.Web.Models.Catalog;
using BookHaven.Web.Services.Storefront;
using Microsoft.EntityFrameworkCore;

namespace BookHaven.Web.Services.Catalog;

public sealed record ModerationRow(
    int Id, string Title, string? Author, string? CoverUrl, string SellerId, string SellerName, string CategoryName,
    ModerationStatus Status, bool IsPublished, int SkuCount, long MinPrice, DateTime CreatedAt, DateTime? ReviewedAt);

public sealed record ModerationListResult(
    IReadOnlyList<ModerationRow> Rows, ModerationStatus? Status, IReadOnlyDictionary<ModerationStatus, int> Counts,
    int Page, int PageSize, int TotalCount)
{
    public int PageCount => Math.Max(1, (TotalCount + PageSize - 1) / PageSize);
}

/// <summary>
/// 1 phiên bản bán trên trang duyệt. P1-06: với SKU ebook có thêm thông tin tệp PDF và ảnh giấy tờ quyền phân phối
/// (các tham số tệp để cuối, có giá trị mặc định, để code tạo ModerationSku cũ vẫn chạy).
/// </summary>
public sealed record ModerationSku(int Id, string Name, BookFormat Format, long Price, int? Stock,
    bool HasEbookFile = false, string? EbookFileName = null, long? EbookSizeBytes = null, bool HasLicenseImage = false);

public sealed record ModerationDetail(
    int Id, string Title, string? Author, string? Publisher, int? PublishYear, int? PageCount, string? Isbn,
    string? Description, string? CoverUrl, string SellerId, string SellerName, string? SellerEmail, string CategoryName,
    ModerationStatus Status, string? Note, bool IsPublished, DateTime CreatedAt, DateTime? ReviewedAt, string? ReviewedByEmail,
    IReadOnlyList<ModerationSku> Skus)
{
    /// <summary>Dấu nội dung lúc Admin mở trang. Người bán sửa sách sau đó thì dấu đổi, Admin phải xem lại rồi mới duyệt.</summary>
    public string ContentStamp { get; init; } = "";

    /// <summary>P1-06: số phiên bản ebook chưa có tệp PDF. Lớn hơn 0 thì không duyệt được.</summary>
    public int MissingEbookFileCount => Skus.Count(s => s.Format == BookFormat.Ebook && !s.HasEbookFile);
}

/// <summary>Kết quả 1 quyết định — controller dùng để gửi thông báo cho seller.</summary>
public sealed record ModerationOutcome(int ProductId, string Title, string SellerId, ModerationStatus Status, string? Note)
{
    /// <summary>Tệp PDF bản cũ không còn ai dùng sau khi duyệt bản mới, controller xóa khỏi đĩa.</summary>
    public IReadOnlyList<string> ObsoleteFiles { get; init; } = [];
}

/// <summary>
/// ADM-02 / BR-15: Admin duyệt sách mới, từ chối (bắt buộc lý do) hoặc gỡ sách vi phạm đang bán (bắt buộc lý do).
/// Duyệt được sách đang chờ, bị từ chối hoặc bị gỡ (khôi phục). Từ chối chỉ áp cho sách đang chờ. Gỡ chỉ áp cho sách đã duyệt.
/// P1-06: Admin xem được tệp PDF + ảnh giấy tờ quyền phân phối của từng SKU ebook; không duyệt được khi còn SKU ebook chưa có tệp.
/// </summary>
public sealed class ProductModerationService(ApplicationDbContext db, TimeProvider clock)
{
    public const int PageSize = 20;
    public const int NoteMaxLength = 500;

    public async Task<ModerationListResult> ListAsync(ModerationStatus? status, int page, CancellationToken ct = default)
    {
        page = Paging.Clamp(page);
        var counts = await db.Products.AsNoTracking()
            .GroupBy(p => p.ModerationStatus)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count, ct);
        foreach (var s in Enum.GetValues<ModerationStatus>()) counts.TryAdd(s, 0);

        var query = db.Products.AsNoTracking();
        if (status is ModerationStatus st) query = query.Where(p => p.ModerationStatus == st);
        var total = await query.CountAsync(ct);
        // Chờ duyệt: cũ nhất trước (xử lý theo thứ tự gửi). Các trạng thái khác: mới xử lý gần nhất trước.
        var ordered = status == ModerationStatus.Pending
            ? query.OrderBy(p => p.CreatedAt).ThenBy(p => p.Id)
            : query.OrderByDescending(p => p.ReviewedAt ?? p.CreatedAt).ThenByDescending(p => p.Id);
        var items = await ordered.Skip((page - 1) * PageSize).Take(PageSize)
            .Select(p => new
            {
                p.Id, p.Title, p.Author, p.CoverImagePath, p.SellerId, p.CategoryId, p.ModerationStatus, p.IsPublished,
                p.CreatedAt, p.ReviewedAt, SkuCount = p.Skus.Count, MinPrice = p.Skus.Min(s => (long?)s.Price) ?? 0
            })
            .ToListAsync(ct);

        var sellerNames = await SellerDisplay.LoadNamesAsync(db, items.Select(i => i.SellerId), ct);
        var categoryIds = items.Select(i => i.CategoryId).Distinct().ToList();
        var categories = await db.Categories.AsNoTracking().Where(c => categoryIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.Name, ct);
        var rows = items.Select(i => new ModerationRow(i.Id, i.Title, i.Author, i.CoverImagePath, i.SellerId,
            sellerNames.GetValueOrDefault(i.SellerId, "Người bán"), categories.GetValueOrDefault(i.CategoryId, ""),
            i.ModerationStatus, i.IsPublished, i.SkuCount, i.MinPrice, i.CreatedAt, i.ReviewedAt)).ToList();
        return new ModerationListResult(rows, status, counts, page, PageSize, total);
    }

    public async Task<ModerationDetail?> GetAsync(int productId, CancellationToken ct = default)
    {
        var p = await db.Products.AsNoTracking().Include(x => x.Skus).SingleOrDefaultAsync(x => x.Id == productId, ct);
        if (p is null) return null;
        var sellerNames = await SellerDisplay.LoadNamesAsync(db, [p.SellerId], ct);
        var sellerEmail = await db.Users.AsNoTracking().Where(u => u.Id == p.SellerId).Select(u => u.Email).SingleOrDefaultAsync(ct);
        var reviewer = p.ReviewedById is null ? null
            : await db.Users.AsNoTracking().Where(u => u.Id == p.ReviewedById).Select(u => u.Email).SingleOrDefaultAsync(ct);
        var category = await db.Categories.AsNoTracking().Where(c => c.Id == p.CategoryId).Select(c => c.Name).SingleOrDefaultAsync(ct);
        var skuIds = p.Skus.Select(s => s.Id).ToList();
        var files = await db.EbookFiles.AsNoTracking().Where(f => skuIds.Contains(f.SkuId)).ToDictionaryAsync(f => f.SkuId, ct);
        ModerationSku ToRow(Sku s)
        {
            var file = files.GetValueOrDefault(s.Id);
            return new ModerationSku(s.Id, s.Name, s.Format, s.Price, s.Stock,
                file is not null, file?.OriginalName, file?.SizeBytes, !string.IsNullOrEmpty(file?.LicenseImageName));
        }
        return new ModerationDetail(p.Id, p.Title, p.Author, p.Publisher, p.PublishYear, p.PageCount, p.Isbn, p.Description,
            p.CoverImagePath, p.SellerId, sellerNames.GetValueOrDefault(p.SellerId, "Người bán"), sellerEmail, category ?? "",
            p.ModerationStatus, p.ModerationNote, p.IsPublished, p.CreatedAt, p.ReviewedAt, reviewer,
            p.Skus.OrderBy(s => s.Format).ThenBy(s => s.Price).Select(ToRow).ToList())
        { ContentStamp = Stamp(p, files) };
    }

    private static string Stamp(Product p, IReadOnlyDictionary<int, EbookFile> files)
    {
        // Không tính tồn kho: đơn đặt mới làm tồn kho đổi nhưng nội dung cần duyệt không đổi.
        var content = JsonSerializer.Serialize(new
        {
            p.Title, p.Author, p.Publisher, p.PublishYear, p.PageCount, p.Isbn, p.Description, p.CoverImagePath, p.CategoryId,
            Skus = p.Skus.OrderBy(s => s.Id).Select(s => new
            {
                s.Id, s.Name, s.Format, s.Price, File = files.GetValueOrDefault(s.Id)?.StoredName, License = files.GetValueOrDefault(s.Id)?.LicenseImageName
            })
        });
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(content)))[..16];
    }

    /// <summary>P1-06: tệp ebook của 1 SKU để Admin mở PDF / ảnh giấy tờ (null nếu chưa có).</summary>
    public Task<EbookFile?> GetEbookFileAsync(int skuId, CancellationToken ct = default) =>
        db.EbookFiles.AsNoTracking().SingleOrDefaultAsync(f => f.SkuId == skuId, ct);

    /// <summary>expectedStamp: dấu nội dung Admin đã xem (ModerationDetail.ContentStamp); null thì không kiểm tra.</summary>
    public async Task<ModerationOutcome> ApproveAsync(int productId, string adminId, CancellationToken ct = default, string? expectedStamp = null)
    {
        if (expectedStamp is not null && (await GetAsync(productId, ct))?.ContentStamp is string stamp && stamp != expectedStamp)
            throw new ValidationException("Người bán vừa sửa sách này sau khi bạn mở trang. Xem lại nội dung mới rồi duyệt.");
        return await DecideAsync(productId, adminId, null, ModerationStatus.Approved,
            [ModerationStatus.Pending, ModerationStatus.Rejected, ModerationStatus.Removed], "Sách này đã được duyệt rồi.", ct);
    }

    public Task<ModerationOutcome> RejectAsync(int productId, string adminId, string? note, CancellationToken ct = default) =>
        DecideAsync(productId, adminId, RequireNote(note, "từ chối"), ModerationStatus.Rejected,
            [ModerationStatus.Pending], "Chỉ từ chối được sách đang chờ duyệt.", ct);

    public Task<ModerationOutcome> RemoveAsync(int productId, string adminId, string? note, CancellationToken ct = default) =>
        DecideAsync(productId, adminId, RequireNote(note, "gỡ sách"), ModerationStatus.Removed,
            [ModerationStatus.Approved], "Chỉ gỡ được sách đang được duyệt bán.", ct);

    private async Task<ModerationOutcome> DecideAsync(int productId, string adminId, string? note, ModerationStatus target,
        ModerationStatus[] allowedFrom, string notAllowedMessage, CancellationToken ct)
    {
        var product = await db.Products.SingleOrDefaultAsync(p => p.Id == productId, ct)
            ?? throw new ValidationException("Không tìm thấy sách.");
        if (!allowedFrom.Contains(product.ModerationStatus)) throw new ValidationException(notAllowedMessage);
        if (target == ModerationStatus.Approved && !await db.Skus.AnyAsync(s => s.ProductId == productId, ct))
            throw new ValidationException("Sách chưa có phiên bản bán nào nên chưa duyệt được.");
        var obsolete = new List<string>();
        if (target == ModerationStatus.Approved)
        {
            // P1-06: ebook chưa có tệp PDF thì người mua mua xong không có gì để đọc.
            var missing = await db.Skus
                .Where(s => s.ProductId == productId && s.Format == BookFormat.Ebook && !db.EbookFiles.Any(f => f.SkuId == s.Id))
                .OrderBy(s => s.Id).Select(s => s.Name).ToListAsync(ct);
            if (missing.Count > 0)
                throw new ValidationException($"Phiên bản ebook chưa có tệp PDF: {string.Join(", ", missing)}. " +
                    "Người bán cần tải tệp PDF và ảnh giấy tờ quyền phân phối lên trước khi duyệt.");

            // Bản mới được duyệt: người đã mua chuyển sang đọc bản mới, bản cũ bỏ.
            foreach (var file in await db.EbookFiles.Where(f => f.Sku.ProductId == productId && f.ApprovedStoredName != null).ToListAsync(ct))
            {
                if (file.ApprovedStoredName != file.StoredName) obsolete.Add(file.ApprovedStoredName!);
                file.ApprovedStoredName = file.ApprovedOriginalName = null;
                file.ApprovedSizeBytes = null;
            }
        }

        product.ModerationStatus = target;
        product.ModerationNote = note;
        product.ReviewedById = adminId;
        product.ReviewedAt = clock.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(ct);
        return new ModerationOutcome(product.Id, product.Title, product.SellerId, target, note) { ObsoleteFiles = obsolete };
    }

    private static string RequireNote(string? note, string action)
    {
        var text = (note ?? "").Trim();
        if (text.Length == 0) throw new ValidationException($"Vui lòng nhập lý do {action}.");
        if (text.Length > NoteMaxLength) throw new ValidationException($"Lý do tối đa {NoteMaxLength} ký tự.");
        return text;
    }
}

/// <summary>Nhãn tiếng Việt + màu badge cho trạng thái duyệt (dùng ở Admin và Seller Center).</summary>
public static class ModerationText
{
    public static string Label(ModerationStatus status) => status switch
    {
        ModerationStatus.Approved => "Đã duyệt",
        ModerationStatus.Pending => "Chờ duyệt",
        ModerationStatus.Rejected => "Bị từ chối",
        ModerationStatus.Removed => "Bị gỡ",
        _ => status.ToString()
    };

    public static string Badge(ModerationStatus status) => status switch
    {
        ModerationStatus.Approved => "text-bg-success",
        ModerationStatus.Pending => "text-bg-warning",
        ModerationStatus.Rejected => "text-bg-danger",
        ModerationStatus.Removed => "text-bg-secondary",
        _ => "text-bg-light"
    };
}

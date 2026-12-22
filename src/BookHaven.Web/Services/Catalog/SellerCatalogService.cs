using System.ComponentModel.DataAnnotations;
using BookHaven.Web.Data;
using BookHaven.Web.Models;
using BookHaven.Web.Models.Catalog;
using BookHaven.Web.Services.Storefront;
using Microsoft.EntityFrameworkCore;

namespace BookHaven.Web.Services.Catalog;

public sealed class SellerProductFilter
{
    public string? Q { get; set; }
    public int? CategoryId { get; set; }
    public bool? Published { get; set; }
    public BookFormat? Format { get; set; }
    public bool LowStockOnly { get; set; }
    public int Page { get; set; } = 1;
}

public sealed record SellerEbookFileInfo(
    string OriginalName,
    long SizeBytes,
    DateTime UploadedAt,
    bool HasLicenseImage);

public sealed record EbookFileUploadResult(
    string? OldPdfName,
    string? OldLicenseImageName,
    bool SentToReview,
    string ProductTitle);

public sealed record SellerSkuSummary(
    int Id,
    string Name,
    BookFormat Format,
    long Price,
    int? Stock,
    int OrderCount,
    SellerEbookFileInfo? EbookFile = null);

public sealed record SellerProductRow(
    int Id,
    string Title,
    int CategoryId,
    string CategoryName,
    bool IsPublished,
    bool IsFeatured,
    DateTime CreatedAt,
    IReadOnlyList<SellerSkuSummary> Skus,
    int TotalOrderItems,
    ModerationStatus ModerationStatus = ModerationStatus.Approved,   // ADM-02
    string? ModerationNote = null)
{
    public bool HasLowStock => Skus.Any(s => s.Format == BookFormat.Physical && (s.Stock ?? 0) <= SellerCatalogService.LowStockThreshold);
    public bool CanHardDelete => TotalOrderItems == 0;
}

public sealed record SellerProductListResult(
    IReadOnlyList<SellerProductRow> Rows,
    int TotalCount,
    int PublishedCount,
    int DraftCount,
    int LowStockSkuCount,
    int Page,
    int PageSize)
{
    public int PageCount => Math.Max(1, (TotalCount + PageSize - 1) / PageSize);
}

public sealed record SellerProductDetail(
    int Id,
    string Title,
    int CategoryId,
    bool IsPublished,
    bool IsFeatured,
    DateTime CreatedAt,
    IReadOnlyList<SellerSkuSummary> Skus,
    int TotalOrderItems,
    string? Author = null,
    string? Publisher = null,
    int? PublishYear = null,
    int? PageCount = null,
    string? Isbn = null,
    string? Description = null,
    string? CoverImagePath = null,
    ModerationStatus ModerationStatus = ModerationStatus.Approved,   // ADM-02: trạng thái duyệt + lý do từ chối/gỡ
    string? ModerationNote = null,
    DateTime? ReviewedAt = null);

/// <summary>UI-02 (Hiệp): thông tin sách theo SEL-02, dùng chung cho form tạo và form sửa (partial _BookDetailsFields).</summary>
public sealed class SellerBookDetails
{
    [StringLength(200, ErrorMessage = "Tên tác giả tối đa 200 ký tự.")]
    [Display(Name = "Tác giả")]
    public string? Author { get; set; }

    [StringLength(200, ErrorMessage = "Tên nhà xuất bản tối đa 200 ký tự.")]
    [Display(Name = "Nhà xuất bản")]
    public string? Publisher { get; set; }

    [Range(1000, 2100, ErrorMessage = "Năm xuất bản không hợp lệ.")]
    [Display(Name = "Năm xuất bản")]
    public int? PublishYear { get; set; }

    [Range(1, 20_000, ErrorMessage = "Số trang từ 1 đến 20.000.")]
    [Display(Name = "Số trang")]
    public int? PageCount { get; set; }

    [StringLength(20, ErrorMessage = "ISBN tối đa 20 ký tự.")]
    [Display(Name = "ISBN")]
    public string? Isbn { get; set; }

    [StringLength(2000, ErrorMessage = "Mô tả tối đa 2.000 ký tự.")]
    [Display(Name = "Mô tả")]
    public string? Description { get; set; }
}

public sealed class SellerProductCreateForm
{
    [Required(ErrorMessage = "Vui lòng nhập tên sách.")]
    [StringLength(200, MinimumLength = 2, ErrorMessage = "Tên sách từ {2} đến {1} ký tự.")]
    [Display(Name = "Tên sách")]
    public string Title { get; set; } = "";

    [Range(1, int.MaxValue, ErrorMessage = "Vui lòng chọn thể loại.")]
    [Display(Name = "Thể loại")]
    public int CategoryId { get; set; }

    [Display(Name = "Hiển thị ngay khi được duyệt")]   // ADM-02 / BR-15: sách mới phải chờ Admin duyệt
    public bool IsPublished { get; set; } = true;

    /// <summary>UI-02: thông tin sách (tác giả, NXB, năm, số trang, ISBN, mô tả).</summary>
    public SellerBookDetails Details { get; set; } = new();

    // SKU 1: Bản sách giấy (tùy chọn, nhưng cần ít nhất 1 trong 2 bản giấy hoặc Ebook)
    [Display(Name = "Có bán sách giấy")]
    public bool IncludePhysical { get; set; } = true;

    [Required(ErrorMessage = "Vui lòng nhập tên phiên bản sách giấy.")]
    [StringLength(100, ErrorMessage = "Tên phiên bản sách giấy tối đa 100 ký tự.")]
    [Display(Name = "Tên phiên bản sách giấy")]
    public string PhysicalSkuName { get; set; } = "Bìa mềm";

    [Range(1000, 100_000_000, ErrorMessage = "Giá sách giấy từ 1.000đ đến 100.000.000đ.")]
    [Display(Name = "Giá sách giấy (VND)")]
    public long? PhysicalPrice { get; set; } = 99_000;

    [Range(0, 100_000, ErrorMessage = "Tồn kho từ 0 đến 100.000.")]
    [Display(Name = "Tồn kho ban đầu")]
    public int? PhysicalStock { get; set; } = 10;

    // SKU 2: Bản Ebook (tùy chọn)
    [Display(Name = "Có bán bản Ebook")]
    public bool IncludeEbook { get; set; }

    [Required(ErrorMessage = "Vui lòng nhập tên phiên bản Ebook.")]
    [StringLength(100, ErrorMessage = "Tên phiên bản Ebook tối đa 100 ký tự.")]
    [Display(Name = "Tên phiên bản Ebook")]
    public string EbookSkuName { get; set; } = "Ebook PDF";

    [Range(1000, 100_000_000, ErrorMessage = "Giá Ebook từ 1.000đ đến 100.000.000đ.")]
    [Display(Name = "Giá Ebook (VND)")]
    public long? EbookPrice { get; set; } = 49_000;
}

public sealed class SellerProductEditForm
{
    public int Id { get; set; }

    [Required(ErrorMessage = "Vui lòng nhập tên sách.")]
    [StringLength(200, MinimumLength = 2, ErrorMessage = "Tên sách từ {2} đến {1} ký tự.")]
    [Display(Name = "Tên sách")]
    public string Title { get; set; } = "";

    [Range(1, int.MaxValue, ErrorMessage = "Vui lòng chọn thể loại.")]
    [Display(Name = "Thể loại")]
    public int CategoryId { get; set; }

    [Display(Name = "Hiển thị bán trên sàn")]
    public bool IsPublished { get; set; }

    /// <summary>UI-02: thông tin sách (tác giả, NXB, năm, số trang, ISBN, mô tả).</summary>
    public SellerBookDetails Details { get; set; } = new();

    [Display(Name = "Xóa ảnh bìa hiện tại")]
    public bool RemoveCover { get; set; }
}

public sealed class SellerSkuForm
{
    [Required(ErrorMessage = "Vui lòng nhập tên phiên bản SKU.")]
    [StringLength(100, MinimumLength = 1, ErrorMessage = "Tên SKU từ 1 đến 100 ký tự.")]
    [Display(Name = "Tên phiên bản")]
    public string Name { get; set; } = "";

    [Display(Name = "Định dạng")]
    public BookFormat Format { get; set; } = BookFormat.Physical;

    [Range(1000, 100_000_000, ErrorMessage = "Giá bán từ 1.000đ đến 100.000.000đ.")]
    [Display(Name = "Giá bán (VND)")]
    public long Price { get; set; } = 89_000;

    [Range(0, 100_000, ErrorMessage = "Tồn kho phải từ 0 trở lên.")]
    [Display(Name = "Tồn kho")]
    public int? Stock { get; set; }

    /// <summary>Tồn kho lúc mở trang sửa. Khác tồn kho hiện tại nghĩa là vừa có đơn đặt hoặc hủy trong lúc người bán đang sửa.</summary>
    public int? OriginalStock { get; set; }
}

public interface ISellerCatalogService
{
    Task<SellerProductListResult> ListAsync(string sellerId, SellerProductFilter filter, CancellationToken ct = default);
    Task<SellerProductDetail?> GetAsync(string sellerId, int productId, CancellationToken ct = default);
    Task<int> CreateAsync(string sellerId, SellerProductCreateForm form, CancellationToken ct = default);
    /// <summary>Trả về true nếu lần lưu này gửi lại sách bị từ chối vào hàng chờ duyệt (ADM-02) — controller báo Admin.</summary>
    Task<bool> UpdateAsync(string sellerId, SellerProductEditForm form, CancellationToken ct = default);
    Task<bool> TogglePublishAsync(string sellerId, int productId, CancellationToken ct = default);
    Task DeleteProductAsync(string sellerId, int productId, CancellationToken ct = default);
    Task<int> AddSkuAsync(string sellerId, int productId, SellerSkuForm form, CancellationToken ct = default);
    Task UpdateSkuAsync(string sellerId, int productId, int skuId, SellerSkuForm form, CancellationToken ct = default);
    /// <summary>expectedStock: tồn kho người bán nhìn thấy khi nhập; khác hiện tại thì từ chối để không ghi đè đơn vừa đặt.</summary>
    Task QuickUpdateStockAsync(string sellerId, int skuId, int stock, CancellationToken ct = default, int? expectedStock = null);
    Task DeleteSkuAsync(string sellerId, int productId, int skuId, CancellationToken ct = default);
    /// <summary>UI-02: gán (hoặc xóa khi null) ảnh bìa; trả về đường dẫn ảnh cũ để controller xóa tệp.</summary>
    Task<string?> SetCoverAsync(string sellerId, int productId, string? coverImagePath, CancellationToken ct = default);
    /// <summary>SEL-11: kiểm tra quyền sở hữu SKU ebook và xem đã có tệp PDF trước đó chưa.</summary>
    Task<bool> HasEbookFileAsync(string sellerId, int productId, int skuId, CancellationToken ct = default);
    /// <summary>SEL-11: lưu hoặc thay tệp PDF + ảnh giấy tờ quyền phân phối cho SKU ebook; đưa sách về chờ duyệt.</summary>
    Task<EbookFileUploadResult> SetEbookFileAsync(string sellerId, int productId, int skuId, string storedPdfName, string originalPdfName, long sizeBytes, string? licenseImageName, CancellationToken ct = default);
    /// <summary>SEL-11: lấy danh sách tên tệp (PDF + giấy tờ) đang gắn với sách hoặc 1 SKU để dọn đĩa sau khi xóa.</summary>
    Task<IReadOnlyList<string>> GetEbookStoredFilesAsync(string sellerId, int productId, int? skuId = null, CancellationToken ct = default);
}

/// <summary>SEL-02: Quản lý sách, phiên bản SKU, giá bán, tồn kho và trạng thái đăng bán của Seller.</summary>
public sealed class SellerCatalogService(ApplicationDbContext db, TimeProvider clock) : ISellerCatalogService
{
    public const int PageSize = 15;
    public const int LowStockThreshold = 5;

    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    public async Task<SellerProductListResult> ListAsync(string sellerId, SellerProductFilter filter, CancellationToken ct = default)
    {
        var page = Paging.Clamp(filter.Page);
        var baseQuery = db.Products.AsNoTracking().Where(p => p.SellerId == sellerId);

        var publishedCount = await baseQuery.CountAsync(p => p.IsPublished, ct);
        var draftCount = await baseQuery.CountAsync(p => !p.IsPublished, ct);
        var lowStockSkuCount = await db.Skus.AsNoTracking()
            .CountAsync(s => s.Product.SellerId == sellerId
                && s.Format == BookFormat.Physical
                && (s.Stock ?? 0) <= LowStockThreshold, ct);

        var query = baseQuery;
        if (!string.IsNullOrWhiteSpace(filter.Q))
        {
            var normalizedQ = VietnameseSearch.Normalize(filter.Q);
            var rawQ = filter.Q.Trim();
            query = query.Where(p =>
                p.NormalizedTitle.Contains(normalizedQ)
                || p.Title.Contains(rawQ)
                || p.Skus.Any(s => s.Name.Contains(rawQ)));
        }

        if (filter.CategoryId is int catId)
        {
            var childIds = await db.Categories.AsNoTracking()
                .Where(c => c.ParentId == catId)
                .Select(c => c.Id)
                .ToListAsync(ct);
            childIds.Add(catId);
            query = query.Where(p => childIds.Contains(p.CategoryId));
        }

        if (filter.Published is bool pub)
            query = query.Where(p => p.IsPublished == pub);

        if (filter.Format is BookFormat fmt)
            query = query.Where(p => p.Skus.Any(s => s.Format == fmt));

        if (filter.LowStockOnly)
            query = query.Where(p => p.Skus.Any(s => s.Format == BookFormat.Physical && (s.Stock ?? 0) <= LowStockThreshold));

        var totalCount = await query.CountAsync(ct);
        var products = await query
            .Include(p => p.Skus.OrderBy(s => s.Format).ThenBy(s => s.Id))
            .OrderByDescending(p => p.CreatedAt)
            .ThenByDescending(p => p.Id)
            .Skip((page - 1) * PageSize)
            .Take(PageSize)
            .ToListAsync(ct);

        var catIds = products.Select(p => p.CategoryId).Distinct().ToList();
        var catMap = await db.Categories.AsNoTracking()
            .Where(c => catIds.Contains(c.Id))
            .ToDictionaryAsync(c => c.Id, c => c.Name, ct);

        var skuIds = products.SelectMany(p => p.Skus).Select(s => s.Id).ToList();
        var orderCountBySku = skuIds.Count == 0
            ? new Dictionary<int, int>()
            : await db.OrderItems.AsNoTracking()
                .Where(i => skuIds.Contains(i.SkuId))
                .GroupBy(i => i.SkuId)
                .Select(g => new { SkuId = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.SkuId, x => x.Count, ct);
        var ebookFileBySku = await LoadEbookFilesAsync(skuIds, ct);

        var rows = products.Select(p =>
        {
            var skuSummaries = p.Skus.Select(s => new SellerSkuSummary(
                s.Id,
                s.Name,
                s.Format,
                s.Price,
                s.Stock,
                orderCountBySku.GetValueOrDefault(s.Id),
                ebookFileBySku.GetValueOrDefault(s.Id))).ToList();
            return new SellerProductRow(
                p.Id,
                p.Title,
                p.CategoryId,
                catMap.GetValueOrDefault(p.CategoryId, "Chưa phân loại"),
                p.IsPublished,
                p.IsFeatured,
                p.CreatedAt,
                skuSummaries,
                skuSummaries.Sum(s => s.OrderCount),
                p.ModerationStatus,
                p.ModerationNote);
        }).ToList();

        return new SellerProductListResult(rows, totalCount, publishedCount, draftCount, lowStockSkuCount, page, PageSize);
    }

    public async Task<SellerProductDetail?> GetAsync(string sellerId, int productId, CancellationToken ct = default)
    {
        var product = await db.Products.AsNoTracking()
            .Include(p => p.Skus.OrderBy(s => s.Format).ThenBy(s => s.Id))
            .SingleOrDefaultAsync(p => p.Id == productId && p.SellerId == sellerId, ct);

        if (product is null) return null;

        var skuIds = product.Skus.Select(s => s.Id).ToList();
        var orderCountBySku = skuIds.Count == 0
            ? new Dictionary<int, int>()
            : await db.OrderItems.AsNoTracking()
                .Where(i => skuIds.Contains(i.SkuId))
                .GroupBy(i => i.SkuId)
                .Select(g => new { SkuId = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.SkuId, x => x.Count, ct);
        var ebookFileBySku = await LoadEbookFilesAsync(skuIds, ct);

        var skus = product.Skus.Select(s => new SellerSkuSummary(
            s.Id,
            s.Name,
            s.Format,
            s.Price,
            s.Stock,
            orderCountBySku.GetValueOrDefault(s.Id),
            ebookFileBySku.GetValueOrDefault(s.Id))).ToList();

        return new SellerProductDetail(
            product.Id,
            product.Title,
            product.CategoryId,
            product.IsPublished,
            product.IsFeatured,
            product.CreatedAt,
            skus,
            skus.Sum(s => s.OrderCount),
            product.Author,
            product.Publisher,
            product.PublishYear,
            product.PageCount,
            product.Isbn,
            product.Description,
            product.CoverImagePath,
            product.ModerationStatus,
            product.ModerationNote,
            product.ReviewedAt);
    }

    public async Task<int> CreateAsync(string sellerId, SellerProductCreateForm form, CancellationToken ct = default)
    {
        var title = ValidateTitle(form.Title);
        await EnsureCategoryExistsAsync(form.CategoryId, ct);

        if (!form.IncludePhysical && !form.IncludeEbook)
            throw new ValidationException("Vui lòng chọn ít nhất 1 phiên bản (Sách giấy hoặc Ebook).");

        var skus = new List<Sku>();
        if (form.IncludePhysical)
        {
            var name = ValidateSkuName(form.PhysicalSkuName, "Tên phiên bản sách giấy");
            var price = ValidatePrice(form.PhysicalPrice ?? 0, "Giá sách giấy");
            var stock = ValidateStock(form.PhysicalStock, BookFormat.Physical);
            skus.Add(new Sku { Name = name, Format = BookFormat.Physical, Price = price, Stock = stock });
        }

        if (form.IncludeEbook)
        {
            var name = ValidateSkuName(form.EbookSkuName, "Tên phiên bản Ebook");
            var price = ValidatePrice(form.EbookPrice ?? 0, "Giá Ebook");
            skus.Add(new Sku { Name = name, Format = BookFormat.Ebook, Price = price, Stock = null });
        }

        var product = new Product
        {
            Title = title,
            NormalizedTitle = VietnameseSearch.Normalize(title),
            CategoryId = form.CategoryId,
            SellerId = sellerId,
            IsPublished = form.IsPublished,
            ModerationStatus = ModerationStatus.Pending,   // ADM-02 / BR-15: sách mới phải chờ Admin duyệt trước khi hiển thị
            CreatedAt = Now,
            Skus = skus
        };
        ApplyDetails(product, form.Details);

        db.Products.Add(product);
        await db.SaveChangesAsync(ct);
        return product.Id;
    }

    public async Task<bool> UpdateAsync(string sellerId, SellerProductEditForm form, CancellationToken ct = default)
    {
        var title = ValidateTitle(form.Title);
        await EnsureCategoryExistsAsync(form.CategoryId, ct);

        var product = await db.Products.Include(p => p.Skus)
            .SingleOrDefaultAsync(p => p.Id == form.Id && p.SellerId == sellerId, ct)
            ?? throw new ValidationException("Không tìm thấy sách trong shop của bạn.");

        if (form.IsPublished && product.Skus.Count == 0)
            throw new ValidationException("Cần ít nhất 1 phiên bản SKU trước khi đăng bán.");
        EnsureNotRemoved(product, form.IsPublished);

        product.Title = title;
        product.NormalizedTitle = VietnameseSearch.Normalize(title);
        product.CategoryId = form.CategoryId;
        product.IsPublished = form.IsPublished;
        ApplyDetails(product, form.Details);
        // ADM-02: sách bị từ chối, seller sửa xong thì tự gửi duyệt lại. Sách đã duyệt sửa thông tin thì không phải duyệt lại
        // (BR-15 chỉ bắt buộc với sách mới); sách đang chờ thì vẫn chờ.
        var resubmitted = product.ModerationStatus == ModerationStatus.Rejected;
        if (resubmitted)
        {
            product.SendToReview();
            product.ModerationNote = null;
        }
        await db.SaveChangesAsync(ct);
        return resubmitted;
    }

    /// <summary>ADM-02: sách bị Admin gỡ thì seller không tự bật hiển thị lại được.</summary>
    private static void EnsureNotRemoved(Product product, bool wantsPublished)
    {
        if (product.ModerationStatus == ModerationStatus.Removed && wantsPublished && !product.IsPublished)
            throw new ValidationException("Sách đã bị quản trị viên gỡ khỏi sàn nên không thể bật hiển thị lại.");
    }

    public async Task<bool> TogglePublishAsync(string sellerId, int productId, CancellationToken ct = default)
    {
        var product = await db.Products.Include(p => p.Skus)
            .SingleOrDefaultAsync(p => p.Id == productId && p.SellerId == sellerId, ct)
            ?? throw new ValidationException("Không tìm thấy sách trong shop của bạn.");

        if (!product.IsPublished && product.Skus.Count == 0)
            throw new ValidationException("Không thể đăng bán sách chưa có phiên bản SKU nào.");
        EnsureNotRemoved(product, !product.IsPublished);

        product.IsPublished = !product.IsPublished;
        await db.SaveChangesAsync(ct);
        return product.IsPublished;
    }

    public async Task DeleteProductAsync(string sellerId, int productId, CancellationToken ct = default)
    {
        var product = await db.Products.Include(p => p.Skus)
            .SingleOrDefaultAsync(p => p.Id == productId && p.SellerId == sellerId, ct)
            ?? throw new ValidationException("Không tìm thấy sách trong shop của bạn.");

        var skuIds = product.Skus.Select(s => s.Id).ToList();
        if (skuIds.Count > 0 && await db.OrderItems.AnyAsync(i => skuIds.Contains(i.SkuId), ct))
            throw new ValidationException("Sách đã phát sinh đơn hàng nên không thể xóa; hãy chuyển sang trạng thái Ẩn bán.");

        db.Products.Remove(product);
        await db.SaveChangesAsync(ct);
    }

    public async Task<int> AddSkuAsync(string sellerId, int productId, SellerSkuForm form, CancellationToken ct = default)
    {
        var product = await db.Products.Include(p => p.Skus)
            .SingleOrDefaultAsync(p => p.Id == productId && p.SellerId == sellerId, ct)
            ?? throw new ValidationException("Không tìm thấy sách trong shop của bạn.");

        var name = ValidateSkuName(form.Name, "Tên phiên bản");
        var price = ValidatePrice(form.Price, "Giá bán");
        var stock = ValidateStock(form.Stock, form.Format);

        if (product.Skus.Any(s => s.Format == form.Format && string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase)))
            throw new ValidationException("Phiên bản cùng tên và định dạng đã tồn tại trong sách này.");

        var sku = new Sku
        {
            ProductId = product.Id,
            Name = name,
            Format = form.Format,
            Price = price,
            Stock = stock
        };

        db.Skus.Add(sku);
        await db.SaveChangesAsync(ct);
        return sku.Id;
    }

    public async Task UpdateSkuAsync(string sellerId, int productId, int skuId, SellerSkuForm form, CancellationToken ct = default)
    {
        var product = await db.Products.Include(p => p.Skus)
            .SingleOrDefaultAsync(p => p.Id == productId && p.SellerId == sellerId, ct)
            ?? throw new ValidationException("Không tìm thấy sách trong shop của bạn.");

        var sku = product.Skus.SingleOrDefault(s => s.Id == skuId)
            ?? throw new ValidationException("Không tìm thấy phiên bản SKU cần sửa.");

        var name = ValidateSkuName(form.Name, "Tên phiên bản");
        var price = ValidatePrice(form.Price, "Giá bán");
        // Đổi từ Ebook sang Sách giấy: form chưa có ô tồn kho, nên bắt đầu từ 0 và người bán nhập số thật sau.
        var requestedStock = sku.Format == BookFormat.Ebook && form.Format == BookFormat.Physical ? form.Stock ?? 0 : form.Stock;
        var stock = ValidateStock(requestedStock, form.Format);
        if (form.OriginalStock is int original && stock is int wanted && sku.Stock is int current && current != original)
        {
            if (wanted != original) throw new ValidationException(StockChanged(current));
            stock = current;   // chỉ sửa tên hoặc giá: giữ tồn kho hiện tại
        }

        if (sku.Format != form.Format && await db.OrderItems.AnyAsync(i => i.SkuId == sku.Id, ct))
            throw new ValidationException("SKU đã phát sinh đơn hàng nên không thể đổi định dạng (Sách giấy ↔ Ebook).");

        if (product.Skus.Any(s => s.Id != sku.Id && s.Format == form.Format && string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase)))
            throw new ValidationException("Phiên bản cùng tên và định dạng đã tồn tại trong sách này.");

        if (sku.Format == BookFormat.Ebook && form.Format == BookFormat.Physical)
        {
            var existingFile = await db.EbookFiles.SingleOrDefaultAsync(f => f.SkuId == sku.Id, ct);
            if (existingFile is not null) db.EbookFiles.Remove(existingFile);
        }

        sku.Name = name;
        sku.Format = form.Format;
        sku.Price = price;
        sku.Stock = stock;
        await SaveSkuAsync(ct);
    }

    public async Task QuickUpdateStockAsync(string sellerId, int skuId, int stock, CancellationToken ct = default, int? expectedStock = null)
    {
        if (stock < 0 || stock > 100_000)
            throw new ValidationException("Tồn kho phải từ 0 đến 100.000.");

        var sku = await db.Skus.Include(s => s.Product)
            .SingleOrDefaultAsync(s => s.Id == skuId && s.Product.SellerId == sellerId, ct)
            ?? throw new ValidationException("Không tìm thấy SKU thuộc shop của bạn.");

        if (sku.Format != BookFormat.Physical)
            throw new ValidationException("Ebook không giới hạn tồn kho nên không cần cập nhật số lượng.");

        if (expectedStock is int expected && sku.Stock is int current && current != expected)
            throw new ValidationException(StockChanged(current));

        sku.Stock = stock;
        await SaveSkuAsync(ct);
    }

    private static string StockChanged(int current) =>
        $"Tồn kho vừa thay đổi vì có đơn đặt hoặc hủy, hiện còn {current}. Kiểm tra lại rồi nhập số mới.";

    private async Task SaveSkuAsync(CancellationToken ct)
    {
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException)
        {
            throw new ValidationException("Phiên bản này vừa thay đổi vì có đơn đặt hoặc hủy. Tải lại trang rồi thử lại.");
        }
    }

    public async Task DeleteSkuAsync(string sellerId, int productId, int skuId, CancellationToken ct = default)
    {
        var product = await db.Products.Include(p => p.Skus)
            .SingleOrDefaultAsync(p => p.Id == productId && p.SellerId == sellerId, ct)
            ?? throw new ValidationException("Không tìm thấy sách trong shop của bạn.");

        var sku = product.Skus.SingleOrDefault(s => s.Id == skuId)
            ?? throw new ValidationException("Không tìm thấy phiên bản SKU cần xóa.");

        if (await db.OrderItems.AnyAsync(i => i.SkuId == sku.Id, ct))
            throw new ValidationException("Phiên bản này đã có trong đơn hàng nên không thể xóa; bạn có thể đặt tồn kho về 0 hoặc ẩn sách.");

        if (product.IsPublished && product.Skus.Count <= 1)
            throw new ValidationException("Không thể xóa phiên bản cuối cùng khi sách đang đăng bán. Hãy ẩn sách hoặc thêm phiên bản khác trước.");

        db.Skus.Remove(sku);
        await db.SaveChangesAsync(ct);
    }

    public async Task<string?> SetCoverAsync(string sellerId, int productId, string? coverImagePath, CancellationToken ct = default)
    {
        var product = await db.Products.SingleOrDefaultAsync(p => p.Id == productId && p.SellerId == sellerId, ct)
            ?? throw new ValidationException("Không tìm thấy sách trong shop của bạn.");
        var old = product.CoverImagePath;
        product.CoverImagePath = string.IsNullOrWhiteSpace(coverImagePath) ? null : coverImagePath;
        await db.SaveChangesAsync(ct);
        return old;
    }

    public async Task<bool> HasEbookFileAsync(string sellerId, int productId, int skuId, CancellationToken ct = default)
    {
        var sku = await db.Skus.AsNoTracking()
            .Where(s => s.Id == skuId && s.ProductId == productId && s.Product.SellerId == sellerId)
            .Select(s => new { s.Id, s.Format })
            .SingleOrDefaultAsync(ct)
            ?? throw new ValidationException("Không tìm thấy phiên bản SKU thuộc shop của bạn.");
        if (sku.Format != BookFormat.Ebook)
            throw new ValidationException("Chỉ phiên bản Ebook mới tải được tệp PDF.");
        return await db.EbookFiles.AsNoTracking().AnyAsync(f => f.SkuId == skuId, ct);
    }

    public async Task<EbookFileUploadResult> SetEbookFileAsync(string sellerId, int productId, int skuId, string storedPdfName, string originalPdfName, long sizeBytes, string? licenseImageName, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(storedPdfName)) throw new ValidationException("Thiếu tên tệp PDF đã lưu.");
        if (sizeBytes <= 0) throw new ValidationException("Dung lượng tệp PDF không hợp lệ.");

        var product = await db.Products.Include(p => p.Skus)
            .SingleOrDefaultAsync(p => p.Id == productId && p.SellerId == sellerId, ct)
            ?? throw new ValidationException("Không tìm thấy sách trong shop của bạn.");
        var sku = product.Skus.SingleOrDefault(s => s.Id == skuId)
            ?? throw new ValidationException("Không tìm thấy phiên bản SKU cần tải tệp.");
        if (sku.Format != BookFormat.Ebook)
            throw new ValidationException("Chỉ phiên bản Ebook mới gắn được tệp PDF.");

        var existing = await db.EbookFiles.SingleOrDefaultAsync(f => f.SkuId == skuId, ct);
        string? oldPdf = null;
        string? oldLicense = null;
        var previousStatus = product.ModerationStatus;

        // Sách rời trạng thái đã duyệt thì mọi tệp ebook đang có đều là bản đã duyệt. Giữ lại hết (không chỉ tệp đang thay)
        // cho người đã mua, vì người bán có thể thay tiếp các phiên bản khác trong lúc sách chờ duyệt.
        if (previousStatus is ModerationStatus.Approved or ModerationStatus.Removed)
        {
            foreach (var file in await db.EbookFiles.Where(f => f.Sku.ProductId == productId && f.ApprovedStoredName == null).ToListAsync(ct))
            {
                file.ApprovedStoredName = file.StoredName;
                file.ApprovedOriginalName = file.OriginalName;
                file.ApprovedSizeBytes = file.SizeBytes;
            }
        }

        if (existing is null)
        {
            if (string.IsNullOrWhiteSpace(licenseImageName))
                throw new ValidationException("Lần đầu tải tệp ebook cần kèm ảnh giấy tờ quyền phân phối.");
            db.EbookFiles.Add(new EbookFile
            {
                SkuId = skuId,
                StoredName = storedPdfName,
                OriginalName = originalPdfName,
                SizeBytes = sizeBytes,
                LicenseImageName = licenseImageName,
                UploadedAt = Now
            });
        }
        else
        {
            // Tệp đã duyệt vẫn còn người đọc nên chưa xóa; tệp chưa duyệt thì bỏ luôn.
            if (existing.StoredName != existing.ApprovedStoredName) oldPdf = existing.StoredName;
            existing.StoredName = storedPdfName;
            existing.OriginalName = originalPdfName;
            existing.SizeBytes = sizeBytes;
            if (!string.IsNullOrWhiteSpace(licenseImageName))
            {
                oldLicense = existing.LicenseImageName;
                existing.LicenseImageName = licenseImageName;
            }
            existing.UploadedAt = Now;
        }

        // SEL-11 + ADM-02: tải mới hoặc thay tệp ebook đều đưa sách về chờ duyệt lại (trừ sách đang bị Admin gỡ).
        product.SendToReview();
        if (previousStatus == ModerationStatus.Rejected)
            product.ModerationNote = null;
        var sentToReview = product.ModerationStatus == ModerationStatus.Pending && previousStatus != ModerationStatus.Pending;

        await db.SaveChangesAsync(ct);
        return new EbookFileUploadResult(oldPdf, oldLicense, sentToReview, product.Title);
    }

    public async Task<IReadOnlyList<string>> GetEbookStoredFilesAsync(string sellerId, int productId, int? skuId = null, CancellationToken ct = default)
    {
        var rows = await db.EbookFiles.AsNoTracking()
            .Where(f => f.Sku.ProductId == productId && f.Sku.Product.SellerId == sellerId && (skuId == null || f.SkuId == skuId.Value))
            .Select(f => new { f.StoredName, f.LicenseImageName, f.ApprovedStoredName })
            .ToListAsync(ct);
        return rows.SelectMany(r => new[] { r.StoredName, r.LicenseImageName, r.ApprovedStoredName })
            .Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x!)
            .Distinct().ToList();
    }

    private async Task<Dictionary<int, SellerEbookFileInfo>> LoadEbookFilesAsync(IReadOnlyCollection<int> skuIds, CancellationToken ct) =>
        skuIds.Count == 0
            ? new Dictionary<int, SellerEbookFileInfo>()
            : await db.EbookFiles.AsNoTracking()
                .Where(f => skuIds.Contains(f.SkuId))
                .ToDictionaryAsync(
                    f => f.SkuId,
                    f => new SellerEbookFileInfo(f.OriginalName, f.SizeBytes, f.UploadedAt, !string.IsNullOrWhiteSpace(f.LicenseImageName)),
                    ct);

    // ===== UI-02 (Hiệp): kiểm tra thông tin sách theo SEL-02 =====
    private void ApplyDetails(Product product, SellerBookDetails? form)
    {
        form ??= new SellerBookDetails();
        var author = OptionalText(form.Author, 200, "Tên tác giả");
        product.Author = author;
        product.NormalizedAuthor = author is null ? null : VietnameseSearch.Normalize(author);
        product.Publisher = OptionalText(form.Publisher, 200, "Tên nhà xuất bản");
        product.NormalizedPublisher = product.Publisher is null ? null : VietnameseSearch.Normalize(product.Publisher);
        product.Description = OptionalText(form.Description, 2000, "Mô tả");
        product.Isbn = NormalizeIsbn(form.Isbn);

        var maxYear = Now.Year + 1;
        if (form.PublishYear is int year && (year < 1000 || year > maxYear))
            throw new ValidationException($"Năm xuất bản phải từ 1000 đến {maxYear}.");
        product.PublishYear = form.PublishYear;

        if (form.PageCount is int pages && pages is < 1 or > 20_000)
            throw new ValidationException("Số trang phải từ 1 đến 20.000.");
        product.PageCount = form.PageCount;
    }

    private static string? OptionalText(string? raw, int maxLength, string fieldName)
    {
        var text = (raw ?? "").Trim().Normalize();
        if (text.Length == 0) return null;
        if (text.Length > maxLength)
            throw new ValidationException($"{fieldName} tối đa {maxLength:N0} ký tự.");
        return text;
    }

    /// <summary>Bỏ dấu gạch/khoảng trắng, kiểm tra số kiểm tra của ISBN-10 hoặc ISBN-13. Trả về null nếu bỏ trống.</summary>
    public static string? NormalizeIsbn(string? raw)
    {
        var isbn = new string((raw ?? "").Where(c => !char.IsWhiteSpace(c) && c != '-').ToArray()).ToUpperInvariant();
        if (isbn.Length == 0) return null;
        if (!IsValidIsbn(isbn))
            throw new ValidationException("ISBN không hợp lệ (cần ISBN-10 hoặc ISBN-13 đúng số kiểm tra).");
        return isbn;
    }

    private static bool IsValidIsbn(string isbn)
    {
        if (isbn.Length == 13 && isbn.All(char.IsAsciiDigit))
        {
            var sum = 0;
            for (var i = 0; i < 12; i++) sum += (isbn[i] - '0') * (i % 2 == 0 ? 1 : 3);
            return (10 - sum % 10) % 10 == isbn[12] - '0';
        }
        if (isbn.Length == 10 && isbn[..9].All(char.IsAsciiDigit) && (char.IsAsciiDigit(isbn[9]) || isbn[9] == 'X'))
        {
            var sum = 0;
            for (var i = 0; i < 10; i++) sum += (isbn[i] == 'X' ? 10 : isbn[i] - '0') * (10 - i);
            return sum % 11 == 0;
        }
        return false;
    }

    private async Task EnsureCategoryExistsAsync(int categoryId, CancellationToken ct)
    {
        if (!await db.Categories.AsNoTracking().AnyAsync(c => c.Id == categoryId, ct))
            throw new ValidationException("Thể loại đã chọn không tồn tại.");
    }

    private static string ValidateTitle(string? raw)
    {
        var title = (raw ?? "").Trim().Normalize();
        if (title.Length is < 2 or > 200)
            throw new ValidationException("Tên sách phải từ 2 đến 200 ký tự.");
        return title;
    }

    private static string ValidateSkuName(string? raw, string fieldName)
    {
        var name = (raw ?? "").Trim().Normalize();
        if (name.Length is < 1 or > 100)
            throw new ValidationException($"{fieldName} phải từ 1 đến 100 ký tự.");
        return name;
    }

    private static long ValidatePrice(long price, string fieldName)
    {
        if (price is < 1000 or > 100_000_000)
            throw new ValidationException($"{fieldName} phải từ 1.000đ đến 100.000.000đ.");
        return price;
    }

    private static int? ValidateStock(int? stock, BookFormat format)
    {
        if (format == BookFormat.Ebook) return null;
        if (stock is null or < 0 or > 100_000)
            throw new ValidationException("Tồn kho sách giấy phải từ 0 đến 100.000.");
        return stock.Value;
    }
}

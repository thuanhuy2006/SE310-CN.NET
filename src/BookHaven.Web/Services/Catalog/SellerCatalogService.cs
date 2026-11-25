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

public sealed record SellerSkuSummary(
    int Id,
    string Name,
    BookFormat Format,
    long Price,
    int? Stock,
    int OrderCount);

public sealed record SellerProductRow(
    int Id,
    string Title,
    int CategoryId,
    string CategoryName,
    bool IsPublished,
    bool IsFeatured,
    DateTime CreatedAt,
    IReadOnlyList<SellerSkuSummary> Skus,
    int TotalOrderItems)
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
    int TotalOrderItems);

public sealed class SellerProductCreateForm
{
    [Required(ErrorMessage = "Vui lòng nhập tên sách.")]
    [StringLength(200, MinimumLength = 2, ErrorMessage = "Tên sách từ {2} đến {1} ký tự.")]
    [Display(Name = "Tên sách")]
    public string Title { get; set; } = "";

    [Range(1, int.MaxValue, ErrorMessage = "Vui lòng chọn thể loại.")]
    [Display(Name = "Thể loại")]
    public int CategoryId { get; set; }

    [Display(Name = "Đăng bán ngay sau khi tạo")]
    public bool IsPublished { get; set; } = true;

    // SKU 1: Bản sách giấy (tùy chọn, nhưng cần ít nhất 1 trong 2 bản giấy hoặc Ebook)
    [Display(Name = "Có bán sách giấy")]
    public bool IncludePhysical { get; set; } = true;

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
    public int? Stock { get; set; } = 10;
}

public interface ISellerCatalogService
{
    Task<SellerProductListResult> ListAsync(string sellerId, SellerProductFilter filter, CancellationToken ct = default);
    Task<SellerProductDetail?> GetAsync(string sellerId, int productId, CancellationToken ct = default);
    Task<int> CreateAsync(string sellerId, SellerProductCreateForm form, CancellationToken ct = default);
    Task UpdateAsync(string sellerId, SellerProductEditForm form, CancellationToken ct = default);
    Task<bool> TogglePublishAsync(string sellerId, int productId, CancellationToken ct = default);
    Task DeleteProductAsync(string sellerId, int productId, CancellationToken ct = default);
    Task<int> AddSkuAsync(string sellerId, int productId, SellerSkuForm form, CancellationToken ct = default);
    Task UpdateSkuAsync(string sellerId, int productId, int skuId, SellerSkuForm form, CancellationToken ct = default);
    Task QuickUpdateStockAsync(string sellerId, int skuId, int stock, CancellationToken ct = default);
    Task DeleteSkuAsync(string sellerId, int productId, int skuId, CancellationToken ct = default);
}

/// <summary>SEL-02: Quản lý sách, phiên bản SKU, giá bán, tồn kho và trạng thái đăng bán của Seller.</summary>
public sealed class SellerCatalogService(ApplicationDbContext db, TimeProvider clock) : ISellerCatalogService
{
    public const int PageSize = 15;
    public const int LowStockThreshold = 5;

    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    public async Task<SellerProductListResult> ListAsync(string sellerId, SellerProductFilter filter, CancellationToken ct = default)
    {
        var page = Math.Max(1, filter.Page);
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

        var rows = products.Select(p =>
        {
            var skuSummaries = p.Skus.Select(s => new SellerSkuSummary(
                s.Id,
                s.Name,
                s.Format,
                s.Price,
                s.Stock,
                orderCountBySku.GetValueOrDefault(s.Id))).ToList();
            return new SellerProductRow(
                p.Id,
                p.Title,
                p.CategoryId,
                catMap.GetValueOrDefault(p.CategoryId, "Chưa phân loại"),
                p.IsPublished,
                p.IsFeatured,
                p.CreatedAt,
                skuSummaries,
                skuSummaries.Sum(s => s.OrderCount));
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

        var skus = product.Skus.Select(s => new SellerSkuSummary(
            s.Id,
            s.Name,
            s.Format,
            s.Price,
            s.Stock,
            orderCountBySku.GetValueOrDefault(s.Id))).ToList();

        return new SellerProductDetail(
            product.Id,
            product.Title,
            product.CategoryId,
            product.IsPublished,
            product.IsFeatured,
            product.CreatedAt,
            skus,
            skus.Sum(s => s.OrderCount));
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
            CreatedAt = Now,
            Skus = skus
        };

        db.Products.Add(product);
        await db.SaveChangesAsync(ct);
        return product.Id;
    }

    public async Task UpdateAsync(string sellerId, SellerProductEditForm form, CancellationToken ct = default)
    {
        var title = ValidateTitle(form.Title);
        await EnsureCategoryExistsAsync(form.CategoryId, ct);

        var product = await db.Products.Include(p => p.Skus)
            .SingleOrDefaultAsync(p => p.Id == form.Id && p.SellerId == sellerId, ct)
            ?? throw new ValidationException("Không tìm thấy sách trong shop của bạn.");

        if (form.IsPublished && product.Skus.Count == 0)
            throw new ValidationException("Cần ít nhất 1 phiên bản SKU trước khi đăng bán.");

        product.Title = title;
        product.NormalizedTitle = VietnameseSearch.Normalize(title);
        product.CategoryId = form.CategoryId;
        product.IsPublished = form.IsPublished;
        await db.SaveChangesAsync(ct);
    }

    public async Task<bool> TogglePublishAsync(string sellerId, int productId, CancellationToken ct = default)
    {
        var product = await db.Products.Include(p => p.Skus)
            .SingleOrDefaultAsync(p => p.Id == productId && p.SellerId == sellerId, ct)
            ?? throw new ValidationException("Không tìm thấy sách trong shop của bạn.");

        if (!product.IsPublished && product.Skus.Count == 0)
            throw new ValidationException("Không thể đăng bán sách chưa có phiên bản SKU nào.");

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
        var stock = ValidateStock(form.Stock, form.Format);

        if (sku.Format != form.Format && await db.OrderItems.AnyAsync(i => i.SkuId == sku.Id, ct))
            throw new ValidationException("SKU đã phát sinh đơn hàng nên không thể đổi định dạng (Sách giấy ↔ Ebook).");

        if (product.Skus.Any(s => s.Id != sku.Id && s.Format == form.Format && string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase)))
            throw new ValidationException("Phiên bản cùng tên và định dạng đã tồn tại trong sách này.");

        sku.Name = name;
        sku.Format = form.Format;
        sku.Price = price;
        sku.Stock = stock;
        await db.SaveChangesAsync(ct);
    }

    public async Task QuickUpdateStockAsync(string sellerId, int skuId, int stock, CancellationToken ct = default)
    {
        if (stock < 0 || stock > 100_000)
            throw new ValidationException("Tồn kho phải từ 0 đến 100.000.");

        var sku = await db.Skus.Include(s => s.Product)
            .SingleOrDefaultAsync(s => s.Id == skuId && s.Product.SellerId == sellerId, ct)
            ?? throw new ValidationException("Không tìm thấy SKU thuộc shop của bạn.");

        if (sku.Format != BookFormat.Physical)
            throw new ValidationException("Ebook không giới hạn tồn kho nên không cần cập nhật số lượng.");

        sku.Stock = stock;
        await db.SaveChangesAsync(ct);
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

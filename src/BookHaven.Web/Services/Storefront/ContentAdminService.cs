using System.ComponentModel.DataAnnotations;
using BookHaven.Web.Data;
using BookHaven.Web.Models.Storefront;
using Microsoft.EntityFrameworkCore;

namespace BookHaven.Web.Services.Storefront;

/// <summary>ADM-09: quản trị sách nổi bật, trang chính sách tĩnh. UI-03 (Hiệp): đã bỏ banner — hero trang chủ lấy từ sách nổi bật.</summary>
public interface IContentAdminService
{
    Task SetFeaturedAsync(int productId, bool isFeatured, int sortOrder, CancellationToken ct = default);

    Task<IReadOnlyList<StaticPage>> ListPagesAsync(CancellationToken ct = default);
    Task<StaticPage?> GetPageAsync(string slug, CancellationToken ct = default);
    Task UpsertPageAsync(string slug, string title, string content, string? updatedBy, CancellationToken ct = default, bool isNew = false);
}

public class ContentAdminService(ApplicationDbContext db, TimeProvider clock) : IContentAdminService
{
    public async Task SetFeaturedAsync(int productId, bool isFeatured, int sortOrder, CancellationToken ct = default)
    {
        var product = await db.Products.FindAsync([productId], ct) ?? throw new ValidationException("Sản phẩm không còn tồn tại.");
        product.IsFeatured = isFeatured;
        product.FeaturedSortOrder = sortOrder;
        await db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<StaticPage>> ListPagesAsync(CancellationToken ct = default) =>
        await db.StaticPages.AsNoTracking().OrderBy(p => p.Title).ToListAsync(ct);

    public Task<StaticPage?> GetPageAsync(string slug, CancellationToken ct = default) =>
        db.StaticPages.AsNoTracking().SingleOrDefaultAsync(p => p.Slug == slug, ct);

    public async Task UpsertPageAsync(string slug, string title, string content, string? updatedBy, CancellationToken ct = default, bool isNew = false)
    {
        slug = (slug ?? "").Trim().ToLowerInvariant();
        if (slug.Length is < 1 or > 80) throw new ValidationException("Slug phải có từ 1 đến 80 ký tự.");
        if (string.IsNullOrWhiteSpace(title)) throw new ValidationException("Vui lòng nhập tiêu đề trang.");
        var page = await db.StaticPages.SingleOrDefaultAsync(p => p.Slug == slug, ct);
        if (isNew && page is not null) throw new ValidationException($"Đã có trang với đường dẫn \"{slug}\". Chọn đường dẫn khác hoặc sửa trang đó.");
        var now = clock.GetUtcNow().UtcDateTime;
        if (page is null)
        {
            page = new StaticPage { Slug = slug, Title = title.Trim(), Content = content ?? "", UpdatedAt = now, UpdatedBy = updatedBy };
            db.StaticPages.Add(page);
        }
        else
        {
            page.Title = title.Trim();
            page.Content = content ?? "";
            page.UpdatedAt = now;
            page.UpdatedBy = updatedBy;
        }
        await db.SaveChangesAsync(ct);
    }

}

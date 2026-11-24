using System.ComponentModel.DataAnnotations;
using BookHaven.Web.Data;
using BookHaven.Web.Models.Storefront;
using Microsoft.EntityFrameworkCore;

namespace BookHaven.Web.Services.Storefront;

public record BannerForm(string Title, string? LinkUrl, int DisplayOrder, bool IsActive);

/// <summary>ADM-09: quản trị banner, sách nổi bật, trang chính sách tĩnh.</summary>
public interface IContentAdminService
{
    Task<IReadOnlyList<Banner>> ListBannersAsync(CancellationToken ct = default);
    Task<Banner> CreateBannerAsync(BannerForm form, BannerImageUpload image, CancellationToken ct = default);
    Task UpdateBannerAsync(int id, BannerForm form, BannerImageUpload? image, CancellationToken ct = default);
    Task DeleteBannerAsync(int id, CancellationToken ct = default);
    Task SetBannerActiveAsync(int id, bool isActive, CancellationToken ct = default);

    Task SetFeaturedAsync(int productId, bool isFeatured, int sortOrder, CancellationToken ct = default);

    Task<IReadOnlyList<StaticPage>> ListPagesAsync(CancellationToken ct = default);
    Task<StaticPage?> GetPageAsync(string slug, CancellationToken ct = default);
    Task UpsertPageAsync(string slug, string title, string content, string? updatedBy, CancellationToken ct = default);
}

public class ContentAdminService(ApplicationDbContext db, IBannerImageStore images, TimeProvider clock) : IContentAdminService
{
    public async Task<IReadOnlyList<Banner>> ListBannersAsync(CancellationToken ct = default) =>
        await db.Banners.AsNoTracking().OrderBy(b => b.DisplayOrder).ThenBy(b => b.Id).ToListAsync(ct);

    public async Task<Banner> CreateBannerAsync(BannerForm form, BannerImageUpload image, CancellationToken ct = default)
    {
        ValidateForm(form);
        var imagePath = await images.SaveAsync(image, ct);
        var now = clock.GetUtcNow().UtcDateTime;
        var banner = new Banner
        {
            Title = form.Title.Trim(), LinkUrl = string.IsNullOrWhiteSpace(form.LinkUrl) ? null : form.LinkUrl.Trim(),
            DisplayOrder = form.DisplayOrder, IsActive = form.IsActive, ImagePath = imagePath, CreatedAt = now, UpdatedAt = now
        };
        db.Banners.Add(banner);
        await db.SaveChangesAsync(ct);
        return banner;
    }

    public async Task UpdateBannerAsync(int id, BannerForm form, BannerImageUpload? image, CancellationToken ct = default)
    {
        ValidateForm(form);
        var banner = await db.Banners.FindAsync([id], ct) ?? throw new ValidationException("Banner không còn tồn tại.");
        var oldImagePath = banner.ImagePath;
        if (image is not null) banner.ImagePath = await images.SaveAsync(image, ct);
        banner.Title = form.Title.Trim();
        banner.LinkUrl = string.IsNullOrWhiteSpace(form.LinkUrl) ? null : form.LinkUrl.Trim();
        banner.DisplayOrder = form.DisplayOrder;
        banner.IsActive = form.IsActive;
        banner.UpdatedAt = clock.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(ct);
        if (image is not null) images.Delete(oldImagePath);
    }

    public async Task DeleteBannerAsync(int id, CancellationToken ct = default)
    {
        var banner = await db.Banners.FindAsync([id], ct);
        if (banner is null) return;
        db.Banners.Remove(banner);
        await db.SaveChangesAsync(ct);
        images.Delete(banner.ImagePath);
    }

    public async Task SetBannerActiveAsync(int id, bool isActive, CancellationToken ct = default)
    {
        var banner = await db.Banners.FindAsync([id], ct) ?? throw new ValidationException("Banner không còn tồn tại.");
        banner.IsActive = isActive;
        banner.UpdatedAt = clock.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(ct);
    }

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

    public async Task UpsertPageAsync(string slug, string title, string content, string? updatedBy, CancellationToken ct = default)
    {
        slug = (slug ?? "").Trim().ToLowerInvariant();
        if (slug.Length is < 1 or > 80) throw new ValidationException("Slug phải có từ 1 đến 80 ký tự.");
        if (string.IsNullOrWhiteSpace(title)) throw new ValidationException("Vui lòng nhập tiêu đề trang.");
        var page = await db.StaticPages.SingleOrDefaultAsync(p => p.Slug == slug, ct);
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

    private static void ValidateForm(BannerForm form)
    {
        if (string.IsNullOrWhiteSpace(form.Title)) throw new ValidationException("Vui lòng nhập tiêu đề banner.");
        if (form.Title.Trim().Length > 150) throw new ValidationException("Tiêu đề banner tối đa 150 ký tự.");
        if (form.LinkUrl is { Length: > 300 }) throw new ValidationException("Đường dẫn liên kết tối đa 300 ký tự.");
    }
}

using System.ComponentModel.DataAnnotations;
using BookHaven.Web.Data;
using BookHaven.Web.Services.Storefront;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BookHaven.Web.Areas.Admin.Controllers;

public record FeaturedProductRow(int ProductId, string Title, string SellerLabel, bool IsFeatured, int FeaturedSortOrder);
public record FeaturedPageViewModel(IReadOnlyList<FeaturedProductRow> Items, int Page, int TotalPages);

public class BannerEditForm
{
    public int Id { get; set; }
    [Required(ErrorMessage = "Nhập tiêu đề banner."), StringLength(150)]
    public string Title { get; set; } = "";
    [StringLength(300)]
    public string? LinkUrl { get; set; }
    public int DisplayOrder { get; set; }
    public bool IsActive { get; set; } = true;
}

public class StaticPageEditForm
{
    [Required, StringLength(80)]
    public string Slug { get; set; } = "";
    [Required(ErrorMessage = "Nhập tiêu đề trang."), StringLength(150)]
    public string Title { get; set; } = "";
    public string Content { get; set; } = "";
}

/// <summary>ADM-09: banner, sách nổi bật, trang chính sách tĩnh.</summary>
public class ContentController(IContentAdminService content, ApplicationDbContext db, ILogger<ContentController> logger) : AdminBaseController
{
    public async Task<IActionResult> Banners(CancellationToken ct) => View(await content.ListBannersAsync(ct));

    [HttpGet]
    public IActionResult CreateBanner() => View(new BannerEditForm { IsActive = true });

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateBanner(BannerEditForm form, IFormFile? image, CancellationToken ct)
    {
        if (image is null) ModelState.AddModelError("", "Vui lòng chọn ảnh banner.");
        if (ModelState.IsValid)
        {
            try
            {
                await content.CreateBannerAsync(new BannerForm(form.Title, form.LinkUrl, form.DisplayOrder, form.IsActive),
                    new BannerImageUpload(image!.FileName, image.ContentType, image.Length, image.OpenReadStream), ct);
                TempData["Success"] = "Đã thêm banner.";
                return RedirectToAction(nameof(Banners));
            }
            catch (ValidationException ex) { ModelState.AddModelError("", ex.Message); }
            catch (DbUpdateException ex)
            {
                logger.LogWarning(ex, "Banner create failed");
                ModelState.AddModelError("", "Không thể lưu banner. Thử lại.");
            }
        }
        return View(form);
    }

    [HttpGet]
    public async Task<IActionResult> EditBanner(int id, CancellationToken ct)
    {
        var banner = (await content.ListBannersAsync(ct)).SingleOrDefault(b => b.Id == id);
        if (banner is null) return NotFound();
        return View(new BannerEditForm { Id = banner.Id, Title = banner.Title, LinkUrl = banner.LinkUrl, DisplayOrder = banner.DisplayOrder, IsActive = banner.IsActive });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> EditBanner(BannerEditForm form, IFormFile? image, CancellationToken ct)
    {
        if (ModelState.IsValid)
        {
            try
            {
                var upload = image is null ? null : new BannerImageUpload(image.FileName, image.ContentType, image.Length, image.OpenReadStream);
                await content.UpdateBannerAsync(form.Id, new BannerForm(form.Title, form.LinkUrl, form.DisplayOrder, form.IsActive), upload, ct);
                TempData["Success"] = "Đã lưu banner.";
                return RedirectToAction(nameof(Banners));
            }
            catch (ValidationException ex) { ModelState.AddModelError("", ex.Message); }
            catch (DbUpdateException ex)
            {
                logger.LogWarning(ex, "Banner update failed for {Id}", form.Id);
                ModelState.AddModelError("", "Không thể lưu banner. Thử lại.");
            }
        }
        return View(form);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteBanner(int id, CancellationToken ct)
    {
        await content.DeleteBannerAsync(id, ct);
        TempData["Success"] = "Đã xóa banner.";
        return RedirectToAction(nameof(Banners));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleBanner(int id, bool isActive, CancellationToken ct)
    {
        try { await content.SetBannerActiveAsync(id, isActive, ct); }
        catch (ValidationException ex) { TempData["Error"] = ex.Message; }
        return RedirectToAction(nameof(Banners));
    }

    private const int FeaturedPageSize = 20;

    public async Task<IActionResult> Featured(int page, CancellationToken ct)
    {
        page = page < 1 ? 1 : page;
        var baseQuery = db.Products.AsNoTracking().Where(p => p.IsPublished);
        var totalCount = await baseQuery.CountAsync(ct);
        var pageItems = await baseQuery
            .OrderByDescending(p => p.IsFeatured).ThenBy(p => p.FeaturedSortOrder).ThenBy(p => p.Title)
            .Skip((page - 1) * FeaturedPageSize).Take(FeaturedPageSize)
            .ToListAsync(ct);
        var sellerIds = pageItems.Select(p => p.SellerId).Distinct().ToList();
        var sellerEmails = await db.Users.AsNoTracking().Where(u => sellerIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.Email, ct);
        var rows = pageItems.Select(p => new FeaturedProductRow(p.Id, p.Title,
            SellerDisplay.ResolveName(sellerEmails.GetValueOrDefault(p.SellerId)), p.IsFeatured, p.FeaturedSortOrder)).ToList();
        var totalPages = totalCount == 0 ? 0 : (int)Math.Ceiling(totalCount / (double)FeaturedPageSize);
        return View(new FeaturedPageViewModel(rows, page, totalPages));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleFeatured(int productId, bool isFeatured, int sortOrder, CancellationToken ct)
    {
        try { await content.SetFeaturedAsync(productId, isFeatured, sortOrder, ct); TempData["Success"] = "Đã cập nhật sách nổi bật."; }
        catch (ValidationException ex) { TempData["Error"] = ex.Message; }
        return RedirectToAction(nameof(Featured));
    }

    public async Task<IActionResult> Pages(CancellationToken ct) => View(await content.ListPagesAsync(ct));

    [HttpGet]
    public async Task<IActionResult> EditPage(string? slug, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(slug)) return View(new StaticPageEditForm());
        var page = await content.GetPageAsync(slug, ct);
        return page is null ? NotFound() : View(new StaticPageEditForm { Slug = page.Slug, Title = page.Title, Content = page.Content });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> EditPage(StaticPageEditForm form, CancellationToken ct)
    {
        if (ModelState.IsValid)
        {
            try
            {
                await content.UpsertPageAsync(form.Slug, form.Title, form.Content, User.Identity?.Name, ct);
                TempData["Success"] = "Đã lưu trang.";
                return RedirectToAction(nameof(Pages));
            }
            catch (ValidationException ex) { ModelState.AddModelError("", ex.Message); }
            catch (DbUpdateException ex)
            {
                logger.LogWarning(ex, "Static page save failed for slug {Slug}", form.Slug);
                ModelState.AddModelError("", "Không thể lưu trang: slug đã tồn tại hoặc vừa thay đổi.");
            }
        }
        return View(form);
    }
}

using BookHaven.Web.Models.Catalog;
using System.ComponentModel.DataAnnotations;
using BookHaven.Web.Data;
using BookHaven.Web.Services;
using BookHaven.Web.Services.Storefront;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BookHaven.Web.Areas.Admin.Controllers;

public record FeaturedProductRow(int ProductId, string Title, string SellerLabel, bool IsFeatured, int FeaturedSortOrder, string? CoverUrl = null);   // UI-05: + ảnh bìa
public record FeaturedPageViewModel(IReadOnlyList<FeaturedProductRow> Items, int Page, int TotalPages);

public class StaticPageEditForm
{
    public bool IsNew { get; set; }
    [Required(ErrorMessage = "Nhập đường dẫn của trang."), StringLength(80, ErrorMessage = "Đường dẫn tối đa 80 ký tự.")]
    public string Slug { get; set; } = "";
    [Required(ErrorMessage = "Nhập tiêu đề trang."), StringLength(150, ErrorMessage = "Tiêu đề tối đa 150 ký tự."), Display(Name = "Tiêu đề")]
    public string Title { get; set; } = "";
    [Required(ErrorMessage = "Nhập nội dung trang.")]
    public string Content { get; set; } = "";
}

/// <summary>ADM-09: sách nổi bật, trang chính sách tĩnh. UI-03 (Hiệp): đã bỏ quản lý banner.</summary>
public class ContentController(IContentAdminService content, ApplicationDbContext db, ILogger<ContentController> logger) : AdminBaseController
{
    private const int FeaturedPageSize = 20;

    public async Task<IActionResult> Featured(int page, CancellationToken ct)
    {
        page = Paging.Clamp(page);
        var baseQuery = db.Products.AsNoTracking().WhereVisible();   // ADM-02: chỉ sách đang hiện mới đặt nổi bật được
        var totalCount = await baseQuery.CountAsync(ct);
        var pageItems = await baseQuery
            .OrderByDescending(p => p.IsFeatured).ThenBy(p => p.FeaturedSortOrder).ThenBy(p => p.Title)
            .Skip((page - 1) * FeaturedPageSize).Take(FeaturedPageSize)
            .ToListAsync(ct);
        var sellerIds = pageItems.Select(p => p.SellerId).Distinct().ToList();
        // UI-05 (Hiệp): tên shop đã duyệt (nếu có) thay cho phần trước @ của email, giống thẻ sách ngoài cửa hàng.
        var sellerNames = await SellerDisplay.LoadNamesAsync(db, sellerIds, ct);
        var rows = pageItems.Select(p => new FeaturedProductRow(p.Id, p.Title,
            sellerNames.GetValueOrDefault(p.SellerId, "Người bán"), p.IsFeatured, p.FeaturedSortOrder, p.CoverImagePath)).ToList();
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
        if (string.IsNullOrWhiteSpace(slug)) return View(new StaticPageEditForm { IsNew = true });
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
                await content.UpsertPageAsync(form.Slug, form.Title, form.Content, User.Identity?.Name, ct, form.IsNew);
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

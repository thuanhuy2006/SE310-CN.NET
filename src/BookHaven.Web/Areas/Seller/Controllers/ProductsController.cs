using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using BookHaven.Web.Areas.Buyer.Controllers;
using BookHaven.Web.Data;
using BookHaven.Web.Services.Catalog;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace BookHaven.Web.Areas.Seller.Controllers;

public sealed class SellerProductsIndexViewModel
{
    public required SellerProductFilter Filter { get; init; }
    public required SellerProductListResult Result { get; init; }
    public required List<SelectListItem> CategoryOptions { get; init; }
}

public sealed class SellerProductCreateViewModel
{
    public required SellerProductCreateForm Form { get; init; }
    public required List<SelectListItem> CategoryOptions { get; init; }
}

public sealed class SellerProductEditViewModel
{
    public required SellerProductDetail Detail { get; init; }
    public required SellerProductEditForm Form { get; init; }
    public required SellerSkuForm NewSku { get; init; }
    public required List<SelectListItem> CategoryOptions { get; init; }
}

/// <summary>SEL-02: Quản lý sách, phiên bản SKU, giá bán và tồn kho của Seller.</summary>
public class ProductsController(ApplicationDbContext db, ISellerCatalogService catalog) : SellerBaseController
{
    private string CurrentSellerId => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";

    [HttpGet]
    public async Task<IActionResult> Index([FromQuery] SellerProductFilter filter, CancellationToken ct)
    {
        var result = await catalog.ListAsync(CurrentSellerId, filter, ct);
        var categories = await db.Categories.AsNoTracking().ToListAsync(ct);
        return View(new SellerProductsIndexViewModel
        {
            Filter = filter,
            Result = result,
            CategoryOptions = CatalogController.BuildCategoryOptions(categories, filter.CategoryId)
        });
    }

    [HttpGet]
    public async Task<IActionResult> Create(CancellationToken ct)
    {
        var categories = await db.Categories.AsNoTracking().ToListAsync(ct);
        var firstCategoryId = categories.OrderBy(c => c.ParentId != null).ThenBy(c => c.Name).FirstOrDefault()?.Id ?? 0;
        return View(new SellerProductCreateViewModel
        {
            Form = new SellerProductCreateForm { CategoryId = firstCategoryId },
            CategoryOptions = BuildRequiredCategoryOptions(categories, firstCategoryId)
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Create([Bind(Prefix = "Form")] SellerProductCreateForm form, CancellationToken ct)
    {
        if (!form.IncludePhysical)
        {
            ModelState.Remove("Form.PhysicalSkuName");
            ModelState.Remove("Form.PhysicalPrice");
            ModelState.Remove("Form.PhysicalStock");
        }
        if (!form.IncludeEbook)
        {
            ModelState.Remove("Form.EbookSkuName");
            ModelState.Remove("Form.EbookPrice");
        }

        if (ModelState.IsValid)
        {
            try
            {
                var id = await catalog.CreateAsync(CurrentSellerId, form, ct);
                TempData["Success"] = $"Đã thêm sách \"{form.Title.Trim()}\" thành công.";
                return RedirectToAction(nameof(Edit), new { id });
            }
            catch (ValidationException ex)
            {
                ModelState.AddModelError(string.Empty, ex.Message);
            }
        }

        var categories = await db.Categories.AsNoTracking().ToListAsync(ct);
        return View(new SellerProductCreateViewModel
        {
            Form = form,
            CategoryOptions = BuildRequiredCategoryOptions(categories, form.CategoryId)
        });
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int id, CancellationToken ct)
    {
        var detail = await catalog.GetAsync(CurrentSellerId, id, ct);
        if (detail is null) return NotFound();

        var categories = await db.Categories.AsNoTracking().ToListAsync(ct);
        return View(new SellerProductEditViewModel
        {
            Detail = detail,
            Form = new SellerProductEditForm
            {
                Id = detail.Id,
                Title = detail.Title,
                CategoryId = detail.CategoryId,
                IsPublished = detail.IsPublished
            },
            NewSku = new SellerSkuForm(),
            CategoryOptions = BuildRequiredCategoryOptions(categories, detail.CategoryId)
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit([Bind(Prefix = "Form")] SellerProductEditForm form, CancellationToken ct)
    {
        if (ModelState.IsValid)
        {
            try
            {
                await catalog.UpdateAsync(CurrentSellerId, form, ct);
                TempData["Success"] = $"Đã lưu thay đổi cho sách \"{form.Title.Trim()}\".";
                return RedirectToAction(nameof(Edit), new { id = form.Id });
            }
            catch (ValidationException ex)
            {
                ModelState.AddModelError(string.Empty, ex.Message);
            }
        }

        var detail = await catalog.GetAsync(CurrentSellerId, form.Id, ct);
        if (detail is null) return NotFound();
        var categories = await db.Categories.AsNoTracking().ToListAsync(ct);
        return View(new SellerProductEditViewModel
        {
            Detail = detail,
            Form = form,
            NewSku = new SellerSkuForm(),
            CategoryOptions = BuildRequiredCategoryOptions(categories, form.CategoryId)
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> TogglePublish(int id, string? returnUrl, CancellationToken ct)
    {
        try
        {
            var published = await catalog.TogglePublishAsync(CurrentSellerId, id, ct);
            TempData["Success"] = published ? "Đã chuyển sách sang trạng thái Đang bán." : "Đã ẩn sách khỏi gian hàng.";
        }
        catch (ValidationException ex)
        {
            TempData["Error"] = ex.Message;
        }
        return !string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl)
            ? Redirect(returnUrl)
            : RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id, CancellationToken ct)
    {
        try
        {
            await catalog.DeleteProductAsync(CurrentSellerId, id, ct);
            TempData["Success"] = "Đã xóa sách thành công.";
            return RedirectToAction(nameof(Index));
        }
        catch (ValidationException ex)
        {
            TempData["Error"] = ex.Message;
            return RedirectToAction(nameof(Index));
        }
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> AddSku(int productId, [Bind(Prefix = "NewSku")] SellerSkuForm form, CancellationToken ct)
    {
        try
        {
            await catalog.AddSkuAsync(CurrentSellerId, productId, form, ct);
            TempData["Success"] = $"Đã thêm phiên bản \"{form.Name.Trim()}\".";
        }
        catch (ValidationException ex)
        {
            TempData["Error"] = ex.Message;
        }
        return RedirectToAction(nameof(Edit), new { id = productId });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateSku(int productId, int skuId, SellerSkuForm form, CancellationToken ct)
    {
        try
        {
            await catalog.UpdateSkuAsync(CurrentSellerId, productId, skuId, form, ct);
            TempData["Success"] = $"Đã cập nhật phiên bản \"{form.Name.Trim()}\".";
        }
        catch (ValidationException ex)
        {
            TempData["Error"] = ex.Message;
        }
        return RedirectToAction(nameof(Edit), new { id = productId });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> QuickStock(int skuId, int stock, string? returnUrl, CancellationToken ct)
    {
        try
        {
            await catalog.QuickUpdateStockAsync(CurrentSellerId, skuId, stock, ct);
            TempData["Success"] = $"Đã cập nhật tồn kho SKU #{skuId} thành {stock}.";
        }
        catch (ValidationException ex)
        {
            TempData["Error"] = ex.Message;
        }
        return !string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl)
            ? Redirect(returnUrl)
            : RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteSku(int productId, int skuId, CancellationToken ct)
    {
        try
        {
            await catalog.DeleteSkuAsync(CurrentSellerId, productId, skuId, ct);
            TempData["Success"] = "Đã xóa phiên bản SKU.";
        }
        catch (ValidationException ex)
        {
            TempData["Error"] = ex.Message;
        }
        return RedirectToAction(nameof(Edit), new { id = productId });
    }

    private static List<SelectListItem> BuildRequiredCategoryOptions(IReadOnlyList<Models.Category> categories, int selectedId)
    {
        var items = new List<SelectListItem>();
        foreach (var top in categories.Where(c => c.ParentId is null).OrderBy(c => c.Name))
        {
            items.Add(new SelectListItem(top.Name, top.Id.ToString(), selectedId == top.Id));
            foreach (var child in categories.Where(c => c.ParentId == top.Id).OrderBy(c => c.Name))
                items.Add(new SelectListItem("— " + child.Name, child.Id.ToString(), selectedId == child.Id));
        }
        return items;
    }
}

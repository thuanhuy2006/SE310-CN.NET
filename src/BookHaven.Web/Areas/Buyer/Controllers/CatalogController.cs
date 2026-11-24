using BookHaven.Web.Data;
using BookHaven.Web.Models;
using BookHaven.Web.Services.Storefront;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace BookHaven.Web.Areas.Buyer.Controllers;

public record CatalogIndexViewModel(StorefrontSearchQuery Query, PagedResult<ProductCard> Result, List<SelectListItem> CategoryOptions);

/// <summary>Dữ liệu cho _CatalogFilters.cshtml — dùng chung giữa Catalog/Index (toàn sàn) và Shop/Index (theo 1 seller).</summary>
public record CatalogFilterViewModel(StorefrontSearchQuery Query, List<SelectListItem> CategoryOptions, string Controller, string? SellerId);

/// <summary>Dữ liệu cho _Pagination.cshtml — dùng chung giữa Catalog/Index và Shop/Index.</summary>
public record PaginationViewModel(PagedResult<ProductCard> Result, StorefrontSearchQuery Query, string Controller);

/// <summary>
/// BUY-03 (tìm không dấu) + BUY-04 (lọc thể loại/định dạng/giá). Công khai, không cần đăng nhập để xem/tìm —
/// chỉ "Thêm vào giỏ" (CartController, Quý) mới yêu cầu vai trò Buyer.
/// Đây là trang thay cho bản tạm trước đó (xem README "Ghép module"): trước liệt kê theo SKU, nay theo Product.
/// </summary>
[Area("Buyer")]
public class CatalogController(IStorefrontCatalogService catalog, ApplicationDbContext db) : Controller
{
    public async Task<IActionResult> Index([FromQuery] StorefrontSearchQuery query, CancellationToken ct)
    {
        var result = await catalog.SearchAsync(query, ct);
        var categories = await db.Categories.AsNoTracking().ToListAsync(ct);
        return View(new CatalogIndexViewModel(query, result, BuildCategoryOptions(categories, query.CategoryId)));
    }

    internal static List<SelectListItem> BuildCategoryOptions(IReadOnlyList<Category> categories, int? selectedId)
    {
        var items = new List<SelectListItem> { new("Tất cả thể loại", "", selectedId is null) };
        foreach (var top in categories.Where(c => c.ParentId is null).OrderBy(c => c.Name))
        {
            items.Add(new SelectListItem(top.Name, top.Id.ToString(), selectedId == top.Id));
            foreach (var child in categories.Where(c => c.ParentId == top.Id).OrderBy(c => c.Name))
                items.Add(new SelectListItem("— " + child.Name, child.Id.ToString(), selectedId == child.Id));
        }
        return items;
    }
}

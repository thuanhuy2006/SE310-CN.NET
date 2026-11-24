using BookHaven.Web.Data;
using BookHaven.Web.Services.Storefront;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BookHaven.Web.Areas.Buyer.Controllers;

public record ShopIndexViewModel(ShopViewModel Shop, StorefrontSearchQuery Query, List<Microsoft.AspNetCore.Mvc.Rendering.SelectListItem> CategoryOptions);

/// <summary>
/// BUY-06: trang shop (công khai, không cần đăng nhập). Chưa có Shop entity (SEL-01, Hiệp chưa merge) —
/// dùng ApplicationUser + SellerDisplay.ResolveName làm tạm, thay khi SEL-01 merge.
/// </summary>
[Area("Buyer")]
public class ShopController(IShopService shop, ApplicationDbContext db) : Controller
{
    public async Task<IActionResult> Index(string sellerId, [FromQuery] StorefrontSearchQuery query, CancellationToken ct)
    {
        query.SellerId = sellerId; // giữ sellerId trong Query để _Pagination/_CatalogFilters dựng link giữ nguyên bộ lọc
        var model = await shop.GetAsync(sellerId, query, ct);
        if (model is null) return NotFound();
        var categories = await db.Categories.AsNoTracking().ToListAsync(ct);
        return View(new ShopIndexViewModel(model, query, CatalogController.BuildCategoryOptions(categories, query.CategoryId)));
    }
}

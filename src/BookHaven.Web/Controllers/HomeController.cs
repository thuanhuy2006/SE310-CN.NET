using System.Diagnostics;
using System.Security.Claims;
using BookHaven.Web.Common;
using BookHaven.Web.Services.Ordering;
using BookHaven.Web.Services.Storefront;
using Microsoft.AspNetCore.Mvc;
using BookHaven.Web.Models;

namespace BookHaven.Web.Controllers;

/// <summary>UI-03 (Hiệp): trang chủ + giỏ hàng mini (null nếu không phải người mua).</summary>
public record HomeIndexViewModel(HomepageViewModel Home, CartView? Cart);

/// <summary>BUY-02 (trang chủ) + ADM-09 (trang chính sách tĩnh).</summary>
public class HomeController(IHomepageService homepage, IContentAdminService content, CartService cart) : Controller
{
    public async Task<IActionResult> Index(int? categoryId, StorefrontSort sort = StorefrontSort.Newest, CancellationToken ct = default)
    {
        var home = await homepage.GetAsync(categoryId, sort, ct);
        var buyerId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var cartView = User.IsInRole(Roles.Buyer) && !string.IsNullOrEmpty(buyerId) ? await cart.GetAsync(buyerId, ct) : null;
        return View(new HomeIndexViewModel(home, cartView));
    }

    /// <summary>Giữ route cũ (footer cửa hàng vẫn link tới), trỏ sang trang chính sách bảo mật do Admin biên tập.</summary>
    public IActionResult Privacy() => RedirectToActionPermanent(nameof(Policy), new { slug = "bao-mat" });

    public async Task<IActionResult> Policy(string slug, CancellationToken ct)
    {
        var page = await content.GetPageAsync(slug, ct);
        return page is null ? NotFound() : View(page);
    }

    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error()
    {
        return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
    }
}

using System.Diagnostics;
using System.Security.Claims;
using BookHaven.Web.Common;
using BookHaven.Web.Services.Ordering;
using BookHaven.Web.Services.Storefront;
using Microsoft.AspNetCore.Diagnostics;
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

    /// <summary>NFR-12: lỗi 500 (chỉ ngoài Development, qua UseExceptionHandler). View không dùng layout vì header đọc DB.</summary>
    // Lỗi xảy ra ở request POST thì trang lỗi cũng chạy lại bằng POST: bỏ kiểm tra CSRF ở đây (action chỉ hiển thị, không đổi dữ liệu),
    // nếu không lỗi 400 do thiếu token sẽ lại bị chặn và trả trang trắng.
    [IgnoreAntiforgeryToken]
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error()
    {
        Response.StatusCode = StatusCodes.Status500InternalServerError;
        return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
    }

    /// <summary>
    /// NFR-12: trang lỗi tiếng Việt cho 404, 403, 400... (UseStatusCodePagesWithReExecute trong Program.cs).
    /// Không đặt tên StatusCode vì trùng hàm có sẵn của ControllerBase.
    /// </summary>
    [IgnoreAntiforgeryToken]
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult HttpStatus(int code)
    {
        // Mở trực tiếp /Home/HttpStatus?code=200 hay mã lạ thì coi như 404, để trang lỗi không trả 2xx/3xx.
        if (code is < 400 or > 599) code = StatusCodes.Status404NotFound;
        // Tệp tĩnh không có (ảnh bìa, css...) thì chỉ trả mã lỗi, không dựng cả trang HTML.
        var originalPath = HttpContext.Features.Get<IStatusCodeReExecuteFeature>()?.OriginalPath;
        if (Path.HasExtension(originalPath)) return StatusCode(code);
        Response.StatusCode = code;
        return View(code);
    }
}

using System.Diagnostics;
using BookHaven.Web.Services.Storefront;
using Microsoft.AspNetCore.Mvc;
using BookHaven.Web.Models;

namespace BookHaven.Web.Controllers;

/// <summary>BUY-02 (trang chủ) + ADM-09 (trang chính sách tĩnh).</summary>
public class HomeController(IHomepageService homepage, IContentAdminService content) : Controller
{
    public async Task<IActionResult> Index(CancellationToken ct) => View(await homepage.GetAsync(ct));

    /// <summary>Giữ route cũ trong footer _Layout.cshtml, trỏ sang trang chính sách bảo mật do Admin biên tập.</summary>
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

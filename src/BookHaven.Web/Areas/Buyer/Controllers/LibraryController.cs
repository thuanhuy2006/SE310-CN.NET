using System.Security.Claims;
using BookHaven.Web.Services.Storefront;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BookHaven.Web.Areas.Buyer.Controllers;

public record LibraryIndexViewModel(IReadOnlyList<LibraryBook> Books, LibrarySort Sort);

/// <summary>
/// UI-04 (Hiệp, BUY-18): Tủ ebook (/Buyer/Library, chỉ người mua) và trình đọc (/Buyer/Library/Read/{skuId}?chapter=n).
/// Trình đọc cho cả khách chưa đăng nhập đọc thử; quyền đọc đủ kiểm tra ở server (EbookLibraryService).
/// </summary>
public class LibraryController(IEbookLibraryService library) : BuyerBaseController
{
    public async Task<IActionResult> Index(LibrarySort sort = LibrarySort.Recent, CancellationToken ct = default)
    {
        var buyerId = User.FindFirstValue(ClaimTypes.NameIdentifier)!;
        return View(new LibraryIndexViewModel(await library.GetLibraryAsync(buyerId, sort, ct), sort));
    }

    [AllowAnonymous, HttpGet]
    public async Task<IActionResult> Read(int id, int chapter = 1, CancellationToken ct = default)
    {
        var userId = User.Identity?.IsAuthenticated == true ? User.FindFirstValue(ClaimTypes.NameIdentifier) : null;
        var email = User.FindFirstValue(ClaimTypes.Email) ?? User.Identity?.Name;
        var page = await library.OpenAsync(id, chapter, userId, email, ct);
        if (page is null) return NotFound();
        Response.Headers.CacheControl = "no-store";   // trang có nội dung trả phí + watermark riêng từng người
        return View(page);
    }
}

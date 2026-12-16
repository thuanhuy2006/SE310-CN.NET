using BookHaven.Web.Services.Storefront;
using Microsoft.AspNetCore.Mvc;

namespace BookHaven.Web.Controllers;

/// <summary>
/// UI-04 (Hiệp, BUY-05): trang chi tiết sách công khai /sach/{slug}-{id}.
/// Id là khóa thật; slug sai → 301 về slug đúng; sách không có hoặc chưa công bố → 404.
/// </summary>
public class BookController(IBookDetailService books) : Controller
{
    [HttpGet("sach/{slug}-{id:int}", Name = BookLinks.RouteName)]
    public async Task<IActionResult> Details(string slug, int id, int page = 1, CancellationToken ct = default)
    {
        var book = await books.GetAsync(id, page, ct);
        if (book is null) return NotFound();
        if (!string.Equals(slug, book.Slug, StringComparison.Ordinal))
        {
            var canonical = Url.RouteUrl(BookLinks.RouteName, new { slug = book.Slug, id = book.ProductId })!;
            return RedirectPermanent(canonical + Request.QueryString);
        }
        return View(book);
    }
}

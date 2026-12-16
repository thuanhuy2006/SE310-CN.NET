using System.Security.Claims;
using BookHaven.Web.Services.Catalog;
using BookHaven.Web.Services.Storefront;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;

namespace BookHaven.Web.Areas.Buyer.Controllers;

public record LibraryIndexViewModel(IReadOnlyList<LibraryBook> Books, LibrarySort Sort);

/// <summary>
/// BUY-18: Tủ ebook (/Buyer/Library), trình xem PDF trực tuyến (/Buyer/Library/Viewer/{skuId}),
/// tải PDF giới hạn 5 lượt (/Buyer/Library/Download/{skuId}) và trình đọc thử theo chương (/Buyer/Library/Read/{skuId}).
/// </summary>
public class LibraryController(IEbookLibraryService library, IEbookFileStore ebookFiles) : BuyerBaseController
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

    [HttpGet]
    public async Task<IActionResult> Viewer(int id, CancellationToken ct = default)
    {
        var buyerId = User.FindFirstValue(ClaimTypes.NameIdentifier)!;
        var email = User.FindFirstValue(ClaimTypes.Email) ?? User.Identity?.Name;
        var model = await library.OpenPdfViewerAsync(id, buyerId, email, ct);
        if (model is null || ebookFiles.OpenPdf(await GetStoredPdfNameAsync(id, buyerId, ct)) is null)
            return NotFound();
        Response.Headers.CacheControl = "no-store";
        return View(model);
    }

    [HttpGet]
    public async Task<IActionResult> File(int id, CancellationToken ct = default)
    {
        var buyerId = User.FindFirstValue(ClaimTypes.NameIdentifier)!;
        var access = await library.OpenPdfFileAsync(id, buyerId, ct);
        if (access is null || ebookFiles.OpenPdf(access.StoredName) is not { } opened)
            return NotFound();

        Response.Headers.CacheControl = "no-store";
        Response.Headers.ContentDisposition = new ContentDispositionHeaderValue("inline")
        {
            FileNameStar = access.OriginalName
        }.ToString();
        return PhysicalFile(opened.Path, opened.ContentType, enableRangeProcessing: true);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Download(int id, string? returnUrl, CancellationToken ct = default)
    {
        var buyerId = User.FindFirstValue(ClaimTypes.NameIdentifier)!;
        // Kiểm tra tệp tồn tại trên đĩa trước khi trừ lượt tải.
        var access = await library.OpenPdfFileAsync(id, buyerId, ct);
        if (access is null || ebookFiles.OpenPdf(access.StoredName) is not { } opened)
            return NotFound();

        var outcome = await library.DownloadPdfAsync(id, buyerId, ct);
        switch (outcome.Failure)
        {
            case EbookDownloadFailure.Forbidden:
            case EbookDownloadFailure.FileMissing:
                return NotFound();
            case EbookDownloadFailure.LimitReached:
                TempData["Error"] = "Bạn đã dùng hết 5/5 lượt tải xuống cho ebook này. Bạn vẫn có thể đọc trực tuyến không giới hạn.";
                return !string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl)
                    ? Redirect(returnUrl)
                    : RedirectToAction(nameof(Index));
            default:
                Response.Headers.CacheControl = "no-store";
                return PhysicalFile(opened.Path, opened.ContentType, outcome.File!.OriginalName, enableRangeProcessing: true);
        }
    }

    private async Task<string?> GetStoredPdfNameAsync(int skuId, string buyerId, CancellationToken ct) =>
        (await library.OpenPdfFileAsync(skuId, buyerId, ct))?.StoredName;
}

using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using BookHaven.Web.Models.Accounts;
using BookHaven.Web.Models.Catalog;
using BookHaven.Web.Services.Accounts;
using BookHaven.Web.Services.Catalog;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;

namespace BookHaven.Web.Areas.Admin.Controllers;

/// <summary>
/// ADM-02 / BR-15: kiểm duyệt sách. Danh sách lọc theo trạng thái (mặc định Chờ duyệt), trang chi tiết,
/// Duyệt / Từ chối (bắt buộc lý do) / Gỡ sách vi phạm đang bán (bắt buộc lý do). Theo mẫu SellerApprovalsController.
/// P1-06: xem tệp PDF ebook và ảnh giấy tờ quyền phân phối (lưu ngoài wwwroot, chỉ Admin mở được qua controller này).
/// </summary>
public class ProductApprovalsController(ProductModerationService moderation, NotificationCenter notifier, IEbookFileStore ebookFiles)
    : AdminBaseController
{
    private string AdminId => User.FindFirstValue(ClaimTypes.NameIdentifier)!;

    public async Task<IActionResult> Index(ModerationStatus? status, bool all = false, int page = 1, CancellationToken ct = default)
    {
        if (!all && status is null) status = ModerationStatus.Pending;
        return View(await moderation.ListAsync(all ? null : status, page, ct));
    }

    public async Task<IActionResult> Details(int id, CancellationToken ct)
    {
        var product = await moderation.GetAsync(id, ct);
        return product is null ? NotFound() : View(product);
    }

    /// <summary>P1-06: mở tệp PDF ebook của 1 SKU ngay trong trình duyệt.</summary>
    [HttpGet]
    public async Task<IActionResult> EbookPdf(int skuId, CancellationToken ct)
    {
        var file = await moderation.GetEbookFileAsync(skuId, ct);
        if (file is null || ebookFiles.OpenPdf(file.StoredName) is not { } opened) return NotFound();
        Response.Headers.CacheControl = "no-store";
        Response.Headers.ContentDisposition = new ContentDispositionHeaderValue("inline") { FileNameStar = file.OriginalName }.ToString();
        return PhysicalFile(opened.Path, opened.ContentType, enableRangeProcessing: true);
    }

    /// <summary>P1-06: ảnh giấy tờ quyền phân phối của 1 SKU ebook.</summary>
    [HttpGet]
    public async Task<IActionResult> LicenseImage(int skuId, CancellationToken ct)
    {
        var file = await moderation.GetEbookFileAsync(skuId, ct);
        if (file is null || ebookFiles.OpenLicenseImage(file.LicenseImageName) is not { } opened) return NotFound();
        Response.Headers.CacheControl = "no-store";
        return PhysicalFile(opened.Path, opened.ContentType);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public Task<IActionResult> Approve(int id, string? stamp, CancellationToken ct) =>
        Run(id, () => moderation.ApproveAsync(id, AdminId, ct, stamp ?? ""), "Đã duyệt sách. Sách hiện trên sàn nếu người bán đang bật hiển thị.", ct);

    [HttpPost, ValidateAntiForgeryToken]
    public Task<IActionResult> Reject(int id, string? note, CancellationToken ct) =>
        Run(id, () => moderation.RejectAsync(id, AdminId, note, ct), "Đã từ chối sách và gửi lý do cho người bán.", ct);

    [HttpPost, ValidateAntiForgeryToken]
    public Task<IActionResult> Remove(int id, string? note, CancellationToken ct) =>
        Run(id, () => moderation.RemoveAsync(id, AdminId, note, ct), "Đã gỡ sách khỏi sàn và gửi lý do cho người bán.", ct);

    private async Task<IActionResult> Run(int id, Func<Task<ModerationOutcome>> action, string success, CancellationToken ct)
    {
        try
        {
            var outcome = await action();
            foreach (var name in outcome.ObsoleteFiles) ebookFiles.Delete(name);
            TempData["Success"] = success;
            await notifier.TryAsync(c => c.NotifyAsync(SellerNotice(outcome), ct), "kết quả duyệt sách");
        }
        catch (ValidationException ex) { TempData["Error"] = ex.Message; }
        return RedirectToAction(nameof(Details), new { id });
    }

    private NotificationRequest SellerNotice(ModerationOutcome o)
    {
        var link = Url.Action("Edit", "Products", new { area = "Seller", id = o.ProductId });
        var (title, message) = o.Status switch
        {
            ModerationStatus.Approved => ("Sách đã được duyệt", $"\"{o.Title}\" đã được duyệt và có thể hiển thị trên sàn."),
            ModerationStatus.Rejected => ("Sách bị từ chối", $"\"{o.Title}\" chưa được duyệt. Lý do: {o.Note} Bạn sửa lại rồi lưu để gửi duyệt lại."),
            _ => ("Sách bị gỡ khỏi sàn", $"\"{o.Title}\" đã bị gỡ khỏi sàn. Lý do: {o.Note}")
        };
        return new NotificationRequest(o.SellerId, NotificationType.ProductReviewed, o.ProductId, title, message, link) { SendEmail = true };
    }
}

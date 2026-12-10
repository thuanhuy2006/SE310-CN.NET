using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using BookHaven.Web.Models.Accounts;
using BookHaven.Web.Models.Catalog;
using BookHaven.Web.Services.Accounts;
using BookHaven.Web.Services.Catalog;
using Microsoft.AspNetCore.Mvc;

namespace BookHaven.Web.Areas.Admin.Controllers;

/// <summary>
/// ADM-02 / BR-15: kiểm duyệt sách. Danh sách lọc theo trạng thái (mặc định Chờ duyệt), trang chi tiết,
/// Duyệt / Từ chối (bắt buộc lý do) / Gỡ sách vi phạm đang bán (bắt buộc lý do). Theo mẫu SellerApprovalsController.
/// </summary>
public class ProductApprovalsController(ProductModerationService moderation, NotificationCenter notifier) : AdminBaseController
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

    [HttpPost, ValidateAntiForgeryToken]
    public Task<IActionResult> Approve(int id, CancellationToken ct) =>
        Run(id, () => moderation.ApproveAsync(id, AdminId, ct), "Đã duyệt sách. Sách hiện trên sàn nếu người bán đang bật hiển thị.", ct);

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

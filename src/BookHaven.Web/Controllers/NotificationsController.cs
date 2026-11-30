using System.Security.Claims;
using BookHaven.Web.Common;
using BookHaven.Web.Services.Accounts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BookHaven.Web.Controllers;

/// <summary>
/// BUY-13: trang Thông báo dùng chung cho cả 3 vai trò. Tham số portal (buyer | seller | admin) chỉ để chọn layout
/// cho giống khu đang đứng; mỗi người chỉ thấy thông báo của chính mình.
/// </summary>
[Authorize]
public class NotificationsController(NotificationCenter notifications) : Controller
{
    private string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier)!;

    public async Task<IActionResult> Index(string? portal, int page = 1, CancellationToken ct = default)
    {
        ViewBag.Portal = NormalizePortal(portal);
        var (items, total) = await notifications.ListAsync(UserId, page, ct);
        ViewBag.Page = Math.Max(1, page);
        ViewBag.TotalPages = Math.Max(1, (int)Math.Ceiling(total / (double)NotificationCenter.PageSize));
        return View(items);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Open(int id, string? portal, CancellationToken ct)
    {
        var notification = await notifications.OpenAsync(UserId, id, ct);
        if (notification is null) return NotFound();
        return NotificationCenter.IsLocalPath(notification.LinkUrl) && Url.IsLocalUrl(notification.LinkUrl)
            ? LocalRedirect(notification.LinkUrl!)
            : RedirectToAction(nameof(Index), new { portal = NormalizePortal(portal) });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> MarkAllRead(string? portal, CancellationToken ct)
    {
        var count = await notifications.MarkAllReadAsync(UserId, ct);
        TempData["Success"] = count > 0 ? $"Đã đánh dấu {count} thông báo là đã đọc." : "Không có thông báo chưa đọc.";
        return RedirectToAction(nameof(Index), new { portal = NormalizePortal(portal) });
    }

    /// <summary>Chỉ nhận seller/admin khi tài khoản có đúng vai trò đó; còn lại dùng layout cửa hàng.</summary>
    private string? NormalizePortal(string? portal) => portal?.ToLowerInvariant() switch
    {
        "seller" when User.IsInRole(Roles.Seller) => "seller",
        "admin" when User.IsInRole(Roles.Admin) => "admin",
        _ => null
    };
}

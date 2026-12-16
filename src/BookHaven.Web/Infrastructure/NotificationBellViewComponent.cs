using System.Security.Claims;
using BookHaven.Web.Services.Accounts;
using Microsoft.AspNetCore.Mvc;

namespace BookHaven.Web.Infrastructure;

public record NotificationBellModel(int Unread, string? Portal);

/// <summary>BUY-13: chuông thông báo kèm số tin chưa đọc (header chung — UI-05: Seller/Admin cũng dùng header tối nên bỏ biến thể sáng).</summary>
public class NotificationBellViewComponent(NotificationCenter notifications) : ViewComponent
{
    public async Task<IViewComponentResult> InvokeAsync()
    {
        var userId = UserClaimsPrincipal.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrEmpty(userId)) return Content("");

        var area = ViewContext.RouteData.Values["area"]?.ToString();
        var portal = area switch { "Seller" => "seller", "Admin" => "admin", _ => null };
        var unread = await notifications.UnreadCountAsync(userId, HttpContext.RequestAborted);
        return View(new NotificationBellModel(unread, portal));
    }
}

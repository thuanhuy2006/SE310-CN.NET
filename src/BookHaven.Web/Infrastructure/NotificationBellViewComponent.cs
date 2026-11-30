using System.Security.Claims;
using BookHaven.Web.Services.Accounts;
using Microsoft.AspNetCore.Mvc;

namespace BookHaven.Web.Infrastructure;

public record NotificationBellModel(int Unread, string? Portal, bool Light);

/// <summary>BUY-13: chuông thông báo kèm số tin chưa đọc. light = true cho layout sáng (Seller/Admin).</summary>
public class NotificationBellViewComponent(NotificationCenter notifications) : ViewComponent
{
    public async Task<IViewComponentResult> InvokeAsync(bool light = false)
    {
        var userId = UserClaimsPrincipal.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrEmpty(userId)) return Content("");

        var area = ViewContext.RouteData.Values["area"]?.ToString();
        var portal = area switch { "Seller" => "seller", "Admin" => "admin", _ => null };
        var unread = await notifications.UnreadCountAsync(userId, HttpContext.RequestAborted);
        return View(new NotificationBellModel(unread, portal, light));
    }
}

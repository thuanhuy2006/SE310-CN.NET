using System.Security.Claims;
using BookHaven.Web.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BookHaven.Web.Infrastructure;

public record PortalNavItem(string Label, string Controller, string Action, bool Active);

public record PortalNavModel(string Portal, string Eyebrow, string Heading, IReadOnlyList<PortalNavItem> Items, string? PublicShopSellerId);

/// <summary>
/// UI-05 (Hiệp): menu bên dùng chung cho Seller Center và Quản trị (mockup hình 7).
/// portal = "seller" | "admin". Mục đang chọn lấy theo controller (+ action với trang Nội dung của Admin).
/// </summary>
public class PortalNavViewComponent(ApplicationDbContext db) : ViewComponent
{
    public async Task<IViewComponentResult> InvokeAsync(string portal)
    {
        var controller = ViewContext.RouteData.Values["controller"]?.ToString() ?? "";
        var action = ViewContext.RouteData.Values["action"]?.ToString() ?? "";
        PortalNavItem Item(string label, string c, string a = "Index", Func<bool>? active = null) =>
            new(label, c, a, active?.Invoke() ?? string.Equals(controller, c, StringComparison.OrdinalIgnoreCase));

        if (portal == "admin")
        {
            var onContent = string.Equals(controller, "Content", StringComparison.OrdinalIgnoreCase);
            return View(new PortalNavModel("admin", "BookHaven", "Quản trị sàn",
            [
                Item("Tổng quan", "Home"),
                Item("Duyệt seller", "SellerApprovals"),
                Item("Duyệt sách", "ProductApprovals"),   // ADM-02
                Item("Thể loại sách", "Categories"),
                Item("Sách nổi bật", "Content", "Featured", () => onContent && action is "Featured"),
                Item("Trang nội dung", "Content", "Pages", () => onContent && action is not "Featured"),
                Item("Đơn hàng", "Orders"),
                Item("Tranh chấp", "Disputes"),
                Item("Chi trả seller", "Payouts"),
                Item("Cấu hình phí", "Fees"),
                Item("Chạy job", "Jobs"),
            ], null));
        }

        var sellerId = UserClaimsPrincipal.FindFirstValue(ClaimTypes.NameIdentifier);
        var shopName = string.IsNullOrEmpty(sellerId)
            ? null
            : await db.Shops.AsNoTracking().Where(s => s.OwnerId == sellerId).Select(s => s.Name).FirstOrDefaultAsync(HttpContext.RequestAborted);
        return View(new PortalNavModel("seller", "Seller Center", string.IsNullOrWhiteSpace(shopName) ? "Shop của tôi" : shopName,
        [
            Item("Tổng quan", "Home"),
            Item("Sách & SKU", "Products"),
            Item("Đơn hàng", "Orders"),
            Item("Đổi trả", "Returns"),
            Item("Đánh giá", "Reviews"),
            Item("Tài chính & Ví", "Finance"),
            Item("Hồ sơ shop", "ShopProfile"),
        ], sellerId));
    }
}

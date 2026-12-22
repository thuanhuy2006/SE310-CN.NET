using BookHaven.Web.Data;
using BookHaven.Web.Models.Accounts;
using BookHaven.Web.Models.Ordering;
using BookHaven.Web.Services.Finance.Orders;
using BookHaven.Web.Services.Integration;
using BookHaven.Web.Services.Ordering;
using BookHaven.Web.Services.Storefront;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace BookHaven.Web.Services.Accounts;

/// <summary>
/// BUY-13 (Hiệp): bản thật của INotificationService (hợp đồng do Quý chốt), thay FakeNotificationService.
/// Đăng ký trong AddAccountsModule; AddOrderingModule dùng TryAdd nên không ghi đè bản này.
/// Người mua: thông báo web + email khi đặt hàng thành công và mỗi lần đơn đổi trạng thái.
/// Người bán: thông báo web khi có đơn mới, người mua hủy đơn hoặc yêu cầu trả hàng.
/// </summary>
public class NotificationService(ApplicationDbContext db, NotificationCenter center, IOptions<EmailOptions> emailOptions,
    IOptions<OrderingOptions> ordering, ILogger<NotificationService> logger) : INotificationService
{
    private string ConfirmationTimeout => OrderAutomationService.FormatDuration(ordering.Value.ConfirmationTimeout);

    public async Task OrderPlacedAsync(int orderGroupId, CancellationToken ct = default)
    {
        var group = await db.OrderGroups.AsNoTracking()
            .Include(g => g.Orders).ThenInclude(o => o.Items)
            .AsSplitQuery()
            .SingleOrDefaultAsync(g => g.Id == orderGroupId, ct);
        if (group is null) { logger.LogWarning("OrderPlaced: không tìm thấy đơn tổng {GroupId}", orderGroupId); return; }

        // VNPay báo thành công sau khi đơn đã hủy: đơn chờ hoàn tiền, người mua đã có thông báo hủy.
        if (group.Orders.All(o => o.Status == OrderStatus.Cancelled)) return;

        // Chống gửi trùng (ví dụ cổng thanh toán gọi lại 2 lần)
        if (await db.Notifications.AnyAsync(n => n.UserId == group.BuyerId && n.Type == NotificationType.OrderPlaced && n.RefId == group.Id, ct))
            return;

        var buyer = await db.Users.AsNoTracking().Where(u => u.Id == group.BuyerId)
            .Select(u => new { u.Email, u.FullName }).SingleOrDefaultAsync(ct);
        var buyerName = string.IsNullOrWhiteSpace(buyer?.FullName) ? group.RecipientName : buyer.FullName;
        var shopNames = await SellerDisplay.LoadNamesAsync(db, group.Orders.Select(o => o.SellerId), ct);
        var buyerLink = $"/Buyer/Orders?group={group.Id}";
        var email = EmailTemplates.OrderPlaced(group, buyerName, shopNames,
            EmailTemplates.AbsoluteUrl(emailOptions.Value.AppBaseUrl, buyerLink));

        var requests = new List<NotificationRequest>
        {
            new(group.BuyerId, NotificationType.OrderPlaced, group.Id, $"Đặt hàng thành công · {group.Code}",
                $"Đơn {group.Code} gồm {group.Orders.Count} đơn con, tổng {OrderFormat.Vnd(group.GrandTotal)}. {NextStep(group)}",
                buyerLink)
            { SendEmail = true, EmailSubject = email.Subject, EmailHtml = email.Html, EmailText = email.Text }
        };
        foreach (var order in group.Orders)
        {
            var count = order.Items.Sum(i => i.Quantity);
            requests.Add(new(order.SellerId, NotificationType.SellerNewOrder, order.Id, $"Đơn mới · {order.Code}",
                $"Bạn có đơn mới {order.Code}: {count} sản phẩm, {OrderFormat.Vnd(order.Total)}. {(order.IsEbookOnly ? "Đơn ebook đã giao tự động, bạn không cần xác nhận." : $"Hãy xác nhận trong {ConfirmationTimeout}.")}",
                $"/Seller/Orders/Details/{order.Id}"));
        }
        await center.NotifyAsync(requests, ct);
    }

    public async Task OrderStatusChangedAsync(int orderId, CancellationToken ct = default)
    {
        var order = await db.Orders.AsNoTracking().Include(o => o.Group)
            .SingleOrDefaultAsync(o => o.Id == orderId, ct);
        if (order is null) { logger.LogWarning("OrderStatusChanged: không tìm thấy đơn {OrderId}", orderId); return; }

        var title = $"Đơn {order.Code}: {OrderStateMachine.Label(order.Status)}";
        // Có nơi gọi lại khi trạng thái không đổi (ví dụ cập nhật đổi trả): bỏ qua nếu thông báo gần nhất của đơn này đã là trạng thái đó
        var last = await db.Notifications.AsNoTracking()
            .Where(n => n.UserId == order.Group.BuyerId && n.Type == NotificationType.OrderStatusChanged && n.RefId == order.Id)
            .OrderByDescending(n => n.Id).Select(n => n.Title).FirstOrDefaultAsync(ct);
        if (last == title) return;

        var requests = new List<NotificationRequest>
        {
            new(order.Group.BuyerId, NotificationType.OrderStatusChanged, order.Id, title, BuyerMessage(order),
                $"/Buyer/Orders/Details/{order.Id}") { SendEmail = true }
        };

        var sellerMessage = order.Status switch
        {
            OrderStatus.Cancelled when order.CancelledBy is not OrderActor.Seller =>
                $"Đơn {order.Code} đã bị hủy bởi {OrderStateMachine.ActorLabel(order.CancelledBy ?? OrderActor.System)}. Lý do: {order.CancelReason ?? "không ghi"}.",
            OrderStatus.ReturnRequested =>
                $"Người mua yêu cầu trả hàng cho đơn {order.Code}. Vui lòng xử lý trong mục Đổi trả.",
            _ => null
        };
        if (sellerMessage is not null)
        {
            var link = order.Status == OrderStatus.ReturnRequested ? "/Seller/Returns" : $"/Seller/Orders/Details/{order.Id}";
            requests.Add(new(order.SellerId, NotificationType.SellerOrderUpdate, order.Id, title, sellerMessage, link));
        }
        await center.NotifyAsync(requests, ct);
    }

    /// <summary>BR-16: đơn ebook được giao ngay khi thanh toán, chỉ đơn sách giấy mới chờ người bán xác nhận.</summary>
    private string NextStep(OrderGroup group)
    {
        const string ebook = "Ebook đã có trong Tủ sách của bạn.";
        if (group.Orders.All(o => o.IsEbookOnly)) return ebook;
        var paper = $"Người bán sẽ xác nhận đơn sách giấy trong {ConfirmationTimeout}.";
        return group.Orders.Any(o => o.IsEbookOnly) ? $"{ebook} {paper}" : $"Người bán sẽ xác nhận đơn trong {ConfirmationTimeout}.";
    }

    internal static string BuyerMessage(Order order) => order.Status switch
    {
        OrderStatus.AwaitingPayment => $"Đơn {order.Code} đang chờ thanh toán.",
        OrderStatus.AwaitingConfirmation => $"Đơn {order.Code} đã thanh toán và đang chờ người bán xác nhận.",
        OrderStatus.Shipping => $"Người bán đã xác nhận và giao đơn {order.Code} cho đơn vị vận chuyển.",
        OrderStatus.Delivered when order.IsEbookOnly => $"Ebook của đơn {order.Code} đã sẵn sàng trong Tủ sách của bạn.",
        OrderStatus.Delivered => $"Đơn {order.Code} đã giao thành công. Nếu có vấn đề, bạn có thể yêu cầu đổi trả.",
        OrderStatus.ReturnRequested => $"Yêu cầu đổi trả cho đơn {order.Code} đã được ghi nhận, người bán sẽ phản hồi sớm.",
        OrderStatus.Completed => $"Đơn {order.Code} đã hoàn tất. Hãy đánh giá những cuốn sách bạn đã mua nhé!",
        OrderStatus.Cancelled => $"Đơn {order.Code} đã bị hủy. Lý do: {order.CancelReason ?? "không ghi"}.",
        OrderStatus.Refunded => $"Đơn {order.Code} đã được hoàn {OrderFormat.Vnd(order.RefundAmount)}.",
        _ => $"Đơn {order.Code} chuyển sang trạng thái {OrderStateMachine.Label(order.Status)}."
    };
}

using System.ComponentModel.DataAnnotations;
using BookHaven.Web.Data;
using BookHaven.Web.Models.Catalog;
using BookHaven.Web.Models.Ordering;
using BookHaven.Web.Services.Integration;
using Microsoft.EntityFrameworkCore;

namespace BookHaven.Web.Services.Ordering;

/// <summary>
/// Thao tác trên đơn con. Thuận (SEL-04, vận chuyển, đổi trả, job tự hủy/tự hoàn tất) gọi TransitionAsync/CancelAsync,
/// không tự gán Order.Status. Mọi tác động phụ (tồn kho, hoàn tiền, quyền ebook) nằm trong ApplyAsync.
/// </summary>
public class OrderService(ApplicationDbContext db, INotificationService notifications, IEbookLicenseService ebooks,
    TimeProvider clock, ILogger<OrderService> logger)
{
    public async Task<Order> TransitionAsync(int orderId, OrderStatus to, OrderActor actor, string? actorId,
        string? note = null, int? expectedVersion = null, CancellationToken ct = default)
    {
        note = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        if (note?.Length > 500) throw new ValidationException("Ghi chú tối đa 500 ký tự.");
        if (to == OrderStatus.Cancelled)
        {
            if (note is null && actor is OrderActor.Seller or OrderActor.Admin) throw new ValidationException("Nhập lý do hủy đơn.");
            note ??= actor == OrderActor.Buyer ? "Người mua hủy đơn" : "Hệ thống tự hủy";
        }

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var order = await LoadAsync(orderId, actor, actorId, expectedVersion, ct);
        var revokeEbook = await ApplyAsync(order, to, actor, actorId, note, clock.GetUtcNow().UtcDateTime, ct);
        await SaveAsync(ct);
        await transaction.CommitAsync(ct);
        logger.LogInformation("Order {Code} → {Status} by {Actor} {ActorId}", order.Code, to, actor, actorId);

        if (revokeEbook) await SafeAsync(() => ebooks.RevokeForOrderAsync(order.Id, ct), "thu hồi ebook");
        await SafeAsync(() => notifications.OrderStatusChangedAsync(order.Id, ct), "gửi thông báo");
        return order;
    }

    /// <summary>Hủy đơn (BR-01, BR-02, BR-03, SEL-04). Người bán bắt buộc nhập lý do.</summary>
    public Task<Order> CancelAsync(int orderId, OrderActor actor, string? actorId, string? reason,
        int? expectedVersion = null, CancellationToken ct = default) =>
        TransitionAsync(orderId, OrderStatus.Cancelled, actor, actorId, reason, expectedVersion, ct);

    /// <summary>
    /// Đổi trạng thái kèm tác động phụ, trong transaction của người gọi:
    /// cộng lại tồn kho sách giấy khi hủy / hoàn hàng (BR-04), đánh dấu chờ hoàn tiền khi đơn đã thu tiền,
    /// trả về true nếu cần thu hồi quyền ebook sau khi commit (BR-17).
    /// </summary>
    internal async Task<bool> ApplyAsync(Order order, OrderStatus to, OrderActor actor, string? actorId, string? note, DateTime now, CancellationToken ct)
    {
        var from = order.Status;
        var wasPaid = order.PaidAt is not null;
        OrderStateMachine.Apply(order, to, actor, actorId, note, now);
        if (OrderStateMachine.RestocksOn(from, to))
        {
            foreach (var item in order.Items.Where(x => x.Format == BookFormat.Physical))
            {
                var skuId = item.SkuId;
                var quantity = item.Quantity;
                await db.Skus.Where(x => x.Id == skuId && x.Stock != null)
                    .ExecuteUpdateAsync(s => s.SetProperty(x => x.Stock, x => x.Stock + quantity), ct);
            }
        }
        var refund = (to == OrderStatus.Cancelled && wasPaid) || to == OrderStatus.Refunded;
        if (refund && order.RefundStatus == RefundStatus.None)
        {
            // Hoàn toàn bộ số tiền người mua đã trả (BR-07: MVP không xử lý phí ship hoàn).
            order.RefundStatus = RefundStatus.Pending;
            order.RefundAmount = order.Total;
        }
        return refund && order.Items.Any(x => x.Format == BookFormat.Ebook);
    }

    private async Task<Order> LoadAsync(int orderId, OrderActor actor, string? actorId, int? expectedVersion, CancellationToken ct)
    {
        var order = await db.Orders.Include(x => x.Group).Include(x => x.Items)
            .SingleOrDefaultAsync(x => x.Id == orderId, ct);
        var owns = order is not null && actor switch
        {
            OrderActor.Buyer => order.Group.BuyerId == actorId,
            OrderActor.Seller => order.SellerId == actorId,
            _ => true
        };
        if (!owns) throw new ValidationException("Không tìm thấy đơn hàng.");
        if (expectedVersion is int version && order!.Version != version)
            throw new ValidationException("Đơn hàng vừa thay đổi. Tải lại trang rồi thử lại.");
        return order!;
    }

    private async Task SaveAsync(CancellationToken ct)
    {
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException)
        {
            throw new ValidationException("Đơn hàng vừa thay đổi. Tải lại trang rồi thử lại.");
        }
    }

    private async Task SafeAsync(Func<Task> action, string what)
    {
        try { await action(); }
        catch (Exception ex) { logger.LogError(ex, "Không thể {What}", what); }
    }
}

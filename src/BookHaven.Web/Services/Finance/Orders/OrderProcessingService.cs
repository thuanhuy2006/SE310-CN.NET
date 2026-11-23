using System.ComponentModel.DataAnnotations;
using BookHaven.Web.Data;
using BookHaven.Web.Models.Finance;
using BookHaven.Web.Models.Ordering;
using BookHaven.Web.Services.Ordering;
using Microsoft.EntityFrameworkCore;

namespace BookHaven.Web.Services.Finance.Orders;

public sealed record SellerOrderActionResult(Order Order, Shipment? Shipment);

/// <summary>SEL-04: Xử lý đơn hàng phía Seller (xác nhận + sinh vận đơn, cập nhật đã giao, hủy hết hàng).</summary>
public interface ISellerOrderProcessingService
{
    Task<SellerOrderActionResult> ConfirmOrderAsync(int orderId, string sellerId, int? expectedVersion = null, string? note = null, CancellationToken ct = default);
    Task<SellerOrderActionResult> MarkDeliveredAsync(int orderId, string sellerId, int? expectedVersion = null, string? note = null, CancellationToken ct = default);
    Task<Order> CancelOrderAsync(int orderId, string sellerId, string reason, int? expectedVersion = null, CancellationToken ct = default);
}

public class SellerOrderProcessingService(
    ApplicationDbContext db,
    OrderService orderService,
    IShipmentService shipmentService) : ISellerOrderProcessingService
{
    public async Task<SellerOrderActionResult> ConfirmOrderAsync(
        int orderId,
        string sellerId,
        int? expectedVersion = null,
        string? note = null,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(sellerId))
            throw new ValidationException("Không xác định được người bán.");

        var snapshot = await db.Orders.AsNoTracking()
            .Where(o => o.Id == orderId)
            .Select(o => new { o.Id, o.SellerId, o.IsEbookOnly })
            .SingleOrDefaultAsync(ct);

        if (snapshot is null || snapshot.SellerId != sellerId)
            throw new ValidationException("Không tìm thấy đơn hàng.");

        if (snapshot.IsEbookOnly)
            throw new ValidationException("Đơn ebook được giao tự động sau khi thanh toán, không cần xác nhận vận chuyển.");

        var cleanNote = string.IsNullOrWhiteSpace(note)
            ? "Người bán xác nhận đơn và tạo vận đơn giả lập"
            : note.Trim();

        // Chuyển Chờ xác nhận -> Đang giao qua OrderStateMachine (kèm kiểm tra quyền, version và gửi INotificationService).
        var order = await orderService.TransitionAsync(
            orderId,
            OrderStatus.Shipping,
            OrderActor.Seller,
            sellerId,
            cleanNote,
            expectedVersion,
            ct);

        // Sinh mã vận đơn giả lập qua dịch vụ shipping của foundation (idempotent).
        var shipment = await shipmentService.CreateForOrderAsync(
            order.Id,
            sellerId,
            OrderActor.Seller,
            cleanNote,
            ct);

        return new SellerOrderActionResult(order, shipment);
    }

    public async Task<SellerOrderActionResult> MarkDeliveredAsync(
        int orderId,
        string sellerId,
        int? expectedVersion = null,
        string? note = null,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(sellerId))
            throw new ValidationException("Không xác định được người bán.");

        var cleanNote = string.IsNullOrWhiteSpace(note)
            ? "Đã giao hàng thành công cho người mua"
            : note.Trim();

        // Chuyển Đang giao -> Đã giao qua OrderStateMachine (COD tự đặt PaidAt = now coi như đã thu tiền, gửi INotificationService).
        var order = await orderService.TransitionAsync(
            orderId,
            OrderStatus.Delivered,
            OrderActor.Seller,
            sellerId,
            cleanNote,
            expectedVersion,
            ct);

        Shipment? shipment = null;
        if (!order.IsEbookOnly && await db.Shipments.AnyAsync(s => s.OrderId == order.Id, ct))
        {
            shipment = await shipmentService.UpdateStatusAsync(
                order.Id,
                ShipmentStatus.Delivered,
                OrderActor.Seller,
                sellerId,
                cleanNote,
                ct);
        }

        return new SellerOrderActionResult(order, shipment);
    }

    public async Task<Order> CancelOrderAsync(
        int orderId,
        string sellerId,
        string reason,
        int? expectedVersion = null,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(sellerId))
            throw new ValidationException("Không xác định được người bán.");

        if (string.IsNullOrWhiteSpace(reason))
            throw new ValidationException("Vui lòng nhập lý do hủy đơn (ví dụ: hết hàng).");

        // Dùng hàm hủy + trả tồn kho (BR-04) + gửi thông báo của Quý.
        return await orderService.CancelAsync(
            orderId,
            OrderActor.Seller,
            sellerId,
            reason.Trim(),
            expectedVersion,
            ct);
    }
}

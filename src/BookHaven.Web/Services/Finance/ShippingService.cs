using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using BookHaven.Web.Data;
using BookHaven.Web.Models.Finance;
using BookHaven.Web.Models.Ordering;
using BookHaven.Web.Services.Integration;
using Microsoft.EntityFrameworkCore;

namespace BookHaven.Web.Services.Finance;

/// <summary>Dịch vụ vận chuyển giả lập (thay thế FakeShippingService, giữ nguyên chữ ký IShippingService của Quý).</summary>
public class ShippingService : IShippingService
{
    public const long FlatFee = 30_000;

    /// <summary>Phí ship cố định cho đơn sách giấy; đơn chỉ có ebook bằng 0.</summary>
    public long QuoteFee(string sellerId, bool hasPhysicalItems) => hasPhysicalItems ? FlatFee : 0;
}

/// <summary>Quản lý vận đơn giả lập cho đơn con sách giấy (SEL-04).</summary>
public interface IShipmentService
{
    /// <summary>Sinh mã vận đơn giả lập cho đơn con sách giấy. Idempotent nếu đơn đã có vận đơn.</summary>
    Task<Shipment> CreateForOrderAsync(int orderId, string actorId, OrderActor actor = OrderActor.Seller, string? note = null, CancellationToken ct = default);

    /// <summary>Cập nhật trạng thái vận đơn và ghi lịch sử.</summary>
    Task<Shipment> UpdateStatusAsync(int orderId, ShipmentStatus status, OrderActor actor, string? actorId, string? note = null, CancellationToken ct = default);

    /// <summary>Lấy vận đơn (kèm lịch sử trạng thái) theo mã đơn con.</summary>
    Task<Shipment?> GetByOrderIdAsync(int orderId, CancellationToken ct = default);
}

public class ShipmentService(ApplicationDbContext db, TimeProvider clock) : IShipmentService
{
    public async Task<Shipment> CreateForOrderAsync(int orderId, string actorId, OrderActor actor = OrderActor.Seller, string? note = null, CancellationToken ct = default)
    {
        var existing = await db.Shipments.Include(x => x.Events).SingleOrDefaultAsync(x => x.OrderId == orderId, ct);
        if (existing is not null) return existing;

        var order = await db.Orders.Include(x => x.Group).SingleOrDefaultAsync(x => x.Id == orderId, ct)
            ?? throw new ValidationException("Không tìm thấy đơn hàng.");
        if (order.IsEbookOnly)
            throw new ValidationException("Đơn chỉ có ebook không tạo vận đơn.");

        var now = clock.GetUtcNow().UtcDateTime;
        var codAmount = order.Group.PaymentMethod == PaymentMethod.Cod ? order.Total : 0;
        var suffix = Convert.ToHexString(RandomNumberGenerator.GetBytes(2));
        var trackingCode = $"BH{now:yyMMdd}{order.Id:D5}{suffix}";

        var shipment = new Shipment
        {
            OrderId = order.Id,
            TrackingCode = trackingCode,
            CarrierName = "BookHaven Express",
            CodAmount = codAmount,
            Status = ShipmentStatus.InTransit,
            CreatedAt = now,
            UpdatedAt = now,
            Events =
            [
                new ShipmentEvent
                {
                    Status = ShipmentStatus.InTransit,
                    Actor = actor,
                    ActorId = actorId,
                    Note = string.IsNullOrWhiteSpace(note) ? $"Đã tạo vận đơn {trackingCode} và bàn giao vận chuyển" : note.Trim(),
                    At = now
                }
            ]
        };

        db.Shipments.Add(shipment);
        await db.SaveChangesAsync(ct);
        return shipment;
    }

    public async Task<Shipment> UpdateStatusAsync(int orderId, ShipmentStatus status, OrderActor actor, string? actorId, string? note = null, CancellationToken ct = default)
    {
        var shipment = await db.Shipments.Include(x => x.Events).SingleOrDefaultAsync(x => x.OrderId == orderId, ct)
            ?? throw new ValidationException("Không tìm thấy vận đơn của đơn hàng này.");

        var now = clock.GetUtcNow().UtcDateTime;
        shipment.Status = status;
        shipment.UpdatedAt = now;
        if (status == ShipmentStatus.Delivered && shipment.DeliveredAt is null)
            shipment.DeliveredAt = now;

        shipment.Events.Add(new ShipmentEvent
        {
            ShipmentId = shipment.Id,
            Status = status,
            Actor = actor,
            ActorId = actorId,
            Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim(),
            At = now
        });

        await db.SaveChangesAsync(ct);
        return shipment;
    }

    public Task<Shipment?> GetByOrderIdAsync(int orderId, CancellationToken ct = default) =>
        db.Shipments.AsNoTracking().Include(x => x.Events.OrderBy(e => e.At)).SingleOrDefaultAsync(x => x.OrderId == orderId, ct);
}

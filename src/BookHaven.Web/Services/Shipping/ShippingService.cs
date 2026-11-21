using System.Security.Cryptography;
using BookHaven.Web.Data;
using BookHaven.Web.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace BookHaven.Web.Services.Shipping;

/// <summary>
/// Adapter đơn vị vận chuyển. MVP dùng bản giả lập <see cref="FakeShippingService"/>;
/// khi tích hợp GHN/GHTK chỉ cần cài lại interface này.
/// Người dùng: Quý (phí ship lúc checkout, ADM-04), Thuận (SEL-04).
/// </summary>
public interface IShippingService
{
    /// <summary>Phí ship của một đơn con. Đơn chỉ có ebook (physicalItemCount = 0) miễn phí.</summary>
    decimal CalculateFee(int physicalItemCount);

    /// <summary>Tạo vận đơn và sinh mã. Gọi lại cho cùng đơn con trả về vận đơn đã có (idempotent).</summary>
    Task<Shipment> CreateShipmentAsync(int orderId, decimal fee, decimal codAmount, CancellationToken ct = default);

    /// <summary>Cập nhật trạng thái (giả lập webhook hãng vận chuyển). Chuyển sai thứ tự ném <see cref="InvalidOperationException"/>.</summary>
    Task<Shipment> UpdateStatusAsync(string trackingCode, ShipmentStatus status, string? note = null, CancellationToken ct = default);

    Task<Shipment?> FindByOrderAsync(int orderId, CancellationToken ct = default);
}

public class ShippingOptions
{
    public const string Section = "Shipping";
    public decimal FlatFee { get; set; } = 30_000;
    public string CarrierName { get; set; } = "BookHaven Express (giả lập)";
}

public class FakeShippingService(ApplicationDbContext db, IOptions<ShippingOptions> options, TimeProvider clock) : IShippingService
{
    private const string CodeAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

    private static readonly Dictionary<ShipmentStatus, ShipmentStatus[]> Allowed = new()
    {
        [ShipmentStatus.Created] = [ShipmentStatus.PickedUp],
        [ShipmentStatus.PickedUp] = [ShipmentStatus.Delivered, ShipmentStatus.Failed],
        [ShipmentStatus.Failed] = [ShipmentStatus.Returned],
        [ShipmentStatus.Delivered] = [],
        [ShipmentStatus.Returned] = [],
    };

    public static bool CanTransition(ShipmentStatus from, ShipmentStatus to) => Allowed[from].Contains(to);

    public decimal CalculateFee(int physicalItemCount)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(physicalItemCount);
        return physicalItemCount == 0 ? 0 : options.Value.FlatFee;
    }

    public async Task<Shipment> CreateShipmentAsync(int orderId, decimal fee, decimal codAmount, CancellationToken ct = default)
    {
        if (fee < 0 || codAmount < 0) throw new ArgumentOutOfRangeException(nameof(fee), "Số tiền không được âm.");
        var existing = await FindByOrderAsync(orderId, ct);
        if (existing is not null) return existing;

        var now = clock.GetUtcNow().UtcDateTime;
        var code = await NewTrackingCodeAsync(now, ct);
        var shipment = new Shipment
        {
            OrderId = orderId,
            Carrier = options.Value.CarrierName,
            TrackingCode = code,
            Fee = fee,
            CodAmount = codAmount,
            Status = ShipmentStatus.Created,
            CreatedAtUtc = now,
            UpdatedAtUtc = now,
            Version = 1,
            Events = [new ShipmentEvent { Status = ShipmentStatus.Created, OccurredAtUtc = now, Note = "Tạo vận đơn" }],
        };
        db.Shipments.Add(shipment);
        await db.SaveChangesAsync(ct);
        return shipment;
    }

    public async Task<Shipment> UpdateStatusAsync(string trackingCode, ShipmentStatus status, string? note = null, CancellationToken ct = default)
    {
        var shipment = await db.Shipments.SingleOrDefaultAsync(x => x.TrackingCode == trackingCode, ct)
            ?? throw new InvalidOperationException($"Không tìm thấy vận đơn {trackingCode}.");
        if (shipment.Status == status) return shipment; // webhook gửi lặp: bỏ qua
        if (!CanTransition(shipment.Status, status))
            throw new InvalidOperationException($"Không thể chuyển vận đơn từ {shipment.Status} sang {status}.");

        var now = clock.GetUtcNow().UtcDateTime;
        shipment.Status = status;
        shipment.UpdatedAtUtc = now;
        shipment.Version++;
        db.ShipmentEvents.Add(new ShipmentEvent { ShipmentId = shipment.Id, Status = status, Note = note, OccurredAtUtc = now });
        await db.SaveChangesAsync(ct);
        return shipment;
    }

    public Task<Shipment?> FindByOrderAsync(int orderId, CancellationToken ct = default) =>
        db.Shipments.SingleOrDefaultAsync(x => x.OrderId == orderId, ct);

    private async Task<string> NewTrackingCodeAsync(DateTime now, CancellationToken ct)
    {
        for (var attempt = 0; attempt < 5; attempt++)
        {
            var code = $"BH{now:yyMMdd}{RandomNumberGenerator.GetString(CodeAlphabet, 6)}";
            if (!await db.Shipments.AnyAsync(x => x.TrackingCode == code, ct)) return code;
        }
        throw new InvalidOperationException("Không sinh được mã vận đơn duy nhất.");
    }
}

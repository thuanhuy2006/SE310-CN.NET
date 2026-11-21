using BookHaven.Web.Models;
using BookHaven.Web.Services.Shipping;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace BookHaven.Tests;

public class FakeShippingServiceTests
{
    private readonly FakeTimeProvider clock = new(new DateTimeOffset(2026, 11, 20, 8, 0, 0, TimeSpan.Zero));

    private FakeShippingService Create(SqliteDb sqlite) =>
        new(sqlite.Db, Options.Create(new ShippingOptions { FlatFee = 30_000 }), clock);

    [Theory]
    [InlineData(0, 0)]       // chỉ có ebook
    [InlineData(1, 30_000)]
    [InlineData(5, 30_000)]  // phí cố định, không theo số cuốn
    public void Fee_is_flat_and_free_for_ebook_only(int physicalItems, decimal expected)
    {
        using var sqlite = new SqliteDb();
        Assert.Equal(expected, Create(sqlite).CalculateFee(physicalItems));
    }

    [Fact]
    public async Task Create_generates_tracking_code_and_history()
    {
        using var sqlite = new SqliteDb();
        var shipment = await Create(sqlite).CreateShipmentAsync(orderId: 42, fee: 30_000, codAmount: 230_000);

        Assert.Matches("^BH261120[A-Z2-9]{6}$", shipment.TrackingCode);
        Assert.Equal(ShipmentStatus.Created, shipment.Status);
        await using var check = sqlite.NewContext();
        var saved = await check.Shipments.Include(x => x.Events).SingleAsync();
        Assert.Equal(230_000, saved.CodAmount);
        Assert.Single(saved.Events);
    }

    [Fact]
    public async Task Create_is_idempotent_per_order()
    {
        using var sqlite = new SqliteDb();
        var service = Create(sqlite);
        var first = await service.CreateShipmentAsync(42, 30_000, 0);
        var second = await service.CreateShipmentAsync(42, 30_000, 0);
        var other = await service.CreateShipmentAsync(43, 30_000, 0);

        Assert.Equal(first.TrackingCode, second.TrackingCode);
        Assert.NotEqual(first.TrackingCode, other.TrackingCode);
        Assert.Equal(2, await sqlite.Db.Shipments.CountAsync());
    }

    [Fact]
    public async Task Happy_path_records_every_status()
    {
        using var sqlite = new SqliteDb();
        var service = Create(sqlite);
        var shipment = await service.CreateShipmentAsync(1, 30_000, 0);

        await service.UpdateStatusAsync(shipment.TrackingCode, ShipmentStatus.PickedUp);
        clock.Advance(TimeSpan.FromDays(2));
        var delivered = await service.UpdateStatusAsync(shipment.TrackingCode, ShipmentStatus.Delivered, "Đã giao cho người mua");

        Assert.Equal(ShipmentStatus.Delivered, delivered.Status);
        Assert.Equal(clock.GetUtcNow().UtcDateTime, delivered.UpdatedAtUtc);
        await using var check = sqlite.NewContext();
        var statuses = await check.ShipmentEvents.OrderBy(x => x.Id).Select(x => x.Status).ToListAsync();
        Assert.Equal([ShipmentStatus.Created, ShipmentStatus.PickedUp, ShipmentStatus.Delivered], statuses);
    }

    [Fact]
    public async Task Failed_delivery_can_be_returned()
    {
        using var sqlite = new SqliteDb();
        var service = Create(sqlite);
        var code = (await service.CreateShipmentAsync(1, 30_000, 100_000)).TrackingCode;

        await service.UpdateStatusAsync(code, ShipmentStatus.PickedUp);
        await service.UpdateStatusAsync(code, ShipmentStatus.Failed, "Người mua không nhận");
        var returned = await service.UpdateStatusAsync(code, ShipmentStatus.Returned);

        Assert.Equal(ShipmentStatus.Returned, returned.Status);
    }

    [Theory]
    [InlineData(ShipmentStatus.Delivered)]  // chưa lấy hàng
    [InlineData(ShipmentStatus.Returned)]
    [InlineData(ShipmentStatus.Failed)]
    public async Task Rejects_out_of_order_transition(ShipmentStatus target)
    {
        using var sqlite = new SqliteDb();
        var service = Create(sqlite);
        var code = (await service.CreateShipmentAsync(1, 30_000, 0)).TrackingCode;

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.UpdateStatusAsync(code, target));
    }

    [Fact]
    public async Task Duplicate_webhook_is_ignored_and_unknown_code_rejected()
    {
        using var sqlite = new SqliteDb();
        var service = Create(sqlite);
        var code = (await service.CreateShipmentAsync(1, 30_000, 0)).TrackingCode;

        await service.UpdateStatusAsync(code, ShipmentStatus.PickedUp);
        await service.UpdateStatusAsync(code, ShipmentStatus.PickedUp);

        Assert.Equal(2, await sqlite.Db.ShipmentEvents.CountAsync());
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.UpdateStatusAsync("BH000000XXXXXX", ShipmentStatus.PickedUp));
    }

    [Fact]
    public async Task Delivered_is_terminal()
    {
        using var sqlite = new SqliteDb();
        var service = Create(sqlite);
        var code = (await service.CreateShipmentAsync(1, 30_000, 0)).TrackingCode;
        await service.UpdateStatusAsync(code, ShipmentStatus.PickedUp);
        await service.UpdateStatusAsync(code, ShipmentStatus.Delivered);

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.UpdateStatusAsync(code, ShipmentStatus.Failed));
    }
}

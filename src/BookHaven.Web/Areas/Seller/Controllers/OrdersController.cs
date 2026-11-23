using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using BookHaven.Web.Data;
using BookHaven.Web.Models.Finance;
using BookHaven.Web.Models.Ordering;
using BookHaven.Web.Services.Finance;
using BookHaven.Web.Services.Finance.Orders;
using BookHaven.Web.Services.Ordering;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace BookHaven.Web.Areas.Seller.Controllers;

public class SellerOrderFilter
{
    public string? Q { get; set; }
    public OrderStatus? Status { get; set; }
    public PaymentMethod? Method { get; set; }
    public int Page { get; set; } = 1;
}

public sealed record SellerOrderRow(
    int Id,
    string Code,
    string RecipientName,
    PaymentMethod Method,
    bool IsEbookOnly,
    long ItemsTotal,
    long Total,
    long SellerIncome,
    OrderStatus Status,
    DateTime CreatedAt,
    DateTime? PaidAt,
    string? TrackingCode,
    ShipmentStatus? ShipmentStatus);

public class SellerOrdersIndexViewModel
{
    public required SellerOrderFilter Filter { get; init; }
    public required IReadOnlyList<SellerOrderRow> Rows { get; init; }
    public required int TotalCount { get; init; }
    public required int AwaitingConfirmationCount { get; init; }
    public required int ShippingCount { get; init; }
    public required TimeSpan ConfirmationTimeout { get; init; }
    public int PageCount => Math.Max(1, (TotalCount + OrdersController.PageSize - 1) / OrdersController.PageSize);
}

public class SellerOrderDetailsViewModel
{
    public required Order Order { get; init; }
    public required Shipment? Shipment { get; init; }
    public required SellerIncomeBreakdown Income { get; init; }
    public required string? BuyerEmail { get; init; }
    public required DateTime ConfirmationDeadlineUtc { get; init; }
    public required TimeSpan ConfirmationTimeout { get; init; }
    public bool CanConfirm => OrderStateMachine.CanTransition(Order.Status, OrderStatus.Shipping, OrderActor.Seller) && !Order.IsEbookOnly;
    public bool CanMarkDelivered => OrderStateMachine.CanTransition(Order.Status, OrderStatus.Delivered, OrderActor.Seller);
    public bool CanCancel => OrderStateMachine.CanTransition(Order.Status, OrderStatus.Cancelled, OrderActor.Seller);
}

/// <summary>SEL-04: Xử lý đơn hàng của shop phía Seller.</summary>
[Area("Seller"), Authorize(Roles = "Seller")]
public class OrdersController(
    ApplicationDbContext db,
    ISellerOrderProcessingService processing,
    IShipmentService shipments,
    IOptions<OrderingOptions> orderingOptions) : Controller
{
    public const int PageSize = 20;

    private string CurrentSellerId => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";

    public async Task<IActionResult> Index([FromQuery] SellerOrderFilter filter, CancellationToken ct)
    {
        var sellerId = CurrentSellerId;
        filter.Page = Math.Max(1, filter.Page);

        var baseQuery = db.Orders.AsNoTracking().Where(o => o.SellerId == sellerId);
        var awaitingCount = await baseQuery.CountAsync(o => o.Status == OrderStatus.AwaitingConfirmation, ct);
        var shippingCount = await baseQuery.CountAsync(o => o.Status == OrderStatus.Shipping, ct);

        var query = baseQuery;
        if (!string.IsNullOrWhiteSpace(filter.Q))
        {
            var q = filter.Q.Trim();
            var qUpper = q.ToUpperInvariant();
            query = query.Where(o => o.Code.Contains(qUpper) || o.Group.RecipientName.Contains(q));
        }
        if (filter.Status is OrderStatus status)
            query = query.Where(o => o.Status == status);
        if (filter.Method is PaymentMethod method)
            query = query.Where(o => o.Group.PaymentMethod == method);

        var total = await query.CountAsync(ct);
        var pageOrders = await query
            .OrderByDescending(o => o.Status == OrderStatus.AwaitingConfirmation)
            .ThenByDescending(o => o.CreatedAt)
            .ThenByDescending(o => o.Id)
            .Skip((filter.Page - 1) * PageSize)
            .Take(PageSize)
            .Select(o => new
            {
                o.Id,
                o.Code,
                o.Group.RecipientName,
                o.Group.PaymentMethod,
                o.IsEbookOnly,
                o.ItemsTotal,
                o.Total,
                o.SellerIncome,
                o.Status,
                o.CreatedAt,
                o.PaidAt
            })
            .ToListAsync(ct);

        var orderIds = pageOrders.Select(o => o.Id).ToList();
        var shipmentMap = await db.Shipments.AsNoTracking()
            .Where(s => orderIds.Contains(s.OrderId))
            .ToDictionaryAsync(s => s.OrderId, ct);

        var rows = pageOrders.Select(o =>
        {
            shipmentMap.TryGetValue(o.Id, out var shipment);
            return new SellerOrderRow(
                o.Id,
                o.Code,
                o.RecipientName,
                o.PaymentMethod,
                o.IsEbookOnly,
                o.ItemsTotal,
                o.Total,
                o.SellerIncome,
                o.Status,
                o.CreatedAt,
                o.PaidAt,
                shipment?.TrackingCode,
                shipment?.Status);
        }).ToList();

        return View(new SellerOrdersIndexViewModel
        {
            Filter = filter,
            Rows = rows,
            TotalCount = total,
            AwaitingConfirmationCount = awaitingCount,
            ShippingCount = shippingCount,
            ConfirmationTimeout = orderingOptions.Value.ConfirmationTimeout
        });
    }

    public async Task<IActionResult> Details(int id, CancellationToken ct)
    {
        var sellerId = CurrentSellerId;
        var order = await db.Orders.AsNoTracking()
            .Include(o => o.Group)
            .Include(o => o.Items)
            .Include(o => o.Events.OrderBy(e => e.Id))
            .SingleOrDefaultAsync(o => o.Id == id && o.SellerId == sellerId, ct);

        if (order is null) return NotFound();

        var shipment = await shipments.GetByOrderIdAsync(order.Id, ct);
        var buyerEmail = await db.Users.AsNoTracking()
            .Where(u => u.Id == order.Group.BuyerId)
            .Select(u => u.Email)
            .FirstOrDefaultAsync(ct);

        var timeout = orderingOptions.Value.ConfirmationTimeout;
        var confirmBase = order.PaidAt ?? order.CreatedAt;

        return View(new SellerOrderDetailsViewModel
        {
            Order = order,
            Shipment = shipment,
            Income = SellerIncomeCalculator.Calculate(order),
            BuyerEmail = buyerEmail,
            ConfirmationDeadlineUtc = confirmBase + timeout,
            ConfirmationTimeout = timeout
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Confirm(int id, int version, string? note, CancellationToken ct)
    {
        try
        {
            var result = await processing.ConfirmOrderAsync(id, CurrentSellerId, version, note, ct);
            TempData["Success"] = $"Đã xác nhận đơn {result.Order.Code} và sinh mã vận đơn {result.Shipment?.TrackingCode}.";
        }
        catch (Exception ex) when (ex is ValidationException or InvalidOrderTransitionException)
        {
            TempData["Error"] = ex.Message;
        }
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> MarkDelivered(int id, int version, string? note, CancellationToken ct)
    {
        try
        {
            var result = await processing.MarkDeliveredAsync(id, CurrentSellerId, version, note, ct);
            var codNote = result.Order.Group.PaymentMethod == PaymentMethod.Cod
                ? " (đã ghi nhận thu tiền COD)"
                : "";
            TempData["Success"] = $"Đã cập nhật đơn {result.Order.Code} sang \"Đã giao\"{codNote}.";
        }
        catch (Exception ex) when (ex is ValidationException or InvalidOrderTransitionException)
        {
            TempData["Error"] = ex.Message;
        }
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Cancel(int id, int version, string reason, CancellationToken ct)
    {
        try
        {
            var order = await processing.CancelOrderAsync(id, CurrentSellerId, reason, version, ct);
            TempData["Success"] = $"Đã hủy đơn {order.Code} và hoàn trả tồn kho sách giấy.";
        }
        catch (Exception ex) when (ex is ValidationException or InvalidOrderTransitionException)
        {
            TempData["Error"] = ex.Message;
        }
        return RedirectToAction(nameof(Details), new { id });
    }
}

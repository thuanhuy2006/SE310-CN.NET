using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using BookHaven.Web.Data;
using BookHaven.Web.Models.Finance;
using BookHaven.Web.Models.Ordering;
using BookHaven.Web.Services;
using BookHaven.Web.Services.Finance;
using BookHaven.Web.Services.Finance.Returns;
using BookHaven.Web.Services.Ordering;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace BookHaven.Web.Areas.Admin.Controllers;

public class AdminOrderFilter
{
    public string? Q { get; set; }
    public OrderStatus? Status { get; set; }
    public PaymentMethod? Method { get; set; }
    [DataType(DataType.Date)] public DateOnly? From { get; set; }
    [DataType(DataType.Date)] public DateOnly? To { get; set; }
    public int Page { get; set; } = 1;
}

public record AdminOrderRow(int Id, string Code, string GroupCode, string? BuyerEmail, string? SellerEmail, OrderStatus Status,
    PaymentMethod Method, long Total, DateTime CreatedAt, RefundStatus RefundStatus);

public class AdminOrdersViewModel
{
    public required AdminOrderFilter Filter { get; init; }
    public required IReadOnlyList<AdminOrderRow> Rows { get; init; }
    public required int TotalCount { get; init; }
    public required OrderStatistics Statistics { get; init; }
    public int PageCount => Math.Max(1, (TotalCount + OrdersController.PageSize - 1) / OrdersController.PageSize);
}

public class AdminOrderDetailsViewModel
{
    public required Order Order { get; init; }
    public required string? BuyerEmail { get; init; }
    public required string? SellerEmail { get; init; }
    public required IReadOnlyList<Payment> Payments { get; init; }
    public required IReadOnlyList<Order> Siblings { get; init; }
    /// <summary>Yêu cầu đổi trả của đơn (nếu có) và Admin đã được phân xử chưa.</summary>
    public ReturnRequest? ReturnRequest { get; init; }
    public bool CanOpenDispute { get; init; }
    /// <summary>Đơn "Trả hàng" chỉ xử lý ở trang Tranh chấp, nơi ghi kết quả phân xử, ví và hoàn tiền cùng lúc.</summary>
    public IReadOnlyList<OrderStatus> Actions => OrdersController.AllowedActions(Order.Status);
}

/// <summary>ADM-04 Quản lý đơn toàn sàn.</summary>
public class OrdersController(ApplicationDbContext db, OrderService orders, IOrderStatisticsService statistics, IShipmentService shipments,
    IOptions<OrderingOptions> ordering, TimeProvider clock) : AdminBaseController
{
    internal static IReadOnlyList<OrderStatus> AllowedActions(OrderStatus from) =>
        from == OrderStatus.ReturnRequested ? [] : OrderStateMachine.NextStates(from, OrderActor.Admin);

    public const int PageSize = 20;
    private static readonly TimeSpan VietnamOffset = TimeSpan.FromHours(7);

    public async Task<IActionResult> Index([FromQuery] AdminOrderFilter filter, CancellationToken ct)
    {
        filter.Page = Paging.Clamp(filter.Page);
        filter.From = InRange(filter.From);
        filter.To = InRange(filter.To);
        var query = db.Orders.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(filter.Q))
        {
            var q = filter.Q.Trim();
            var qUpper = q.ToUpperInvariant();
            query = query.Where(o => o.Code.Contains(qUpper)
                || db.Users.Any(u => (u.Id == o.Group.BuyerId || u.Id == o.SellerId) && u.NormalizedEmail!.Contains(qUpper)));
        }
        if (filter.Status is OrderStatus status) query = query.Where(o => o.Status == status);
        if (filter.Method is PaymentMethod method) query = query.Where(o => o.Group.PaymentMethod == method);
        DateTime? fromUtc = filter.From?.ToDateTime(TimeOnly.MinValue) - VietnamOffset;
        DateTime? toUtc = filter.To?.AddDays(1).ToDateTime(TimeOnly.MinValue) - VietnamOffset;
        if (fromUtc is DateTime from) query = query.Where(o => o.CreatedAt >= from);
        if (toUtc is DateTime to) query = query.Where(o => o.CreatedAt < to);

        var total = await query.CountAsync(ct);
        var rows = await query.OrderByDescending(o => o.CreatedAt).ThenByDescending(o => o.Id)
            .Skip((filter.Page - 1) * PageSize).Take(PageSize)
            .Select(o => new AdminOrderRow(o.Id, o.Code, o.Group.Code,
                db.Users.Where(u => u.Id == o.Group.BuyerId).Select(u => u.Email).FirstOrDefault(),
                db.Users.Where(u => u.Id == o.SellerId).Select(u => u.Email).FirstOrDefault(),
                o.Status, o.Group.PaymentMethod, o.Total, o.CreatedAt, o.RefundStatus))
            .ToListAsync(ct);
        return View(new AdminOrdersViewModel
        {
            Filter = filter, Rows = rows, TotalCount = total,
            Statistics = await statistics.GetAsync(fromUtc, toUtc, ct)
        });
    }

    /// <summary>Ngày ngoài khoảng dùng được (gõ tay trên URL) thì bỏ lọc, tránh tràn khi đổi múi giờ.</summary>
    private static DateOnly? InRange(DateOnly? date) => date is { Year: >= 2000 and <= 2100 } ? date : null;

    public async Task<IActionResult> Details(int id, CancellationToken ct)
    {
        var order = await db.Orders.AsNoTracking()
            .Include(x => x.Group).Include(x => x.Items).Include(x => x.Events.OrderBy(e => e.Id))
            .SingleOrDefaultAsync(x => x.Id == id, ct);
        if (order is null) return NotFound();
        var emails = await db.Users.Where(u => u.Id == order.Group.BuyerId || u.Id == order.SellerId)
            .ToDictionaryAsync(u => u.Id, u => u.Email, ct);
        var returnRequest = await db.ReturnRequests.AsNoTracking().SingleOrDefaultAsync(x => x.OrderId == id, ct);
        return View(new AdminOrderDetailsViewModel
        {
            Order = order,
            ReturnRequest = returnRequest,
            CanOpenDispute = returnRequest is not null && (returnRequest.AdminDecision is not null
                || ReturnService.AwaitsAdmin(returnRequest, clock.GetUtcNow().UtcDateTime - ordering.Value.ReturnResponseTimeout)),
            BuyerEmail = emails.GetValueOrDefault(order.Group.BuyerId),
            SellerEmail = emails.GetValueOrDefault(order.SellerId),
            Payments = await db.Payments.AsNoTracking().Where(x => x.OrderGroupId == order.OrderGroupId).OrderBy(x => x.Id).ToListAsync(ct),
            Siblings = await db.Orders.AsNoTracking().Where(x => x.OrderGroupId == order.OrderGroupId && x.Id != id).OrderBy(x => x.Id).ToListAsync(ct)
        });
    }

    /// <summary>ADM-04: Admin cập nhật vận chuyển. Đơn "Trả hàng" phải phân xử ở trang Tranh chấp.</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Transition(int id, int version, OrderStatus to, string? note, CancellationToken ct)
    {
        try
        {
            var adminId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            var current = await db.Orders.AsNoTracking().Where(o => o.Id == id).Select(o => (OrderStatus?)o.Status).SingleOrDefaultAsync(ct);
            if (current == OrderStatus.ReturnRequested)
                throw new ValidationException("Đơn đang có yêu cầu trả hàng. Hãy phân xử ở trang Tranh chấp.");
            note = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
            await orders.TransitionAsync(id, to, OrderActor.Admin, adminId, note, version, ct);
            if (to == OrderStatus.Delivered && await db.Shipments.AnyAsync(s => s.OrderId == id, ct))
                await shipments.UpdateStatusAsync(id, ShipmentStatus.Delivered, OrderActor.Admin, adminId, note, ct);
            TempData["Success"] = $"Đã chuyển đơn sang \"{OrderStateMachine.Label(to)}\".";
        }
        catch (Exception ex) when (ex is ValidationException or InvalidOrderTransitionException) { TempData["Error"] = ex.Message; }
        return RedirectToAction(nameof(Details), new { id });
    }
}

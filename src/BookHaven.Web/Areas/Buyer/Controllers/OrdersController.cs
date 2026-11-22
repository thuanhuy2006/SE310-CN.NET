using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using BookHaven.Web.Data;
using BookHaven.Web.Models.Ordering;
using BookHaven.Web.Services.Ordering;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BookHaven.Web.Areas.Buyer.Controllers;

public class BuyerOrdersViewModel
{
    public required IReadOnlyList<OrderGroup> Groups { get; init; }
    public required IReadOnlyDictionary<string, string> SellerNames { get; init; }
    public OrderStatus? Status { get; init; }
    public int? HighlightGroupId { get; init; }
    public int Page { get; init; }
    public bool HasNextPage { get; init; }
}

public class BuyerOrderDetailsViewModel
{
    public required Order Order { get; init; }
    public required string SellerName { get; init; }
    public required IReadOnlyList<Payment> Payments { get; init; }
}

/// <summary>BUY-10 Quản lý đơn phía người mua.</summary>
[Area("Buyer"), Authorize]
public class OrdersController(ApplicationDbContext db, OrderService orders) : Controller
{
    private const int PageSize = 10;
    private string BuyerId => User.FindFirstValue(ClaimTypes.NameIdentifier)!;

    public async Task<IActionResult> Index(OrderStatus? status, int? group, int page = 1, CancellationToken ct = default)
    {
        page = Math.Max(1, page);
        var query = db.OrderGroups.AsNoTracking().Where(x => x.BuyerId == BuyerId);
        if (status is OrderStatus s) query = query.Where(x => x.Orders.Any(o => o.Status == s));
        var groups = await query.OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id)
            .Skip((page - 1) * PageSize).Take(PageSize + 1)
            .Include(x => x.Orders).ThenInclude(x => x.Items)
            .Include(x => x.Payments)
            .AsSplitQuery()
            .ToListAsync(ct);
        var hasNext = groups.Count > PageSize;
        if (hasNext) groups.RemoveAt(PageSize);
        var sellerIds = groups.SelectMany(g => g.Orders).Select(o => o.SellerId).Distinct().ToList();
        var sellers = await db.Users.Where(u => sellerIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.UserName ?? "Người bán", ct);
        return View(new BuyerOrdersViewModel { Groups = groups, SellerNames = sellers, Status = status, HighlightGroupId = group, Page = page, HasNextPage = hasNext });
    }

    public async Task<IActionResult> Details(int id, CancellationToken ct)
    {
        var order = await db.Orders.AsNoTracking()
            .Include(x => x.Group).Include(x => x.Items).Include(x => x.Events.OrderBy(e => e.Id))
            .SingleOrDefaultAsync(x => x.Id == id && x.Group.BuyerId == BuyerId, ct);
        if (order is null) return NotFound();
        var paymentList = await db.Payments.AsNoTracking().Where(x => x.OrderGroupId == order.OrderGroupId).OrderBy(x => x.Id).ToListAsync(ct);
        var seller = await db.Users.Where(u => u.Id == order.SellerId).Select(u => u.UserName).SingleOrDefaultAsync(ct);
        return View(new BuyerOrderDetailsViewModel
        {
            Order = order,
            SellerName = seller ?? "Người bán",
            Payments = paymentList
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Cancel(int id, int version, string? reason, CancellationToken ct)
    {
        try
        {
            await orders.CancelAsync(id, OrderActor.Buyer, BuyerId, reason, version, ct);
            TempData["Success"] = "Đã hủy đơn hàng.";
        }
        catch (Exception ex) when (ex is ValidationException or InvalidOrderTransitionException)
        {
            TempData["Error"] = ex is InvalidOrderTransitionException ? "Chỉ hủy được khi đơn còn \"Chờ xác nhận\" (BR-01)." : ex.Message;
        }
        return RedirectToAction(nameof(Details), new { id });
    }
}

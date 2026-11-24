using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using BookHaven.Web.Data;
using BookHaven.Web.Models.Finance;
using BookHaven.Web.Models.Ordering;
using BookHaven.Web.Services.Finance.Returns;
using BookHaven.Web.Services.Ordering;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace BookHaven.Web.Areas.Buyer.Controllers;

public class BuyerReturnsIndexViewModel
{
    public required IReadOnlyList<ReturnRequest> Requests { get; init; }
    public required IReadOnlyList<Order> EligibleOrders { get; init; }
    public required IReadOnlyDictionary<string, string> SellerNames { get; init; }
    public required TimeSpan ReturnWindow { get; init; }
}

public class BuyerCreateReturnViewModel
{
    public required Order Order { get; init; }
    public required string SellerName { get; init; }
    public required DateTime Deadline { get; init; }
    public required IReadOnlyList<ReturnReasonCategory> AllowedCategories { get; init; }
    public ReturnReasonCategory ReasonCategory { get; set; }
    [Required(ErrorMessage = "Vui lòng nhập mô tả chi tiết lý do.")]
    [StringLength(1000, ErrorMessage = "Lý do tối đa 1000 ký tự.")]
    public string Reason { get; set; } = "";
}

public class BuyerReturnDetailsViewModel
{
    public required ReturnRequest Request { get; init; }
    public required string SellerName { get; init; }
    public required IReadOnlyList<string> EvidenceFiles { get; init; }
}

/// <summary>BUY-11: Người mua gửi và theo dõi yêu cầu đổi trả / khiếu nại ebook.</summary>
[Area("Buyer"), Authorize]
public class ReturnsController(
    ApplicationDbContext db,
    IReturnService returns,
    IReturnEvidenceStore evidenceStore,
    IOptions<OrderingOptions> orderingOptions,
    TimeProvider clock) : Controller
{
    private string CurrentUserId => User.FindFirstValue(ClaimTypes.NameIdentifier)!;

    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var userId = CurrentUserId;
        var now = clock.GetUtcNow().UtcDateTime;
        var window = orderingOptions.Value.ReturnWindow;
        var minDeliveredAt = now - window;

        var requests = await db.ReturnRequests.AsNoTracking()
            .Where(x => x.BuyerId == userId)
            .Include(x => x.Order).ThenInclude(o => o.Items)
            .OrderByDescending(x => x.CreatedAt)
            .ToListAsync(ct);

        var requestedOrderIds = requests.Select(x => x.OrderId).ToHashSet();

        var eligibleOrders = await db.Orders.AsNoTracking()
            .Include(x => x.Group)
            .Include(x => x.Items)
            .Where(x => x.Group.BuyerId == userId
                        && x.Status == OrderStatus.Delivered
                        && x.DeliveredAt != null
                        && x.DeliveredAt >= minDeliveredAt
                        && !requestedOrderIds.Contains(x.Id))
            .OrderByDescending(x => x.DeliveredAt)
            .ToListAsync(ct);

        var sellerIds = requests.Select(r => r.SellerId)
            .Concat(eligibleOrders.Select(o => o.SellerId))
            .Distinct()
            .ToList();

        var sellerNames = await db.Users.AsNoTracking()
            .Where(u => sellerIds.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, u => u.UserName ?? "Người bán", ct);

        return View(new BuyerReturnsIndexViewModel
        {
            Requests = requests,
            EligibleOrders = eligibleOrders,
            SellerNames = sellerNames,
            ReturnWindow = window
        });
    }

    [HttpGet]
    public async Task<IActionResult> Create(int orderId, CancellationToken ct)
    {
        var userId = CurrentUserId;
        var order = await db.Orders.AsNoTracking()
            .Include(x => x.Group)
            .Include(x => x.Items)
            .SingleOrDefaultAsync(x => x.Id == orderId && x.Group.BuyerId == userId, ct);

        if (order is null) return NotFound();

        if (order.Status != OrderStatus.Delivered || order.DeliveredAt is not DateTime deliveredAt)
        {
            TempData["Error"] = "Chỉ có thể gửi yêu cầu đổi trả cho đơn hàng ở trạng thái \"Đã giao\".";
            return RedirectToAction(nameof(Index));
        }

        var existingId = await db.ReturnRequests.AsNoTracking()
            .Where(x => x.OrderId == orderId)
            .Select(x => (int?)x.Id)
            .SingleOrDefaultAsync(ct);
        if (existingId is int reqId)
        {
            TempData["Error"] = "Đơn hàng này đã có yêu cầu đổi trả.";
            return RedirectToAction(nameof(Details), new { id = reqId });
        }

        var deadline = deliveredAt + orderingOptions.Value.ReturnWindow;
        if (clock.GetUtcNow().UtcDateTime > deadline)
        {
            TempData["Error"] = "Đơn hàng đã quá thời hạn yêu cầu đổi trả theo quy định (BR-06).";
            return RedirectToAction(nameof(Index));
        }

        var sellerName = await db.Users.AsNoTracking()
            .Where(u => u.Id == order.SellerId)
            .Select(u => u.UserName)
            .SingleOrDefaultAsync(ct) ?? "Người bán";

        var allowed = ReturnFormat.AllowedCategories(order.IsEbookOnly);
        return View(new BuyerCreateReturnViewModel
        {
            Order = order,
            SellerName = sellerName,
            Deadline = deadline,
            AllowedCategories = allowed,
            ReasonCategory = allowed[0]
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(int orderId, ReturnReasonCategory reasonCategory, string reason,
        List<IFormFile>? evidenceFiles, CancellationToken ct)
    {
        var uploads = (evidenceFiles ?? [])
            .Select(f => new EvidenceUpload(f.FileName, f.ContentType, f.Length, f.OpenReadStream))
            .ToList();

        try
        {
            var created = await returns.CreateRequestAsync(orderId, CurrentUserId, reasonCategory, reason, uploads, ct);
            TempData["Success"] = created.IsEbookComplaint
                ? "Đã gửi khiếu nại ebook thành công. Người bán sẽ phản hồi trong thời gian sớm nhất."
                : "Đã gửi yêu cầu đổi trả thành công. Người bán sẽ phản hồi trong thời gian sớm nhất.";
            return RedirectToAction(nameof(Details), new { id = created.Id });
        }
        catch (Exception ex) when (ex is ValidationException or InvalidOrderTransitionException)
        {
            TempData["Error"] = ex.Message;
            return RedirectToAction(nameof(Create), new { orderId });
        }
    }

    [HttpGet]
    public async Task<IActionResult> Details(int id, CancellationToken ct)
    {
        var userId = CurrentUserId;
        var request = await db.ReturnRequests.AsNoTracking()
            .Include(x => x.Order).ThenInclude(o => o.Items)
            .Include(x => x.Order).ThenInclude(o => o.Group)
            .SingleOrDefaultAsync(x => x.Id == id && x.BuyerId == userId, ct);

        if (request is null) return NotFound();

        var sellerName = await db.Users.AsNoTracking()
            .Where(u => u.Id == request.SellerId)
            .Select(u => u.UserName)
            .SingleOrDefaultAsync(ct) ?? "Người bán";

        return View(new BuyerReturnDetailsViewModel
        {
            Request = request,
            SellerName = sellerName,
            EvidenceFiles = ReturnFormat.ParseEvidencePaths(request.EvidenceImagePaths)
        });
    }

    /// <summary>
    /// Trả ảnh bằng chứng an toàn: chỉ người mua của đơn, seller của đơn, hoặc Admin mới được xem.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> Evidence(int id, string file, CancellationToken ct)
    {
        var request = await db.ReturnRequests.AsNoTracking()
            .SingleOrDefaultAsync(x => x.Id == id, ct);

        if (request is null) return NotFound();

        if (!returns.CanViewEvidence(request, CurrentUserId, User.IsInRole("Admin")))
            return Forbid();

        var paths = ReturnFormat.ParseEvidencePaths(request.EvidenceImagePaths);
        if (!paths.Contains(file, StringComparer.Ordinal))
            return NotFound();

        var opened = evidenceStore.OpenRead(file);
        if (opened is null) return NotFound();

        Response.Headers["X-Content-Type-Options"] = "nosniff";
        return File(opened.Value.Stream, opened.Value.ContentType);
    }
}

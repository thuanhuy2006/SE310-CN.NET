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

namespace BookHaven.Web.Areas.Seller.Controllers;

public class SellerReturnsIndexViewModel
{
    public required IReadOnlyList<ReturnRequest> Requests { get; init; }
    public required IReadOnlyDictionary<string, string> BuyerNames { get; init; }
    public ReturnRequestStatus? Status { get; init; }
}

public class SellerReturnDetailsViewModel
{
    public required ReturnRequest Request { get; init; }
    public required string BuyerName { get; init; }
    public required IReadOnlyList<string> EvidenceFiles { get; init; }
}

/// <summary>SEL-05: Người bán xem và đồng ý / từ chối yêu cầu đổi trả thuộc shop mình.</summary>
[Area("Seller"), Authorize(Roles = "Seller")]
public class ReturnsController(ApplicationDbContext db, IReturnService returns) : Controller
{
    private string SellerId => User.FindFirstValue(ClaimTypes.NameIdentifier)!;

    public async Task<IActionResult> Index(ReturnRequestStatus? status, CancellationToken ct)
    {
        var sellerId = SellerId;
        var query = db.ReturnRequests.AsNoTracking()
            .Where(x => x.SellerId == sellerId);

        if (status is ReturnRequestStatus s)
            query = query.Where(x => x.Status == s);

        var requests = await query
            .Include(x => x.Order).ThenInclude(o => o.Items)
            .OrderByDescending(x => x.CreatedAt)
            .ToListAsync(ct);

        var buyerIds = requests.Select(r => r.BuyerId).Distinct().ToList();
        var buyerNames = await db.Users.AsNoTracking()
            .Where(u => buyerIds.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, u => u.UserName ?? "Người mua", ct);

        return View(new SellerReturnsIndexViewModel
        {
            Requests = requests,
            BuyerNames = buyerNames,
            Status = status
        });
    }

    public async Task<IActionResult> Details(int id, CancellationToken ct)
    {
        var sellerId = SellerId;
        var request = await db.ReturnRequests.AsNoTracking()
            .Include(x => x.Order).ThenInclude(o => o.Items)
            .Include(x => x.Order).ThenInclude(o => o.Group)
            .SingleOrDefaultAsync(x => x.Id == id && x.SellerId == sellerId, ct);

        if (request is null) return NotFound();

        var buyerName = await db.Users.AsNoTracking()
            .Where(u => u.Id == request.BuyerId)
            .Select(u => u.UserName)
            .SingleOrDefaultAsync(ct) ?? "Người mua";

        return View(new SellerReturnDetailsViewModel
        {
            Request = request,
            BuyerName = buyerName,
            EvidenceFiles = ReturnFormat.ParseEvidencePaths(request.EvidenceImagePaths)
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Approve(int id, int version, string? note, CancellationToken ct)
    {
        try
        {
            await returns.SellerApproveAsync(id, SellerId, note, version, ct);
            TempData["Success"] = "Đã đồng ý đổi trả và ghi nhận hoàn tiền cho người mua.";
        }
        catch (Exception ex) when (ex is ValidationException or InvalidOrderTransitionException)
        {
            TempData["Error"] = ex.Message;
        }
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Reject(int id, int version, string reason, CancellationToken ct)
    {
        try
        {
            await returns.SellerRejectAsync(id, SellerId, reason, version, ct);
            TempData["Success"] = "Đã từ chối yêu cầu đổi trả. Yêu cầu đã được chuyển sang Admin phân xử.";
        }
        catch (Exception ex) when (ex is ValidationException or InvalidOrderTransitionException)
        {
            TempData["Error"] = ex.Message;
        }
        return RedirectToAction(nameof(Details), new { id });
    }
}

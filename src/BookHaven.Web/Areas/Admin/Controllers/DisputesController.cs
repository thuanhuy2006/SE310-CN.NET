using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using BookHaven.Web.Data;
using BookHaven.Web.Models.Finance;
using BookHaven.Web.Services.Finance.Returns;
using BookHaven.Web.Services.Ordering;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace BookHaven.Web.Areas.Admin.Controllers;

public enum DisputeListFilter
{
    All,
    Pending,
    BuyerWins,
    SellerWins
}

public class AdminDisputesIndexViewModel
{
    public required IReadOnlyList<ReturnRequest> Requests { get; init; }
    public required IReadOnlyDictionary<string, string> UserNames { get; init; }
    public DisputeListFilter Filter { get; init; }
    public int PendingCount { get; init; }
    public DateTime OverdueBefore { get; init; }
    public bool AwaitsAdmin(ReturnRequest request) => ReturnService.AwaitsAdmin(request, OverdueBefore);
}

public class AdminDisputeDetailsViewModel
{
    public required ReturnRequest Request { get; init; }
    public required string BuyerName { get; init; }
    public required string SellerName { get; init; }
    public required IReadOnlyList<string> EvidenceFiles { get; init; }
    public required bool AwaitsAdmin { get; init; }
}

/// <summary>ADM-05: Admin xem bằng chứng hai phía và phân xử tranh chấp đổi trả / khiếu nại ebook.</summary>
public class DisputesController(ApplicationDbContext db, IReturnService returns, IOptions<OrderingOptions> ordering, TimeProvider clock) : AdminBaseController
{
    /// <summary>Yêu cầu gửi trước mốc này mà người bán chưa phản hồi thì Admin được phân xử.</summary>
    private DateTime OverdueBefore => clock.GetUtcNow().UtcDateTime - ordering.Value.ReturnResponseTimeout;
    private string AdminId => User.FindFirstValue(ClaimTypes.NameIdentifier)!;

    public async Task<IActionResult> Index(DisputeListFilter filter = DisputeListFilter.All, CancellationToken ct = default)
    {
        var overdue = OverdueBefore;
        var requestQuery = db.ReturnRequests.AsNoTracking();
        var pendingQuery = requestQuery.Where(x => x.Status == ReturnRequestStatus.SellerRejected
            || (x.Status == ReturnRequestStatus.PendingSeller && x.CreatedAt <= overdue));

        var pendingCount = await pendingQuery.CountAsync(ct);

        var query = filter switch
        {
            DisputeListFilter.Pending => pendingQuery,
            DisputeListFilter.BuyerWins => requestQuery.Where(x => x.AdminDecision == DisputeDecision.BuyerWins),
            DisputeListFilter.SellerWins => requestQuery.Where(x => x.AdminDecision == DisputeDecision.SellerWins),
            _ => requestQuery.Where(x => x.AdminDecision != null || x.Status == ReturnRequestStatus.SellerRejected
                || (x.Status == ReturnRequestStatus.PendingSeller && x.CreatedAt <= overdue))
        };

        var requests = await query
            .Include(x => x.Order)
            .OrderBy(x => x.AdminDecision == null ? 0 : 1)
            .ThenByDescending(x => x.UpdatedAt)
            .ToListAsync(ct);

        var userIds = requests.SelectMany(r => new[] { r.BuyerId, r.SellerId }).Distinct().ToList();
        var userNames = await db.Users.AsNoTracking()
            .Where(u => userIds.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, u => u.UserName ?? u.Email ?? u.Id, ct);

        return View(new AdminDisputesIndexViewModel
        {
            Requests = requests,
            UserNames = userNames,
            Filter = filter,
            PendingCount = pendingCount,
            OverdueBefore = overdue
        });
    }

    public async Task<IActionResult> Details(int id, CancellationToken ct)
    {
        var request = await db.ReturnRequests.AsNoTracking()
            .Include(x => x.Order).ThenInclude(o => o.Items)
            .SingleOrDefaultAsync(x => x.Id == id, ct);

        // Chỉ tranh chấp: seller đã từ chối, quá hạn phản hồi, hoặc Admin đã phân xử. Hoàn tiền do seller tự duyệt không vào đây.
        if (request is null) return NotFound();
        var awaitsAdmin = ReturnService.AwaitsAdmin(request, OverdueBefore);
        if (!awaitsAdmin && request.AdminDecision is null) return NotFound();

        var names = await db.Users.AsNoTracking()
            .Where(u => u.Id == request.BuyerId || u.Id == request.SellerId)
            .ToDictionaryAsync(u => u.Id, u => u.UserName ?? u.Email ?? "Người dùng", ct);

        return View(new AdminDisputeDetailsViewModel
        {
            Request = request,
            BuyerName = names.GetValueOrDefault(request.BuyerId, "Người mua"),
            SellerName = names.GetValueOrDefault(request.SellerId, "Người bán"),
            AwaitsAdmin = awaitsAdmin,
            EvidenceFiles = ReturnFormat.ParseEvidencePaths(request.EvidenceImagePaths)
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Resolve(int id, int version, DisputeDecision decision, string note, CancellationToken ct)
    {
        try
        {
            var resolved = await returns.AdminResolveAsync(id, AdminId, decision, note, version, ct);
            TempData["Success"] = resolved.AdminDecision == DisputeDecision.BuyerWins
                ? "Đã phân xử người mua đúng: đơn chuyển Đã hoàn tiền."
                : "Đã phân xử người bán đúng: yêu cầu đóng và đơn chuyển Hoàn tất, ví seller đã được ghi có.";
        }
        catch (Exception ex) when (ex is ValidationException or InvalidOrderTransitionException)
        {
            TempData["Error"] = ex.Message;
        }
        return RedirectToAction(nameof(Details), new { id });
    }
}

using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using BookHaven.Web.Models.Finance;
using BookHaven.Web.Services.Finance.Wallet;
using BookHaven.Web.Services.Ordering;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BookHaven.Web.Areas.Admin.Controllers;

public sealed class AdminPayoutsViewModel
{
    public required AdminPayoutListResult Result { get; init; }
    public PayoutStatus? StatusFilter { get; init; }
}

/// <summary>ADM-07 Chi trả cho seller: xem danh sách yêu cầu rút tiền, duyệt (mô phỏng + trừ ví trong transaction) hoặc từ chối kèm lý do.</summary>
[Area("Admin"), Authorize(Roles = "Admin")]
public class PayoutsController(IAdminPayoutService payoutService, ILogger<PayoutsController> logger) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index(PayoutStatus? status, CancellationToken ct)
    {
        var result = await payoutService.ListAsync(status, ct);
        return View(new AdminPayoutsViewModel
        {
            Result = result,
            StatusFilter = status
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Approve(int id, PayoutStatus? status, CancellationToken ct)
    {
        var adminId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrEmpty(adminId)) return Challenge();

        try
        {
            var op = await payoutService.ApproveAsync(id, adminId, ct);
            logger.LogInformation("Admin {AdminId} approved payout #{PayoutId}; remaining balance {Balance}",
                adminId, id, op.Wallet.AvailableBalance);
            TempData["Success"] = $"Đã duyệt chi trả yêu cầu #{id} (Đã chi trả). Số dư khả dụng còn lại của seller: {OrderFormat.Vnd(op.Wallet.AvailableBalance)}.";
        }
        catch (ValidationException ex)
        {
            TempData["Error"] = ex.Message;
        }

        return RedirectToAction(nameof(Index), new { status });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Reject(int id, string? reason, PayoutStatus? status, CancellationToken ct)
    {
        var adminId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrEmpty(adminId)) return Challenge();

        try
        {
            await payoutService.RejectAsync(id, adminId, reason ?? string.Empty, ct);
            logger.LogInformation("Admin {AdminId} rejected payout #{PayoutId}", adminId, id);
            TempData["Success"] = $"Đã từ chối yêu cầu rút tiền #{id}.";
        }
        catch (ValidationException ex)
        {
            TempData["Error"] = ex.Message;
        }

        return RedirectToAction(nameof(Index), new { status });
    }
}

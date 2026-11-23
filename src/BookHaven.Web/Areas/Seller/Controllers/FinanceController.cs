using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using BookHaven.Web.Models.Ordering;
using BookHaven.Web.Services.Finance.Wallet;
using BookHaven.Web.Services.Ordering;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BookHaven.Web.Areas.Seller.Controllers;

public sealed class SellerFinanceViewModel
{
    public required SellerFinanceDashboard Dashboard { get; init; }
    public OrderStatus? StatusFilter { get; init; }
    public required PayoutRequestInput PayoutForm { get; init; }
}

/// <summary>SEL-06 Tài chính &amp; ví seller: số dư khả dụng, sao kê từng đơn, sổ cái, yêu cầu rút tiền.</summary>
[Area("Seller"), Authorize(Roles = "Seller")]
public class FinanceController(ISellerFinanceService financeService, ILogger<FinanceController> logger) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index(OrderStatus? status, CancellationToken ct)
    {
        var sellerId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrEmpty(sellerId)) return Challenge();

        var dashboard = await financeService.GetDashboardAsync(sellerId, status, ct);
        return View(new SellerFinanceViewModel
        {
            Dashboard = dashboard,
            StatusFilter = status,
            PayoutForm = new PayoutRequestInput()
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> RequestPayout([Bind(Prefix = "PayoutForm")] PayoutRequestInput form, OrderStatus? status, CancellationToken ct)
    {
        var sellerId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrEmpty(sellerId)) return Challenge();

        if (!ModelState.IsValid)
        {
            var dashboard = await financeService.GetDashboardAsync(sellerId, status, ct);
            return View(nameof(Index), new SellerFinanceViewModel
            {
                Dashboard = dashboard,
                StatusFilter = status,
                PayoutForm = form
            });
        }

        try
        {
            var payout = await financeService.RequestPayoutAsync(sellerId, form, ct);
            logger.LogInformation("Seller {SellerId} created payout request #{PayoutId} for {Amount}", sellerId, payout.Id, payout.Amount);
            TempData["Success"] = $"Đã gửi yêu cầu rút {OrderFormat.Vnd(payout.Amount)} (mã #{payout.Id}). Yêu cầu đang chờ Admin duyệt.";
            return RedirectToAction(nameof(Index), new { status });
        }
        catch (ValidationException ex)
        {
            ModelState.AddModelError(string.Empty, ex.Message);
            var dashboard = await financeService.GetDashboardAsync(sellerId, status, ct);
            return View(nameof(Index), new SellerFinanceViewModel
            {
                Dashboard = dashboard,
                StatusFilter = status,
                PayoutForm = form
            });
        }
    }
}

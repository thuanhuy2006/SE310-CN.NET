using BookHaven.Web.Services.Finance.Orders;
using BookHaven.Web.Services.Ordering;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace BookHaven.Web.Areas.Admin.Controllers;

public class AdminJobsViewModel
{
    public required OrderingOptions OrderingOptions { get; init; }
    public required OrderJobsOptions JobsOptions { get; init; }
    public required OrderAutomationPendingCounts Pending { get; init; }
    public required OrderAutomationRunSummary? LastRun { get; init; }
    public required DateTime ServerUtcNow { get; init; }
}

/// <summary>Trang quản trị chạy job tự hủy / tự hoàn tất đơn ngay khi demo (BR-02, BR-03, BR-08).</summary>
[Area("Admin"), Authorize(Roles = "Admin")]
public class JobsController(
    IOrderAutomationService automation,
    OrderAutomationStatusStore statusStore,
    IOptions<OrderingOptions> orderingOptions,
    IOptions<OrderJobsOptions> jobsOptions,
    TimeProvider clock) : Controller
{
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var pending = await automation.GetPendingCountsAsync(ct);
        return View(new AdminJobsViewModel
        {
            OrderingOptions = orderingOptions.Value,
            JobsOptions = jobsOptions.Value,
            Pending = pending,
            LastRun = statusStore.LastRun,
            ServerUtcNow = clock.GetUtcNow().UtcDateTime
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> RunAll(CancellationToken ct)
    {
        var summary = await automation.RunAllAsync("Thủ công (Admin)", ct);
        TempData["Success"] =
            $"Đã chạy tất cả job: hủy quá hạn thanh toán {summary.ExpiredPaymentsCancelled}, " +
            $"hủy quá hạn xác nhận {summary.UnconfirmedOrdersCancelled}, " +
            $"tự hoàn tất & ghi có ví {summary.DeliveredOrdersCompleted}" +
            (summary.ErrorCount > 0 ? $" (lỗi: {summary.ErrorCount})." : ".");
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> RunJob(string job, CancellationToken ct)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        switch (job)
        {
            case "payment":
            {
                var count = await automation.CancelExpiredPaymentsAsync(ct);
                statusStore.Record(new OrderAutomationRunSummary(now, "Thủ công (BR-03 thanh toán)", count, 0, 0, 0));
                TempData["Success"] = $"Đã chạy job BR-03 (quá hạn thanh toán): hủy {count} đơn.";
                break;
            }
            case "confirmation":
            {
                var count = await automation.CancelUnconfirmedOrdersAsync(ct);
                statusStore.Record(new OrderAutomationRunSummary(now, "Thủ công (BR-02 xác nhận)", 0, count, 0, 0));
                TempData["Success"] = $"Đã chạy job BR-02 (quá hạn xác nhận): hủy {count} đơn.";
                break;
            }
            case "completion":
            {
                var count = await automation.CompleteDeliveredOrdersAsync(ct);
                statusStore.Record(new OrderAutomationRunSummary(now, "Thủ công (BR-08 hoàn tất)", 0, 0, count, 0));
                TempData["Success"] = $"Đã chạy job BR-08 (tự hoàn tất): hoàn tất & ghi có ví {count} đơn.";
                break;
            }
            default:
                TempData["Error"] = "Loại job không hợp lệ.";
                break;
        }
        return RedirectToAction(nameof(Index));
    }
}

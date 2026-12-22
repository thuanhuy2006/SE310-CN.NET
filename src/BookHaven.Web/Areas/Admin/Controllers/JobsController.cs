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
public class JobsController(
    IOrderAutomationService automation,
    OrderAutomationStatusStore statusStore,
    IOptions<OrderingOptions> orderingOptions,
    IOptions<OrderJobsOptions> jobsOptions,
    TimeProvider clock) : AdminBaseController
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
            $"tự hoàn tất & ghi có ví {summary.DeliveredOrdersCompleted}, " +
            $"hoàn tiền {summary.RefundsProcessed}" +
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
                statusStore.Record(new OrderAutomationRunSummary(now, "Thủ công (quá hạn thanh toán)", count, 0, 0, 0));
                TempData["Success"] = $"Đã chạy job quá hạn thanh toán: hủy {count} đơn.";
                break;
            }
            case "confirmation":
            {
                var count = await automation.CancelUnconfirmedOrdersAsync(ct);
                statusStore.Record(new OrderAutomationRunSummary(now, "Thủ công (quá hạn xác nhận)", 0, count, 0, 0));
                TempData["Success"] = $"Đã chạy job quá hạn xác nhận: hủy {count} đơn.";
                break;
            }
            case "completion":
            {
                var count = await automation.CompleteDeliveredOrdersAsync(ct);
                statusStore.Record(new OrderAutomationRunSummary(now, "Thủ công (tự hoàn tất)", 0, 0, count, 0));
                TempData["Success"] = $"Đã chạy job tự hoàn tất: hoàn tất & ghi có ví {count} đơn.";
                break;
            }
            case "refund":
            {
                var count = await automation.ProcessPendingRefundsAsync(ct);
                statusStore.Record(new OrderAutomationRunSummary(now, "Thủ công (hoàn tiền)", 0, 0, 0, 0) { RefundsProcessed = count });
                TempData["Success"] = $"Đã chạy job hoàn tiền: ghi nhận {count} đơn.";
                break;
            }
            default:
                TempData["Error"] = "Loại job không hợp lệ.";
                break;
        }
        return RedirectToAction(nameof(Index));
    }
}

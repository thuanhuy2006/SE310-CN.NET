using System.ComponentModel.DataAnnotations;
using BookHaven.Web.Data;
using BookHaven.Web.Models.Finance;
using BookHaven.Web.Models.Ordering;
using BookHaven.Web.Services.Ordering;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace BookHaven.Web.Services.Finance.Orders;

public class OrderJobsOptions
{
    public const string Section = "OrderJobs";
    public bool Enabled { get; set; } = true;
    public TimeSpan PollInterval { get; set; } = TimeSpan.FromMinutes(1);
}

public sealed record OrderAutomationRunSummary(
    DateTime ExecutedAtUtc,
    string Trigger,
    int ExpiredPaymentsCancelled,
    int UnconfirmedOrdersCancelled,
    int DeliveredOrdersCompleted,
    int ErrorCount)
{
    public int TotalProcessed => ExpiredPaymentsCancelled + UnconfirmedOrdersCancelled + DeliveredOrdersCompleted;
}

public sealed record OrderAutomationPendingCounts(
    int ExpiredPayments,
    int UnconfirmedOrders,
    int ReadyToCompleteOrders);

/// <summary>Lưu kết quả chạy gần nhất để hiển thị trên màn hình /Admin/Jobs.</summary>
public class OrderAutomationStatusStore
{
    private readonly Lock _gate = new();
    private OrderAutomationRunSummary? _lastRun;

    public OrderAutomationRunSummary? LastRun
    {
        get { lock (_gate) return _lastRun; }
    }

    public void Record(OrderAutomationRunSummary summary)
    {
        lock (_gate) _lastRun = summary;
    }
}

/// <summary>
/// Các tác vụ tự động vòng đời đơn (BR-02, BR-03, BR-06, BR-08):
/// hủy quá hạn thanh toán 15p, hủy seller không xác nhận 48h, tự hoàn tất + ghi có ví seller.
/// </summary>
public interface IOrderAutomationService
{
    Task<int> CancelExpiredPaymentsAsync(CancellationToken ct = default);
    Task<int> CancelUnconfirmedOrdersAsync(CancellationToken ct = default);
    Task<int> CompleteDeliveredOrdersAsync(CancellationToken ct = default);
    Task<OrderAutomationRunSummary> RunAllAsync(string trigger = "Thủ công", CancellationToken ct = default);
    Task<OrderAutomationPendingCounts> GetPendingCountsAsync(CancellationToken ct = default);
}

public class OrderAutomationService(
    ApplicationDbContext db,
    OrderService orderService,
    IWalletService walletService,
    IOptions<OrderingOptions> orderingOptions,
    TimeProvider clock,
    OrderAutomationStatusStore statusStore,
    ILogger<OrderAutomationService> logger) : IOrderAutomationService
{
    private static readonly ReturnRequestStatus[] OpenReturnStatuses =
    [
        ReturnRequestStatus.PendingSeller,
        ReturnRequestStatus.SellerRejected
    ];

    public async Task<int> CancelExpiredPaymentsAsync(CancellationToken ct = default)
    {
        var timeout = orderingOptions.Value.PaymentTimeout;
        var cutoff = clock.GetUtcNow().UtcDateTime - timeout;

        var candidates = await db.Orders.AsNoTracking()
            .Where(o => o.Status == OrderStatus.AwaitingPayment && o.CreatedAt <= cutoff)
            .OrderBy(o => o.Id)
            .Select(o => new { o.Id, o.OrderGroupId, o.Version })
            .ToListAsync(ct);

        var cancelled = 0;
        var reason = $"Tự động hủy do quá hạn thanh toán ({FormatDuration(timeout)})";
        var affectedGroups = new HashSet<int>();

        foreach (var item in candidates)
        {
            try
            {
                await orderService.CancelAsync(item.Id, OrderActor.System, null, reason, item.Version, ct);
                cancelled++;
                affectedGroups.Add(item.OrderGroupId);
            }
            catch (Exception ex) when (ex is ValidationException or InvalidOrderTransitionException)
            {
                logger.LogDebug(ex, "Bỏ qua đơn {OrderId} khi tự hủy quá hạn thanh toán (đơn đã thay đổi trạng thái).", item.Id);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Lỗi tự hủy đơn quá hạn thanh toán {OrderId}.", item.Id);
            }
        }

        if (affectedGroups.Count > 0)
        {
            var now = clock.GetUtcNow().UtcDateTime;
            foreach (var groupId in affectedGroups)
            {
                var stillWaiting = await db.Orders.AnyAsync(
                    o => o.OrderGroupId == groupId && o.Status == OrderStatus.AwaitingPayment, ct);
                if (!stillWaiting)
                {
                    await db.Payments
                        .Where(p => p.OrderGroupId == groupId && p.Status == PaymentStatus.Pending)
                        .ExecuteUpdateAsync(s => s
                            .SetProperty(p => p.Status, PaymentStatus.Failed)
                            .SetProperty(p => p.ProcessedAt, now), ct);
                }
            }
        }

        return cancelled;
    }

    public async Task<int> CancelUnconfirmedOrdersAsync(CancellationToken ct = default)
    {
        var timeout = orderingOptions.Value.ConfirmationTimeout;
        var cutoff = clock.GetUtcNow().UtcDateTime - timeout;

        var candidates = await db.Orders.AsNoTracking()
            .Where(o => o.Status == OrderStatus.AwaitingConfirmation
                && (o.PaidAt ?? o.CreatedAt) <= cutoff)
            .OrderBy(o => o.Id)
            .Select(o => new { o.Id, o.Version })
            .ToListAsync(ct);

        var cancelled = 0;
        var reason = $"Tự động hủy do người bán không xác nhận trong {FormatDuration(timeout)}";

        foreach (var item in candidates)
        {
            try
            {
                await orderService.CancelAsync(item.Id, OrderActor.System, null, reason, item.Version, ct);
                cancelled++;
            }
            catch (Exception ex) when (ex is ValidationException or InvalidOrderTransitionException)
            {
                logger.LogDebug(ex, "Bỏ qua đơn {OrderId} khi tự hủy quá hạn xác nhận.", item.Id);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Lỗi tự hủy đơn quá hạn xác nhận {OrderId}.", item.Id);
            }
        }

        return cancelled;
    }

    public async Task<int> CompleteDeliveredOrdersAsync(CancellationToken ct = default)
    {
        var window = orderingOptions.Value.ReturnWindow;
        var cutoff = clock.GetUtcNow().UtcDateTime - window;

        var candidates = await db.Orders.AsNoTracking()
            .Where(o => o.Status == OrderStatus.Delivered
                && o.DeliveredAt != null
                && o.DeliveredAt <= cutoff
                && !db.ReturnRequests.Any(r => r.OrderId == o.Id && OpenReturnStatuses.Contains(r.Status)))
            .OrderBy(o => o.Id)
            .Select(o => new { o.Id, o.Version })
            .ToListAsync(ct);

        var completed = 0;
        var note = $"Tự động hoàn tất khi hết hạn đổi trả ({FormatDuration(window)})";

        foreach (var item in candidates)
        {
            try
            {
                await orderService.TransitionAsync(item.Id, OrderStatus.Completed, OrderActor.System, null, note, item.Version, ct);
                await walletService.CreditCompletedOrderAsync(item.Id, ct);
                completed++;
            }
            catch (Exception ex) when (ex is ValidationException or InvalidOrderTransitionException)
            {
                logger.LogDebug(ex, "Bỏ qua đơn {OrderId} khi tự hoàn tất.", item.Id);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Lỗi tự hoàn tất & ghi có ví cho đơn {OrderId}.", item.Id);
            }
        }

        return completed;
    }

    public async Task<OrderAutomationRunSummary> RunAllAsync(string trigger = "Thủ công", CancellationToken ct = default)
    {
        var errors = 0;
        int expired = 0, unconfirmed = 0, completed = 0;

        try { expired = await CancelExpiredPaymentsAsync(ct); }
        catch (Exception ex) { errors++; logger.LogError(ex, "Job hủy đơn quá hạn thanh toán gặp lỗi."); }

        try { unconfirmed = await CancelUnconfirmedOrdersAsync(ct); }
        catch (Exception ex) { errors++; logger.LogError(ex, "Job hủy đơn quá hạn xác nhận gặp lỗi."); }

        try { completed = await CompleteDeliveredOrdersAsync(ct); }
        catch (Exception ex) { errors++; logger.LogError(ex, "Job tự hoàn tất đơn gặp lỗi."); }

        var summary = new OrderAutomationRunSummary(
            clock.GetUtcNow().UtcDateTime,
            trigger,
            expired,
            unconfirmed,
            completed,
            errors);

        statusStore.Record(summary);
        logger.LogInformation(
            "Order automation ({Trigger}): expiredPayments={Expired}, unconfirmed={Unconfirmed}, completed={Completed}, errors={Errors}",
            trigger, expired, unconfirmed, completed, errors);
        return summary;
    }

    public async Task<OrderAutomationPendingCounts> GetPendingCountsAsync(CancellationToken ct = default)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var opts = orderingOptions.Value;
        var paymentCutoff = now - opts.PaymentTimeout;
        var confirmCutoff = now - opts.ConfirmationTimeout;
        var returnCutoff = now - opts.ReturnWindow;

        var expiredPayments = await db.Orders.AsNoTracking()
            .CountAsync(o => o.Status == OrderStatus.AwaitingPayment && o.CreatedAt <= paymentCutoff, ct);

        var unconfirmedOrders = await db.Orders.AsNoTracking()
            .CountAsync(o => o.Status == OrderStatus.AwaitingConfirmation && (o.PaidAt ?? o.CreatedAt) <= confirmCutoff, ct);

        var readyToComplete = await db.Orders.AsNoTracking()
            .CountAsync(o => o.Status == OrderStatus.Delivered
                && o.DeliveredAt != null
                && o.DeliveredAt <= returnCutoff
                && !db.ReturnRequests.Any(r => r.OrderId == o.Id && OpenReturnStatuses.Contains(r.Status)), ct);

        return new OrderAutomationPendingCounts(expiredPayments, unconfirmedOrders, readyToComplete);
    }

    public static string FormatDuration(TimeSpan span)
    {
        if (span.TotalDays >= 1 && span.Hours == 0 && span.Minutes == 0)
            return $"{(int)span.TotalDays} ngày";
        if (span.TotalHours >= 1 && span.Minutes == 0)
            return $"{(int)span.TotalHours} giờ";
        if (span.TotalMinutes >= 1)
            return $"{(int)span.TotalMinutes} phút";
        return $"{Math.Max(1, (int)span.TotalSeconds)} giây";
    }
}

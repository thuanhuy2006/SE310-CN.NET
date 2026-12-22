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
    public int RefundsProcessed { get; init; }
    public int TotalProcessed => ExpiredPaymentsCancelled + UnconfirmedOrdersCancelled + DeliveredOrdersCompleted + RefundsProcessed;
}

public sealed record OrderAutomationPendingCounts(
    int ExpiredPayments,
    int UnconfirmedOrders,
    int ReadyToCompleteOrders)
{
    public int PendingRefunds { get; init; }
}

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
/// hủy quá hạn thanh toán 15p, hủy seller không xác nhận 48h, tự hoàn tất + ghi có ví seller, ghi nhận hoàn tiền.
/// </summary>
public interface IOrderAutomationService
{
    Task<int> CancelExpiredPaymentsAsync(CancellationToken ct = default);
    Task<int> CancelUnconfirmedOrdersAsync(CancellationToken ct = default);
    Task<int> CompleteDeliveredOrdersAsync(CancellationToken ct = default);
    /// <summary>Mục 5.3: ghi nhận hoàn tiền (mô phỏng) cho đơn đã thu tiền rồi bị hủy, chuyển "Chờ hoàn tiền" sang "Đã hoàn tiền".</summary>
    Task<int> ProcessPendingRefundsAsync(CancellationToken ct = default);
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
                db.ChangeTracker.Clear();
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
                db.ChangeTracker.Clear();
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
                completed++;
            }
            catch (Exception ex) when (ex is ValidationException or InvalidOrderTransitionException)
            {
                logger.LogDebug(ex, "Bỏ qua đơn {OrderId} khi tự hoàn tất.", item.Id);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Lỗi tự hoàn tất đơn {OrderId}.", item.Id);
                db.ChangeTracker.Clear();
            }
        }

        await CreditCompletedOrdersAsync(ct);
        return completed;
    }

    /// <summary>
    /// Ghi có ví cho mọi đơn Hoàn tất chưa có dòng doanh thu. Quét theo sổ ví thay vì chỉ các đơn vừa hoàn tất,
    /// nên đơn nào ghi có bị lỗi ở lần trước sẽ được làm lại ở lần chạy sau.
    /// </summary>
    private async Task CreditCompletedOrdersAsync(CancellationToken ct)
    {
        var orderIds = await db.Orders.AsNoTracking()
            .Where(o => o.Status == OrderStatus.Completed
                && !db.LedgerEntries.Any(l => l.OrderId == o.Id && l.Type == LedgerEntryType.Revenue))
            .OrderBy(o => o.Id).Select(o => o.Id).ToListAsync(ct);
        foreach (var orderId in orderIds)
        {
            try { await walletService.CreditCompletedOrderAsync(orderId, ct); }
            catch (Exception ex)
            {
                logger.LogError(ex, "Chưa ghi có được ví cho đơn {OrderId}, sẽ thử lại ở lần chạy sau.", orderId);
                db.ChangeTracker.Clear();
            }
        }
    }

    public async Task<int> ProcessPendingRefundsAsync(CancellationToken ct = default)
    {
        var orderIds = await db.Orders.AsNoTracking().Where(o => o.RefundStatus == RefundStatus.Pending)
            .OrderBy(o => o.Id).Select(o => o.Id).ToListAsync(ct);
        var processed = 0;
        foreach (var orderId in orderIds)
        {
            try
            {
                await using var transaction = await db.Database.BeginTransactionAsync(ct);
                var order = await db.Orders.SingleAsync(o => o.Id == orderId, ct);
                if (order.RefundStatus != RefundStatus.Pending) continue;
                await walletService.RecordRefundAsync(order.Id, order.RefundAmount, order.CancelReason, ct);
                order.RefundStatus = RefundStatus.Done;
                order.Version++;
                await db.SaveChangesAsync(ct);
                await transaction.CommitAsync(ct);
                processed++;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Chưa ghi nhận được hoàn tiền cho đơn {OrderId}, sẽ thử lại ở lần chạy sau.", orderId);
                db.ChangeTracker.Clear();
            }
        }
        return processed;
    }

    public async Task<OrderAutomationRunSummary> RunAllAsync(string trigger = "Thủ công", CancellationToken ct = default)
    {
        var errors = 0;
        int expired = 0, unconfirmed = 0, completed = 0, refunded = 0;

        try { expired = await CancelExpiredPaymentsAsync(ct); }
        catch (Exception ex) { errors++; logger.LogError(ex, "Job hủy đơn quá hạn thanh toán gặp lỗi."); }

        try { unconfirmed = await CancelUnconfirmedOrdersAsync(ct); }
        catch (Exception ex) { errors++; logger.LogError(ex, "Job hủy đơn quá hạn xác nhận gặp lỗi."); }

        try { completed = await CompleteDeliveredOrdersAsync(ct); }
        catch (Exception ex) { errors++; logger.LogError(ex, "Job tự hoàn tất đơn gặp lỗi."); }

        // Chạy sau hai job hủy để đơn vừa bị hủy cũng được ghi nhận hoàn tiền ngay.
        try { refunded = await ProcessPendingRefundsAsync(ct); }
        catch (Exception ex) { errors++; logger.LogError(ex, "Job ghi nhận hoàn tiền gặp lỗi."); }

        var summary = new OrderAutomationRunSummary(
            clock.GetUtcNow().UtcDateTime,
            trigger,
            expired,
            unconfirmed,
            completed,
            errors) { RefundsProcessed = refunded };

        statusStore.Record(summary);
        logger.LogInformation(
            "Order automation ({Trigger}): expiredPayments={Expired}, unconfirmed={Unconfirmed}, completed={Completed}, refunds={Refunds}, errors={Errors}",
            trigger, expired, unconfirmed, completed, refunded, errors);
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

        var pendingRefunds = await db.Orders.AsNoTracking().CountAsync(o => o.RefundStatus == RefundStatus.Pending, ct);

        return new OrderAutomationPendingCounts(expiredPayments, unconfirmedOrders, readyToComplete) { PendingRefunds = pendingRefunds };
    }

    /// <summary>Tới 48 giờ thì ghi bằng giờ, đúng cách ghi trong requirement (BR-02).</summary>
    public static string FormatDuration(TimeSpan span)
    {
        if (span.TotalDays > 2 && span.Hours == 0 && span.Minutes == 0)
            return $"{(int)span.TotalDays} ngày";
        if (span.TotalHours >= 1 && span.Minutes == 0)
            return $"{(int)span.TotalHours} giờ";
        if (span.TotalMinutes >= 1)
            return $"{(int)span.TotalMinutes} phút";
        return $"{Math.Max(1, (int)span.TotalSeconds)} giây";
    }
}

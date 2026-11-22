using BookHaven.Web.Data;
using BookHaven.Web.Models.Ordering;
using Microsoft.EntityFrameworkCore;

namespace BookHaven.Web.Services.Ordering;

/// <summary>Chỉ số theo mục 12 requirement.</summary>
/// <param name="Gmv">Tổng giá trị đơn hoàn tất.</param>
/// <param name="OrderCount">Tổng số đơn con (mục 12 v1.1).</param>
/// <param name="CompletedCount">Số đơn hoàn tất.</param>
/// <param name="PlatformRevenue">Hoa hồng + phí thanh toán của đơn hoàn tất.</param>
public record OrderStatistics(long Gmv, int OrderCount, int CompletedCount, long PlatformRevenue)
{
    /// <summary>Take rate = (Hoa hồng + phí) / GMV.</summary>
    public decimal TakeRatePercent => Gmv == 0 ? 0 : Math.Round(PlatformRevenue * 100m / Gmv, 2);
}

/// <summary>Quý cung cấp cho Tài (ADM-11 Dashboard). Phần ví/chi trả lấy từ Ledger của Thuận.</summary>
public interface IOrderStatisticsService
{
    /// <summary>Lọc theo thời điểm đặt đơn (UTC, [from, to)).</summary>
    Task<OrderStatistics> GetAsync(DateTime? fromUtc = null, DateTime? toUtc = null, CancellationToken ct = default);
}

public class OrderStatisticsService(ApplicationDbContext db) : IOrderStatisticsService
{
    public async Task<OrderStatistics> GetAsync(DateTime? fromUtc = null, DateTime? toUtc = null, CancellationToken ct = default)
    {
        var orders = db.Orders.AsNoTracking();
        if (fromUtc is DateTime from) orders = orders.Where(x => x.CreatedAt >= from);
        if (toUtc is DateTime to) orders = orders.Where(x => x.CreatedAt < to);
        var completed = orders.Where(x => x.Status == OrderStatus.Completed);
        var gmv = await completed.SumAsync(x => (long?)x.Total, ct) ?? 0;
        var completedCount = await completed.CountAsync(ct);
        var revenue = await completed.SumAsync(x => (long?)(x.CommissionAmount + x.PaymentFeeAmount), ct) ?? 0;
        var count = await orders.CountAsync(ct);
        return new OrderStatistics(gmv, count, completedCount, revenue);
    }
}

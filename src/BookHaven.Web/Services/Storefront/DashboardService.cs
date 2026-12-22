using BookHaven.Web.Data;
using BookHaven.Web.Models.Accounts;
using BookHaven.Web.Services.Ordering;
using Microsoft.EntityFrameworkCore;

namespace BookHaven.Web.Services.Storefront;

/// <summary>ADM-11 (Should): GMV, số đơn, doanh thu sàn (tái dùng IOrderStatisticsService của Quý) + số seller.</summary>
public record DashboardStatistics(OrderStatistics OrderStats, int SellerCount);

public interface IDashboardService
{
    Task<DashboardStatistics> GetAsync(CancellationToken ct = default);
}

public class DashboardService(ApplicationDbContext db, IOrderStatisticsService orderStatistics) : IDashboardService
{
    public async Task<DashboardStatistics> GetAsync(CancellationToken ct = default)
    {
        var stats = await orderStatistics.GetAsync(ct: ct);
        // Mục 12 requirement: số seller = số shop đã được duyệt.
        var sellerCount = await db.Shops.CountAsync(s => s.Status == ShopStatus.Approved, ct);
        return new DashboardStatistics(stats, sellerCount);
    }
}

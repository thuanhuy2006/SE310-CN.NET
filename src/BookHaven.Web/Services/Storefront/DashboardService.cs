using BookHaven.Web.Common;
using BookHaven.Web.Data;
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
        var sellerCount = await db.UserRoles
            .Join(db.Roles, ur => ur.RoleId, r => r.Id, (ur, r) => new { ur.UserId, r.Name })
            .Where(x => x.Name == Roles.Seller)
            .Select(x => x.UserId)
            .Distinct()
            .CountAsync(ct);
        return new DashboardStatistics(stats, sellerCount);
    }
}

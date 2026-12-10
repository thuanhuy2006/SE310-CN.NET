using System.Security.Claims;
using BookHaven.Web.Data;
using BookHaven.Web.Models.Accounts;
using BookHaven.Web.Models.Catalog;
using BookHaven.Web.Models.Finance;
using BookHaven.Web.Models.Ordering;
using BookHaven.Web.Services.Catalog;
using BookHaven.Web.Services.Finance.Wallet;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BookHaven.Web.Areas.Seller.Controllers;

public sealed record LowStockSkuAlert(int ProductId, string ProductTitle, int SkuId, string SkuName, int Stock, long Price);
public sealed record DashboardOrderRow(int Id, string Code, string RecipientName, long Total, OrderStatus Status, DateTime CreatedAt);
public sealed record DashboardReviewRow(int ProductId, string ProductTitle, int Rating, string? Comment, DateTime CreatedAt);

public sealed class SellerDashboardViewModel
{
    public required string SellerId { get; init; }
    public Shop? Shop { get; init; }
    public int PublishedBooks { get; init; }
    public int DraftBooks { get; init; }
    public int PendingBooks { get; init; }   // ADM-02: sách đang chờ duyệt
    public int TotalSkus { get; init; }
    public int LowStockSkuCount { get; init; }
    public int AwaitingConfirmationOrders { get; init; }
    public int ShippingOrders { get; init; }
    public int CompletedOrders { get; init; }
    public int PendingReturns { get; init; }
    public long AvailableBalance { get; init; }
    public long TotalEarned { get; init; }
    public int ReviewCount { get; init; }
    public double? AverageRating { get; init; }
    public required IReadOnlyList<LowStockSkuAlert> LowStockAlerts { get; init; }
    public required IReadOnlyList<DashboardOrderRow> PendingOrders { get; init; }
    public required IReadOnlyList<DashboardReviewRow> RecentReviews { get; init; }
}

public class HomeController(ApplicationDbContext db, ISellerFinanceService financeService) : SellerBaseController
{
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var sellerId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";

        var shop = await db.Shops.AsNoTracking().SingleOrDefaultAsync(s => s.OwnerId == sellerId, ct);

        // ADM-02: "đang bán" = đang hiện trên sàn (seller bật + Admin đã duyệt).
        var publishedBooks = await db.Products.AsNoTracking().WhereVisible().CountAsync(p => p.SellerId == sellerId, ct);
        var pendingBooks = await db.Products.AsNoTracking().CountAsync(p => p.SellerId == sellerId && p.ModerationStatus == ModerationStatus.Pending, ct);
        var draftBooks = await db.Products.AsNoTracking().CountAsync(p => p.SellerId == sellerId && !p.IsPublished, ct);
        var totalSkus = await db.Skus.AsNoTracking().CountAsync(s => s.Product.SellerId == sellerId, ct);

        var lowStockQuery = db.Skus.AsNoTracking()
            .Where(s => s.Product.SellerId == sellerId
                && s.Format == BookFormat.Physical
                && (s.Stock ?? 0) <= SellerCatalogService.LowStockThreshold);
        var lowStockCount = await lowStockQuery.CountAsync(ct);
        var lowStockAlerts = await lowStockQuery
            .OrderBy(s => s.Stock)
            .ThenBy(s => s.Product.Title)
            .Take(6)
            .Select(s => new LowStockSkuAlert(s.ProductId, s.Product.Title, s.Id, s.Name, s.Stock ?? 0, s.Price))
            .ToListAsync(ct);

        var ordersQuery = db.Orders.AsNoTracking().Where(o => o.SellerId == sellerId);
        var awaitingOrdersCount = await ordersQuery.CountAsync(o => o.Status == OrderStatus.AwaitingConfirmation, ct);
        var shippingOrdersCount = await ordersQuery.CountAsync(o => o.Status == OrderStatus.Shipping, ct);
        var completedOrdersCount = await ordersQuery.CountAsync(o => o.Status == OrderStatus.Completed, ct);

        var pendingOrders = await ordersQuery
            .Where(o => o.Status == OrderStatus.AwaitingConfirmation || o.Status == OrderStatus.Shipping)
            .OrderByDescending(o => o.Status == OrderStatus.AwaitingConfirmation)
            .ThenByDescending(o => o.CreatedAt)
            .Take(5)
            .Select(o => new DashboardOrderRow(o.Id, o.Code, o.Group.RecipientName, o.Total, o.Status, o.CreatedAt))
            .ToListAsync(ct);

        var pendingReturns = await db.ReturnRequests.AsNoTracking()
            .CountAsync(r => r.SellerId == sellerId && r.Status == ReturnRequestStatus.PendingSeller, ct);

        var finance = await financeService.GetDashboardAsync(sellerId, null, ct);

        var reviewsQuery = db.Reviews.AsNoTracking().Where(r => r.SellerId == sellerId);
        var reviewCount = await reviewsQuery.CountAsync(ct);
        double? avgRating = reviewCount > 0 ? await reviewsQuery.AverageAsync(r => (double)r.Rating, ct) : null;
        var recentReviews = await (from r in reviewsQuery
                                   join p in db.Products.AsNoTracking() on r.ProductId equals p.Id
                                   orderby r.CreatedAt descending, r.Id descending
                                   select new DashboardReviewRow(r.ProductId, p.Title, r.Rating, r.Comment, r.CreatedAt))
            .Take(4)
            .ToListAsync(ct);

        return View(new SellerDashboardViewModel
        {
            SellerId = sellerId,
            Shop = shop,
            PublishedBooks = publishedBooks,
            DraftBooks = draftBooks,
            PendingBooks = pendingBooks,
            TotalSkus = totalSkus,
            LowStockSkuCount = lowStockCount,
            AwaitingConfirmationOrders = awaitingOrdersCount,
            ShippingOrders = shippingOrdersCount,
            CompletedOrders = completedOrdersCount,
            PendingReturns = pendingReturns,
            AvailableBalance = finance.AvailableBalance,
            TotalEarned = finance.TotalEarned,
            ReviewCount = reviewCount,
            AverageRating = avgRating,
            LowStockAlerts = lowStockAlerts,
            PendingOrders = pendingOrders,
            RecentReviews = recentReviews
        });
    }
}

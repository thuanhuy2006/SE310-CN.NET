using System.ComponentModel.DataAnnotations;
using BookHaven.Web.Data;
using BookHaven.Web.Models.Storefront;
using Microsoft.EntityFrameworkCore;

namespace BookHaven.Web.Services.Storefront;

public record ReviewableItem(int OrderId, int ProductId, string ProductTitle, DateTime DeliveredAt);
public record ReviewRecord(int Id, int ProductId, string ProductTitle, int Rating, string? Comment, DateTime CreatedAt);
public record ReviewAggregate(double? Avg, int Count);

/// <summary>BUY-12: đánh giá sản phẩm. BR-13: chỉ người mua đã nhận hàng, 1 lần/sản phẩm/đơn.</summary>
public interface IReviewService
{
    /// <summary>Các dòng đơn đã giao của người mua chưa được đánh giá (gộp theo sản phẩm trong cùng đơn).</summary>
    Task<IReadOnlyList<ReviewableItem>> GetEligibleItemsAsync(string buyerId, CancellationToken ct = default);
    Task<IReadOnlyList<ReviewRecord>> GetMyReviewsAsync(string buyerId, CancellationToken ct = default);
    Task SubmitAsync(string buyerId, int orderId, int productId, int rating, string? comment, CancellationToken ct = default);
    Task<ReviewAggregate> GetAverageRatingAsync(int productId, CancellationToken ct = default);
    /// <summary>Truy vấn gộp cho danh sách sản phẩm (trang chủ/tìm kiếm/shop) — tránh N+1.</summary>
    Task<IReadOnlyDictionary<int, ReviewAggregate>> GetAverageRatingsAsync(IEnumerable<int> productIds, CancellationToken ct = default);
}

public class ReviewService(ApplicationDbContext db, TimeProvider clock) : IReviewService
{
    public async Task<IReadOnlyList<ReviewableItem>> GetEligibleItemsAsync(string buyerId, CancellationToken ct = default)
    {
        var reviewed = (await db.Reviews.AsNoTracking().Where(r => r.BuyerId == buyerId)
                .Select(r => new { r.OrderId, r.ProductId }).ToListAsync(ct))
            .Select(x => (x.OrderId, x.ProductId)).ToHashSet();

        var deliveredOrders = await db.Orders.AsNoTracking()
            .Where(o => o.Group.BuyerId == buyerId && o.DeliveredAt != null)
            .Include(o => o.Items)
            .ToListAsync(ct);

        return deliveredOrders
            .SelectMany(o => o.Items.Select(i => new { o.Id, DeliveredAt = o.DeliveredAt!.Value, i.ProductId, i.Title }))
            .Where(x => !reviewed.Contains((x.Id, x.ProductId)))
            .GroupBy(x => (x.Id, x.ProductId))
            .Select(g => new ReviewableItem(g.Key.Id, g.Key.ProductId, g.First().Title, g.First().DeliveredAt))
            .OrderByDescending(x => x.DeliveredAt)
            .ToList();
    }

    public async Task<IReadOnlyList<ReviewRecord>> GetMyReviewsAsync(string buyerId, CancellationToken ct = default)
    {
        var reviews = await db.Reviews.AsNoTracking().Where(r => r.BuyerId == buyerId)
            .OrderByDescending(r => r.CreatedAt).ToListAsync(ct);
        if (reviews.Count == 0) return [];
        var productIds = reviews.Select(r => r.ProductId).Distinct().ToList();
        var titles = await db.Products.AsNoTracking().Where(p => productIds.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, p => p.Title, ct);
        return reviews.Select(r => new ReviewRecord(r.Id, r.ProductId,
            titles.TryGetValue(r.ProductId, out var title) ? title : "(Sản phẩm không còn tồn tại)",
            r.Rating, r.Comment, r.CreatedAt)).ToList();
    }

    public async Task SubmitAsync(string buyerId, int orderId, int productId, int rating, string? comment, CancellationToken ct = default)
    {
        if (rating is < 1 or > 5) throw new ValidationException("Số sao phải từ 1 đến 5.");
        var order = await db.Orders.Include(o => o.Group).Include(o => o.Items)
            .SingleOrDefaultAsync(o => o.Id == orderId, ct)
            ?? throw new ValidationException("Đơn hàng không tồn tại.");
        if (order.Group.BuyerId != buyerId)
            throw new ValidationException("Bạn không có quyền đánh giá đơn hàng này.");
        if (!order.DeliveredAt.HasValue)
            throw new ValidationException("Chỉ có thể đánh giá sau khi đã nhận hàng.");
        if (!order.Items.Any(i => i.ProductId == productId))
            throw new ValidationException("Sản phẩm không thuộc đơn hàng này.");
        if (await db.Reviews.AnyAsync(r => r.OrderId == orderId && r.ProductId == productId, ct))
            throw new ValidationException("Bạn đã đánh giá sản phẩm này cho đơn hàng này rồi.");

        db.Reviews.Add(new Review
        {
            OrderId = orderId,
            ProductId = productId,
            BuyerId = buyerId,
            SellerId = order.SellerId,
            Rating = rating,
            Comment = string.IsNullOrWhiteSpace(comment) ? null : comment.Trim(),
            CreatedAt = clock.GetUtcNow().UtcDateTime
        });
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException)
        {
            // Chốt chặn cuối cùng cho BR-13 khi có race giữa 2 request cùng lúc (unique index OrderId+ProductId).
            throw new ValidationException("Bạn đã đánh giá sản phẩm này cho đơn hàng này rồi.");
        }
    }

    public async Task<ReviewAggregate> GetAverageRatingAsync(int productId, CancellationToken ct = default)
    {
        var all = await GetAverageRatingsAsync([productId], ct);
        return all.TryGetValue(productId, out var aggregate) ? aggregate : new ReviewAggregate(null, 0);
    }

    public async Task<IReadOnlyDictionary<int, ReviewAggregate>> GetAverageRatingsAsync(IEnumerable<int> productIds, CancellationToken ct = default)
    {
        var ids = productIds.Distinct().ToList();
        if (ids.Count == 0) return new Dictionary<int, ReviewAggregate>();
        return await db.Reviews.AsNoTracking()
            .Where(r => ids.Contains(r.ProductId))
            .GroupBy(r => r.ProductId)
            .Select(g => new { ProductId = g.Key, Avg = g.Average(x => (double)x.Rating), Count = g.Count() })
            .ToDictionaryAsync(x => x.ProductId, x => new ReviewAggregate(x.Avg, x.Count), ct);
    }
}

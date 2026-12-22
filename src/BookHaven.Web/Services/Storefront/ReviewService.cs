using System.ComponentModel.DataAnnotations;
using BookHaven.Web.Data;
using BookHaven.Web.Models.Catalog;
using BookHaven.Web.Models.Storefront;
using Microsoft.EntityFrameworkCore;

namespace BookHaven.Web.Services.Storefront;

public record ReviewableItem(int OrderId, int ProductId, string ProductTitle, DateTime DeliveredAt);
public record ReviewRecord(int Id, int ProductId, string ProductTitle, int Rating, string? Comment, DateTime CreatedAt);
public record ReviewAggregate(double? Avg, int Count);
/// <summary>UI-04 (BUY-05): 1 đánh giá hiển thị công khai ở trang chi tiết sách — tên người mua đã che bớt.</summary>
public record ProductReview(string BuyerName, int Rating, string? Comment, DateTime CreatedAt, IReadOnlyList<BookFormat> PurchasedFormats);

/// <summary>BUY-12: đánh giá sản phẩm. BR-13: chỉ người mua đã nhận hàng, trong 30 ngày, 1 lần/sản phẩm/đơn.</summary>
public interface IReviewService
{
    /// <summary>Các dòng đơn đã giao của người mua chưa được đánh giá (gộp theo sản phẩm trong cùng đơn).</summary>
    Task<IReadOnlyList<ReviewableItem>> GetEligibleItemsAsync(string buyerId, CancellationToken ct = default);
    Task<IReadOnlyList<ReviewRecord>> GetMyReviewsAsync(string buyerId, CancellationToken ct = default);
    Task SubmitAsync(string buyerId, int orderId, int productId, int rating, string? comment, CancellationToken ct = default);
    Task<ReviewAggregate> GetAverageRatingAsync(int productId, CancellationToken ct = default);
    /// <summary>Truy vấn gộp cho danh sách sản phẩm (trang chủ/tìm kiếm/shop) — tránh N+1.</summary>
    Task<IReadOnlyDictionary<int, ReviewAggregate>> GetAverageRatingsAsync(IEnumerable<int> productIds, CancellationToken ct = default);
    /// <summary>UI-04 (Hiệp, BUY-05): đánh giá của 1 sách cho trang chi tiết, mới nhất trước, có phân trang.</summary>
    Task<PagedResult<ProductReview>> GetProductReviewsAsync(int productId, int page = 1, CancellationToken ct = default);
}

public class ReviewService(ApplicationDbContext db, TimeProvider clock) : IReviewService
{
    /// <summary>BR-13: được đánh giá trong 30 ngày kể từ khi nhận hàng.</summary>
    public const int ReviewWindowDays = 30;

    private DateTime OldestReviewableDelivery => clock.GetUtcNow().UtcDateTime.AddDays(-ReviewWindowDays);

    public async Task<IReadOnlyList<ReviewableItem>> GetEligibleItemsAsync(string buyerId, CancellationToken ct = default)
    {
        var reviewed = (await db.Reviews.AsNoTracking().Where(r => r.BuyerId == buyerId)
                .Select(r => new { r.OrderId, r.ProductId }).ToListAsync(ct))
            .Select(x => (x.OrderId, x.ProductId)).ToHashSet();

        var oldest = OldestReviewableDelivery;
        var deliveredOrders = await db.Orders.AsNoTracking()
            .Where(o => o.Group.BuyerId == buyerId && o.DeliveredAt >= oldest)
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
        if (order.DeliveredAt < OldestReviewableDelivery)
            throw new ValidationException($"Đã quá {ReviewWindowDays} ngày kể từ khi nhận hàng nên không thể đánh giá.");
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

    public const int ProductReviewPageSize = 5;

    public async Task<PagedResult<ProductReview>> GetProductReviewsAsync(int productId, int page = 1, CancellationToken ct = default)
    {
        var reviews = db.Reviews.AsNoTracking().Where(r => r.ProductId == productId);
        var total = await reviews.CountAsync(ct);
        var pageCount = Math.Max(1, (int)Math.Ceiling(total / (double)ProductReviewPageSize));
        page = Math.Clamp(page, 1, pageCount);
        var rows = await reviews
            .OrderByDescending(r => r.CreatedAt).ThenByDescending(r => r.Id)
            .Skip((page - 1) * ProductReviewPageSize).Take(ProductReviewPageSize)
            .ToListAsync(ct);
        // 2 truy vấn gộp cho cả trang (không N+1): tên người mua + định dạng đã mua trong đơn được đánh giá.
        var buyerIds = rows.Select(r => r.BuyerId).Distinct().ToList();
        var buyers = await db.Users.AsNoTracking().Where(u => buyerIds.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, u => string.IsNullOrWhiteSpace(u.FullName) ? u.Email?.Split('@')[0] : u.FullName, ct);
        var orderIds = rows.Select(r => r.OrderId).Distinct().ToList();
        var formats = (await db.OrderItems.AsNoTracking()
                .Where(i => orderIds.Contains(i.OrderId) && i.ProductId == productId)
                .Select(i => new { i.OrderId, i.Format }).ToListAsync(ct))
            .GroupBy(x => x.OrderId)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<BookFormat>)g.Select(x => x.Format).Distinct().Order().ToList());
        var items = rows.Select(r => new ProductReview(
            MaskName(buyers.GetValueOrDefault(r.BuyerId)), r.Rating, r.Comment, r.CreatedAt,
            formats.GetValueOrDefault(r.OrderId) ?? [])).ToList();
        return new PagedResult<ProductReview>(items, page, ProductReviewPageSize, total);
    }

    /// <summary>Che bớt tên người mua: "Nguyễn Văn An" → "Nguyễn V. A.", "buyer" → "b***r".</summary>
    public static string MaskName(string? name)
    {
        var words = (name ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (words.Length == 0) return "Người mua";
        if (words.Length > 1) return words[0] + " " + string.Join(" ", words.Skip(1).Select(w => char.ToUpperInvariant(w[0]) + "."));
        var w0 = words[0];
        return w0.Length <= 2 ? w0[0] + "***" : w0[0] + "***" + w0[^1];
    }
}

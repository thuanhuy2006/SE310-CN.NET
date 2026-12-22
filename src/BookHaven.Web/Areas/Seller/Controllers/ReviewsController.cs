using System.Security.Claims;
using BookHaven.Web.Data;
using BookHaven.Web.Services.Storefront;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace BookHaven.Web.Areas.Seller.Controllers;

public sealed record SellerReviewRow(
    int Id,
    int OrderId,
    string OrderCode,
    int ProductId,
    string ProductTitle,
    string BuyerDisplay,
    int Rating,
    string? Comment,
    DateTime CreatedAt);

public sealed class SellerReviewsViewModel
{
    public int? RatingFilter { get; init; }
    public int? ProductIdFilter { get; init; }
    public int TotalCount { get; init; }
    public double? AverageRating { get; init; }
    public required IReadOnlyDictionary<int, int> StarCounts { get; init; }
    public required IReadOnlyList<SellerReviewRow> Rows { get; init; }
    public required List<SelectListItem> ProductOptions { get; init; }
    public int Page { get; init; }
    public int PageCount { get; init; }
}

/// <summary>Quản lý &amp; theo dõi đánh giá của khách hàng cho các sách thuộc shop.</summary>
public class ReviewsController(ApplicationDbContext db) : SellerBaseController
{
    private const int PageSize = 20;
    private string CurrentSellerId => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";

    [HttpGet]
    public async Task<IActionResult> Index(int? rating, int? productId, int page = 1, CancellationToken ct = default)
    {
        var sellerId = CurrentSellerId;
        page = Math.Max(1, page);

        var allSellerReviews = db.Reviews.AsNoTracking().Where(r => r.SellerId == sellerId);
        var starGroups = await allSellerReviews
            .GroupBy(r => r.Rating)
            .Select(g => new { Star = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Star, x => x.Count, ct);

        var starCounts = Enumerable.Range(1, 5).ToDictionary(s => s, s => starGroups.GetValueOrDefault(s));
        var overallTotal = starCounts.Values.Sum();
        double? avg = overallTotal > 0
            ? starCounts.Sum(kv => kv.Key * kv.Value) / (double)overallTotal
            : null;

        var filtered = allSellerReviews;
        if (rating is >= 1 and <= 5) filtered = filtered.Where(r => r.Rating == rating.Value);
        if (productId is > 0) filtered = filtered.Where(r => r.ProductId == productId.Value);

        var filteredCount = await filtered.CountAsync(ct);
        var pageCount = Math.Max(1, (filteredCount + PageSize - 1) / PageSize);
        if (page > pageCount) page = pageCount;

        var rows = await (from r in filtered
                          join p in db.Products.AsNoTracking() on r.ProductId equals p.Id
                          join o in db.Orders.AsNoTracking() on r.OrderId equals o.Id
                          join u in db.Users.AsNoTracking() on r.BuyerId equals u.Id
                          orderby r.CreatedAt descending, r.Id descending
                          select new SellerReviewRow(
                              r.Id,
                              r.OrderId,
                              o.Code,
                              r.ProductId,
                              p.Title,
                              u.FullName != "" ? u.FullName : u.Email ?? "",
                              r.Rating,
                              r.Comment,
                              r.CreatedAt))
            .Skip((page - 1) * PageSize)
            .Take(PageSize)
            .ToListAsync(ct);

        var sellerProducts = await db.Products.AsNoTracking()
            .Where(p => p.SellerId == sellerId)
            .OrderBy(p => p.Title)
            .Select(p => new { p.Id, p.Title })
            .ToListAsync(ct);

        var productOptions = new List<SelectListItem> { new("Tất cả đầu sách", "", productId is null) };
        productOptions.AddRange(sellerProducts.Select(p => new SelectListItem(p.Title, p.Id.ToString(), productId == p.Id)));

        return View(new SellerReviewsViewModel
        {
            RatingFilter = rating,
            ProductIdFilter = productId,
            TotalCount = overallTotal,
            AverageRating = avg,
            StarCounts = starCounts,
            Rows = rows.Select(r => r with { BuyerDisplay = ReviewService.MaskName(r.BuyerDisplay.Split('@')[0]) }).ToList(),   // NFR-08: không lộ email người mua
            ProductOptions = productOptions,
            Page = page,
            PageCount = pageCount
        });
    }
}

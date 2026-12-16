using BookHaven.Web.Models.Catalog;
using BookHaven.Web.Common;
using BookHaven.Web.Data;
using Microsoft.AspNetCore.Identity;
using BookHaven.Web.Models.Accounts;
using Microsoft.EntityFrameworkCore;

namespace BookHaven.Web.Services.Storefront;

public record ShopViewModel(
    string SellerId, string DisplayName, int ProductCount, double? AvgRating, int ReviewCount,
    PagedResult<ProductCard> Catalog);

/// <summary>BUY-06: trang shop của 1 seller.</summary>
public interface IShopService
{
    /// <summary>Null nếu sellerId không phải tài khoản Seller hoặc chưa có sách nào đang bán.</summary>
    Task<ShopViewModel?> GetAsync(string sellerId, StorefrontSearchQuery filter, CancellationToken ct = default);
}

public class ShopService(ApplicationDbContext db, UserManager<ApplicationUser> users, IStorefrontCatalogService catalog) : IShopService
{
    public async Task<ShopViewModel?> GetAsync(string sellerId, StorefrontSearchQuery filter, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(sellerId)) return null;
        var seller = await users.FindByIdAsync(sellerId);
        if (seller is null || !await users.IsInRoleAsync(seller, Roles.Seller)) return null;

        var productCount = await db.Products.AsNoTracking().WhereVisible().CountAsync(p => p.SellerId == sellerId, ct);   // ADM-02
        if (productCount == 0) return null;

        filter.SellerId = sellerId;
        var page = await catalog.SearchAsync(filter, ct);

        var ratings = await db.Reviews.AsNoTracking().Where(r => r.SellerId == sellerId)
            .GroupBy(r => 1)
            .Select(g => new { Avg = (double?)g.Average(x => (double)x.Rating), Count = g.Count() })
            .SingleOrDefaultAsync(ct);

        var shopName = (await SellerDisplay.LoadNamesAsync(db, [sellerId], ct))[sellerId];
        return new ShopViewModel(sellerId, shopName, productCount, ratings?.Avg, ratings?.Count ?? 0, page);
    }
}

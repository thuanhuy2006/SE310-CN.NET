using BookHaven.Web.Data;
using BookHaven.Web.Models.Accounts;
using Microsoft.EntityFrameworkCore;

namespace BookHaven.Web.Services.Storefront;

/// <summary>
/// Tên hiển thị của seller: Shop.Name nếu shop đã được duyệt (SEL-01),
/// nếu chưa có shop thì dùng phần trước @ của email như trước.
/// </summary>
public static class SellerDisplay
{
    public static string ResolveName(string? email) =>
        string.IsNullOrWhiteSpace(email) ? "Người bán" : email.Split('@')[0];

    public static string ResolveName(string? shopName, string? email) =>
        string.IsNullOrWhiteSpace(shopName) ? ResolveName(email) : shopName;

    public static async Task<Dictionary<string, string>> LoadNamesAsync(
        ApplicationDbContext db, IEnumerable<string> sellerIds, CancellationToken ct = default)
    {
        var ids = sellerIds.Distinct().ToList();
        var emails = await db.Users.AsNoTracking().Where(u => ids.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, u => u.Email, ct);
        var shops = await db.Shops.AsNoTracking()
            .Where(s => ids.Contains(s.OwnerId) && s.Status == ShopStatus.Approved)
            .ToDictionaryAsync(s => s.OwnerId, s => s.Name, ct);
        return ids.ToDictionary(id => id, id => ResolveName(shops.GetValueOrDefault(id), emails.GetValueOrDefault(id)));
    }
}
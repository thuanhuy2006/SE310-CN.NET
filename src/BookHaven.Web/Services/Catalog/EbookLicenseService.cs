using BookHaven.Web.Data;
using BookHaven.Web.Models.Catalog;
using BookHaven.Web.Services.Integration;
using Microsoft.EntityFrameworkCore;

namespace BookHaven.Web.Services.Catalog;

/// <summary>
/// BUY-18 / BR-17: cấp và thu hồi quyền đọc/tải ebook theo đơn hàng.
/// Đăng ký trong AddCatalogModule (gọi trước AddOrderingModule) để thay thế FakeEbookLicenseService.
/// </summary>
public sealed class EbookLicenseService(ApplicationDbContext db, TimeProvider clock) : IEbookLicenseService
{
    public const int MaxDownloads = 5;

    public async Task GrantForOrderAsync(int orderId, CancellationToken ct = default)
    {
        var buyerId = await db.Orders.AsNoTracking()
            .Where(o => o.Id == orderId)
            .Select(o => o.Group.BuyerId)
            .SingleOrDefaultAsync(ct);

        if (string.IsNullOrEmpty(buyerId)) return;

        var ebookSkuIds = await db.OrderItems.AsNoTracking()
            .Where(i => i.OrderId == orderId && i.Format == BookFormat.Ebook)
            .Select(i => i.SkuId)
            .Distinct()
            .ToListAsync(ct);

        if (ebookSkuIds.Count == 0) return;

        var existingSkuIds = await db.EbookLicenses.AsNoTracking()
            .Where(l => l.OrderId == orderId && ebookSkuIds.Contains(l.SkuId))
            .Select(l => l.SkuId)
            .ToHashSetAsync(ct);

        var missing = ebookSkuIds.Where(id => !existingSkuIds.Contains(id)).ToList();
        if (missing.Count == 0) return;

        var now = clock.GetUtcNow().UtcDateTime;
        var added = new List<EbookLicense>(missing.Count);
        foreach (var skuId in missing)
        {
            var license = new EbookLicense
            {
                BuyerId = buyerId,
                SkuId = skuId,
                OrderId = orderId,
                GrantedAt = now,
                DownloadCount = 0,
                IsRevoked = false
            };
            added.Add(license);
            db.EbookLicenses.Add(license);
        }

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // Trường hợp hai request gọi đồng thời: tách entity vừa thêm và kiểm tra đã có đủ license chưa.
            foreach (var entry in added)
                db.Entry(entry).State = EntityState.Detached;

            var afterConflict = await db.EbookLicenses.AsNoTracking()
                .Where(l => l.OrderId == orderId && ebookSkuIds.Contains(l.SkuId))
                .Select(l => l.SkuId)
                .ToHashSetAsync(ct);
            if (!ebookSkuIds.All(afterConflict.Contains)) throw;
        }
    }

    public async Task RevokeForOrderAsync(int orderId, CancellationToken ct = default)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        await db.EbookLicenses
            .Where(l => l.OrderId == orderId && !l.IsRevoked)
            .ExecuteUpdateAsync(s => s
                .SetProperty(l => l.IsRevoked, true)
                .SetProperty(l => l.RevokedAt, now), ct);
    }
}

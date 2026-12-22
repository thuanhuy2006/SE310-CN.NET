using System.ComponentModel.DataAnnotations;
using BookHaven.Web.Data;
using BookHaven.Web.Models.Catalog;
using BookHaven.Web.Models.Ordering;
using BookHaven.Web.Services.Catalog;
using BookHaven.Web.Services.Storefront;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using BookHaven.Web.Models.Accounts;

namespace BookHaven.Web.Services.Ordering;

public record CartLine(int CartItemId, int SkuId, string Title, string SkuName, BookFormat Format, long UnitPrice, int Quantity, int? Stock, bool Available, bool IsSelected, int ProductId = 0)
{
    public long LineTotal => UnitPrice * Quantity;
    /// <summary>Dòng còn mua được: sản phẩm đang bán và đủ tồn kho.</summary>
    public bool CanBuy => Available && (Stock is null || Stock >= Quantity);
}

public record CartShop(string SellerId, string SellerName, IReadOnlyList<CartLine> Lines)
{
    public IEnumerable<CartLine> Selected => Lines.Where(x => x.IsSelected);
    public long ItemsTotal => Selected.Sum(x => x.LineTotal);
    public bool HasSelected => Selected.Any();
}

/// <summary>Giỏ hàng; các tổng và kiểm tra chỉ tính các món được chọn để thanh toán.</summary>
public record CartView(IReadOnlyList<CartShop> Shops)
{
    public IEnumerable<CartLine> Selected => Shops.SelectMany(s => s.Selected);
    public int Count => Shops.Sum(s => s.Lines.Sum(l => l.Quantity));
    public int SelectedCount => Selected.Sum(l => l.Quantity);
    public long ItemsTotal => Shops.Sum(x => x.ItemsTotal);
    public bool HasEbook => Selected.Any(l => l.Format == BookFormat.Ebook);
    public bool AllBuyable => Selected.Any() && Selected.All(l => l.CanBuy);
}

public class CartService(ApplicationDbContext db, TimeProvider clock)
{
    public const int MaxQuantityPerLine = 99;

    public async Task<CartView> GetAsync(string buyerId, CancellationToken ct = default)
    {
        var rows = await db.CartItems.AsNoTracking()
            .Where(x => x.BuyerId == buyerId)
            .OrderBy(x => x.Id)
            .Select(x => new
            {
                x.Id,
                x.SkuId,
                x.Sku.ProductId,
                x.Quantity,
                x.IsSelected,
                x.Sku.Product.Title,
                SkuName = x.Sku.Name,
                x.Sku.Format,
                x.Sku.Price,
                x.Sku.Stock,
                IsPublished = x.Sku.Product.IsPublished
                    && x.Sku.Product.ModerationStatus == ModerationStatus.Approved
                    && (x.Sku.Format != BookFormat.Ebook || db.EbookFiles.Any(f => f.SkuId == x.SkuId)),   // ADM-02 + SEL-11: bị gỡ/chưa duyệt hoặc ebook chưa có tệp → không mua được
                x.Sku.Product.SellerId
            })
            .ToListAsync(ct);
        var names = await SellerDisplay.LoadNamesAsync(db, rows.Select(x => x.SellerId), ct);
        var shops = rows.GroupBy(x => x.SellerId)
            .Select(g => new CartShop(g.Key, names[g.Key],
                g.Select(x => new CartLine(x.Id, x.SkuId, x.Title, x.SkuName, x.Format, x.Price, x.Quantity, x.Stock, x.IsPublished, x.IsSelected, x.ProductId)).ToList()))
            .ToList();
        return new CartView(shops);
    }

    public Task<int> CountAsync(string buyerId, CancellationToken ct = default) =>
        db.CartItems.Where(x => x.BuyerId == buyerId).SumAsync(x => x.Quantity, ct);

    public async Task AddAsync(string buyerId, int skuId, int quantity, CancellationToken ct = default)
    {
        var sku = await LoadBuyableSkuAsync(buyerId, skuId, ct);
        var item = await db.CartItems.SingleOrDefaultAsync(x => x.BuyerId == buyerId && x.SkuId == skuId, ct);
        var newQuantity = (item?.Quantity ?? 0) + quantity;
        Validate(sku, newQuantity, quantity);
        if (item is null)
            db.CartItems.Add(new CartItem { BuyerId = buyerId, SkuId = skuId, Quantity = newQuantity, AddedAt = clock.GetUtcNow().UtcDateTime });
        else
        {
            item.Quantity = newQuantity;
            item.IsSelected = true;
        }
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Đặt danh sách món được chọn để thanh toán; các món khác bỏ chọn nhưng vẫn ở lại giỏ.</summary>
    public async Task SetSelectionAsync(string buyerId, IReadOnlyCollection<int> selectedCartItemIds, CancellationToken ct = default)
    {
        await db.CartItems.Where(x => x.BuyerId == buyerId)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.IsSelected, x => selectedCartItemIds.Contains(x.Id)), ct);
    }

    public async Task UpdateQuantityAsync(string buyerId, int cartItemId, int quantity, CancellationToken ct = default)
    {
        var item = await db.CartItems.Include(x => x.Sku).ThenInclude(x => x.Product)
            .SingleOrDefaultAsync(x => x.Id == cartItemId && x.BuyerId == buyerId, ct)
            ?? throw new ValidationException("Sản phẩm không còn trong giỏ.");
        if (quantity <= 0) { db.CartItems.Remove(item); }
        else
        {
            Validate(item.Sku, quantity, quantity);
            item.Quantity = quantity;
        }
        await db.SaveChangesAsync(ct);
    }

    public async Task RemoveAsync(string buyerId, int cartItemId, CancellationToken ct = default) =>
        await db.CartItems.Where(x => x.Id == cartItemId && x.BuyerId == buyerId).ExecuteDeleteAsync(ct);

    private async Task<Sku> LoadBuyableSkuAsync(string buyerId, int skuId, CancellationToken ct)
    {
        var sku = await db.Skus.Include(x => x.Product).SingleOrDefaultAsync(x => x.Id == skuId, ct);
        if (sku is null || !sku.Product.IsVisible()) throw new ValidationException("Sản phẩm không tồn tại hoặc đã ngừng bán.");   // ADM-02
        if (sku.Product.SellerId == buyerId) throw new ValidationException("Không thể mua sản phẩm của chính shop mình.");
        if (sku.Format == BookFormat.Ebook && !await db.EbookFiles.AsNoTracking().AnyAsync(f => f.SkuId == sku.Id, ct))
            throw new ValidationException("Ebook này chưa có tệp phát hành nên tạm thời chưa thể mua.");
        if (await FindOwnedEbookAsync(buyerId, [sku.Id], ct) is not null)
            throw new ValidationException("Bạn đã có ebook này trong Tủ sách, không cần mua lại.");
        return sku;
    }

    /// <summary>Tên ebook đầu tiên trong danh sách mà người mua đang có quyền đọc và còn lượt tải. Hết lượt tải thì được mua thêm.</summary>
    internal Task<string?> FindOwnedEbookAsync(string buyerId, IReadOnlyCollection<int> skuIds, CancellationToken ct) =>
        (from license in db.EbookLicenses.AsNoTracking()
         join sku in db.Skus on license.SkuId equals sku.Id
         where license.BuyerId == buyerId && skuIds.Contains(license.SkuId)
             && !license.IsRevoked && license.DownloadCount < EbookLicenseService.MaxDownloads
         select sku.Product.Title).FirstOrDefaultAsync(ct);

    private static void Validate(Sku sku, int newQuantity, int requested)
    {
        if (requested <= 0) throw new ValidationException("Số lượng phải lớn hơn 0.");
        if (sku.Format == BookFormat.Ebook && newQuantity > 1) throw new ValidationException("Mỗi ebook chỉ mua 1 bản.");
        if (requested > MaxQuantityPerLine || newQuantity > MaxQuantityPerLine) throw new ValidationException($"Tối đa {MaxQuantityPerLine} cuốn cho mỗi sản phẩm.");
        if (sku.Stock is int stock && newQuantity > stock)
            throw new ValidationException(stock == 0 ? "Sản phẩm đã hết hàng." : $"Chỉ còn {stock} cuốn trong kho.");
    }
}

using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using BookHaven.Web.Common;
using BookHaven.Web.Data;
using BookHaven.Web.Models.Catalog;
using BookHaven.Web.Models.Ordering;
using BookHaven.Web.Services.Ordering;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BookHaven.Web.Controllers;

[ApiController, Route("api/shop"), Authorize(Roles = Roles.Buyer)]
public class ShopController(ApplicationDbContext db, CartService cart, IAntiforgery antiforgery, IWebHostEnvironment environment, ILogger<ShopController> logger) : ControllerBase
{
    private string BuyerId => User.FindFirstValue(ClaimTypes.NameIdentifier)!;

    [HttpGet("catalog"), AllowAnonymous]
    public async Task<IReadOnlyList<CatalogSku>> Catalog(CancellationToken ct)
    {
        var demoSeller = environment.IsDevelopment() && db.Database.IsSqlite()
            ? await db.Users.Where(user => user.NormalizedEmail == DemoEditions.SellerEmail.ToUpperInvariant())
                .Select(user => user.Id).SingleOrDefaultAsync(ct)
            : null;
        var rows = await (from sku in db.Skus.AsNoTracking()
                          join category in db.Categories on sku.Product.CategoryId equals category.Id
                          where sku.Product.IsPublished
                          orderby sku.Product.Title, sku.Id
                          select new { sku.Id, sku.Product.Title, Category = category.Name, sku.Name, sku.Format,
                              sku.Price, sku.Stock, sku.Product.SellerId }).ToListAsync(ct);
        return rows.Select(row => new CatalogSku(row.Id, row.Title, row.Category, row.Name, row.Format.ToString(),
            row.Price, row.Stock == null || row.Stock > 0,
            row.SellerId == demoSeller && row.Format == DemoEditions.Format && row.Name == DemoEditions.SkuName
                && DemoEditions.All.FirstOrDefault(edition => edition.Title == row.Title) is { } edition
                ? new EditionInfo(edition.Author, DemoEditions.Publisher, edition.Description, edition.CoverUrl, edition.SourceUrl)
                : null)).ToArray();
    }

    [HttpGet("cart")]
    public async Task<CartResponse> GetCart(CancellationToken ct) => await ReadCart(ct);

    [HttpGet("library")]
    public async Task<IReadOnlyList<LibraryItem>> GetLibrary(CancellationToken ct)
    {
        var demoSeller = environment.IsDevelopment() && db.Database.IsSqlite()
            ? await db.Users.Where(user => user.NormalizedEmail == DemoEditions.SellerEmail.ToUpperInvariant())
                .Select(user => user.Id).SingleOrDefaultAsync(ct)
            : null;

        var owned = await (from order in db.Orders.AsNoTracking()
                           where order.Group.BuyerId == BuyerId
                               && (order.Status == OrderStatus.Delivered || order.Status == OrderStatus.Completed)
                           from item in order.Items
                           where item.Format == BookFormat.Ebook
                           join sku in db.Skus.AsNoTracking() on item.SkuId equals sku.Id
                           join category in db.Categories.AsNoTracking() on sku.Product.CategoryId equals category.Id
                           orderby order.PaidAt ?? order.CreatedAt descending
                           select new
                           {
                               sku.Id,
                               sku.Product.Title,
                               Category = category.Name,
                               sku.Name,
                               sku.Format,
                               sku.Product.SellerId,
                               OrderCode = order.Code,
                               PurchasedAt = order.PaidAt ?? order.CreatedAt
                           }).ToListAsync(ct);

        return owned
            .GroupBy(row => row.Id)
            .Select(group => group.First())
            .Select(row => new LibraryItem(
                row.Id,
                row.Title,
                row.Category,
                row.Name,
                row.OrderCode,
                row.PurchasedAt,
                ResolveEdition(row.SellerId, demoSeller, row.Format, row.Name, row.Title)))
            .ToArray();
    }

    [HttpGet("ebooks/{skuId:int}"), AllowAnonymous]
    public async Task<ActionResult<EbookReaderResponse>> ReadEbook([Range(1, int.MaxValue)] int skuId, CancellationToken ct)
    {
        var row = await (from sku in db.Skus.AsNoTracking()
                         join category in db.Categories.AsNoTracking() on sku.Product.CategoryId equals category.Id
                         where sku.Id == skuId && sku.Product.IsPublished && sku.Format == BookFormat.Ebook
                         select new
                         {
                             sku.Id,
                             sku.Product.Title,
                             Category = category.Name,
                             sku.Name,
                             sku.Format,
                             sku.Price,
                             sku.Product.SellerId
                         }).SingleOrDefaultAsync(ct);

        if (row is null)
            return Problem(statusCode: 404, detail: "Không tìm thấy ấn bản Ebook này.");

        var demoSeller = environment.IsDevelopment() && db.Database.IsSqlite()
            ? await db.Users.Where(user => user.NormalizedEmail == DemoEditions.SellerEmail.ToUpperInvariant())
                .Select(user => user.Id).SingleOrDefaultAsync(ct)
            : null;
        var edition = ResolveEdition(row.SellerId, demoSeller, row.Format, row.Name, row.Title);

        var buyerId = User.Identity?.IsAuthenticated == true && User.IsInRole(Roles.Buyer)
            ? User.FindFirstValue(ClaimTypes.NameIdentifier)
            : null;

        var ownedOrderCode = buyerId is not null
            ? await db.Orders.AsNoTracking()
                .Where(order =>
                    order.Group.BuyerId == buyerId
                    && (order.Status == OrderStatus.Delivered || order.Status == OrderStatus.Completed)
                    && order.Items.Any(item => item.SkuId == skuId && item.Format == BookFormat.Ebook))
                .OrderByDescending(order => order.PaidAt ?? order.CreatedAt)
                .Select(order => order.Code)
                .FirstOrDefaultAsync(ct)
            : null;

        var hasFullAccess = ownedOrderCode is not null;
        var watermark = hasFullAccess
            ? $"{User.Identity?.Name ?? "Buyer"} · #{ownedOrderCode}"
            : null;
        DateTime? offlineLeaseExpiresAt = hasFullAccess ? DateTime.UtcNow.AddDays(14) : null;

        var allChapters = DemoEditions.GetChapters(row.Title, edition?.Author, edition?.Description);
        const int freePreviewChapters = 2;
        var payloadChapters = allChapters
            .Select((ch, idx) =>
            {
                var locked = !hasFullAccess && idx >= freePreviewChapters;
                return new EbookChapterDto(ch.Number, ch.Title, locked, locked ? [] : ch.Paragraphs);
            })
            .ToArray();

        return new EbookReaderResponse(
            row.Id,
            row.Title,
            edition?.Author ?? "BookHaven",
            edition?.Publisher ?? "BookHaven Digital",
            row.Category,
            row.Name,
            row.Price,
            hasFullAccess,
            allChapters.Count,
            payloadChapters,
            watermark,
            offlineLeaseExpiresAt);
    }

    private static EditionInfo? ResolveEdition(string sellerId, string? demoSeller, BookFormat format, string skuName, string title) =>
        sellerId == demoSeller && format == DemoEditions.Format && skuName == DemoEditions.SkuName
            && DemoEditions.All.FirstOrDefault(edition => edition.Title == title) is { } edition
            ? new EditionInfo(edition.Author, DemoEditions.Publisher, edition.Description, edition.CoverUrl, edition.SourceUrl)
            : null;

    [HttpPost("cart/items")]
    public Task<ActionResult<CartResponse>> Add(AddItem input, CancellationToken ct) =>
        ChangeCart(() => cart.AddAsync(BuyerId, input.SkuId, input.Quantity, ct), ct);

    [HttpPatch("cart/items/{id}")]
    public Task<ActionResult<CartResponse>> Update([Range(1, int.MaxValue)] int id, UpdateItem input, CancellationToken ct) =>
        ChangeCart(() => cart.UpdateQuantityAsync(BuyerId, id, input.Quantity, ct), ct);

    [HttpDelete("cart/items/{id}")]
    public Task<ActionResult<CartResponse>> Remove([Range(1, int.MaxValue)] int id, CancellationToken ct) =>
        ChangeCart(() => cart.RemoveAsync(BuyerId, id, ct), ct);

    [HttpPut("cart/selection")]
    public async Task<ActionResult<CartResponse>> Select(Selection input, CancellationToken ct)
    {
        var ids = input.ItemIds.Distinct().ToArray();
        if (ids.Any(id => id <= 0) || (ids.Length > 0 &&
            await db.CartItems.CountAsync(item => item.BuyerId == BuyerId && ids.Contains(item.Id), ct) != ids.Length))
            return Problem(statusCode: 400, detail: "Có dòng không còn trong giỏ hàng của bạn.");
        return await ChangeCart(() => cart.SetSelectionAsync(BuyerId, ids, ct), ct);
    }

    private async Task<ActionResult<CartResponse>> ChangeCart(Func<Task> change, CancellationToken ct)
    {
        try { await change(); }
        catch (ValidationException ex) { return Problem(statusCode: 400, detail: ex.Message); }
        catch (DbUpdateException ex)
        {
            logger.LogWarning(ex, "Shop cart update failed");
            return Problem(statusCode: 409, detail: "Không thể cập nhật giỏ. Tải lại và thử lại.");
        }
        return await ReadCart(ct);
    }

    private async Task<CartResponse> ReadCart(CancellationToken ct)
    {
        var view = await cart.GetAsync(BuyerId, ct);
        var tokens = antiforgery.GetAndStoreTokens(HttpContext);
        return new CartResponse(view.Shops.SelectMany(shop => shop.Lines).Select(line => new CartItem(
            line.CartItemId, line.Title, line.SkuName, line.Format.ToString(), line.Quantity,
            line.LineTotal, line.CanBuy, line.IsSelected)).ToArray(), view.ItemsTotal, view.AllBuyable,
            tokens.HeaderName!, tokens.RequestToken!, CartService.MaxQuantityPerLine);
    }

    public record CatalogSku(int SkuId, string Title, string Category, string SkuName, string Format, long PriceVnd, bool Available, EditionInfo? Edition);
    public record EditionInfo(string Author, string Publisher, string Description, string CoverUrl, string SourceUrl);
    public record LibraryItem(int SkuId, string Title, string Category, string SkuName, string OrderCode, DateTime PurchasedAt, EditionInfo? Edition);
    public record EbookChapterDto(int Number, string Title, bool Locked, string[] Paragraphs);
    public record EbookReaderResponse(int SkuId, string Title, string Author, string Publisher, string Category, string SkuName, long PriceVnd, bool HasFullAccess, int TotalChapters, EbookChapterDto[] Chapters, string? Watermark, DateTime? OfflineLeaseExpiresAt);
    public record CartItem(int Id, string Title, string SkuName, string Format, int Quantity, long LineTotalVnd, bool CanBuy, bool IsSelected);
    public record CartResponse(CartItem[] Items, long TotalVnd, bool CanCheckout, string CsrfHeader, string CsrfToken, int MaxQuantity);
    public record AddItem([Range(1, int.MaxValue)] int SkuId, [Range(1, CartService.MaxQuantityPerLine)] int Quantity);
    public record UpdateItem([Range(1, CartService.MaxQuantityPerLine)] int Quantity);
    public record Selection([Required] int[] ItemIds);
}

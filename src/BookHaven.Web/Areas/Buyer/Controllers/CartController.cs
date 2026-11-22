using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using BookHaven.Web.Services.Ordering;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BookHaven.Web.Areas.Buyer.Controllers;

/// <summary>BUY-07 Giỏ hàng.</summary>
[Area("Buyer"), Authorize]
public class CartController(CartService cart, ILogger<CartController> logger) : Controller
{
    private string BuyerId => User.FindFirstValue(ClaimTypes.NameIdentifier)!;

    public async Task<IActionResult> Index(CancellationToken ct) => View(await cart.GetAsync(BuyerId, ct));

    /// <summary>Nút "Thêm vào giỏ" trên trang sản phẩm (BUY-05) post về đây.</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Add(int skuId, int quantity = 1, string? returnUrl = null, CancellationToken ct = default)
    {
        try
        {
            await cart.AddAsync(BuyerId, skuId, quantity, ct);
            TempData["Success"] = "Đã thêm vào giỏ hàng.";
        }
        catch (ValidationException ex) { TempData["Error"] = ex.Message; }
        catch (DbUpdateException ex)
        {
            logger.LogWarning(ex, "Add to cart failed for SKU {SkuId}", skuId);
            TempData["Error"] = "Không thể thêm vào giỏ. Thử lại.";
        }
        return Url.IsLocalUrl(returnUrl) ? LocalRedirect(returnUrl) : RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Update(int id, int quantity, CancellationToken ct)
    {
        try { await cart.UpdateQuantityAsync(BuyerId, id, quantity, ct); }
        catch (ValidationException ex) { TempData["Error"] = ex.Message; }
        return RedirectToAction(nameof(Index));
    }

    /// <summary>BUY-07: chọn món cần thanh toán.</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Select(int[]? selected, CancellationToken ct)
    {
        await cart.SetSelectionAsync(BuyerId, selected ?? [], ct);
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Remove(int id, CancellationToken ct)
    {
        await cart.RemoveAsync(BuyerId, id, ct);
        TempData["Success"] = "Đã xóa sản phẩm khỏi giỏ.";
        return RedirectToAction(nameof(Index));
    }
}

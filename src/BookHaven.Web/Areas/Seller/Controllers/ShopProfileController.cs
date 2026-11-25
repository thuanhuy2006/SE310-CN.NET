using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using BookHaven.Web.Models.Accounts;
using BookHaven.Web.Services.Accounts;
using Microsoft.AspNetCore.Mvc;

namespace BookHaven.Web.Areas.Seller.Controllers;

public sealed class SellerShopProfileViewModel
{
    public Shop? Shop { get; init; }
    public required string SellerId { get; init; }
    public required SellerShopUpdateForm Form { get; init; }
}

/// <summary>Quản lý thông tin cửa hàng &amp; tài khoản ngân hàng nhận chi trả trong Seller Center.</summary>
public class ShopProfileController(ShopProfileService shops) : SellerBaseController
{
    private string CurrentSellerId => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var sellerId = CurrentSellerId;
        var shop = await shops.GetByOwnerAsync(sellerId, ct);
        return View(new SellerShopProfileViewModel
        {
            Shop = shop,
            SellerId = sellerId,
            Form = shop is null
                ? new SellerShopUpdateForm()
                : new SellerShopUpdateForm
                {
                    Name = shop.Name,
                    BankName = shop.BankName,
                    BankAccountNumber = shop.BankAccountNumber,
                    BankAccountHolder = shop.BankAccountHolder
                }
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Index([Bind(Prefix = "Form")] SellerShopUpdateForm form, CancellationToken ct)
    {
        var sellerId = CurrentSellerId;
        if (ModelState.IsValid)
        {
            try
            {
                await shops.UpdateApprovedAsync(sellerId, form, ct);
                TempData["Success"] = "Đã cập nhật thông tin cửa hàng và tài khoản nhận chi trả.";
                return RedirectToAction(nameof(Index));
            }
            catch (ValidationException ex)
            {
                ModelState.AddModelError(string.Empty, ex.Message);
            }
        }

        var shop = await shops.GetByOwnerAsync(sellerId, ct);
        return View(new SellerShopProfileViewModel
        {
            Shop = shop,
            SellerId = sellerId,
            Form = form
        });
    }
}

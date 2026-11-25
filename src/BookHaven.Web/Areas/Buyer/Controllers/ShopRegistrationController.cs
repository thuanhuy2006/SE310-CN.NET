using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using BookHaven.Web.Common;
using BookHaven.Web.Models.Accounts;
using BookHaven.Web.Services.Accounts;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BookHaven.Web.Areas.Buyer.Controllers;

public class ShopRegistrationViewModel
{
    public Shop? Shop { get; init; }
    public required ShopApplicationForm Form { get; init; }
    public bool CanSubmit => Shop is null || Shop.Status is ShopStatus.NeedsMoreInfo or ShopStatus.Rejected;
}

/// <summary>SEL-01: người dùng (role Buyer) nộp hồ sơ mở shop và theo dõi trạng thái duyệt.</summary>
public class ShopRegistrationController(ShopProfileService shops, UserManager<ApplicationUser> users,
    SignInManager<ApplicationUser> signIn, ILogger<ShopRegistrationController> logger) : BuyerBaseController
{
    private string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier)!;

    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var shop = await shops.GetByOwnerAsync(UserId, ct);
        if (shop is { Status: ShopStatus.Approved } && !User.IsInRole(Roles.Seller))
        {
            // Admin vừa cấp role Seller nhưng cookie đăng nhập còn role cũ: làm mới cookie
            var user = await users.GetUserAsync(User);
            if (user is not null) await signIn.RefreshSignInAsync(user);
            return RedirectToAction("Index", "Home", new { area = "Seller" });
        }
        return View(new ShopRegistrationViewModel { Shop = shop, Form = ToForm(shop) });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Index([Bind(Prefix = "Form")] ShopApplicationForm form, CancellationToken ct)
    {
        if (ModelState.IsValid)
        {
            try
            {
                await shops.SubmitAsync(UserId, form, ct);
                TempData["Success"] = "Đã gửi hồ sơ. Admin sẽ duyệt trong thời gian sớm nhất.";
                return RedirectToAction(nameof(Index));
            }
            catch (ValidationException ex) { ModelState.AddModelError("", ex.Message); }
            catch (DbUpdateException ex)
            {
                logger.LogWarning(ex, "Nộp hồ sơ shop thất bại cho {UserId}", UserId);
                ModelState.AddModelError("", "Không lưu được hồ sơ. Vui lòng thử lại.");
            }
        }
        var shop = await shops.GetByOwnerAsync(UserId, ct);
        return View(new ShopRegistrationViewModel { Shop = shop, Form = form });
    }

    private static ShopApplicationForm ToForm(Shop? s) => s is null ? new() : new()
    {
        Name = s.Name, BusinessType = s.BusinessType, TaxCode = s.TaxCode,
        BankName = s.BankName, BankAccountNumber = s.BankAccountNumber, BankAccountHolder = s.BankAccountHolder
    };
}
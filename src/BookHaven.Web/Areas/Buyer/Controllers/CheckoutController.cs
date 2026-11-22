using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using BookHaven.Web.Models.Ordering;
using BookHaven.Web.Services.Ordering;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BookHaven.Web.Areas.Buyer.Controllers;

public class CheckoutViewModel
{
    public required CheckoutQuote Quote { get; init; }
    public required CheckoutForm Form { get; init; }
}

/// <summary>BUY-08 Checkout: tách đơn theo người bán, COD hoặc VNPay.</summary>
[Area("Buyer"), Authorize]
public class CheckoutController(CheckoutService checkout, PaymentService payments, ILogger<CheckoutController> logger) : Controller
{
    private string BuyerId => User.FindFirstValue(ClaimTypes.NameIdentifier)!;

    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var quote = await checkout.QuoteAsync(BuyerId, ct);
        if (quote.Orders.Count == 0) return RedirectToAction("Index", "Cart");
        // Địa chỉ: khi có sổ địa chỉ (BUY-09, Hiệp) thì điền sẵn địa chỉ mặc định ở đây.
        var form = new CheckoutForm { PaymentMethod = quote.Cart.HasEbook ? PaymentMethod.VnPay : PaymentMethod.Cod };
        return View(new CheckoutViewModel { Quote = quote, Form = form });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Index([Bind(Prefix = "Form")] CheckoutForm form, CancellationToken ct)
    {
        if (ModelState.IsValid)
        {
            try
            {
                var result = await checkout.PlaceOrderAsync(BuyerId, form, ct);
                if (result.Payment is null)
                {
                    TempData["Success"] = $"Đặt hàng thành công. Mã đơn {result.Group.Code}.";
                    return RedirectToAction("Index", "Orders", new { group = result.Group.Id });
                }
                return Redirect(payments.CreatePaymentUrl(result.Payment, result.Group.Code, ReturnUrl(), RemoteIp()));
            }
            catch (ValidationException ex) { ModelState.AddModelError("", ex.Message); }
            catch (DbUpdateException ex)
            {
                logger.LogWarning(ex, "Checkout failed for {BuyerId}", BuyerId);
                ModelState.AddModelError("", "Không thể đặt hàng do dữ liệu vừa thay đổi. Kiểm tra giỏ hàng rồi thử lại.");
            }
        }
        var quote = await checkout.QuoteAsync(BuyerId, ct);
        if (quote.Orders.Count == 0) return RedirectToAction("Index", "Cart");
        return View(new CheckoutViewModel { Quote = quote, Form = form });
    }

    private string ReturnUrl() => Url.Action("VnPayReturn", "Payment", new { area = "Buyer" }, Request.Scheme)!;
    private System.Net.IPAddress? RemoteIp() => HttpContext.Connection.RemoteIpAddress;
}

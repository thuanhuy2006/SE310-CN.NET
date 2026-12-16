using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using BookHaven.Web.Models.Accounts;
using BookHaven.Web.Services.Accounts;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BookHaven.Web.Areas.Buyer.Controllers;

public class AddressEditViewModel
{
    /// <summary>null = thêm mới.</summary>
    public int? Id { get; init; }
    public required AddressForm Form { get; init; }
    /// <summary>Mở từ trang thanh toán: lưu xong quay lại thanh toán với địa chỉ vừa lưu.</summary>
    public bool FromCheckout { get; init; }
    public bool IsCurrentDefault { get; init; }
}

/// <summary>BUY-09: sổ địa chỉ — lưu nhiều địa chỉ, chọn địa chỉ mặc định, chọn địa chỉ giao cho đơn đang thanh toán.</summary>
public class AddressesController(IAddressService addresses, ILogger<AddressesController> logger) : BuyerBaseController
{
    private string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier)!;

    public async Task<IActionResult> Index(bool fromCheckout = false, CancellationToken ct = default)
    {
        ViewBag.FromCheckout = fromCheckout;
        return View(await addresses.ListAsync(UserId, ct));
    }

    public IActionResult Create(bool fromCheckout = false) =>
        View("Edit", new AddressEditViewModel { Form = new AddressForm(), FromCheckout = fromCheckout });

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Create([Bind(Prefix = "Form")] AddressForm form, bool fromCheckout, CancellationToken ct)
    {
        if (ModelState.IsValid)
        {
            try
            {
                var created = await addresses.CreateAsync(UserId, form, ct);
                if (fromCheckout) return RedirectToAction("Index", "Checkout", new { addressId = created.Id });
                TempData["Success"] = "Đã thêm địa chỉ.";
                return RedirectToAction(nameof(Index));
            }
            catch (ValidationException ex) { ModelState.AddModelError("", ex.Message); }
            catch (DbUpdateException ex) { SaveFailed(ex); }
        }
        return View("Edit", new AddressEditViewModel { Form = form, FromCheckout = fromCheckout });
    }

    public async Task<IActionResult> Edit(int id, bool fromCheckout = false, CancellationToken ct = default)
    {
        var address = await addresses.GetAsync(UserId, id, ct);
        if (address is null) return NotFound();
        return View(new AddressEditViewModel
        {
            Id = id, Form = ToForm(address), FromCheckout = fromCheckout, IsCurrentDefault = address.IsDefault
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int id, [Bind(Prefix = "Form")] AddressForm form, bool fromCheckout, CancellationToken ct)
    {
        if (ModelState.IsValid)
        {
            try
            {
                if (!await addresses.UpdateAsync(UserId, id, form, ct)) return NotFound();
                if (fromCheckout) return RedirectToAction("Index", "Checkout", new { addressId = id });
                TempData["Success"] = "Đã cập nhật địa chỉ.";
                return RedirectToAction(nameof(Index));
            }
            catch (ValidationException ex) { ModelState.AddModelError("", ex.Message); }
            catch (DbUpdateException ex) { SaveFailed(ex); }
        }
        var current = await addresses.GetAsync(UserId, id, ct);
        if (current is null) return NotFound();
        return View(new AddressEditViewModel { Id = id, Form = form, FromCheckout = fromCheckout, IsCurrentDefault = current.IsDefault });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SetDefault(int id, bool fromCheckout, CancellationToken ct)
    {
        if (!await addresses.SetDefaultAsync(UserId, id, ct)) return NotFound();
        TempData["Success"] = "Đã đặt làm địa chỉ mặc định.";
        return BackToIndex(fromCheckout);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id, bool fromCheckout, CancellationToken ct)
    {
        if (!await addresses.DeleteAsync(UserId, id, ct)) return NotFound();
        TempData["Success"] = "Đã xóa địa chỉ.";
        return BackToIndex(fromCheckout);
    }

    private RedirectToActionResult BackToIndex(bool fromCheckout) =>
        RedirectToAction(nameof(Index), new { fromCheckout = fromCheckout ? true : (bool?)null });

    private void SaveFailed(DbUpdateException ex)
    {
        logger.LogWarning(ex, "Lưu địa chỉ thất bại cho {UserId}", UserId);
        ModelState.AddModelError("", "Không lưu được địa chỉ. Vui lòng thử lại.");
    }

    private static AddressForm ToForm(Address a) => new()
    {
        RecipientName = a.RecipientName, Phone = a.Phone, Province = a.Province,
        Ward = a.Ward, Street = a.Street, IsDefault = a.IsDefault
    };
}

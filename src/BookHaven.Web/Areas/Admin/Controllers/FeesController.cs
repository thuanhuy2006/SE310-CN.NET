using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Security.Claims;
using BookHaven.Web.Data;
using BookHaven.Web.Models;
using BookHaven.Web.Models.Ordering;
using BookHaven.Web.Services.Ordering;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BookHaven.Web.Areas.Admin.Controllers;

public class FeesViewModel
{
    public required FeeVersionForm Form { get; init; }
    public required IReadOnlyList<Category> Categories { get; init; }
    public required IReadOnlyList<FeeVersion> History { get; init; }
}

/// <summary>ADM-06 Cấu hình phí: % hoa hồng theo danh mục và % phí thanh toán; mức phí được lưu vào đơn lúc đặt.</summary>
[Area("Admin"), Authorize(Roles = "Admin")]
public class FeesController(ApplicationDbContext db, FeeService fees, ILogger<FeesController> logger) : Controller
{
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var current = await fees.GetScheduleAsync(ct: ct);
        var categories = await LoadCategoriesAsync(ct);
        var history = await fees.ListAsync(ct);
        var currentRates = history.FirstOrDefault(x => x.Id == current.VersionId)?.CategoryRates.ToDictionary(x => x.CategoryId, x => x.Percent) ?? [];
        var form = new FeeVersionForm
        {
            DefaultCommissionPercent = current.DefaultCommissionPercent,
            PaymentFeePercent = current.PaymentFeePercent,
            CategoryPercents = categories.ToDictionary(c => c.Id, c => currentRates.TryGetValue(c.Id, out var r) ? r : (decimal?)null)
        };
        return View(new FeesViewModel { Form = form, Categories = categories, History = history });
    }

    [HttpPost, ActionName("Index"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Save(CancellationToken ct)
    {
        var form = ParseForm(Request.Form);
        if (ModelState.IsValid)
        {
            try
            {
                await fees.SaveAsync(form, User.FindFirstValue(ClaimTypes.NameIdentifier), ct);
                TempData["Success"] = "Đã lưu cấu hình phí. Mức phí mới áp dụng cho đơn đặt từ bây giờ; đơn đã đặt giữ mức phí cũ.";
                return RedirectToAction(nameof(Index));
            }
            catch (ValidationException ex) { ModelState.AddModelError("", ex.Message); }
            catch (DbUpdateException ex)
            {
                logger.LogWarning(ex, "Fee settings save failed");
                ModelState.AddModelError("", "Không thể lưu cấu hình phí. Tải lại trang rồi thử lại.");
            }
        }
        return View(new FeesViewModel { Form = form, Categories = await LoadCategoriesAsync(ct), History = await fees.ListAsync(ct) });
    }

    /// <summary>
    /// Input type="number" luôn gửi số dạng "2.5" (invariant), còn model binder mặc định đọc theo culture máy chủ
    /// (vi-VN hiểu "2.5" là 25). Vì vậy đọc form thủ công bằng InvariantCulture.
    /// </summary>
    private FeeVersionForm ParseForm(IFormCollection values)
    {
        decimal? Read(string key, string label, bool required)
        {
            var raw = values[key].ToString().Trim();
            if (raw.Length == 0)
            {
                if (required) ModelState.AddModelError(key, $"Nhập {label}.");
                return null;
            }
            if (decimal.TryParse(raw, NumberStyles.Number, CultureInfo.InvariantCulture, out var value)) return value;
            ModelState.AddModelError(key, $"{label} không phải là số hợp lệ.");
            return null;
        }
        var form = new FeeVersionForm
        {
            DefaultCommissionPercent = Read("Form.DefaultCommissionPercent", "hoa hồng mặc định", true) ?? 0,
            PaymentFeePercent = Read("Form.PaymentFeePercent", "phí thanh toán", true) ?? 0
        };
        const string prefix = "Form.CategoryPercents[";
        foreach (var key in values.Keys.Where(k => k.StartsWith(prefix, StringComparison.Ordinal) && k.EndsWith(']')))
            if (int.TryParse(key[prefix.Length..^1], out var categoryId))
                form.CategoryPercents[categoryId] = Read(key, "hoa hồng thể loại", false);
        return form;
    }

    /// <summary>Cấp 1 trước, cấp 2 ngay sau cha.</summary>
    private async Task<List<Category>> LoadCategoriesAsync(CancellationToken ct)
    {
        var all = await db.Categories.AsNoTracking().OrderBy(x => x.Name).ToListAsync(ct);
        return all.Where(x => x.ParentId == null)
            .SelectMany(root => new[] { root }.Concat(all.Where(x => x.ParentId == root.Id)))
            .ToList();
    }
}

using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using BookHaven.Web.Models.Accounts;
using BookHaven.Web.Services.Accounts;
using Microsoft.AspNetCore.Mvc;

namespace BookHaven.Web.Areas.Admin.Controllers;

/// <summary>ADM-01: Admin duyệt / yêu cầu bổ sung / từ chối hồ sơ seller kèm lý do.</summary>
public class SellerApprovalsController(ShopProfileService shops, ShopDocumentStore documents) : AdminBaseController
{
    private string AdminId => User.FindFirstValue(ClaimTypes.NameIdentifier)!;

    public async Task<IActionResult> Index(ShopStatus? status, bool all = false, CancellationToken ct = default)
    {
        if (!all && status is null) status = ShopStatus.Pending;
        ViewBag.Status = all ? null : status;
        return View(await shops.ListAsync(all ? null : status, ct));
    }

    public async Task<IActionResult> Details(int id, CancellationToken ct)
    {
        var shop = await shops.GetAsync(id, ct);
        return shop is null ? NotFound() : View(shop);
    }

    /// <summary>Ảnh giấy tờ — chỉ Admin (NFR-08), trả qua controller vì tệp nằm ngoài wwwroot.</summary>
    public async Task<IActionResult> Document(int id, CancellationToken ct)
    {
        var shop = await shops.GetAsync(id, ct);
        return documents.Open(shop?.DocumentPath) is { } file ? PhysicalFile(file.Path, file.ContentType) : NotFound();
    }

    [HttpPost, ValidateAntiForgeryToken]
    public Task<IActionResult> Approve(int id, CancellationToken ct) =>
        Run(id, () => shops.ApproveAsync(id, AdminId, ct), "Đã duyệt hồ sơ. Tài khoản đã có quyền Seller.");

    [HttpPost, ValidateAntiForgeryToken]
    public Task<IActionResult> RequestMoreInfo(int id, string? note, CancellationToken ct) =>
        Run(id, () => shops.RequestMoreInfoAsync(id, AdminId, note, ct), "Đã yêu cầu người bán bổ sung hồ sơ.");

    [HttpPost, ValidateAntiForgeryToken]
    public Task<IActionResult> Reject(int id, string? note, CancellationToken ct) =>
        Run(id, () => shops.RejectAsync(id, AdminId, note, ct), "Đã từ chối hồ sơ.");

    private async Task<IActionResult> Run(int id, Func<Task> action, string success)
    {
        try { await action(); TempData["Success"] = success; }
        catch (ValidationException ex) { TempData["Error"] = ex.Message; }
        return RedirectToAction(nameof(Details), new { id });
    }
}
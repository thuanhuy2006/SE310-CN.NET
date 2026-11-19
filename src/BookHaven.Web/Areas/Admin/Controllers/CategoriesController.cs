using System.ComponentModel.DataAnnotations;
using BookHaven.Web.Data;
using BookHaven.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace BookHaven.Web.Areas.Admin.Controllers;

[Area("Admin"), Authorize(Roles = "Admin")]
public class CategoriesController(ApplicationDbContext db, CategoryStore store, ILogger<CategoriesController> logger) : Controller
{
    public async Task<IActionResult> Index() => View(await db.Categories.AsNoTracking().OrderBy(x => x.Name).ToListAsync());

    [HttpGet]
    public async Task<IActionResult> Edit(int? id)
    {
        var category = id is null ? null : await db.Categories.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id);
        if (id is not null && category is null) return NotFound();
        await LoadParents(id ?? 0);
        return View(new CategoryForm { Id = category?.Id ?? 0, Name = category?.Name ?? "", ParentId = category?.ParentId, Version = category?.Version ?? 0 });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int? id, CategoryForm form)
    {
        if ((id ?? 0) != form.Id || form.Id < 0) return BadRequest();
        if (ModelState.IsValid)
        {
            try
            {
                await store.SaveAsync(form);
                TempData["Success"] = "Đã lưu thể loại.";
                return RedirectToAction(nameof(Index));
            }
            catch (ValidationException ex) { ModelState.AddModelError("", ex.Message); }
            catch (DbUpdateException ex)
            {
                logger.LogWarning(ex, "Category save failed for {Id}", form.Id);
                ModelState.AddModelError("", "Không thể lưu: dữ liệu trùng hoặc vừa thay đổi. Hãy tải lại trang.");
            }
        }
        await LoadParents(form.Id);
        return View(form);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id, int version)
    {
        try { await store.DeleteAsync(id, version); TempData["Success"] = "Đã xóa thể loại."; }
        catch (ValidationException ex) { TempData["Error"] = ex.Message; }
        catch (DbUpdateException ex)
        {
            logger.LogWarning(ex, "Category delete failed for {Id}", id);
            TempData["Error"] = "Không thể xóa: thể loại đang được sử dụng hoặc vừa thay đổi.";
        }
        return RedirectToAction(nameof(Index));
    }

    private async Task LoadParents(int id) => ViewBag.Parents = new SelectList(
        await db.Categories.AsNoTracking().Where(x => x.ParentId == null && x.Id != id).OrderBy(x => x.Name).ToListAsync(), "Id", "Name");
}

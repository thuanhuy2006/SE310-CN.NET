using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using BookHaven.Web.Areas.Buyer.Controllers;
using BookHaven.Web.Data;
using BookHaven.Web.Models.Accounts;
using BookHaven.Web.Services.Accounts;
using BookHaven.Web.Services.Catalog;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace BookHaven.Web.Areas.Seller.Controllers;

public sealed class SellerProductsIndexViewModel
{
    public required SellerProductFilter Filter { get; init; }
    public required SellerProductListResult Result { get; init; }
    public required List<SelectListItem> CategoryOptions { get; init; }
}

public sealed class SellerProductCreateViewModel
{
    public required SellerProductCreateForm Form { get; init; }
    public required List<SelectListItem> CategoryOptions { get; init; }
}

public sealed class SellerProductEditViewModel
{
    public required SellerProductDetail Detail { get; init; }
    public required SellerProductEditForm Form { get; init; }
    public required SellerSkuForm NewSku { get; init; }
    public required List<SelectListItem> CategoryOptions { get; init; }
}

/// <summary>SEL-02 &amp; SEL-11: Quản lý sách, phiên bản SKU, tệp PDF ebook, giá bán và tồn kho của Seller.</summary>
public class ProductsController(ApplicationDbContext db, ISellerCatalogService catalog, IBookCoverStore covers, IEbookFileStore ebookFiles, NotificationCenter notifier) : SellerBaseController
{
    /// <summary>Lớn hơn giới hạn ảnh bìa (2 MB) để ảnh quá cỡ vẫn tới được action và báo lỗi rõ, không mất nội dung đã nhập.</summary>
    private const long MaxCoverRequestBytes = 28 * 1024 * 1024;

    private string CurrentSellerId => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";

    [HttpGet]
    public async Task<IActionResult> Index([FromQuery] SellerProductFilter filter, CancellationToken ct)
    {
        var result = await catalog.ListAsync(CurrentSellerId, filter, ct);
        var categories = await db.Categories.AsNoTracking().ToListAsync(ct);
        return View(new SellerProductsIndexViewModel
        {
            Filter = filter,
            Result = result,
            CategoryOptions = CatalogController.BuildCategoryOptions(categories, filter.CategoryId)
        });
    }

    [HttpGet]
    public async Task<IActionResult> Create(CancellationToken ct)
    {
        var categories = await db.Categories.AsNoTracking().ToListAsync(ct);
        var firstCategoryId = categories.OrderBy(c => c.ParentId != null).ThenBy(c => c.Name).FirstOrDefault()?.Id ?? 0;
        return View(new SellerProductCreateViewModel
        {
            Form = new SellerProductCreateForm { CategoryId = firstCategoryId },
            CategoryOptions = BuildRequiredCategoryOptions(categories, firstCategoryId)
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    [RequestSizeLimit(MaxCoverRequestBytes)]
    public async Task<IActionResult> Create([Bind(Prefix = "Form")] SellerProductCreateForm form, IFormFile? coverFile, CancellationToken ct)
    {
        if (!form.IncludePhysical)
        {
            ModelState.Remove("Form.PhysicalSkuName");
            ModelState.Remove("Form.PhysicalPrice");
            ModelState.Remove("Form.PhysicalStock");
        }
        if (!form.IncludeEbook)
        {
            ModelState.Remove("Form.EbookSkuName");
            ModelState.Remove("Form.EbookPrice");
        }

        if (ModelState.IsValid)
        {
            string? savedCover = null;
            try
            {
                // UI-02: kiểm tra + lưu ảnh bìa trước, để ảnh sai thì không tạo sách.
                if (coverFile is { Length: > 0 })
                    savedCover = await covers.SaveAsync(BookCoverUpload.From(coverFile), ct);
                var id = await catalog.CreateAsync(CurrentSellerId, form, ct);
                if (savedCover is not null)
                    await catalog.SetCoverAsync(CurrentSellerId, id, savedCover, ct);
                await NotifyAdminsPendingAsync(id, form.Title.Trim(), resubmitted: false, ct);   // ADM-02
                TempData["Success"] = $"Đã thêm sách \"{form.Title.Trim()}\". Sách sẽ hiển thị sau khi quản trị viên duyệt.";
                return RedirectToAction(nameof(Edit), new { id });
            }
            catch (ValidationException ex)
            {
                covers.Delete(savedCover);
                ModelState.AddModelError(string.Empty, ex.Message);
            }
        }

        var categories = await db.Categories.AsNoTracking().ToListAsync(ct);
        return View(new SellerProductCreateViewModel
        {
            Form = form,
            CategoryOptions = BuildRequiredCategoryOptions(categories, form.CategoryId)
        });
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int id, CancellationToken ct)
    {
        var detail = await catalog.GetAsync(CurrentSellerId, id, ct);
        if (detail is null) return NotFound();

        var categories = await db.Categories.AsNoTracking().ToListAsync(ct);
        return View(new SellerProductEditViewModel
        {
            Detail = detail,
            Form = new SellerProductEditForm
            {
                Id = detail.Id,
                Title = detail.Title,
                CategoryId = detail.CategoryId,
                IsPublished = detail.IsPublished,
                Details = new SellerBookDetails
                {
                    Author = detail.Author,
                    Publisher = detail.Publisher,
                    PublishYear = detail.PublishYear,
                    PageCount = detail.PageCount,
                    Isbn = detail.Isbn,
                    Description = detail.Description
                }
            },
            NewSku = new SellerSkuForm { Stock = 10 },
            CategoryOptions = BuildRequiredCategoryOptions(categories, detail.CategoryId)
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    [RequestSizeLimit(MaxCoverRequestBytes)]
    public async Task<IActionResult> Edit([Bind(Prefix = "Form")] SellerProductEditForm form, IFormFile? coverFile, CancellationToken ct)
    {
        if (ModelState.IsValid)
        {
            string? savedCover = null;
            try
            {
                if (coverFile is { Length: > 0 })
                    savedCover = await covers.SaveAsync(BookCoverUpload.From(coverFile), ct);
                var resubmitted = await catalog.UpdateAsync(CurrentSellerId, form, ct);
                // UI-02: ảnh mới thay ảnh cũ; hoặc seller chọn "Xóa ảnh bìa". Tệp cũ chỉ bị xóa sau khi lưu xong.
                if (savedCover is not null)
                    covers.Delete(await catalog.SetCoverAsync(CurrentSellerId, form.Id, savedCover, ct));
                else if (form.RemoveCover)
                    covers.Delete(await catalog.SetCoverAsync(CurrentSellerId, form.Id, null, ct));
                if (resubmitted) await NotifyAdminsPendingAsync(form.Id, form.Title.Trim(), resubmitted: true, ct);   // ADM-02
                TempData["Success"] = resubmitted
                    ? $"Đã lưu thay đổi và gửi lại sách \"{form.Title.Trim()}\" cho quản trị viên duyệt."
                    : $"Đã lưu thay đổi cho sách \"{form.Title.Trim()}\".";
                return RedirectToAction(nameof(Edit), new { id = form.Id });
            }
            catch (ValidationException ex)
            {
                covers.Delete(savedCover);
                ModelState.AddModelError(string.Empty, ex.Message);
            }
        }

        var detail = await catalog.GetAsync(CurrentSellerId, form.Id, ct);
        if (detail is null) return NotFound();
        var categories = await db.Categories.AsNoTracking().ToListAsync(ct);
        return View(new SellerProductEditViewModel
        {
            Detail = detail,
            Form = form,
            NewSku = new SellerSkuForm { Stock = 10 },
            CategoryOptions = BuildRequiredCategoryOptions(categories, form.CategoryId)
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> TogglePublish(int id, string? returnUrl, CancellationToken ct)
    {
        try
        {
            var published = await catalog.TogglePublishAsync(CurrentSellerId, id, ct);
            // ADM-02: bật hiển thị sách chưa duyệt thì nói rõ sách chỉ hiện sau khi được duyệt.
            var approved = (await catalog.GetAsync(CurrentSellerId, id, ct))?.ModerationStatus == Models.Catalog.ModerationStatus.Approved;
            TempData["Success"] = !published ? "Đã ẩn sách khỏi gian hàng."
                : approved ? "Đã chuyển sách sang trạng thái Đang bán." : "Đã bật hiển thị. Sách sẽ hiện trên sàn sau khi quản trị viên duyệt.";
        }
        catch (ValidationException ex)
        {
            TempData["Error"] = ex.Message;
        }
        return !string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl)
            ? Redirect(returnUrl)
            : RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id, CancellationToken ct)
    {
        try
        {
            var cover = (await catalog.GetAsync(CurrentSellerId, id, ct))?.CoverImagePath;
            var storedEbooks = await catalog.GetEbookStoredFilesAsync(CurrentSellerId, id, null, ct);
            await catalog.DeleteProductAsync(CurrentSellerId, id, ct);
            covers.Delete(cover);   // UI-02: dọn ảnh bìa của sách đã xóa
            foreach (var name in storedEbooks) ebookFiles.Delete(name);
            TempData["Success"] = "Đã xóa sách thành công.";
            return RedirectToAction(nameof(Index));
        }
        catch (ValidationException ex)
        {
            TempData["Error"] = ex.Message;
            return RedirectToAction(nameof(Index));
        }
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> AddSku(int productId, [Bind(Prefix = "NewSku")] SellerSkuForm form, CancellationToken ct)
    {
        try
        {
            EnsureValidForm();
            await catalog.AddSkuAsync(CurrentSellerId, productId, form, ct);
            TempData["Success"] = $"Đã thêm phiên bản \"{form.Name.Trim()}\".";
        }
        catch (ValidationException ex)
        {
            TempData["Error"] = ex.Message;
        }
        return RedirectToAction(nameof(Edit), new { id = productId });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateSku(int productId, int skuId, SellerSkuForm form, CancellationToken ct)
    {
        try
        {
            EnsureValidForm();
            var storedToDelete = form.Format == Models.Catalog.BookFormat.Physical
                ? await catalog.GetEbookStoredFilesAsync(CurrentSellerId, productId, skuId, ct)
                : [];
            await catalog.UpdateSkuAsync(CurrentSellerId, productId, skuId, form, ct);
            foreach (var name in storedToDelete) ebookFiles.Delete(name);
            TempData["Success"] = $"Đã cập nhật phiên bản \"{form.Name.Trim()}\".";
        }
        catch (ValidationException ex)
        {
            TempData["Error"] = ex.Message;
        }
        return RedirectToAction(nameof(Edit), new { id = productId });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> QuickStock(int skuId, int? stock, int? originalStock, string? returnUrl, CancellationToken ct)
    {
        try
        {
            if (stock is not int quantity) throw new ValidationException("Nhập tồn kho từ 0 đến 100.000.");
            await catalog.QuickUpdateStockAsync(CurrentSellerId, skuId, quantity, ct, originalStock);
            TempData["Success"] = $"Đã cập nhật tồn kho SKU #{skuId} thành {stock}.";
        }
        catch (ValidationException ex)
        {
            TempData["Error"] = ex.Message;
        }
        return !string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl)
            ? Redirect(returnUrl)
            : RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteSku(int productId, int skuId, CancellationToken ct)
    {
        try
        {
            var storedEbooks = await catalog.GetEbookStoredFilesAsync(CurrentSellerId, productId, skuId, ct);
            await catalog.DeleteSkuAsync(CurrentSellerId, productId, skuId, ct);
            foreach (var name in storedEbooks) ebookFiles.Delete(name);
            TempData["Success"] = "Đã xóa phiên bản SKU.";
        }
        catch (ValidationException ex)
        {
            TempData["Error"] = ex.Message;
        }
        return RedirectToAction(nameof(Edit), new { id = productId });
    }

    [HttpPost, ValidateAntiForgeryToken]
    [RequestSizeLimit(28 * 1024 * 1024)]
    [RequestFormLimits(MultipartBodyLengthLimit = 28 * 1024 * 1024)]
    public async Task<IActionResult> UploadEbook(int productId, int skuId, IFormFile? pdfFile, IFormFile? licenseFile, CancellationToken ct)
    {
        if (pdfFile is not { Length: > 0 })
        {
            TempData["Error"] = "Vui lòng chọn tệp PDF ebook (tối đa 20 MB).";
            return RedirectToAction(nameof(Edit), new { id = productId });
        }

        string? savedPdf = null;
        string? savedLicense = null;
        try
        {
            var hasExisting = await catalog.HasEbookFileAsync(CurrentSellerId, productId, skuId, ct);
            if (!hasExisting && licenseFile is not { Length: > 0 })
                throw new ValidationException("Lần đầu tải tệp ebook cần kèm ảnh giấy tờ quyền phân phối (JPG, PNG hoặc WEBP).");

            var pdf = await ebookFiles.SavePdfAsync(EbookUpload.From(pdfFile), ct);
            savedPdf = pdf.StoredName;
            if (licenseFile is { Length: > 0 })
                savedLicense = await ebookFiles.SaveLicenseImageAsync(EbookUpload.From(licenseFile), ct);

            var outcome = await catalog.SetEbookFileAsync(CurrentSellerId, productId, skuId, pdf.StoredName, pdf.OriginalName, pdf.SizeBytes, savedLicense, ct);
            ebookFiles.Delete(outcome.OldPdfName);
            ebookFiles.Delete(outcome.OldLicenseImageName);

            if (outcome.SentToReview)
                await NotifyAdminsPendingAsync(productId, outcome.ProductTitle, resubmitted: true, ct, "có tệp ebook mới");

            TempData["Success"] = outcome.SentToReview
                ? $"Đã tải tệp \"{pdf.OriginalName}\". Sách được đưa về trạng thái chờ quản trị viên duyệt lại."
                : $"Đã tải tệp \"{pdf.OriginalName}\" cho phiên bản ebook.";
        }
        catch (ValidationException ex)
        {
            ebookFiles.Delete(savedPdf);
            ebookFiles.Delete(savedLicense);
            TempData["Error"] = ex.Message;
        }

        return RedirectToAction(nameof(Edit), new { id = productId });
    }

    /// <summary>Các form SKU chuyển hướng sau khi lưu nên báo lỗi nhập liệu đầu tiên qua TempData.</summary>
    private void EnsureValidForm()
    {
        if (ModelState.IsValid) return;
        var message = ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage).FirstOrDefault(m => !string.IsNullOrWhiteSpace(m));
        throw new ValidationException(message ?? "Thông tin phiên bản không hợp lệ.");
    }

    /// <summary>ADM-02: báo Admin có sách chờ duyệt (sách mới hoặc sách bị từ chối đã sửa lại). Lỗi thông báo không làm hỏng thao tác.</summary>
    private Task NotifyAdminsPendingAsync(int productId, string title, bool resubmitted, CancellationToken ct,
        string resubmitReason = "đã được người bán sửa lại sau khi bị từ chối") =>
        notifier.TryAsync(c => c.NotifyAdminsAsync(NotificationType.AdminProductSubmitted, productId,
            resubmitted ? "Sách chờ duyệt lại" : "Sách mới chờ duyệt",
            $"\"{title}\" {(resubmitted ? resubmitReason : "vừa được đăng")} và đang chờ duyệt.",
            Url.Action("Details", "ProductApprovals", new { area = "Admin", id = productId }), ct), "sách chờ duyệt");

    private static List<SelectListItem> BuildRequiredCategoryOptions(IReadOnlyList<Models.Category> categories, int selectedId)
    {
        var items = new List<SelectListItem>();
        foreach (var top in categories.Where(c => c.ParentId is null).OrderBy(c => c.Name))
        {
            items.Add(new SelectListItem(top.Name, top.Id.ToString(), selectedId == top.Id));
            foreach (var child in categories.Where(c => c.ParentId == top.Id).OrderBy(c => c.Name))
                items.Add(new SelectListItem("— " + child.Name, child.Id.ToString(), selectedId == child.Id));
        }
        return items;
    }
}

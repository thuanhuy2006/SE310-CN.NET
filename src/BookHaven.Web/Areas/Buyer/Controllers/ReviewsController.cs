using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using BookHaven.Web.Services.Storefront;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BookHaven.Web.Areas.Buyer.Controllers;

public record ReviewsIndexViewModel(IReadOnlyList<ReviewableItem> Eligible, IReadOnlyList<ReviewRecord> MyReviews);

public class ReviewForm
{
    public int OrderId { get; set; }
    public int ProductId { get; set; }
    [Range(1, 5, ErrorMessage = "Vui lòng chọn số sao từ 1 đến 5.")]
    public int Rating { get; set; }
    [StringLength(2000, ErrorMessage = "Nhận xét tối đa 2000 ký tự.")]
    public string? Comment { get; set; }
}

/// <summary>BUY-12: đánh giá sản phẩm sau khi nhận hàng (BR-13).</summary>
public class ReviewsController(IReviewService reviews, ILogger<ReviewsController> logger) : BuyerBaseController
{
    private string BuyerId => User.FindFirstValue(ClaimTypes.NameIdentifier)!;

    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var eligible = await reviews.GetEligibleItemsAsync(BuyerId, ct);
        var mine = await reviews.GetMyReviewsAsync(BuyerId, ct);
        return View(new ReviewsIndexViewModel(eligible, mine));
    }

    [HttpGet]
    public async Task<IActionResult> Create(int orderId, int productId, CancellationToken ct)
    {
        var item = (await reviews.GetEligibleItemsAsync(BuyerId, ct))
            .SingleOrDefault(x => x.OrderId == orderId && x.ProductId == productId);
        if (item is null)
        {
            TempData["Error"] = "Sản phẩm này không (còn) đủ điều kiện đánh giá.";
            return RedirectToAction(nameof(Index));
        }
        ViewBag.ProductTitle = item.ProductTitle;
        return View(new ReviewForm { OrderId = orderId, ProductId = productId, Rating = 5 });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(ReviewForm form, CancellationToken ct)
    {
        if (ModelState.IsValid)
        {
            try
            {
                await reviews.SubmitAsync(BuyerId, form.OrderId, form.ProductId, form.Rating, form.Comment, ct);
                TempData["Success"] = "Đã gửi đánh giá. Cảm ơn bạn!";
                return RedirectToAction(nameof(Index));
            }
            catch (ValidationException ex) { ModelState.AddModelError("", ex.Message); }
            catch (DbUpdateException ex)
            {
                logger.LogWarning(ex, "Review submit failed for order {OrderId} product {ProductId}", form.OrderId, form.ProductId);
                ModelState.AddModelError("", "Không thể lưu đánh giá. Thử lại.");
            }
        }
        var item = (await reviews.GetEligibleItemsAsync(BuyerId, ct))
            .SingleOrDefault(x => x.OrderId == form.OrderId && x.ProductId == form.ProductId);
        ViewBag.ProductTitle = item?.ProductTitle ?? "";
        return View(form);
    }
}

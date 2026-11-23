using BookHaven.Web.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BookHaven.Web.Areas.Buyer.Controllers;

/// <summary>
/// TẠM THỜI — danh sách SKU tối thiểu để demo thêm vào giỏ trước khi có trang chủ/trang sản phẩm
/// (BUY-02, BUY-05 của Tài và Thắng). Xóa khi các trang đó merge.
/// </summary>
[Area("Buyer")]
public class CatalogController(ApplicationDbContext db) : Controller
{
    public async Task<IActionResult> Index(CancellationToken ct) => View(await db.Skus.AsNoTracking()
        .Include(x => x.Product)
        .Where(x => x.Product.IsPublished)
        .OrderBy(x => x.Product.Title).ThenBy(x => x.Id)
        .ToListAsync(ct));
}

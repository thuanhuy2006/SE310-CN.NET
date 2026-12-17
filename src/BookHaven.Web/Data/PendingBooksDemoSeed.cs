using BookHaven.Web.Models.Catalog;
using BookHaven.Web.Services.Storefront;
using Microsoft.EntityFrameworkCore;

namespace BookHaven.Web.Data;

/// <summary>
/// ADM-02 demo: 3 sách "Chờ duyệt" của Shop Test (seller.test@) để Admin thử Duyệt / Từ chối ngay khi mở demo.
/// Thứ tự gọi: SAU khi tạo đơn mẫu (SqlDemoSeed.AddOrdersAsync chọn sách để đặt hàng)
/// và TRƯỚC EbookDemoSeed (để bản ebook có tệp PDF mẫu, Admin xem được khi duyệt).
/// Nhận diện theo tên sách + seller nên chạy lại không tạo trùng. Đây là sách giả lập, không phải sách thật.
/// </summary>
public static class PendingBooksDemoSeed
{
    private const string Author = "Tác giả mẫu";

    private static readonly (string Title, string Description, bool WithEbook)[] Books =
    [
        ("Gió mùa trên cao nguyên", "Sách giả lập để demo kiểm duyệt. Có bản sách giấy và bản ebook PDF mẫu.", true),
        ("Nhật ký người làm vườn", "Sách giả lập để demo kiểm duyệt. Chỉ có bản sách giấy.", false),
        ("Sổ tay lập trình viên mới", "Sách giả lập để demo kiểm duyệt. Chỉ có bản sách giấy.", false)
    ];

    public static async Task InitializeAsync(IServiceProvider services)
    {
        var db = services.GetRequiredService<ApplicationDbContext>();
        var sellerId = await db.Users.Where(u => u.Email == AccountsDemoSeed.TestSellerEmail)
            .Select(u => u.Id).SingleOrDefaultAsync();
        if (sellerId is null) return;   // chưa có seller.test (chạy không có mật khẩu Admin)

        var categoryId = await db.Categories.Where(c => c.ParentId != null).OrderBy(c => c.Id)
                .Select(c => (int?)c.Id).FirstOrDefaultAsync()
            ?? await db.Categories.OrderBy(c => c.Id).Select(c => (int?)c.Id).FirstOrDefaultAsync();
        if (categoryId is null) return;

        var existing = await db.Products.Where(p => p.SellerId == sellerId).Select(p => p.Title).ToListAsync();
        var now = DateTime.UtcNow;
        foreach (var (title, description, withEbook) in Books)
        {
            if (existing.Contains(title)) continue;
            var skus = new List<Sku> { new() { Name = "Bìa mềm", Format = BookFormat.Physical, Price = 89_000, Stock = 15 } };
            if (withEbook) skus.Add(new Sku { Name = "Ebook PDF", Format = BookFormat.Ebook, Price = 49_000 });
            db.Products.Add(new Product
            {
                Title = title, NormalizedTitle = VietnameseSearch.Normalize(title),
                Author = Author, NormalizedAuthor = VietnameseSearch.Normalize(Author),
                Description = description, CategoryId = categoryId.Value, SellerId = sellerId,
                CreatedAt = now, IsPublished = true, ModerationStatus = ModerationStatus.Pending, Skus = skus
            });
        }
        await db.SaveChangesAsync();
    }
}

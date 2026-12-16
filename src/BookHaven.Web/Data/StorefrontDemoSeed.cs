using BookHaven.Web.Models.Ordering;
using BookHaven.Web.Models.Storefront;
using BookHaven.Web.Services.Storefront;
using Microsoft.EntityFrameworkCore;

namespace BookHaven.Web.Data;

/// <summary>
/// Dữ liệu demo cho storefront (Development, SQLite hoặc lệnh seed SQL). Mỗi nhánh seed tự kiểm tra rỗng trước khi
/// thêm nên chạy lại start.ps1 trên database demo cũ không bị lỗi hay thêm trùng.
/// </summary>
public static class StorefrontDemoSeed
{
    public static async Task InitializeAsync(IServiceProvider services, IConfiguration configuration)
    {
        var db = services.GetRequiredService<ApplicationDbContext>();

        await BackfillProductFieldsAsync(db);
        await SeedBannersAsync(db);
        await SeedStaticPagesAsync(db);
        await SeedFeaturedAsync(db);
        await SeedSampleReviewAsync(db);
    }

    /// <summary>Phòng trường hợp Product được tạo trước khi 4 cột của Tài tồn tại (hoặc SEL-02 sau này quên set NormalizedTitle/CreatedAt).</summary>
    private static async Task BackfillProductFieldsAsync(ApplicationDbContext db)
    {
        var missingNormalized = await db.Products.Where(p => p.NormalizedTitle == "").ToListAsync();
        foreach (var product in missingNormalized)
            product.NormalizedTitle = VietnameseSearch.Normalize(product.Title);

        var missingCreatedAt = await db.Products.Where(p => p.CreatedAt == default).OrderBy(p => p.Id).ToListAsync();
        var now = DateTime.UtcNow;
        for (var i = 0; i < missingCreatedAt.Count; i++)
            missingCreatedAt[i].CreatedAt = now.AddDays(-(missingCreatedAt.Count - i));

        if (missingNormalized.Count > 0 || missingCreatedAt.Count > 0)
            await db.SaveChangesAsync();
    }

    private static async Task SeedBannersAsync(ApplicationDbContext db)
    {
        if (await db.Banners.AnyAsync()) return;
        var now = DateTime.UtcNow;
        db.Banners.AddRange(
            new Banner { Title = "Chào mừng đến BookHaven", ImagePath = "/uploads/banners/placeholder-1.svg", DisplayOrder = 0, IsActive = true, CreatedAt = now, UpdatedAt = now },
            new Banner { Title = "Ưu đãi sách khoa học", ImagePath = "/uploads/banners/placeholder-2.svg", DisplayOrder = 1, IsActive = true, CreatedAt = now, UpdatedAt = now });
        await db.SaveChangesAsync();
    }

    private static async Task SeedStaticPagesAsync(ApplicationDbContext db)
    {
        if (await db.StaticPages.AnyAsync()) return;
        var now = DateTime.UtcNow;
        db.StaticPages.AddRange(
            new StaticPage
            {
                Slug = "quy-che-hoat-dong", Title = "Quy chế hoạt động", UpdatedAt = now, UpdatedBy = "system",
                Content = "BookHaven là sàn thương mại điện tử trung gian kết nối người bán (seller) và người mua (buyer)." +
                           "\n\n1. Người bán chịu trách nhiệm về chất lượng, nguồn gốc sách đăng bán." +
                           "\n2. Người mua thanh toán qua COD hoặc VNPay; đơn được xử lý theo quy trình 8 trạng thái của hệ thống." +
                           "\n3. BookHaven thu phí hoa hồng và phí thanh toán theo biểu phí hiện hành (xem trang Cấu hình phí)."
            },
            new StaticPage
            {
                Slug = "chinh-sach-doi-tra", Title = "Chính sách đổi trả", UpdatedAt = now, UpdatedBy = "system",
                Content = "Người mua có thể yêu cầu đổi trả trong vòng thời hạn quy định sau khi nhận hàng, kèm ảnh bằng chứng." +
                           "\n\nCác trường hợp được chấp nhận: giao sai hàng, hàng hư hỏng/lỗi in, hàng giả/kém chất lượng." +
                           "\nVới ebook: khiếu nại khi tệp lỗi hoặc sai nội dung so với mô tả." +
                           "\n\nNgười bán có quyền phản hồi yêu cầu; nếu hai bên không thống nhất, Admin sẽ phân xử."
            },
            new StaticPage
            {
                Slug = "bao-mat", Title = "Chính sách bảo mật", UpdatedAt = now, UpdatedBy = "system",
                Content = "BookHaven cam kết bảo vệ thông tin cá nhân của người dùng theo quy định pháp luật hiện hành." +
                           "\n\nThông tin thu thập (họ tên, email, địa chỉ giao hàng, số điện thoại) chỉ dùng để xử lý đơn hàng và liên hệ khi cần thiết." +
                           "\nChúng tôi không chia sẻ thông tin cá nhân cho bên thứ ba ngoài mục đích giao vận và thanh toán."
            });
        await db.SaveChangesAsync();
    }

    private static async Task SeedFeaturedAsync(ApplicationDbContext db)
    {
        if (await db.Products.AnyAsync(p => p.IsFeatured)) return;
        var candidates = await db.Products.Where(p => p.IsPublished).OrderBy(p => p.Id).Take(2).ToListAsync();
        for (var i = 0; i < candidates.Count; i++)
        {
            candidates[i].IsFeatured = true;
            candidates[i].FeaturedSortOrder = i;
        }
        if (candidates.Count > 0) await db.SaveChangesAsync();
    }

    /// <summary>
    /// Tạo 1 đơn "Đã giao" trực tiếp (không qua CheckoutService — chỉ để demo UI đánh giá có dữ liệu) và 1 Review mẫu.
    /// QUAN TRỌNG: SkuId/ProductId/CategoryId phải là id thật đã tồn tại (OrderItem.SkuId có FK Restrict tới Sku),
    /// không được dùng giá trị giả 0 — nếu không SaveChangesAsync sẽ ném DbUpdateException và toàn bộ seed sau đó dừng lại.
    /// </summary>
    private static async Task SeedSampleReviewAsync(ApplicationDbContext db)
    {
        if (await db.Reviews.AnyAsync()) return;
        var buyer = await db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Email == OrderingDemoSeed.BuyerEmail);
        if (buyer is null) return; // chưa seed buyer demo (chưa cấu hình BootstrapAdmin:Password) — bỏ qua, không phải lỗi

        var product = await db.Products.Include(p => p.Skus).FirstOrDefaultAsync(p => p.IsPublished && p.Skus.Count > 0);
        if (product is null) return;
        var sku = product.Skus[0];

        var now = DateTime.UtcNow;
        var group = new OrderGroup
        {
            Code = "DEMO-SEED-1", BuyerId = buyer.Id, PaymentMethod = PaymentMethod.Cod,
            RecipientName = "Người mua Demo", Phone = "0900000000", Address = "1 Đường Demo, TP.HCM",
            ItemsTotal = sku.Price, ShippingTotal = 0, GrandTotal = sku.Price,
            CreatedAt = now.AddDays(-10), PaidAt = now.AddDays(-9)
        };
        var order = new Order
        {
            Code = "DEMO-SEED-1-A", Group = group, SellerId = product.SellerId, Status = OrderStatus.Completed,
            IsEbookOnly = false, ItemsTotal = sku.Price, ShippingFee = 0, Total = sku.Price,
            CommissionAmount = 0, PaymentFeeRate = 0, PaymentFeeAmount = 0, SellerIncome = sku.Price,
            CreatedAt = now.AddDays(-10), PaidAt = now.AddDays(-9), ConfirmedAt = now.AddDays(-9),
            ShippedAt = now.AddDays(-8), DeliveredAt = now.AddDays(-7), CompletedAt = now.AddDays(-1),
            Version = 1,
            Items =
            [
                new OrderItem
                {
                    SkuId = sku.Id, ProductId = product.Id, CategoryId = product.CategoryId,
                    Title = product.Title, SkuName = sku.Name, Format = sku.Format,
                    UnitPrice = sku.Price, Quantity = 1, LineTotal = sku.Price,
                    CommissionRate = 0, CommissionAmount = 0
                }
            ]
        };
        db.OrderGroups.Add(group);
        db.Orders.Add(order);
        await db.SaveChangesAsync();

        db.Reviews.Add(new Review
        {
            OrderId = order.Id, ProductId = product.Id, BuyerId = buyer.Id, SellerId = product.SellerId,
            Rating = 5, Comment = "Sách hay, giao đúng mô tả. Đóng gói cẩn thận.", CreatedAt = now.AddDays(-1)
        });
        await db.SaveChangesAsync();
    }
}

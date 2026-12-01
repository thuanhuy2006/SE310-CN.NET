using BookHaven.Web.Common;
using BookHaven.Web.Models;
using BookHaven.Web.Models.Accounts;
using BookHaven.Web.Models.Catalog;
using BookHaven.Web.Models.Ordering;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace BookHaven.Web.Data;

/// <summary>
/// Dữ liệu demo cho SQLite Development; giữ nguyên SKU cũ, bổ sung các ấn bản mới nếu thiếu.
/// Seed chính thức 200–500 đầu sách là phần của Thắng.
/// </summary>
public static class OrderingDemoSeed
{
    public const string BuyerEmail = "buyer@bookhaven.local";

    public static async Task InitializeAsync(IServiceProvider services, IConfiguration configuration)
    {
        var db = services.GetRequiredService<ApplicationDbContext>();
        var users = services.GetRequiredService<UserManager<ApplicationUser>>();
        // Tài khoản người mua demo dùng chung mật khẩu bootstrap nhập lúc chạy start.ps1.
        var password = configuration["BootstrapAdmin:Password"];
        if (!string.IsNullOrWhiteSpace(password) && await users.FindByEmailAsync(BuyerEmail) is null)
        {
            var buyer = new ApplicationUser { UserName = BuyerEmail, Email = BuyerEmail, EmailConfirmed = true };
            if ((await users.CreateAsync(buyer, password)).Succeeded) await users.AddToRoleAsync(buyer, Roles.Buyer);
        }
        var hasSkus = await db.Skus.AnyAsync();
        var literature = await EnsureCategoryAsync(db, "Văn học", null);
        var novel = await EnsureCategoryAsync(db, "Tiểu thuyết", literature.Id);
        var mystery = await EnsureCategoryAsync(db, "Trinh thám & Kỳ ảo", literature.Id);
        var science = await EnsureCategoryAsync(db, "Khoa học", null);
        var tech = await EnsureCategoryAsync(db, "Công nghệ & Lập trình", science.Id);
        var business = await EnsureCategoryAsync(db, "Kinh tế & Quản trị", null);
        var psychology = await EnsureCategoryAsync(db, "Tâm lý & Kỹ năng", null);
        var history = await EnsureCategoryAsync(db, "Lịch sử & Triết học", null);

        var sellerA = await EnsureSellerAsync(users, "nhasach.phuongnam@bookhaven.local");
        var sellerB = await EnsureSellerAsync(users, DemoEditions.SellerEmail);

        Product Book(string title, int categoryId, string sellerId, params Sku[] skus) =>
            new() { Title = title, CategoryId = categoryId, SellerId = sellerId, IsPublished = true, Skus = [.. skus] };
        static Sku Paper(long price, int stock) => new() { Name = "Bìa mềm", Format = BookFormat.Physical, Price = price, Stock = stock };
        static Sku Hardcover(long price, int stock) => new() { Name = "Bìa cứng", Format = BookFormat.Physical, Price = price, Stock = stock };
        static Sku Ebook(long price) => new() { Name = "Ebook PDF", Format = BookFormat.Ebook, Price = price };

        if (!hasSkus)
        {
            db.Products.AddRange(
                Book("Số đỏ", novel.Id, sellerA, Paper(89_000, 20), Ebook(45_000)),
                Book("Dế mèn phiêu lưu ký", literature.Id, sellerA, Paper(65_000, 15)),
                Book("Lược sử thời gian", science.Id, sellerA, Paper(120_000, 2), Ebook(70_000)),
                Book("Truyện Kiều (bản 1925)", literature.Id, sellerB, Paper(150_000, 1)),
                Book("Vũ trụ trong vỏ hạt dẻ", science.Id, sellerB, Paper(135_000, 8)),
                Book("Tắt đèn", novel.Id, sellerB, Ebook(30_000)));
        }

        var existingTitles = (await db.Products.Select(p => p.Title).ToListAsync())
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        void AddIfMissing(string title, int categoryId, string sellerId, params Sku[] skus)
        {
            if (existingTitles.Add(title))
                db.Products.Add(Book(title, categoryId, sellerId, skus));
        }

        // Bổ sung danh mục sách phong phú theo nhiều thể loại (idempotent)
        AddIfMissing("Nhà giả kim", novel.Id, sellerA, Paper(79_000, 32), Hardcover(139_000, 10), Ebook(49_000));
        AddIfMissing("Trăm năm cô đơn", novel.Id, sellerA, Paper(148_000, 14), Ebook(82_000));
        AddIfMissing("Rừng Na Uy", novel.Id, sellerB, Paper(118_000, 18), Ebook(65_000));
        AddIfMissing("Cây cam ngọt của tôi", literature.Id, sellerA, Paper(96_000, 25), Ebook(52_000));
        AddIfMissing("Đất rừng phương Nam", literature.Id, sellerA, Paper(85_000, 22), Ebook(42_000));
        AddIfMissing("Mắt biếc", novel.Id, sellerB, Paper(110_000, 19), Ebook(58_000));

        AddIfMissing("Án mạng trên chuyến tàu tốc hành Phương Đông", mystery.Id, sellerA, Paper(115_000, 16), Ebook(62_000));
        AddIfMissing("Phía sau nghi can X", mystery.Id, sellerB, Paper(125_000, 12), Ebook(68_000));
        AddIfMissing("Bạch dạ hành", mystery.Id, sellerB, Paper(165_000, 9), Ebook(89_000));
        AddIfMissing("Xứ cát (Dune)", mystery.Id, sellerA, Hardcover(245_000, 7), Paper(189_000, 15), Ebook(99_000));
        AddIfMissing("Chúa tể những chiếc nhẫn: Đoàn hộ nhẫn", mystery.Id, sellerA, Hardcover(220_000, 11), Ebook(105_000));

        AddIfMissing("Sapiens: Lược sử loài người", history.Id, sellerA, Paper(195_000, 20), Hardcover(289_000, 6), Ebook(115_000));
        AddIfMissing("Homo Deus: Lược sử tương lai", history.Id, sellerA, Paper(198_000, 14), Ebook(118_000));
        AddIfMissing("Súng, vi trùng và thép", history.Id, sellerB, Paper(215_000, 10), Ebook(125_000));
        AddIfMissing("Thế giới của Sophie", history.Id, sellerB, Paper(155_000, 13), Ebook(85_000));

        AddIfMissing("Vũ trụ (Cosmos)", science.Id, sellerA, Hardcover(230_000, 9), Ebook(110_000));
        AddIfMissing("Gen vị kỷ", science.Id, sellerB, Paper(162_000, 11), Ebook(88_000));
        AddIfMissing("Tư duy nhanh và chậm", psychology.Id, sellerA, Paper(185_000, 24), Ebook(98_000));
        AddIfMissing("Thói quen nguyên tử (Atomic Habits)", psychology.Id, sellerA, Paper(145_000, 30), Ebook(79_000));
        AddIfMissing("Đắc nhân tâm", psychology.Id, sellerB, Paper(86_000, 40), Ebook(44_000));
        AddIfMissing("Đi tìm lẽ sống", psychology.Id, sellerB, Paper(92_000, 18), Ebook(48_000));

        AddIfMissing("Từ tốt đến vĩ đại", business.Id, sellerA, Paper(158_000, 16), Ebook(85_000));
        AddIfMissing("Tâm lý học về tiền", business.Id, sellerA, Paper(139_000, 27), Ebook(74_000));
        AddIfMissing("Khởi nghiệp tinh gọn", business.Id, sellerB, Paper(142_000, 12), Ebook(76_000));

        AddIfMissing("Clean Code — Mã nguồn sạch", tech.Id, sellerA, Paper(260_000, 15), Ebook(145_000));
        AddIfMissing("Thiết kế ứng dụng chuyên sâu dữ liệu (DDIA)", tech.Id, sellerA, Hardcover(340_000, 8), Ebook(189_000));
        AddIfMissing("Lập trình viên thực dụng (The Pragmatic Programmer)", tech.Id, sellerB, Paper(235_000, 12), Ebook(130_000));

        var sellerTitles = await db.Products.Where(p => p.SellerId == sellerB).Select(p => p.Title).ToListAsync();
        foreach (var edition in DemoEditions.All.Where(edition => !sellerTitles.Contains(edition.Title, StringComparer.OrdinalIgnoreCase)))
            db.Products.Add(Book(edition.Title, literature.Id, sellerB,
                new Sku { Name = DemoEditions.SkuName, Format = DemoEditions.Format, Price = edition.DemoPrice }));
        await db.SaveChangesAsync();
        await SeedOwnedEbooksAsync(db, sellerB);
    }

    /// <summary>
    /// UI-04: buyer@ có sẵn 2 ebook đã mua (đơn Hoàn tất) để thử Tủ ebook và trình đọc có watermark.
    /// Tạo thẳng đơn (không qua CheckoutService), chỉ 1 lần — nhận biết bằng mã đơn cố định.
    /// </summary>
    private static async Task SeedOwnedEbooksAsync(ApplicationDbContext db, string sellerId)
    {
        const string code = "DEMO-EBOOK-1";
        var buyerId = await db.Users.Where(u => u.Email == BuyerEmail).Select(u => u.Id).SingleOrDefaultAsync();
        if (buyerId is null || await db.OrderGroups.AnyAsync(g => g.Code == code)) return;
        string[] titles = ["A Christmas Carol", "Frankenstein"];
        var skus = await db.Skus.Include(s => s.Product)
            .Where(s => s.Product.SellerId == sellerId && s.Format == BookFormat.Ebook && titles.Contains(s.Product.Title))
            .ToListAsync();
        if (skus.Count == 0) return;

        var paidAt = DateTime.UtcNow.AddDays(-5);
        var total = skus.Sum(s => s.Price);
        var group = new OrderGroup
        {
            Code = code, BuyerId = buyerId, PaymentMethod = PaymentMethod.Cod,
            RecipientName = "Người mua Demo", Phone = "0900000000", Address = "1 Đường Demo, TP.HCM",
            ItemsTotal = total, ShippingTotal = 0, GrandTotal = total, CreatedAt = paidAt, PaidAt = paidAt
        };
        db.Orders.Add(new Order
        {
            Code = code + "-A", Group = group, SellerId = sellerId, Status = OrderStatus.Completed, IsEbookOnly = true,
            ItemsTotal = total, ShippingFee = 0, Total = total, SellerIncome = total,
            CreatedAt = paidAt, PaidAt = paidAt, ConfirmedAt = paidAt, DeliveredAt = paidAt, CompletedAt = paidAt.AddDays(1), Version = 1,
            Items = skus.Select(s => new OrderItem
            {
                SkuId = s.Id, ProductId = s.ProductId, CategoryId = s.Product.CategoryId, Title = s.Product.Title, SkuName = s.Name,
                Format = s.Format, UnitPrice = s.Price, Quantity = 1, LineTotal = s.Price
            }).ToList()
        });
        await db.SaveChangesAsync();
    }

    private static async Task<string> EnsureSellerAsync(UserManager<ApplicationUser> users, string email)
    {
        var user = await users.FindByEmailAsync(email);
        if (user is null)
        {
            user = new ApplicationUser { UserName = email, Email = email, EmailConfirmed = true };
            await users.CreateAsync(user);
            await users.AddToRoleAsync(user, Roles.Seller);
        }
        return user.Id;
    }

    private static async Task<Category> EnsureCategoryAsync(ApplicationDbContext db, string name, int? parentId)
    {
        var normalized = name.ToUpperInvariant();
        var category = await db.Categories.SingleOrDefaultAsync(x => x.NormalizedName == normalized && x.ParentId == parentId);
        if (category is not null) return category;
        category = new Category { Name = name, NormalizedName = normalized, ParentId = parentId, Version = 1 };
        db.Categories.Add(category);
        await db.SaveChangesAsync();
        return category;
    }
}

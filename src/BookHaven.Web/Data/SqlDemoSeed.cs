using BookHaven.Web.Common;
using BookHaven.Web.Models.Accounts;
using BookHaven.Web.Models.Catalog;
using BookHaven.Web.Models.Ordering;
using BookHaven.Web.Services.Finance.Orders;
using BookHaven.Web.Services.Ordering;
using BookHaven.Web.Services.Storefront;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace BookHaven.Web.Data;

internal static class SqlDemoSeed
{
    private static readonly string[] Shops =
        ["Lá Thư", "Góc Đọc", "Sách Mộc", "Tri Thức Xanh", "Mây Trắng", "Đom Đóm", "Bến Sách"];

    public static async Task RunAsync(IServiceProvider services, IConfiguration config)
    {
        var db = services.GetRequiredService<ApplicationDbContext>();
        var count = config.GetValue("Demo:Books", 300);
        var expected = count switch
        {
            >= 200 and <= 500 => "BookHavenDemo",
            >= 1000 and <= 5000 => "BookHavenPerf",
            _ => throw new ArgumentException("Chọn 200–500 hoặc 1000–5000 đầu sách.")
        };
        if (!db.Database.IsSqlServer() || db.Database.GetDbConnection().Database != expected)
            throw new InvalidOperationException($"Chỉ nạp bộ dữ liệu này vào {expected}.");
        var password = config["BootstrapAdmin:Password"];
        if (string.IsNullOrWhiteSpace(password))
            throw new InvalidOperationException("Thiếu mật khẩu cho tài khoản mẫu.");

        await using (var transaction = await db.Database.BeginTransactionAsync())
        {
            await AdminBootstrap.InitializeAsync(services, config);
            await OrderingDemoSeed.InitializeAsync(services, config);
            await CatalogDemoSeed.InitializeAsync(services);
            await AccountsDemoSeed.InitializeAsync(services, config);
            await StorefrontDemoSeed.InitializeAsync(services, config);
            var users = services.GetRequiredService<UserManager<ApplicationUser>>();
            for (int i = 0; i < Shops.Length; i++)
            {
                var seller = await AccountsDemoSeed.EnsureUserAsync(users, $"shop{i+1}@bookhaven.local",
                    Shops[i], password, Roles.Buyer, Roles.Seller);
                await AccountsDemoSeed.EnsureShopAsync(db, seller.Id, Shops[i], ShopStatus.Approved, DateTime.UtcNow);
            }
            await db.SaveChangesAsync();
            await AddBooksAsync(db, count);
            await transaction.CommitAsync();
        }

        db.ChangeTracker.Clear();
        await AddOrdersAsync(services, db);
        // Sau khi tạo đơn mẫu: sách chờ duyệt (ADM-02), rồi PDF + giấy tờ mẫu cho mọi SKU ebook (P3-05).
        await PendingBooksDemoSeed.InitializeAsync(services);
        await EbookDemoSeed.InitializeAsync(services);
        Console.WriteLine($"{expected}: {await db.Shops.CountAsync()} shops, " +
            $"{await db.Products.CountAsync()} books, {await db.Orders.CountAsync()} orders, " +
            $"{await db.EbookFiles.CountAsync()} ebook files.");
    }

    private static async Task AddBooksAsync(ApplicationDbContext db, int count)
    {
        var sellers = await db.Shops.Where(s => s.Status == ShopStatus.Approved)
            .OrderBy(s => s.Id).Select(s => s.OwnerId).ToListAsync();
        var categories = await db.Categories.ToDictionaryAsync(c => c.Name, c => c.Id);
        (string Category, string[] Titles)[] series =
        [
            ("Tiểu thuyết", ["Mùa gió qua phố", "Dưới mái hiên xưa", "Người giữ mùa thu", "Bến sông đêm"]),
            ("Công nghệ & Lập trình", ["Lập trình C#", "Thiết kế cơ sở dữ liệu", "Thuật toán", "Kiểm thử phần mềm"]),
            ("Trinh thám & Kỳ ảo", ["Hồ sơ bí ẩn", "Mật mã trong mưa", "Cánh cửa thời gian", "Thành phố trong sương"]),
            ("Kinh tế & Quản trị", ["Quản trị doanh nghiệp", "Tài chính cá nhân", "Kinh tế học", "Marketing thực hành"]),
            ("Tâm lý & Kỹ năng", ["Nghệ thuật lắng nghe", "Kỹ năng giao tiếp", "Tư duy phản biện", "Quản lý thời gian"]),
            ("Lịch sử & Triết học", ["Dấu xưa đất Việt", "Lịch sử văn minh", "Triết học nhập môn", "Di sản phương Đông"])
        ];
        var titles = (await db.Products.Select(p => p.Title).ToListAsync()).ToHashSet();
        var now = DateTime.UtcNow;
        for (int i = 0; titles.Count < count; i++)
        {
            var (category, names) = series[i % series.Length];
            var index = i / series.Length;
            var title = $"{names[index % names.Length]} – Tập {index / names.Length + 1:D2}";
            if (!titles.Add(title)) continue;
            db.Products.Add(new Product
            {
                Title = title, NormalizedTitle = VietnameseSearch.Normalize(title),
                CategoryId = categories[category], SellerId = sellers[i % sellers.Count],
                CreatedAt = now.AddMinutes(-i), IsPublished = true,
                Skus = [new Sku { Name = "Bìa mềm", Format = BookFormat.Physical,
                    Price = 45_000 + i * 17 % 160 * 1_000, Stock = 20 + i % 60 }]
            });
            if (titles.Count % 250 == 0)
            {
                await db.SaveChangesAsync();
                db.ChangeTracker.Clear();
            }
        }
        await db.SaveChangesAsync();
    }

    private static async Task AddOrdersAsync(IServiceProvider services, ApplicationDbContext db)
    {
        var buyer = await db.Users.Where(u => u.Email == OrderingDemoSeed.BuyerEmail).Select(u => u.Id).SingleAsync();
        var existing = await db.OrderGroups.Where(g => g.BuyerId == buyer).Select(g => g.Note).ToListAsync();
        var sellers = await db.Shops.Where(s => s.Status == ShopStatus.Approved)
            .OrderBy(s => s.Id).Select(s => s.OwnerId).Take(10).ToListAsync();
        var processing = services.GetRequiredService<ISellerOrderProcessingService>();
        var orders = services.GetRequiredService<OrderService>();
        for (int i = 0; i < 20; i++)
        {
            var note = $"BookHaven demo #{i+1:D2}";
            if (existing.Contains(note)) continue;
            if (await db.CartItems.AnyAsync(c => c.BuyerId == buyer))
                throw new InvalidOperationException("Giỏ buyer demo đã có hàng. Kiểm tra giỏ trước khi seed đơn.");
            var seller = sellers[i % sellers.Count];
            var sku = await db.Skus.Where(s => s.Product.SellerId == seller && s.Product.IsPublished &&
                    s.Product.ModerationStatus == ModerationStatus.Approved &&
                    s.Format == BookFormat.Physical && s.Stock > 5)
                .OrderBy(s => s.Id).Select(s => s.Id).FirstAsync();
            await services.GetRequiredService<CartService>().AddAsync(buyer, sku, 1);
            var result = await services.GetRequiredService<CheckoutService>().PlaceOrderAsync(buyer,
                new CheckoutForm { RecipientName = "Người mua Demo", Phone = "0900000000",
                    Address = "1 Đường Demo, TP.HCM", Note = note, PaymentMethod = PaymentMethod.Cod });
            var id = result.Group.Orders.Single().Id;
            db.ChangeTracker.Clear();
            var stage = i < 10 ? 4 : i % 4;
            if (stage == 0)
                await orders.CancelAsync(id, OrderActor.Buyer, buyer, "Đặt nhầm sách");
            if (stage >= 2) await processing.ConfirmOrderAsync(id, seller);
            if (stage >= 3) await processing.MarkDeliveredAsync(id, seller);
            if (stage == 4) await orders.TransitionAsync(id, OrderStatus.Completed, OrderActor.System, null);
            db.ChangeTracker.Clear();
        }
    }
}

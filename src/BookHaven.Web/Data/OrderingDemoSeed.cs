using BookHaven.Web.Common;
using BookHaven.Web.Models;
using BookHaven.Web.Models.Accounts;
using BookHaven.Web.Models.Catalog;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace BookHaven.Web.Data;

/// <summary>
/// Dữ liệu demo cho luồng giỏ hàng → checkout (chỉ Development + SQLite, chỉ chạy khi chưa có SKU nào).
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
        if (await db.Skus.AnyAsync()) return;

        var sellerA = await EnsureSellerAsync(users, "nhasach.phuongnam@bookhaven.local");
        var sellerB = await EnsureSellerAsync(users, "tiemsach.cu@bookhaven.local");
        var literature = await EnsureCategoryAsync(db, "Văn học", null);
        var novel = await EnsureCategoryAsync(db, "Tiểu thuyết", literature.Id);
        var science = await EnsureCategoryAsync(db, "Khoa học", null);

        Product Book(string title, int categoryId, string sellerId, params Sku[] skus) =>
            new() { Title = title, CategoryId = categoryId, SellerId = sellerId, IsPublished = true, Skus = [.. skus] };
        static Sku Paper(long price, int stock) => new() { Name = "Bìa mềm", Format = BookFormat.Physical, Price = price, Stock = stock };
        static Sku Ebook(long price) => new() { Name = "Ebook PDF", Format = BookFormat.Ebook, Price = price };

        db.Products.AddRange(
            Book("Số đỏ", novel.Id, sellerA, Paper(89_000, 20), Ebook(45_000)),
            Book("Dế mèn phiêu lưu ký", literature.Id, sellerA, Paper(65_000, 15)),
            Book("Lược sử thời gian", science.Id, sellerA, Paper(120_000, 2), Ebook(70_000)),
            Book("Truyện Kiều (bản 1925)", literature.Id, sellerB, Paper(150_000, 1)),
            Book("Vũ trụ trong vỏ hạt dẻ", science.Id, sellerB, Paper(135_000, 8)),
            Book("Tắt đèn", novel.Id, sellerB, Ebook(30_000)));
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

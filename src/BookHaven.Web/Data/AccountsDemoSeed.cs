using BookHaven.Web.Common;
using BookHaven.Web.Models.Accounts;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace BookHaven.Web.Data;

/// <summary>
/// Dữ liệu tài khoản demo (Hiệp) — Development, tự động với SQLite hoặc theo lệnh seed SQL (xem Program.cs).
/// 1. Tạo shop đã duyệt cho 2 seller demo mà OrderingDemoSeed (Quý) tạo sẵn và đặt mật khẩu cho họ.
/// 2. Tạo các tài khoản test theo role, dùng chung mật khẩu Admin nhập lúc khởi động (BootstrapAdmin:Password).
/// 3. BUY-09: 1 địa chỉ mặc định mẫu cho buyer@ và buyer.test@ để thử điền sẵn ở trang thanh toán.
///
/// ⚠ Cả nhóm dùng các tài khoản này để kiểm thử (danh sách: docs/test-accounts.md).
///   Đừng xóa hoặc đổi email ở đây; muốn thêm tài khoản thì thêm dòng mới và cập nhật docs/test-accounts.md.
///   Không ghi mật khẩu vào code — mật khẩu luôn lấy từ cấu hình lúc chạy.
/// </summary>
public static class AccountsDemoSeed
{
    public const string TestBuyerEmail = "buyer.test@bookhaven.local";
    public const string TestSellerEmail = "seller.test@bookhaven.local";
    public const string TestPendingEmail = "pending.test@bookhaven.local";

    private static readonly (string Email, string ShopName)[] DemoSellers =
    [
        ("nhasach.phuongnam@bookhaven.local", "Nhà sách Phương Nam"),
        (DemoEditions.SellerEmail, "Tiệm sách cũ")
    ];

    public static async Task InitializeAsync(IServiceProvider services, IConfiguration configuration)
    {
        var db = services.GetRequiredService<ApplicationDbContext>();
        var users = services.GetRequiredService<UserManager<ApplicationUser>>();
        var password = configuration["BootstrapAdmin:Password"];
        var now = DateTime.UtcNow;

        // 1. Shop đã duyệt cho 2 seller demo (có sẵn sách và đơn hàng mẫu)
        foreach (var (email, shopName) in DemoSellers)
        {
            var seller = await users.FindByEmailAsync(email);
            if (seller is null) continue;
            await EnsureShopAsync(db, seller.Id, shopName, ShopStatus.Approved, now);
            if (!string.IsNullOrWhiteSpace(password) && !await users.HasPasswordAsync(seller))
                Check(await users.AddPasswordAsync(seller, password));   // để đăng nhập được vào Seller Center
        }

        // 2. Tài khoản test theo role — bỏ qua nếu lúc chạy không có mật khẩu Admin
        if (!string.IsNullOrWhiteSpace(password))
        {
            await EnsureUserAsync(users, TestBuyerEmail, "Người mua Test", password, Roles.Buyer);

            var seller = await EnsureUserAsync(users, TestSellerEmail, "Người bán Test", password, Roles.Buyer, Roles.Seller);
            await EnsureShopAsync(db, seller.Id, "Shop Test", ShopStatus.Approved, now);

            var pending = await EnsureUserAsync(users, TestPendingEmail, "Người chờ duyệt Test", password, Roles.Buyer);
            await EnsureShopAsync(db, pending.Id, "Shop Chờ Duyệt Test", ShopStatus.Pending, now);
        }

        // 3. BUY-09: địa chỉ mặc định mẫu cho 2 tài khoản người mua
        foreach (var email in new[] { OrderingDemoSeed.BuyerEmail, TestBuyerEmail })
        {
            var buyer = await users.FindByEmailAsync(email);
            if (buyer is not null) await EnsureAddressAsync(db, buyer.Id, string.IsNullOrWhiteSpace(buyer.FullName) ? "Người mua Demo" : buyer.FullName, now);
        }

        await db.SaveChangesAsync();
    }

    internal static async Task<ApplicationUser> EnsureUserAsync(UserManager<ApplicationUser> users,
        string email, string fullName, string password, params string[] roles)
    {
        var user = await users.FindByEmailAsync(email);
        if (user is null)
        {
            user = new ApplicationUser { UserName = email, Email = email, EmailConfirmed = true, FullName = fullName };
            Check(await users.CreateAsync(user, password));
        }
        foreach (var role in roles)
            if (!await users.IsInRoleAsync(user, role)) Check(await users.AddToRoleAsync(user, role));
        return user;
    }

    internal static async Task EnsureShopAsync(ApplicationDbContext db, string ownerId, string name, ShopStatus status, DateTime now)
    {
        if (await db.Shops.AnyAsync(s => s.OwnerId == ownerId) || db.Shops.Local.Any(s => s.OwnerId == ownerId)) return;
        db.Shops.Add(new Shop
        {
            OwnerId = ownerId, Name = name, BusinessType = BusinessType.Company, TaxCode = "0300000000",
            BankName = "Ngân hàng mẫu", BankAccountNumber = "0000000000", BankAccountHolder = name.ToUpperInvariant(),
            Status = status, TermsAcceptedAt = now, SubmittedAt = now, CreatedAt = now,
            ReviewedAt = status == ShopStatus.Approved ? now : null
        });
    }

    private static async Task EnsureAddressAsync(ApplicationDbContext db, string userId, string recipient, DateTime now)
    {
        if (await db.Addresses.AnyAsync(a => a.UserId == userId) || db.Addresses.Local.Any(a => a.UserId == userId)) return;
        db.Addresses.Add(new Address
        {
            UserId = userId, RecipientName = recipient, Phone = "0901234567",
            Province = "TP. Hồ Chí Minh", Ward = "Phường Bến Thành", Street = "12 Lê Lợi",
            IsDefault = true, CreatedAt = now, UpdatedAt = now
        });
    }

    private static void Check(IdentityResult result)
    {
        if (!result.Succeeded)
            throw new InvalidOperationException(string.Join("; ", result.Errors.Select(e => e.Description)));
    }
}

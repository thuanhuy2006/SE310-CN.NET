using System.ComponentModel.DataAnnotations;
using BookHaven.Web.Data;
using BookHaven.Web.Models.Accounts;
using BookHaven.Web.Services.Accounts;
using BookHaven.Web.Services.Ordering;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

// Bộ kiểm tra module Tài khoản (Hiệp). Chạy: dotnet run --project tests/BookHaven.Accounts.Checks
using var connection = new SqliteConnection("Data Source=:memory:");
await connection.OpenAsync();
var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(connection).Options;
await using var db = new ApplicationDbContext(options);
await db.Database.EnsureCreatedAsync();

var checks = 0;
void Check(bool ok, string message) { if (!ok) throw new Exception("FAIL: " + message); checks++; }
async Task Reject(Func<Task> action, string message)
{
    try { await action(); }
    catch (ValidationException) { checks++; return; }
    throw new Exception("FAIL (không bị chặn): " + message);
}

ApplicationUser NewUser(string id) => new()
{
    Id = id, UserName = $"{id}@test.local", NormalizedUserName = $"{id}@TEST.LOCAL".ToUpperInvariant(),
    Email = $"{id}@test.local", NormalizedEmail = $"{id}@TEST.LOCAL".ToUpperInvariant()
};
db.Users.AddRange(NewUser("buyer-a"), NewUser("buyer-b"));
await db.SaveChangesAsync();

var service = new AddressService(db, TimeProvider.System, NullLogger<AddressService>.Instance);
AddressForm Form(string name, bool isDefault = false) => new()
{
    RecipientName = name, Phone = "0901234567", Province = "TP. Hồ Chí Minh",
    Ward = "Phường Bến Thành", Street = "12 Lê Lợi", IsDefault = isDefault
};
async Task<int> Defaults(string userId) => await db.Addresses.CountAsync(a => a.UserId == userId && a.IsDefault);
void Reload() => db.ChangeTracker.Clear();

// ===== BUY-09: sổ địa chỉ =====

// 1. Địa chỉ đầu tiên tự là mặc định, dữ liệu được trim
var first = await service.CreateAsync("buyer-a", new AddressForm
{
    RecipientName = "  Nguyễn Văn A  ", Phone = " 0901234567 ", Province = " TP. Hồ Chí Minh ",
    Ward = " Phường Bến Thành ", Street = " 12 Lê Lợi "
});
Check(first.IsDefault, "Địa chỉ đầu tiên phải là mặc định");
Check(first.RecipientName == "Nguyễn Văn A" && first.Street == "12 Lê Lợi", "Trim dữ liệu nhập");
Check(first.FullAddress == "12 Lê Lợi, Phường Bến Thành, TP. Hồ Chí Minh", "Ghép địa chỉ đầy đủ");

// 2. Thêm địa chỉ thứ hai không tick mặc định: mặc định giữ nguyên
var second = await service.CreateAsync("buyer-a", Form("Nhà riêng"));
Reload();
Check(!second.IsDefault && (await service.GetDefaultAsync("buyer-a"))!.Id == first.Id, "Địa chỉ thứ 2 không tự thành mặc định");

// 3. Thêm địa chỉ thứ ba có tick mặc định: chỉ còn 1 mặc định
var third = await service.CreateAsync("buyer-a", Form("Công ty", isDefault: true));
Reload();
Check(await Defaults("buyer-a") == 1 && (await service.GetDefaultAsync("buyer-a"))!.Id == third.Id, "Tick mặc định khi thêm mới");

// 4. Đặt mặc định: đúng 1 địa chỉ mặc định
Check(await service.SetDefaultAsync("buyer-a", second.Id), "SetDefault trả về true");
Reload();
Check(await Defaults("buyer-a") == 1 && (await service.GetDefaultAsync("buyer-a"))!.Id == second.Id, "SetDefault đổi đúng địa chỉ");

// 5. Danh sách: mặc định đứng đầu
var list = await service.ListAsync("buyer-a");
Check(list.Count == 3 && list[0].Id == second.Id, "Danh sách đưa địa chỉ mặc định lên đầu");

// 6. Bỏ tick mặc định trên chính địa chỉ mặc định: vẫn giữ mặc định
Check(await service.UpdateAsync("buyer-a", second.Id, Form("Nhà riêng (mới)", isDefault: false)), "Update trả về true");
Reload();
var updated = await service.GetAsync("buyer-a", second.Id);
Check(updated!.IsDefault && updated.RecipientName == "Nhà riêng (mới)", "Update giữ mặc định và lưu tên mới");

// 7. Người khác không đọc/sửa/xóa được địa chỉ của buyer-a
Check(await service.GetAsync("buyer-b", first.Id) is null, "buyer-b không đọc được địa chỉ của buyer-a");
Check(!await service.UpdateAsync("buyer-b", first.Id, Form("Hack")), "buyer-b không sửa được");
Check(!await service.SetDefaultAsync("buyer-b", first.Id), "buyer-b không đặt mặc định được");
Check(!await service.DeleteAsync("buyer-b", first.Id), "buyer-b không xóa được");
Check((await service.ListAsync("buyer-b")).Count == 0 && await service.GetDefaultAsync("buyer-b") is null, "buyer-b có sổ địa chỉ rỗng");
Reload();
Check((await service.GetAsync("buyer-a", first.Id))!.RecipientName == "Nguyễn Văn A", "Địa chỉ buyer-a không bị đổi");

// 8. Xóa địa chỉ mặc định: địa chỉ mới nhất còn lại tự thành mặc định
Check(await service.DeleteAsync("buyer-a", second.Id), "Xóa địa chỉ mặc định");
Reload();
Check(await Defaults("buyer-a") == 1 && (await service.GetDefaultAsync("buyer-a"))!.Id == third.Id, "Địa chỉ mới nhất còn lại thành mặc định");

// 9. Xóa địa chỉ không mặc định: mặc định giữ nguyên
Check(await service.DeleteAsync("buyer-a", first.Id), "Xóa địa chỉ thường");
Reload();
Check((await service.GetDefaultAsync("buyer-a"))!.Id == third.Id, "Mặc định giữ nguyên sau khi xóa địa chỉ thường");

// 10. Xóa hết: không lỗi, sổ rỗng
Check(await service.DeleteAsync("buyer-a", third.Id), "Xóa địa chỉ cuối");
Check(!await service.DeleteAsync("buyer-a", third.Id), "Xóa lại địa chỉ đã xóa trả về false");
Check(await db.Addresses.CountAsync(a => a.UserId == "buyer-a") == 0, "Sổ địa chỉ rỗng");

// 11. Kiểm tra dữ liệu nhập ở service
await Reject(() => service.CreateAsync("buyer-a", Form("") ), "Thiếu tên người nhận");
await Reject(() => service.CreateAsync("buyer-a", new AddressForm { RecipientName = "A", Phone = "12345", Province = "HN", Ward = "P1", Street = "S" }), "Số điện thoại sai");
await Reject(() => service.CreateAsync("buyer-a", new AddressForm { RecipientName = "A", Phone = "0901234567", Province = " ", Ward = "P1", Street = "S" }), "Thiếu tỉnh");
await Reject(() => service.CreateAsync("buyer-a", new AddressForm { RecipientName = "A", Phone = "0901234567", Province = "HN", Ward = "P1", Street = new string('x', 151) }), "Số nhà, đường quá dài");
await Reject(() => service.CreateAsync("khong-ton-tai", Form("A")), "Tài khoản không tồn tại (cookie cũ)");
Check(await db.Addresses.CountAsync() == 0, "Dữ liệu sai không được lưu");

// 12. Tối đa 10 địa chỉ
for (var i = 1; i <= Address.MaxPerUser; i++) await service.CreateAsync("buyer-a", Form($"Địa chỉ {i}"));
await Reject(() => service.CreateAsync("buyer-a", Form("Địa chỉ 11")), "Vượt quá 10 địa chỉ");
Reload();
Check(await Defaults("buyer-a") == 1, "10 địa chỉ vẫn chỉ có 1 mặc định");

// 13. Địa chỉ dài nhất vẫn vừa OrderGroup.Address (300 ký tự) và hợp lệ với CheckoutForm (BUY-08)
var longest = new Address { Street = new string('s', 150), Ward = new string('w', 60), Province = new string('p', 60) };
Check(longest.FullAddress.Length <= 300, "FullAddress dài nhất <= 300 ký tự");
var saved = (await service.ListAsync("buyer-a"))[0];
var checkoutForm = new CheckoutForm { RecipientName = saved.RecipientName, Phone = saved.Phone, Address = saved.FullAddress };
Check(Validator.TryValidateObject(checkoutForm, new ValidationContext(checkoutForm), null, validateAllProperties: true), "Địa chỉ đã lưu điền vào CheckoutForm hợp lệ");

// 14. Xóa tài khoản thì xóa luôn sổ địa chỉ (cascade)
db.Users.Remove(await db.Users.SingleAsync(u => u.Id == "buyer-a"));
await db.SaveChangesAsync();
Check(await db.Addresses.CountAsync() == 0, "Xóa tài khoản xóa luôn địa chỉ");

Console.WriteLine($"PASS: {checks} address book checks (BUY-09, SQLite relational database).");

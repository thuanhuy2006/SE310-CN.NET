using System.ComponentModel.DataAnnotations;
using BookHaven.Web.Data;
using BookHaven.Web.Models.Accounts;
using BookHaven.Web.Services.Accounts;
using BookHaven.Web.Models.Ordering;
using BookHaven.Web.Services.Ordering;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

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

var addressChecks = checks;

// ===== BUY-13: thông báo web + email =====
Reload();
var outbox = new CapturingOutbox();
var emailOptions = Options.Create(new EmailOptions { AppBaseUrl = "http://test.local" });
var center = new NotificationCenter(db, outbox, emailOptions, TimeProvider.System, NullLogger<NotificationCenter>.Instance);
var notifier = new NotificationService(db, center, emailOptions, Options.Create(new OrderingOptions()), NullLogger<NotificationService>.Instance);

var buyerN = NewUser("buyer-n"); buyerN.FullName = "Trần Thị B";
var sellerOne = NewUser("seller-1"); var sellerTwo = NewUser("seller-2"); var adminOne = NewUser("admin-1");
var noEmail = NewUser("no-email"); noEmail.Email = null; noEmail.NormalizedEmail = null;
db.Users.AddRange(buyerN, sellerOne, sellerTwo, adminOne, noEmail);
db.Roles.Add(new IdentityRole { Id = "role-admin", Name = "Admin", NormalizedName = "ADMIN" });
db.UserRoles.Add(new IdentityUserRole<string> { UserId = "admin-1", RoleId = "role-admin" });
var now = DateTime.UtcNow;
var group = new OrderGroup
{
    Code = "BH261129000001", BuyerId = "buyer-n", PaymentMethod = PaymentMethod.Cod,
    RecipientName = "Trần Thị B", Phone = "0901234567", Address = "<script>alert(1)</script> 12 Lê Lợi",
    ItemsTotal = 150_000, ShippingTotal = 60_000, GrandTotal = 210_000, CreatedAt = now,
    Orders =
    [
        new Order { Code = "BH261129000001-1", SellerId = "seller-1", Status = OrderStatus.AwaitingConfirmation, ItemsTotal = 100_000, ShippingFee = 30_000, Total = 130_000, CreatedAt = now },
        new Order { Code = "BH261129000001-2", SellerId = "seller-2", Status = OrderStatus.AwaitingConfirmation, ItemsTotal = 50_000, ShippingFee = 30_000, Total = 80_000, CreatedAt = now }
    ]
};
db.OrderGroups.Add(group);
await db.SaveChangesAsync();
var orderOne = group.Orders[0]; var orderTwo = group.Orders[1];
async Task<int> Count(string userId, NotificationType? type = null) =>
    await db.Notifications.CountAsync(n => n.UserId == userId && (type == null || n.Type == type));

// 15. Đặt hàng: người mua nhận thông báo + 1 email, mỗi người bán nhận "đơn mới"
await notifier.OrderPlacedAsync(group.Id);
Check(await Count("buyer-n", NotificationType.OrderPlaced) == 1, "Người mua có thông báo đặt hàng");
Check(await Count("seller-1", NotificationType.SellerNewOrder) == 1 && await Count("seller-2", NotificationType.SellerNewOrder) == 1, "Mỗi người bán có thông báo đơn mới");
Check(outbox.Sent.Count == 1 && outbox.Sent[0].ToAddress == "buyer-n@test.local", "1 email xác nhận gửi đúng người mua");
var placed = outbox.Sent[0];
Check(placed.Subject.Contains(group.Code) && placed.ToName == "Trần Thị B", "Tiêu đề email có mã đơn, tên người nhận đúng");
Check(!placed.HtmlBody.Contains("<script>") && placed.HtmlBody.Contains("&lt;script&gt;"), "Email mã hóa HTML dữ liệu người dùng (chống XSS)");
Check(placed.HtmlBody.Contains($"http://test.local/Buyer/Orders?group={group.Id}"), "Email có link tuyệt đối tới đơn hàng");
Check(placed.TextBody.Contains("210.000"), "Email bản text có tổng tiền");

// 16. Gọi lại (ví dụ cổng thanh toán báo 2 lần): không gửi trùng
await notifier.OrderPlacedAsync(group.Id);
Check(await Count("buyer-n", NotificationType.OrderPlaced) == 1 && outbox.Sent.Count == 1, "Không gửi trùng thông báo đặt hàng");

// 16b. BR-16: đơn ebook đã giao ngay khi thanh toán, không nhắc xác nhận trong 48 giờ
db.Users.Add(NewUser("buyer-ebook")); await db.SaveChangesAsync();
var sentBeforeEbook = outbox.Sent.Count;
async Task<(string Buyer, string Seller)> PlacedMessages(string code, params bool[] ebookOnly)
{
    var g = new OrderGroup
    {
        Code = code, BuyerId = "buyer-ebook", PaymentMethod = PaymentMethod.VnPay, RecipientName = "x", Phone = "0901234567", Address = "x",
        GrandTotal = 60_000, CreatedAt = now,
        Orders = [.. ebookOnly.Select((e, i) => new Order { Code = $"{code}-{i}", SellerId = "seller-1", IsEbookOnly = e, Status = e ? OrderStatus.Delivered : OrderStatus.AwaitingConfirmation, Total = 60_000, CreatedAt = now })]
    };
    db.OrderGroups.Add(g);
    await db.SaveChangesAsync();
    await notifier.OrderPlacedAsync(g.Id);
    var firstOrderId = g.Orders[0].Id;
    return ((await db.Notifications.SingleAsync(n => n.Type == NotificationType.OrderPlaced && n.RefId == g.Id)).Message,
        (await db.Notifications.SingleAsync(n => n.Type == NotificationType.SellerNewOrder && n.RefId == firstOrderId)).Message);
}
var ebookPlaced = await PlacedMessages("BH261129000002", true);
Check(ebookPlaced.Buyer.Contains("Tủ sách") && !ebookPlaced.Buyer.Contains("48 giờ"), "Đơn chỉ có ebook: báo ebook đã sẵn sàng, không hẹn 48 giờ");
Check(!ebookPlaced.Seller.Contains("48 giờ"), "Đơn ebook: không nhắc người bán xác nhận");
var cancelledGroup = new OrderGroup
{
    Code = "BH261129000009", BuyerId = "buyer-ebook", PaymentMethod = PaymentMethod.VnPay, RecipientName = "x", Phone = "0901234567", Address = "x", GrandTotal = 60_000, CreatedAt = now,
    Orders = [new Order { Code = "BH261129000009-0", SellerId = "seller-1", IsEbookOnly = true, Status = OrderStatus.Cancelled, Total = 60_000, CreatedAt = now }]
};
db.OrderGroups.Add(cancelledGroup); await db.SaveChangesAsync();
await notifier.OrderPlacedAsync(cancelledGroup.Id);
Check(!await db.Notifications.AnyAsync(n => n.Type == NotificationType.OrderPlaced && n.RefId == cancelledGroup.Id), "Tiền về sau khi đơn đã hủy: không báo đặt hàng thành công");
var mixedPlaced = await PlacedMessages("BH261129000003", true, false);
Check(mixedPlaced.Buyer.Contains("Tủ sách") && mixedPlaced.Buyer.Contains("48 giờ"), "Đơn có cả ebook và sách giấy: báo cả hai");
outbox.Sent.RemoveRange(sentBeforeEbook, outbox.Sent.Count - sentBeforeEbook);   // các ca sau đếm email từ đây

// 17. Đổi trạng thái: người mua nhận thông báo + email; người bán không nhận khi chính họ giao hàng
orderOne.Status = OrderStatus.Shipping; await db.SaveChangesAsync();
await notifier.OrderStatusChangedAsync(orderOne.Id);
var shippingNote = await db.Notifications.Where(n => n.UserId == "buyer-n" && n.Type == NotificationType.OrderStatusChanged).OrderByDescending(n => n.Id).FirstAsync();
Check(shippingNote.Title.Contains("Đang giao") && shippingNote.LinkUrl == $"/Buyer/Orders/Details/{orderOne.Id}", "Thông báo đổi trạng thái đúng tiêu đề và link");
Check(outbox.Sent.Count == 2, "Đổi trạng thái có gửi email cho người mua");
Check(await Count("seller-1", NotificationType.SellerOrderUpdate) == 0, "Người bán không nhận thông báo khi tự giao hàng");

// 18. Gọi lại khi trạng thái không đổi: bỏ qua
await notifier.OrderStatusChangedAsync(orderOne.Id);
Check(await Count("buyer-n", NotificationType.OrderStatusChanged) == 1 && outbox.Sent.Count == 2, "Không lặp thông báo khi trạng thái không đổi");

// 19. Người mua hủy: người bán được báo kèm lý do
orderTwo.Status = OrderStatus.Cancelled; orderTwo.CancelledBy = OrderActor.Buyer; orderTwo.CancelReason = "Đổi ý"; await db.SaveChangesAsync();
await notifier.OrderStatusChangedAsync(orderTwo.Id);
var cancelNote = await db.Notifications.SingleAsync(n => n.UserId == "seller-2" && n.Type == NotificationType.SellerOrderUpdate);
Check(cancelNote.Message.Contains("Đổi ý") && cancelNote.Message.Contains("người mua"), "Người bán nhận thông báo hủy kèm lý do");

// 20. Yêu cầu trả hàng: người bán được báo, link tới mục Đổi trả
orderOne.Status = OrderStatus.ReturnRequested; await db.SaveChangesAsync();
await notifier.OrderStatusChangedAsync(orderOne.Id);
var returnNote = await db.Notifications.SingleAsync(n => n.UserId == "seller-1" && n.Type == NotificationType.SellerOrderUpdate);
Check(returnNote.LinkUrl == "/Seller/Returns", "Người bán nhận thông báo yêu cầu trả hàng");

// 21. Người bán tự hủy: không báo lại cho chính người bán
orderOne.Status = OrderStatus.Cancelled; orderOne.CancelledBy = OrderActor.Seller; orderOne.CancelReason = "Hết hàng"; await db.SaveChangesAsync();
await notifier.OrderStatusChangedAsync(orderOne.Id);
Check(await Count("seller-1", NotificationType.SellerOrderUpdate) == 1, "Người bán tự hủy thì không nhận thêm thông báo");
Check((await db.Notifications.OrderByDescending(n => n.Id).FirstAsync(n => n.UserId == "buyer-n")).Message.Contains("Hết hàng"), "Người mua thấy lý do người bán hủy");

// 22. Gửi cho Admin: chỉ tài khoản có vai trò Admin
await center.NotifyAdminsAsync(NotificationType.AdminShopSubmitted, 1, "Hồ sơ shop mới chờ duyệt", "Shop A vừa nộp hồ sơ", "/Admin/SellerApprovals/Details/1");
Check(await Count("admin-1", NotificationType.AdminShopSubmitted) == 1 && await Count("buyer-n", NotificationType.AdminShopSubmitted) == 0, "Chỉ Admin nhận thông báo dành cho Admin");

// 23. Link ngoài bị bỏ (chống chuyển hướng ra trang lạ), tiêu đề dài bị cắt
await center.NotifyAsync(new NotificationRequest("buyer-n", NotificationType.ShopReviewed, null, new string('t', 200), "x", "//evil.example"));
var unsafeNote = await db.Notifications.OrderByDescending(n => n.Id).FirstAsync(n => n.UserId == "buyer-n");
Check(unsafeNote.LinkUrl is null && unsafeNote.Title.Length == 150, "Bỏ link ngoài, cắt tiêu đề quá dài");
Check(NotificationCenter.IsLocalPath("/Buyer/Orders") && !NotificationCenter.IsLocalPath("//evil.example")
      && !NotificationCenter.IsLocalPath("/\\evil.example") && !NotificationCenter.IsLocalPath("https://evil.example")
      && !NotificationCenter.IsLocalPath(null), "IsLocalPath chỉ nhận đường dẫn nội bộ");

// 24. Tài khoản không có email: vẫn lưu thông báo web, không gửi email
var before = outbox.Sent.Count;
await center.NotifyAsync(new NotificationRequest("no-email", NotificationType.ShopReviewed, null, "Shop đã được duyệt", "Chúc mừng", "/Seller") { SendEmail = true });
Check(await Count("no-email") == 1 && outbox.Sent.Count == before, "Không có email thì chỉ thông báo web");

// 25. Email mẫu chung mã hóa nội dung
await center.NotifyAsync(new NotificationRequest("seller-2", NotificationType.ShopReviewed, null, "Hồ sơ shop bị từ chối", "Lý do: <img src=x onerror=alert(1)>", "/Buyer/ShopRegistration") { SendEmail = true });
var rejectMail = outbox.Sent[^1];
Check(rejectMail.Subject == "[BookHaven] Hồ sơ shop bị từ chối" && !rejectMail.HtmlBody.Contains("<img"), "Email mẫu chung có tiêu đề đúng và mã hóa HTML");

// 26. Đọc thông báo: chỉ chủ thông báo mở được; đếm chưa đọc; đánh dấu tất cả
var unreadBefore = await center.UnreadCountAsync("buyer-n");
var firstNote = await db.Notifications.AsNoTracking().FirstAsync(n => n.UserId == "buyer-n");
Check(await center.OpenAsync("seller-1", firstNote.Id) is null, "Người khác không mở được thông báo");
var opened = await center.OpenAsync("buyer-n", firstNote.Id);
Check(opened!.IsRead && opened.ReadAt is not null && await center.UnreadCountAsync("buyer-n") == unreadBefore - 1, "Mở thông báo thì đánh dấu đã đọc");
Check(await center.MarkAllReadAsync("buyer-n") == unreadBefore - 1 && await center.UnreadCountAsync("buyer-n") == 0, "Đánh dấu tất cả đã đọc");

// 27. Danh sách: mới nhất trước, chia trang
var (pageItems, totalItems) = await center.ListAsync("buyer-n", 1);
Check(totalItems == await Count("buyer-n") && pageItems[0].Id == unsafeNote.Id, "Danh sách mới nhất trước");

// 28. Lỗi khi tạo thông báo không làm hỏng thao tác chính
await center.TryAsync(_ => throw new InvalidOperationException("SMTP hỏng"), "kiểm tra");
checks++;

// 29. Xóa tài khoản thì xóa luôn thông báo (cascade)
db.Users.Remove(await db.Users.SingleAsync(u => u.Id == "no-email"));
await db.SaveChangesAsync();
Check(await Count("no-email") == 0, "Xóa tài khoản xóa luôn thông báo");

Console.WriteLine($"PASS: {addressChecks} address book checks (BUY-09) + {checks - addressChecks} notification checks (BUY-13), SQLite relational database.");

class CapturingOutbox : IEmailOutbox
{
    public List<EmailMessage> Sent { get; } = [];
    public void Enqueue(EmailMessage message) => Sent.Add(message);
}

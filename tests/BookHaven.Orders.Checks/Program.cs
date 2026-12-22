// Kiểm tra module giỏ hàng / checkout / thanh toán / đơn hàng (Quý), theo requirement mục 4, 5.2, 5.5, 6.4, 7, 12.
// Chạy: dotnet run --project tests/BookHaven.Orders.Checks
using System.ComponentModel.DataAnnotations;
using BookHaven.Web.Data;
using BookHaven.Web.Models;
using BookHaven.Web.Models.Accounts;
using BookHaven.Web.Models.Catalog;
using BookHaven.Web.Models.Ordering;
using BookHaven.Web.Services.Integration;
using BookHaven.Web.Services.Ordering;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using static BookHaven.Web.Models.Ordering.OrderStatus;

var checks = 0;
void Check(bool ok, string message) { if (!ok) throw new Exception("FAIL: " + message); checks++; }
async Task Reject<TException>(Func<Task> action, string message) where TException : Exception
{
    try { await action(); }
    catch (TException) { checks++; return; }
    throw new Exception("FAIL (expected rejection): " + message);
}

// ---------- 1. OrderStateMachine — bảng chuyển trạng thái mục 7 v1.1 (unit test, không cần DB) ----------
const OrderActor B = OrderActor.Buyer, S = OrderActor.Seller, A = OrderActor.Admin, Sys = OrderActor.System;
var allowed = new (OrderStatus From, OrderStatus To, OrderActor Actor)[]
{
    (AwaitingPayment, AwaitingConfirmation, Sys), (AwaitingPayment, Delivered, Sys), (AwaitingPayment, Cancelled, Sys),
    (AwaitingConfirmation, Shipping, S),
    (AwaitingConfirmation, Cancelled, B), (AwaitingConfirmation, Cancelled, S), (AwaitingConfirmation, Cancelled, Sys),
    (Shipping, Delivered, S), (Shipping, Delivered, A),
    (Delivered, ReturnRequested, B), (Delivered, Completed, Sys),
    (ReturnRequested, Completed, A),
    (ReturnRequested, Refunded, S), (ReturnRequested, Refunded, A),
};
foreach (var from in Enum.GetValues<OrderStatus>())
foreach (var to in Enum.GetValues<OrderStatus>())
foreach (var actor in Enum.GetValues<OrderActor>())
    Check(OrderStateMachine.CanTransition(from, to, actor) == allowed.Contains((from, to, actor)), $"Transition {from}->{to} by {actor}");
Check(Enum.GetValues<OrderStatus>().Length == 8 && OrderStateMachine.AllTransitions.Count == 10, "8 states, 10 transitions as in requirement v1.1 section 7");
foreach (var final in new[] { Completed, Cancelled, Refunded })
    Check(OrderStateMachine.NextStates(final, A).Count == 0 && OrderStateMachine.IsFinal(final), $"{final} is final");
Check(OrderStateMachine.BuyerCanCancel(AwaitingConfirmation) && !OrderStateMachine.BuyerCanCancel(AwaitingPayment)
      && !OrderStateMachine.BuyerCanCancel(Shipping), "BR-01 buyer cancels only in Chờ xác nhận");
Check(!OrderStateMachine.CanTransition(Delivered, Completed, B), "Buyer cannot complete early (money moves only after return window)");
Check(OrderStateMachine.RestocksOn(AwaitingConfirmation, Cancelled) && OrderStateMachine.RestocksOn(ReturnRequested, Refunded)
      && !OrderStateMachine.RestocksOn(Shipping, Delivered), "BR-04 restock on cancel / successful return");

var sample = new Order { Status = AwaitingConfirmation, Version = 1 };
var t0 = new DateTime(2026, 11, 20, 3, 0, 0, DateTimeKind.Utc); // 10:00 giờ VN
OrderStateMachine.Apply(sample, Shipping, S, "s1", null, t0);
OrderStateMachine.Apply(sample, Delivered, S, "s1", null, t0.AddDays(2));
OrderStateMachine.Apply(sample, Completed, Sys, null, "Hết hạn đổi trả", t0.AddDays(9));
Check(sample.Status == Completed && sample.Version == 4 && sample.Events.Count == 3, "Happy path applies and bumps version");
Check(sample.ConfirmedAt == t0 && sample.ShippedAt == t0 && sample.DeliveredAt == t0.AddDays(2) && sample.CompletedAt == t0.AddDays(9), "Seller confirm = shipping starts (SEL-04)");
Check(sample.PaidAt == t0.AddDays(2), "COD counts as paid when delivered");
try { OrderStateMachine.Apply(sample, Shipping, A, null, null, t0); throw new Exception("FAIL: Completed -> Shipping allowed"); }
catch (InvalidOrderTransitionException) { checks++; }
Check(sample.Status == Completed && sample.Version == 4, "Rejected transition leaves order unchanged");
Check(new OrderingOptions() is { PaymentTimeout.TotalMinutes: 15, ConfirmationTimeout.TotalHours: 48, ReturnWindow.TotalDays: 7 }, "Default timeouts BR-02/03/06");

// ---------- 2. Công thức phí ----------
Check(FeeCalculator.Percent(89_000, 10m) == 8_900 && FeeCalculator.Percent(105, 2.5m) == 3 && FeeCalculator.Percent(100, 0.5m) == 1, "Fee rounding to dong, half up");
Check(FeeCalculator.SellerIncome(200_000, 20_000, 4_600) == 175_400, "Seller income = items - commission - payment fee");

// ---------- 3. Luồng đặt hàng với SQLite ----------
using var connection = new SqliteConnection("Data Source=:memory:");
await connection.OpenAsync();
var dbOptions = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(connection).Options;
await using (var setup = new ApplicationDbContext(dbOptions)) await setup.Database.EnsureCreatedAsync();
var clock = new ManualClock(t0);
var licenses = new RecordingLicenses();
var notifications = new RecordingNotifications();
var vnPay = new VnPayClient(Options.Create(new VnPayOptions { TmnCode = "TESTTMN1", HashSecret = "TEST_SECRET_FOR_CHECKS_ONLY" }), Options.Create(new OrderingOptions()));

Services Make(ApplicationDbContext db)
{
    var fees = new FeeService(db, clock);
    var cart = new CartService(db, clock);
    var orders = new OrderService(db, notifications, licenses, clock, NullLogger<OrderService>.Instance);
    return new Services(db, fees, cart,
        new CheckoutService(db, cart, fees, new FakeShippingService(), notifications, clock, NullLogger<CheckoutService>.Instance),
        orders, new PaymentService(db, vnPay, orders, licenses, notifications, clock, NullLogger<PaymentService>.Instance),
        new OrderStatisticsService(db));
}

int literatureId, novelId, scienceId, sachGiay, sachCuoiCung, ebookSku, sachShopB, feeV1;
await using (var db = new ApplicationDbContext(dbOptions))
{
    foreach (var id in new[] { "sellerA", "sellerB", "buyer1", "buyer2", "buyer3" })
        db.Users.Add(new ApplicationUser { Id = id, UserName = id, Email = id + "@test.local", NormalizedEmail = (id + "@test.local").ToUpperInvariant() });
    var literature = new Category { Name = "Văn học", NormalizedName = "VĂN HỌC", Version = 1 };
    var science = new Category { Name = "Khoa học", NormalizedName = "KHOA HỌC", Version = 1 };
    db.Categories.AddRange(literature, science);
    await db.SaveChangesAsync();
    var novel = new Category { Name = "Tiểu thuyết", NormalizedName = "TIỂU THUYẾT", ParentId = literature.Id, Version = 1 };
    db.Categories.Add(novel);
    await db.SaveChangesAsync();
    (literatureId, novelId, scienceId) = (literature.Id, novel.Id, science.Id);
    var p1 = new Product { Title = "Số đỏ", CategoryId = novel.Id, SellerId = "sellerA", IsPublished = true };
    var s1 = new Sku { Product = p1, Name = "Bìa mềm", Format = BookFormat.Physical, Price = 100_000, Stock = 10 };
    var s2 = new Sku { Product = p1, Name = "Ebook", Format = BookFormat.Ebook, Price = 50_000 };
    var p2 = new Product { Title = "Bản hiếm", CategoryId = science.Id, SellerId = "sellerA", IsPublished = true };
    var s3 = new Sku { Product = p2, Name = "Bìa cứng", Format = BookFormat.Physical, Price = 300_000, Stock = 1 };
    var p3 = new Product { Title = "Vũ trụ", CategoryId = science.Id, SellerId = "sellerB", IsPublished = true };
    var s4 = new Sku { Product = p3, Name = "Bìa mềm", Format = BookFormat.Physical, Price = 200_000, Stock = 5 };
    db.Skus.AddRange(s1, s2, s3, s4);
    db.EbookFiles.Add(new EbookFile { Sku = s2, StoredName = "test-ebook.pdf", OriginalName = "so-do.pdf", SizeBytes = 1024, LicenseImageName = "test-lic.png", UploadedAt = t0 });
    // Biểu phí v1 (hiệu lực từ hôm qua): hoa hồng mặc định 10%, Văn học 8% (Tiểu thuyết kế thừa), phí thanh toán 1%.
    var v1 = new FeeVersion { EffectiveFrom = t0.AddDays(-1), DefaultCommissionPercent = 10, PaymentFeePercent = 1, CreatedAt = t0.AddDays(-1),
        CategoryRates = [new CategoryCommission { CategoryId = literature.Id, Percent = 8 }] };
    db.FeeVersions.Add(v1);
    await db.SaveChangesAsync();
    (sachGiay, ebookSku, sachCuoiCung, sachShopB, feeV1) = (s1.Id, s2.Id, s3.Id, s4.Id, v1.Id);
}

var address = new CheckoutForm { RecipientName = "Nguyễn Văn A", Phone = "0901234567", Address = "1 Võ Văn Ngân, Thủ Đức", PaymentMethod = PaymentMethod.Cod };
CheckoutForm VnPayForm() => new() { RecipientName = address.RecipientName, Phone = address.Phone, Address = address.Address, PaymentMethod = PaymentMethod.VnPay };
async Task<int?> Stock(int skuId) { await using var db = new ApplicationDbContext(dbOptions); return (await db.Skus.FindAsync(skuId))!.Stock; }
async Task<Order> Reload(int orderId) { await using var db = new ApplicationDbContext(dbOptions); return await db.Orders.Include(x => x.Events).Include(x => x.Items).SingleAsync(x => x.Id == orderId); }

// ---- BUY-07 giỏ hàng + chọn món, BR-16 ----
int groupA, orderA, orderB;
await using (var db = new ApplicationDbContext(dbOptions))
{
    var s = Make(db);
    await s.Cart.AddAsync("buyer1", sachGiay, 2);
    await s.Cart.AddAsync("buyer1", sachGiay, 1);
    await s.Cart.AddAsync("buyer1", sachShopB, 1);
    var view = await s.Cart.GetAsync("buyer1");
    Check(view.Shops.Count == 2 && view.Count == 4 && view.ItemsTotal == 500_000, "Cart groups by seller and merges quantity");
    await Reject<ValidationException>(() => s.Cart.AddAsync("buyer1", sachGiay, 8), "Cart quantity above stock");
    await Reject<ValidationException>(() => s.Cart.AddAsync("buyer1", sachGiay, 0), "Cart zero quantity");
    await Reject<ValidationException>(() => s.Cart.AddAsync("sellerA", sachGiay, 1), "Seller buys own product");
    await s.Cart.AddAsync("buyer1", ebookSku, 1);
    await Reject<ValidationException>(() => s.Cart.AddAsync("buyer1", ebookSku, 1), "Ebook quantity above 1");
    await Reject<ValidationException>(() => s.Checkout.PlaceOrderAsync("buyer1", address), "BR-16 ebook with COD");
    Check(await s.Cart.CountAsync("buyer1") == 5 && await Stock(sachGiay) == 10, "BR-16 rejection changes nothing");

    // Bỏ chọn ebook: chỉ thanh toán các món được chọn.
    var lines = (await s.Cart.GetAsync("buyer1")).Shops.SelectMany(x => x.Lines).ToList();
    await s.Cart.SetSelectionAsync("buyer1", lines.Where(l => l.Format == BookFormat.Physical).Select(l => l.CartItemId).ToList());
    view = await s.Cart.GetAsync("buyer1");
    Check(view.SelectedCount == 4 && view.ItemsTotal == 500_000 && !view.HasEbook && view.AllBuyable, "Totals count only selected items");
    var quote = await s.Checkout.QuoteAsync("buyer1");
    Check(quote.Orders.Count == 2 && quote.ShippingTotal == 60_000 && quote.GrandTotal == 560_000, "Quote: 2 shops → 2 child orders, shipping per shop");

    var result = await s.Checkout.PlaceOrderAsync("buyer1", address);
    groupA = result.Group.Id;
    var a = result.Group.Orders.Single(o => o.SellerId == "sellerA");
    var b = result.Group.Orders.Single(o => o.SellerId == "sellerB");
    (orderA, orderB) = (a.Id, b.Id);
    Check(result.Payment is null && result.Group.Orders.Count == 2, "BUY-08: 1 order group, 2 child orders");
    Check(a.Status == AwaitingConfirmation && b.Status == AwaitingConfirmation && a.PaidAt is null, "COD orders await confirmation, unpaid");
    Check(a.ItemsTotal == 300_000 && a.ShippingFee == FakeShippingService.FlatFee && a.Total == 330_000, "Order A totals");
    Check(a.Items.Single().CommissionRate == 8m && a.CommissionAmount == 24_000, "Child category inherits parent commission (8%)");
    Check(b.Items.Single().CommissionRate == 10m && b.CommissionAmount == 20_000, "Category without own rate uses default (10%)");
    Check(a.PaymentFeeRate == 1m && a.PaymentFeeAmount == 3_300 && a.SellerIncome == 300_000 - 24_000 - 3_300, "Payment fee applies to COD; seller income");
    Check(a.FeeVersionId == feeV1, "Order records the fee version used");
    Check(await Stock(sachGiay) == 7 && await Stock(sachShopB) == 4, "BR-04 stock decremented at order creation");
    var left = (await s.Cart.GetAsync("buyer1")).Shops.SelectMany(x => x.Lines).ToList();
    Check(left.Count == 1 && left[0].Format == BookFormat.Ebook && !left[0].IsSelected, "Unselected item stays in cart");
    Check(notifications.Placed.Contains(groupA), "Order confirmation notification sent");
}

// ---- ADM-06 cấu hình phí, BR-10 ----
await using (var db = new ApplicationDbContext(dbOptions))
{
    var fees = new FeeService(db, clock);
    await Reject<ValidationException>(() => fees.SaveAsync(new FeeVersionForm { DefaultCommissionPercent = 60, PaymentFeePercent = 2 }, "admin"), "Commission above 50%");
    await Reject<ValidationException>(() => fees.SaveAsync(new FeeVersionForm { DefaultCommissionPercent = 5, PaymentFeePercent = 11 }, "admin"), "Payment fee above 10%");
    await Reject<ValidationException>(() => fees.SaveAsync(new FeeVersionForm { DefaultCommissionPercent = 5.555m, PaymentFeePercent = 2 }, "admin"), "More than 2 decimals");
    await Reject<ValidationException>(() => fees.SaveAsync(new FeeVersionForm { DefaultCommissionPercent = 5, PaymentFeePercent = 2, CategoryPercents = new() { [9999] = 5 } }, "admin"), "Unknown category");
    var v2 = await fees.SaveAsync(new FeeVersionForm { DefaultCommissionPercent = 15, PaymentFeePercent = 2, CategoryPercents = new() { [literatureId] = 8 } }, "admin");
    Check(v2.EffectiveFrom == t0, "Saved fees apply from now");
    var now = await fees.GetScheduleAsync();
    Check(now.VersionId == v2.Id && now.CommissionPercentFor(scienceId) == 15m && now.CommissionPercentFor(novelId) == 8m && now.PaymentFeePercent == 2m, "New fees apply to new orders");
    Check((await fees.GetScheduleAsync(t0.AddHours(-1))).VersionId == feeV1 && (await fees.ListAsync()).Count == 2, "Previous settings kept as history");
    var a = await Reload(orderA);
    Check(a.CommissionAmount == 24_000 && a.PaymentFeeRate == 1m && a.FeeVersionId == feeV1, "BR-10 old order keeps fee snapshot");
}

// ---- BR-01 hủy đơn, yêu cầu hủy, vòng đời đầy đủ ----
await using (var db = new ApplicationDbContext(dbOptions))
{
    var s = Make(db);
    await Reject<ValidationException>(() => s.Orders.CancelAsync(orderA, B, "buyer2", null), "Other buyer cannot cancel");
    await Reject<ValidationException>(() => s.Orders.CancelAsync(orderA, B, "buyer1", null, expectedVersion: 99), "Stale version on cancel");
    await s.Orders.CancelAsync(orderA, B, "buyer1", null, 1);
    Check(await Stock(sachGiay) == 10, "Cancel returns stock");
    var a = await Reload(orderA);
    Check(a.Status == Cancelled && a.CancelledBy == B && a.RefundStatus == RefundStatus.None, "Unpaid COD cancel: no refund");

    await Reject<ValidationException>(() => s.Orders.TransitionAsync(orderB, Shipping, S, "sellerA"), "Other seller cannot confirm");
    await Reject<InvalidOrderTransitionException>(() => s.Orders.TransitionAsync(orderB, Shipping, A, "admin"), "Admin does not confirm for seller");
    await Reject<InvalidOrderTransitionException>(() => s.Orders.CancelAsync(orderB, A, "admin", "Thử"), "Admin cannot cancel (ADM-04 only updates shipping)");
    await s.Orders.TransitionAsync(orderB, Shipping, S, "sellerB");
    await Reject<InvalidOrderTransitionException>(() => s.Orders.CancelAsync(orderB, B, "buyer1", null), "BR-01 buyer cannot cancel once shipping");
    await s.Orders.TransitionAsync(orderB, Delivered, A, "admin", "Admin cập nhật vận chuyển");
    await Reject<InvalidOrderTransitionException>(() => s.Orders.TransitionAsync(orderB, Completed, B, "buyer1"), "Buyer cannot complete");
    await s.Orders.TransitionAsync(orderB, Completed, Sys, null, "Hết hạn đổi trả");
    var b = await Reload(orderB);
    Check(b.Status == Completed && b.PaidAt is not null && b.Events.Count == 4, "Full lifecycle persisted with history");
    Check(await Stock(sachShopB) == 4, "Completed order keeps stock decremented");

    // SEL-04: seller hủy khi hết hàng (bắt buộc lý do) → trả tồn kho.
    await s.Cart.AddAsync("buyer2", sachShopB, 2);
    var soldOut = (await s.Checkout.PlaceOrderAsync("buyer2", address)).Group.Orders.Single();
    Check(await Stock(sachShopB) == 2 && soldOut.CommissionAmount == 60_000 && soldOut.PaymentFeeRate == 2m, "New order uses new fees (15%, 2%)");
    await Reject<ValidationException>(() => s.Orders.CancelAsync(soldOut.Id, S, "sellerB", " "), "Seller cancel needs reason");
    await s.Orders.CancelAsync(soldOut.Id, S, "sellerB", "Hết hàng");
    soldOut = await Reload(soldOut.Id);
    Check(soldOut.Status == Cancelled && soldOut.CancelledBy == S && soldOut.RefundStatus == RefundStatus.None && await Stock(sachShopB) == 4, "Seller cancels (out of stock) → stock back, COD no refund");

    // Đổi trả: Đã giao → Trả hàng → Đã hoàn tiền.
    await s.Cart.AddAsync("buyer2", sachShopB, 1);
    var ret = (await s.Checkout.PlaceOrderAsync("buyer2", address)).Group.Orders.Single();
    foreach (var (to, actor, who) in new[] { (Shipping, S, "sellerB"), (Delivered, S, "sellerB") })
        await s.Orders.TransitionAsync(ret.Id, to, actor, who);
    await Reject<InvalidOrderTransitionException>(() => s.Orders.TransitionAsync(ret.Id, ReturnRequested, S, "sellerB"), "Only buyer requests a return");
    await s.Orders.TransitionAsync(ret.Id, ReturnRequested, B, "buyer2", "Sách bị rách");
    await s.Orders.TransitionAsync(ret.Id, Refunded, S, "sellerB", "Đã nhận hàng hoàn");
    ret = await Reload(ret.Id);
    Check(ret.Status == Refunded && ret.RefundStatus == RefundStatus.Pending && ret.RefundAmount == ret.Total && await Stock(sachShopB) == 4, "Return accepted → refunded, stock back, refund pending");
}

// ---- BR-05: hai người cùng mua cuốn cuối cùng ----
await using (var db1 = new ApplicationDbContext(dbOptions))
await using (var db2 = new ApplicationDbContext(dbOptions))
{
    var s1 = Make(db1); var s2 = Make(db2);
    await s1.Cart.AddAsync("buyer1", sachCuoiCung, 1);
    await s2.Cart.AddAsync("buyer2", sachCuoiCung, 1);
    await s1.Cart.AddAsync("buyer1", sachGiay, 1);
    _ = await db2.Skus.SingleAsync(x => x.Id == sachCuoiCung); // buyer2 đã đọc Stock = 1 trước khi buyer1 đặt
    var placed = await s1.Checkout.PlaceOrderAsync("buyer1", address);
    Check(placed.Group.Orders.Single().Items.Count == 2, "Only selected items ordered (ebook stays unselected)");
    await Reject<ValidationException>(() => s2.Checkout.PlaceOrderAsync("buyer2", address), "Second buyer of the last copy");
    Check(await Stock(sachCuoiCung) == 0 && await Stock(sachGiay) == 9, "Last copy sold exactly once");
    Check(await s2.Cart.CountAsync("buyer2") == 1, "Failed checkout keeps cart");
}
await using (var db = new ApplicationDbContext(dbOptions))
{
    var s = Make(db);
    await db.CartItems.Where(x => x.BuyerId == "buyer2").ExecuteDeleteAsync();
    await s.Cart.AddAsync("buyer2", sachGiay, 2);
    db.CartItems.Add(new CartItem { BuyerId = "buyer2", SkuId = sachCuoiCung, Quantity = 1, AddedAt = t0 });
    await db.SaveChangesAsync();
    await Reject<ValidationException>(() => s.Checkout.PlaceOrderAsync("buyer2", address), "Out of stock on a later line");
    Check(await Stock(sachGiay) == 9, "Rollback restores earlier stock decrements");
    await db.CartItems.Where(x => x.BuyerId == "buyer2").ExecuteDeleteAsync();
}

// ---- VNPay: chữ ký, mã IPN, xử lý 1 lần (NFR-09), ebook (BR-16), thất bại → hủy ----
Dictionary<string, string> Callback(Payment p, string response = "00", long? amount = null)
{
    var data = new Dictionary<string, string>
    {
        ["vnp_TmnCode"] = "TESTTMN1", ["vnp_Amount"] = ((amount ?? p.Amount) * 100).ToString(), ["vnp_BankCode"] = "NCB",
        ["vnp_OrderInfo"] = "Thanh toan don hang", ["vnp_ResponseCode"] = response, ["vnp_TransactionStatus"] = response == "00" ? "00" : "02",
        ["vnp_TransactionNo"] = "14000001", ["vnp_TxnRef"] = p.TxnRef, ["vnp_PayDate"] = "20261120100000"
    };
    data["vnp_SecureHash"] = vnPay.SignParameters(data);
    return data;
}
await using (var db = new ApplicationDbContext(dbOptions))
{
    var s = Make(db);
    var url = vnPay.CreatePaymentUrl(new VnPayPaymentRequest("TXN1", 150_000, "Thanh toan don hang BH1", "https://localhost/return", "127.0.0.1", t0));
    var query = Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(new Uri(url).Query).ToDictionary(x => x.Key, x => x.Value.ToString());
    Check(vnPay.VerifySignature(query) && query["vnp_Amount"] == "15000000" && query["vnp_CreateDate"] == "20261120100000" && query["vnp_ExpireDate"] == "20261120101500", "Payment URL signed, amount x100, GMT+7, expires in 15 min");
    query["vnp_Amount"] = "100";
    Check(!vnPay.VerifySignature(query), "Tampered URL fails signature");
    var demoClient = new VnPayClient(Options.Create(new VnPayOptions { TmnCode = "TESTTMN1", HashSecret = "X" }), Options.Create(new OrderingOptions { PaymentTimeout = TimeSpan.FromMinutes(2) }));
    Check(demoClient.CreatePaymentUrl(new VnPayPaymentRequest("TXN2", 1_000, "x", "https://localhost/r", "127.0.0.1", t0)).Contains("vnp_ExpireDate=20261120100200"), "Configured payment timeout drives vnp_ExpireDate");

    // buyer1 còn ebook (chưa chọn) trong giỏ → chọn và thanh toán VNPay.
    var ebookLine = (await s.Cart.GetAsync("buyer1")).Shops.SelectMany(x => x.Lines).Single();
    await s.Cart.SetSelectionAsync("buyer1", [ebookLine.CartItemId]);
    var ebookOrder = await s.Checkout.PlaceOrderAsync("buyer1", VnPayForm());
    var payment = ebookOrder.Payment!;
    var order = ebookOrder.Group.Orders.Single();
    Check(order.Status == AwaitingPayment && order.IsEbookOnly && order.ShippingFee == 0 && payment.Amount == 50_000, "Ebook order awaits payment, no shipping");
    Check(order.PaymentFeeAmount == 1_000 && order.CommissionAmount == 4_000, "Ebook fees: 2% payment, 8% novel commission");

    var forged = Callback(payment); forged["vnp_Amount"] = "100";
    Check((await s.Payments.ProcessVnPayCallbackAsync(forged)).RspCode == "97", "IPN rejects invalid signature (97)");
    Check((await s.Payments.ProcessVnPayCallbackAsync(Callback(payment, amount: 1))).RspCode == "04", "IPN rejects wrong amount (04)");
    Check((await s.Payments.ProcessVnPayCallbackAsync(Callback(new Payment { TxnRef = "NOPE", Amount = 50_000 }))).RspCode == "01", "IPN unknown order (01)");
    var ok = await s.Payments.ProcessVnPayCallbackAsync(Callback(payment));
    Check(ok.RspCode == "00" && ok.PaymentSucceeded, "IPN success (00)");
    var again = await s.Payments.ProcessVnPayCallbackAsync(Callback(payment));
    Check(again.RspCode == "02" && licenses.Granted.Count(x => x == order.Id) == 1, "Second callback ignored (02), license granted once");
    order = await Reload(order.Id);
    var stored = await db.Payments.AsNoTracking().SingleAsync(x => x.Id == payment.Id);
    Check(order.Status == Delivered && order.PaidAt is not null, "BR-16: paid ebook order goes straight to Đã giao");
    Check(stored.Status == PaymentStatus.Succeeded && stored.TransactionNo == "14000001"
          && stored.RawResponse!.Contains("vnp_TxnRef") && !stored.RawResponse.Contains("vnp_SecureHash"), "Payment stores transaction no and raw gateway response");

    // Sách giấy + ebook cùng shop → 2 đơn con; thanh toán thất bại → cả hai hủy, trả tồn kho.
    await s.Cart.AddAsync("buyer3", sachGiay, 1);
    await s.Cart.AddAsync("buyer3", ebookSku, 1);
    var mixed = await s.Checkout.PlaceOrderAsync("buyer3", VnPayForm());
    Check(mixed.Group.Orders.Count == 2 && mixed.Group.Orders.All(o => o.SellerId == "sellerA")
          && mixed.Group.Orders.Single(o => o.IsEbookOnly).ShippingFee == 0 && mixed.Group.Orders.Single(o => !o.IsEbookOnly).ShippingFee == 30_000,
          "Same shop: paper and ebook split into 2 child orders, ebook without shipping");
    Check(await Stock(sachGiay) == 8 && mixed.Payment!.Amount == 180_000, "One payment for the order group");
    var failedPay = await s.Payments.ProcessVnPayCallbackAsync(Callback(mixed.Payment!, "24"));
    Check(failedPay.RspCode == "00" && !failedPay.PaymentSucceeded, "Failed payment acknowledged");
    var cancelled = await db.Orders.AsNoTracking().Where(x => x.OrderGroupId == mixed.Group.Id).ToListAsync();
    Check(cancelled.All(o => o.Status == Cancelled && o.CancelledBy == Sys && o.RefundStatus == RefundStatus.None) && await Stock(sachGiay) == 9,
          "BUY-08: failed online payment → Đã hủy, stock returned");
    Check(cancelled.All(o => notifications.Changed.Contains(o.Id)) && !notifications.Placed.Contains(mixed.Group.Id),
          "BUY-13: failed online payment notifies each cancelled order, no order-placed notification");

    // Quá 15 phút: job hủy, sau đó VNPay mới báo thành công → đơn vẫn hủy, chờ hoàn tiền.
    await s.Cart.AddAsync("buyer3", sachGiay, 1);
    var late = await s.Checkout.PlaceOrderAsync("buyer3", VnPayForm());
    var lateOrder = late.Group.Orders.Single();
    await s.Orders.CancelAsync(lateOrder.Id, Sys, null, "Quá 15 phút chưa thanh toán");
    Check(await Stock(sachGiay) == 9, "BR-03 timeout releases stock");
    await s.Payments.ProcessVnPayCallbackAsync(Callback(late.Payment!));
    lateOrder = await Reload(lateOrder.Id);
    Check(lateOrder.Status == Cancelled && lateOrder.RefundStatus == RefundStatus.Pending, "Late payment on cancelled order → refund pending");

    // Job quá hạn đã đóng giao dịch (Failed, chưa có mã phản hồi) rồi VNPay mới báo thành công → vẫn ghi nhận và chờ hoàn tiền.
    await s.Cart.AddAsync("buyer3", sachGiay, 1);
    var closed = await s.Checkout.PlaceOrderAsync("buyer3", VnPayForm());
    await s.Orders.CancelAsync(closed.Group.Orders.Single().Id, Sys, null, "Quá hạn thanh toán");
    await db.Payments.Where(p => p.Id == closed.Payment!.Id).ExecuteUpdateAsync(u => u.SetProperty(p => p.Status, PaymentStatus.Failed));
    db.ChangeTracker.Clear();
    Check((await s.Payments.ProcessVnPayCallbackAsync(Callback(closed.Payment!, "24"))).RspCode == "02", "Late failure on a closed payment changes nothing");
    var lateSuccess = await s.Payments.ProcessVnPayCallbackAsync(Callback(closed.Payment!));
    var closedOrder = await Reload(closed.Group.Orders.Single().Id);
    Check(lateSuccess is { RspCode: "00", PaymentSucceeded: true, PaidAfterCancel: true }, "Late success after the timeout job is accepted, buyer told about the refund");
    Check(closedOrder.Status == Cancelled && closedOrder.RefundStatus == RefundStatus.Pending && closedOrder.RefundAmount == closedOrder.Total && await Stock(sachGiay) == 9,
        "Late success after the timeout job → order stays cancelled, refund pending");
    var lateAgain = await s.Payments.ProcessVnPayCallbackAsync(Callback(closed.Payment!));
    Check(lateAgain is { RspCode: "02", PaymentSucceeded: true, PaidAfterCancel: true }, "Second late callback keeps the same answer");

    // Đơn bị đổi ngay lúc đang ghi kết quả thanh toán (xung đột Version) → đọc lại và xử lý tiếp, không báo lỗi 500.
    await s.Cart.AddAsync("buyer3", sachGiay, 1);
    var contested = await s.Checkout.PlaceOrderAsync("buyer3", VnPayForm());
    var conflictOnce = new ConflictOnce();
    await using (var racing = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(connection).AddInterceptors(conflictOnce).Options))
    {
        var retried = await Make(racing).Payments.ProcessVnPayCallbackAsync(Callback(contested.Payment!));
        Check(conflictOnce.Thrown && retried is { RspCode: "00", PaymentSucceeded: true, PaidAfterCancel: false }, "Concurrency conflict during callback is retried");
    }
    Check((await Reload(contested.Group.Orders.Single().Id)).Status == AwaitingConfirmation, "Retried callback confirms payment once");
    db.ChangeTracker.Clear();
    await s.Orders.CancelAsync(contested.Group.Orders.Single().Id, B, "buyer3", null);

    // Số lượng cực lớn không được tràn số thành số âm.
    await s.Cart.AddAsync("buyer3", sachGiay, 1);
    await Reject<ValidationException>(() => s.Cart.AddAsync("buyer3", sachGiay, int.MaxValue), "Huge quantity does not overflow the cart");
    Check((await s.Cart.GetAsync("buyer3")).Count == 1, "Cart unchanged after huge quantity");
    await db.CartItems.Where(x => x.BuyerId == "buyer3").ExecuteDeleteAsync();

    // Thành công với đơn hỗn hợp: đơn sách giấy chờ xác nhận, đơn ebook đã giao.
    await s.Cart.AddAsync("buyer3", sachGiay, 1);
    await s.Cart.AddAsync("buyer3", ebookSku, 1);
    var mixedOk = await s.Checkout.PlaceOrderAsync("buyer3", VnPayForm());
    await s.Payments.ProcessVnPayCallbackAsync(Callback(mixedOk.Payment!));
    var after = await db.Orders.AsNoTracking().Where(x => x.OrderGroupId == mixedOk.Group.Id).ToListAsync();
    var ebookId = after.Single(o => o.IsEbookOnly).Id;
    Check(after.Single(o => !o.IsEbookOnly).Status == AwaitingConfirmation && after.Single(o => o.IsEbookOnly).Status == Delivered
          && licenses.Granted.Contains(ebookId) && !licenses.Granted.Contains(after.Single(o => !o.IsEbookOnly).Id), "Mixed payment: paper awaits confirmation, ebook delivered");

    // BR-17: khiếu nại ebook được chấp nhận → thu hồi quyền và hoàn tiền.
    await s.Orders.TransitionAsync(ebookId, ReturnRequested, B, "buyer3", "Tệp không mở được");
    await s.Orders.TransitionAsync(ebookId, Refunded, A, "admin", "Chấp nhận khiếu nại");
    Check(licenses.Revoked.Contains(ebookId) && (await Reload(ebookId)).RefundStatus == RefundStatus.Pending, "Ebook complaint accepted → license revoked, refund pending");
}

// ---- Số liệu dashboard (mục 12) ----
await using (var db = new ApplicationDbContext(dbOptions))
{
    var stats = await Make(db).Statistics.GetAsync();
    var completed = await db.Orders.Where(x => x.Status == Completed).ToListAsync();
    Check(stats.Gmv == completed.Sum(x => x.Total) && stats.Gmv == 230_000 && stats.CompletedCount == 1, "GMV = total of completed orders");
    Check(stats.PlatformRevenue == 20_000 + 2_300 && stats.TakeRatePercent == 9.70m, "Platform revenue and take rate");
    Check(stats.OrderCount == await db.Orders.CountAsync(), "Order count = all child orders (v1.1 section 12)");
}

// ---- Đơn giá trị nhỏ + phí cao nhất cho phép: thu nhập người bán không âm; ebook đang sở hữu không mua lại được ----
await using (var db = new ApplicationDbContext(dbOptions))
{
    var s = Make(db);
    await s.Fees.SaveAsync(new FeeVersionForm { DefaultCommissionPercent = 50, PaymentFeePercent = 10 }, "admin");
    await db.Skus.Where(x => x.Id == sachShopB).ExecuteUpdateAsync(u => u.SetProperty(x => x.Price, 1_000));
    await s.Cart.AddAsync("buyer3", sachShopB, 1);
    var tiny = (await s.Checkout.PlaceOrderAsync("buyer3", address)).Group.Orders.Single();
    Check(tiny.CommissionAmount == 500 && tiny.PaymentFeeAmount == 500 && tiny.SellerIncome == 0, "Payment fee is capped so seller income never goes negative");

    db.EbookLicenses.Add(new EbookLicense { BuyerId = "buyer2", SkuId = ebookSku, OrderId = tiny.Id, GrantedAt = t0 });
    await db.SaveChangesAsync();
    await Reject<ValidationException>(() => s.Cart.AddAsync("buyer2", ebookSku, 1), "Ebook already owned cannot be bought again");
    db.CartItems.Add(new CartItem { BuyerId = "buyer2", SkuId = ebookSku, Quantity = 1, IsSelected = true, AddedAt = t0 });
    await db.SaveChangesAsync();
    await Reject<ValidationException>(() => s.Checkout.PlaceOrderAsync("buyer2", VnPayForm()), "Checkout also blocks an ebook bought after it was added to the cart");
    await db.EbookLicenses.Where(l => l.BuyerId == "buyer2").ExecuteUpdateAsync(u => u.SetProperty(l => l.DownloadCount, 5));
    Check((await s.Checkout.PlaceOrderAsync("buyer2", VnPayForm())).Group.Orders.Single().IsEbookOnly, "Ebook with no downloads left can be bought again");
}

// vnp_IpAddr phải là IPv4 (lỗi cũ: ::1 → 0.0.0.1)
Check(PaymentService.ClientIp(System.Net.IPAddress.IPv6Loopback) == "127.0.0.1"
    && PaymentService.ClientIp(System.Net.IPAddress.Parse("::ffff:10.0.0.5")) == "10.0.0.5"
    && PaymentService.ClientIp(null) == "127.0.0.1", "Client IP normalized to IPv4 for VNPay");

Console.WriteLine($"PASS: {checks} order checks (state machine + SQLite relational database).");

record Services(ApplicationDbContext Db, FeeService Fees, CartService Cart, CheckoutService Checkout, OrderService Orders, PaymentService Payments, OrderStatisticsService Statistics);

class ConflictOnce : Microsoft.EntityFrameworkCore.Diagnostics.SaveChangesInterceptor
{
    public bool Thrown { get; private set; }
    public override ValueTask<Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<int>> SavingChangesAsync(
        Microsoft.EntityFrameworkCore.Diagnostics.DbContextEventData eventData, Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<int> result, CancellationToken ct = default)
    {
        if (Thrown) return base.SavingChangesAsync(eventData, result, ct);
        Thrown = true;
        throw new DbUpdateConcurrencyException("Giả lập đơn vừa bị job tự hủy đổi trạng thái");
    }
}

class ManualClock(DateTime utcNow) : TimeProvider
{
    public DateTime UtcNow { get; set; } = utcNow;
    public override DateTimeOffset GetUtcNow() => new(UtcNow, TimeSpan.Zero);
}

class RecordingLicenses : IEbookLicenseService
{
    public List<int> Granted { get; } = [];
    public List<int> Revoked { get; } = [];
    public Task GrantForOrderAsync(int orderId, CancellationToken ct = default) { Granted.Add(orderId); return Task.CompletedTask; }
    public Task RevokeForOrderAsync(int orderId, CancellationToken ct = default) { Revoked.Add(orderId); return Task.CompletedTask; }
}

class RecordingNotifications : INotificationService
{
    public List<int> Placed { get; } = [];
    public List<int> Changed { get; } = [];
    public Task OrderPlacedAsync(int orderGroupId, CancellationToken ct = default) { Placed.Add(orderGroupId); return Task.CompletedTask; }
    public Task OrderStatusChangedAsync(int orderId, CancellationToken ct = default) { Changed.Add(orderId); return Task.CompletedTask; }
}

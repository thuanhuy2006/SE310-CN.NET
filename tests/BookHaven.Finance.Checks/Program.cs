// Kiểm tra module vận chuyển, đổi trả, tranh chấp, ví & chi trả (Thuận).
// Chạy: dotnet run --project tests/BookHaven.Finance.Checks
using System.ComponentModel.DataAnnotations;
using BookHaven.Web.Data;
using BookHaven.Web.Models.Finance;
using BookHaven.Web.Models.Ordering;
using BookHaven.Web.Services.Finance;
using BookHaven.Web.Services.Integration;
using BookHaven.Web.Models.Accounts;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

var checks = 0;
void Check(bool ok, string message) { if (!ok) throw new Exception("FAIL: " + message); checks++; }
async Task Reject<TException>(Func<Task> action, string message) where TException : Exception
{
    try { await action(); }
    catch (TException) { checks++; return; }
    throw new Exception("FAIL (expected rejection): " + message);
}

// ---------- 1. SellerIncomeCalculator ----------
var b1 = SellerIncomeCalculator.Calculate(200_000, 16_000, 4_000);
Check(b1.ItemsTotal == 200_000 && b1.CommissionAmount == 16_000 && b1.PaymentFeeAmount == 4_000 && b1.SellerIncome == 180_000,
    "SellerIncome = ItemsTotal - Commission - PaymentFee");

var orderWithShipping = new Order
{
    ItemsTotal = 150_000,
    ShippingFee = 30_000,
    Total = 180_000,
    CommissionAmount = 12_000,
    PaymentFeeAmount = 3_000,
    SellerIncome = 135_000
};
var b2 = SellerIncomeCalculator.Calculate(orderWithShipping);
Check(b2.SellerIncome == 135_000, "ShippingFee is excluded from SellerIncome (BR-09)");

var b3 = SellerIncomeCalculator.CalculateFromRates(100_000, 8m, 2m);
Check(b3.CommissionAmount == 8_000 && b3.PaymentFeeAmount == 2_000 && b3.SellerIncome == 90_000,
    "CalculateFromRates uses snapshot percentages");

// ---------- 2. ShippingService (IShippingService) ----------
IShippingService shipping = new ShippingService();
Check(shipping.QuoteFee("seller1", hasPhysicalItems: true) == ShippingService.FlatFee, "Physical order flat shipping fee");
Check(shipping.QuoteFee("seller1", hasPhysicalItems: false) == 0, "Ebook-only order shipping fee is 0");

// ---------- 3. SQLite schema + ShipmentService + IWalletService (NFR-09) ----------
using var connection = new SqliteConnection("Data Source=:memory:");
await connection.OpenAsync();
var dbOptions = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(connection).Options;
await using (var setup = new ApplicationDbContext(dbOptions))
    await setup.Database.EnsureCreatedAsync();

var t0 = new DateTime(2026, 11, 20, 3, 0, 0, DateTimeKind.Utc);
var clock = new FixedClock(t0);

int completedOrderId, pendingOrderId, refundedOrderId, ebookOrderId;
await using (var db = new ApplicationDbContext(dbOptions))
{
    foreach (var id in new[] { "seller1", "buyer1", "admin1" })
        db.Users.Add(new ApplicationUser { Id = id, UserName = id, Email = id + "@test.local" });

    var group = new OrderGroup
    {
        Code = "GRP001", BuyerId = "buyer1", PaymentMethod = PaymentMethod.Cod,
        RecipientName = "Nguyễn Văn A", Phone = "0901234567", Address = "Thủ Đức",
        ItemsTotal = 500_000, ShippingTotal = 60_000, GrandTotal = 560_000, CreatedAt = t0
    };
    db.OrderGroups.Add(group);
    await db.SaveChangesAsync();

    var o1 = new Order
    {
        Code = "ORD-COMP-1", OrderGroupId = group.Id, SellerId = "seller1", Status = OrderStatus.Completed,
        IsEbookOnly = false, ItemsTotal = 200_000, ShippingFee = 30_000, Total = 230_000,
        CommissionAmount = 16_000, PaymentFeeRate = 2m, PaymentFeeAmount = 4_000, SellerIncome = 180_000,
        CreatedAt = t0, CompletedAt = t0, Version = 1
    };
    var o2 = new Order
    {
        Code = "ORD-PEND-2", OrderGroupId = group.Id, SellerId = "seller1", Status = OrderStatus.Delivered,
        IsEbookOnly = false, ItemsTotal = 100_000, ShippingFee = 30_000, Total = 130_000,
        CommissionAmount = 8_000, PaymentFeeRate = 2m, PaymentFeeAmount = 2_000, SellerIncome = 90_000,
        CreatedAt = t0, Version = 1
    };
    var o3 = new Order
    {
        Code = "ORD-REF-3", OrderGroupId = group.Id, SellerId = "seller1", Status = OrderStatus.Refunded,
        IsEbookOnly = false, ItemsTotal = 150_000, ShippingFee = 30_000, Total = 180_000,
        CommissionAmount = 12_000, PaymentFeeRate = 2m, PaymentFeeAmount = 3_000, SellerIncome = 135_000,
        CreatedAt = t0, Version = 1
    };
    var o4 = new Order
    {
        Code = "ORD-EBK-4", OrderGroupId = group.Id, SellerId = "seller1", Status = OrderStatus.Delivered,
        IsEbookOnly = true, ItemsTotal = 50_000, ShippingFee = 0, Total = 50_000,
        CommissionAmount = 4_000, PaymentFeeRate = 2m, PaymentFeeAmount = 1_000, SellerIncome = 45_000,
        CreatedAt = t0, Version = 1
    };
    db.Orders.AddRange(o1, o2, o3, o4);
    await db.SaveChangesAsync();
    (completedOrderId, pendingOrderId, refundedOrderId, ebookOrderId) = (o1.Id, o2.Id, o3.Id, o4.Id);
}

// 3a. ShipmentService: sinh mã vận đơn, idempotent, chặn ebook, cập nhật trạng thái
await using (var db = new ApplicationDbContext(dbOptions))
{
    IShipmentService shipments = new ShipmentService(db, clock);
    var s1 = await shipments.CreateForOrderAsync(pendingOrderId, "seller1");
    Check(s1.TrackingCode.StartsWith("BH") && s1.CodAmount == 130_000 && s1.Status == ShipmentStatus.InTransit && s1.Events.Count == 1,
        "Shipment created with tracking code, COD amount and event");
    var s1Again = await shipments.CreateForOrderAsync(pendingOrderId, "seller1");
    Check(s1Again.Id == s1.Id && s1Again.TrackingCode == s1.TrackingCode, "CreateForOrderAsync is idempotent");
    var s1Delivered = await shipments.UpdateStatusAsync(pendingOrderId, ShipmentStatus.Delivered, OrderActor.Seller, "seller1", "Đã giao thành công");
    Check(s1Delivered.Status == ShipmentStatus.Delivered && s1Delivered.DeliveredAt is not null && s1Delivered.Events.Count == 2,
        "UpdateStatusAsync records history and DeliveredAt");
    await Reject<ValidationException>(() => shipments.CreateForOrderAsync(ebookOrderId, "seller1"),
        "Ebook-only order cannot create shipment");
}

// 3b. IWalletService: chỉ ghi có đơn Hoàn tất, ghi có đúng 1 lần (idempotent)
await using (var db = new ApplicationDbContext(dbOptions))
{
    IWalletService wallets = new WalletService(db, clock);
    await Reject<ValidationException>(() => wallets.CreditCompletedOrderAsync(pendingOrderId),
        "Cannot credit order that is not Completed (BR-08)");

    var first = await wallets.CreditCompletedOrderAsync(completedOrderId);
    Check(first.Applied && first.Wallet.AvailableBalance == 180_000 && first.Wallet.TotalEarned == 180_000 && first.Entries.Count == 3,
        "CreditCompletedOrderAsync credits net income and writes 3 ledger entries");
    Check(first.Entries.Sum(e => e.Amount) == 180_000 && first.Entries[^1].BalanceAfter == 180_000,
        "Ledger entries sum to SellerIncome and end at AvailableBalance");

    var second = await wallets.CreditCompletedOrderAsync(completedOrderId);
    Check(!second.Applied && second.Wallet.AvailableBalance == 180_000,
        "CreditCompletedOrderAsync is idempotent on repeated calls");
}

// 3c. RecordRefundAsync cho đơn hoàn tiền (chưa ghi có ví -> Amount = 0, không làm giảm số dư, idempotent)
await using (var db = new ApplicationDbContext(dbOptions))
{
    IWalletService wallets = new WalletService(db, clock);
    var ref1 = await wallets.RecordRefundAsync(refundedOrderId, 180_000, "Sách rách bìa");
    Check(ref1.Applied && ref1.Wallet.AvailableBalance == 180_000 && ref1.Entries.Single().Amount == 0,
        "RecordRefundAsync logs audit entry without corrupting balance when order was not credited");
    var ref2 = await wallets.RecordRefundAsync(refundedOrderId, 180_000, "Gọi lại");
    Check(!ref2.Applied, "RecordRefundAsync is idempotent");
}

// 3d. DebitPayoutAsync: rút vượt số dư bị từ chối; rút hợp lệ trừ đúng và idempotent
int overPayoutId, validPayoutId;
await using (var db = new ApplicationDbContext(dbOptions))
{
    var pOver = new Payout { SellerId = "seller1", Amount = 200_000, Status = PayoutStatus.Pending, RequestedAt = t0, Version = 1 };
    var pOk = new Payout { SellerId = "seller1", Amount = 100_000, Status = PayoutStatus.Pending, RequestedAt = t0, Version = 1 };
    db.Payouts.AddRange(pOver, pOk);
    await db.SaveChangesAsync();
    (overPayoutId, validPayoutId) = (pOver.Id, pOk.Id);
}

await using (var db = new ApplicationDbContext(dbOptions))
{
    IWalletService wallets = new WalletService(db, clock);
    await Reject<ValidationException>(() => wallets.DebitPayoutAsync(overPayoutId, "admin1"),
        "Payout exceeding available balance is rejected (ADM-07)");

    var paid1 = await wallets.DebitPayoutAsync(validPayoutId, "admin1");
    Check(paid1.Applied && paid1.Wallet.AvailableBalance == 80_000 && paid1.Wallet.TotalWithdrawn == 100_000,
        "DebitPayoutAsync deducts balance and updates TotalWithdrawn");
    Check(paid1.Entries.Single() is { Type: LedgerEntryType.Payout, Amount: -100_000, BalanceAfter: 80_000 },
        "DebitPayoutAsync writes Payout ledger entry");

    var payoutEntity = await db.Payouts.SingleAsync(x => x.Id == validPayoutId);
    Check(payoutEntity.Status == PayoutStatus.Paid && payoutEntity.ApprovedBy == "admin1" && payoutEntity.ProcessedAt == t0,
        "Payout status updated to Paid with approver and timestamp");

    var paid2 = await wallets.DebitPayoutAsync(validPayoutId, "admin1");
    Check(!paid2.Applied && paid2.Wallet.AvailableBalance == 80_000,
        "DebitPayoutAsync is idempotent on repeated approval");
}

checks += await BookHaven.Finance.Checks.WalletChecks.RunAsync();
checks += await BookHaven.Finance.Checks.ReturnChecks.RunAsync();
var orderProcessingChecks = await BookHaven.Finance.Checks.OrderProcessingChecks.RunAsync();
checks += orderProcessingChecks;
Console.WriteLine($"PASS: {checks} finance checks total (foundation + wallet + returns + {orderProcessingChecks} order processing).");

sealed class FixedClock(DateTime utcNow) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => new(utcNow, TimeSpan.Zero);
}

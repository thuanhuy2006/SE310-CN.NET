using System.ComponentModel.DataAnnotations;
using BookHaven.Web.Data;
using BookHaven.Web.Models;
using BookHaven.Web.Models.Catalog;
using BookHaven.Web.Models.Finance;
using BookHaven.Web.Models.Ordering;
using BookHaven.Web.Services.Finance;
using BookHaven.Web.Services.Finance.Orders;
using BookHaven.Web.Services.Integration;
using BookHaven.Web.Services.Ordering;
using BookHaven.Web.Models.Accounts;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace BookHaven.Finance.Checks;

/// <summary>Kiểm tra SEL-04 (xử lý đơn Seller) và job nền tự hủy/tự hoàn tất (BR-02, BR-03, BR-06, BR-08).</summary>
public static class OrderProcessingChecks
{
    public static async Task<int> RunAsync()
    {
        var checks = 0;
        void Check(bool ok, string message) { if (!ok) throw new Exception("FAIL (OrderProcessing): " + message); checks++; }
        async Task Reject<TException>(Func<Task> action, string message) where TException : Exception
        {
            try { await action(); }
            catch (TException) { checks++; return; }
            throw new Exception("FAIL (OrderProcessing expected rejection): " + message);
        }

        using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var dbOptions = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(connection).Options;
        await using (var setup = new ApplicationDbContext(dbOptions))
            await setup.Database.EnsureCreatedAsync();

        var t0 = new DateTime(2026, 11, 20, 10, 0, 0, DateTimeKind.Utc);
        var clock = new MutableClock(t0);
        var orderingOptions = Options.Create(new OrderingOptions
        {
            PaymentTimeout = TimeSpan.FromMinutes(15),
            ConfirmationTimeout = TimeSpan.FromHours(48),
            ReturnWindow = TimeSpan.FromDays(7)
        });
        var spyNotifications = new SpyNotificationService();
        var fakeEbooks = new FakeEbookLicenseService(NullLogger<FakeEbookLicenseService>.Instance);

        int skuId;
        int codOrderId, cancelOrderId, unpaidExpiredOrderId, unpaidFreshOrderId;
        int unconfirmedExpiredOrderId, unconfirmedFreshOrderId;
        int deliveredReadyOrderId, deliveredWithOpenReturnOrderId;

        await using (var db = new ApplicationDbContext(dbOptions))
        {
            foreach (var id in new[] { "seller1", "seller2", "buyer1", "admin1" })
                db.Users.Add(new ApplicationUser { Id = id, UserName = id, Email = id + "@test.local" });

            var cat = new Category { Name = "Văn học" };
            db.Categories.Add(cat);
            await db.SaveChangesAsync();

            var product = new Product { SellerId = "seller1", CategoryId = cat.Id, Title = "Sách mẫu SEL-04" };
            db.Products.Add(product);
            await db.SaveChangesAsync();

            var sku = new Sku { ProductId = product.Id, Name = "Bìa mềm", Format = BookFormat.Physical, Price = 100_000, Stock = 10 };
            db.Skus.Add(sku);
            await db.SaveChangesAsync();
            skuId = sku.Id;

            OrderGroup MakeGroup(string code, PaymentMethod method, DateTime createdAt) => new()
            {
                Code = code, BuyerId = "buyer1", PaymentMethod = method,
                RecipientName = "Nguyễn Văn B", Phone = "0909000111", Address = "Quận 1, TP.HCM",
                ItemsTotal = 100_000, ShippingTotal = 30_000, GrandTotal = 130_000, CreatedAt = createdAt
            };

            Order MakeOrder(string code, OrderGroup grp, OrderStatus status, DateTime createdAt, int qty = 1, DateTime? deliveredAt = null)
            {
                var itemsTotal = 100_000L * qty;
                var commission = (long)Math.Round(itemsTotal * 0.08m);
                var paymentFee = (long)Math.Round((itemsTotal + 30_000L) * 0.02m);
                return new Order
                {
                    Code = code, OrderGroupId = grp.Id, SellerId = "seller1", Status = status,
                    IsEbookOnly = false, ItemsTotal = itemsTotal, ShippingFee = 30_000, Total = itemsTotal + 30_000,
                    CommissionAmount = commission, PaymentFeeRate = 2m, PaymentFeeAmount = paymentFee,
                    SellerIncome = itemsTotal - commission - paymentFee,
                    CreatedAt = createdAt, DeliveredAt = deliveredAt, Version = 1,
                    Items =
                    [
                        new OrderItem
                        {
                            SkuId = skuId, ProductId = product.Id, CategoryId = cat.Id,
                            Title = product.Title, SkuName = sku.Name, Format = BookFormat.Physical,
                            UnitPrice = 100_000, Quantity = qty, LineTotal = itemsTotal,
                            CommissionRate = 8m, CommissionAmount = commission
                        }
                    ]
                };
            }

            var gCod = MakeGroup("GRP-COD", PaymentMethod.Cod, t0);
            var gUnpaidExp = MakeGroup("GRP-UNP-EXP", PaymentMethod.VnPay, t0.AddMinutes(-20));
            var gUnpaidFresh = MakeGroup("GRP-UNP-NEW", PaymentMethod.VnPay, t0.AddMinutes(-5));
            var gUncExp = MakeGroup("GRP-UNC-EXP", PaymentMethod.Cod, t0.AddHours(-50));
            var gUncFresh = MakeGroup("GRP-UNC-NEW", PaymentMethod.Cod, t0.AddHours(-10));
            var gDel = MakeGroup("GRP-DEL", PaymentMethod.Cod, t0.AddDays(-10));
            db.OrderGroups.AddRange(gCod, gUnpaidExp, gUnpaidFresh, gUncExp, gUncFresh, gDel);
            await db.SaveChangesAsync();

            db.Payments.Add(new Payment
            {
                OrderGroupId = gUnpaidExp.Id, TxnRef = "TXN-EXP-1", Amount = 130_000,
                Status = PaymentStatus.Pending, CreatedAt = t0.AddMinutes(-20)
            });

            var oCod = MakeOrder("ORD-COD-1", gCod, OrderStatus.AwaitingConfirmation, t0, qty: 1);
            var oCancel = MakeOrder("ORD-CAN-2", gCod, OrderStatus.AwaitingConfirmation, t0, qty: 2);
            var oUnpaidExp = MakeOrder("ORD-UEXP-3", gUnpaidExp, OrderStatus.AwaitingPayment, t0.AddMinutes(-20), qty: 2);
            var oUnpaidFresh = MakeOrder("ORD-UNEW-4", gUnpaidFresh, OrderStatus.AwaitingPayment, t0.AddMinutes(-5), qty: 1);
            var oUncExp = MakeOrder("ORD-CEXP-5", gUncExp, OrderStatus.AwaitingConfirmation, t0.AddHours(-50), qty: 3);
            var oUncFresh = MakeOrder("ORD-CNEW-6", gUncFresh, OrderStatus.AwaitingConfirmation, t0.AddHours(-10), qty: 1);
            var oDelReady = MakeOrder("ORD-DEL-7", gDel, OrderStatus.Delivered, t0.AddDays(-10), qty: 1, deliveredAt: t0.AddDays(-8));
            var oDelOpenRet = MakeOrder("ORD-RET-8", gDel, OrderStatus.Delivered, t0.AddDays(-10), qty: 1, deliveredAt: t0.AddDays(-8));

            db.Orders.AddRange(oCod, oCancel, oUnpaidExp, oUnpaidFresh, oUncExp, oUncFresh, oDelReady, oDelOpenRet);
            await db.SaveChangesAsync();

            db.ReturnRequests.Add(new ReturnRequest
            {
                OrderId = oDelOpenRet.Id, BuyerId = "buyer1", SellerId = "seller1",
                IsEbookComplaint = false, ReasonCategory = ReturnReasonCategory.Damaged,
                Reason = "Sách bị rách bìa", Status = ReturnRequestStatus.PendingSeller,
                RefundAmount = oDelOpenRet.Total, CreatedAt = t0.AddDays(-7), UpdatedAt = t0.AddDays(-7), Version = 1
            });
            await db.SaveChangesAsync();

            codOrderId = oCod.Id;
            cancelOrderId = oCancel.Id;
            unpaidExpiredOrderId = oUnpaidExp.Id;
            unpaidFreshOrderId = oUnpaidFresh.Id;
            unconfirmedExpiredOrderId = oUncExp.Id;
            unconfirmedFreshOrderId = oUncFresh.Id;
            deliveredReadyOrderId = oDelReady.Id;
            deliveredWithOpenReturnOrderId = oDelOpenRet.Id;
        }

        // ---------- 1. SEL-04: quyền seller & xác nhận / giao / hủy ----------
        await using (var db = new ApplicationDbContext(dbOptions))
        {
            var orderSvc = new OrderService(db, spyNotifications, fakeEbooks, clock, NullLogger<OrderService>.Instance);
            var shipSvc = new ShipmentService(db, clock);
            var proc = new SellerOrderProcessingService(db, orderSvc, shipSvc);

            // Chặn seller của shop khác (ADM-10 / SEL-04)
            await Reject<ValidationException>(
                () => proc.ConfirmOrderAsync(codOrderId, "seller2"),
                "Other seller cannot confirm order");
            await Reject<ValidationException>(
                () => proc.CancelOrderAsync(cancelOrderId, "seller2", "Hết hàng"),
                "Other seller cannot cancel order");

            // Chặn chuyển trạng thái sai (đơn Chờ thanh toán không thể xác nhận)
            await Reject<InvalidOrderTransitionException>(
                () => proc.ConfirmOrderAsync(unpaidFreshOrderId, "seller1"),
                "Cannot confirm AwaitingPayment order");
            Check(!await db.Shipments.AnyAsync(s => s.OrderId == unpaidFreshOrderId),
                "No shipment created when confirmation fails");

            // Seller xác nhận -> Đang giao + sinh mã vận đơn giả lập + thông báo
            var confirmRes = await proc.ConfirmOrderAsync(codOrderId, "seller1", expectedVersion: 1, note: "Đã gói hàng");
            Check(confirmRes.Order.Status == OrderStatus.Shipping && confirmRes.Order.ConfirmedAt == t0 && confirmRes.Order.ShippedAt == t0,
                "ConfirmOrderAsync transitions order to Shipping");
            Check(confirmRes.Shipment is not null && confirmRes.Shipment.TrackingCode.StartsWith("BH") && confirmRes.Shipment.CodAmount == 130_000 && confirmRes.Shipment.Status == ShipmentStatus.InTransit,
                "ConfirmOrderAsync creates simulated shipment with COD amount");
            Check(spyNotifications.StatusChangedOrderIds.Contains(codOrderId),
                "ConfirmOrderAsync invokes INotificationService.OrderStatusChangedAsync");

            // Chặn seller khác cập nhật Đã giao
            await Reject<ValidationException>(
                () => proc.MarkDeliveredAsync(codOrderId, "seller2"),
                "Other seller cannot mark order delivered");

            // Seller cập nhật Đã giao -> PaidAt được gán (COD đã thu tiền) + Shipment Delivered
            var notifBefore = spyNotifications.StatusChangedOrderIds.Count;
            var deliverRes = await proc.MarkDeliveredAsync(codOrderId, "seller1", expectedVersion: confirmRes.Order.Version);
            Check(deliverRes.Order.Status == OrderStatus.Delivered && deliverRes.Order.DeliveredAt == t0 && deliverRes.Order.PaidAt == t0,
                "MarkDeliveredAsync transitions to Delivered and marks COD as paid");
            Check(deliverRes.Shipment is not null && deliverRes.Shipment.Status == ShipmentStatus.Delivered && deliverRes.Shipment.DeliveredAt == t0,
                "MarkDeliveredAsync updates shipment to Delivered");
            Check(spyNotifications.StatusChangedOrderIds.Count == notifBefore + 1,
                "MarkDeliveredAsync invokes INotificationService.OrderStatusChangedAsync");

            // Seller hủy hết hàng: thiếu lý do bị chặn; có lý do -> Cancelled + cộng lại tồn kho (10 + 2 = 12)
            await Reject<ValidationException>(
                () => proc.CancelOrderAsync(cancelOrderId, "seller1", "   "),
                "Seller cancellation requires reason");
            var cancelled = await proc.CancelOrderAsync(cancelOrderId, "seller1", "Hết hàng trong kho", expectedVersion: 1);
            var stockAfterSellerCancel = await db.Skus.AsNoTracking().Where(s => s.Id == skuId).Select(s => s.Stock).SingleAsync();
            Check(cancelled.Status == OrderStatus.Cancelled && cancelled.CancelReason == "Hết hàng trong kho" && stockAfterSellerCancel == 12,
                "Seller cancel transitions to Cancelled and restocks physical SKU (BR-04)");
        }

        // ---------- 2. Background automation jobs (BR-03 15m, BR-02 48h, BR-08 auto-complete + wallet) ----------
        var statusStore = new OrderAutomationStatusStore();
        await using (var db = new ApplicationDbContext(dbOptions))
        {
            var orderSvc = new OrderService(db, spyNotifications, fakeEbooks, clock, NullLogger<OrderService>.Instance);
            var walletSvc = new WalletService(db, clock);
            var jobs = new OrderAutomationService(db, orderSvc, walletSvc, orderingOptions, clock, statusStore, NullLogger<OrderAutomationService>.Instance);

            var pendingBefore = await jobs.GetPendingCountsAsync();
            Check(pendingBefore.ExpiredPayments == 1 && pendingBefore.UnconfirmedOrders == 1 && pendingBefore.ReadyToCompleteOrders == 1,
                "GetPendingCountsAsync accurately detects 1 expired payment, 1 unconfirmed 48h, 1 ready to complete");

            var summary = await jobs.RunAllAsync("TestRun");
            Check(summary.ExpiredPaymentsCancelled == 1 && summary.UnconfirmedOrdersCancelled == 1 && summary.DeliveredOrdersCompleted == 1 && summary.ErrorCount == 0,
                "RunAllAsync processes all 3 job types cleanly");
            Check(statusStore.LastRun is not null && statusStore.LastRun.Trigger == "TestRun",
                "RunAllAsync records last run in OrderAutomationStatusStore");

            // Kiểm tra BR-03 (15p): đơn quá hạn bị hủy + Payment Failed; đơn mới giữ nguyên
            var uExp = await db.Orders.AsNoTracking().SingleAsync(o => o.Id == unpaidExpiredOrderId);
            var uNew = await db.Orders.AsNoTracking().SingleAsync(o => o.Id == unpaidFreshOrderId);
            var pExp = await db.Payments.AsNoTracking().SingleAsync(p => p.TxnRef == "TXN-EXP-1");
            Check(uExp.Status == OrderStatus.Cancelled && uExp.CancelledBy == OrderActor.System && pExp.Status == PaymentStatus.Failed,
                "BR-03 cancels expired unpaid order and marks pending payment Failed");
            Check(uNew.Status == OrderStatus.AwaitingPayment,
                "BR-03 leaves fresh unpaid order untouched");

            // Kiểm tra BR-02 (48h): đơn quá hạn bị hủy + trả tồn kho (12 + 2 từ BR-03 + 3 từ BR-02 = 17); đơn mới giữ nguyên
            var cExp = await db.Orders.AsNoTracking().SingleAsync(o => o.Id == unconfirmedExpiredOrderId);
            var cNew = await db.Orders.AsNoTracking().SingleAsync(o => o.Id == unconfirmedFreshOrderId);
            var stockAfterJobs = await db.Skus.AsNoTracking().Where(s => s.Id == skuId).Select(s => s.Stock).SingleAsync();
            Check(cExp.Status == OrderStatus.Cancelled && cExp.CancelledBy == OrderActor.System && stockAfterJobs == 17,
                "BR-02 cancels unconfirmed 48h order and restores physical SKU stock");
            Check(cNew.Status == OrderStatus.AwaitingConfirmation,
                "BR-02 leaves fresh unconfirmed order untouched");

            // Kiểm tra BR-08: đơn đủ hạn không có đổi trả -> Hoàn tất + ví seller ghi có đúng 1 lần; đơn có ReturnRequest mở giữ nguyên Delivered
            var dReady = await db.Orders.AsNoTracking().SingleAsync(o => o.Id == deliveredReadyOrderId);
            var dOpenRet = await db.Orders.AsNoTracking().SingleAsync(o => o.Id == deliveredWithOpenReturnOrderId);
            var wallet1 = await db.SellerWallets.AsNoTracking().SingleAsync(w => w.SellerId == "seller1");
            Check(dReady.Status == OrderStatus.Completed && dReady.CompletedAt == t0,
                "BR-08 transitions eligible Delivered order to Completed");
            Check(wallet1.AvailableBalance == dReady.SellerIncome && wallet1.TotalEarned == dReady.SellerIncome,
                "BR-08 credits seller wallet with exact SellerIncome");
            Check(dOpenRet.Status == OrderStatus.Delivered,
                "BR-08 does not complete Delivered order with open ReturnRequest");

            // Chạy lại job lần 2 và gọi CreditCompletedOrderAsync lần nữa -> ví không tăng thêm (idempotent)
            var summary2 = await jobs.RunAllAsync("TestRun2");
            var creditAgain = await walletSvc.CreditCompletedOrderAsync(deliveredReadyOrderId);
            var wallet2 = await db.SellerWallets.AsNoTracking().SingleAsync(w => w.SellerId == "seller1");
            Check(summary2.TotalProcessed == 0 && !creditAgain.Applied && wallet2.AvailableBalance == dReady.SellerIncome,
                "Re-running automation and wallet credit is strictly idempotent (credits exactly once)");
        }

        // ---------- 3. Hoàn tiền mô phỏng (mục 5.3) và làm lại ghi có bị lỗi ----------
        await using (var db = new ApplicationDbContext(dbOptions))
        {
            var orderSvc = new OrderService(db, spyNotifications, fakeEbooks, clock, NullLogger<OrderService>.Instance);
            var walletSvc = new WalletService(db, clock);
            var failing = new FailingCreditWallet(walletSvc);
            OrderAutomationService Jobs(IWalletService wallets) =>
                new(db, orderSvc, wallets, orderingOptions, clock, statusStore, NullLogger<OrderAutomationService>.Instance);

            // Đơn đã trả tiền bị hủy → "Chờ hoàn tiền" → job ghi sổ và chuyển "Đã hoàn tiền", đúng 1 lần
            await db.Orders.Where(o => o.Id == unconfirmedFreshOrderId).ExecuteUpdateAsync(u => u.SetProperty(o => o.PaidAt, t0));
            await orderSvc.CancelAsync(unconfirmedFreshOrderId, OrderActor.Buyer, "buyer1", "Đặt nhầm");
            Check((await Jobs(walletSvc).GetPendingCountsAsync()).PendingRefunds == 1, "Paid order cancelled → counted as pending refund");
            var before = await db.SellerWallets.AsNoTracking().SingleAsync(w => w.SellerId == "seller1");
            var refundRun = await Jobs(walletSvc).RunAllAsync("Refund");
            var refunded = await db.Orders.AsNoTracking().SingleAsync(o => o.Id == unconfirmedFreshOrderId);
            var afterRefund = await db.SellerWallets.AsNoTracking().SingleAsync(w => w.SellerId == "seller1");
            Check(refundRun.RefundsProcessed == 1 && refunded.Status == OrderStatus.Cancelled && refunded.RefundStatus == RefundStatus.Done,
                "Refund job moves the order from pending refund to refunded");
            Check(afterRefund.AvailableBalance == before.AvailableBalance
                && await db.LedgerEntries.CountAsync(l => l.OrderId == unconfirmedFreshOrderId && l.Type == LedgerEntryType.Refund) == 1,
                "Refund before completion is logged once and does not touch the seller balance");
            Check(await Jobs(walletSvc).ProcessPendingRefundsAsync() == 0, "Refund job is idempotent");

            // Ghi có ví lỗi ở lần chạy đầu: đơn vẫn Hoàn tất và lần chạy sau ghi có bù
            await db.Orders.Where(o => o.Id == codOrderId).ExecuteUpdateAsync(u => u
                .SetProperty(o => o.Status, OrderStatus.Delivered).SetProperty(o => o.DeliveredAt, t0.AddDays(-8)));
            db.ChangeTracker.Clear();
            Check(await Jobs(failing).CompleteDeliveredOrdersAsync() == 1, "Order completes even when crediting the wallet fails");
            Check(!await db.LedgerEntries.AnyAsync(l => l.OrderId == codOrderId && l.Type == LedgerEntryType.Revenue), "Failed credit writes no ledger entry");
            await Jobs(walletSvc).CompleteDeliveredOrdersAsync();
            await Jobs(walletSvc).CompleteDeliveredOrdersAsync();
            var income = await db.Orders.Where(o => o.Id == codOrderId).Select(o => o.SellerIncome).SingleAsync();
            var afterCredit = await db.SellerWallets.AsNoTracking().SingleAsync(w => w.SellerId == "seller1");
            Check(afterCredit.AvailableBalance == before.AvailableBalance + income, "Next run credits the missed order exactly once");
        }

        return checks;
    }

    /// <summary>Ví lỗi khi ghi có, để kiểm tra lần chạy sau có làm bù.</summary>
    private sealed class FailingCreditWallet(IWalletService inner) : IWalletService
    {
        public Task<SellerWallet> GetOrCreateWalletAsync(string sellerId, CancellationToken ct = default) => inner.GetOrCreateWalletAsync(sellerId, ct);
        public Task<WalletOperationResult> CreditCompletedOrderAsync(int orderId, CancellationToken ct = default) => throw new InvalidOperationException("Mất kết nối giả lập");
        public Task<WalletOperationResult> DebitPayoutAsync(int payoutId, string adminId, CancellationToken ct = default) => inner.DebitPayoutAsync(payoutId, adminId, ct);
        public Task<WalletOperationResult> RecordRefundAsync(int orderId, long refundAmount, string? reason = null, CancellationToken ct = default) => inner.RecordRefundAsync(orderId, refundAmount, reason, ct);
    }

    private sealed class MutableClock(DateTime utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(utcNow, TimeSpan.Zero);
    }

    private sealed class SpyNotificationService : INotificationService
    {
        public List<int> StatusChangedOrderIds { get; } = [];
        public Task OrderPlacedAsync(int orderGroupId, CancellationToken ct = default) => Task.CompletedTask;
        public Task OrderStatusChangedAsync(int orderId, CancellationToken ct = default)
        {
            StatusChangedOrderIds.Add(orderId);
            return Task.CompletedTask;
        }
    }
}

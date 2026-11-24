using System.ComponentModel.DataAnnotations;
using BookHaven.Web.Data;
using BookHaven.Web.Models.Accounts;
using BookHaven.Web.Models.Finance;
using BookHaven.Web.Models.Ordering;
using BookHaven.Web.Services.Finance;
using BookHaven.Web.Services.Finance.Wallet;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace BookHaven.Finance.Checks;

/// <summary>
/// Kiểm thử bắt buộc cho công thức thu nhập (nhiều mức phí snapshot), sao kê &amp; ví seller (SEL-06).
/// </summary>
public static class WalletChecks
{
    public static async Task<int> RunAsync()
    {
        var checks = 0;
        void Check(bool ok, string message) { if (!ok) throw new Exception("FAIL [WalletChecks]: " + message); checks++; }
        async Task Reject<TException>(Func<Task> action, string message) where TException : Exception
        {
            try { await action(); }
            catch (TException) { checks++; return; }
            throw new Exception("FAIL [WalletChecks] (expected rejection): " + message);
        }

        // ---------- 1. Công thức thu nhập với nhiều mức phí snapshot (BR-09, BR-10) ----------
        // Mức mặc định 5% hoa hồng + 2% phí thanh toán, có phí ship 30.000 (không tính vào thu nhập)
        var sDefault = SellerIncomeCalculator.CalculateFromRates(250_000, 5m, 2m);
        Check(sDefault.CommissionAmount == 12_500 && sDefault.PaymentFeeAmount == 5_000 && sDefault.SellerIncome == 232_500,
            "Formula with default 5% commission and 2% payment fee");

        // Mức thể loại riêng 8% hoa hồng + 2.5% phí thanh toán
        var sCategory = SellerIncomeCalculator.CalculateFromRates(300_000, 8m, 2.5m);
        Check(sCategory.CommissionAmount == 24_000 && sCategory.PaymentFeeAmount == 7_500 && sCategory.SellerIncome == 268_500,
            "Formula with category 8% commission and 2.5% payment fee");

        // Mức thập phân lẻ kiểm tra làm tròn AwayFromZero (333.333 * 6.5% = 21.666,645 -> 21.667; * 1.5% = 4.999,995 -> 5.000)
        var sRounding = SellerIncomeCalculator.CalculateFromRates(333_333, 6.5m, 1.5m);
        Check(sRounding.CommissionAmount == 21_667 && sRounding.PaymentFeeAmount == 5_000 && sRounding.SellerIncome == 306_666,
            "Formula rounds half-VND away from zero consistently");

        // Mức 0% hoa hồng, 0% phí thanh toán
        var sZero = SellerIncomeCalculator.CalculateFromRates(120_000, 0m, 0m);
        Check(sZero.CommissionAmount == 0 && sZero.PaymentFeeAmount == 0 && sZero.SellerIncome == 120_000,
            "Formula with 0% fees preserves full ItemsTotal");

        // Đơn cũ giữ nguyên snapshot phí (không bị đổi khi biểu phí mới khác) + bỏ qua ShippingFee
        var physicalOrder = new Order
        {
            ItemsTotal = 200_000,
            ShippingFee = 30_000,
            Total = 230_000,
            CommissionAmount = 14_000, // snapshot 7%
            PaymentFeeRate = 2m,
            PaymentFeeAmount = 4_000,
            SellerIncome = 182_000
        };
        var bPhysical = SellerIncomeCalculator.Calculate(physicalOrder);
        Check(bPhysical.SellerIncome == 182_000 && bPhysical.ItemsTotal == 200_000,
            "Physical order snapshot ignores ShippingFee");

        var ebookOrder = new Order
        {
            IsEbookOnly = true,
            ItemsTotal = 99_000,
            ShippingFee = 0,
            Total = 99_000,
            CommissionAmount = 7_920, // snapshot 8%
            PaymentFeeRate = 2.5m,
            PaymentFeeAmount = 2_475,
            SellerIncome = 88_605
        };
        var bEbook = SellerIncomeCalculator.Calculate(ebookOrder);
        Check(bEbook.SellerIncome == 88_605, "Ebook order uses snapshot commission and payment fee");

        // ---------- 2. SellerFinanceService: cô lập shop, sao kê, tạo yêu cầu rút tiền ----------
        using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var dbOptions = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(connection).Options;
        await using (var setup = new ApplicationDbContext(dbOptions))
            await setup.Database.EnsureCreatedAsync();

        var t0 = new DateTime(2026, 11, 21, 8, 0, 0, DateTimeKind.Utc);
        var clock = new WalletCheckClock(t0);

        int sellerAOrder1, sellerAOrder2, sellerBOrder1;
        await using (var db = new ApplicationDbContext(dbOptions))
        {
            foreach (var id in new[] { "sellerA", "sellerB", "buyer1", "admin1" })
                db.Users.Add(new ApplicationUser { Id = id, UserName = id, Email = id + "@test.local" });

            var group = new OrderGroup
            {
                Code = "GRP-W1", BuyerId = "buyer1", PaymentMethod = PaymentMethod.VnPay,
                RecipientName = "Trần B", Phone = "0909111222", Address = "Quận 1",
                ItemsTotal = 550_000, ShippingTotal = 60_000, GrandTotal = 610_000, CreatedAt = t0
            };
            db.OrderGroups.Add(group);
            await db.SaveChangesAsync();

            var oA1 = new Order
            {
                Code = "ORD-A1", OrderGroupId = group.Id, SellerId = "sellerA", Status = OrderStatus.Completed,
                IsEbookOnly = false, ItemsTotal = 200_000, ShippingFee = 30_000, Total = 230_000,
                CommissionAmount = 16_000, PaymentFeeRate = 2m, PaymentFeeAmount = 4_000, SellerIncome = 180_000,
                CreatedAt = t0, CompletedAt = t0.AddHours(1), Version = 1
            };
            var oA2 = new Order
            {
                Code = "ORD-A2", OrderGroupId = group.Id, SellerId = "sellerA", Status = OrderStatus.Delivered,
                IsEbookOnly = true, ItemsTotal = 150_000, ShippingFee = 0, Total = 150_000,
                CommissionAmount = 7_500, PaymentFeeRate = 1.5m, PaymentFeeAmount = 2_250, SellerIncome = 140_250,
                CreatedAt = t0.AddMinutes(10), Version = 1
            };
            var oB1 = new Order
            {
                Code = "ORD-B1", OrderGroupId = group.Id, SellerId = "sellerB", Status = OrderStatus.Completed,
                IsEbookOnly = false, ItemsTotal = 200_000, ShippingFee = 30_000, Total = 230_000,
                CommissionAmount = 10_000, PaymentFeeRate = 2m, PaymentFeeAmount = 4_000, SellerIncome = 186_000,
                CreatedAt = t0.AddMinutes(5), CompletedAt = t0.AddHours(1), Version = 1
            };
            db.Orders.AddRange(oA1, oA2, oB1);
            await db.SaveChangesAsync();
            (sellerAOrder1, sellerAOrder2, sellerBOrder1) = (oA1.Id, oA2.Id, oB1.Id);
        }

        // Ghi có đơn hoàn tất của sellerA và sellerB
        await using (var db = new ApplicationDbContext(dbOptions))
        {
            IWalletService walletSvc = new WalletService(db, clock);
            await walletSvc.CreditCompletedOrderAsync(sellerAOrder1);
            await walletSvc.CreditCompletedOrderAsync(sellerBOrder1);
        }

        // Kiểm tra dashboard sellerA: chỉ thấy đơn, ledger, payout của sellerA
        await using (var db = new ApplicationDbContext(dbOptions))
        {
            IWalletService walletSvc = new WalletService(db, clock);
            ISellerFinanceService sellerFin = new SellerFinanceService(db, walletSvc, clock);

            var dashA = await sellerFin.GetDashboardAsync("sellerA");
            Check(dashA.AvailableBalance == 180_000 && dashA.TotalEarned == 180_000 && dashA.TotalWithdrawn == 0,
                "Seller A sees exact wallet balances");
            Check(dashA.Statements.Count == 2 && dashA.Statements.All(s => s.OrderCode.StartsWith("ORD-A")),
                "Seller A only sees own shop statements (shop isolation)");
            var stA1 = dashA.Statements.Single(s => s.OrderId == sellerAOrder1);
            var stA2 = dashA.Statements.Single(s => s.OrderId == sellerAOrder2);
            Check(stA1.SellerIncome == 180_000 && stA1.IsCreditedToWallet, "Completed order marked credited in statement");
            Check(stA2.SellerIncome == 140_250 && !stA2.IsCreditedToWallet, "Delivered order not yet credited in statement");
            Check(dashA.LedgerEntries.Count == 3 && dashA.LedgerEntries.All(e => e.OrderCode == "ORD-A1"),
                "Seller A only sees own ledger entries");

            // Lọc theo trạng thái đơn
            var dashACompleted = await sellerFin.GetDashboardAsync("sellerA", OrderStatus.Completed);
            Check(dashACompleted.Statements.Count == 1 && dashACompleted.Statements[0].OrderId == sellerAOrder1,
                "Statement filter by OrderStatus works");

            // Rút <= 0 bị từ chối
            await Reject<ValidationException>(
                () => sellerFin.RequestPayoutAsync("sellerA", new PayoutRequestInput { Amount = 0 }),
                "Zero payout request is rejected");
            await Reject<ValidationException>(
                () => sellerFin.RequestPayoutAsync("sellerA", new PayoutRequestInput { Amount = -10_000 }),
                "Negative payout request is rejected");

            // Rút vượt số dư khả dụng bị từ chối (ADM-07 acceptance)
            await Reject<ValidationException>(
                () => sellerFin.RequestPayoutAsync("sellerA", new PayoutRequestInput { Amount = 180_001 }),
                "Payout exceeding available balance is rejected");

            // Rút hợp lệ -> Pending, số dư khả dụng chưa bị trừ trước khi Admin duyệt
            var p1 = await sellerFin.RequestPayoutAsync("sellerA", new PayoutRequestInput
            {
                Amount = 100_000,
                BankAccountInfo = "VCB 0123456789",
                Note = "Rút đợt 1"
            });
            Check(p1.Id > 0 && p1.Status == PayoutStatus.Pending && p1.Amount == 100_000 && p1.SellerId == "sellerA",
                "Valid payout request created in Pending status");

            var dashAfter = await sellerFin.GetDashboardAsync("sellerA");
            Check(dashAfter.AvailableBalance == 180_000 && dashAfter.PendingPayoutTotal == 100_000 && dashAfter.Payouts.Count == 1,
                "Pending payout appears in seller history without deducting balance yet");

            // Seller B không thấy payout của Seller A
            var dashB = await sellerFin.GetDashboardAsync("sellerB");
            Check(dashB.AvailableBalance == 186_000 && dashB.Payouts.Count == 0 && dashB.Statements.Count == 1,
                "Seller B cannot see Seller A payouts or statements");

            // Tạo thêm yêu cầu thứ 2 (100_000) khi số dư vẫn 180_000 để kiểm tra trường hợp không đủ số dư sau khi duyệt YC 1
            var p2 = await sellerFin.RequestPayoutAsync("sellerA", new PayoutRequestInput
            {
                Amount = 100_000,
                BankAccountInfo = "VCB 0123456789",
                Note = "Rút đợt 2"
            });

            // ---------- 3. AdminPayoutService (ADM-07, NFR-09) ----------
            IAdminPayoutService adminPayouts = new AdminPayoutService(db, walletSvc, clock);

            var listAll = await adminPayouts.ListAsync();
            Check(listAll.Summary.PendingCount == 2 && listAll.Summary.PendingTotalAmount == 200_000 && listAll.Rows.Count == 2,
                "Admin sees all pending payouts with accurate summary");

            // Duyệt YC 1 -> Đã chi trả, trừ số dư còn 80_000, ghi đúng 1 ledger Payout
            var approved1 = await adminPayouts.ApproveAsync(p1.Id, "admin1");
            Check(approved1.Applied && approved1.Wallet.AvailableBalance == 80_000 && approved1.Wallet.TotalWithdrawn == 100_000,
                "ApproveAsync deducts balance and updates TotalWithdrawn (ADM-07)");
            Check(approved1.Entries.Single() is { Type: LedgerEntryType.Payout, Amount: -100_000, BalanceAfter: 80_000, PayoutId: var pid } && pid == p1.Id,
                "ApproveAsync writes single Payout ledger entry in same transaction (NFR-09)");

            var p1Entity = await db.Payouts.AsNoTracking().SingleAsync(x => x.Id == p1.Id);
            Check(p1Entity.Status == PayoutStatus.Paid && p1Entity.ApprovedBy == "admin1" && p1Entity.ProcessedAt is not null,
                "Approved payout transitions to Paid with approver and timestamp");

            // Chặn duyệt 2 lần (không trừ lần 2, không ghi thêm ledger)
            var ledgerCountBefore = await db.LedgerEntries.CountAsync(x => x.SellerId == "sellerA");
            await Reject<ValidationException>(
                () => adminPayouts.ApproveAsync(p1.Id, "admin1"),
                "Approving already-paid payout a second time is blocked");
            var walletAfterDup = await db.SellerWallets.AsNoTracking().SingleAsync(x => x.SellerId == "sellerA");
            var ledgerCountAfter = await db.LedgerEntries.CountAsync(x => x.SellerId == "sellerA");
            Check(walletAfterDup.AvailableBalance == 80_000 && ledgerCountAfter == ledgerCountBefore,
                "Blocked double-approval does not deduct balance or write extra ledger entries");

            // Chặn duyệt YC 2 khi số dư hiện tại (80_000) < số tiền yêu cầu (100_000)
            await Reject<ValidationException>(
                () => adminPayouts.ApproveAsync(p2.Id, "admin1"),
                "Approving payout when remaining balance is insufficient is blocked");
            var p2StillPending = await db.Payouts.AsNoTracking().SingleAsync(x => x.Id == p2.Id);
            Check(p2StillPending.Status == PayoutStatus.Pending, "Payout remains Pending when approval fails due to low balance");

            // Từ chối thiếu lý do bị chặn
            await Reject<ValidationException>(
                () => adminPayouts.RejectAsync(p2.Id, "admin1", "   "),
                "Rejecting payout without reason is blocked");

            // Từ chối kèm lý do hợp lệ -> Rejected, không đổi số dư, không ghi ledger
            var rejected2 = await adminPayouts.RejectAsync(p2.Id, "admin1", "Số dư không đủ sau khi đã chi trả đợt 1");
            Check(rejected2.Status == PayoutStatus.Rejected && rejected2.RejectionReason == "Số dư không đủ sau khi đã chi trả đợt 1" && rejected2.ApprovedBy == "admin1",
                "RejectAsync records reason, status Rejected, and reviewer");
            var walletAfterReject = await db.SellerWallets.AsNoTracking().SingleAsync(x => x.SellerId == "sellerA");
            var ledgerCountAfterReject = await db.LedgerEntries.CountAsync(x => x.SellerId == "sellerA");
            Check(walletAfterReject.AvailableBalance == 80_000 && ledgerCountAfterReject == ledgerCountBefore,
                "Rejected payout does not change wallet balance or ledger");

            // Chặn duyệt yêu cầu đã từ chối & chặn từ chối yêu cầu đã chi trả
            await Reject<ValidationException>(
                () => adminPayouts.ApproveAsync(p2.Id, "admin1"),
                "Approving already-rejected payout is blocked");
            await Reject<ValidationException>(
                () => adminPayouts.RejectAsync(p1.Id, "admin1", "Không hợp lệ"),
                "Rejecting already-paid payout is blocked");

            // Kiểm tra lọc danh sách theo trạng thái
            var paidOnly = await adminPayouts.ListAsync(PayoutStatus.Paid);
            var rejectedOnly = await adminPayouts.ListAsync(PayoutStatus.Rejected);
            Check(paidOnly.Rows.Count == 1 && paidOnly.Rows[0].Id == p1.Id && paidOnly.Summary.PaidCount == 1,
                "Admin payout list filters Paid correctly");
            Check(rejectedOnly.Rows.Count == 1 && rejectedOnly.Rows[0].Id == p2.Id && rejectedOnly.Summary.RejectedCount == 1,
                "Admin payout list filters Rejected correctly");
        }

        Console.WriteLine($"PASS: {checks} wallet, income formula & admin payout checks (SEL-06, ADM-07).");
        return checks;
    }

    private sealed class WalletCheckClock(DateTime utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(utcNow, TimeSpan.Zero);
    }
}

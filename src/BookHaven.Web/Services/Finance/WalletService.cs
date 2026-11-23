using System.ComponentModel.DataAnnotations;
using BookHaven.Web.Data;
using BookHaven.Web.Models.Finance;
using BookHaven.Web.Models.Ordering;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace BookHaven.Web.Services.Finance;

/// <summary>Kết quả một thao tác ví (Applied = false nếu đã xử lý trước đó — idempotent).</summary>
public record WalletOperationResult(bool Applied, SellerWallet Wallet, IReadOnlyList<LedgerEntry> Entries);

/// <summary>
/// Lõi ví seller (NFR-09): mọi thay đổi số dư đều ghi LedgerEntry bất biến + cập nhật SellerWallet
/// trong CÙNG một transaction CSDL và idempotent theo (đơn/payout, loại).
/// </summary>
public interface IWalletService
{
    /// <summary>Lấy ví seller, tự khởi tạo với số dư 0 nếu chưa tồn tại.</summary>
    Task<SellerWallet> GetOrCreateWalletAsync(string sellerId, CancellationToken ct = default);

    /// <summary>
    /// Ghi có thu nhập vào ví seller khi đơn đã ở trạng thái Hoàn tất (BR-08, NFR-09).
    /// Ghi các dòng sổ cái (Doanh thu +, Hoa hồng −, Phí thanh toán −) và cộng số dư trong cùng transaction.
    /// Idempotent theo (orderId, Revenue).
    /// </summary>
    Task<WalletOperationResult> CreditCompletedOrderAsync(int orderId, CancellationToken ct = default);

    /// <summary>
    /// Duyệt chi trả cho yêu cầu rút tiền (ADM-07, NFR-09): kiểm tra số dư khả dụng, trừ ví,
    /// ghi dòng sổ cái Payout (−) và chuyển Payout sang Paid trong cùng transaction.
    /// Idempotent nếu Payout đã được duyệt trước đó.
    /// </summary>
    Task<WalletOperationResult> DebitPayoutAsync(int payoutId, string adminId, CancellationToken ct = default);

    /// <summary>
    /// Ghi nhận hoàn tiền vào sổ cái cho đơn bị hoàn tiền (SEL-05, ADM-05).
    /// Nếu đơn chưa từng được ghi có vào ví (trường hợp chuẩn BR-08), ghi bút toán hoàn tiền Amount = 0 để đối soát,
    /// không trừ số dư khả dụng. Idempotent theo (orderId, Refund).
    /// </summary>
    Task<WalletOperationResult> RecordRefundAsync(int orderId, long refundAmount, string? reason = null, CancellationToken ct = default);
}

public class WalletService(ApplicationDbContext db, TimeProvider clock) : IWalletService
{
    public async Task<SellerWallet> GetOrCreateWalletAsync(string sellerId, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(sellerId))
            throw new ValidationException("Thiếu mã người bán.");

        var wallet = await db.SellerWallets.SingleOrDefaultAsync(x => x.SellerId == sellerId, ct);
        if (wallet is not null) return wallet;

        wallet = new SellerWallet
        {
            SellerId = sellerId,
            AvailableBalance = 0,
            TotalEarned = 0,
            TotalWithdrawn = 0,
            UpdatedAt = clock.GetUtcNow().UtcDateTime,
            Version = 1
        };
        db.SellerWallets.Add(wallet);
        await db.SaveChangesAsync(ct);
        return wallet;
    }

    public Task<WalletOperationResult> CreditCompletedOrderAsync(int orderId, CancellationToken ct = default) =>
        InTransactionAsync(async () =>
        {
            var order = await db.Orders.SingleOrDefaultAsync(x => x.Id == orderId, ct)
                ?? throw new ValidationException("Không tìm thấy đơn hàng.");
            if (order.Status != OrderStatus.Completed)
                throw new ValidationException("Chỉ ghi có ví khi đơn hàng đã ở trạng thái Hoàn tất.");

            var revenueKey = OrderKey(orderId, LedgerEntryType.Revenue);
            var existing = await db.LedgerEntries.Where(x => x.OrderId == orderId &&
                (x.Type == LedgerEntryType.Revenue || x.Type == LedgerEntryType.CommissionFee || x.Type == LedgerEntryType.PaymentFee))
                .OrderBy(x => x.Id).ToListAsync(ct);
            if (existing.Any(x => x.IdempotencyKey == revenueKey))
            {
                var currentWallet = await GetOrCreateWalletInternalAsync(order.SellerId, ct);
                return new WalletOperationResult(false, currentWallet, existing);
            }

            var wallet = await GetOrCreateWalletInternalAsync(order.SellerId, ct);
            var breakdown = SellerIncomeCalculator.Calculate(order);
            if (breakdown.SellerIncome < 0)
                throw new ValidationException("Thu nhập người bán không hợp lệ (nhỏ hơn 0).");

            var now = clock.GetUtcNow().UtcDateTime;
            var entries = new List<LedgerEntry>();
            var running = wallet.AvailableBalance;

            running += breakdown.ItemsTotal;
            entries.Add(new LedgerEntry
            {
                SellerId = order.SellerId,
                OrderId = order.Id,
                Type = LedgerEntryType.Revenue,
                Amount = breakdown.ItemsTotal,
                BalanceAfter = running,
                IdempotencyKey = revenueKey,
                Description = $"Doanh thu đơn {order.Code}",
                CreatedAt = now
            });

            if (breakdown.CommissionAmount > 0)
            {
                running -= breakdown.CommissionAmount;
                entries.Add(new LedgerEntry
                {
                    SellerId = order.SellerId,
                    OrderId = order.Id,
                    Type = LedgerEntryType.CommissionFee,
                    Amount = -breakdown.CommissionAmount,
                    BalanceAfter = running,
                    IdempotencyKey = OrderKey(orderId, LedgerEntryType.CommissionFee),
                    Description = $"Phí hoa hồng đơn {order.Code}",
                    CreatedAt = now
                });
            }

            if (breakdown.PaymentFeeAmount > 0)
            {
                running -= breakdown.PaymentFeeAmount;
                entries.Add(new LedgerEntry
                {
                    SellerId = order.SellerId,
                    OrderId = order.Id,
                    Type = LedgerEntryType.PaymentFee,
                    Amount = -breakdown.PaymentFeeAmount,
                    BalanceAfter = running,
                    IdempotencyKey = OrderKey(orderId, LedgerEntryType.PaymentFee),
                    Description = $"Phí thanh toán đơn {order.Code}",
                    CreatedAt = now
                });
            }

            wallet.AvailableBalance = running;
            wallet.TotalEarned += breakdown.SellerIncome;
            wallet.UpdatedAt = now;
            wallet.Version++;

            db.LedgerEntries.AddRange(entries);
            await SaveWithConcurrencyGuardAsync(ct);
            return new WalletOperationResult(true, wallet, entries);
        }, ct);

    public Task<WalletOperationResult> DebitPayoutAsync(int payoutId, string adminId, CancellationToken ct = default) =>
        InTransactionAsync(async () =>
        {
            if (string.IsNullOrWhiteSpace(adminId))
                throw new ValidationException("Thiếu mã Admin duyệt chi trả.");

            var payout = await db.Payouts.SingleOrDefaultAsync(x => x.Id == payoutId, ct)
                ?? throw new ValidationException("Không tìm thấy yêu cầu rút tiền.");

            var key = PayoutKey(payoutId);
            var existingEntry = await db.LedgerEntries.SingleOrDefaultAsync(x => x.IdempotencyKey == key, ct);
            if (payout.Status == PayoutStatus.Paid || existingEntry is not null)
            {
                var currentWallet = await GetOrCreateWalletInternalAsync(payout.SellerId, ct);
                return new WalletOperationResult(false, currentWallet, existingEntry is null ? [] : [existingEntry]);
            }

            if (payout.Status != PayoutStatus.Pending)
                throw new ValidationException("Chỉ có thể duyệt yêu cầu rút tiền đang ở trạng thái Chờ duyệt.");
            if (payout.Amount <= 0)
                throw new ValidationException("Số tiền rút phải lớn hơn 0.");

            var wallet = await GetOrCreateWalletInternalAsync(payout.SellerId, ct);
            if (wallet.AvailableBalance < payout.Amount)
                throw new ValidationException("Số dư khả dụng của seller không đủ để chi trả.");

            var now = clock.GetUtcNow().UtcDateTime;
            wallet.AvailableBalance -= payout.Amount;
            wallet.TotalWithdrawn += payout.Amount;
            wallet.UpdatedAt = now;
            wallet.Version++;

            payout.Status = PayoutStatus.Paid;
            payout.ApprovedBy = adminId;
            payout.ProcessedAt = now;
            payout.Version++;

            var entry = new LedgerEntry
            {
                SellerId = payout.SellerId,
                PayoutId = payout.Id,
                Type = LedgerEntryType.Payout,
                Amount = -payout.Amount,
                BalanceAfter = wallet.AvailableBalance,
                IdempotencyKey = key,
                Description = $"Chi trả yêu cầu rút tiền #{payout.Id}",
                CreatedAt = now
            };

            db.LedgerEntries.Add(entry);
            await SaveWithConcurrencyGuardAsync(ct);
            return new WalletOperationResult(true, wallet, [entry]);
        }, ct);

    public Task<WalletOperationResult> RecordRefundAsync(int orderId, long refundAmount, string? reason = null, CancellationToken ct = default) =>
        InTransactionAsync(async () =>
        {
            if (refundAmount < 0)
                throw new ValidationException("Số tiền hoàn không được âm.");

            var order = await db.Orders.SingleOrDefaultAsync(x => x.Id == orderId, ct)
                ?? throw new ValidationException("Không tìm thấy đơn hàng.");

            var key = OrderKey(orderId, LedgerEntryType.Refund);
            var existing = await db.LedgerEntries.SingleOrDefaultAsync(x => x.IdempotencyKey == key, ct);
            if (existing is not null)
            {
                var currentWallet = await GetOrCreateWalletInternalAsync(order.SellerId, ct);
                return new WalletOperationResult(false, currentWallet, [existing]);
            }

            var wallet = await GetOrCreateWalletInternalAsync(order.SellerId, ct);
            var now = clock.GetUtcNow().UtcDateTime;
            var wasCredited = await db.LedgerEntries.AnyAsync(x => x.IdempotencyKey == OrderKey(orderId, LedgerEntryType.Revenue), ct);

            long delta = 0;
            if (wasCredited)
            {
                var income = SellerIncomeCalculator.Calculate(order).SellerIncome;
                if (wallet.AvailableBalance < income)
                    throw new ValidationException("Số dư ví không đủ để khấu trừ hoàn tiền.");
                delta = -income;
                wallet.AvailableBalance += delta;
                wallet.UpdatedAt = now;
                wallet.Version++;
            }

            var suffix = string.IsNullOrWhiteSpace(reason) ? "" : $" — {reason.Trim()}";
            var description = wasCredited
                ? $"Hoàn tiền đơn {order.Code} (khấu trừ thu nhập đã ghi có){suffix}"
                : $"Hoàn tiền đơn {order.Code} ({refundAmount:N0} ₫, đơn chưa ghi có ví){suffix}";
            if (description.Length > 500) description = description[..500];

            var entry = new LedgerEntry
            {
                SellerId = order.SellerId,
                OrderId = order.Id,
                Type = LedgerEntryType.Refund,
                Amount = delta,
                BalanceAfter = wallet.AvailableBalance,
                IdempotencyKey = key,
                Description = description,
                CreatedAt = now
            };

            db.LedgerEntries.Add(entry);
            await SaveWithConcurrencyGuardAsync(ct);
            return new WalletOperationResult(true, wallet, [entry]);
        }, ct);

    private async Task<SellerWallet> GetOrCreateWalletInternalAsync(string sellerId, CancellationToken ct)
    {
        var wallet = await db.SellerWallets.SingleOrDefaultAsync(x => x.SellerId == sellerId, ct);
        if (wallet is not null) return wallet;

        wallet = new SellerWallet
        {
            SellerId = sellerId,
            AvailableBalance = 0,
            TotalEarned = 0,
            TotalWithdrawn = 0,
            UpdatedAt = clock.GetUtcNow().UtcDateTime,
            Version = 1
        };
        db.SellerWallets.Add(wallet);
        return wallet;
    }

    private async Task<T> InTransactionAsync<T>(Func<Task<T>> action, CancellationToken ct)
    {
        IDbContextTransaction? owned = null;
        if (db.Database.CurrentTransaction is null)
            owned = await db.Database.BeginTransactionAsync(ct);
        try
        {
            var result = await action();
            if (owned is not null) await owned.CommitAsync(ct);
            return result;
        }
        finally
        {
            if (owned is not null) await owned.DisposeAsync();
        }
    }

    private async Task SaveWithConcurrencyGuardAsync(CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new ValidationException("Dữ liệu ví hoặc yêu cầu vừa được cập nhật đồng thời. Vui lòng thử lại.");
        }
    }

    private static string OrderKey(int orderId, LedgerEntryType type) => $"order:{orderId}:{type}";
    private static string PayoutKey(int payoutId) => $"payout:{payoutId}:Payout";
}

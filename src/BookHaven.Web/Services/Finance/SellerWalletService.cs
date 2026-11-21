using System.Data;
using BookHaven.Web.Data;
using BookHaven.Web.Models;
using Microsoft.EntityFrameworkCore;

namespace BookHaven.Web.Services.Finance;

public sealed record SellerIncome(decimal GoodsValue, decimal Commission, decimal PaymentFee, decimal Net);

/// <summary>Thu nhập seller = Giá trị hàng − Hoa hồng − Phí thanh toán (requirement v1.1).</summary>
public static class SellerIncomeCalculator
{
    /// <param name="goodsValue">Giá trị hàng của đơn con (VNĐ, số nguyên, không gồm phí ship).</param>
    /// <param name="commissionPercent">% hoa hồng snapshot trong đơn (BR-10), ví dụ 5.5 = 5,5%.</param>
    /// <param name="paymentFeePercent">% phí thanh toán snapshot trong đơn.</param>
    public static SellerIncome Calculate(decimal goodsValue, decimal commissionPercent, decimal paymentFeePercent)
    {
        if (goodsValue < 0 || goodsValue != decimal.Truncate(goodsValue))
            throw new ArgumentOutOfRangeException(nameof(goodsValue), "Giá trị hàng phải là số nguyên VNĐ không âm.");
        ValidatePercent(commissionPercent, nameof(commissionPercent));
        ValidatePercent(paymentFeePercent, nameof(paymentFeePercent));
        if (commissionPercent + paymentFeePercent > 100)
            throw new ArgumentOutOfRangeException(nameof(paymentFeePercent), "Tổng phí vượt quá giá trị hàng.");

        var commission = Round(goodsValue * commissionPercent / 100);
        var paymentFee = Round(goodsValue * paymentFeePercent / 100);
        return new SellerIncome(goodsValue, commission, paymentFee, goodsValue - commission - paymentFee);
    }

    private static decimal Round(decimal value) => decimal.Round(value, 0, MidpointRounding.AwayFromZero);

    private static void ValidatePercent(decimal value, string name)
    {
        if (value is < 0 or > 100) throw new ArgumentOutOfRangeException(name, "Tỷ lệ phải trong khoảng 0–100%.");
    }
}

/// <summary>Ghi sổ cái và cập nhật ví seller trong cùng một transaction.</summary>
public class SellerWalletService(ApplicationDbContext db, TimeProvider clock)
{
    /// <summary>
    /// Ghi có ví seller khi đơn con chuyển "Hoàn tất" (BR-08). Gọi lặp cho cùng đơn không ghi thêm (idempotent).
    /// </summary>
    public async Task<SellerIncome> CreditCompletedOrderAsync(int shopId, int orderId, decimal goodsValue,
        decimal commissionPercent, decimal paymentFeePercent, CancellationToken ct = default)
    {
        var income = SellerIncomeCalculator.Calculate(goodsValue, commissionPercent, paymentFeePercent);
        var incomeKey = $"order:{orderId}:income";

        // Tham gia transaction của nơi gọi (ví dụ job tự hoàn tất đổi trạng thái đơn) nếu có.
        await using var tx = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct)
            : null;
        if (await db.LedgerEntries.AnyAsync(x => x.IdempotencyKey == incomeKey, ct))
            return income;

        var now = clock.GetUtcNow().UtcDateTime;
        Post(LedgerAccount.PlatformEscrow, LedgerAccount.SellerPayable, income.Net, LedgerEntryType.OrderIncome, shopId, orderId, incomeKey, now);
        Post(LedgerAccount.PlatformEscrow, LedgerAccount.CommissionRevenue, income.Commission, LedgerEntryType.Commission, shopId, orderId, $"order:{orderId}:commission", now);
        Post(LedgerAccount.PlatformEscrow, LedgerAccount.PaymentFeeRevenue, income.PaymentFee, LedgerEntryType.PaymentFee, shopId, orderId, $"order:{orderId}:payment-fee", now);

        var wallet = await db.SellerWallets.FindAsync([shopId], ct);
        if (wallet is null)
        {
            wallet = new SellerWallet { ShopId = shopId };
            db.SellerWallets.Add(wallet);
        }
        wallet.AvailableBalance += income.Net;
        wallet.Version++;
        wallet.UpdatedAtUtc = now;

        await db.SaveChangesAsync(ct);
        if (tx is not null) await tx.CommitAsync(ct);
        return income;
    }

    public async Task<decimal> GetAvailableBalanceAsync(int shopId, CancellationToken ct = default) =>
        (await db.SellerWallets.AsNoTracking().SingleOrDefaultAsync(x => x.ShopId == shopId, ct))?.AvailableBalance ?? 0;

    /// <summary>Số dư tính lại từ sổ cái: tổng Có − tổng Nợ của tài khoản SellerPayable.</summary>
    public async Task<decimal> GetLedgerBalanceAsync(int shopId, CancellationToken ct = default)
    {
        var rows = await db.LedgerEntries.AsNoTracking()
            .Where(x => x.ShopId == shopId && (x.CreditAccount == LedgerAccount.SellerPayable || x.DebitAccount == LedgerAccount.SellerPayable))
            .Select(x => new { x.CreditAccount, x.Amount })
            .ToListAsync(ct);
        return rows.Sum(x => x.CreditAccount == LedgerAccount.SellerPayable ? x.Amount : -x.Amount);
    }

    /// <summary>Đối chiếu ví với sổ cái; false nghĩa là có sai lệch cần điều tra.</summary>
    public async Task<bool> IsWalletConsistentAsync(int shopId, CancellationToken ct = default) =>
        await GetAvailableBalanceAsync(shopId, ct) == await GetLedgerBalanceAsync(shopId, ct);

    private void Post(LedgerAccount debit, LedgerAccount credit, decimal amount, LedgerEntryType type,
        int shopId, int orderId, string key, DateTime now)
    {
        if (amount == 0) return;
        db.LedgerEntries.Add(new LedgerEntry
        {
            DebitAccount = debit,
            CreditAccount = credit,
            Amount = amount,
            Type = type,
            ShopId = shopId,
            OrderId = orderId,
            IdempotencyKey = key,
            CreatedAtUtc = now,
        });
    }
}

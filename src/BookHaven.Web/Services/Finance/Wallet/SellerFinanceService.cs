using System.ComponentModel.DataAnnotations;
using BookHaven.Web.Data;
using BookHaven.Web.Models.Finance;
using BookHaven.Web.Models.Ordering;
using BookHaven.Web.Services.Ordering;
using Microsoft.EntityFrameworkCore;

namespace BookHaven.Web.Services.Finance.Wallet;

public sealed class PayoutRequestInput
{
    [Display(Name = "Số tiền muốn rút (₫)")]
    [Required(ErrorMessage = "Vui lòng nhập số tiền muốn rút.")]
    public long Amount { get; set; }

    [Display(Name = "Thông tin tài khoản ngân hàng")]
    [StringLength(300, ErrorMessage = "Thông tin tài khoản tối đa 300 ký tự.")]
    public string? BankAccountInfo { get; set; }

    [Display(Name = "Ghi chú")]
    [StringLength(500, ErrorMessage = "Ghi chú tối đa 500 ký tự.")]
    public string? Note { get; set; }
}

public sealed record OrderStatementRow(
    int OrderId,
    string OrderCode,
    OrderStatus Status,
    bool IsEbookOnly,
    long ItemsTotal,
    long ShippingFee,
    long CommissionAmount,
    decimal PaymentFeeRate,
    long PaymentFeeAmount,
    long SellerIncome,
    bool IsCreditedToWallet,
    DateTime CreatedAt,
    DateTime? CompletedAt);

public sealed record LedgerEntryRow(
    int Id,
    LedgerEntryType Type,
    long Amount,
    long BalanceAfter,
    int? OrderId,
    string? OrderCode,
    int? PayoutId,
    string? Description,
    DateTime CreatedAt);

public sealed record SellerFinanceDashboard(
    string SellerId,
    long AvailableBalance,
    long TotalEarned,
    long TotalWithdrawn,
    long PendingPayoutTotal,
    IReadOnlyList<OrderStatementRow> Statements,
    IReadOnlyList<LedgerEntryRow> LedgerEntries,
    IReadOnlyList<Payout> Payouts);

/// <summary>Dịch vụ tài chính & ví cho Seller Center (SEL-06).</summary>
public interface ISellerFinanceService
{
    Task<SellerFinanceDashboard> GetDashboardAsync(string sellerId, OrderStatus? orderStatus = null, CancellationToken ct = default);
    Task<Payout> RequestPayoutAsync(string sellerId, PayoutRequestInput input, CancellationToken ct = default);
}

public sealed class SellerFinanceService(
    ApplicationDbContext db,
    IWalletService walletService,
    TimeProvider clock) : ISellerFinanceService
{
    public async Task<SellerFinanceDashboard> GetDashboardAsync(string sellerId, OrderStatus? orderStatus = null, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(sellerId))
            throw new ValidationException("Thiếu mã người bán.");

        var wallet = await db.SellerWallets.AsNoTracking()
            .SingleOrDefaultAsync(x => x.SellerId == sellerId, ct);

        var ordersQuery = db.Orders.AsNoTracking()
            .Where(x => x.SellerId == sellerId);
        if (orderStatus is OrderStatus status)
            ordersQuery = ordersQuery.Where(x => x.Status == status);

        var orders = await ordersQuery
            .OrderByDescending(x => x.CreatedAt)
            .ThenByDescending(x => x.Id)
            .ToListAsync(ct);

        var ledgerEntries = await db.LedgerEntries.AsNoTracking()
            .Where(x => x.SellerId == sellerId)
            .OrderByDescending(x => x.CreatedAt)
            .ThenByDescending(x => x.Id)
            .ToListAsync(ct);

        var creditedOrderIds = ledgerEntries
            .Where(x => x.Type == LedgerEntryType.Revenue && x.OrderId is not null)
            .Select(x => x.OrderId!.Value)
            .ToHashSet();

        var orderCodeById = orders.ToDictionary(x => x.Id, x => x.Code);
        var missingOrderIds = ledgerEntries
            .Where(x => x.OrderId is int oid && !orderCodeById.ContainsKey(oid))
            .Select(x => x.OrderId!.Value)
            .Distinct()
            .ToList();
        if (missingOrderIds.Count > 0)
        {
            var extraCodes = await db.Orders.AsNoTracking()
                .Where(x => x.SellerId == sellerId && missingOrderIds.Contains(x.Id))
                .ToDictionaryAsync(x => x.Id, x => x.Code, ct);
            foreach (var kv in extraCodes)
                orderCodeById[kv.Key] = kv.Value;
        }

        var statements = orders.Select(o =>
        {
            var breakdown = SellerIncomeCalculator.Calculate(o);
            return new OrderStatementRow(
                o.Id,
                o.Code,
                o.Status,
                o.IsEbookOnly,
                breakdown.ItemsTotal,
                o.ShippingFee,
                breakdown.CommissionAmount,
                o.PaymentFeeRate,
                breakdown.PaymentFeeAmount,
                breakdown.SellerIncome,
                creditedOrderIds.Contains(o.Id),
                o.CreatedAt,
                o.CompletedAt);
        }).ToList();

        var ledgerRows = ledgerEntries.Select(e => new LedgerEntryRow(
            e.Id,
            e.Type,
            e.Amount,
            e.BalanceAfter,
            e.OrderId,
            e.OrderId is int oid && orderCodeById.TryGetValue(oid, out var code) ? code : null,
            e.PayoutId,
            e.Description,
            e.CreatedAt)).ToList();

        var payouts = await db.Payouts.AsNoTracking()
            .Where(x => x.SellerId == sellerId)
            .OrderByDescending(x => x.RequestedAt)
            .ThenByDescending(x => x.Id)
            .ToListAsync(ct);

        var pendingPayoutTotal = payouts
            .Where(x => x.Status == PayoutStatus.Pending)
            .Sum(x => x.Amount);

        return new SellerFinanceDashboard(
            sellerId,
            wallet?.AvailableBalance ?? 0,
            wallet?.TotalEarned ?? 0,
            wallet?.TotalWithdrawn ?? 0,
            pendingPayoutTotal,
            statements,
            ledgerRows,
            payouts);
    }

    public async Task<Payout> RequestPayoutAsync(string sellerId, PayoutRequestInput input, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(sellerId))
            throw new ValidationException("Thiếu mã người bán.");
        ArgumentNullException.ThrowIfNull(input);

        if (input.Amount <= 0)
            throw new ValidationException("Số tiền yêu cầu rút phải lớn hơn 0 ₫.");

        var bankInfo = string.IsNullOrWhiteSpace(input.BankAccountInfo) ? null : input.BankAccountInfo.Trim();
        if (bankInfo is { Length: > 300 })
            throw new ValidationException("Thông tin tài khoản ngân hàng tối đa 300 ký tự.");

        var note = string.IsNullOrWhiteSpace(input.Note) ? null : input.Note.Trim();
        if (note is { Length: > 500 })
            throw new ValidationException("Ghi chú tối đa 500 ký tự.");

        var wallet = await walletService.GetOrCreateWalletAsync(sellerId, ct);
        if (input.Amount > wallet.AvailableBalance)
            throw new ValidationException(
                $"Số tiền yêu cầu rút ({OrderFormat.Vnd(input.Amount)}) vượt quá số dư khả dụng ({OrderFormat.Vnd(wallet.AvailableBalance)}).");

        var payout = new Payout
        {
            SellerId = sellerId,
            Amount = input.Amount,
            Status = PayoutStatus.Pending,
            BankAccountInfo = bankInfo,
            Note = note,
            RequestedAt = clock.GetUtcNow().UtcDateTime,
            Version = 1
        };

        db.Payouts.Add(payout);
        await db.SaveChangesAsync(ct);
        return payout;
    }
}

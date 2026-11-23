using System.ComponentModel.DataAnnotations;
using BookHaven.Web.Data;
using BookHaven.Web.Models.Finance;
using Microsoft.EntityFrameworkCore;

namespace BookHaven.Web.Services.Finance.Wallet;

public sealed record AdminPayoutRow(
    int Id,
    string SellerId,
    string SellerEmail,
    long Amount,
    long SellerAvailableBalance,
    PayoutStatus Status,
    string? BankAccountInfo,
    string? Note,
    string? ApprovedBy,
    string? ApprovedByEmail,
    string? RejectionReason,
    DateTime RequestedAt,
    DateTime? ProcessedAt,
    int Version);

public sealed record AdminPayoutSummary(
    int PendingCount,
    long PendingTotalAmount,
    int PaidCount,
    long PaidTotalAmount,
    int RejectedCount);

public sealed record AdminPayoutListResult(
    AdminPayoutSummary Summary,
    IReadOnlyList<AdminPayoutRow> Rows);

/// <summary>Dịch vụ quản lý và duyệt/từ chối chi trả cho seller (ADM-07, NFR-09).</summary>
public interface IAdminPayoutService
{
    Task<AdminPayoutListResult> ListAsync(PayoutStatus? status = null, CancellationToken ct = default);
    Task<WalletOperationResult> ApproveAsync(int payoutId, string adminId, CancellationToken ct = default);
    Task<Payout> RejectAsync(int payoutId, string adminId, string reason, CancellationToken ct = default);
}

public sealed class AdminPayoutService(
    ApplicationDbContext db,
    IWalletService walletService,
    TimeProvider clock) : IAdminPayoutService
{
    public async Task<AdminPayoutListResult> ListAsync(PayoutStatus? status = null, CancellationToken ct = default)
    {
        var allPayouts = await db.Payouts.AsNoTracking()
            .OrderByDescending(x => x.RequestedAt)
            .ThenByDescending(x => x.Id)
            .ToListAsync(ct);

        var summary = new AdminPayoutSummary(
            PendingCount: allPayouts.Count(x => x.Status == PayoutStatus.Pending),
            PendingTotalAmount: allPayouts.Where(x => x.Status == PayoutStatus.Pending).Sum(x => x.Amount),
            PaidCount: allPayouts.Count(x => x.Status == PayoutStatus.Paid),
            PaidTotalAmount: allPayouts.Where(x => x.Status == PayoutStatus.Paid).Sum(x => x.Amount),
            RejectedCount: allPayouts.Count(x => x.Status == PayoutStatus.Rejected));

        var filtered = status is PayoutStatus s
            ? allPayouts.Where(x => x.Status == s).ToList()
            : allPayouts
                .OrderBy(x => x.Status == PayoutStatus.Pending ? 0 : 1)
                .ThenByDescending(x => x.RequestedAt)
                .ThenByDescending(x => x.Id)
                .ToList();

        var sellerIds = filtered.Select(x => x.SellerId).Distinct().ToList();
        var approverIds = filtered.Select(x => x.ApprovedBy).Where(x => !string.IsNullOrEmpty(x)).Cast<string>().Distinct().ToList();
        var allUserIds = sellerIds.Concat(approverIds).Distinct().ToList();

        var userEmails = allUserIds.Count == 0
            ? new Dictionary<string, string>()
            : await db.Users.AsNoTracking()
                .Where(u => allUserIds.Contains(u.Id))
                .ToDictionaryAsync(u => u.Id, u => u.Email ?? u.UserName ?? u.Id, ct);

        var balances = sellerIds.Count == 0
            ? new Dictionary<string, long>()
            : await db.SellerWallets.AsNoTracking()
                .Where(w => sellerIds.Contains(w.SellerId))
                .ToDictionaryAsync(w => w.SellerId, w => w.AvailableBalance, ct);

        var rows = filtered.Select(p => new AdminPayoutRow(
            p.Id,
            p.SellerId,
            userEmails.GetValueOrDefault(p.SellerId, p.SellerId),
            p.Amount,
            balances.GetValueOrDefault(p.SellerId, 0),
            p.Status,
            p.BankAccountInfo,
            p.Note,
            p.ApprovedBy,
            p.ApprovedBy is string aid ? userEmails.GetValueOrDefault(aid, aid) : null,
            p.RejectionReason,
            p.RequestedAt,
            p.ProcessedAt,
            p.Version)).ToList();

        return new AdminPayoutListResult(summary, rows);
    }

    public async Task<WalletOperationResult> ApproveAsync(int payoutId, string adminId, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(adminId))
            throw new ValidationException("Thiếu mã Admin duyệt chi trả.");

        var payout = await db.Payouts.AsNoTracking().SingleOrDefaultAsync(x => x.Id == payoutId, ct)
            ?? throw new ValidationException("Không tìm thấy yêu cầu rút tiền.");

        if (payout.Status == PayoutStatus.Paid)
            throw new ValidationException("Yêu cầu rút tiền này đã được duyệt chi trả trước đó (không thể duyệt 2 lần).");
        if (payout.Status == PayoutStatus.Rejected)
            throw new ValidationException("Yêu cầu rút tiền này đã bị từ chối, không thể duyệt.");

        var result = await walletService.DebitPayoutAsync(payoutId, adminId, ct);
        if (!result.Applied)
            throw new ValidationException("Yêu cầu rút tiền này đã được duyệt chi trả trước đó (không thể duyệt 2 lần).");

        return result;
    }

    public async Task<Payout> RejectAsync(int payoutId, string adminId, string reason, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(adminId))
            throw new ValidationException("Thiếu mã Admin xử lý yêu cầu.");
        if (string.IsNullOrWhiteSpace(reason))
            throw new ValidationException("Vui lòng nhập lý do từ chối yêu cầu rút tiền.");

        var trimmedReason = reason.Trim();
        if (trimmedReason.Length > 500)
            throw new ValidationException("Lý do từ chối tối đa 500 ký tự.");

        var payout = await db.Payouts.SingleOrDefaultAsync(x => x.Id == payoutId, ct)
            ?? throw new ValidationException("Không tìm thấy yêu cầu rút tiền.");

        if (payout.Status == PayoutStatus.Paid)
            throw new ValidationException("Yêu cầu rút tiền đã được chi trả, không thể từ chối.");
        if (payout.Status == PayoutStatus.Rejected)
            throw new ValidationException("Yêu cầu rút tiền này đã bị từ chối trước đó.");

        payout.Status = PayoutStatus.Rejected;
        payout.RejectionReason = trimmedReason;
        payout.ApprovedBy = adminId;
        payout.ProcessedAt = clock.GetUtcNow().UtcDateTime;
        payout.Version++;

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new ValidationException("Yêu cầu rút tiền vừa được xử lý đồng thời. Vui lòng tải lại trang.");
        }

        return payout;
    }
}

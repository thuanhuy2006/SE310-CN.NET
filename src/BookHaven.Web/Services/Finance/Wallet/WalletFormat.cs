using BookHaven.Web.Models.Finance;
using BookHaven.Web.Services.Ordering;

namespace BookHaven.Web.Services.Finance.Wallet;

/// <summary>Định dạng hiển thị tiếng Việt cho sổ cái ví và yêu cầu chi trả (SEL-06, ADM-07).</summary>
public static class WalletFormat
{
    public static string LedgerTypeLabel(LedgerEntryType type) => type switch
    {
        LedgerEntryType.Revenue => "Doanh thu đơn hàng",
        LedgerEntryType.CommissionFee => "Phí hoa hồng",
        LedgerEntryType.PaymentFee => "Phí thanh toán",
        LedgerEntryType.Refund => "Hoàn tiền",
        LedgerEntryType.Payout => "Chi trả rút tiền",
        _ => type.ToString()
    };

    public static string LedgerTypeBadgeClass(LedgerEntryType type) => type switch
    {
        LedgerEntryType.Revenue => "text-bg-success",
        LedgerEntryType.CommissionFee => "text-bg-secondary",
        LedgerEntryType.PaymentFee => "text-bg-secondary",
        LedgerEntryType.Refund => "text-bg-warning",
        LedgerEntryType.Payout => "text-bg-primary",
        _ => "text-bg-light"
    };

    public static string PayoutStatusLabel(PayoutStatus status) => status switch
    {
        PayoutStatus.Pending => "Chờ duyệt",
        PayoutStatus.Paid => "Đã chi trả",
        PayoutStatus.Rejected => "Từ chối",
        _ => status.ToString()
    };

    public static string PayoutStatusBadgeClass(PayoutStatus status) => status switch
    {
        PayoutStatus.Pending => "text-bg-warning",
        PayoutStatus.Paid => "text-bg-success",
        PayoutStatus.Rejected => "text-bg-danger",
        _ => "text-bg-light"
    };

    public static string SignedVnd(long amount) => amount switch
    {
        > 0 => "+" + OrderFormat.Vnd(amount),
        < 0 => "−" + OrderFormat.Vnd(-amount),
        _ => OrderFormat.Vnd(0)
    };
}

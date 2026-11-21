namespace BookHaven.Web.Models;

// Module tài chính (Thuận): sổ cái, ví seller, chi trả. Tiền VNĐ là số nguyên, lưu decimal(18,0).

/// <summary>Tài khoản kế toán dùng trong sổ cái kép (NFR-09).</summary>
public enum LedgerAccount
{
    /// <summary>Tiền sàn đang thu hộ (từ cổng thanh toán hoặc COD).</summary>
    PlatformEscrow,
    /// <summary>Số sàn nợ seller = số dư khả dụng của ví (theo ShopId).</summary>
    SellerPayable,
    CommissionRevenue,
    PaymentFeeRevenue,
    /// <summary>Tiền đã chuyển ra ngân hàng (chi trả seller, hoàn tiền người mua).</summary>
    Bank,
}

public enum LedgerEntryType
{
    OrderIncome,
    Commission,
    PaymentFee,
    Refund,
    Payout,
    Adjustment,
}

/// <summary>
/// Một bút toán: ghi Nợ <see cref="DebitAccount"/>, ghi Có <see cref="CreditAccount"/> cùng số tiền.
/// Chỉ INSERT; sai thì ghi bút toán điều chỉnh, không sửa/xóa.
/// </summary>
public class LedgerEntry
{
    public long Id { get; set; }
    public LedgerAccount DebitAccount { get; set; }
    public LedgerAccount CreditAccount { get; set; }
    public decimal Amount { get; set; }
    public LedgerEntryType Type { get; set; }
    /// <summary>Shop liên quan; bắt buộc khi một trong hai tài khoản là SellerPayable.</summary>
    public int? ShopId { get; set; }
    // Order thuộc module Quý, Shop thuộc module Hiệp: chưa có entity nên chưa đặt FK.
    public int? OrderId { get; set; }
    public int? PayoutId { get; set; }
    /// <summary>Khóa duy nhất để mỗi nghiệp vụ chỉ ghi sổ 1 lần (ví dụ "order:12:income").</summary>
    public string IdempotencyKey { get; set; } = "";
    public string? Note { get; set; }
    public DateTime CreatedAtUtc { get; set; }
}

/// <summary>Ví seller: chỉ có số dư khả dụng (requirement v1.1). Luôn bằng tổng ròng SellerPayable trong sổ cái.</summary>
public class SellerWallet
{
    public int ShopId { get; set; }
    public decimal AvailableBalance { get; set; }
    public int Version { get; set; }
    public DateTime UpdatedAtUtc { get; set; }
}

public enum PayoutStatus
{
    Pending,
    Approved,
    Paid,
    Rejected,
}

/// <summary>Một dòng trong bảng kê chi trả hàng tuần (ADM-07).</summary>
public class Payout
{
    public int Id { get; set; }
    public int ShopId { get; set; }
    public decimal Amount { get; set; }
    public DateOnly PeriodStart { get; set; }
    public DateOnly PeriodEnd { get; set; }
    public PayoutStatus Status { get; set; }
    public string? Note { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime? PaidAtUtc { get; set; }
    public int Version { get; set; }
}

using System.ComponentModel.DataAnnotations;
using BookHaven.Web.Models.Ordering;

namespace BookHaven.Web.Models.Finance;

// Tiền tệ: VND dùng long (đồng), đồng nhất với Models/Ordering.

public enum ShipmentStatus
{
    Created,    // Đã tạo vận đơn
    InTransit,  // Đang giao
    Delivered,  // Đã giao
    Cancelled   // Đã hủy vận đơn
}

public enum ReturnReasonCategory
{
    WrongItem,         // Giao sai hàng
    Damaged,           // Hư hỏng / rách / lỗi in
    Counterfeit,       // Hàng giả / kém chất lượng
    EbookCorruptFile,  // Ebook tệp lỗi / không mở được
    EbookWrongContent, // Ebook sai nội dung so với mô tả
    Other              // Lý do khác (lỗi người bán)
}

public enum ReturnRequestStatus
{
    PendingSeller,  // Chờ người bán phản hồi
    SellerRejected, // Người bán từ chối — chờ Admin phân xử
    ApprovedRefund, // Đã chấp nhận hoàn tiền
    AdminRejected   // Admin bác yêu cầu — đơn chuyển Hoàn tất
}

public enum DisputeDecision
{
    BuyerWins,  // Người mua đúng → hoàn tiền
    SellerWins  // Người bán đúng → đóng yêu cầu, đơn Hoàn tất
}

public enum LedgerEntryType
{
    Revenue,       // Doanh thu hàng (+)
    CommissionFee, // Phí hoa hồng (−)
    PaymentFee,    // Phí thanh toán (−)
    Refund,        // Ghi nhận hoàn tiền (0 nếu chưa ghi có ví, − nếu điều chỉnh)
    Payout         // Chi trả / rút tiền (−)
}

public enum PayoutStatus
{
    Pending,  // Chờ duyệt
    Paid,     // Đã chi trả (mô phỏng)
    Rejected  // Từ chối
}

/// <summary>Vận đơn giả lập cho đơn con sách giấy (SEL-04, mục 9).</summary>
public class Shipment
{
    public int Id { get; set; }
    public int OrderId { get; set; }
    public Order Order { get; set; } = null!;
    [Required, StringLength(40)]
    public string TrackingCode { get; set; } = "";
    [Required, StringLength(60)]
    public string CarrierName { get; set; } = "BookHaven Express";
    /// <summary>Tiền thu hộ COD (0 nếu thanh toán online).</summary>
    public long CodAmount { get; set; }
    public ShipmentStatus Status { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? DeliveredAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public List<ShipmentEvent> Events { get; set; } = [];
}

/// <summary>Lịch sử trạng thái vận đơn.</summary>
public class ShipmentEvent
{
    public int Id { get; set; }
    public int ShipmentId { get; set; }
    public ShipmentStatus Status { get; set; }
    public OrderActor Actor { get; set; }
    public string? ActorId { get; set; }
    [StringLength(500)]
    public string? Note { get; set; }
    public DateTime At { get; set; }
}

/// <summary>Yêu cầu đổi trả sách giấy hoặc khiếu nại ebook (BUY-11, SEL-05, ADM-05).</summary>
public class ReturnRequest
{
    public int Id { get; set; }
    public int OrderId { get; set; }
    public Order Order { get; set; } = null!;
    [Required]
    public string BuyerId { get; set; } = "";
    [Required]
    public string SellerId { get; set; } = "";
    /// <summary>True nếu là khiếu nại ebook (BR-17), false nếu đổi trả sách giấy (BR-06/BR-07).</summary>
    public bool IsEbookComplaint { get; set; }
    public ReturnReasonCategory ReasonCategory { get; set; }
    [Required, StringLength(1000)]
    public string Reason { get; set; } = "";
    /// <summary>Danh sách đường dẫn ảnh bằng chứng (phân tách bằng ';'), lưu ngoài thư mục public hoặc kiểm tra quyền khi tải.</summary>
    [StringLength(2000)]
    public string? EvidenceImagePaths { get; set; }
    public ReturnRequestStatus Status { get; set; }
    public long RefundAmount { get; set; }
    [StringLength(1000)]
    public string? SellerResponseNote { get; set; }
    public DateTime? SellerRespondedAt { get; set; }
    public string? AdminId { get; set; }
    public DisputeDecision? AdminDecision { get; set; }
    [StringLength(1000)]
    public string? AdminDecisionNote { get; set; }
    public DateTime? AdminDecidedAt { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public int Version { get; set; }
}

/// <summary>Ví seller — mỗi seller một ví (SEL-06, NFR-09).</summary>
public class SellerWallet
{
    [Key, Required]
    public string SellerId { get; set; } = "";
    public long AvailableBalance { get; set; }
    public long TotalEarned { get; set; }
    public long TotalWithdrawn { get; set; }
    public DateTime UpdatedAt { get; set; }
    public int Version { get; set; }
}

/// <summary>
/// Giao dịch ví bất biến (NFR-09): không sửa/xóa sau khi ghi, cập nhật cùng transaction với SellerWallet.
/// IdempotencyKey chống ghi trùng theo (đơn, loại) hoặc (payout, loại).
/// </summary>
public class LedgerEntry
{
    public int Id { get; set; }
    [Required]
    public string SellerId { get; set; } = "";
    public int? OrderId { get; set; }
    public int? PayoutId { get; set; }
    public LedgerEntryType Type { get; set; }
    /// <summary>Số tiền có dấu: dương (+) khi ghi có, âm (−) khi trừ phí/chi trả/hoàn tiền.</summary>
    public long Amount { get; set; }
    public long BalanceAfter { get; set; }
    [Required, StringLength(100)]
    public string IdempotencyKey { get; set; } = "";
    [StringLength(500)]
    public string? Description { get; set; }
    public DateTime CreatedAt { get; set; }
}

/// <summary>Yêu cầu rút tiền / chi trả cho seller (SEL-06, ADM-07).</summary>
public class Payout
{
    public int Id { get; set; }
    [Required]
    public string SellerId { get; set; } = "";
    public long Amount { get; set; }
    public PayoutStatus Status { get; set; }
    [StringLength(300)]
    public string? BankAccountInfo { get; set; }
    [StringLength(500)]
    public string? Note { get; set; }
    public string? ApprovedBy { get; set; }
    [StringLength(500)]
    public string? RejectionReason { get; set; }
    public DateTime RequestedAt { get; set; }
    public DateTime? ProcessedAt { get; set; }
    public int Version { get; set; }
}

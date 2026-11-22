using System.ComponentModel.DataAnnotations;
using BookHaven.Web.Models.Catalog;

namespace BookHaven.Web.Models.Ordering;

// Tiền tệ: VND không có đơn vị lẻ nên mọi số tiền dùng long (đồng).

/// <summary>8 trạng thái đơn con theo mục 7 requirement v1.1. Xem OrderStateMachine cho các bước chuyển hợp lệ.</summary>
public enum OrderStatus
{
    AwaitingPayment,      // Chờ thanh toán
    AwaitingConfirmation, // Chờ xác nhận
    Shipping,             // Đang giao (seller xác nhận → sinh mã vận đơn)
    Delivered,            // Đã giao (ebook: đã cấp quyền đọc)
    ReturnRequested,      // Trả hàng (người mua đang yêu cầu đổi trả)
    Completed,            // Hoàn tất
    Cancelled,            // Đã hủy
    Refunded              // Đã hoàn tiền
}

public enum OrderActor { Buyer, Seller, Admin, System }
public enum PaymentMethod { Cod, VnPay }
public enum PaymentStatus { Pending, Succeeded, Failed }
public enum RefundStatus { None, Pending, Done }

public class CartItem
{
    public int Id { get; set; }
    [Required]
    public string BuyerId { get; set; } = "";
    public int SkuId { get; set; }
    public Sku Sku { get; set; } = null!;
    public int Quantity { get; set; }
    /// <summary>BUY-07: người mua chọn món cần thanh toán; món không chọn ở lại giỏ.</summary>
    public bool IsSelected { get; set; } = true;
    public DateTime AddedAt { get; set; }
}

/// <summary>Đơn tổng: một lần checkout (một lần thanh toán), gồm nhiều đơn con.</summary>
public class OrderGroup
{
    public int Id { get; set; }
    [Required, StringLength(20)]
    public string Code { get; set; } = "";
    [Required]
    public string BuyerId { get; set; } = "";
    public PaymentMethod PaymentMethod { get; set; }
    [Required, StringLength(100)]
    public string RecipientName { get; set; } = "";
    [Required, StringLength(20)]
    public string Phone { get; set; } = "";
    [Required, StringLength(300)]
    public string Address { get; set; } = "";
    [StringLength(500)]
    public string? Note { get; set; }
    public long ItemsTotal { get; set; }
    public long ShippingTotal { get; set; }
    public long GrandTotal { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? PaidAt { get; set; }
    public List<Order> Orders { get; set; } = [];
    public List<Payment> Payments { get; set; } = [];
}

/// <summary>
/// Đơn con: mỗi shop một đơn; sách giấy và ebook của cùng shop tách thành 2 đơn (mục 5.5).
/// Mức phí được snapshot lúc đặt (BR-10).
/// </summary>
public class Order
{
    public int Id { get; set; }
    [Required, StringLength(24)]
    public string Code { get; set; } = "";
    public int OrderGroupId { get; set; }
    public OrderGroup Group { get; set; } = null!;
    [Required]
    public string SellerId { get; set; } = "";
    public OrderStatus Status { get; set; }
    public bool IsEbookOnly { get; set; }
    public long ItemsTotal { get; set; }
    public long ShippingFee { get; set; }
    public long Total { get; set; }
    public long CommissionAmount { get; set; }
    public decimal PaymentFeeRate { get; set; }
    public long PaymentFeeAmount { get; set; }
    /// <summary>Thu nhập seller = Giá trị hàng − Phí hoa hồng − Phí thanh toán (phí ship do người mua trả).</summary>
    public long SellerIncome { get; set; }
    public int? FeeVersionId { get; set; }
    public DateTime CreatedAt { get; set; }
    /// <summary>Online: lúc cổng báo thành công. COD: lúc chuyển "Đã giao".</summary>
    public DateTime? PaidAt { get; set; }
    public DateTime? ConfirmedAt { get; set; }
    public DateTime? ShippedAt { get; set; }
    public DateTime? DeliveredAt { get; set; }
    public DateTime? CompletedAt { get; set; }
    public DateTime? CancelledAt { get; set; }
    [StringLength(500)]
    public string? CancelReason { get; set; }
    public OrderActor? CancelledBy { get; set; }
    public RefundStatus RefundStatus { get; set; }
    public long RefundAmount { get; set; }
    public int Version { get; set; }
    public List<OrderItem> Items { get; set; } = [];
    public List<OrderEvent> Events { get; set; } = [];
}

public class OrderItem
{
    public int Id { get; set; }
    public int OrderId { get; set; }
    public int SkuId { get; set; }
    public int ProductId { get; set; }
    public int CategoryId { get; set; }
    [Required, StringLength(200)]
    public string Title { get; set; } = "";
    [Required, StringLength(100)]
    public string SkuName { get; set; } = "";
    public BookFormat Format { get; set; }
    public long UnitPrice { get; set; }
    public int Quantity { get; set; }
    public long LineTotal { get; set; }
    public decimal CommissionRate { get; set; }
    public long CommissionAmount { get; set; }
}

public class Payment
{
    public int Id { get; set; }
    public int OrderGroupId { get; set; }
    public OrderGroup Group { get; set; } = null!;
    public PaymentMethod Method { get; set; }
    [Required, StringLength(40)]
    public string TxnRef { get; set; } = "";
    public long Amount { get; set; }
    public PaymentStatus Status { get; set; }
    [StringLength(10)]
    public string? ResponseCode { get; set; }
    [StringLength(40)]
    public string? TransactionNo { get; set; }
    [StringLength(20)]
    public string? BankCode { get; set; }
    /// <summary>Dữ liệu phản hồi gốc từ cổng (JSON các tham số vnp_*), lưu để tra cứu/đối soát.</summary>
    public string? RawResponse { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? ProcessedAt { get; set; }
}

public class OrderEvent
{
    public int Id { get; set; }
    public int OrderId { get; set; }
    public OrderStatus? FromStatus { get; set; }
    public OrderStatus ToStatus { get; set; }
    public OrderActor Actor { get; set; }
    public string? ActorId { get; set; }
    [StringLength(500)]
    public string? Note { get; set; }
    public DateTime At { get; set; }
}

/// <summary>
/// Một lần lưu cấu hình phí (ADM-06). Mỗi lần Admin lưu tạo một bản mới có hiệu lực ngay; bản cũ giữ lại làm lịch sử.
/// Đơn dùng bản mới nhất có EffectiveFrom ≤ lúc đặt và snapshot mức phí (BR-10).
/// </summary>
public class FeeVersion
{
    public int Id { get; set; }
    public DateTime EffectiveFrom { get; set; }
    public decimal DefaultCommissionPercent { get; set; }
    /// <summary>% phí thanh toán trên giá trị đơn, áp cho cả online và COD.</summary>
    public decimal PaymentFeePercent { get; set; }
    public DateTime CreatedAt { get; set; }
    public string? CreatedBy { get; set; }
    public List<CategoryCommission> CategoryRates { get; set; } = [];
}

/// <summary>% hoa hồng riêng của một thể loại trong một phiên bản biểu phí.</summary>
public class CategoryCommission
{
    public int FeeVersionId { get; set; }
    public int CategoryId { get; set; }
    public decimal Percent { get; set; }
}

namespace BookHaven.Web.Models;

// Module vận chuyển & đổi trả (Thuận). OrderId trỏ tới đơn con của Quý; FK thêm khi có entity Order.

/// <summary>Trạng thái vận đơn giả lập, khớp các bước Chờ lấy hàng → Đang giao → Đã giao / Giao thất bại → hoàn hàng.</summary>
public enum ShipmentStatus
{
    Created,
    PickedUp,
    Delivered,
    Failed,
    Returned,
}

public class Shipment
{
    public int Id { get; set; }
    /// <summary>Đơn con; mỗi đơn con tối đa 1 vận đơn.</summary>
    public int OrderId { get; set; }
    public string Carrier { get; set; } = "";
    public string TrackingCode { get; set; } = "";
    public decimal Fee { get; set; }
    /// <summary>Tiền thu hộ khi giao; 0 nếu đã thanh toán online.</summary>
    public decimal CodAmount { get; set; }
    public ShipmentStatus Status { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime UpdatedAtUtc { get; set; }
    public int Version { get; set; }
    public List<ShipmentEvent> Events { get; set; } = [];
}

/// <summary>Lịch sử trạng thái vận đơn (BUY-10 hành trình, ADM-04).</summary>
public class ShipmentEvent
{
    public long Id { get; set; }
    public int ShipmentId { get; set; }
    public ShipmentStatus Status { get; set; }
    public string? Note { get; set; }
    public DateTime OccurredAtUtc { get; set; }
}

public enum ReturnReason
{
    WrongItem,
    Damaged,
    Counterfeit,
    /// <summary>Khiếu nại ebook (BR-17): tệp lỗi, sai nội dung.</summary>
    EbookIssue,
}

public enum ReturnRequestStatus
{
    /// <summary>Chờ seller phản hồi (48 giờ, BR-06).</summary>
    AwaitingSeller,
    /// <summary>Seller đồng ý hoặc quá hạn tự chấp nhận; chờ hàng hoàn về.</summary>
    Accepted,
    /// <summary>Seller từ chối; chờ sàn phân xử (ADM-05).</summary>
    Disputed,
    /// <summary>Đóng yêu cầu, seller đúng.</summary>
    Rejected,
    Refunded,
}

public class ReturnRequest
{
    public int Id { get; set; }
    public int OrderId { get; set; }
    public string BuyerId { get; set; } = "";
    public ReturnReason Reason { get; set; }
    public string Description { get; set; } = "";
    public ReturnRequestStatus Status { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime SellerDeadlineUtc { get; set; }
    public DateTime? SellerRespondedAtUtc { get; set; }
    public string? SellerNote { get; set; }
    public string? AdminNote { get; set; }
    public decimal? RefundAmount { get; set; }
    public int Version { get; set; }
    public List<ReturnEvidence> Evidence { get; set; } = [];
}

/// <summary>Ảnh bằng chứng; tệp lưu ngoài wwwroot, chỉ lưu đường dẫn tương đối.</summary>
public class ReturnEvidence
{
    public int Id { get; set; }
    public int ReturnRequestId { get; set; }
    /// <summary>Người gửi: Buyer hoặc Seller (SEL-05 phản hồi kèm bằng chứng).</summary>
    public string UploadedBy { get; set; } = "";
    public string FilePath { get; set; } = "";
    public DateTime UploadedAtUtc { get; set; }
}

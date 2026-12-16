using System.ComponentModel.DataAnnotations;

namespace BookHaven.Web.Models.Accounts;

public enum NotificationType
{
    OrderPlaced,            // Người mua: đặt hàng thành công
    OrderStatusChanged,     // Người mua: đơn con đổi trạng thái
    SellerNewOrder,         // Người bán: có đơn mới
    SellerOrderUpdate,      // Người bán: người mua hủy đơn / yêu cầu trả hàng
    ShopReviewed,           // Chủ shop: kết quả duyệt hồ sơ
    ShopBankChanged,        // Chủ shop: cảnh báo tài khoản nhận tiền vừa đổi
    AdminShopSubmitted,     // Admin: hồ sơ shop mới chờ duyệt
    AdminShopBankChanged,   // Admin: seller đổi tài khoản nhận tiền
    ProductReviewed,        // Người bán: kết quả duyệt / gỡ sách (ADM-02)
    AdminProductSubmitted   // Admin: sách mới hoặc sách sửa lại chờ duyệt (ADM-02)
}

/// <summary>BUY-13: một thông báo trên website (chuông). Email đi kèm được gửi qua hàng đợi, không lưu ở đây.</summary>
public class Notification
{
    public int Id { get; set; }
    [Required] public string UserId { get; set; } = "";
    public NotificationType Type { get; set; }
    /// <summary>Id đối tượng liên quan (đơn tổng, đơn con hoặc shop) để chống gửi trùng.</summary>
    public int? RefId { get; set; }
    [Required, StringLength(150)] public string Title { get; set; } = "";
    [Required, StringLength(500)] public string Message { get; set; } = "";
    /// <summary>Đường dẫn nội bộ (bắt đầu bằng "/"), mở khi bấm vào thông báo.</summary>
    [StringLength(300)] public string? LinkUrl { get; set; }
    public bool IsRead { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? ReadAt { get; set; }
}

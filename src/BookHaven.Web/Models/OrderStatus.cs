namespace BookHaven.Web.Models;

// BẢN GIẢ (stub) do Thuận tạo để module vận chuyển/đổi trả/tài chính có thể tham chiếu.
// Chủ sở hữu: Quý (OrderStateMachine). Lấy 10 trạng thái đơn con ở mục 7 SRS v1.0;
// Quý chốt lại theo v1.1 và thay file này, Thuận sẽ cập nhật phần dùng.
public enum OrderStatus
{
    AwaitingPayment,   // Chờ thanh toán
    AwaitingConfirm,   // Chờ xác nhận
    AwaitingPickup,    // Chờ lấy hàng
    Shipping,          // Đang giao
    Delivered,         // Đã giao
    DeliveryFailed,    // Giao thất bại
    Cancelled,         // Đã hủy
    Returning,         // Trả hàng
    Completed,         // Hoàn tất
    Refunded,          // Đã hoàn tiền
}

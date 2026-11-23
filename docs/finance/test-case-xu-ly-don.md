# Test Case — Xử lý đơn hàng (SEL-04) & Job nền tự động

Phụ trách: **Hồ Huy Thuận (24521735)**
Nhánh: `feature/SEL-04-order-processing`
Kiểm thử tự động tương ứng: `tests/BookHaven.Finance.Checks/OrderProcessingChecks.cs` (`dotnet run --project tests/BookHaven.Finance.Checks`)

| Mã TC | Nhóm | Điều kiện đầu (Given) | Hành động (When) | Kết quả mong đợi (Then) | Rule / AC |
|---|---|---|---|---|---|
| TC-ORD-01 | SEL-04 Xác nhận đơn | Đơn sách giấy COD trạng thái `Chờ xác nhận` thuộc `seller1` | `seller1` bấm "Xác nhận & sinh mã vận đơn" | Đơn chuyển `Đang giao`, có `ConfirmedAt`/`ShippedAt`, sinh `Shipment` với mã `BH...`, `CodAmount = order.Total`, trạng thái vận đơn `InTransit`, gọi `INotificationService.OrderStatusChangedAsync` | SEL-04 |
| TC-ORD-02 | SEL-04 Cập nhật đã giao (COD) | Đơn COD trạng thái `Đang giao` thuộc `seller1`, `PaidAt == null` | `seller1` bấm "Cập nhật Đã giao" | Đơn chuyển `Đã giao`, `PaidAt` được gán (coi như đã thu tiền COD), `DeliveredAt` được gán, `Shipment.Status = Delivered`, gọi `OrderStatusChangedAsync` | SEL-04, mục 4 |
| TC-ORD-03 | SEL-04 Hủy hết hàng | Đơn `Chờ xác nhận` gồm 2 cuốn SKU A (tồn kho đang là 8) | `seller1` hủy với lý do "Hết hàng trong kho" | Đơn chuyển `Đã hủy`, `CancelReason` được lưu, tồn kho SKU A tăng lại thành 10, gọi `OrderStatusChangedAsync`. Nếu không nhập lý do → bị từ chối (`ValidationException`) | SEL-04, BR-04 |
| TC-ORD-04 | Phân quyền Seller | Đơn thuộc `seller1` ở trạng thái `Chờ xác nhận` / `Đang giao` | `seller2` gọi xác nhận / cập nhật đã giao / hủy | Bị từ chối (`ValidationException: Không tìm thấy đơn hàng`), trạng thái đơn và vận đơn không đổi | ADM-10, SEL-04 |
| TC-ORD-05 | Chuyển trạng thái sai | Đơn đang ở `Chờ thanh toán` hoặc `Đã hủy` | `seller1` cố xác nhận hoặc đánh dấu đã giao | Bị từ chối (`InvalidOrderTransitionException`), không sinh vận đơn | OrderStateMachine |
| TC-ORD-06 | Job BR-03 (15 phút) | Đơn VNPay `Chờ thanh toán` tạo trước 20 phút (> `PaymentTimeout` 15 phút), kèm đơn mới tạo 5 phút | Chạy `CancelExpiredPaymentsAsync` | Đơn quá 15 phút chuyển `Đã hủy`, tồn kho được cộng lại, `Payment` pending chuyển `Failed`; đơn mới tạo 5 phút giữ nguyên `Chờ thanh toán` | BR-03, BR-04 |
| TC-ORD-07 | Job BR-02 (48 giờ) | Đơn `Chờ xác nhận` tạo trước 50 giờ (> `ConfirmationTimeout` 48 giờ), tồn kho SKU đang là 5, đặt 3 cuốn; kèm đơn mới 10 giờ | Chạy `CancelUnconfirmedOrdersAsync` | Đơn quá 48 giờ chuyển `Đã hủy`, tồn kho tăng lên 8, `CancelledBy = System`; đơn mới 10 giờ giữ nguyên | BR-02, BR-04 |
| TC-ORD-08 | Job BR-08 (Hoàn tất + Ví) | Đơn `Đã giao` quá `ReturnWindow` (8 ngày > 7 ngày), không có `ReturnRequest` mở | Chạy `CompleteDeliveredOrdersAsync` 2 lần liên tiếp | Lần 1: đơn chuyển `Hoàn tất`, ví `seller1` được ghi có đúng `SellerIncome` (3 bút toán ledger). Lần 2: không đổi gì, số dư ví không tăng thêm (idempotent) | BR-06, BR-08, NFR-09 |
| TC-ORD-09 | Job BR-08 chặn khi có đổi trả mở | Đơn `Đã giao` quá `ReturnWindow` nhưng có `ReturnRequest` trạng thái `PendingSeller` hoặc `SellerRejected` | Chạy `CompleteDeliveredOrdersAsync` | Đơn không chuyển `Hoàn tất`, ví seller không được ghi có | BR-06, BR-08 |
| TC-ORD-10 | Admin chạy job thủ công | Admin đăng nhập vào `/Admin/Jobs` | Bấm "Chạy job ngay (tất cả)" hoặc chạy từng job | Xử lý các đơn đủ điều kiện, hiển thị thông báo tổng kết và cập nhật bảng "Kết quả chạy gần nhất" | Mục 10 Demo |

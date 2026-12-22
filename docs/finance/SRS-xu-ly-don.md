# SRS — Xử lý đơn hàng (Seller) & Job nền tự động

Phụ trách: **Hồ Huy Thuận (24521735)**
Yêu cầu: **SEL-04** · **BR-02**, **BR-03**, **BR-06**, **BR-08** · **NFR-09**
Nhánh: `feature/SEL-04-order-processing`
Căn cứ: *BookHaven — Requirements & BA (MVP)* **v1.1** (mục 4, 5.2, 6, 7, 8 NFR-09, 9) và file phân công nhóm.

---

## 1. Phạm vi & tích hợp với các module khác

| Thành phần | Nguồn | Cách sử dụng |
|---|---|---|
| `Order`, `OrderGroup`, `OrderItem`, `OrderEvent`, `Payment` | Quý (`BUY-08`) | Đọc/hiển thị đơn con của shop, lịch sử trạng thái |
| `OrderStateMachine`, `OrderService` | Quý (`BUY-08`) | Chuyển trạng thái đơn hợp lệ, hủy đơn + trả tồn kho sách giấy (BR-04) |
| `OrderingOptions` | Quý (`BUY-08`) | Đọc các mốc thời gian cấu hình: `PaymentTimeout` (15p), `ConfirmationTimeout` (48h), `ReturnWindow` (7 ngày) |
| `IShippingService` / `IShipmentService` & entity `Shipment` | Thuận (`SEL-06-finance-foundation`) | Sinh mã vận đơn giả lập khi seller xác nhận, cập nhật trạng thái vận chuyển (`Đang giao` → `Đã giao`) và thu tiền COD |
| `IWalletService.CreditCompletedOrderAsync` | Thuận (`SEL-06-finance-foundation`) | Ghi có ví seller (idempotent trong transaction) khi job nền chuyển đơn sang `Hoàn tất` |
| `ReturnRequest` | Thuận (`SEL-06-finance-foundation`) | Job tự hoàn tất kiểm tra đơn không có `ReturnRequest` đang mở |
| `INotificationService.OrderStatusChangedAsync` | Hiệp (hiện dùng stub qua DI) | Gọi sau khi đổi trạng thái đơn (được `OrderService` gọi sẵn hoặc gọi trực tiếp khi đổi trạng thái kèm shipment) |

---

## 2. Chức năng SEL-04 — Xử lý đơn phía Seller

### 2.1. Quyền truy cập
- Area `Seller`, yêu cầu `[Authorize(Roles = "Seller")]`.
- Mọi thao tác xem chi tiết, xác nhận, cập nhật đã giao, hủy đơn đều kiểm tra `order.SellerId == currentUserId`. Nếu không thuộc shop hiện tại → từ chối (404 / thông báo lỗi không tìm thấy đơn).
- Mọi thao tác thay đổi dữ liệu dùng `POST` kèm `[ValidateAntiForgeryToken]` và kiểm tra concurrency (`expectedVersion`).

### 2.2. Màn hình & luồng thao tác

1. **Danh sách đơn hàng của shop (`/Seller/Orders`)**
   - Lọc theo trạng thái (`Chờ xác nhận`, `Đang giao`, `Đã giao`, `Trả hàng`, `Hoàn tất`, `Đã hủy`, `Đã hoàn tiền`), phương thức thanh toán (`COD` / `VNPay`), từ khóa (mã đơn).
   - Hiển thị: mã đơn con, ngày đặt, phương thức thanh toán, loại đơn (Sách giấy / Ebook), tổng tiền hàng, trạng thái đơn, mã vận đơn (nếu có), nút xem chi tiết.
   - Đếm nhanh số đơn `Chờ xác nhận` cần xử lý (cảnh báo hạn 48 giờ theo BR-02).

2. **Chi tiết đơn hàng (`/Seller/Orders/Details/{id}`)**
   - Thông tin đơn con: mã đơn, trạng thái, ngày tạo, hạn xác nhận (nếu đang `Chờ xác nhận`), phương thức thanh toán, trạng thái thanh toán (`PaidAt`).
   - Thông tin người nhận (snapshot từ `OrderGroup`: tên, SĐT, địa chỉ, ghi chú).
   - Danh sách sách (`OrderItem`), giá trị hàng, hoa hồng, phí thanh toán, thu nhập dự kiến của seller.
   - Thông tin vận đơn (`Shipment`): mã vận đơn giả lập, tiền COD, trạng thái vận chuyển, lịch sử vận chuyển (với đơn sách giấy).
   - Lịch sử trạng thái đơn (`OrderEvent`).
   - Các nút thao tác tùy trạng thái hiện tại:
     - **Chờ xác nhận (`AwaitingConfirmation`)**:
       - **Xác nhận & tạo vận đơn**: gọi `OrderStateMachine` chuyển sang `Đang giao` (`Shipping`), sinh mã vận đơn giả lập qua dịch vụ shipping của foundation (lưu `Shipment` kèm tiền COD = `order.Total` nếu thanh toán COD, ngược lại 0), gọi `INotificationService.OrderStatusChangedAsync`.
       - **Hủy đơn (hết hàng)**: yêu cầu nhập lý do bắt buộc, gọi `OrderService.CancelAsync` (chuyển `Cancelled`, tự động cộng lại tồn kho sách giấy theo BR-04, đánh dấu chờ hoàn tiền nếu đã thanh toán online, gửi thông báo).
     - **Đang giao (`Shipping`)**:
       - **Cập nhật "Đã giao"**: chuyển sang `Đã giao` (`Delivered`) qua `OrderStateMachine` (đối với COD, `OrderStateMachine.Apply` tự đặt `PaidAt = now` coi như đã thu tiền theo mục 4), cập nhật `Shipment` sang trạng thái đã giao, gửi thông báo `OrderStatusChangedAsync`.

### 2.3. Quy tắc kiểm tra
- Không cho phép seller xác nhận đơn đã hủy, đơn đang chờ thanh toán online (`AwaitingPayment`), hoặc đơn không thuộc shop mình.
- Không cho phép cập nhật "Đã giao" khi đơn chưa ở trạng thái `Đang giao`.
- Không cho phép hủy đơn khi không nhập lý do hoặc đơn đã sang `Đang giao` trở đi.

---

## 3. Job nền tự động (`BackgroundService`) & Trang quản trị `/Admin/Jobs`

### 3.1. Các tác vụ tự động

Cả 4 tác vụ chạy định kỳ trong `BackgroundService` (mặc định mỗi 1 phút, cấu hình được qua `OrderJobsOptions`), và được gom vào một service dùng chung (`IOrderAutomationService`) để cả `BackgroundService` lẫn màn hình Admin đều gọi được.

| Tác vụ | Rule | Điều kiện truy vấn | Hành động |
|---|---|---|---|
| **Tự hủy đơn online quá hạn thanh toán** | BR-03 | `Status == AwaitingPayment` và `CreatedAt <= now - OrderingOptions.PaymentTimeout` (mặc định 15 phút) | Gọi `OrderService.CancelAsync(..., OrderActor.System, null, "Tự động hủy do quá hạn thanh toán")`: chuyển `Cancelled`, trả tồn kho (BR-04), gửi thông báo. Đồng thời đánh dấu `Payment` đang `Pending` (nếu có) sang `Failed` nếu cần. |
| **Tự hủy đơn seller không xác nhận** | BR-02 | `Status == AwaitingConfirmation` và `(PaidAt ?? CreatedAt) <= now - OrderingOptions.ConfirmationTimeout` (mặc định 48 giờ) | Gọi `OrderService.CancelAsync(..., OrderActor.System, null, "Tự động hủy do seller không xác nhận trong thời hạn")`: chuyển `Cancelled`, trả tồn kho (BR-04), đánh dấu chờ hoàn tiền nếu đã thanh toán online, gửi thông báo. |
| **Tự hoàn tất đơn hết hạn đổi trả** | BR-06, BR-08 | `Status == Delivered` và `DeliveredAt <= now - OrderingOptions.ReturnWindow` (mặc định 7 ngày; demo rút xuống vài phút) và **không có** `ReturnRequest` đang mở cho đơn đó | Chuyển `Delivered` → `Completed` qua `OrderService.TransitionAsync(..., OrderActor.System, ...)` (hoặc trong cùng luồng idempotent), sau đó gọi `IWalletService.CreditCompletedOrderAsync(order.Id)` để ghi có ví seller đúng 1 lần (NFR-09). |
| **Ghi nhận hoàn tiền** | BR-07, NFR-09 | `RefundStatus == Pending` | Gọi `RecordRefundAsync` rồi đặt `RefundStatus = Done` trong một transaction. Hoàn tiền là mô phỏng |

Tác vụ hoàn tất cũng ghi có bù cho đơn *Hoàn tất* chưa có dòng doanh thu trong sổ cái, phòng khi lần chạy trước lỗi giữa chừng.

> **Lưu ý về BR-02 mốc tính 48 giờ:** Với đơn COD, `CreatedAt` là lúc đơn vào `Chờ xác nhận`. Với đơn VNPay, đơn vào `Chờ xác nhận` khi thanh toán thành công (`PaidAt`). Dùng `order.PaidAt ?? order.CreatedAt` để tính mốc 48 giờ công bằng cho cả COD và VNPay.

> **Lưu ý idempotent & chống lỗi đơn lẻ:** Job xử lý từng đơn độc lập; nếu 1 đơn lỗi (ví dụ concurrency do seller vừa thao tác), ghi log và tiếp tục các đơn khác, không làm dừng cả đợt chạy. `CreditCompletedOrderAsync` của foundation đã idempotent theo `(OrderId, EntryType)`, đảm bảo chạy lại nhiều lần không ghi có ví 2 lần.

### 3.2. Màn hình Admin (`/Admin/Jobs`)
- Area `Admin`, yêu cầu `[Authorize(Roles = "Admin")]`.
- Hiển thị cấu hình thời hạn hiện tại (`PaymentTimeout`, `ConfirmationTimeout`, `ReturnWindow`), số lượng đơn hiện đang đủ điều kiện xử lý cho từng job, thời điểm chạy gần nhất và kết quả đợt chạy gần nhất.
- Nút **"Chạy tất cả job ngay"** và nút chạy riêng từng job (`POST` + `[ValidateAntiForgeryToken]`) phục vụ demo nhanh mà không phải chờ chu kỳ nền.

# Bàn giao Phần 2 — Ebook PDF (`SEL-11`, `BUY-18`, `BR-16`, `BR-17`, `BR-18`)

Tài liệu mô tả ngắn gọn các màn hình, quy tắc nghiệp vụ và test case cho Phần 5.

## 1. Các màn hình & đường dẫn

| Vai trò | Màn hình / Đường dẫn | Chức năng |
|---|---|---|
| Seller | `/Seller/Products/Edit/{id}` | Hiển thị trạng thái có/chưa có tệp PDF trên từng SKU ebook; khung tải lên / thay thế tệp `.pdf` (tối đa 20 MB) và ảnh giấy tờ quyền phân phối (`JPG`/`PNG`/`WEBP`, tối đa 5 MB). Tải mới hoặc thay tệp tự đưa sách về `Chờ duyệt` (trừ sách đang bị Admin gỡ). |
| Khách / Buyer | `/sach/{slug}-{id}` | SKU ebook chưa có tệp PDF bị khóa chọn và hiện "Chưa có tệp phát hành". Nút "Đọc thử 2 chương đầu" chỉ hiện cho 6 ấn bản mẫu trong `DemoEditions`. |
| Buyer | `/Buyer/Library` | Liệt kê các ebook thuộc đơn `Đã giao` / `Hoàn tất` có `EbookLicense` còn hiệu lực; hiện dung lượng PDF và số lượt tải còn lại (`X/5`). |
| Buyer | `/Buyer/Library/Viewer/{skuId}` | Trình xem PDF trực tuyến trên giao diện tối, hiện watermark `<email> · #<mã đơn>`, nút mở tab mới (không tốn lượt) và nút tải PDF có đếm lượt. |
| Buyer | `/Buyer/Library/File/{skuId}` (GET) | Trả luồng PDF `inline` hỗ trợ Range (`Cache-Control: no-store`), không tính lượt tải. |
| Buyer | `/Buyer/Library/Download/{skuId}` (POST) | Tăng `DownloadCount` nguyên tử (`DownloadCount < 5`) và trả tệp đính kèm; hết 5 lượt thì từ chối nhưng vẫn cho đọc trực tuyến. |

## 2. Test case đề xuất

| Mã | Kịch bản | Kết quả mong đợi |
|---|---|---|
| TC-EB-01 | Seller tải tệp `.exe` đổi tên thành `.pdf`, tệp rỗng, hoặc tệp > 20 MB | Hệ thống từ chối (kiểm tra đuôi, dung lượng và chữ ký `%PDF-`), không lưu đĩa |
| TC-EB-02 | Seller tải PDF lần đầu nhưng bỏ trống ảnh giấy tờ quyền phân phối | Hệ thống báo lỗi, yêu cầu ảnh giấy tờ (`JPG`/`PNG`/`WEBP` ≤ 5 MB) |
| TC-EB-03 | Seller tải PDF + giấy tờ hợp lệ lên sách `Đã duyệt` | Lưu tệp ngoài `wwwroot` (`App_Data/ebooks`), tên GUID; sách tự chuyển về `Chờ duyệt` và báo Admin |
| TC-EB-04 | Seller thay PDF mới (không đổi ảnh giấy tờ) | Cập nhật PDF mới, giữ PDF đã duyệt cho người mua tới khi bản mới được duyệt, giữ nguyên ảnh giấy tờ cũ |
| TC-EB-05 | Người mua thêm SKU ebook chưa có `EbookFile` vào giỏ hoặc đặt hàng | Bị chặn ở cả trang chi tiết, `CartService` và `CheckoutService` |
| TC-EB-06 | Người mua chọn ebook thanh toán qua COD | Bị chặn (`BR-16`), chỉ cho thanh toán online qua VNPay |
| TC-EB-07 | Thanh toán VNPay thành công cho đơn ebook | Đơn chuyển `Đã giao`, tạo 1 `EbookLicense` (`DownloadCount = 0`), ebook hiện ngay trong `/Buyer/Library` |
| TC-EB-08 | Buyer mở xem PDF trực tuyến 10 lần liên tiếp | Xem bình thường với Range request, `DownloadCount` vẫn giữ nguyên |
| TC-EB-09 | Buyer bấm tải PDF 5 lần, rồi bấm lần thứ 6 | Lần 1–5 tải thành công (`DownloadCount` tăng 1→5); lần 6 bị chặn với thông báo hết lượt, vẫn đọc trực tuyến được |
| TC-EB-10 | Đơn ebook bị hoàn tiền (`Refunded`) | `RevokeForOrderAsync` đánh dấu `IsRevoked = true`; mở `Viewer`, `File`, `Download` đều bị từ chối và ebook biến mất khỏi Tủ |
| TC-EB-11 | Seller ẩn sách hoặc Admin gỡ sách sau khi Buyer đã mua | Khách/người chưa mua mở link sách hoặc đọc thử đều 404; Buyer đã mua vẫn đọc và tải được trong Tủ ebook |
| TC-EB-12 | Mở trang chi tiết sách thông thường (không thuộc 6 cuốn `DemoEditions`) | Không hiện nút "Đọc thử 2 chương đầu" và không sinh 4 chương văn mẫu |

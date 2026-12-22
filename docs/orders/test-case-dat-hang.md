# Test case — Luồng đặt hàng

Căn cứ requirement v1.1. Tự động: `dotnet run --project tests/BookHaven.Orders.Checks` (357 kiểm tra).
Thủ công: chạy `.\start.ps1`, đăng nhập `buyer@bookhaven.local` (cùng mật khẩu Admin nhập lúc khởi động) và `admin@bookhaven.local`.

| ID | Yêu cầu | Bước | Kết quả mong đợi | Tự động |
|---|---|---|---|---|
| TC-01 | BUY-07 | Thêm cùng sách 2 lần (2 + 1) và 1 sách shop khác | Giỏ gộp số lượng (3), nhóm theo 2 shop | ✔ |
| TC-02 | BUY-07 | Thêm số lượng vượt tồn kho / số lượng 0 | Báo "Chỉ còn n cuốn" / "Số lượng phải lớn hơn 0" | ✔ |
| TC-03 | BUY-07 | Người bán thêm sách của chính shop mình; thêm ebook lần 2 | Bị từ chối | ✔ |
| TC-04 | BUY-07 | Bỏ chọn 1 món rồi thanh toán | Tổng chỉ tính món đã chọn; món bỏ chọn còn trong giỏ sau khi đặt | ✔ + thủ công |
| TC-05 | BR-16, AC BUY-08 | Món đã chọn có ebook, chọn COD | Radio COD bị khóa; service từ chối; giỏ và tồn kho giữ nguyên | ✔ + thủ công |
| TC-06 | AC BUY-08 | Checkout COD giỏ 2 shop | 1 đơn tổng, 2 đơn con *Chờ xác nhận*, phí ship từng shop, kho bị trừ, có email xác nhận | ✔ |
| TC-07 | Mục 5.5 | Sách giấy + ebook cùng shop | 2 đơn con: đơn sách giấy có phí ship, đơn ebook phí ship 0; 1 giao dịch cho đơn tổng | ✔ + thủ công |
| TC-08 | AC BUY-08, BR-05 | Hai người mua cuốn cuối cùng (người 2 đã đọc tồn kho = 1) | Chỉ người 1 thành công, tồn kho = 0, giỏ người 2 giữ nguyên | ✔ |
| TC-09 | BR-05 | Dòng 1 đủ hàng, dòng 2 hết hàng | Rollback, báo rõ sách hết, tồn kho dòng 1 không đổi | ✔ |
| TC-10 | AC BUY-08 | VNPay thất bại (mã 24) | Tất cả đơn con *Đã hủy*, tồn kho trả lại, giao dịch *Thất bại* | ✔ + thủ công |
| TC-11 | BR-03 | Quá 15 phút (job hủy) rồi VNPay mới báo thành công | Đơn vẫn *Đã hủy*, tồn kho đã trả, *Chờ hoàn tiền* | ✔ |
| TC-12 | BR-03 | Cấu hình `Ordering:PaymentTimeout` = 2 phút | `vnp_ExpireDate` = lúc tạo + 2 phút | ✔ |
| TC-13 | BR-09 | Sách thể loại con "Tiểu thuyết" (cha "Văn học" 8%) | Đơn dùng 8%; thể loại không cấu hình dùng mặc định | ✔ |
| TC-14 | BR-09, mục 4 | Phí thanh toán đơn COD | Áp % phí trên giá trị đơn; thu nhập = 300.000 − 24.000 − 3.300 | ✔ |
| TC-15 | ADM-06, BR-10 | Lưu cấu hình phí mới | Áp dụng ngay cho đơn mới; đơn cũ giữ %, số tiền và cấu hình cũ; lịch sử có 2 dòng | ✔ |
| TC-16 | ADM-06 | Nhập hoa hồng 6.5, phí 2.5, thể loại 7.25 | Lưu đúng (không bị hiểu thành 65/25), form điền sẵn mức mới | thủ công |
| TC-17 | ADM-06 | Hoa hồng 60% / phí 11% / 3 chữ số thập phân / thể loại không tồn tại | Bị từ chối | ✔ |
| TC-18 | BUY-10, BR-01 | Người mua hủy đơn *Chờ xác nhận* | *Đã hủy*, kho trả lại, đơn COD chưa thu tiền nên không hoàn tiền | ✔ |
| TC-19 | BUY-10, BR-01 | Người mua hủy đơn *Đang giao* / *Chờ thanh toán* | Bị từ chối, giao diện không hiện nút hủy | ✔ |
| TC-20 | SEL-04 | Seller hủy đơn *Chờ xác nhận* (hết hàng) không nhập lý do / có lý do | Không lý do → từ chối; có lý do → *Đã hủy*, kho trả lại | ✔ |
| TC-21 | ADM-04 | Admin thử xác nhận hoặc hủy đơn thay seller | Bị từ chối; Admin chỉ cập nhật *Đã giao* và phân xử đổi trả | ✔ |
| TC-22 | BUY-10, NFR-06 | Người mua/bán khác thao tác đơn không phải của mình | "Không tìm thấy đơn hàng" | ✔ |
| TC-23 | Đồng thời | Thao tác với `version` cũ | "Đơn hàng vừa thay đổi" | ✔ |
| TC-24 | Mục 7, SEL-04 | Chờ xác nhận → Đang giao (seller xác nhận) → Đã giao (Admin) → Hoàn tất (System) | Lịch sử 4 mục; COD ghi nhận đã thu khi *Đã giao*; người mua không tự hoàn tất được | ✔ |
| TC-25 | Mục 7, BR-04 | Đã giao → Trả hàng (người mua) → Đã hoàn tiền (seller) | Kho cộng lại, *Chờ hoàn tiền* = tổng đơn; seller không tự tạo yêu cầu trả hàng | ✔ |
| TC-26 | BR-16 | Đơn ebook thanh toán VNPay thành công | *Đã giao* ngay, cấp quyền ebook đúng 1 lần | ✔ + thủ công |
| TC-27 | BR-17 | Khiếu nại ebook được Admin chấp nhận | Thu hồi quyền ebook, *Chờ hoàn tiền* | ✔ |
| TC-28 | VNPay | URL thanh toán | Có chữ ký, `vnp_Amount` = tiền × 100, giờ GMT+7, `vnp_IpAddr` IPv4; sửa tham số → sai chữ ký | ✔ + thủ công |
| TC-29 | NFR-06, NFR-09 | IPN sai chữ ký / sai số tiền / mã lạ | 97 / 04 / 01, không đổi dữ liệu | ✔ + curl |
| TC-30 | NFR-09, mục 10 | Gửi lại cùng callback thành công | Lần 2 trả 02; lưu mã giao dịch và dữ liệu phản hồi gốc (không lưu chữ ký) | ✔ |
| TC-31 | Mục 7 | 8 × 8 trạng thái × 4 vai trò | Chỉ đúng 14 tổ hợp (10 bước chuyển) trong bảng mục 7 được phép | ✔ |
| TC-32 | ADM-11, mục 12 | Số liệu dashboard | GMV = tổng đơn hoàn tất; số đơn = tổng đơn con; doanh thu sàn = hoa hồng + phí; take rate = doanh thu / GMV | ✔ |
| TC-33 | ADM-04 | Lọc theo email shop + trạng thái + COD | Chỉ ra đơn khớp | thủ công |
| TC-34 | ADM-10 | Chưa đăng nhập mở `/Admin/Orders` | Chuyển tới trang đăng nhập | curl |

# Kịch bản demo BookHaven

Thời lượng: khoảng 12 phút, cộng hỏi đáp. Chạy trên máy demo theo [hướng dẫn demo trên máy](../demo-tren-may.md).

## Chuẩn bị (trước buổi demo 30 phút)

- [ ] Khôi phục bộ dữ liệu demo và làm hết [danh sách kiểm tra trước giờ demo](../demo-tren-may.md#5-kiểm-tra-trước-giờ-demo).
- [ ] Mở 3 cửa sổ trình duyệt riêng (hồ sơ Chrome khác nhau hoặc ẩn danh), mỗi cửa sổ đăng nhập một vai. Chung một cửa sổ thì vai sau đẩy vai trước ra.
- [ ] Để sẵn trên màn hình nền: 1 ảnh bìa, 1 ảnh giấy tờ mẫu, 1 tệp PDF mẫu, 1 ảnh sách rách. Đều là ảnh tự tạo, không dùng giấy tờ thật.
- [ ] Để sẵn thẻ test VNPay. Không quét QR, không nhập thẻ thật.
- [ ] Phóng to trình duyệt 110–125% để người ngồi xa đọc được.

| Cửa sổ | Tài khoản | Vai |
|---|---|---|
| A | `buyer.test@bookhaven.local` | Người mua |
| B | `nhasach.phuongnam@bookhaven.local` | Người bán (Nhà sách Phương Nam) |
| C | `admin@bookhaven.local` | Quản trị |

Mật khẩu là mật khẩu đặt khi tạo bộ dữ liệu demo, do người giữ máy giữ, không ghi vào tài liệu. Cần thêm tài khoản khác thì xem [danh sách tài khoản test](../test-accounts.md).

## Kịch bản

Ở Development, hạn đổi trả là 5 phút, nên đơn ở bước 2 phải giao sớm để kịp hoàn tất ở bước 6.

| # | Phút | Người nói (gợi ý) | Cửa sổ | Thao tác | Lời dẫn | Điểm cần chỉ ra |
|---|---|---|---|---|---|---|
| 1 | 0:00–1:00 | Tài | Slide | Slide bìa, bài toán, 3 vai trò | "BookHaven là sàn sách nhiều người bán. Người mua đặt một lần từ nhiều shop, sàn giữ tiền tới khi đơn hoàn tất rồi trả cho người bán." | |
| 2 | 1:00–3:00 | Tài, Quý | A | Gõ `so do` ở ô tìm kiếm. Mở "Số đỏ", thêm bản giấy vào giỏ. Thêm một sách giấy của shop khác. Vào Giỏ hàng, Thanh toán, chọn địa chỉ, chọn **COD**, Đặt hàng | "Gõ không dấu vẫn ra. Giỏ gom theo shop. Một lần đặt tách thành hai đơn con, mỗi shop một đơn, một phí vận chuyển." | 2 đơn con, email xác nhận |
| 3 | 3:00–4:00 | Thuận | B | Đơn hàng → mở đơn mới → **Xác nhận & sinh mã vận đơn** → **Cập nhật Đã giao** | "Người bán có 48 giờ để xác nhận, quá hạn đơn tự hủy. Vận chuyển được mô phỏng, có mã vận đơn." | Thu nhập dự kiến sau phí |
| 4 | 4:00–6:00 | Quý, Thuận | A | Thêm một ebook vào giỏ, vào Thanh toán: COD bị khóa. Chọn **VNPay**, trả bằng thẻ test. Vào Tủ ebook: **Đọc**, rồi **Tải PDF** | "Có ebook thì không trả tiền mặt được. Trả xong là đọc được ngay. Đọc không giới hạn, tải tối đa 5 lần." | COD bị khóa, đơn ebook Đã giao ngay, bộ đếm lượt tải |
| 5 | 6:00–8:00 | Hiệp, Quý | C | Duyệt sách → mở sách chờ duyệt có ebook → xem PDF và giấy tờ → **Duyệt**. Mở sách khác → **Từ chối**, ghi lý do. Duyệt seller → mở hồ sơ "Shop Chờ Duyệt Test" | "Sách và shop đều phải qua Admin. Ebook thiếu tệp hoặc giấy tờ thì không duyệt được. Người bán nhận lý do qua thông báo và email." | Sách hiện ngay sau khi duyệt |
| 6 | 8:00–10:00 | Thuận | C, B, C | C: Chạy job → hoàn tất đơn. B: Tài chính & Ví → thấy tiền về → rút 50.000. C: Chi trả seller → **Duyệt & Đánh dấu Đã chi trả** | "Hết hạn đổi trả thì tiền mới vào ví. Công thức: tiền hàng trừ hoa hồng trừ phí thanh toán. Rút quá số dư bị chặn." | Sao kê từng đơn, số dư giảm đúng |
| 7 | 10:00–11:00 | Thuận, Thắng | A, B, C | Dùng đơn ebook ở bước 4: A gửi khiếu nại tệp lỗi kèm ảnh. B **từ chối**, ghi lý do. C: Tranh chấp → xử người mua đúng. A mở lại Tủ ebook: sách đã biến mất | "Người bán từ chối thì Admin quyết định. Hoàn tiền xong, quyền đọc bị thu hồi." | Trạng thái Đã hoàn tiền |
| 8 | 11:00–12:00 | Thắng, Hiệp | C, slide | Dashboard: GMV, số đơn, doanh thu sàn, số seller. Slide kiến trúc và kết quả kiểm thử | "Dữ liệu demo có hơn 300 sách. Nhóm có hơn 1.000 kiểm tra tự động và 70 ca chạy trên giao diện thật." | |

**Lưu ý thời gian:** đơn ở bước 3 cần 5 phút sau khi giao mới hoàn tất được. Nếu tới bước 6 mà chưa đủ, làm bước 7 trước.

## Nếu có sự cố

| Sự cố | Làm ngay |
|---|---|
| Mất mạng, VNPay không mở | Chuyển sang trang thanh toán giả lập, xem [mục 7](../demo-tren-may.md#7-khi-có-trục-trặc-lúc-demo). Nói rõ đây là trang giả lập |
| Email chưa tới | Mở chuông thông báo trên web, nói email gửi nền |
| Nhập sai làm hỏng một bước | Bỏ qua, chuyển bước sau. Các bước 5 và 8 không phụ thuộc bước khác |
| App dừng | Chạy lại lệnh, dữ liệu còn nguyên. Quá 1 phút thì chuyển máy dự phòng |
| Cả hai máy hỏng | Phát clip dự phòng `demo-bookhaven-nhom-2.mp4` (quay bằng `tests/e2e/quay_demo.py`, để trong thư mục nộp bài) |

## Câu hỏi có thể gặp

| Câu hỏi | Trả lời ngắn |
|---|---|
| Hai người mua cuốn cuối cùng cùng lúc thì sao? | Trừ kho bằng câu lệnh có điều kiện trong transaction. Người sau bị báo hết hàng, giỏ giữ nguyên |
| VNPay gọi lại 2 lần thì có cộng tiền 2 lần không? | Không. Kiểm tra chữ ký, mỗi giao dịch chỉ xử lý một lần, lần sau trả "đã xử lý" |
| Đổi mức phí thì đơn cũ có đổi không? | Không. Mức phí được chụp lại vào đơn lúc đặt |
| Vì sao không triển khai lên mạng? | Đồ án demo trên máy cá nhân, requirement mục 8 cho phép |
| Ebook có chống sao chép không? | Không dùng DRM. Chỉ kiểm tra quyền mỗi lần mở và giới hạn 5 lượt tải |
| Tìm không dấu làm thế nào? | Lưu thêm cột tên đã bỏ dấu, tìm trên cột đó. Đo được 13–26 ms với hơn 1.000 sách |

## Biên bản tập demo

Nhóm điền sau mỗi lần tập trên máy demo.

| Lần | Ngày | Máy | Người tham gia | Thời lượng | Vấn đề cần sửa |
|---|---|---|---|---|---|
| 1 | | | | | |
| 2 | | | | | |

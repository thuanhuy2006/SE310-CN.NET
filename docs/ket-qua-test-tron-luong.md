# Kết quả test trọn luồng (P5-08)

Ngày 22/12/2026. Bản test: `develop` commit `123508b` cộng bản sửa lỗi PR #32.

| Lượt chạy | Trọn luồng (E2E) | Chức năng (FN) | Rà soát (RS) |
|---|---|---|---|
| SQL Server 2022 LocalDB, database `BookHavenDemo` 303 sách, 10 shop đã duyệt | 24/24 đạt | 25/25 đạt | 21/21 đạt |
| SQLite | 24/24 đạt | 25/25 đạt | 21/21 đạt |

Test chạy trên máy phát triển, chưa chạy trên máy demo chính của Phần 4. Lần chạy đầu trên `develop` chưa sửa có 1 ca không đạt (E2E-22, BR-13) và lộ thêm các lỗi khác, xem [lỗi tìm thấy](loi-tim-thay.md).

**Cách test:** Playwright điều khiển Chrome trên app thật và database riêng, xem [tests/e2e](../tests/e2e/README.md). Trong ảnh toàn là dữ liệu giả.

**Phần mô phỏng:**

- Thanh toán online dùng trang giả lập có chữ ký như VNPay. VNPay sandbox thật và Gmail thật thử theo [demo-tren-may.md](demo-tren-may.md), ảnh do người giữ máy demo bổ sung.
- Email nhận bằng máy chủ SMTP giả trên máy.
- Mốc 15 phút, 48 giờ và 7 ngày được rút ngắn bằng cấu hình `Ordering`, rồi chạy job ở trang Admin. Riêng mốc 30 ngày của đánh giá: test sửa ngày giao trong database.

## Luồng chính

### 1. Đăng ký, mở shop, Admin duyệt seller

| Mã | Yêu cầu | Việc test | Mong đợi | Kết quả thật | SQL Server | SQLite | Ảnh |
|---|---|---|---|---|---|---|---|
| E2E-01 | BUY-01 | Đăng ký tài khoản người mua và người bán | Đăng ký xong vào web ngay; chưa đồng ý điều khoản thì bị chặn | Như mong đợi | Đạt | Đạt | [1](bao-cao/anh/01-dang-ky.jpg) |
| E2E-02 | SEL-01 | Nộp hồ sơ shop | Hồ sơ ở trạng thái Chờ duyệt, chưa vào được Seller Center | Như mong đợi | Đạt | Đạt | [1](bao-cao/anh/02-ho-so-shop.jpg) |
| E2E-03 | ADM-01 | Admin yêu cầu bổ sung, seller nộp lại, Admin duyệt | Seller thấy ghi chú, nộp lại được; duyệt xong vào được Seller Center | Như mong đợi | Đạt | Đạt | [1](bao-cao/anh/03-admin-duyet-seller.jpg) [2](bao-cao/anh/03-seller-center.jpg) |

### 2. Đăng sách giấy và ebook, Admin duyệt sách

| Mã | Yêu cầu | Việc test | Mong đợi | Kết quả thật | SQL Server | SQLite | Ảnh |
|---|---|---|---|---|---|---|---|
| E2E-04 | SEL-02 | Seller đăng sách giấy | Sách ở trạng thái Chờ duyệt, người mua chưa thấy | Như mong đợi | Đạt | Đạt | [1](bao-cao/anh/04-dang-sach.jpg) |
| E2E-05 | SEL-11 | Seller đăng ebook, tải PDF và giấy tờ | Tệp giả PDF bị từ chối; tệp đúng được lưu, sách chờ duyệt | Tệp giả: "Nội dung tệp không phải PDF hợp lệ (thiếu chữ ký %PDF-).". Tệp thật đã lưu. | Đạt | Đạt | [1](bao-cao/anh/05-tai-tep-ebook.jpg) |
| E2E-06 | ADM-02 | Admin từ chối, seller sửa, Admin duyệt cả 2 sách | Seller thấy lý do; duyệt xong sách hiện ngay khi tìm không dấu | Như mong đợi | Đạt | Đạt | [1](bao-cao/anh/06-seller-thay-ly-do.jpg) [2](bao-cao/anh/06-admin-duyet-ebook.jpg) [3](bao-cao/anh/06-chi-tiet-sach.jpg) |

### 3. Mua hàng 2 shop (COD) và mua ebook (thanh toán online)

| Mã | Yêu cầu | Việc test | Mong đợi | Kết quả thật | SQL Server | SQLite | Ảnh |
|---|---|---|---|---|---|---|---|
| E2E-07 | BUY-07, BUY-08, BUY-13 | Đặt hàng COD từ 2 shop | 1 đơn tổng, 2 đơn con Chờ xác nhận, phí ship từng shop, có email xác nhận | 2 đơn con BH261222965315-1, BH261222965315-2; email "[BookHaven] Xác nhận đơn hàng BH261222965315" | Đạt | Đạt | [1](bao-cao/anh/07-gio-hang-2-shop.jpg) [2](bao-cao/anh/07-thanh-toan.jpg) [3](bao-cao/anh/07-dat-hang-xong.jpg) [4](bao-cao/anh/07-email-xac-nhan.jpg) |
| E2E-08 | BR-16 | Giỏ có ebook, chọn COD | COD bị khóa, chỉ cho thanh toán online | Như mong đợi | Đạt | Đạt | [1](bao-cao/anh/08-cod-bi-khoa-voi-ebook.jpg) |
| E2E-09 | BUY-08 | Hủy ở trang thanh toán | Đơn Đã hủy, không có ebook trong Tủ ebook | Như mong đợi | Đạt | Đạt | [1](bao-cao/anh/09-vnpay-gia-lap.jpg) |
| E2E-10 | BUY-18, BR-16 | Mua ebook, thanh toán thành công | Đơn Đã giao ngay, ebook có trong Tủ ebook, đọc được | Như mong đợi | Đạt | Đạt | [1](bao-cao/anh/10-thanh-toan-thanh-cong.jpg) [2](bao-cao/anh/10-tu-ebook.jpg) [3](bao-cao/anh/10-doc-ebook.jpg) |
| E2E-11 | BR-18 | Tải ebook 6 lần; người khác mở link | 5 lần đầu tải được, lần 6 bị chặn nhưng vẫn đọc được; người chưa mua bị chặn | Như mong đợi | Đạt | Đạt | [1](bao-cao/anh/11-het-luot-tai.jpg) |
| E2E-12 | BR-05 | Mua quá tồn kho | Bị chặn, báo số còn lại | Chỉ còn 2 cuốn trong kho. | Đạt | Đạt | [1](bao-cao/anh/12-qua-ton-kho.jpg) |

### 4. Seller xác nhận, giao hàng; người mua đánh giá

| Mã | Yêu cầu | Việc test | Mong đợi | Kết quả thật | SQL Server | SQLite | Ảnh |
|---|---|---|---|---|---|---|---|
| E2E-13 | SEL-04 | Seller xác nhận đơn rồi cập nhật đã giao | Có mã vận đơn, đơn Đang giao rồi Đã giao; shop khác không mở được đơn | Như mong đợi | Đạt | Đạt | [1](bao-cao/anh/13-seller-xac-nhan-don.jpg) [2](bao-cao/anh/13-don-da-giao.jpg) |
| E2E-14 | BUY-12, BR-13 | Người mua đánh giá sách đã nhận | Đánh giá hiện ở trang sách, không đánh giá được lần 2 cho cùng đơn | Như mong đợi | Đạt | Đạt | [1](bao-cao/anh/14-viet-danh-gia.jpg) |

### 5. Đổi trả, Admin phân xử, hoàn tiền

| Mã | Yêu cầu | Việc test | Mong đợi | Kết quả thật | SQL Server | SQLite | Ảnh |
|---|---|---|---|---|---|---|---|
| E2E-15 | BUY-11, SEL-05, ADM-05 | Đổi trả sách giấy: seller từ chối, Admin xử người mua đúng | Đơn Đã hoàn tiền, kho được cộng lại | Như mong đợi | Đạt | Đạt | [1](bao-cao/anh/15-yeu-cau-doi-tra.jpg) [2](bao-cao/anh/15-seller-tu-choi.jpg) [3](bao-cao/anh/15-admin-phan-xu.jpg) [4](bao-cao/anh/15-da-hoan-tien.jpg) |
| E2E-16 | BR-17 | Khiếu nại ebook, seller đồng ý | Hoàn tiền, thu hồi quyền: không đọc được nữa | Như mong đợi | Đạt | Đạt | [1](bao-cao/anh/16-tu-ebook-sau-hoan-tien.jpg) |

### 6. Đơn hoàn tất, tiền vào ví, rút tiền, chi trả

| Mã | Yêu cầu | Việc test | Mong đợi | Kết quả thật | SQL Server | SQLite | Ảnh |
|---|---|---|---|---|---|---|---|
| E2E-17 | BR-08, SEL-06 | Hết hạn đổi trả, tiền vào ví | Đơn Hoàn tất; ví tăng đúng 200.000 − hoa hồng 5% − phí 2% của 230.000 | Số dư khả dụng 185.400 ₫ | Đạt | Đạt | [1](bao-cao/anh/17-chay-job.jpg) [2](bao-cao/anh/17-vi-seller.jpg) |
| E2E-18 | ADM-07 | Rút quá số dư | Bị từ chối, số dư không đổi | Số tiền yêu cầu rút (186.400 ₫) vượt quá số dư khả dụng (185.400 ₫). | Đạt | Đạt | [1](bao-cao/anh/18-rut-qua-so-du.jpg) |
| E2E-19 | SEL-06, ADM-07 | Rút 100.000, Admin chi trả | Yêu cầu Đã chi trả, số dư giảm 100.000 | Như mong đợi | Đạt | Đạt | [1](bao-cao/anh/19-admin-chi-tra.jpg) [2](bao-cao/anh/19-vi-sau-chi-tra.jpg) |

### 7. Tự động hủy, dashboard, quy tắc 30 ngày, giao diện

| Mã | Yêu cầu | Việc test | Mong đợi | Kết quả thật | SQL Server | SQLite | Ảnh |
|---|---|---|---|---|---|---|---|
| E2E-20 | BR-02, BR-03 | Quá hạn thanh toán và quá hạn xác nhận | Job hủy cả 2 đơn, kho trả lại | Như mong đợi | Đạt | Đạt | [1](bao-cao/anh/20-tu-huy-qua-han.jpg) |
| E2E-21 | ADM-04, ADM-11 | Dashboard và đơn toàn sàn | 4 chỉ số hiện đúng; số seller bằng số shop đã duyệt | GMV 2,578,000, 28 đơn, doanh thu sàn 148,050, 11 seller | Đạt | Đạt | [1](bao-cao/anh/21-don-toan-san.jpg) [2](bao-cao/anh/21-dashboard.jpg) |
| E2E-22 | BR-13 | Đánh giá sau 30 ngày kể từ khi nhận hàng | Không cho đánh giá (requirement: trong 30 ngày) | Như mong đợi | Đạt | Đạt | [1](bao-cao/anh/22-danh-gia-sau-31-ngay.jpg) |
| E2E-23 | NFR-11 | Mở các trang chính ở độ rộng 360px | Không trang nào bị tràn ngang | Như mong đợi | Đạt | Đạt | [1](bao-cao/anh/360-trang-chu.jpg) [2](bao-cao/anh/360-tim-sach.jpg) [3](bao-cao/anh/360-chi-tiet-sach.jpg) [4](bao-cao/anh/360-gio-hang.jpg) [5](bao-cao/anh/360-don-mua.jpg) [6](bao-cao/anh/360-tu-ebook.jpg) [7](bao-cao/anh/360-danh-gia.jpg) [8](bao-cao/anh/360-so-dia-chi.jpg) [9](bao-cao/anh/360-doi-tra.jpg) [10](bao-cao/anh/360-thong-bao.jpg) [11](bao-cao/anh/360-seller-tong-quan.jpg) [12](bao-cao/anh/360-seller-sach.jpg) [13](bao-cao/anh/360-seller-don.jpg) [14](bao-cao/anh/360-seller-vi.jpg) |
| E2E-24 | BUY-02, BUY-03, BUY-06, NFR-12 | Trang chủ, tìm không dấu, trang shop, trang 404 | Trang mở được, tìm "so do" ra "Số đỏ", 404 tiếng Việt | Như mong đợi | Đạt | Đạt | [1](bao-cao/anh/24-trang-chu.jpg) [2](bao-cao/anh/24-tim-sach.jpg) [3](bao-cao/anh/24-trang-shop.jpg) [4](bao-cao/anh/24-so-dia-chi.jpg) [5](bao-cao/anh/24-thong-bao.jpg) [6](bao-cao/anh/24-danh-gia.jpg) [7](bao-cao/anh/24-doi-tra.jpg) [8](bao-cao/anh/24-404.jpg) [9](bao-cao/anh/24-seller-sach.jpg) [10](bao-cao/anh/24-seller-don.jpg) [11](bao-cao/anh/24-seller-doi-tra.jpg) |

Các trường hợp bị chặn mà file phân công yêu cầu: COD với ebook (E2E-08), hết hàng (E2E-12, FN-21), tải ebook quá 5 lượt (E2E-11, FN-10), rút quá số dư (E2E-18).

## Từng chức năng và trường hợp bị chặn

| Mã | Yêu cầu | Việc test | Mong đợi | Kết quả thật | SQL Server | SQLite | Ảnh |
|---|---|---|---|---|---|---|---|
| FN-01 | BUY-01 | Đăng ký với dữ liệu sai | Báo đúng lỗi, không tạo tài khoản | Như mong đợi | Đạt | Đạt | [1](bao-cao/anh/fn-01-dang-ky-trung-email.jpg) |
| FN-02 | BUY-01, NFR-06 | Đăng nhập sai 5 lần | Báo sai chung chung, sau 5 lần bị khóa, nhập đúng vẫn bị chặn | Như mong đợi | Đạt | Đạt | [1](bao-cao/anh/fn-02-tai-khoan-tam-khoa.jpg) |
| FN-03 | BUY-01 | Đăng nhập với returnUrl trỏ ra ngoài | Không chuyển ra trang ngoài | Như mong đợi | Đạt | Đạt |  |
| FN-04 | ADM-10, NFR-06 | Mở trang không thuộc vai trò mình | Khách tới trang đăng nhập; sai vai trò tới trang không có quyền | Như mong đợi | Đạt | Đạt | [1](bao-cao/anh/fn-04-khong-co-quyen.jpg) |
| FN-05 | NFR-06 | Gửi form thiếu mã chống giả mạo | Server trả 400, dữ liệu không đổi | Như mong đợi | Đạt | Đạt |  |
| FN-06 | BUY-09, BUY-08 | Sổ địa chỉ: thêm, đổi mặc định, sửa, chọn khi thanh toán, xóa | Địa chỉ mặc định điền sẵn ở trang thanh toán, chọn địa chỉ khác thì đổi theo | Như mong đợi | Đạt | Đạt | [1](bao-cao/anh/fn-06-so-dia-chi.jpg) |
| FN-07 | BUY-07 | Bỏ chọn 1 món trong giỏ rồi thanh toán | Chỉ tính món đã chọn; món bỏ chọn còn trong giỏ | Như mong đợi | Đạt | Đạt | [1](bao-cao/anh/fn-07-bo-chon-mot-mon.jpg) |
| FN-08 | BUY-10, BR-01, BR-04 | Người mua hủy đơn Chờ xác nhận | Đơn Đã hủy, kho được cộng lại; đơn Đang giao không có nút hủy | Như mong đợi | Đạt | Đạt | [1](bao-cao/anh/fn-08-huy-don.jpg) |
| FN-09 | BUY-08 | Sách giấy và ebook cùng một shop | Tách 2 đơn con, đơn ebook không có phí vận chuyển | Như mong đợi | Đạt | Đạt | [1](bao-cao/anh/fn-09-tach-don-ebook.jpg) |
| FN-10 | BR-18 | Gửi 12 yêu cầu tải ebook cùng lúc | Chỉ 5 lần tải thành công | Như mong đợi | Đạt | Đạt |  |
| FN-11 | BUY-13, BUY-08 | Thanh toán online thất bại | Đơn Đã hủy, người mua có thông báo đơn bị hủy | Như mong đợi | Đạt | Đạt | [1](bao-cao/anh/fn-11-thong-bao-huy.jpg) |
| FN-12 | BUY-13 | Máy chủ email không chạy khi đặt hàng | Đặt hàng vẫn thành công | Như mong đợi | Đạt | Đạt |  |
| FN-13 | SEL-01 | Nộp hồ sơ shop sai | Báo đúng lỗi, không lưu hồ sơ | Như mong đợi | Đạt | Đạt | [1](bao-cao/anh/fn-13-ho-so-shop-sai.jpg) |
| FN-14 | SEL-01, ADM-01 | Từ chối hồ sơ, sửa gửi lại không chọn ảnh mới, hai Admin cùng xử lý | Lý do quá ngắn bị chặn; gửi lại giữ ảnh cũ; Admin thứ hai bị báo hồ sơ đã xử lý | Như mong đợi | Đạt | Đạt | [1](bao-cao/anh/fn-14-bi-tu-choi.jpg) |
| FN-15 | SEL-01, NFR-08 | Shop đã duyệt đổi số tài khoản nhận tiền | Lưu được; Admin nhận thông báo chỉ có 4 số cuối | Như mong đợi | Đạt | Đạt | [1](bao-cao/anh/fn-15-admin-thong-bao.jpg) |
| FN-16 | ADM-03 | Thêm, sửa, xóa thể loại | Thêm và sửa được; thể loại đang có sách không xóa được | Như mong đợi | Đạt | Đạt | [1](bao-cao/anh/fn-16-khong-xoa-duoc-the-loai.jpg) |
| FN-17 | ADM-06, BR-10 | Cấu hình phí 6,5% / 2,5% / thể loại 7,25% | Lưu đúng số lẻ, đơn cũ giữ mức cũ; 60% bị từ chối | Như mong đợi | Đạt | Đạt | [1](bao-cao/anh/fn-17-cau-hinh-phi.jpg) |
| FN-18 | ADM-04 | Lọc đơn toàn sàn theo trạng thái và COD | Chỉ ra đơn khớp | Như mong đợi | Đạt | Đạt | [1](bao-cao/anh/fn-18-loc-don-toan-san.jpg) |
| FN-19 | ADM-09, BUY-02 | Sách nổi bật và trang chính sách | Bỏ/đặt nổi bật đổi trang chủ; thẻ HTML hiện dạng chữ, không chạy | Như mong đợi | Đạt | Đạt | [1](bao-cao/anh/fn-19-sach-noi-bat.jpg) [2](bao-cao/anh/fn-19-trang-chinh-sach.jpg) |
| FN-20 | BUY-06 | Trang shop | Hiện tên shop và sách của shop; shop không tồn tại trả 404 | Như mong đợi | Đạt | Đạt |  |
| FN-21 | BUY-05 | Trang sản phẩm | Sai tên trong địa chỉ thì chuyển 301 về đúng; đủ thông tin; phiên bản hết hàng bị khóa | Như mong đợi | Đạt | Đạt | [1](bao-cao/anh/fn-21-het-hang.jpg) |
| FN-22 | SEL-02 | Đổi định dạng phiên bản đã có đơn; xóa phiên bản cuối của sách đang bán | Bị từ chối, báo đúng lý do | SKU đã phát sinh đơn hàng nên không thể đổi định dạng (Sách giấy ↔ Ebook). Không thể xóa phiên bản cuối cùng khi sách đang đăng bán. Hãy ẩn sách hoặc thêm phiên bản khác trước. | Đạt | Đạt | [1](bao-cao/anh/fn-22-khong-doi-dinh-dang.jpg) |
| FN-23 | ADM-02, BUY-13 | Admin duyệt sách chờ duyệt | Seller nhận thông báo web và email kết quả | Như mong đợi | Đạt | Đạt | [1](bao-cao/anh/fn-23-sach-cho-duyet.jpg) [2](bao-cao/anh/fn-23-seller-nhan-thong-bao.jpg) |
| FN-24 | BUY-04 | Lọc theo thể loại, định dạng, khoảng giá và sắp xếp | Kết quả đúng điều kiện, giá tăng dần | 12 sách ở trang đầu. giá từ 30.000 tới 49.000 ₫ | Đạt | Đạt | [1](bao-cao/anh/fn-24-loc-sap-xep.jpg) |
| FN-25 | ADM-07, SEL-06 | Admin từ chối yêu cầu rút tiền | Thiếu lý do thì bị chặn; có lý do thì Từ chối, số dư không đổi, không ghi sổ | Như mong đợi | Đạt | Đạt | [1](bao-cao/anh/fn-25-bi-tu-choi-rut-tien.jpg) |

## Rà soát như người dùng thật

Thao tác ít gặp, dữ liệu xấu, hai cửa sổ cùng lúc, và bấm mọi liên kết theo từng vai trò.

| Mã | Yêu cầu | Việc test | Mong đợi | Kết quả thật | SQL Server | SQLite | Ảnh |
|---|---|---|---|---|---|---|---|
| RS-01 | BUY-01 | Sửa hồ sơ và đổi mật khẩu | Lưu tên, số điện thoại; sai mật khẩu cũ bị chặn; đổi xong đăng nhập bằng mật khẩu mới | Như mong đợi | Đạt | Đạt | [1](bao-cao/anh/rs-01-ho-so.jpg) [2](bao-cao/anh/rs-01-doi-mat-khau.jpg) |
| RS-02 | NFR-06, NFR-12 | Mở các trang có sẵn của thư viện đăng nhập mà nhóm không dùng | Trả 404, không hiện trang tiếng Anh, không xóa được tài khoản | Như mong đợi | Đạt | Đạt | [1](bao-cao/anh/rs-02-khong-tim-thay.jpg) |
| RS-03 | NFR-06 | Gõ tham số lạ trên thanh địa chỉ | Không trang nào lỗi 500 | 30 địa chỉ, không lỗi 500 | Đạt | Đạt |  |
| RS-04 | BUY-07, BR-05 | Thêm số lượng cực lớn, bằng 0, số âm, chữ | Bị chặn, giỏ không đổi, tiếng Việt | Như mong đợi | Đạt | Đạt |  |
| RS-05 | BUY-08, BR-05 | Hai cửa sổ cùng bấm Đặt hàng cho một giỏ | Chỉ tạo một đơn tổng, kho trừ một lần | Như mong đợi | Đạt | Đạt | [1](bao-cao/anh/rs-05-cua-so-thu-hai.jpg) |
| RS-06 | BR-02, BR-07, SEL-06 | Người mua hủy đơn đã trả tiền online | Đơn Chờ hoàn tiền rồi Đã hoàn tiền sau khi chạy ghi nhận hoàn tiền; kho cộng lại; ví người bán không đổi | Như mong đợi | Đạt | Đạt | [1](bao-cao/anh/rs-06-cho-hoan-tien.jpg) [2](bao-cao/anh/rs-06-job-hoan-tien.jpg) [3](bao-cao/anh/rs-06-da-hoan-tien.jpg) |
| RS-07 | BUY-11, ADM-05 | Đơn đang đổi trả mở ở trang Đơn hàng toàn sàn | Không đổi trạng thái được ở đây, có liên kết sang Tranh chấp; chưa quá hạn thì chờ người bán | Như mong đợi | Đạt | Đạt | [1](bao-cao/anh/rs-07-don-dang-doi-tra.jpg) [2](bao-cao/anh/rs-07-nguoi-ban-im-lang.jpg) |
| RS-08 | BR-03, BUY-08 | Trả tiền sau khi đơn đã tự hủy vì quá hạn | Báo rõ sẽ hoàn tiền; đơn vẫn hủy; tải lại trang không ghi nhận 2 lần | Như mong đợi | Đạt | Đạt | [1](bao-cao/anh/rs-08-tra-tien-tre.jpg) |
| RS-09 | SEL-11, BR-17, ADM-02 | Người bán thay PDF khi đã có người mua | Người mua đọc bản đã duyệt tới khi Admin duyệt bản mới; khách mới không mua được trong lúc chờ | Như mong đợi | Đạt | Đạt | [1](bao-cao/anh/rs-09-thay-pdf.jpg) [2](bao-cao/anh/rs-09-admin-xem-ban-moi.jpg) |
| RS-10 | BUY-18 | Mua lại ebook đã có | Bị chặn, báo đã có trong Tủ sách | Bạn đã có ebook này trong Tủ sách, không cần mua lại. | Đạt | Đạt | [1](bao-cao/anh/rs-10-mua-lai-ebook.jpg) |
| RS-11 | SEL-02, BR-05 | Người bán lưu tồn kho cũ khi vừa có đơn mới; hai cửa sổ cùng sửa | Không ghi đè số cuốn vừa bán, báo tải lại | Tồn kho vừa thay đổi vì có đơn đặt hoặc hủy, hiện còn 16. Kiểm tra lại rồi nhập số mới. | Đạt | Đạt | [1](bao-cao/anh/rs-11-ton-kho-da-doi.jpg) |
| RS-12 | SEL-02 | Ảnh bìa 3 MB và ảnh 30 MB | Trình duyệt báo ngay; gửi thẳng lên server cũng bị từ chối, không lỗi 500 | Như mong đợi | Đạt | Đạt | [1](bao-cao/anh/rs-12-anh-qua-co.jpg) |
| RS-13 | ADM-09 | Tạo trang chính sách trùng đường dẫn | Bị chặn, trang cũ giữ nguyên nội dung | Như mong đợi | Đạt | Đạt | [1](bao-cao/anh/rs-13-trung-duong-dan.jpg) |
| RS-14 | ADM-02 | Người bán sửa sách khi Admin đang xem để duyệt | Admin bị báo nội dung đã đổi, sách chưa được duyệt | Người bán vừa sửa sách này sau khi bạn mở trang. Xem lại nội dung mới rồi duyệt. | Đạt | Đạt | [1](bao-cao/anh/rs-14-noi-dung-da-doi.jpg) |
| RS-15 | SEL-04, ADM-04 | Bấm Quay lại rồi xác nhận đơn lần hai | Chỉ có một mã vận đơn, báo trạng thái đã đổi | Như mong đợi | Đạt | Đạt | [1](bao-cao/anh/rs-15-xac-nhan-lan-hai.jpg) |
| RS-16 | NFR-06 | Đăng xuất rồi bấm Quay lại, gửi form cũ | Phải đăng nhập lại, dữ liệu không đổi | Như mong đợi | Đạt | Đạt | [1](bao-cao/anh/rs-16-form-cu.jpg) |
| RS-17 | NFR-11, NFR-12 | Bấm mọi liên kết với vai khách | Không trang lỗi, không ảnh hỏng, không lỗi console, không chữ tiếng Anh, không tràn ngang ở 360px | 31 trang, không có lỗi | Đạt | Đạt |  |
| RS-18 | NFR-11, NFR-12 | Bấm mọi liên kết với vai người mua | Không trang lỗi, không ảnh hỏng, không lỗi console, không chữ tiếng Anh, không tràn ngang ở 360px | 45 trang, không có lỗi | Đạt | Đạt |  |
| RS-19 | NFR-11, NFR-12 | Bấm mọi liên kết với vai người bán | Không trang lỗi, không ảnh hỏng, không lỗi console, không chữ tiếng Anh, không tràn ngang ở 360px | 58 trang, không có lỗi | Đạt | Đạt |  |
| RS-20 | NFR-11, NFR-12 | Bấm mọi liên kết với vai quản trị | Không trang lỗi, không ảnh hỏng, không lỗi console, không chữ tiếng Anh, không tràn ngang ở 360px | 76 trang, không có lỗi | Đạt | Đạt |  |
| RS-21 | NFR-06 | Đọc nhật ký của app sau khi chạy hết các ca | Không có lỗi chưa xử lý | Như mong đợi | Đạt | Đạt |  |

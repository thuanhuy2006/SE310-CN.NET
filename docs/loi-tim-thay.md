# Lỗi tìm thấy khi test trọn luồng (P5-08)

Ngày test: 22/12/2026, trên `develop` commit `86e29c5`. Các lỗi dưới đây đã sửa ở PR #30. Người phụ trách phần tương ứng xem lại khi review.

Mức: **Cao** = chặn hoặc làm sai một chức năng Must · **Vừa** = sai quy tắc nghiệp vụ hoặc lộ thông tin · **Thấp** = sai câu chữ, hiển thị.

| # | Mức | Mã | Bước làm | Mong đợi | Thực tế | Cách sửa | Phần phụ trách | Kiểm tra lại |
|---|---|---|---|---|---|---|---|---|
| 1 | Cao | SEL-06 | Seller có 185.400 ₫, nhập rút 100.000 rồi bấm Gửi yêu cầu | Tạo yêu cầu | Trình duyệt chặn: "Hai giá trị hợp lệ gần nhất là 99001 và 100001". Ô nhập đặt `min=1`, `step=1000` nên không nhập được số tròn nghìn | `step=1` | Ví (Thuận) | E2E-19, FN-25 |
| 2 | Vừa | BR-13 | Đánh giá đơn đã giao 31 ngày | Không cho đánh giá | Vẫn mời và nhận đánh giá | Thêm giới hạn 30 ngày ở danh sách và lúc gửi | Đánh giá (Tài) | E2E-22, Storefront.Checks |
| 3 | Vừa | ADM-01 | Admin duyệt shop, bước cấp quyền gặp lỗi | Không đổi gì, duyệt lại được | Shop đã duyệt nhưng thiếu quyền Seller, không duyệt lại được (tìm thấy khi đọc code) | Gộp vào một transaction | Shop (Hiệp) | E2E-03 (luồng đúng) |
| 4 | Vừa | BUY-04 | Lọc Ebook, giá từ 90.000. Sách có bản giấy 100.000 và ebook 50.000 | Không ra | Vẫn ra, vì định dạng và giá xét trên 2 phiên bản khác nhau | Một phiên bản phải thỏa mọi điều kiện. Sắp xếp và giá trên thẻ cũng theo phiên bản đang lọc | Tìm kiếm (Tài) | FN-24, Storefront.Checks |
| 5 | Vừa | BUY-10, BUY-11, NFR-08 | Người mua mở Đơn mua, Đổi trả | Thấy tên shop | Thấy email đăng nhập của người bán | Dùng tên shop. Giỏ hàng cũng không còn rơi về email khi shop chưa duyệt | Đơn hàng (Quý), Đổi trả (Thuận) | E2E-07 |
| 6 | Vừa | ADM-11 | Xem số seller ở dashboard | Số shop đã duyệt (requirement mục 12) | Đếm tài khoản có role Seller | Đếm shop đã duyệt | Dashboard (Tài) | E2E-21, Storefront.Checks |
| 7 | Thấp | BUY-13 | Mua đơn chỉ có ebook | Báo ebook đã sẵn sàng | Báo "Người bán sẽ xác nhận trong 48 giờ" cho cả hai bên | Câu riêng cho ebook. Đơn đã hủy thì không báo đặt hàng thành công | Thông báo (Hiệp) | Accounts.Checks |
| 8 | Thấp | ADM-02 | Seller thay tệp ebook của sách đã duyệt | Admin biết lý do duyệt lại | Admin thấy "sửa lại sau khi bị từ chối" | Ghi "có tệp ebook mới" | Duyệt sách (Quý) | Đọc code |
| 9 | Thấp | BUY-12 | Mở trang viết đánh giá | Chọn được sao | Hiện nút radio trần và sao không đổi màu, vì CSS nằm ở file mà layout mới không nạp | Chuyển CSS sang `storefront.css`, thêm viền khi dùng bàn phím | Đánh giá (Tài) | E2E-14 |
| 10 | Thấp | BUY-01 | Mở trang Tài khoản | Chỉ có chức năng trong phạm vi | Có menu "Xác thực hai bước", ngoài phạm vi | Bỏ khỏi menu | Tài khoản (Hiệp) | Xem giao diện |

## Hạn chế còn lại, chưa sửa

| Mã | Hạn chế | Vì sao chưa sửa |
|---|---|---|
| SEL-11 | Seller thay PDF thì người đã mua nhận ngay tệp mới, dù sách đang chờ duyệt lại | Muốn giữ tệp cũ tới khi duyệt xong thì cần thêm cột và migration. Nhóm quyết định |
| SEL-02 | Bìa mềm, bìa cứng chỉ là tên phiên bản, không có trường riêng; phiên bản không có giá gốc | Đủ cho MVP, đổi thì ảnh hưởng nhiều phần |
| NFR-02 | Tìm không dấu dùng cột chuẩn hóa thay cho collation như requirement ghi | Cách này chạy giống nhau trên SQLite và SQL Server, kết quả đạt yêu cầu |
| SEL-01 | Form mở shop hiện bản tóm tắt điều khoản, chưa có link tới bản đầy đủ | Không ảnh hưởng luồng chính |
| BUY-01 | Một số trang quản lý tài khoản có sẵn của ASP.NET Identity còn tiếng Anh | Không nằm trong luồng demo |

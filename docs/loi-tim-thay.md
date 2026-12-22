# Lỗi tìm thấy khi test trọn luồng (P5-08)

Ngày test: 22/12/2026. Lỗi 1–10 tìm thấy ở lần test đầu trên commit `86e29c5`, đã sửa ở PR #30. Lỗi 11–35 tìm thấy khi đọc lại toàn bộ code và chạy bộ rà soát `ra_soat.py`, đã sửa ở PR #32. Người phụ trách phần tương ứng xem lại giúp.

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
| 11 | Vừa | BR-03, BUY-08 | Trả tiền VNPay sau khi đơn đã tự hủy vì quá hạn | Ghi nhận tiền và hoàn lại | Tiền không được ghi nhận, người mua chỉ thấy "thanh toán không thành công" | Ghi nhận giao dịch, đánh dấu chờ hoàn tiền, báo rõ cho người mua | Đơn hàng (Quý) | RS-08, Orders.Checks |
| 12 | Vừa | BUY-08, NFR-09 | VNPay gọi máy chủ và trình duyệt quay về cùng lúc | Xử lý một lần, cả hai báo đúng | Một trong hai bên gặp lỗi xung đột dữ liệu | Thử lại rồi đọc trạng thái mới | Đơn hàng (Quý) | Orders.Checks |
| 13 | Vừa | BR-07, NFR-09 | Hủy đơn đã trả tiền online | Đơn sang Đã hoàn tiền | Đứng mãi ở "Chờ hoàn tiền" | Thêm tác vụ ghi nhận hoàn tiền | Xử lý đơn (Thuận) | RS-06, Finance.Checks |
| 14 | Vừa | BR-08, SEL-06 | Đơn hoàn tất nhưng bước cộng tiền vào ví gặp lỗi | Lần chạy sau cộng bù | Không cộng nữa | Tác vụ nền quét đơn hoàn tất chưa có dòng ghi có | Ví (Thuận) | Finance.Checks |
| 15 | Vừa | ADM-04, ADM-05 | Admin mở đơn Trả hàng ở trang Đơn hàng toàn sàn | Phân xử ở trang Tranh chấp | Hoàn tất hoặc hoàn tiền thẳng được, yêu cầu đổi trả vẫn mở | Bỏ thao tác tại đây, thêm liên kết sang Tranh chấp | Đơn hàng (Quý) | RS-07 |
| 16 | Vừa | ADM-05 | Người bán không trả lời yêu cầu đổi trả | Có người xử lý tiếp | Đơn treo mãi, Admin không phân xử được | Quá 48 giờ (cấu hình được) thì Admin phân xử | Đổi trả (Thuận) | RS-07, Finance.Checks |
| 17 | Thấp | ADM-04 | Admin cập nhật đơn đã giao | Vận đơn cũng Đã giao | Vận đơn vẫn Đang giao | Cập nhật cả vận đơn | Đơn hàng (Quý) | Orders.Checks |
| 18 | Vừa | BR-10 | Shop đặt hoa hồng và phí cao, đơn giá trị nhỏ, phí ship lớn | Thu nhập không âm | Thu nhập âm, ví bị trừ | Phí thanh toán không vượt phần còn lại | Phí (Quý) | Orders.Checks |
| 19 | Vừa | BUY-18 | Mua lại ebook đang có trong tủ | Báo đã có | Vẫn thu tiền lần nữa | Chặn ở giỏ và lúc đặt hàng, trừ khi đã hết lượt tải | Đơn hàng (Quý) | RS-10, Orders.Checks |
| 20 | Vừa | SEL-02, BR-05 | Người bán lưu tồn kho trên trang mở từ trước, trong lúc đó có đơn mới | Không ghi đè số vừa bán | Kho trở lại số cũ, có thể bán quá số sách thật | So số lúc mở trang với số hiện tại, khác thì báo tải lại | Sách (Hiệp) | RS-11, BookHaven.Checks |
| 21 | Vừa | ADM-02 | Người bán sửa sách khi Admin đang mở trang duyệt | Admin xem lại bản mới | Duyệt luôn nội dung chưa xem | Kiểm tra dấu nội dung khi bấm Duyệt | Duyệt sách (Quý) | RS-14, BookHaven.Checks |
| 22 | Vừa | SEL-11, BR-17 | Người bán thay PDF của sách đã bán | Người mua đọc bản đã duyệt | Người mua nhận ngay tệp chưa duyệt | Giữ bản đã duyệt tới khi Admin duyệt bản mới (migration `AddEbookApprovedVersion`) | Ebook (Tài) | RS-09, BookHaven.Checks |
| 23 | Vừa | SEL-02 | Đổi phiên bản Ebook sang Sách giấy | Hỏi lại, tồn kho bằng 0 | Xóa PDF không hỏi, tồn kho không rõ | Hỏi xác nhận, đặt tồn kho 0 | Sách (Hiệp) | BookHaven.Checks |
| 24 | Vừa | NFR-06 | Gõ số trang rất lớn trên thanh địa chỉ | Trang trống | Lỗi 500 trên SQL Server | Giới hạn số trang | Nhiều phần | RS-03, xUnit |
| 25 | Vừa | BUY-01, NFR-06 | Mở trang xóa tài khoản có sẵn của thư viện | Không có trang này | Trang tiếng Anh, bấm xóa thì lỗi 500 nếu đã có đơn | Chỉ mở các trang nhóm dùng, còn lại 404 | Tài khoản (Hiệp) | RS-02, xUnit |
| 26 | Vừa | BUY-01 | Sửa họ tên, đổi mật khẩu | Làm được, bằng tiếng Việt | Không sửa được họ tên, trang đổi mật khẩu tiếng Anh | Viết lại hai trang | Tài khoản (Hiệp) | RS-01 |
| 27 | Thấp | BUY-01 | Đăng nhập với `returnUrl` trỏ ra ngoài | Về trang chủ | Không chuyển ra ngoài nhưng hiện trang lỗi | Về trang chủ | Tài khoản (Hiệp) | FN-03 |
| 28 | Vừa | ADM-09 | Tạo trang chính sách trùng đường dẫn | Báo trùng | Ghi đè trang cũ | Chặn khi tạo mới | Nội dung (Tài) | RS-13, Storefront.Checks |
| 29 | Thấp | NFR-08 | Người bán xem đánh giá | Tên người mua được che | Hiện đủ họ tên | Che như ở trang sách | Đánh giá (Tài) | Đọc code |
| 30 | Thấp | BUY-05 | Mở sách có ebook chưa tải tệp | Không chọn được | Chọn được, bấm thêm giỏ mới báo lỗi | Khóa và ghi "chưa mở bán" | Trang sách (Tài) | Storefront.Checks |
| 31 | Thấp | SEL-02 | Chọn ảnh bìa lớn | Báo quá 2 MB | Chờ tải lên xong mới báo, ảnh rất lớn thì hiện trang lỗi | Báo ngay trên trình duyệt | Sách (Hiệp) | RS-12 |
| 32 | Thấp | BUY-07 | Gửi số lượng là chữ hoặc số quá lớn | Báo lỗi, giỏ không đổi | Thêm 1 cuốn vào giỏ; số cực lớn làm tràn số | Báo "Số lượng không hợp lệ" | Giỏ hàng (Quý) | RS-04, Orders.Checks |
| 33 | Thấp | BUY-12, ADM-09 | Xem giờ ở trang đánh giá và trang chính sách | Giờ Việt Nam | Giờ UTC, lệch 7 tiếng | Đổi sang giờ Việt Nam | Nội dung (Tài) | Đọc code |
| 34 | Thấp | BR-02, BR-06 | Đổi các mốc thời gian trong cấu hình | Câu chữ đổi theo | Trang thanh toán, đổi trả, thông báo vẫn ghi số cũ | Lấy từ cấu hình `Ordering` | Nhiều phần | Accounts.Checks, đọc code |
| 35 | Thấp | NFR-11 | Mở trang Sửa sách, Sách nổi bật ở 360px | Không tràn ngang | Tràn 3–64px | Giữ nhãn ẩn trong vùng cuộn của bảng | Giao diện chung | RS-19, RS-20 |

## Hạn chế còn lại, chưa sửa

| Mã | Hạn chế | Vì sao chưa sửa |
|---|---|---|
| SEL-02 | Bìa mềm, bìa cứng chỉ là tên phiên bản, không có trường riêng; phiên bản không có giá gốc | Đủ cho MVP, đổi thì ảnh hưởng nhiều phần |
| NFR-02 | Tìm không dấu dùng cột chuẩn hóa thay cho collation như requirement ghi | Cách này chạy giống nhau trên SQLite và SQL Server, kết quả đạt yêu cầu |
| BUY-01 | Chưa có chức năng quên mật khẩu | Requirement không yêu cầu. Quản trị viên không đặt lại mật khẩu thay được |
| SEL-01 | Form mở shop hiện bản tóm tắt điều khoản, chưa có link tới bản đầy đủ | Không ảnh hưởng luồng chính |

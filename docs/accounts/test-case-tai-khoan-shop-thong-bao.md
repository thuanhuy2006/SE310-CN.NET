# Test case — Tài khoản, sổ địa chỉ, hồ sơ shop, duyệt seller & thông báo

Đặc tả: [SRS-tai-khoan-shop-thong-bao.md](SRS-tai-khoan-shop-thong-bao.md). Tài khoản mẫu: [test-accounts.md](../test-accounts.md).

Cột **Cách kiểm tra**:

- **Tự động:** có kiểm tra trong bộ console được nêu tên. Accounts = `dotnet run --project tests/BookHaven.Accounts.Checks`.
- **Trọn luồng:** thao tác trên web trong bài test trọn luồng.
- **Thủ công:** người test tự thực hiện. Ca đã có bằng chứng thì ghi nguồn.

Cột này không phải kết quả Đạt/Không đạt.

| ID | Yêu cầu | Bước | Kết quả mong đợi | Cách kiểm tra |
|---|---|---|---|---|
| TC-ACC-01 | BUY-01 | Đăng ký với dữ liệu hợp lệ | Đăng nhập ngay, có vai trò Buyer, về trang chủ | Trọn luồng |
| TC-ACC-02 | BUY-01 | Đăng ký, bỏ trống tất cả | Báo lỗi từng trường, không tạo tài khoản | Thủ công |
| TC-ACC-03 | BUY-01 | Đăng ký bằng email đã có | Báo email đã được sử dụng | Thủ công |
| TC-ACC-04 | BUY-01 | Mật khẩu 7 ký tự; thiếu chữ hoa, chữ thường, số hoặc ký tự đặc biệt | Báo đúng điều kiện còn thiếu | Thủ công |
| TC-ACC-05 | BUY-01 | Nhập lại mật khẩu không khớp | "Mật khẩu nhập lại không khớp." | Thủ công |
| TC-ACC-06 | BUY-01 | Không chọn đồng ý điều khoản | "Bạn cần đồng ý điều khoản sử dụng và chính sách bảo mật." | Thủ công |
| TC-ACC-07 | BUY-01 | Đăng nhập sai mật khẩu 1 lần | "Email hoặc mật khẩu không đúng." | Thủ công |
| TC-ACC-08 | BUY-01, NFR-06 | Đăng nhập sai 5 lần, sau đó nhập đúng | Chuyển tới trang "Tài khoản tạm khóa", nhập đúng vẫn bị chặn | Thủ công ([security-checklist](../security-checklist.md) mục 3) |
| TC-ACC-09 | BUY-01 | Đăng nhập với `returnUrl` trỏ ra trang ngoài | Không chuyển ra trang ngoài | Thủ công |
| TC-ACC-10 | ADM-10 | Khách mở `/Buyer/Orders`, `/Seller`, `/Admin` | Chuyển tới trang đăng nhập | Trọn luồng |
| TC-ACC-11 | ADM-10 | Buyer mở `/Seller` và `/Admin` | Trang "Không có quyền truy cập" | Trọn luồng |
| TC-ACC-12 | ADM-10 | Seller mở `/Admin`, `/Admin/SellerApprovals/Document/{id}` | Trang "Không có quyền truy cập" | Thủ công ([security-checklist](../security-checklist.md) mục 4) |
| TC-ACC-13 | ADM-10 | Admin mở `/Buyer/Cart` khi không có vai trò Buyer | Trang "Không có quyền truy cập" | Thủ công |
| TC-ACC-14 | BUY-09 | Thêm địa chỉ đầu tiên, có khoảng trắng thừa | Tự thành mặc định, khoảng trắng bị cắt | Tự động: Accounts |
| TC-ACC-15 | BUY-09 | Thêm địa chỉ thứ hai không chọn mặc định; thứ ba có chọn | Lần hai giữ mặc định cũ, lần ba đổi mặc định, luôn chỉ có một | Tự động: Accounts |
| TC-ACC-16 | BUY-09 | Đặt một địa chỉ khác làm mặc định | Đúng một địa chỉ mặc định, xếp đầu danh sách | Tự động: Accounts |
| TC-ACC-17 | BUY-09 | Sửa địa chỉ mặc định, bỏ chọn mặc định | Lưu nội dung mới, vẫn là mặc định | Tự động: Accounts |
| TC-ACC-18 | BUY-09 | Xóa địa chỉ mặc định; xóa địa chỉ thường; xóa hết | Địa chỉ mới nhất thay thế; mặc định giữ nguyên; sổ rỗng không lỗi | Tự động: Accounts |
| TC-ACC-19 | BUY-09, NFR-08 | Người khác đọc, sửa, đặt mặc định, xóa địa chỉ | Không thực hiện được, dữ liệu không đổi | Tự động: Accounts |
| TC-ACC-20 | BUY-09 | Thiếu người nhận, thiếu tỉnh, số điện thoại sai, đường dài 151 ký tự | Bị từ chối, không lưu | Tự động: Accounts |
| TC-ACC-21 | BUY-09 | Thêm địa chỉ thứ 11 | "Sổ địa chỉ tối đa 10 địa chỉ. Hãy xóa bớt địa chỉ cũ." | Tự động: Accounts |
| TC-ACC-22 | BUY-09, BUY-08 | Địa chỉ dài nhất đưa vào đơn hàng | Không quá 300 ký tự, hợp lệ với form thanh toán | Tự động: Accounts |
| TC-ACC-23 | BUY-09, BUY-08 | Vào thanh toán khi đã có địa chỉ mặc định, rồi chọn địa chỉ khác | Điền sẵn địa chỉ mặc định, sau đó đổi theo địa chỉ đã chọn | Trọn luồng |
| TC-ACC-24 | SEL-01 | Nộp hồ sơ shop hợp lệ kèm ảnh | "Đã gửi hồ sơ...", trạng thái Chờ duyệt, Admin có thông báo | Trọn luồng |
| TC-ACC-25 | SEL-01 | Nộp thiếu ảnh hoặc không đồng ý điều khoản | Báo đúng lỗi, không lưu hồ sơ | Thủ công |
| TC-ACC-26 | SEL-01, NFR-06 | Tải tệp `.exe`, tệp văn bản đổi đuôi `.png`, ảnh trên 5 MB | Bị từ chối với đúng thông báo | Thủ công |
| TC-ACC-27 | SEL-01 | Mã số thuế 9 số; số tài khoản có chữ | Báo lỗi đúng định dạng | Thủ công |
| TC-ACC-28 | SEL-01 | Dùng tên shop đã có | "Tên shop đã có người dùng, vui lòng chọn tên khác." | Thủ công |
| TC-ACC-29 | SEL-01 | Mở trang khi hồ sơ đang chờ duyệt | Chỉ xem, không có form gửi | Trọn luồng |
| TC-ACC-30 | SEL-01 | Bị yêu cầu bổ sung hoặc từ chối, sửa rồi gửi lại, không chọn ảnh mới | Thấy lý do, gửi lại được, giữ ảnh cũ, về Chờ duyệt | Thủ công |
| TC-ACC-31 | SEL-01, NFR-08 | Shop đã duyệt đổi số tài khoản nhận tiền | Lưu được; chủ shop nhận thông báo và email; Admin nhận thông báo chỉ có 4 số cuối | Thủ công |
| TC-ACC-32 | ADM-01 | Admin duyệt hồ sơ | Trạng thái Đã duyệt, có vai trò Seller, chủ shop nhận thông báo và email | Trọn luồng |
| TC-ACC-33 | ADM-01 | Người vừa được duyệt mở lại trang mở shop, không đăng xuất | Vào thẳng Seller Center | Trọn luồng |
| TC-ACC-34 | ADM-01 | Từ chối hoặc yêu cầu bổ sung với lý do dưới 5 ký tự | "Vui lòng ghi lý do (ít nhất 5 ký tự)." | Thủ công |
| TC-ACC-35 | ADM-01 | Hai Admin mở cùng hồ sơ, người thứ hai xử lý sau | "Hồ sơ không còn ở trạng thái chờ duyệt." | Thủ công |
| TC-ACC-36 | ADM-01, NFR-08 | Mở thẳng ảnh giấy tờ khi không phải Admin; mở `/App_Data/...` | Bị chặn; 404 | Thủ công ([security-checklist](../security-checklist.md) mục 6) |
| TC-ACC-37 | BUY-13 | Đặt đơn có hai shop | Người mua có 1 thông báo và 1 email, mỗi người bán có thông báo đơn mới | Tự động: Accounts |
| TC-ACC-38 | BUY-13 | Xem email xác nhận đơn | Có mã đơn, tổng tiền, link tới đơn, đúng người nhận | Tự động: Accounts |
| TC-ACC-39 | BUY-13 | Hệ thống báo đặt hàng 2 lần | Không tạo thông báo hay email trùng | Tự động: Accounts |
| TC-ACC-40 | BUY-13 | Đơn chuyển "Đang giao", rồi báo lại khi trạng thái không đổi | Người mua nhận đúng 1 thông báo và 1 email | Tự động: Accounts |
| TC-ACC-41 | BUY-13 | Người mua hủy; người bán hủy; người mua yêu cầu trả hàng | Người bán được báo khi người mua hủy hoặc trả hàng, không báo khi tự hủy; người mua thấy lý do | Tự động: Accounts |
| TC-ACC-42 | BUY-13 | Thông báo dành cho Admin | Chỉ tài khoản Admin nhận | Tự động: Accounts |
| TC-ACC-43 | BUY-13 | Mở một thông báo; đánh dấu tất cả đã đọc; người khác mở | Số chưa đọc giảm đúng; về 0; người khác không mở được | Tự động: Accounts |
| TC-ACC-44 | BUY-13, NFR-06 | Địa chỉ chứa thẻ `<script>`; link thông báo ra trang ngoài | Email hiện dạng chữ; link ngoài bị bỏ | Tự động: Accounts |
| TC-ACC-45 | BUY-13 | Lỗi khi tạo thông báo; tài khoản không có email | Thao tác chính vẫn chạy; vẫn có thông báo web | Tự động: Accounts |
| TC-ACC-46 | BUY-13 | Máy chủ email không chạy, đặt đơn COD | Đặt hàng thành công, lỗi gửi email chỉ ghi log | Thủ công |
| TC-ACC-47 | BUY-13 | Thanh toán VNPay thất bại | Người mua nhận thông báo đơn bị hủy | Trọn luồng |

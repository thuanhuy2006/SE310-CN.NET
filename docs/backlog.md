# Backlog — BookHaven

30 yêu cầu chức năng theo mục 6 requirement v1.1 (29 Must, 1 Should) và trạng thái tại `develop` commit `86e29c5` (18/12/2026), cộng bản sửa lỗi ở PR #30 và #32.

Bảng theo dõi trên GitHub Projects: [BookHaven Backlog](https://github.com/users/taint3110/projects/2), cùng nội dung, thêm việc còn lại của nhóm. Bảng đang để riêng tư, cần được mời mới xem được.

**Cách lập bảng:** người làm và PR lấy từ lịch sử Git (tác giả commit, merge commit). `Hip2k5` là Hiệp, `yoyozero10` là Thắng, `thuanhuy2006` là Thuận, xác định theo email tác giả commit. "Làm chính" là người viết bản đầu tiên chạy được, "bổ sung" là người thêm chức năng hoặc sửa lỗi đáng kể sau đó. Mã không có trong bảng (ví dụ BUY-14, SEL-03) đã bỏ khỏi phạm vi từ v1.1.

**Trạng thái:** *Xong* nghĩa là đã merge vào `develop`. Kết quả kiểm thử từng yêu cầu xem ở tài liệu test case tương ứng.

## 1. Website người mua

| Mã | Chức năng | Mức | Làm chính | Bổ sung | PR | Trạng thái | SRS |
|---|---|---|---|---|---|---|---|
| BUY-01 | Đăng ký / đăng nhập | Must | Hiệp | Thắng (giao diện) | #4, #10, #13 | Xong | [Tài khoản](accounts/SRS-tai-khoan-shop-thong-bao.md) |
| BUY-02 | Trang chủ | Must | Tài | Hiệp (trang chủ mới, thay banner bằng sách nổi bật) | #11, #18 | Xong | [Storefront](storefront/SRS-storefront.md) |
| BUY-03 | Tìm kiếm | Must | Tài | Hiệp (tìm theo tác giả, ISBN) | #11, #18 | Xong | [Storefront](storefront/SRS-storefront.md) |
| BUY-04 | Lọc & sắp xếp | Must | Tài | Hiệp (lọc tác giả, NXB, đánh giá; sắp xếp bán chạy) | #11, #18 | Xong | [Storefront](storefront/SRS-storefront.md) |
| BUY-05 | Trang sản phẩm | Must | Quý | Thắng (bản React đầu, đã thay), Hiệp (thông tin sách) | #19, #17, #10 | Xong | [Quản lý sách](catalog/SRS-quan-ly-kiem-duyet-sach.md) |
| BUY-06 | Trang shop | Must | Tài | Hiệp (tên shop thật) | #11, #12 | Xong | [Storefront](storefront/SRS-storefront.md) |
| BUY-07 | Giỏ hàng | Must | Quý | | #5 | Xong | [Đơn hàng](orders/SRS-don-hang.md) |
| BUY-08 | Thanh toán (checkout) | Must | Quý | Hiệp (chọn địa chỉ từ sổ) | #5, #14 | Xong | [Đơn hàng](orders/SRS-don-hang.md) |
| BUY-09 | Sổ địa chỉ | Must | Hiệp | | #14 | Xong | [Tài khoản](accounts/SRS-tai-khoan-shop-thong-bao.md) |
| BUY-10 | Quản lý đơn hàng | Must | Quý | | #5 | Xong | [Đơn hàng](orders/SRS-don-hang.md) |
| BUY-11 | Yêu cầu đổi trả | Must | Thuận | | #9 | Xong | [Đổi trả](finance/SRS-doi-tra.md) |
| BUY-12 | Đánh giá sản phẩm | Must | Tài | Quý (hiện đánh giá ở trang sách) | #11, #19, #30 | Xong | [Storefront](storefront/SRS-storefront.md) |
| BUY-13 | Thông báo | Must | Hiệp | | #15, #27 | Xong | [Tài khoản](accounts/SRS-tai-khoan-shop-thong-bao.md) |
| BUY-18 | Tủ sách ebook | Must | Thuận (PDF, quyền đọc, lượt tải) | Quý (Tủ ebook, trình đọc theo chương), Hiệp (ebook mẫu) | #23, #19, #25 | Xong | [Ebook](ebook/SRS-ebook-pdf.md) |

## 2. Seller Center

| Mã | Chức năng | Mức | Làm chính | Bổ sung | PR | Trạng thái | SRS |
|---|---|---|---|---|---|---|---|
| SEL-01 | Đăng ký & hồ sơ shop | Must | Hiệp | Thắng (sửa hồ sơ shop) | #12, commit `c7ba249` | Xong | [Tài khoản](accounts/SRS-tai-khoan-shop-thong-bao.md) |
| SEL-02 | Quản lý sách | Must | Thắng | Hiệp (tác giả, NXB, ISBN, ảnh bìa), Quý (gửi duyệt) | commit `c7ba249`, #17, #21 | Xong | [Quản lý sách](catalog/SRS-quan-ly-kiem-duyet-sach.md) |
| SEL-04 | Xử lý đơn | Must | Thuận | | #6 | Xong | [Xử lý đơn](finance/SRS-xu-ly-don.md) |
| SEL-05 | Xử lý đổi trả | Must | Thuận | | #9 | Xong | [Đổi trả](finance/SRS-doi-tra.md) |
| SEL-06 | Tài chính & ví | Must | Thuận | | #6, #7 | Xong | [Ví và chi trả](finance/SRS-vi-chi-tra.md) |
| SEL-11 | Quản lý tệp ebook | Must | Thuận | Hiệp (ebook mẫu) | #23, #25 | Xong | [Ebook](ebook/SRS-ebook-pdf.md) |

## 3. Admin / Vận hành

| Mã | Chức năng | Mức | Làm chính | Bổ sung | PR | Trạng thái | SRS |
|---|---|---|---|---|---|---|---|
| ADM-01 | Duyệt seller | Must | Hiệp | | #12, #13 | Xong | [Tài khoản](accounts/SRS-tai-khoan-shop-thong-bao.md) |
| ADM-02 | Kiểm duyệt sản phẩm | Must | Quý | Hiệp (xem tệp ebook, chặn duyệt khi thiếu tệp) | #21, #26 | Xong | [Quản lý sách](catalog/SRS-quan-ly-kiem-duyet-sach.md) |
| ADM-03 | Quản lý thể loại | Must | Thắng | | #1 | Xong | [Quản lý sách](catalog/SRS-quan-ly-kiem-duyet-sach.md) |
| ADM-04 | Quản lý đơn toàn sàn | Must | Quý | | #5 | Xong | [Đơn hàng](orders/SRS-don-hang.md) |
| ADM-05 | Xử lý tranh chấp | Must | Thuận | | #9 | Xong | [Đổi trả](finance/SRS-doi-tra.md) |
| ADM-06 | Cấu hình phí | Must | Quý | | #5 | Xong | [Đơn hàng](orders/SRS-don-hang.md) |
| ADM-07 | Chi trả cho seller | Must | Thuận | | #8 | Xong | [Ví và chi trả](finance/SRS-vi-chi-tra.md) |
| ADM-09 | Quản lý nội dung | Must | Tài | Hiệp (bỏ banner), Quý (giao diện) | #11, #18, #20 | Xong, banner đã thay bằng sách nổi bật | [Storefront](storefront/SRS-storefront.md) |
| ADM-10 | Phân quyền | Must | Hiệp | | #3 | Xong | [Tài khoản](accounts/SRS-tai-khoan-shop-thong-bao.md) |
| ADM-11 | Dashboard | **Should** | Tài | Quý (số liệu GMV, số đơn, doanh thu sàn) | #11, #5, #30 | Xong | [Storefront](storefront/SRS-storefront.md) |

## 4. Yêu cầu phi chức năng

| Mã | Nội dung | Người làm | PR | Bằng chứng |
|---|---|---|---|---|
| NFR-01 | Tốc độ trang và thao tác | Cả nhóm, Hiệp đo | #28 | [Số đo](demo-tren-may.md#9-số-đo-phi-chức-năng-p4-07-ngày-18122026) |
| NFR-02 | Tìm kiếm < 1 giây với 1.000–5.000 sách | Tài, Thắng (dữ liệu và script đo) | #11, #24, #28 | [Số đo](demo-tren-may.md#9-số-đo-phi-chức-năng-p4-07-ngày-18122026) |
| NFR-04 | Sao lưu, khôi phục `.bak` | Thắng | #24 | [Hướng dẫn database](../database/README.md) |
| NFR-05, 06, 08 | HTTPS, mật khẩu, CSRF, XSS, khóa tài khoản, dữ liệu cá nhân | Hiệp, Quý (rà soát) | #3, #4, #22 | [Rà soát bảo mật](security-checklist.md) |
| NFR-09 | Toàn vẹn tài chính, thanh toán xử lý 1 lần | Thuận, Quý | #5, #6, #7, #8 | [Ví và chi trả](finance/SRS-vi-chi-tra.md), [Đơn hàng](orders/SRS-don-hang.md) |
| NFR-11 | Responsive từ 360px | Cả nhóm, Hiệp đo | #28 | [Số đo](demo-tren-may.md#9-số-đo-phi-chức-năng-p4-07-ngày-18122026) |
| NFR-12 | Log và trang lỗi | Quý | #22 | [Rà soát bảo mật](security-checklist.md) |

## 5. Việc khác

| Việc | Người làm | PR |
|---|---|---|
| Giao diện chung (font, header, Seller Center, Quản trị) | Thắng, Hiệp, Quý | #10, #13, #16, #20 |
| SQL Server, dữ liệu mẫu | Thắng, Hiệp | #24, #25 |
| VNPay sandbox, Gmail, hướng dẫn demo trên máy | Hiệp | #27, #28 |
| Unit test xUnit | Tài | #29 |
| Test trọn luồng, sửa lỗi tìm thấy | Tài | #30, #32 |

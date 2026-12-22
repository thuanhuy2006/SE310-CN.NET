# Ma trận kiểm thử

Mỗi yêu cầu trong 30 yêu cầu → test case → cách kiểm tra → kết quả. Cập nhật 22/12/2026, bản test giống [kết quả test trọn luồng](ket-qua-test-tron-luong.md).

**Cách đọc**

- **Bộ tự động:** tên bộ trong `tests/BookHaven.*`. Lần chạy 22/12/2026: xUnit 310, Checks 144, Storefront 112, Orders 357, Finance 132, Accounts 65, tất cả đạt.
- **Giao diện:** mã ca trong [kết quả test trọn luồng](ket-qua-test-tron-luong.md), chạy trên SQL Server và SQLite.
- **Đạt:** mọi bộ và ca ghi trong dòng đều đạt. Test case chưa chạy được liệt kê ở mục 3.

## 1. Yêu cầu chức năng

| Mã | Chức năng | Mức | Test case | Bộ tự động | Giao diện | Kết quả |
|---|---|---|---|---|---|---|
| BUY-01 | Đăng ký / đăng nhập | Must | [TC-ACC-01…09](accounts/test-case-tai-khoan-shop-thong-bao.md) | — | E2E-01, FN-01, FN-02, FN-03, RS-01 | Đạt |
| BUY-02 | Trang chủ | Must | [TC-06, TC-41](storefront/test-case-tim-kiem-danh-gia.md) | Storefront | E2E-24, FN-19 | Đạt |
| BUY-03 | Tìm kiếm | Must | [TC-01, TC-02, TC-06, TC-34, TC-35](storefront/test-case-tim-kiem-danh-gia.md) | Storefront | E2E-24 | Đạt |
| BUY-04 | Lọc & sắp xếp | Must | [TC-03…06, TC-08, TC-36…39, TC-43](storefront/test-case-tim-kiem-danh-gia.md) | Storefront | FN-24 | Đạt |
| BUY-05 | Trang sản phẩm | Must | [TC-CAT-38…44](catalog/test-case-quan-ly-kiem-duyet-sach.md)<br>[TC-EB-12](ebook/test-case-ebook-pdf.md) | Storefront, Checks | E2E-06, FN-21 | Đạt |
| BUY-06 | Trang shop | Must | [TC-10, TC-11](storefront/test-case-tim-kiem-danh-gia.md) | Storefront | E2E-24, FN-20 | Đạt |
| BUY-07 | Giỏ hàng | Must | [TC-01…04](orders/test-case-dat-hang.md) | Orders | E2E-07, FN-07, RS-04 | Đạt |
| BUY-08 | Thanh toán (checkout) | Must | [TC-ACC-22, TC-ACC-23](accounts/test-case-tai-khoan-shop-thong-bao.md)<br>[TC-05, TC-06, TC-08, TC-10](orders/test-case-dat-hang.md) | Orders | E2E-07, E2E-09, FN-06, FN-09, FN-11, RS-05, RS-08 | Đạt |
| BUY-09 | Sổ địa chỉ | Must | [TC-ACC-14…23](accounts/test-case-tai-khoan-shop-thong-bao.md) | Accounts | FN-06 | Đạt |
| BUY-10 | Quản lý đơn hàng | Must | [TC-18, TC-19, TC-22](orders/test-case-dat-hang.md) | Orders, xUnit | E2E-07, E2E-13, FN-08 | Đạt |
| BUY-11 | Yêu cầu đổi trả | Must | [TC-R01…07](finance/test-case-doi-tra.md) | Finance | E2E-15, RS-07 | Đạt |
| BUY-12 | Đánh giá sản phẩm | Must | [TC-20, TC-40](storefront/test-case-tim-kiem-danh-gia.md) | Storefront | E2E-14 | Đạt |
| BUY-13 | Thông báo | Must | [TC-ACC-37…47](accounts/test-case-tai-khoan-shop-thong-bao.md)<br>[TC-CAT-36](catalog/test-case-quan-ly-kiem-duyet-sach.md) | Accounts | E2E-07, FN-11, FN-12, FN-23 | Đạt |
| BUY-18 | Tủ sách ebook | Must | [TC-EB-07, TC-EB-08, TC-EB-11, TC-EB-12, TC-EB-22, TC-EB-26…30, TC-EB-33](ebook/test-case-ebook-pdf.md) | Checks, Storefront | E2E-10, E2E-11, E2E-16, FN-10, RS-10 | Đạt |
| SEL-01 | Đăng ký & hồ sơ shop | Must | [TC-ACC-24…31](accounts/test-case-tai-khoan-shop-thong-bao.md) | — | E2E-02, FN-13, FN-14, FN-15 | Đạt |
| SEL-02 | Quản lý sách | Must | [TC-CAT-09…23](catalog/test-case-quan-ly-kiem-duyet-sach.md)<br>[TC-22…25](storefront/test-case-tim-kiem-danh-gia.md) | Checks, Storefront | E2E-04, FN-22, RS-11, RS-12 | Đạt |
| SEL-04 | Xử lý đơn | Must | [TC-ORD-01…04](finance/test-case-xu-ly-don.md)<br>[TC-20, TC-24](orders/test-case-dat-hang.md) | Finance, Orders | E2E-13, RS-15 | Đạt |
| SEL-05 | Xử lý đổi trả | Must | [TC-R08…11](finance/test-case-doi-tra.md) | Finance | E2E-15 | Đạt |
| SEL-06 | Tài chính & ví | Must | [TC-W06…09](finance/test-case-chi-tra.md) | Finance, xUnit | E2E-17, E2E-19, FN-25, RS-06 | Đạt |
| SEL-11 | Quản lý tệp ebook | Must | [TC-EB-01…05, TC-EB-13, TC-EB-16…18, TC-EB-32](ebook/test-case-ebook-pdf.md) | Checks | E2E-05, RS-09 | Đạt |
| ADM-01 | Duyệt seller | Must | [TC-ACC-32…36](accounts/test-case-tai-khoan-shop-thong-bao.md) | — | E2E-03, FN-14 | Đạt |
| ADM-02 | Kiểm duyệt sản phẩm | Must | [TC-CAT-25…36](catalog/test-case-quan-ly-kiem-duyet-sach.md)<br>[TC-EB-03, TC-EB-18…20](ebook/test-case-ebook-pdf.md) | Checks | E2E-06, FN-23, RS-09, RS-14 | Đạt |
| ADM-03 | Quản lý thể loại | Must | [TC-CAT-01…08](catalog/test-case-quan-ly-kiem-duyet-sach.md) | Checks | FN-16 | Đạt |
| ADM-04 | Quản lý đơn toàn sàn | Must | [TC-21, TC-33](orders/test-case-dat-hang.md) | Orders | E2E-21, FN-18, RS-15 | Đạt |
| ADM-05 | Xử lý tranh chấp | Must | [TC-R12…16](finance/test-case-doi-tra.md) | Finance | E2E-15, RS-07 | Đạt |
| ADM-06 | Cấu hình phí | Must | [TC-15…17](orders/test-case-dat-hang.md) | Orders, xUnit | FN-17 | Đạt |
| ADM-07 | Chi trả cho seller | Must | [TC-W08, TC-W10…14](finance/test-case-chi-tra.md) | Finance | E2E-18, E2E-19, FN-25 | Đạt |
| ADM-09 | Quản lý nội dung | Must | [TC-09, TC-26, TC-27, TC-33](storefront/test-case-tim-kiem-danh-gia.md) | Storefront | FN-19, RS-13 | Đạt |
| ADM-10 | Phân quyền | Must | [TC-ACC-10…13](accounts/test-case-tai-khoan-shop-thong-bao.md)<br>[TC-CAT-37](catalog/test-case-quan-ly-kiem-duyet-sach.md)<br>[TC-W15](finance/test-case-chi-tra.md)<br>[TC-ORD-04](finance/test-case-xu-ly-don.md)<br>[TC-34](orders/test-case-dat-hang.md) | Finance | FN-04 | Đạt |
| ADM-11 | Dashboard | **Should** | [TC-32](orders/test-case-dat-hang.md)<br>[TC-28](storefront/test-case-tim-kiem-danh-gia.md) | Storefront, Orders | E2E-21 | Đạt |

## 2. Yêu cầu phi chức năng

| Mã | Nội dung | Bằng chứng | Kết quả |
|---|---|---|---|
| NFR-01 | Trang dưới 3 giây, thao tác dưới 1 giây | [Số đo của Phần 4](demo-tren-may.md#9-số-đo-phi-chức-năng-p4-07-ngày-18122026) trên máy demo chính | Đạt |
| NFR-02 | Tìm kiếm dưới 1 giây với ít nhất 1.000 sách | Cùng số đo: 13–26 ms với 1.003 sách. [Phần 3](../database/README.md) đo 36–72 ms với 5.000 sách | Đạt |
| NFR-04 | Sao lưu và khôi phục `.bak` | [Kết quả của Phần 3](../database/README.md): 32 bảng khớp sau khôi phục | Đạt |
| NFR-05 | HTTPS, mật khẩu băm | [Rà soát bảo mật](security-checklist.md) | Đạt |
| NFR-06 | CSRF, XSS, khóa đăng nhập, kiểm tra tệp | FN-02, FN-04, FN-05, FN-13, FN-19, RS-02, RS-03, RS-16, RS-21, [rà soát bảo mật](security-checklist.md) | Đạt |
| NFR-08 | Bảo vệ dữ liệu cá nhân | FN-04 (giấy tờ shop), FN-15 (che số tài khoản), E2E-07 (không lộ email người bán) | Đạt |
| NFR-09 | Toàn vẹn tài chính, xử lý thanh toán 1 lần | TC-29, TC-30 ([đơn hàng](orders/test-case-dat-hang.md)), TC-W10…W12 ([chi trả](finance/test-case-chi-tra.md)), TC-R09, TC-R13, TC-R15 ([đổi trả](finance/test-case-doi-tra.md)) | Đạt |
| NFR-11 | Giao diện từ 360px | E2E-23, RS-17 đến RS-20: mọi trang theo 4 vai không tràn ngang trên Chrome. Phần 4 thử thêm trên Edge | Đạt |
| NFR-12 | Trang lỗi thân thiện, có log | E2E-24 (404), [rà soát bảo mật](security-checklist.md) (403, 500) | Đạt |

## 3. Test case ghi "Thủ công" hoặc "Trọn luồng" → ca đã chạy

| Test case | Ca chạy trên giao diện |
|---|---|
| TC-ACC-01, 06 | E2E-01 |
| TC-ACC-02…05 | FN-01 |
| TC-ACC-07, 08 | FN-02 |
| TC-ACC-09 | FN-03 |
| TC-ACC-10…13, 36; TC-CAT-37; TC-EB-15, 21; TC-34 (đơn hàng); TC-32 (storefront) | FN-04 và [rà soát bảo mật](security-checklist.md) |
| TC-ACC-23 | FN-06 |
| TC-ACC-24, 29 | E2E-02 |
| TC-ACC-25…28 | FN-13 |
| TC-ACC-30, 34, 35 | FN-14 |
| TC-ACC-31 | FN-15 |
| TC-ACC-32, 33 | E2E-03, FN-14 |
| TC-ACC-46 | FN-12 |
| TC-ACC-47 | FN-11 |
| TC-CAT-08 | FN-16 |
| TC-CAT-23 | FN-22 |
| TC-CAT-36 | E2E-04, FN-23 |
| TC-CAT-40, 44 | FN-21 |
| TC-CAT-43 | E2E-06, FN-21. Sách mẫu không có ISBN nên chưa kiểm được dòng ISBN |
| TC-EB-31 | FN-10 |
| TC-EB-32, 33 | RS-09, RS-10 |
| TC-04 (đơn hàng) | FN-07 |
| TC-07 (đơn hàng) | FN-09 |
| TC-16, TC-33 (đơn hàng) | FN-17, FN-18 |
| TC-W08…W10, W13, W14 | E2E-18, E2E-19, FN-25 |
| TC-W15 | FN-04, FN-05 |
| TC-ORD-10 | E2E-17, E2E-20 |
| TC-10, 11 (storefront) | FN-20 |
| TC-31, 33, 41 (storefront) | E2E-23, FN-19 |

**Chưa chạy, nhóm cần làm trên máy demo:**

- Thanh toán bằng VNPay sandbox thật và nhận email trong Gmail thật (P4-02, P4-03).
- Chạy lại luồng chính trên máy demo chính, theo [kịch bản demo](bao-cao/kich-ban-demo.md).

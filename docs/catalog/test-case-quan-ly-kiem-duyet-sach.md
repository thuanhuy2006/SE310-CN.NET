# Test case — Thể loại, quản lý sách, kiểm duyệt sách, trang sản phẩm

Đặc tả: [SRS](SRS-quan-ly-kiem-duyet-sach.md). Chạy bộ tự động:

```powershell
dotnet run --project tests/BookHaven.Checks
dotnet run --project tests/BookHaven.Storefront.Checks
```

Cột **Cách kiểm tra**: *Tự động* = đã có kiểm tra trong bộ được ghi tên · *Trọn luồng* = kiểm tra trên giao diện trong P5-08 · *Thủ công* = làm tay. Kết quả của các ca Trọn luồng và Thủ công ghi ở biên bản test, không ghi ở đây.

## ADM-03 — Thể loại

| ID | Yêu cầu | Bước | Kết quả mong đợi | Cách kiểm tra |
|---|---|---|---|---|
| TC-CAT-01 | ADM-03 | Thêm thể loại tên "  Văn học  " | Lưu thành "Văn học" | Tự động: BookHaven.Checks |
| TC-CAT-02 | ADM-03 | Thêm tên rỗng, tên 101 ký tự, tên trùng khác hoa thường | Từ chối | Tự động: BookHaven.Checks |
| TC-CAT-03 | ADM-03 | Thêm thể loại con của thể loại cấp 2; chọn cha không tồn tại; chọn chính nó làm cha | Từ chối, cây tối đa 2 cấp | Tự động: BookHaven.Checks |
| TC-CAT-04 | ADM-03 | Chuyển thể loại đang có con xuống cấp 2 | Từ chối | Tự động: BookHaven.Checks |
| TC-CAT-05 | ADM-03 | Đổi tên, chuyển thể loại con sang cha khác | Lưu đúng | Tự động: BookHaven.Checks |
| TC-CAT-06 | ADM-03 | Sửa hoặc xóa bằng bản dữ liệu cũ | Từ chối | Tự động: BookHaven.Checks |
| TC-CAT-07 | ADM-03 | Xóa thể loại còn con; sau đó xóa thể loại không còn con | Lần đầu từ chối, lần sau xóa được | Tự động: BookHaven.Checks |
| TC-CAT-08 | ADM-03 | Xóa thể loại đang có sách | Không xóa, báo "Không thể xóa: thể loại đang được sử dụng hoặc vừa thay đổi." | Thủ công |

## SEL-02 — Quản lý sách

| ID | Yêu cầu | Bước | Kết quả mong đợi | Cách kiểm tra |
|---|---|---|---|---|
| TC-CAT-09 | SEL-02 | Thêm sách không chọn phiên bản nào | Từ chối | Tự động: BookHaven.Checks |
| TC-CAT-10 | SEL-02 | Thêm sách có cả sách giấy và ebook | Có 2 phiên bản, tồn kho ebook không giới hạn, tìm không dấu được | Tự động: BookHaven.Checks; Trọn luồng |
| TC-CAT-11 | SEL-02 | Nhập tác giả, NXB, năm, số trang, ISBN có dấu gạch | Lưu đủ, bỏ khoảng trắng thừa, ISBN bỏ dấu gạch | Tự động: BookHaven.Checks |
| TC-CAT-12 | SEL-02 | ISBN sai số kiểm tra; năm xuất bản 5 năm sau | Từ chối | Tự động: BookHaven.Checks |
| TC-CAT-13 | SEL-02 | Sửa tên sách, xóa trống thông tin | Lưu đúng, tên không dấu cập nhật theo | Tự động: BookHaven.Checks |
| TC-CAT-14 | SEL-02 | Tìm "dat rung" + thể loại cha + sắp hết hàng | Ra đúng sách "Đất rừng phương Nam" | Tự động: BookHaven.Checks |
| TC-CAT-15 | SEL-02 | Thêm phiên bản trùng tên khác hoa thường | Từ chối | Tự động: BookHaven.Checks |
| TC-CAT-16 | SEL-02 | Sửa nhanh tồn kho sách giấy thành 25; làm tương tự với ebook | Sách giấy đổi thành 25; ebook bị từ chối | Tự động: BookHaven.Checks |
| TC-CAT-17 | SEL-02 | Ẩn rồi hiện lại sách | Trạng thái đổi đúng | Tự động: BookHaven.Checks |
| TC-CAT-18 | SEL-02 | Xóa phiên bản và sách đã có đơn hàng | Từ chối cả hai | Tự động: BookHaven.Checks |
| TC-CAT-19 | SEL-02 | Xóa phiên bản, xóa sách chưa có đơn hàng | Xóa được | Tự động: BookHaven.Checks |
| TC-CAT-20 | SEL-02, NFR-05 | Seller B xem, ẩn/hiện, xóa, đổi ảnh bìa sách của Seller A | Không thấy sách, mọi thao tác bị từ chối | Tự động: BookHaven.Checks |
| TC-CAT-21 | SEL-02 | Tải ảnh bìa PNG hợp lệ; thay ảnh | Lưu tên GUID trong `uploads/covers`; ảnh cũ được trả về để xóa | Tự động: BookHaven.Checks, Storefront.Checks |
| TC-CAT-22 | SEL-02, NFR-06 | Ảnh bìa đuôi `.exe`; tệp chữ đổi đuôi `.png`; ảnh 3 MB; tên `../../evil.png` | 3 tệp đầu bị từ chối; tệp cuối lưu bằng tên mới, không thoát khỏi thư mục | Tự động: Storefront.Checks |
| TC-CAT-23 | SEL-02 | Đổi định dạng phiên bản đã có đơn hàng; xóa phiên bản cuối của sách đang bán | Từ chối, báo đúng lý do | Thủ công |

## ADM-02 / BR-15 — Kiểm duyệt sách

| ID | Yêu cầu | Bước | Kết quả mong đợi | Cách kiểm tra |
|---|---|---|---|---|
| TC-CAT-24 | BR-15 | Seller thêm sách, tick hiển thị | Sách Chờ duyệt; không có ở tìm kiếm; link trực tiếp 404; không thêm giỏ được | Tự động: BookHaven.Checks; Trọn luồng |
| TC-CAT-25 | ADM-02 | Admin từ chối không nhập lý do | Từ chối thao tác | Tự động: BookHaven.Checks |
| TC-CAT-26 | ADM-02 | Admin từ chối có lý do | Seller thấy trạng thái và lý do | Tự động: BookHaven.Checks |
| TC-CAT-27 | ADM-02 | Seller sửa sách bị từ chối rồi lưu | Về Chờ duyệt, lý do cũ được xóa | Tự động: BookHaven.Checks |
| TC-CAT-28 | ADM-02 | Admin duyệt | Sách hiện ngay ở tìm kiếm và trang chi tiết; lưu người duyệt, thời điểm | Tự động: BookHaven.Checks; Trọn luồng |
| TC-CAT-29 | ADM-02 | Duyệt lần 2; từ chối sách đã duyệt; gỡ sách chưa duyệt; duyệt sách không có phiên bản | Đều bị chặn | Tự động: BookHaven.Checks |
| TC-CAT-30 | ADM-02 | Seller sửa tên, giá, tồn kho của sách đã duyệt | Vẫn Đã duyệt | Tự động: BookHaven.Checks |
| TC-CAT-31 | ADM-02 | Gỡ sách không lý do, rồi gỡ có lý do | Lần đầu bị chặn; lần sau sách biến mất khỏi tìm kiếm và trang chi tiết | Tự động: BookHaven.Checks |
| TC-CAT-32 | ADM-02 | Sách đã nằm trong giỏ thì bị gỡ, người mua đặt hàng | Giỏ đánh dấu không mua được, checkout từ chối | Tự động: BookHaven.Checks |
| TC-CAT-33 | ADM-02 | Seller bật lại sách bị gỡ bằng nút hiện/ẩn và bằng form sửa | Đều bị từ chối | Tự động: BookHaven.Checks |
| TC-CAT-34 | ADM-02 | Admin khôi phục sách bị gỡ | Về Đã duyệt | Tự động: BookHaven.Checks |
| TC-CAT-35 | ADM-02 | Lọc danh sách theo Chờ duyệt | Chỉ có sách chờ duyệt, số đếm khớp | Tự động: BookHaven.Checks |
| TC-CAT-36 | ADM-02, BUY-13 | Seller thêm sách; Admin duyệt | Admin nhận thông báo có sách chờ; seller nhận thông báo web và email kết quả | Trọn luồng |
| TC-CAT-37 | ADM-10 | Seller, người mua mở `/Admin/ProductApprovals` | Chuyển sang trang không có quyền | Thủ công (đã thử, xem [rà soát bảo mật](../security-checklist.md) mục 4, 7) |

Kiểm tra tệp ebook khi duyệt: TC-EB-19 đến TC-EB-21 trong [test case ebook](../ebook/test-case-ebook-pdf.md).

## BUY-05 — Trang chi tiết sách

| ID | Yêu cầu | Bước | Kết quả mong đợi | Cách kiểm tra |
|---|---|---|---|---|
| TC-CAT-38 | BUY-05 | Mở sách có thể loại con, sách giấy và ebook | Đường dẫn thể loại cha rồi con; sách giấy đứng trước ebook | Tự động: Storefront.Checks |
| TC-CAT-39 | BUY-05 | Kiểm tra slug của tên có dấu, có ký tự đặc biệt | "Số đỏ" thành `so-do`; không bao giờ rỗng | Tự động: Storefront.Checks |
| TC-CAT-40 | BUY-05 | Mở `/sach/sai-ten-{id}` | Chuyển hướng 301 về địa chỉ đúng | Thủ công |
| TC-CAT-41 | BUY-05 | Mở sách đang ẩn; mở id không tồn tại | 404 | Tự động: Storefront.Checks |
| TC-CAT-42 | BUY-05 | Xem đánh giá | Có điểm trung bình, định dạng đã mua; tên người mua được che bớt | Tự động: Storefront.Checks |
| TC-CAT-43 | BUY-05 | Xem trang có đủ thông tin | Thấy tác giả, NXB, năm, số trang, ISBN, giá từng định dạng, tồn kho, phí ship, shop | Trọn luồng |
| TC-CAT-44 | BUY-05 | Phiên bản hết hàng | Bị khóa chọn, ghi "Hết hàng" | Trọn luồng |

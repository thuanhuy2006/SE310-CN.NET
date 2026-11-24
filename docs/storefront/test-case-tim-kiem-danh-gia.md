# Test case — Tìm kiếm, lọc, đánh giá, nội dung & dashboard

Căn cứ requirement v1.1 (BR-13, mục 12). Tự động: `dotnet run --project tests/BookHaven.Storefront.Checks`
(60 kiểm tra). Thủ công: chạy `.\start.ps1`, đăng nhập `buyer@bookhaven.local` và
`admin@bookhaven.local` (cùng mật khẩu Admin nhập lúc khởi động).

| ID | Yêu cầu | Bước | Kết quả mong đợi | Tự động |
|---|---|---|---|---|
| TC-01 | BUY-03 | Tìm "so do" (không dấu) | Tìm thấy "Số đỏ" | ✔ + thủ công |
| TC-02 | BUY-03 | Chuẩn hóa "Đắk Lắk", "ĐẮK LẮK", chuỗi rỗng/null, khoảng trắng thừa | Kết quả không dấu, hạ chữ thường, gộp khoảng trắng; rỗng/null trả "" | ✔ |
| TC-03 | BUY-04 | Lọc theo thể loại cha (có thể loại con) | Gồm cả sản phẩm của thể loại con | ✔ |
| TC-04 | BUY-04 | Lọc theo định dạng Ebook | Chỉ sản phẩm có ít nhất 1 SKU Ebook | ✔ |
| TC-05 | BUY-04 | Lọc khoảng giá (vd. 90.000–110.000đ) | Chỉ khớp sản phẩm có 1 SKU đồng thời nằm trong khoảng — không khớp giả qua 2 SKU khác nhau | ✔ |
| TC-06 | BUY-02/03/04 | Sản phẩm chưa publish | Không bao giờ xuất hiện ở trang chủ/tìm kiếm/shop | ✔ |
| TC-07 | NFR-01/02 | Tạo 14 sản phẩm, tìm trang 1 và trang 2 (PageSize 12) | Trang 1 đủ 12, trang 2 còn lại 2, không trùng lặp giữa 2 trang, `TotalCount`/`TotalPages` đúng | ✔ |
| TC-08 | BUY-04 | Sắp xếp giá tăng dần / mới nhất | Thứ tự đúng theo `MinPrice` / `CreatedAt` giảm dần | ✔ |
| TC-09 | ADM-09 | `GetByIdsAsync` cho danh sách sách nổi bật | Giữ đúng thứ tự Id truyền vào, bỏ qua Id không tồn tại/chưa publish | ✔ |
| TC-10 | BUY-06 | Mở trang shop của seller hợp lệ | Hiện tên shop (tạm: email), số sản phẩm, đánh giá trung bình, lưới sản phẩm chỉ của seller đó | ✔ + thủ công |
| TC-11 | BUY-06 | Mở trang shop với `sellerId` không tồn tại / không phải Seller | 404 | ✔ + thủ công |
| TC-12 | BR-13 | Đơn chưa giao (Chờ xác nhận/Đang giao) | Từ chối viết đánh giá | ✔ |
| TC-13 | BR-13 | Đơn khác không phải của người mua đang đăng nhập | Từ chối | ✔ |
| TC-14 | BR-13 | Sản phẩm không thuộc đơn hàng đó | Từ chối | ✔ |
| TC-15 | BR-13 | Số sao 0 hoặc 6 | Từ chối | ✔ |
| TC-16 | BR-13 | Đơn *Đã giao*, đánh giá hợp lệ | Lưu thành công | ✔ |
| TC-17 | BR-13 | Đánh giá lại đúng (đơn, sản phẩm) đã đánh giá | Từ chối ở service; chèn thẳng DB trùng khóa cũng bị unique index chặn | ✔ |
| TC-18 | BR-13 | Đơn *Hoàn tất* (sau *Đã giao*) | Vẫn được đánh giá — `DeliveredAt` không bị xóa bởi bước chuyển sau | ✔ |
| TC-19 | BR-13 | Cùng người mua, cùng sản phẩm, 2 đơn khác nhau | Cả 2 đánh giá đều hợp lệ | ✔ |
| TC-20 | BUY-12 | Sản phẩm chưa có đánh giá | `GetAverageRatingAsync` trả `Count = 0, Avg = null` (không chia cho 0) | ✔ |
| TC-21 | ADM-09 | Thêm banner: tiêu đề rỗng | Từ chối | ✔ |
| TC-22 | ADM-09 | Upload ảnh đuôi `.exe` / đổi tên tệp văn bản thành `.png` | Từ chối (đuôi tệp / magic bytes không khớp) | ✔ |
| TC-23 | ADM-09 | Upload ảnh > 2 MB | Từ chối | ✔ |
| TC-24 | ADM-09 | Tên tệp tải lên chứa `../../evil.png` | Tệp lưu luôn bằng tên GUID mới, không chứa `..` | ✔ |
| TC-25 | ADM-09 | Xóa banner | Xóa dòng DB và xóa tệp ảnh trên đĩa | ✔ |
| TC-26 | ADM-09 | Đặt/bỏ sách nổi bật; đặt cho sản phẩm không tồn tại | Cập nhật đúng `IsFeatured`/`FeaturedSortOrder`; sản phẩm không tồn tại bị từ chối | ✔ |
| TC-27 | ADM-09 | Tạo trang chính sách theo slug, sửa lại cùng slug | Tạo mới rồi cập nhật đúng dòng cũ (không tạo trùng); slug/tiêu đề rỗng bị từ chối | ✔ |
| TC-28 | ADM-11 | Số liệu dashboard khi chưa có đơn nào | `OrderStats` = 0, `SellerCount` đếm đúng số user role Seller (không đếm user khác role, không đếm trùng) | ✔ |
| TC-29 | Demo seed | Chạy `StorefrontDemoSeed` trên DB mới | Có banner, 3 trang chính sách mẫu, ít nhất 1 sách nổi bật, 1 đánh giá mẫu tham chiếu đúng Sku/Product thật (không vi phạm FK) | ✔ |
| TC-30 | Demo seed | Chạy lại `StorefrontDemoSeed` lần 2 trên cùng DB | Không lỗi, không tạo thêm bản ghi (idempotent) | ✔ |
| TC-31 | NFR-11 | Mở trang chủ/tìm kiếm/shop/đánh giá ở độ rộng 360px | Không có thanh cuộn ngang, lưới dồn về 1 cột, form lọc vẫn dùng được | thủ công |
| TC-32 | Bảo mật | Chưa đăng nhập mở `/Buyer/Reviews`, `/Admin/Content/Banners` | Chuyển tới trang đăng nhập | curl (302) |
| TC-33 | ADM-09 | Nội dung `StaticPage` chứa thẻ HTML | Hiển thị dạng văn bản thô (được encode), không thực thi — không dùng `Html.Raw` | thủ công |

# SRS — Storefront, tìm kiếm, đánh giá, nội dung & dashboard

Phụ trách: **Nguyễn Thành Tài (21521397)**, Hiệp làm lại trang chủ và mở rộng tìm kiếm (PR #18)
Yêu cầu: BUY-02, BUY-03, BUY-04, BUY-06, BUY-12, ADM-09 (Must) · ADM-11 (Should) · BR-13 · NFR-01, 02, 11
Nhánh: `feature/storefront-search-review-dashboard` (PR #11), `feature/UI-03-trang-chu-tim-sach` (PR #18)
Căn cứ: *BookHaven — Requirements & BA (MVP)* **v1.1** (mục 12 dashboard, BR-13) và file phân công nhóm.

## 1. Phạm vi và các điểm tích hợp

Module này gồm trang khám phá sách cho người mua (trang chủ, tìm kiếm, lọc, trang shop), đánh giá sau khi mua, quản trị nội dung và số liệu tổng quan. Trang chi tiết sách (BUY-05) thuộc [SRS quản lý sách](../catalog/SRS-quan-ly-kiem-duyet-sach.md).

| Dùng lại | Để làm gì |
|---|---|
| `ProductVisibility.WhereVisible` | Người mua chỉ thấy sách seller đang bật bán **và** Admin đã duyệt (ADM-02, BR-15) |
| `SellerDisplay.LoadNamesAsync` | Tên shop lấy từ `Shop.Name` khi shop đã duyệt. Chưa có shop đã duyệt thì dùng phần trước `@` của email |
| `IOrderStatisticsService` (Quý) | GMV, số đơn, doanh thu sàn cho ADM-11 |
| `OrderFormat`, `OrderStateMachine`, `Order.DeliveredAt` | Định dạng tiền, nhãn; điều kiện đánh giá BR-13 |

Mọi trang dùng chung layout `Views/Shared/_FoliomLayout.cshtml`. Trang quản trị có thêm menu bên trái (`_AdminLayout.cshtml` nằm trong layout này).

## 2. Dữ liệu

```mermaid
erDiagram
    AspNetUsers ||--o{ Reviews : "BuyerId"
    Orders ||--o{ Reviews : "OrderId"
    Reviews {
        int OrderId FK
        int ProductId
        string BuyerId FK
        string SellerId "lưu kèm để tính điểm shop"
        int Rating "1 đến 5"
        string Comment
        datetime CreatedAt
    }
    StaticPages {
        string Slug UK
        string Title
        string Content
        datetime UpdatedAt
    }
    Products {
        string NormalizedTitle "tìm không dấu"
        string NormalizedAuthor "tìm không dấu"
        string NormalizedPublisher "lọc không dấu"
        string Isbn
        bool IsFeatured
        int FeaturedSortOrder
        datetime CreatedAt
    }
```

- Unique index `(OrderId, ProductId)` trên `Reviews` chặn đánh giá trùng ở tầng database (BR-13), không chỉ ở service.
- Các cột `Normalized*` được tính sẵn khi lưu sách, nên tìm không dấu chạy giống nhau trên SQLite và SQL Server, không cần collation `Vietnamese_CI_AI`. Xem `Services/Storefront/VietnameseSearch.cs`.
- Sơ đồ đầy đủ: [ERD tổng](../erd-tong.md).

## 3. BUY-02 — Trang chủ (`/`)

| Khối | Nội dung |
|---|---|
| Sách nổi bật | Tối đa 6 sách Admin chọn, theo số thứ tự. Mỗi sách có bìa, tác giả, mô tả, shop, đánh giá, nút thêm vào giỏ và xem chi tiết. Không có sách nổi bật thì ẩn cả khối |
| Danh mục sách | Nút lọc theo thể loại cấp 1 và cấp 2, sắp xếp *Mới nhất / Bán chạy / Giá thấp → cao*, 8 sách đầu và link xem tất cả |
| Giỏ hàng | Người mua thấy tối đa 4 món và tạm tính. Khách thấy nút Đăng nhập. Tài khoản không có vai trò người mua thì không hiện |

Banner có trong bản đầu đã **bỏ ở PR #18** (migration `RemoveBannersAddNormalizedPublisher` xóa bảng `Banners`), thay bằng khối sách nổi bật.

## 4. BUY-03/04 — Tìm kiếm & lọc (`/Buyer/Catalog`)

**Ô tìm kiếm** khớp một trong ba:

- Tên sách, không dấu ("so do" ra "Số đỏ").
- Tác giả, không dấu.
- ISBN đủ 10 hoặc 13 ký tự, gõ kèm dấu gạch được.

**Bộ lọc** (kết hợp được với nhau):

| Bộ lọc | Quy tắc |
|---|---|
| Thể loại | Chọn thể loại cha thì gồm cả sách của thể loại con |
| Định dạng | Sách có ít nhất 1 SKU thuộc định dạng đó |
| Giá từ / đến | Sách có ít nhất **1 SKU** nằm trong cả hai mức giá |
| Tác giả, nhà xuất bản | Khớp một phần, không dấu |
| Đánh giá tối thiểu | Điểm trung bình từ mức chọn trở lên (1–5). Sách chưa có đánh giá bị loại |

Định dạng và giá được xét riêng: lọc "Ebook" kèm khoảng giá vẫn ra sách có ebook ngoài khoảng giá nếu bản giấy nằm trong khoảng đó.

**Sắp xếp:** Liên quan nhất (mặc định, tên trùng khớp hoàn toàn lên đầu), Bán chạy, Mới nhất, Giá thấp → cao, Giá cao → thấp. Giá sắp theo SKU rẻ nhất. Bán chạy tính tổng số lượng trong đơn còn hiệu lực, bỏ đơn chờ thanh toán, đã hủy, đã hoàn tiền.

**Phân trang:** cố định 12 sách/trang. Bộ lọc đang dùng hiện thành nút, bấm để bỏ từng cái.

## 5. BUY-06 — Trang shop (`/Buyer/Shop?sellerId=...`)

Hiện tên shop, số sách đang bán, điểm đánh giá trung bình và lưới sách của riêng shop đó, dùng chung bộ lọc với trang tìm kiếm. Trả 404 khi `sellerId` không phải tài khoản seller hoặc shop chưa có sách nào đang hiển thị.

## 6. BUY-12 / BR-13 — Đánh giá (`/Buyer/Reviews`)

Người mua viết đánh giá ở **Tài khoản của tôi → Đánh giá của tôi**. Trang này liệt kê sách chờ đánh giá và các đánh giá đã gửi. Đánh giá hiện công khai ở trang chi tiết sách, tên người mua được che bớt ("Nguyễn Văn An" thành "Nguyễn V. A.").

Điều kiện, kiểm tra ở `ReviewService.SubmitAsync`:

1. Đơn thuộc về người đang đăng nhập.
2. `Order.DeliveredAt` đã có giá trị. Mốc này không bị xóa khi đơn sang Hoàn tất, Trả hàng hay Đã hoàn tiền, nên đơn từng được giao vẫn đánh giá được.
3. Sách nằm trong đơn đó.
4. Chưa đánh giá sách này cho đơn này.

Dữ liệu: 1–5 sao (bắt buộc), nhận xét tối đa 2.000 ký tự (không bắt buộc). Gửi xong không sửa hay xóa được.

- Chỉ đánh giá được trong 30 ngày kể từ khi nhận hàng (`ReviewService.ReviewWindowDays`). Quá hạn thì sản phẩm không còn trong danh sách chờ đánh giá, gửi thẳng cũng bị từ chối.

## 7. ADM-09 — Nội dung (`/Admin/Content`)

- **Sách nổi bật** (`/Admin/Content/Featured`): đặt, bỏ và đổi thứ tự. Lưu bằng `Product.IsFeatured` và `FeaturedSortOrder`. Sách bị ẩn hoặc bị gỡ tự biến mất khỏi trang chủ.
- **Trang chính sách** (`/Admin/Content/Pages`): Admin sửa nội dung, xem công khai tại `/Home/Policy?slug=...`. Có sẵn 3 trang: `quy-che-hoat-dong`, `chinh-sach-doi-tra`, `bao-mat`. Nội dung hiển thị dạng văn bản, không dùng `Html.Raw`, nên thẻ HTML không chạy được.

## 8. ADM-11 (Should) — Dashboard (`/Admin`)

| Chỉ số | Cách tính |
|---|---|
| Tổng giá trị đơn (GMV) | Tổng tiền các đơn Hoàn tất |
| Số đơn | Tổng số đơn con, mọi trạng thái |
| Doanh thu sàn | Hoa hồng + phí thanh toán của đơn Hoàn tất |
| Số seller | Số shop đã được duyệt |


## 9. NFR

- NFR-01/02: truy vấn chỉ đọc dùng `AsNoTracking()`, luôn phân trang, điểm đánh giá lấy bằng 1 truy vấn cho cả trang. Số đo: [demo-tren-may.md, mục 9](../demo-tren-may.md#9-số-đo-phi-chức-năng-p4-07-ngày-18122026).
- NFR-11: lưới Bootstrap dồn về 1 cột ở 360px.

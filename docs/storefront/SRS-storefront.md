# SRS — Storefront, tìm kiếm, đánh giá, nội dung & dashboard

Phụ trách: **Nguyễn Thành Tài (21521397)**
Yêu cầu: BUY-02, BUY-03, BUY-04, BUY-06, BUY-12, ADM-09 (Must) · ADM-11 (Should) · BR-13 · NFR-01, 02, 11
Nhánh: `feature/storefront-search-review-dashboard`
Căn cứ: *BookHaven — Requirements & BA (MVP)* **v1.1** (mục 12 dashboard, BR-13) và file phân công nhóm.

## 1. Phạm vi và các điểm tích hợp

Module này là lớp hiển thị/khám phá cho người mua (trang chủ, tìm kiếm, lọc, trang shop),
lớp phản hồi sau mua (đánh giá) và lớp quản trị nội dung + số liệu tổng quan. Không bao gồm:
trang chi tiết sản phẩm đầy đủ (BUY-05, Thắng), hồ sơ shop thật (SEL-01, Hiệp), sổ địa chỉ
(BUY-09, Hiệp).

Phụ thuộc vào 2 "bản giả" của module khác, giống cách Quý/Thuận đã làm trước đây:

- `Models/Catalog/CatalogPlaceholder.cs` (`Product`/`Sku`, Thắng sẽ thay bằng SEL-02 thật).
  Module này **thêm 4 cột** vào `Product`: `NormalizedTitle`, `IsFeatured`,
  `FeaturedSortOrder`, `CreatedAt` — Thắng cần mang 4 cột này sang entity `Product` thật khi
  SEL-02 merge.
- Chưa có entity `Shop` (SEL-01, Hiệp chưa merge) — trang shop (BUY-06) hiển thị tên seller
  bằng phần trước `@` trong email (`SellerDisplay.ResolveName`), thay bằng `Shop.Name` khi
  SEL-01 merge (một điểm sửa duy nhất).

Tái dùng (không viết lại): `Services/Ordering/OrderStatisticsService.cs` (Quý, GMV/số đơn/
doanh thu sàn cho ADM-11), `Services/Ordering/OrderFormat.cs` (định dạng tiền/nhãn),
`OrderStateMachine`/`Order.DeliveredAt` (điều kiện đánh giá BR-13).

Giao diện: dự án đã có theme "Foliom Spatial Glass" (PR #10, Views/Shared/_FoliomLayout.cshtml)
áp dụng cho trang chủ và trang Identity. Mọi trang mới của module này (trang chủ, tìm kiếm,
shop, đánh giá) dùng chung layout này để toàn site nhất quán một giao diện; trang quản trị
dùng `_AdminLayout.cshtml` có sẵn, không đổi.

## 2. Dữ liệu

```mermaid
erDiagram
    AspNetUsers ||--o{ Review : "BuyerId"
    AspNetUsers ||--o{ Review : "SellerId (denormalized)"
    Order ||--o| Review : "OrderId (1 lần/sản phẩm/đơn)"
    Product ||--o{ Review : "ProductId"
    Review {
        int OrderId
        int ProductId
        string BuyerId
        string SellerId
        int Rating "1-5"
        string Comment
        datetime CreatedAt
    }
    Banner {
        string Title
        string ImagePath
        string LinkUrl
        int DisplayOrder
        bool IsActive
    }
    StaticPage {
        string Slug UK
        string Title
        string Content
        datetime UpdatedAt
    }
    Product {
        string NormalizedTitle "tìm không dấu"
        bool IsFeatured
        int FeaturedSortOrder
        datetime CreatedAt
    }
```

- Unique index `(OrderId, ProductId)` trên `Review` — chốt chặn BR-13 ở tầng DB, không chỉ
  ở service (xem `ApplicationDbContext.Storefront.cs`).
- `NormalizedTitle` là cột lưu sẵn (không phải computed column phụ thuộc provider) để tìm
  không dấu chạy được trên cả SQLite (demo) và SQL Server (môi trường chung) mà không cần
  collation `Vietnamese_CI_AI` — xem `Services/Storefront/VietnameseSearch.cs`.

## 3. BUY-03/04 — Tìm kiếm & lọc

- Tìm không dấu: chuẩn hóa từ khóa người dùng nhập (bỏ dấu, hạ chữ thường, gộp khoảng trắng)
  rồi so khớp `NormalizedTitle.Contains(...)` — dịch sang `LIKE '%...%'`, không collation.
- Lọc thể loại: chọn thể loại cha sẽ gồm cả sản phẩm của thể loại con (cây tối đa 2 cấp của
  Thắng — ADM-03).
- Lọc định dạng/giá: sản phẩm khớp nếu có **ít nhất 1 SKU** vừa đúng định dạng vừa nằm trong
  khoảng giá (không phải "có SKU ≥ min" và riêng "có SKU ≤ max" — 2 SKU khác nhau không được
  tính là khớp giả).
- Phân trang cố định 12 sản phẩm/trang (không nhận `pageSize` từ client) — NFR-01/02.
- Đánh giá trung bình hiển thị trên thẻ sản phẩm được gộp **1 truy vấn cho cả trang** (không
  phải 1 truy vấn/thẻ) để tránh N+1.

## 4. BUY-12 / BR-13 — Đánh giá

Không có trang chi tiết sản phẩm (BUY-05 chưa merge) nên điểm vào duy nhất để viết đánh giá
là trang "Đánh giá của tôi" (`Areas/Buyer/Controllers/ReviewsController`), đọc trực tiếp từ
dữ liệu đơn hàng (không sửa code của Quý).

Điều kiện hợp lệ (BR-13 "chỉ người đã nhận hàng mới đánh giá, 1 lần/sản phẩm/đơn"):

1. Đơn thuộc về người mua đang đăng nhập (`Order.Group.BuyerId == buyerId`).
2. `Order.DeliveredAt` đã có giá trị — mốc này được set đúng 1 lần ở bước chuyển
   `→ Đã giao` và **không bị xóa** bởi các bước chuyển sau (Hoàn tất/Trả hàng/Hoàn tiền), nên
   một đơn đã từng giao vẫn được đánh giá dù sau đó có đổi trả.
3. Sản phẩm nằm trong danh sách `OrderItem` của đơn đó.
4. Chưa có `Review` nào cho đúng cặp `(OrderId, ProductId)` — kiểm tra ở service, và unique
   index là chốt chặn cuối khi có race.

## 5. ADM-09 — Nội dung

- Banner: upload ảnh thật (không phải dán URL) vào `wwwroot/uploads/banners/`, vì
  `Program.cs` đã sẵn `UseStaticFiles()` phục vụ thư mục này. Kiểm tra: đuôi tệp cho phép
  (jpg/jpeg/png/webp), MIME, **magic bytes** (cùng mức an toàn với
  `Services/Finance/Returns/ReturnEvidenceStore.cs` của Thuận), dung lượng tối đa 2 MB, tên
  tệp luôn là GUID mới sinh (không bao giờ dùng tên tệp client gửi lên — chặn path traversal).
  Khác với ảnh bằng chứng đổi trả, banner là ảnh quảng cáo công khai nên lưu **trong**
  wwwroot, không cần kiểm tra quyền mỗi lần mở.
- Sách nổi bật: 2 cờ trên `Product` (`IsFeatured`, `FeaturedSortOrder`), không tạo bảng phụ
  (YAGNI — không cần lịch sử/nhiều cấu hình song song).
- Trang chính sách tĩnh: nội dung do Admin biên tập (`StaticPage`), hiển thị công khai tại
  `/Home/Policy?slug=...`, render bằng `white-space: pre-wrap` và **không** `Html.Raw` để
  tránh XSS lưu trữ từ nội dung Admin nhập.

## 6. ADM-11 (Should) — Dashboard

4 chỉ số: GMV, số đơn, doanh thu sàn (3 số này tái dùng nguyên `IOrderStatisticsService` của
Quý — không tính lại công thức) và số seller (đếm số user duy nhất có role "Seller", truy vấn
trực tiếp bảng Identity thay vì `UserManager.GetUsersInRoleAsync` để không tải nguyên bản ghi
user chỉ để đếm).

## 7. NFR

- NFR-01/02 (tốc độ trang & tìm kiếm): `AsNoTracking()` cho mọi truy vấn chỉ đọc, luôn phân
  trang, gộp truy vấn đánh giá trung bình theo lô.
- NFR-11 (responsive 360px): lưới Bootstrap `row-cols-1 row-cols-sm-2 ...` nhất quán ở mọi
  trang mới; đã kiểm tra thủ công ở độ rộng 360px (xem test case thủ công).

## 8. Wireframe màn hình người mua (mô tả, phối hợp cả nhóm)

- **Trang chủ**: banner carousel trên cùng → 2 thẻ truy cập nhanh → danh mục nhanh → lưới
  "Sách nổi bật" (4 cột desktop, 1 cột mobile).
- **Tìm kiếm/Lọc**: ô tìm kiếm trong thanh điều hướng + form lọc (thể loại/định dạng/giá/sắp
  xếp) phía trên lưới kết quả; mỗi thẻ sản phẩm có nút "Thêm" theo từng SKU.
- **Trang shop**: tiêu đề tên shop + số sản phẩm + đánh giá trung bình, bên dưới dùng lại
  đúng form lọc + lưới sản phẩm của trang tìm kiếm (lọc theo 1 seller).
- **Đánh giá của tôi**: 2 khối — "Chờ đánh giá" (danh sách có nút "Viết đánh giá") và "Đã
  đánh giá" (danh sách đọc, sao + nhận xét).

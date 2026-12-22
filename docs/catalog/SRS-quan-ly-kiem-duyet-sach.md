# SRS — Thể loại, quản lý sách, kiểm duyệt sách, trang sản phẩm

Phụ trách (theo lịch sử Git): **Trần Đại Thắng** (ADM-03, nền SEL-02), **Tạ Hoàng Hiệp** (thông tin sách, ảnh bìa, kiểm tra tệp ebook khi duyệt), **Dương Nguyễn Phú Quý** (ADM-02, trang chi tiết sách), **Hồ Huy Thuận** (phần ebook trong form sửa sách)
Yêu cầu: SEL-02, ADM-03, ADM-02, BUY-05 · BR-15, một phần BR-05 · NFR-06
Căn cứ: *BookHaven — Requirements & BA (MVP)* v1.1, mục 2, 6.1–6.3, 7, 9 và code hiện tại.
Test case: [test-case-quan-ly-kiem-duyet-sach.md](test-case-quan-ly-kiem-duyet-sach.md). Phần tệp ebook: [SRS ebook](../ebook/SRS-ebook-pdf.md).

## 1. ERD

```mermaid
erDiagram
    Category ||--o{ Category : "ParentId (tối đa 2 cấp)"
    Category ||--o{ Product : "CategoryId (RESTRICT)"
    AspNetUsers ||--o{ Product : "SellerId"
    Product ||--o{ Sku : "phiên bản bán"
    Sku ||--o| EbookFile : "chỉ SKU ebook"
    Sku ||--o{ OrderItem : "RESTRICT"
    Category {
        int Id PK
        string Name "100"
        string NormalizedName
        int ParentId FK
        int Version "chống ghi đè"
    }
    Product {
        int Id PK
        string Title "200"
        string NormalizedTitle "tìm không dấu"
        string SellerId FK
        int CategoryId FK
        bool IsPublished "seller bật/tắt"
        string Author
        string Publisher
        int PublishYear
        int PageCount
        string Isbn "13, bỏ dấu gạch"
        string Description "2000"
        string CoverImagePath
        string ModerationStatus "Admin quyết định"
        string ModerationNote "500, lý do từ chối/gỡ"
        string ReviewedById
        datetime ReviewedAt
    }
    Sku {
        int Id PK
        int ProductId FK
        string Name "Bìa mềm, Bìa cứng, Ebook PDF..."
        string Format "Physical | Ebook"
        long Price "VND"
        int Stock "null với ebook"
        bytes RowVersion
    }
```

- **Hiển thị phía người mua** cần đủ hai điều kiện: `IsPublished` (seller bật) **và** `ModerationStatus = Approved` (Admin duyệt). Dùng chung `ProductVisibility.WhereVisible` / `IsVisible` cho trang chủ, tìm kiếm, trang shop, chi tiết, giỏ hàng, checkout.
- Bìa mềm và bìa cứng là **tên phiên bản** (`Sku.Name`) của định dạng *Sách giấy*. Enum `BookFormat` chỉ có `Physical` và `Ebook`.
- Dữ liệu cũ và dữ liệu mẫu mặc định `Approved`. Sách seller tạo qua form luôn là `Pending`.

## 2. Trạng thái kiểm duyệt (ADM-02, BR-15)

```mermaid
stateDiagram-v2
    [*] --> ChoDuyet: Seller thêm sách
    ChoDuyet --> DaDuyet: Admin duyệt
    ChoDuyet --> BiTuChoi: Admin từ chối (có lý do)
    BiTuChoi --> ChoDuyet: Seller sửa và lưu, hoặc tải tệp ebook
    BiTuChoi --> DaDuyet: Admin duyệt
    DaDuyet --> BiGo: Admin gỡ (có lý do)
    DaDuyet --> ChoDuyet: Seller tải hoặc thay tệp ebook
    BiGo --> DaDuyet: Admin khôi phục
```

| Nhãn | Giá trị | Ý nghĩa |
|---|---|---|
| Chờ duyệt | `Pending` | Chưa hiện trên sàn |
| Đã duyệt | `Approved` | Hiện nếu seller đang bật hiển thị |
| Bị từ chối | `Rejected` | Seller thấy lý do; lưu lại form sửa sách là tự gửi duyệt lại |
| Bị gỡ | `Removed` | Seller không tự bật lại được; chỉ Admin khôi phục |

Quy tắc:

| Quy tắc | Cách làm trong code |
|---|---|
| Sách mới phải chờ duyệt (BR-15) | `SellerCatalogService.CreateAsync` đặt `Pending` |
| Duyệt được từ | Chờ duyệt, Bị từ chối, Bị gỡ. Sách phải có ít nhất 1 phiên bản, và mọi phiên bản ebook đã có tệp PDF |
| Từ chối được từ | Chỉ Chờ duyệt |
| Gỡ được từ | Chỉ Đã duyệt |
| Sửa sách đã duyệt | Không phải duyệt lại (thông tin, giá, tồn kho). Riêng tải hoặc thay tệp ebook thì về Chờ duyệt |
| Ghi nhận | Mỗi quyết định lưu người duyệt và thời điểm |
| Sách đã nằm trong giỏ mà bị gỡ | Giỏ đánh dấu không mua được, checkout từ chối |
| Thông báo | Admin nhận thông báo khi có sách chờ duyệt. Seller nhận thông báo web và email khi có kết quả |

## 3. Màn hình

| Vai trò | Địa chỉ | Chức năng |
|---|---|---|
| Admin | `/Admin/Categories` | Danh sách thể loại dạng cây 2 cấp, xóa có bước xác nhận |
| Admin | `/Admin/Categories/Edit`, `/Admin/Categories/Edit/{id}` | Thêm, sửa thể loại |
| Seller | `/Seller/Products` | Danh sách sách của shop, 15 sách mỗi trang; tìm không dấu, lọc thể loại, trạng thái, định dạng, sắp hết hàng (≤ 5); sửa nhanh tồn kho |
| Seller | `/Seller/Products/Create` | Thêm sách |
| Seller | `/Seller/Products/Edit/{id}` | Sửa thông tin, ảnh bìa, phiên bản, tệp ebook; xem trạng thái duyệt và lý do |
| Admin | `/Admin/ProductApprovals` | Danh sách theo trạng thái, mặc định Chờ duyệt, 20 sách mỗi trang, cũ nhất trước |
| Admin | `/Admin/ProductApprovals/Details/{id}` | Xem chi tiết, Duyệt / Từ chối / Gỡ / Khôi phục; mở tệp PDF và ảnh giấy tờ |
| Mọi người | `/sach/{slug}-{id}` | Trang chi tiết sách |

### 3.1 Thêm / sửa sách
```
┌ Thông tin sách ────────────────────────┬ Ảnh bìa ───────────┐
│ Tên sách *   [                       ] │ [ bìa hiện tại ]   │
│ Thể loại *   [ Văn học — Tiểu thuyết ] │ [Chọn tệp]         │
│ Tác giả [      ]  Nhà xuất bản [     ] │ JPG/PNG/WEBP ≤ 2MB │
│ Năm XB  [    ]  Số trang [   ] ISBN [ ]│ [ ] Xóa ảnh bìa    │
│ Mô tả   [                            ] │                    │
│ [x] Hiển thị bán trên sàn              │                    │
├ Định dạng & giá (SKU) ─────────────────┴────────────────────┤
│ Bìa mềm    Sách giấy  89.000  Kho 20              [Lưu][Xóa]│
│ Ebook PDF  Ebook      45.000  Không giới hạn      [Lưu][Xóa]│
│ + Thêm phiên bản SKU mới                                    │
└─────────────────────────────────────────────────────────────┘
```

### 3.2 Duyệt sách
```
┌ Thông tin sách, Mô tả ─────────────────┬ Quyết định ────────┐
│ bìa · thể loại · tác giả · NXB · ISBN  │ [ Duyệt sách ]     │
├ Phiên bản bán ─────────────────────────┤ Từ chối            │
│ Bìa mềm    89.000   20    —            │ [ lý do *        ] │
│ Ebook PDF  45.000   ∞  Xem PDF·Giấy tờ │ [ Từ chối sách ]   │
└────────────────────────────────────────┴────────────────────┘
```

### 3.3 Trang chi tiết sách
```
Cửa hàng / Văn học / Tiểu thuyết / Số đỏ
┌────────┐ Số đỏ · Vũ Trọng Phụng
│  bìa   │ Bán bởi <shop> · ★★★★☆ 4,0 (1 đánh giá)
│        │ ( ) Bìa mềm · Sách giấy   Còn 20 cuốn     89.000 ₫
└────────┘ ( ) Ebook PDF · Ebook     Đọc ngay...     45.000 ₫
[Đọc thử]  [−] 1 [+]  [ Thêm vào giỏ ]   Phí ship dự kiến 30.000 ₫
┌ Giới thiệu sách · Đánh giá ────────────┬ Thông tin sách ─────┐
└────────────────────────────────────────┴─────────────────────┘
```

## 4. Trường dữ liệu và kiểm tra

### 4.1 Thể loại (ADM-03)

| Trường | Ràng buộc | Thông báo |
|---|---|---|
| Tên thể loại | Bắt buộc, 1–100 ký tự | "Nhập tên thể loại." / "Tên thể loại phải có từ 1 đến 100 ký tự." |
| | Không trùng trong cùng cấp cha, không phân biệt hoa thường | "Tên thể loại đã tồn tại trong cùng cấp cha." |
| Thể loại cha | Chỉ chọn thể loại cấp 1, không chọn chính nó | "Chỉ được chọn thể loại cấp 1 làm cha." |
| | Thể loại đang có con không chuyển xuống cấp 2 | "Thể loại đang có mục con; không thể chuyển xuống cấp 2." |
| Phiên bản dữ liệu | Khớp bản đang lưu | "Dữ liệu đã thay đổi. Tải lại trang trước khi sửa." (hoặc "… trước khi xóa.") |
| Xóa | Không còn thể loại con | "Xóa hoặc chuyển các thể loại con trước." |
| | Không còn sách (khóa ngoại RESTRICT) | "Không thể xóa: thể loại đang được sử dụng hoặc vừa thay đổi." |

### 4.2 Sách (SEL-02)

| Trường | Ràng buộc | Thông báo |
|---|---|---|
| Tên sách | Bắt buộc, 2–200 ký tự | "Vui lòng nhập tên sách." / "Tên sách từ 2 đến 200 ký tự." |
| Thể loại | Bắt buộc, có trong danh sách | "Vui lòng chọn thể loại." / "Thể loại đã chọn không tồn tại." |
| Tác giả | Tùy chọn, tối đa 200 | "Tên tác giả tối đa 200 ký tự." |
| Nhà xuất bản | Tùy chọn, tối đa 200 | "Tên nhà xuất bản tối đa 200 ký tự." |
| Năm xuất bản | Tùy chọn, từ 1000 đến năm sau | "Năm xuất bản phải từ 1000 đến {năm sau}." |
| Số trang | Tùy chọn, 1–20.000 | "Số trang từ 1 đến 20.000." |
| ISBN | Tùy chọn, ISBN-10 hoặc ISBN-13 đúng số kiểm tra; lưu không có dấu gạch | "ISBN không hợp lệ (cần ISBN-10 hoặc ISBN-13 đúng số kiểm tra)." |
| Mô tả | Tùy chọn, tối đa 2.000 | "Mô tả tối đa 2.000 ký tự." |
| Ảnh bìa | JPG, PNG, WEBP; tối đa 2 MB; đúng chữ ký tệp | "Ảnh bìa chỉ chấp nhận JPG, PNG hoặc WEBP." / "Ảnh bìa không được vượt quá 2 MB." / "Nội dung tệp không phải ảnh JPG, PNG hoặc WEBP hợp lệ." |
| Phiên bản khi thêm sách | Ít nhất 1 | "Vui lòng chọn ít nhất 1 phiên bản (Sách giấy hoặc Ebook)." |

### 4.3 Phiên bản (SKU)

| Trường / thao tác | Ràng buộc | Thông báo |
|---|---|---|
| Tên phiên bản | 1–100 ký tự | "Tên phiên bản phải từ 1 đến 100 ký tự." |
| | Không trùng tên trong cùng định dạng | "Phiên bản cùng tên và định dạng đã tồn tại trong sách này." |
| Giá bán | 1.000–100.000.000 đ | "Giá bán phải từ 1.000đ đến 100.000.000đ." |
| Tồn kho sách giấy | 0–100.000 | "Tồn kho sách giấy phải từ 0 đến 100.000." |
| Sửa nhanh tồn kho | Chỉ sách giấy | "Ebook không giới hạn tồn kho nên không cần cập nhật số lượng." |
| Đổi định dạng | Chưa có đơn hàng | "SKU đã phát sinh đơn hàng nên không thể đổi định dạng (Sách giấy ↔ Ebook)." |
| Xóa phiên bản | Chưa có đơn hàng | "Phiên bản này đã có trong đơn hàng nên không thể xóa; bạn có thể đặt tồn kho về 0 hoặc ẩn sách." |
| | Không phải phiên bản cuối khi sách đang bật bán | "Không thể xóa phiên bản cuối cùng khi sách đang đăng bán. Hãy ẩn sách hoặc thêm phiên bản khác trước." |
| Xóa sách | Chưa có đơn hàng | "Sách đã phát sinh đơn hàng nên không thể xóa; hãy chuyển sang trạng thái Ẩn bán." |
| Bật hiển thị sách bị gỡ | Bị chặn | "Sách đã bị quản trị viên gỡ khỏi sàn nên không thể bật hiển thị lại." |
| Sách của shop khác | Coi như không có (trang sửa trả 404) | "Không tìm thấy sách trong shop của bạn." |

### 4.4 Kiểm duyệt (ADM-02)

| Thao tác | Trường hợp bị chặn | Thông báo |
|---|---|---|
| Duyệt | Đã duyệt rồi | "Sách này đã được duyệt rồi." |
| | Không có phiên bản | "Sách chưa có phiên bản bán nào nên chưa duyệt được." |
| | Ebook thiếu tệp | "Phiên bản ebook chưa có tệp PDF: {tên}. Người bán cần tải tệp PDF và ảnh giấy tờ quyền phân phối lên trước khi duyệt." |
| Từ chối | Không nhập lý do | "Vui lòng nhập lý do từ chối." |
| | Sách không ở Chờ duyệt | "Chỉ từ chối được sách đang chờ duyệt." |
| Gỡ | Không nhập lý do | "Vui lòng nhập lý do gỡ sách." |
| | Sách không ở Đã duyệt | "Chỉ gỡ được sách đang được duyệt bán." |
| Lý do | Tối đa 500 ký tự | "Lý do tối đa 500 ký tự." |

## 5. Trang chi tiết sách (BUY-05)

- `Id` là khóa thật. Slug sai được chuyển hướng 301 về địa chỉ đúng. Sách không có, đang ẩn, chưa duyệt hoặc bị gỡ đều trả 404.
- Hiện: bìa (không có ảnh thì vẽ bìa theo tên sách), tác giả, NXB, năm, số trang, ISBN, thể loại cha / con, shop (có link), điểm trung bình, danh sách đánh giá có phân trang và tên người mua được che bớt.
- Trường nào seller bỏ trống thì không hiện dòng đó.
- Mỗi phiên bản có giá riêng và ghi chú: "Còn {n} cuốn", "Hết hàng", "Đọc ngay trong Tủ ebook sau khi thanh toán", "Chưa có tệp phát hành". Phiên bản hết hàng hoặc ebook chưa có tệp bị khóa chọn.
- Có sách giấy thì hiện phí ship dự kiến (mức cố định 30.000 ₫, tính riêng từng shop khi thanh toán).
- Nút "Đọc thử 2 chương đầu" chỉ hiện với 6 ấn bản mẫu có nội dung thật, xem [hồ sơ ấn bản](../shop-editions.md).

## 6. Điểm khác so với requirement

| Requirement | Hiện tại |
|---|---|
| Mục 6, 9: ba định dạng bìa mềm, bìa cứng, ebook | Hai định dạng Sách giấy và Ebook; bìa mềm hay bìa cứng là tên phiên bản do seller nhập |
| Mục 9: SKU có "giá gốc" | Không có cột giá gốc |

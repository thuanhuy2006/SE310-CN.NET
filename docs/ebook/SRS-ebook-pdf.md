# SRS — Ebook PDF: tải lên, đọc, tải về

Phụ trách (theo lịch sử Git): **Hồ Huy Thuận** (SEL-11, BUY-18, cấp và thu hồi quyền), **Dương Nguyễn Phú Quý** (Tủ ebook, trình đọc theo chương), **Tạ Hoàng Hiệp** (Admin xem tệp, chặn duyệt khi thiếu tệp)
Yêu cầu: SEL-11, BUY-18 · BR-16, BR-17, BR-18 · một phần ADM-02 · NFR-06, NFR-08
Căn cứ: *BookHaven — Requirements & BA (MVP)* v1.1, mục 5.5, 6.4, 7 và code hiện tại. Tài liệu gốc: [bàn giao Phần 2](../ebook-pdf-handoff.md).
Test case: [test-case-ebook-pdf.md](test-case-ebook-pdf.md).

## 1. ERD

```mermaid
erDiagram
    Sku ||--o| EbookFile : "1-1, CASCADE"
    Sku ||--o{ EbookLicense : "RESTRICT"
    Order ||--o{ EbookLicense : "RESTRICT"
    AspNetUsers ||--o{ EbookLicense : "BuyerId"
    EbookFile {
        int Id PK
        int SkuId FK "duy nhất"
        string StoredName "GUID.pdf"
        string OriginalName "255"
        long SizeBytes "lớn hơn 0"
        string LicenseImageName "ảnh giấy tờ, GUID"
        datetime UploadedAt
    }
    EbookLicense {
        int Id PK
        string BuyerId FK
        int SkuId FK
        int OrderId FK "duy nhất cùng SkuId"
        datetime GrantedAt
        int DownloadCount "0 đến 5"
        bool IsRevoked
        datetime RevokedAt
    }
```

- Tệp PDF và ảnh giấy tờ nằm ở `App_Data/ebooks`, ngoài `wwwroot`, tên do máy chủ sinh. Chỉ trả về qua controller có kiểm tra quyền.
- Giới hạn 5 lượt được giữ ở cả code và ràng buộc `CK_EbookLicense_DownloadCount` trong database.

## 2. Vòng đời quyền đọc

```mermaid
stateDiagram-v2
    [*] --> ConHieuLuc: Thanh toán online thành công
    ConHieuLuc --> ConHieuLuc: Đọc (không tính lượt), tải (tối đa 5)
    ConHieuLuc --> BiThuHoi: Khiếu nại được chấp nhận, đơn hoàn tiền
    BiThuHoi --> [*]
```

Mỗi lần mở Tủ ebook, trình xem, tệp hoặc tải về đều kiểm tra: quyền còn hiệu lực, đúng người mua, **và** đơn đang *Đã giao* hoặc *Hoàn tất*. Vì vậy trong lúc đơn ở *Trả hàng* người mua tạm thời không mở được.

## 3. Màn hình

| Vai trò | Địa chỉ | Chức năng |
|---|---|---|
| Seller | `/Seller/Products/Edit/{id}` | Khung "Tệp Ebook PDF & giấy tờ quyền phân phối" cho từng phiên bản ebook |
| Admin | `/Admin/ProductApprovals/Details/{id}` | Tên, dung lượng tệp; link Xem PDF, Xem giấy tờ |
| Admin | `/Admin/ProductApprovals/EbookPdf?skuId=`, `/Admin/ProductApprovals/LicenseImage?skuId=` | Mở tệp, chỉ Admin |
| Buyer | `/Buyer/Library` | Tủ ebook, sắp xếp theo mua gần đây hoặc tên |
| Buyer | `/Buyer/Library/Viewer/{skuId}` | Xem PDF trong trang, có email và mã đơn ở đầu trang |
| Buyer | `/Buyer/Library/File/{skuId}` | Luồng PDF mở trong trình duyệt, không tính lượt |
| Buyer | `/Buyer/Library/Download/{skuId}` (POST) | Tải về, tính 1 lượt |
| Mọi người | `/Buyer/Library/Read/{skuId}?chapter=` | Trình đọc theo chương, chỉ có ở 6 ấn bản mẫu |

### 3.1 Khung tải tệp của seller
```
┌ Tệp Ebook PDF & giấy tờ quyền phân phối ─────────────────────┐
│ Ebook PDF (SKU #12)          [Chưa có tệp PDF — chưa thể bán]│
│ Tệp PDF ebook (bắt buộc)  Ảnh giấy tờ (bắt buộc)             │
│ [Chọn tệp] ≤ 20 MB        [Chọn tệp] ≤ 5 MB     [Tải tệp lên]│
└──────────────────────────────────────────────────────────────┘
```

### 3.2 Tủ ebook và trình xem
```
┌ Tủ sách của tôi ────────────────── Sắp xếp [Mua gần đây ▾] ┐
│ ▯ A Christmas Carol                                        │
│   Charles Dickens · Ebook PDF · PDF 24 KB                  │
│   Mua ngày 20/12/2026 · Đơn BH... · Còn 5/5 lượt tải       │
│   [Đọc] [Tải (5/5)] [Đọc theo chương] [Xem sách]           │
└────────────────────────────────────────────────────────────┘
┌ ← Tủ sách │ Tên sách │ Đã mua │ [Mở tab mới] [Tải PDF (5/5)]┐
│ email người mua · #mã đơn                                   │
│ [               khung PDF của trình duyệt                 ] │
└─────────────────────────────────────────────────────────────┘
```

## 4. Kiểm tra dữ liệu

### 4.1 Seller tải tệp (SEL-11)

| Kiểm tra | Thông báo |
|---|---|
| Chưa chọn PDF | "Vui lòng chọn tệp PDF ebook (tối đa 20 MB)." |
| Đuôi khác `.pdf` | "Ebook chỉ chấp nhận định dạng tệp .pdf." |
| Tệp rỗng | "Tệp PDF ebook đang rỗng." |
| Trên 20 MB (kiểm tra cả khi ghi tệp) | "Tệp PDF ebook không được vượt quá 20 MB." |
| Không bắt đầu bằng `%PDF-` | "Nội dung tệp không phải PDF hợp lệ (thiếu chữ ký %PDF-)." |
| Lần đầu thiếu ảnh giấy tờ | "Lần đầu tải tệp ebook cần kèm ảnh giấy tờ quyền phân phối (JPG, PNG hoặc WEBP)." |
| Ảnh giấy tờ sai đuôi / sai nội dung / trên 5 MB | "Ảnh giấy tờ chỉ chấp nhận JPG, PNG hoặc WEBP." / "Nội dung tệp không phải ảnh giấy tờ hợp lệ." / "Ảnh giấy tờ quyền phân phối không được vượt quá 5 MB." |
| Phiên bản sách giấy | "Chỉ phiên bản Ebook mới tải được tệp PDF." |
| Sách của shop khác | "Không tìm thấy phiên bản SKU thuộc shop của bạn." |

Khi thay tệp, bỏ trống ảnh giấy tờ thì giữ ảnh cũ. PDF đã duyệt được giữ lại cho người đã mua đọc và tải, tới khi Admin duyệt bản mới thì mới xóa khỏi đĩa.

### 4.2 Người mua

| Kiểm tra | Thông báo |
|---|---|
| Thêm giỏ ebook chưa có tệp | "Ebook này chưa có tệp phát hành nên tạm thời chưa thể mua." |
| Đặt hàng ebook chưa có tệp | "Ebook "{tên}" ({phiên bản}) chưa có tệp phát hành nên không thể đặt hàng." |
| Mua 2 bản cùng ebook | "Mỗi ebook chỉ mua 1 bản." |
| Mua lại ebook đang có, còn lượt tải | "Bạn đã có ebook này trong Tủ sách, không cần mua lại." |
| Chọn COD khi có ebook | "Đơn có ebook: chỉ thanh toán online qua VNPay." |
| Tải lần thứ 6 | "Bạn đã dùng hết 5/5 lượt tải xuống cho ebook này. Bạn vẫn có thể đọc trực tuyến không giới hạn." |
| Chưa mua, hoặc quyền đã thu hồi | Trả 404, không lộ sách có tồn tại hay không |

## 5. Quy tắc

| Mã | Cách làm |
|---|---|
| SEL-11, ADM-02 | Tải mới hoặc thay tệp đưa cả cuốn sách về Chờ duyệt, trừ sách đang bị gỡ. Trong lúc chờ, người đã mua dùng bản đã duyệt (`ApprovedStoredName`), còn Admin và seller xem bản mới. Admin không duyệt được khi còn phiên bản ebook thiếu tệp |
| BR-16 | Ebook chỉ thanh toán online. Thanh toán thành công: đơn ebook sang *Đã giao* ngay và cấp quyền. Gọi cấp quyền nhiều lần vẫn chỉ có 1 quyền cho mỗi đơn và phiên bản |
| BR-17 | Chỉ khiếu nại khi tệp lỗi hoặc sai nội dung, trong hạn `Ordering:ReturnWindow` (mặc định 7 ngày, bản Development 5 phút) tính từ lúc đơn *Đã giao*, cũng là lúc cấp quyền. Chấp nhận khiếu nại: thu hồi quyền và hoàn tiền. Xem [SRS đổi trả](../finance/SRS-doi-tra.md) |
| BR-18 | Kiểm tra quyền mỗi lần mở. Lượt tải tăng bằng một lệnh UPDATE có điều kiện `DownloadCount < 5`, nên bấm nhanh nhiều lần không vượt 5 |
| Mua lại cùng ebook | Mỗi đơn có 5 lượt riêng. Tủ ebook gộp thành 1 dòng, hiện lượt của quyền còn nhiều nhất |
| Sách bị ẩn hoặc bị gỡ | Người đã mua vẫn đọc và tải được. Người chưa mua thấy 404 |
| Đơn ebook cũ chưa có quyền | Tự cấp bù khi người mua mở Tủ ebook hoặc mở tệp |
| Đọc thử | Chỉ 6 ấn bản mẫu có nội dung thật, 2 chương đầu. Chữ của chương bị khóa không được gửi xuống trình duyệt |
| Bộ nhớ đệm | Các trang và tệp trả `no-store` |

MVP không dùng DRM. Dòng email và mã đơn hiển thị trên trang xem, không được đóng vào trong tệp PDF tải về.

# SRS — Giỏ hàng, Checkout, Thanh toán & Quản lý đơn

Phụ trách: **Dương Nguyễn Phú Quý (24521489)**
Yêu cầu: BUY-07, BUY-08, BUY-10, ADM-04, ADM-06 · BR-01, 03, 04, 05, 09, 10, 16 · NFR-09
Nhánh: `feature/BUY-08-checkout`
Căn cứ: *BookHaven — Requirements & BA (MVP)* **v1.1** (mục 4, 5.2, 5.3, 5.5, 6, 6.4, 7, 9, 10, 12) và file phân công nhóm.

## 1. ERD phần đơn hàng

```mermaid
erDiagram
    AspNetUsers ||--o{ CartItem : "BuyerId"
    Sku ||--o{ CartItem : "IsSelected = chọn để thanh toán"
    AspNetUsers ||--o{ OrderGroup : "BuyerId"
    OrderGroup ||--|{ Order : "mỗi shop 1 đơn; ebook tách riêng"
    AspNetUsers ||--o{ Order : "SellerId"
    Order ||--|{ OrderItem : "snapshot giá, % hoa hồng"
    Order ||--o{ OrderEvent : "lịch sử trạng thái"
    OrderGroup ||--o{ Payment : "giao dịch cổng thanh toán"
    FeeVersion ||--o{ CategoryCommission : "% riêng theo thể loại"
    FeeVersion ||--o{ Order : "cấu hình phí đã dùng"
    Category ||--o{ CategoryCommission : ""
    FeeVersion {
        datetime EffectiveFrom
        decimal DefaultCommissionPercent
        decimal PaymentFeePercent
    }
    Order {
        string Code
        string Status
        bool IsEbookOnly
        long ItemsTotal
        long ShippingFee
        long Total
        long CommissionAmount
        decimal PaymentFeeRate
        long PaymentFeeAmount
        long SellerIncome
        string RefundStatus
        int Version
    }
    Payment {
        string TxnRef UK
        long Amount
        string Status
        string TransactionNo
        string RawResponse
    }
```

- Tiền dùng `long` (đồng) vì VND không có đơn vị lẻ.
- Địa chỉ snapshot ở `OrderGroup` (một đơn tổng giao về một địa chỉ); giá và mức phí snapshot ở `Order`/`OrderItem` (mục 9).
- `FeeVersion`: mỗi lần Admin lưu cấu hình phí tạo một dòng mới, có hiệu lực ngay; dòng cũ giữ làm lịch sử để đơn cũ tra được mức phí đã áp. Mục 9 đặt "% hoa hồng" trên Category; tách bảng riêng để không sửa entity Category của Thắng.
- `Product`/`Sku` nằm ở `Models/Catalog/CatalogPlaceholder.cs`. Tên file còn giữ từ lúc module sách chưa merge, nội dung hiện là entity thật (SEL-02).

## 2. Vòng đời đơn con (OrderStateMachine — mục 7 v1.1)

```mermaid
stateDiagram-v2
    [*] --> ChoThanhToan: Đặt hàng VNPay
    [*] --> ChoXacNhan: Đặt hàng COD
    ChoThanhToan --> ChoXacNhan: Thanh toán online thành công
    ChoThanhToan --> DaGiao: Thanh toán thành công, đơn ebook
    ChoThanhToan --> DaHuy: Quá 15 phút / thanh toán thất bại
    ChoXacNhan --> DangGiao: Seller xác nhận, sinh mã vận đơn
    ChoXacNhan --> DaHuy: Người mua/seller hủy, quá 48 giờ
    DangGiao --> DaGiao: Giao thành công (seller/Admin)
    DaGiao --> TraHang: Người mua yêu cầu đổi trả
    DaGiao --> HoanTat: Hết hạn đổi trả
    TraHang --> HoanTat: Admin phân xử seller đúng
    TraHang --> DaHoanTien: Chấp nhận trả hàng
    HoanTat --> [*]
    DaHuy --> [*]
    DaHoanTien --> [*]
```

| Từ | Sang | Điều kiện (mục 7) | Ai được thực hiện |
|---|---|---|---|
| Chờ thanh toán | Chờ xác nhận | Thanh toán online thành công | System |
| Chờ thanh toán | Đã giao | Thanh toán thành công với đơn ebook | System |
| Chờ thanh toán | Đã hủy | Quá 15 phút (BR-03); thanh toán thất bại (AC BUY-08) | System |
| Chờ xác nhận | Đang giao | Seller xác nhận, hệ thống sinh mã vận đơn (SEL-04) | Seller |
| Chờ xác nhận | Đã hủy | Người mua/seller hủy (BR-01, SEL-04 hết hàng), quá 48 giờ (BR-02) | Buyer, Seller, System |
| Đang giao | Đã giao | Giao thành công (seller/Admin cập nhật) | Seller, Admin |
| Đã giao | Trả hàng | Người mua yêu cầu đổi trả (BUY-11, BR-17) | Buyer |
| Đã giao | Hoàn tất | Hết hạn đổi trả (BR-08) | System (Admin bấm chạy job khi demo) |
| Trả hàng | Hoàn tất | Từ chối trả hàng (Admin phân xử seller đúng) | Admin |
| Trả hàng | Đã hoàn tiền | Chấp nhận trả hàng (seller đồng ý / Admin phân xử người mua đúng) | Seller, Admin |

Mỗi bước chuyển: kiểm tra bảng quyền → ghi mốc thời gian → `Version++` (chống ghi đè đồng thời) → thêm `OrderEvent`.
Người mua **không** tự bấm "Hoàn tất": tiền chỉ vào ví seller khi hết thời hạn đổi trả (mục 4, BR-08).
Admin (ADM-04) chỉ cập nhật trạng thái vận chuyển và phân xử đổi trả (ADM-05); không hủy đơn thay seller.

### Mốc thời gian (cấu hình được, section `Ordering`)

| Khóa | Mặc định | Quy tắc |
|---|---|---|
| `Ordering:PaymentTimeout` | `00:15:00` | BR-03, cũng là `vnp_ExpireDate` |
| `Ordering:ConfirmationTimeout` | `2.00:00:00` (48 giờ) | BR-02 |
| `Ordering:ReturnWindow` | `7.00:00:00` (7 ngày) | BR-06, BR-08 — `appsettings.Development.json` đặt `00:05:00` để demo |

Job nền của Thuận đọc các giá trị này qua `IOptions<OrderingOptions>`.

## 3. Quy tắc nghiệp vụ

| Mã | Cách hiện thực |
|---|---|
| BR-01 | Người mua chỉ tự hủy khi đơn còn *Chờ xác nhận* (nút "Hủy đơn" chỉ hiện ở trạng thái này). |
| BR-03 | Job của Thuận gọi `OrderService.CancelAsync(id, OrderActor.System, null, lý do)`; hủy luôn giải phóng tồn kho. Thanh toán thất bại → `PaymentService` tự hủy đơn và trả kho. |
| BR-04 | Trừ kho sách giấy khi tạo đơn; cộng lại khi hủy hoặc hoàn hàng thành công (*Trả hàng → Đã hoàn tiền*). Ebook không quản lý tồn kho. |
| BR-05 | Trong transaction checkout: `UPDATE Skus SET Stock = Stock - n WHERE Id = @id AND Stock >= n`. Không đủ hàng ở dòng nào → rollback toàn bộ và báo tên sách. Hai người mua cuốn cuối cùng → chỉ một người thành công. SKU có `rowversion`; UPDATE này làm `rowversion` đổi nên form sửa SKU đang mở sẽ bị báo xung đột. *Lệch nhỏ so với chữ trong BR-05 (dùng điều kiện thay vì đọc–kiểm tra–ghi với rowversion): cùng mục tiêu, không cần thử lại, chạy đúng cả trên SQLite demo.* |
| BR-07 | Hoàn toàn bộ số tiền người mua đã trả cho đơn con (MVP không xử lý phí ship hoàn). |
| BR-09 | Hoa hồng = Σ(thành tiền dòng × % thể loại), không tính trên phí ship. % thể loại: riêng → của thể loại cha → mặc định. Phí thanh toán = % × giá trị đơn con (hàng + ship), áp cho cả COD (mục 4). Thu nhập seller = Giá trị hàng − Phí hoa hồng − Phí thanh toán. Làm tròn tới đồng. |
| BR-10 | Đơn lưu % phí, số tiền phí và `FeeVersionId` lúc tạo. Lưu cấu hình phí mới không sửa bản cũ nên không hồi tố. |
| BR-16 | Có ebook trong các món đã chọn → khóa COD (giao diện và service). Ebook tách thành đơn con riêng (mục 5.5), không phí ship; thanh toán thành công → *Đã giao* ngay và gọi `IEbookLicenseService.GrantForOrderAsync`. |
| BR-17 | *Trả hàng → Đã hoàn tiền* với đơn ebook → gọi `RevokeForOrderAsync` và đánh dấu chờ hoàn tiền. |
| NFR-09 | Callback VNPay chỉ được "nhận" một lần bằng `UPDATE Payments ... WHERE Status = 'Pending'`; lần sau trả `02`. Return URL và IPN dùng chung hàm. Lưu dữ liệu phản hồi gốc (`Payment.RawResponse`, mục 10). |

Tiền COD được coi là đã thu khi đơn chuyển *Đã giao* (`PaidAt`, mục 4). Đơn đã thu tiền mà bị hủy/hoàn → `RefundStatus = Pending`, `RefundAmount = Total` rồi tác vụ nền ghi hoàn tiền và đặt `Done` (mô phỏng, mục 5.3). VNPay báo thành công sau khi đơn đã tự hủy thì vẫn ghi nhận giao dịch và chuyển sang chờ hoàn tiền.

## 4. Màn hình (wireframe)

### BUY-07 Giỏ hàng — `/Buyer/Cart`
```
┌ Giỏ hàng ─────────────────────────────────────┬─ Tóm tắt ──────────────┐
│ Shop: nhasach.phuongnam                        │ Đã chọn 2/3 sp 134.000 │
│ [x] Số đỏ  Bìa mềm · 89.000₫                   │ Phí ship tính ở bước   │
│     [ 1 ][Cập nhật]          89.000₫   [Xóa]   │ thanh toán. Mỗi shop   │
│ [x] Số đỏ  Ebook · 45.000₫   SL: 1      [Xóa]  │ một đơn; ebook tách    │
│ Shop: tiemsach.cu                              │ đơn riêng.             │
│ [ ] Vũ trụ trong vỏ hạt dẻ  (ở lại giỏ)        │ [   Thanh toán   ]     │
└────────────────────────────────────────────────┴────────────────────────┘
```
Ràng buộc: số lượng 1–99, ≤ tồn kho; ebook tối đa 1; không mua sách của shop mình; sản phẩm ngừng bán bị đánh dấu; chỉ món được chọn mới thanh toán.

### BUY-08 Checkout — `/Buyer/Checkout`
```
┌ Địa chỉ nhận hàng ──────────────┐ ┌ Sẽ tạo 2 đơn con ──────────────┐
│ Người nhận [            ]       │ │ Shop A · Sách giấy             │
│ SĐT        [            ]       │ │   Số đỏ (Bìa mềm) × 1  89.000  │
│ Địa chỉ    [            ]       │ │   Phí vận chuyển       30.000  │
│ Ghi chú    [            ]       │ │ Shop A · Ebook                 │
├ Phương thức thanh toán ─────────┤ │   Số đỏ (Ebook) × 1    45.000  │
│ ( ) COD   (khóa nếu có ebook)   │ │   Phí vận chuyển            0  │
│ ( ) VNPay (thất bại / quá 15'   │ │ Tổng thanh toán       164.000  │
│           → đơn tự hủy)         │ │ [        Đặt hàng          ]   │
└─────────────────────────────────┘ └────────────────────────────────┘
```
Form điền sẵn địa chỉ mặc định trong sổ địa chỉ (BUY-09); bấm **Chọn từ sổ địa chỉ** để đổi, hoặc sửa trực tiếp. COD → trang Đơn mua. VNPay → cổng VNPay (hoặc trang giả lập ở Development) → Return URL; thất bại → đơn hủy, trả kho.

### BUY-10 Đơn mua — `/Buyer/Orders`, `/Buyer/Orders/Details/{id}`
Tab lọc theo 8 trạng thái; mỗi thẻ là một đơn tổng gồm các đơn con (đơn ebook có nhãn "Ebook"). Chi tiết: sản phẩm, tổng tiền, lịch sử trạng thái, địa chỉ, giao dịch; nút **Hủy đơn** khi *Chờ xác nhận*; hạn yêu cầu đổi trả khi *Đã giao*. Nút yêu cầu đổi trả thuộc BUY-11 của Thuận.

### ADM-04 Đơn toàn sàn — `/Admin/Orders`
Ba ô số liệu theo khoảng ngày: GMV (đơn hoàn tất), số đơn con / hoàn tất, doanh thu sàn và take rate. Lọc theo mã đơn/email người mua hoặc bán, trạng thái, phương thức, ngày; phân trang 20. Chi tiết: snapshot phí, phân bổ tiền, lịch sử, đơn con cùng đơn tổng; nút thao tác lấy từ `OrderStateMachine.NextStates(status, Admin)`: *Cập nhật đã giao* và hai nút phân xử khi *Trả hàng*.

### ADM-06 Cấu hình phí — `/Admin/Fees`
Form điền sẵn mức đang áp dụng: hoa hồng mặc định (0–50%), phí thanh toán (0–10%, cho cả VNPay và COD), % hoa hồng từng thể loại (để trống = kế thừa). Lưu → áp dụng ngay cho đơn mới. Bên dưới là bảng lịch sử các lần lưu. Mặc định khi chưa lưu lần nào: hoa hồng 5%, phí thanh toán 2% (mục 4: 5–8%, 1–3%).

## 5. VNPay sandbox

| Mục | Giá trị |
|---|---|
| Cấu hình | `VnPay:TmnCode`, `VnPay:HashSecret` qua user-secrets/biến môi trường (không commit) |
| Return URL | `GET /Buyer/Payment/VnPayReturn` |
| IPN URL (khai báo trên cổng merchant) | `GET /Buyer/Payment/VnPayIpn` → `{"RspCode":"00","Message":"Confirm Success"}` |
| Mã IPN | 00 đã xử lý · 01 không thấy giao dịch · 02 đã xử lý trước đó · 04 sai số tiền · 97 sai chữ ký · 99 lỗi khác |
| Chữ ký | HMAC-SHA512 trên chuỗi tham số `vnp_*` sắp xếp theo khóa, URL-encode |
| Giao dịch | `vnp_TxnRef = <mã đơn tổng>P1`, một lần thanh toán cho cả đơn tổng; hết hạn sau `Ordering:PaymentTimeout`; `vnp_IpAddr` luôn IPv4 |

```powershell
dotnet user-secrets set "VnPay:TmnCode" "<mã sandbox>" --project src/BookHaven.Web
dotnet user-secrets set "VnPay:HashSecret" "<secret sandbox>" --project src/BookHaven.Web
```

Chưa cấu hình ở Development → trang giả lập `/Buyer/Payment/Simulator` (ký bằng khóa ngẫu nhiên mỗi lần chạy). Production luôn tắt giả lập.

## 6. Giao tiếp với module khác

| Thành phần | Chiều | Ghi chú |
|---|---|---|
| `OrderStateMachine`, `OrderService.TransitionAsync/CancelAsync` | Quý → Thuận, Tài | Không gán `Order.Status` trực tiếp. Thuận: SEL-04 (gọi `IShippingService` sinh mã vận đơn rồi `TransitionAsync(id, Shipping, Seller, ...)`; *Đã giao*), BUY-11/SEL-05/ADM-05 (*Trả hàng* → *Hoàn tất*/*Đã hoàn tiền*), job tự hủy/tự hoàn tất đọc `OrderingOptions`. Tài: BUY-12 chỉ cho đánh giá khi đơn *Đã giao*/*Hoàn tất*. |
| `IFeeService.GetScheduleAsync(at)`, `FeeCalculator` | Quý → Thuận | Thu nhập seller đã snapshot ở `Order.SellerIncome`. |
| `IOrderStatisticsService` | Quý → Tài | GMV (đơn hoàn tất), tổng số đơn con, doanh thu sàn, take rate cho ADM-11; "số seller" do `DashboardService` đếm theo shop đã duyệt. |
| `Order.RefundStatus/RefundAmount` | Quý → Thuận | Thuận ghi hoàn tiền vào ledger rồi đặt `Done`. |
| `INotificationService` | Hiệp → Quý | `Services/Accounts/NotificationService.cs`. `OrderPlacedAsync` = thông báo web và email xác nhận đặt hàng; `OrderStatusChangedAsync` = thông báo trên web (BUY-13). |
| `IShippingService.QuoteFee` | Thuận → Quý | `Services/Finance/ShippingService.cs`: phí cố định 30.000₫/đơn sách giấy, 0₫ cho ebook. |
| `IEbookLicenseService` | Thuận → Quý | `Services/Catalog/EbookLicenseService.cs`. Quý gọi `GrantForOrderAsync` khi đơn ebook thanh toán xong, `RevokeForOrderAsync` khi đơn ebook đã trả tiền bị hủy/hoàn tiền. |

Ba interface trên đều đã có bản thật. Các lớp `Fake*` trong `Services/Integration/ModuleContracts.cs` chỉ được đăng ký bằng `TryAdd`, nên app không dùng tới khi module thật đã đăng ký.

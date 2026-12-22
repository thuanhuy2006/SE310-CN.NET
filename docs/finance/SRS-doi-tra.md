# SRS — Đổi trả, Hoàn tiền & Xử lý tranh chấp

Phụ trách: **Hồ Huy Thuận (24521735)**
Yêu cầu: **BUY-11** (Yêu cầu đổi trả), **SEL-05** (Xử lý đổi trả), **ADM-05** (Xử lý tranh chấp) · BR-04, BR-06, BR-07, BR-08, BR-17 · NFR-06, NFR-09
Nhánh thực hiện (stacked):
1. `feature/BUY-11-return-request`
2. `feature/SEL-05-return-handling`
3. `feature/ADM-05-disputes`

Căn cứ: *BookHaven — Requirements & BA (MVP)* **v1.1** (mục 4, 5.3, 5.5, 6.1–6.3, 7, 8) và phân công nhóm.

---

## 1. Quy tắc nghiệp vụ áp dụng

Quy trình đổi trả và hoàn tiền áp dụng trên **đơn con (`Order`)** ở trạng thái **Đã giao (`Delivered`)**.

| Mã | Quy tắc | Áp dụng trong module Đổi trả |
|---|---|---|
| **BR-04** | Tồn kho | Khi hoàn hàng thành công (seller đồng ý hoặc Admin phân xử người mua đúng), cộng lại tồn kho cho các dòng sách giấy (`BookFormat.Physical`); ebook không quản lý tồn kho. |
| **BR-06** | Thời hạn đổi trả | Trong vòng `OrderingOptions.ReturnWindow` (mặc định **7 ngày**, cấu hình được để demo vài phút) kể từ `Order.DeliveredAt`. Quá thời hạn → từ chối tạo yêu cầu. |
| **BR-07** | Điều kiện đổi trả sách giấy | Chỉ chấp nhận lỗi do seller (`WrongItem`, `Damaged`, `Counterfeit`, `Other`); **không hỗ trợ đổi ý**. MVP không xử lý phí ship hoàn hàng và không xử lý vận đơn hoàn về seller; hoàn tiền ghi nhận bằng trạng thái `Đã hoàn tiền` (mô phỏng). |
| **BR-08** | Hoàn tất & ghi có ví | Khi Admin phân xử **seller đúng** (`DisputeDecision.SellerWins`), yêu cầu đổi trả chuyển `AdminRejected`, đơn chuyển **Hoàn tất (`Completed`)** và gọi `IWalletService.CreditCompletedOrderAsync` để ghi có vào ví seller đúng 1 lần. |
| **BR-17** | Khiếu nại ebook | Ebook **không hỗ trợ trả hàng vì đổi ý**; chỉ cho phép khiếu nại trong `ReturnWindow` (7 ngày kể từ khi cấp quyền / `DeliveredAt`) với `ReasonCategory` là `EbookCorruptFile` hoặc `EbookWrongContent`. Nếu chấp nhận → thu hồi quyền đọc (`IEbookLicenseService.RevokeForOrderAsync`) và hoàn tiền. |
| **NFR-09** | Toàn vẹn tài chính | Cập nhật `Order`, `ReturnRequest`, tồn kho và `LedgerEntry`/`SellerWallet` trong **transaction**, đảm bảo **idempotent** (không hoàn tiền 2 lần, không cộng tồn kho 2 lần, không ghi có ví 2 lần). |

---

## 2. Vòng đời `ReturnRequest` & liên kết `OrderStateMachine`

Entity `ReturnRequest` (định nghĩa ở `Models/Finance/FinanceModels.cs`, ràng buộc unique trên `OrderId` — mỗi đơn con tối đa 1 yêu cầu):

```mermaid
stateDiagram-v2
    [*] --> PendingSeller: BUY-11 Người mua gửi yêu cầu\n(Order: Delivered -> ReturnRequested)
    PendingSeller --> ApprovedRefund: SEL-05 Seller đồng ý\n(Order: ReturnRequested -> Refunded\n+ RecordRefund + Trả tồn kho / Thu hồi ebook)
    PendingSeller --> SellerRejected: SEL-05 Seller từ chối kèm lý do\n(Order giữ ReturnRequested, chờ Admin)
    PendingSeller --> ApprovedRefund: ADM-05 Quá hạn phản hồi, Admin xử BuyerWins
    PendingSeller --> AdminRejected: ADM-05 Quá hạn phản hồi, Admin xử SellerWins
    SellerRejected --> ApprovedRefund: ADM-05 Admin xử BuyerWins\n(Order: ReturnRequested -> Refunded\n+ RecordRefund + Trả tồn kho / Thu hồi ebook)
    SellerRejected --> AdminRejected: ADM-05 Admin xử SellerWins\n(Order: ReturnRequested -> Completed\n+ CreditCompletedOrderAsync)
    ApprovedRefund --> [*]
    AdminRejected --> [*]
```

---

## 3. Chi tiết màn hình & Controller

### 3.1 BUY-11 — Yêu cầu đổi trả (`Areas/Buyer/Controllers/ReturnsController`)
- Phân quyền: `[Area("Buyer"), Authorize]`, kiểm tra `order.Group.BuyerId == CurrentUserId`.
- `GET /Buyer/Returns`: Danh sách đơn `Đã giao` còn hạn gửi yêu cầu + danh sách yêu cầu đã gửi của người mua.
- `GET /Buyer/Returns/Create?orderId={id}`: Form gửi yêu cầu tự phân biệt sách giấy (`WrongItem`, `Damaged`, `Counterfeit`, `Other`) và ebook (`EbookCorruptFile`, `EbookWrongContent`).
- `POST /Buyer/Returns/Create` (`[ValidateAntiForgeryToken]`): Kiểm tra quyền, trạng thái `Delivered`, thời hạn `ReturnWindow`, chưa trùng yêu cầu, lý do hợp lệ theo BR-07/BR-17, lưu ảnh an toàn, tạo `ReturnRequest` và chuyển đơn `Delivered -> ReturnRequested` qua `OrderStateMachine`.
- `GET /Buyer/Returns/Details/{id}`: Xem chi tiết yêu cầu, ảnh bằng chứng, phản hồi seller, kết quả phân xử Admin.
- `GET /Buyer/Returns/Evidence/{id}?file={key}`: Trả ảnh bằng chứng có kiểm tra quyền (`BuyerId`, `SellerId`, hoặc role `Admin`), kèm header `X-Content-Type-Options: nosniff`.

### 3.2 SEL-05 — Seller xử lý đổi trả (`Areas/Seller/Controllers/ReturnsController`)
- Phân quyền: `[Area("Seller"), Authorize(Roles = "Seller")]`, kiểm tra `request.SellerId == CurrentUserId`.
- `GET /Seller/Returns`: Danh sách yêu cầu đổi trả của shop, lọc theo `ReturnRequestStatus`.
- `GET /Seller/Returns/Details/{id}`: Chi tiết đơn, lý do, ảnh bằng chứng, form Đồng ý / Từ chối.
- `POST /Seller/Returns/Approve/{id}` (`[ValidateAntiForgeryToken]`): Chuyển `ReturnRequest -> ApprovedRefund`, đơn `ReturnRequested -> Refunded` qua `OrderStateMachine`, cộng tồn kho sách giấy (BR-04), ghi nhận `RefundStatus = Done`, gọi `IWalletService.RecordRefundAsync`, thu hồi quyền ebook (BR-17) nếu là đơn ebook.
- `POST /Seller/Returns/Reject/{id}` (`[ValidateAntiForgeryToken]`): Bắt buộc lý do từ chối; chuyển `ReturnRequest -> SellerRejected` để Admin phân xử.

### 3.3 ADM-05 — Admin phân xử tranh chấp (`Areas/Admin/Controllers/DisputesController`)
- Phân quyền: `[Area("Admin"), Authorize(Roles = "Admin")]`.
- `GET /Admin/Disputes`: Danh sách tranh chấp (`SellerRejected` hoặc `PendingSeller` quá hạn `Ordering:ReturnResponseTimeout`, mặc định 48 giờ, và các vụ đã phân xử). Trang Đơn hàng toàn sàn không đổi trạng thái đơn *Trả hàng*, chỉ dẫn sang đây.
- `GET /Admin/Disputes/Details/{id}`: Xem bằng chứng hai phía và form quyết định.
- `POST /Admin/Disputes/Resolve/{id}` (`[ValidateAntiForgeryToken]`):
  - `BuyerWins`: chuyển `ApprovedRefund`, đơn `ReturnRequested -> Refunded`, cộng tồn kho / thu hồi ebook, ghi `RecordRefundAsync`.
  - `SellerWins`: chuyển `AdminRejected`, đơn `ReturnRequested -> Completed`, gọi `IWalletService.CreditCompletedOrderAsync(orderId)` trong cùng transaction.

---

## 4. Lưu trữ ảnh bằng chứng an toàn (NFR-06)

- Lưu ngoài `wwwroot` tại `App_Data/return-evidence` (cấu hình được qua `ReturnEvidence:StorageRoot`).
- Giới hạn định dạng: `.jpg`, `.jpeg`, `.png`, `.webp` — kiểm tra phần mở rộng, MIME type và **magic bytes** đầu tệp.
- Giới hạn dung lượng: tối đa **5 MB/ảnh**, **1–5 ảnh/yêu cầu**.
- Tên tệp ngẫu nhiên (`Guid.NewGuid().ToString("N") + ext`), chặn path traversal khi đọc/xóa.
- Kiểm soát truy cập: chỉ `request.BuyerId`, `request.SellerId`, hoặc role `Admin` xem được qua action `Evidence`.

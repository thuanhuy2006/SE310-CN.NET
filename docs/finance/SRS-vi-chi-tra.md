# SRS — Ví Seller, Sao kê Doanh thu & Chi trả

Phụ trách: **Hồ Huy Thuận (24521735)**  
Yêu cầu: **SEL-06**, **ADM-07** · **BR-08**, **BR-09**, **BR-10** · **NFR-06**, **NFR-08**, **NFR-09**  
Nhánh: `feature/SEL-06-wallet` → `feature/ADM-07-payouts` (nền: `feature/SEL-06-finance-foundation`)  
Căn cứ: *BookHaven — Requirements & BA (MVP)* **v1.1** (mục 4, 5.4, 6.2, 6.3, 6.4, 7, 8, 9).

---

## 1. Dòng tiền & Công thức tính thu nhập

Sàn thu hộ 100% tiền hàng và giữ lại cho đến khi đơn con chuyển sang trạng thái **Hoàn tất** (`Completed`, tức đã giao và hết thời hạn đổi trả hoặc khiếu nại bị từ chối theo BR-08).

- **Công thức thu nhập seller cho mỗi đơn con** (mục 4, BR-09):
  $$\text{Thu nhập seller} = \text{Giá trị hàng} - \text{Phí hoa hồng} - \text{Phí thanh toán}$$
  - Phí vận chuyển (`ShippingFee`) do người mua trả, **không** tính vào giá trị hàng và **không** tính vào thu nhập seller.
  - Đơn ebook không có phí vận chuyển, không hỗ trợ COD; áp dụng cùng công thức.
  - Toàn bộ mức phí sử dụng **snapshot lưu trong đơn (`Order`) tại thời điểm đặt hàng** (BR-10), không tính lại theo biểu phí hiện hành khi Admin thay đổi cấu hình phí sau này.
  - Tiền tệ tính theo đồng Việt Nam (`long`, đơn vị VNĐ, không có phần lẻ).
- **Tính toán dùng chung**: sử dụng `SellerIncomeCalculator` từ phân hệ nền (`feature/SEL-06-finance-foundation`).
- **Chi trả mô phỏng**: việc chi trả chỉ cập nhật trạng thái và ghi nhận trên hệ thống (ví + sổ cái), **không** tích hợp chuyển khoản ngân hàng thật.

---

## 2. Dữ liệu sử dụng

Các thực thể tài chính được định nghĩa ở nhánh nền `feature/SEL-06-finance-foundation`:

| Thực thể | Vai trò trong SEL-06 / ADM-07 |
|---|---|
| `Order` (của Quý) | Nguồn sao kê từng đơn: mã đơn, `SellerId`, trạng thái, `ItemsTotal`, `ShippingFee`, `CommissionAmount`, `PaymentFeeRate`, `PaymentFeeAmount`, `SellerIncome`, `FeeVersionId`, các mốc thời gian. |
| `SellerWallet` | Lưu `AvailableBalance` (số dư khả dụng), `TotalEarned` (tổng thu nhập đã ghi có), `TotalWithdrawn` (tổng đã chi trả) kèm `Version` (concurrency token) chống xung đột cập nhật đồng thời. |
| `LedgerEntry` | Sổ cái bất biến (không sửa/xóa, NFR-09): mỗi biến động số dư ghi 1 dòng (`Revenue`/`CommissionFee`/`PaymentFee`/`Refund`/`Payout`), số tiền (+/−), `BalanceAfter`, `IdempotencyKey` (unique), tham chiếu `OrderId` hoặc `PayoutId`, `CreatedAt`. |
| `Payout` | Yêu cầu rút tiền của seller: `SellerId`, `Amount`, `Status` (`Pending` / `Paid` / `Rejected` — Chờ duyệt / Đã chi trả / Từ chối), `BankAccountInfo`, `Note`, `RejectionReason`, `ApprovedBy`, `RequestedAt`, `ProcessedAt`, `Version`. |

---

## 3. Quy tắc nghiệp vụ & Toàn vẹn tài chính

1. **BR-08 (Thời điểm ghi có)**: Tiền chỉ vào số dư khả dụng khi đơn con chuyển sang `Completed`. Sao kê hiển thị rõ trạng thái đơn để seller phân biệt đơn đã hoàn tất (đã ghi có) với đơn đang xử lý/đã hủy/đã hoàn tiền.
2. **BR-09 & BR-10 (Phí snapshot)**: Mọi phép tính sao kê và kiểm tra số liệu thu nhập đều dựa trên snapshot phí trong `Order` thông qua `SellerIncomeCalculator`; phí ship không ảnh hưởng thu nhập seller.
3. **NFR-09 (Toàn vẹn giao dịch & bất biến sổ cái)**:
   - Khi Admin duyệt chi trả, việc cập nhật trạng thái `Payout` → `Paid`, trừ `SellerWallet.AvailableBalance` và ghi `LedgerEntry` loại chi trả diễn ra **trong cùng một database transaction** qua `IWalletService.DebitPayoutAsync`.
   - `LedgerEntry` là bất biến (append-only), không cung cấp chức năng sửa hoặc xóa.
   - Chặn duyệt 2 lần (idempotent / kiểm tra trạng thái `Pending` + concurrency token): gọi duyệt lại cùng yêu cầu đã duyệt hoặc đã từ chối sẽ bị từ chối và **không** trừ số dư lần 2.
4. **Ràng buộc số dư khả dụng (Acceptance ADM-07)**:
   - Số tiền yêu cầu rút phải `> 0` và `<= AvailableBalance` tại thời điểm tạo yêu cầu; vượt quá sẽ bị từ chối kèm thông báo lỗi rõ ràng (nêu rõ số dư khả dụng hiện có).
   - Khi Admin duyệt, hệ thống kiểm tra lại số dư khả dụng thực tế (trường hợp seller tạo nhiều yêu cầu chờ duyệt mà tổng vượt số dư, hoặc có điều chỉnh hoàn tiền sau khi tạo yêu cầu); nếu không đủ số dư, chặn duyệt và báo lỗi rõ ràng.
5. **Phân quyền & Cô lập dữ liệu (NFR-06, NFR-08)**:
   - Seller (`/Seller/Finance`) chỉ xem được ví, sao kê đơn, lịch sử ledger và lịch sử rút tiền của chính shop mình (`SellerId == currentUserId`).
   - Admin (`/Admin/Payouts`) yêu cầu vai trò `Admin`.
   - Mọi hành động thay đổi dữ liệu (`POST`) đều bắt buộc `[ValidateAntiForgeryToken]`.

---

## 4. Đặc tả màn hình & Hành động

### 4.1. SEL-06 — Seller Center: Tài chính & Ví (`/Seller/Finance`)

- **Phân quyền**: `[Area("Seller"), Authorize(Roles = "Seller")]`
- **Giao diện chính (`GET /Seller/Finance`)**:
  1. **Thẻ tổng quan số dư**:
     - Số dư khả dụng hiện tại (`AvailableBalance`).
     - Tổng tiền đang chờ duyệt rút (tổng các `Payout` trạng thái `Pending`).
     - Tổng thu nhập từ các đơn đã hoàn tất và tổng tiền đã chi trả.
  2. **Form tạo yêu cầu rút tiền (`POST /Seller/Finance/RequestPayout`)**:
     - Trường nhập: Số tiền muốn rút (VNĐ, số nguyên dương), Ghi chú (tùy chọn, tối đa 500 ký tự).
     - Validation:
       - Số tiền `<= 0` → báo lỗi `"Số tiền rút phải lớn hơn 0 đ."`
       - Số tiền `> AvailableBalance` → báo lỗi `"Số tiền yêu cầu rút vượt quá số dư khả dụng (<số dư> đ)."`
       - Hợp lệ → tạo bản ghi `Payout` ở trạng thái `Chờ duyệt`, redirect về `/Seller/Finance` với thông báo thành công.
  3. **Bảng sao kê từng đơn hàng** (mới nhất trước, hỗ trợ lọc theo trạng thái đơn):
     - Cột: Mã đơn, Ngày đặt, Trạng thái, Giá trị hàng (`ItemsTotal`), Phí hoa hồng (`CommissionAmount`), Phí thanh toán (`PaymentFeeAmount` + `%`), Thu nhập seller (`SellerIncomeCalculator`), Ghi chú (đã ghi có ví / chưa).
  4. **Bảng lịch sử sổ cái (`LedgerEntry`)**:
     - Cột: Thời gian, Loại giao dịch, Tham chiếu (mã đơn / mã yêu cầu rút), Số tiền (+/−), Ghi chú.
  5. **Bảng lịch sử chi trả (`Payout`)**:
     - Cột: Mã yêu cầu, Ngày tạo, Số tiền, Trạng thái (`Chờ duyệt` / `Đã chi trả` / `Từ chối`), Thời gian xử lý, Lý do từ chối / Ghi chú.

### 4.2. ADM-07 — Admin: Quản lý Chi trả cho Seller (`/Admin/Payouts`)

- **Phân quyền**: `[Area("Admin"), Authorize(Roles = "Admin")]`
- **Danh sách yêu cầu rút tiền (`GET /Admin/Payouts`)**:
  - Bộ lọc trạng thái: Tất cả / Chờ duyệt / Đã chi trả / Từ chối (mặc định hiển thị tất cả hoặc ưu tiên Chờ duyệt lên đầu).
  - Bảng hiển thị: Mã yêu cầu, Seller (tên/email), Số tiền yêu cầu, Số dư khả dụng hiện tại của seller, Ngày tạo, Trạng thái, Người duyệt & Thời gian xử lý, Lý do/Ghi chú, Thao tác.
- **Duyệt chi trả (`POST /Admin/Payouts/Approve/{id}`)**:
  - Chỉ cho phép khi yêu cầu đang ở trạng thái `Chờ duyệt`.
  - Gọi `IWalletService.DebitPayoutAsync` trong transaction: kiểm tra lại số dư khả dụng đủ → trừ số dư ví → ghi `LedgerEntry` chi trả (âm) → cập nhật `Payout` sang `Đã chi trả`, lưu `ReviewedBy` = Admin hiện tại và thời gian xử lý.
  - Nếu yêu cầu đã được xử lý trước đó hoặc số dư khả dụng không còn đủ → không thay đổi số dư, trả thông báo lỗi rõ ràng.
- **Từ chối yêu cầu (`POST /Admin/Payouts/Reject/{id}`)**:
  - Bắt buộc nhập lý do từ chối (không để trống, tối đa 500 ký tự).
  - Chỉ cho phép khi yêu cầu đang ở trạng thái `Chờ duyệt`.
  - Cập nhật trạng thái `Từ chối`, lưu lý do, `ReviewedBy`, thời gian xử lý; **không** thay đổi số dư ví và không ghi ledger.

---

## 5. Acceptance Criteria & Kiểm thử tự động

- **AC-01 (SEL-06 / ADM-07)**: Yêu cầu rút tiền vượt số dư khả dụng → bị từ chối, báo lỗi rõ ràng, không tạo `Payout`.
- **AC-02 (ADM-07)**: Admin duyệt yêu cầu hợp lệ → trạng thái chuyển `Đã chi trả`, số dư khả dụng giảm đúng bằng số tiền rút, có đúng 1 `LedgerEntry` chi trả tương ứng.
- **AC-03 (NFR-09)**: Duyệt lại yêu cầu đã `Đã chi trả` → bị chặn, số dư không bị trừ lần 2, không phát sinh thêm `LedgerEntry`.
- **AC-04 (NFR-09)**: Duyệt yêu cầu khi số dư khả dụng thực tế đã nhỏ hơn số tiền yêu cầu → bị chặn, báo lỗi rõ, số dư giữ nguyên.
- **AC-05 (ADM-07)**: Admin từ chối yêu cầu không có lý do → bị chặn; có lý do → chuyển `Từ chối`, số dư không đổi.
- **AC-06 (BR-09 / BR-10)**: Công thức thu nhập kiểm chứng với nhiều mức phí snapshot khác nhau (thể loại có % riêng, % mặc định, đơn ebook không ship, đơn sách giấy có ship).
- **AC-07 (NFR-08)**: Seller A không thể xem sao kê/ledger/payout của Seller B.

Chi tiết kịch bản kiểm thử xem tại `docs/finance/test-case-chi-tra.md` và bộ kiểm thử tự động `tests/BookHaven.Finance.Checks/WalletChecks.cs`.

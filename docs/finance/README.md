# Module Vận chuyển, Đổi trả & Tài chính (Thuận)

Tài liệu nền tảng cho phần xử lý đơn (SEL-04), đổi trả/khiếu nại (BUY-11, SEL-05, ADM-05), ví seller & chi trả (SEL-06, ADM-07) trên nhánh nền `feature/SEL-06-finance-foundation`.

## 1. Thực thể CSDL (`Models/Finance/FinanceModels.cs`, `Data/ApplicationDbContext.Finance.cs`)

Migration SQL Server duy nhất của cụm: `AddFinance`. SQLite dev tự tạo schema qua `EnsureCreatedAsync()`.

- **Shipment / ShipmentEvent**: vận đơn giả lập gắn 1-1 với đơn con sách giấy (`OrderId` unique, `TrackingCode` unique), lưu `CodAmount`, `Status` (`Created`, `InTransit`, `Delivered`, `Cancelled`) và lịch sử `ShipmentEvent`.
- **ReturnRequest**: yêu cầu đổi trả sách giấy hoặc khiếu nại ebook (`OrderId` unique, `IsEbookComplaint`, `ReasonCategory`, `Reason`, `EvidenceImagePaths`, `Status`: `PendingSeller`/`SellerRejected`/`ApprovedRefund`/`AdminRejected`, `RefundAmount`, kết quả phân xử `AdminDecision`: `BuyerWins`/`SellerWins`, `Version` concurrency token).
- **SellerWallet**: ví seller (`SellerId` là khóa chính, `AvailableBalance >= 0`, `TotalEarned`, `TotalWithdrawn`, `Version` concurrency token).
- **LedgerEntry**: giao dịch ví bất biến (NFR-09), `Type` (`Revenue`, `CommissionFee`, `PaymentFee`, `Refund`, `Payout`), `Amount` (+/−), `BalanceAfter`, `IdempotencyKey` (unique index chống ghi trùng theo đơn/payout và loại).
- **Payout**: yêu cầu rút tiền (`Amount > 0`, `Status`: `Pending`/`Paid`/`Rejected`, `ApprovedBy`, `RejectionReason`, `RequestedAt`, `ProcessedAt`, `Version` concurrency token).

## 2. Giao diện & dịch vụ nền (`Services/Finance/`)

- **`ShippingService`** (`Services/Finance/ShippingService.cs`): thay thế `FakeShippingService` cho `IShippingService` (giữ nguyên chữ ký `QuoteFee(string sellerId, bool hasPhysicalItems)` của Quý, phí cố định 30.000 ₫ cho sách giấy, 0 ₫ cho ebook).
- **`IShipmentService`** (`Services/Finance/ShippingService.cs`):
  - `CreateForOrderAsync(int orderId, string actorId, OrderActor actor = OrderActor.Seller, string? note = null, CancellationToken ct = default)`
  - `UpdateStatusAsync(int orderId, ShipmentStatus status, OrderActor actor, string? actorId, string? note = null, CancellationToken ct = default)`
  - `GetByOrderIdAsync(int orderId, CancellationToken ct = default)`
- **`SellerIncomeCalculator`** (`Services/Finance/SellerIncomeCalculator.cs`):
  - `Calculate(Order order)` / `Calculate(long itemsTotal, long commissionAmount, long paymentFeeAmount)` / `CalculateFromRates(long itemsTotal, decimal commissionPercent, decimal paymentFeePercent)`
  - Công thức BR-09/BR-10: `SellerIncome = ItemsTotal − CommissionAmount − PaymentFeeAmount` (không tính `ShippingFee`).
- **`IWalletService`** (`Services/Finance/WalletService.cs`): mọi thao tác ghi `LedgerEntry` + cập nhật `SellerWallet` trong **cùng transaction** (NFR-09) và **idempotent**:
  - `GetOrCreateWalletAsync(string sellerId, CancellationToken ct = default)`
  - `CreditCompletedOrderAsync(int orderId, CancellationToken ct = default)`
  - `DebitPayoutAsync(int payoutId, string adminId, CancellationToken ct = default)`
  - `RecordRefundAsync(int orderId, long refundAmount, string? reason = null, CancellationToken ct = default)`

## 3. Khung mở rộng DI song song

`FinanceServiceCollectionExtensions.AddFulfillmentModule()` (gọi trong `Program.cs`) đăng ký lõi nền và gọi 3 file tách biệt để các nhánh tính năng không xung đột:
- `FinanceOrdersRegistration.cs` (`AddFinanceOrders`) — SEL-04 & BackgroundService
- `FinanceReturnsRegistration.cs` (`AddFinanceReturns`) — BUY-11, SEL-05, ADM-05
- `FinanceWalletRegistration.cs` (`AddFinanceWallet`) — SEL-06, ADM-07

## 4. Kiểm tra

```powershell
dotnet build BookHaven.sln
dotnet run --project tests/BookHaven.Finance.Checks
dotnet run --project tests/BookHaven.Orders.Checks
```

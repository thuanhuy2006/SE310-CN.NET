# Test Case — Ví Seller, Sao kê Doanh thu & Chi trả

Phụ trách: **Hồ Huy Thuận (24521735)**  
Yêu cầu: **SEL-06**, **ADM-07** · **BR-08**, **BR-09**, **BR-10** · **NFR-06**, **NFR-08**, **NFR-09**  
Kiểm thử tự động: `tests/BookHaven.Finance.Checks/WalletChecks.cs` (`dotnet run --project tests/BookHaven.Finance.Checks`)

| Mã TC | Yêu cầu / Rule | Kịch bản kiểm thử | Kết quả mong đợi | Tự động |
|---|---|---|---|---|
| TC-W01 | BR-09, Mục 4 | Tính thu nhập seller với mức mặc định (5% hoa hồng, 2% phí thanh toán) trên đơn 250.000 ₫ + phí ship 30.000 ₫ | Hoa hồng = 12.500 ₫, phí thanh toán = 5.000 ₫, thu nhập = 232.500 ₫; phí ship không ảnh hưởng thu nhập | ✔ |
| TC-W02 | BR-09, BR-10 | Tính thu nhập với mức hoa hồng riêng theo thể loại (8% hoa hồng, 2,5% phí thanh toán) trên đơn 300.000 ₫ | Hoa hồng = 24.000 ₫, phí thanh toán = 7.500 ₫, thu nhập = 268.500 ₫ | ✔ |
| TC-W03 | BR-09 | Tính thu nhập với phần trăm lẻ (333.333 ₫ × 6,5% / 1,5%) | Làm tròn nửa đồng lên (`AwayFromZero`): hoa hồng = 21.667 ₫, phí thanh toán = 5.000 ₫, thu nhập = 306.666 ₫ | ✔ |
| TC-W04 | BR-09 | Tính thu nhập với mức 0% hoa hồng, 0% phí thanh toán | Thu nhập = 100% giá trị hàng | ✔ |
| TC-W05 | BR-10, Mục 5.5 | Đơn ebook không phí ship và đơn sách giấy có phí ship dùng snapshot phí trong `Order` | `SellerIncomeCalculator.Calculate(order)` dùng đúng snapshot của từng đơn, bỏ qua `ShippingFee` | ✔ |
| TC-W06 | SEL-06, NFR-08 | Seller A mở `/Seller/Finance` khi hệ thống có cả dữ liệu của Seller B | Seller A chỉ thấy số dư, sao kê đơn, ledger và yêu cầu rút tiền của shop mình; không thấy dữ liệu Seller B | ✔ + thủ công |
| TC-W07 | SEL-06, BR-08 | Seller xem sao kê gồm đơn `Hoàn tất` (đã ghi có) và đơn `Đã giao` (chưa ghi có) | Đơn `Hoàn tất` hiển thị "Đã ghi có", đơn `Đã giao` hiển thị "Chưa ghi có"; lọc theo trạng thái đơn hoạt động đúng | ✔ + thủ công |
| TC-W08 | SEL-06, AC ADM-07 | Seller tạo yêu cầu rút tiền `<= 0` hoặc vượt quá số dư khả dụng (VD: 180.001 ₫ khi số dư 180.000 ₫) | Bị từ chối (`ValidationException`), hiển thị thông báo lỗi rõ số dư khả dụng, không tạo bản ghi `Payout` | ✔ + thủ công |
| TC-W09 | SEL-06 | Seller tạo yêu cầu rút 100.000 ₫ khi số dư khả dụng 180.000 ₫ | Tạo `Payout` trạng thái `Chờ duyệt`, hiển thị trong lịch sử rút tiền, số dư khả dụng vẫn giữ 180.000 ₫ cho tới khi Admin duyệt | ✔ + thủ công |
| TC-W10 | ADM-07, NFR-09 | Admin duyệt yêu cầu rút 100.000 ₫ đang `Chờ duyệt` | `Payout` chuyển `Đã chi trả` (lưu `ApprovedBy`, `ProcessedAt`), `AvailableBalance` giảm còn 80.000 ₫, `TotalWithdrawn` tăng 100.000 ₫, ghi 1 dòng `LedgerEntry` (`Payout`, `-100.000`, `BalanceAfter = 80.000`) trong cùng transaction | ✔ + thủ công |
| TC-W11 | ADM-07, NFR-09 | Admin bấm duyệt lại lần 2 cùng yêu cầu đã `Đã chi trả` | Bị chặn, báo lỗi rõ ràng, số dư ví không giảm lần 2, không phát sinh thêm `LedgerEntry` | ✔ + thủ công |
| TC-W12 | ADM-07, NFR-09 | Seller tạo 2 yêu cầu rút 100.000 ₫ khi số dư 180.000 ₫; Admin duyệt yêu cầu 1 (số dư còn 80.000 ₫), rồi duyệt yêu cầu 2 | Yêu cầu 2 bị chặn vì số dư khả dụng không đủ, báo lỗi rõ, yêu cầu 2 vẫn `Chờ duyệt`, số dư giữ nguyên 80.000 ₫ | ✔ + thủ công |
| TC-W13 | ADM-07 | Admin từ chối yêu cầu rút tiền nhưng bỏ trống lý do | Bị chặn, yêu cầu nhập lý do từ chối | ✔ + thủ công |
| TC-W14 | ADM-07 | Admin từ chối yêu cầu rút tiền kèm lý do hợp lệ | Trạng thái chuyển `Từ chối`, lưu lý do + `ApprovedBy` + `ProcessedAt`, số dư ví không đổi, không ghi ledger; thử duyệt yêu cầu đã từ chối bị chặn | ✔ + thủ công |
| TC-W15 | NFR-06, ADM-10 | Chưa đăng nhập hoặc tài khoản Buyer truy cập `/Seller/Finance` hoặc `/Admin/Payouts`; POST thiếu Anti-Forgery Token | Chuyển hướng đăng nhập / AccessDenied; POST thiếu token bị từ chối (400) | thủ công |

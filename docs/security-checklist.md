# Rà soát bảo mật (NFR-05, NFR-06, NFR-08, NFR-12)

- **Ngày rà soát:** 10/12/2026, trên nhánh `develop` commit `2ae5448` cộng nhánh `feature/NFR-12-trang-loi`.
- **Cách làm:** đọc code thật, rồi chạy app Development (SQLite, dữ liệu demo) và gửi request HTTP bằng 4 tài khoản test: 2 người mua, 2 người bán. Mỗi mục ghi cách kiểm tra và kết quả.
- **Kết luận:** đạt hết các mục bắt buộc. Có 3 việc nên làm thêm, xem cuối file. Chúng không chặn demo.

## 1. Chống CSRF (NFR-06)

| Kiểm tra | Cách làm | Kết quả |
|---|---|---|
| Mọi POST của MVC có token | `Program.cs` thêm `AutoValidateAntiforgeryTokenAttribute` toàn cục. Tìm `IgnoreAntiforgeryToken` trong `Areas/`, `Controllers/` | **Đạt.** Chỉ 3 chỗ bỏ kiểm tra, đều hợp lý: `Buyer/PaymentController.VnPayIpn` (GET, VNPay gọi máy-máy, có kiểm tra chữ ký HMAC-SHA512) và 2 action trang lỗi `Home/Error`, `Home/HttpStatus` (chỉ hiển thị, không đổi dữ liệu) |
| Razor Pages (Đăng nhập, Đăng ký...) | Razor Pages tự kiểm tra token cho POST | **Đạt** |
| Thử thật | Seller đã đăng nhập gửi POST `/Seller/Products/TogglePublish` không kèm token | **Đạt.** Trả 400 với trang "Yêu cầu không hợp lệ", dữ liệu không đổi |

## 2. Chống XSS

| Kiểm tra | Cách làm | Kết quả |
|---|---|---|
| Không có `Html.Raw` với dữ liệu người dùng | Tìm `Html.Raw`, `HtmlString` trong toàn bộ `.cshtml`, `.cs` | **Đạt.** Không có chỗ nào; Razor tự mã hóa mọi `@...` |
| Email HTML | `Services/Accounts/EmailTemplates.cs` | **Đạt.** Tên, tiêu đề, nội dung, tên sách đều qua `HtmlEncoder.Default.Encode` |
| Link trong thông báo | `NotificationCenter.IsLocalPath` | **Đạt.** Chỉ lưu đường dẫn nội bộ, chặn open redirect |

## 3. Đăng nhập và tài khoản (NFR-06)

| Kiểm tra | Cách làm | Kết quả |
|---|---|---|
| Sai 5 lần bị khóa | `Program.cs`: `MaxFailedAccessAttempts = 5`, khóa 5 phút. `Login.cshtml.cs`: `lockoutOnFailure: true`. Thử thật: đăng nhập sai 6 lần vào `pending.test@` | **Đạt.** Lần 1–4 báo sai mật khẩu, từ lần 5 chuyển sang trang Lockout. Lúc đang khóa, nhập đúng mật khẩu vẫn bị chặn |
| Cookie đăng nhập | `ConfigureApplicationCookie` | **Đạt.** `HttpOnly = true`. Ngoài Development có `UseHttpsRedirection` + `UseHsts` |
| Mật khẩu | Identity: tối thiểu 8 ký tự; repo không chứa mật khẩu (Admin đặt qua biến môi trường/user-secrets) | **Đạt** |
| Trang lỗi không lộ chi tiết | `UseExceptionHandler("/Home/Error")` ngoài Development; trang 500 chỉ hiện mã tra cứu | **Đạt** (NFR-12) |

## 4. Phân quyền theo vai trò

| Kiểm tra | Cách làm | Kết quả |
|---|---|---|
| Area Buyer / Seller / Admin | Mọi controller kế thừa `BuyerBaseController` / `SellerBaseController` / `AdminBaseController` có `[Authorize(Roles = ...)]` | **Đạt** |
| Trang cho khách | Tìm `AllowAnonymous` | **Đạt.** Chỉ: trình đọc ebook (đọc thử 2 chương, chữ chương khóa không gửi xuống trình duyệt), VNPay Return/IPN (có kiểm tra chữ ký) |
| Seller mở trang Admin | Seller GET `/Admin`, `/Admin/ProductApprovals`, `/Admin/SellerApprovals/Document/1` | **Đạt.** Chuyển sang trang "không có quyền" |

## 5. Dữ liệu của người khác (NFR-05)

Mọi truy vấn theo id đều lọc thêm theo người đang đăng nhập (`BuyerId`, `SellerId`, `OwnerId`, `UserId`). Không khớp thì trả 404, không lộ là dữ liệu có tồn tại.

| Kiểm tra | Cách làm (thử thật) | Kết quả |
|---|---|---|
| Buyer A không xem đơn của Buyer B | `buyer.test@` mở `/Buyer/Orders/Details/{id}` của `buyer@` | **Đạt.** Chủ đơn 200, người khác 404 |
| Buyer A không xem địa chỉ của Buyer B | `buyer.test@` mở `/Buyer/Addresses/Edit/{id}` của `buyer@` | **Đạt.** Chủ 200, người khác 404 (`AddressBookService` lọc `UserId` ở mọi hàm) |
| Ảnh đổi trả | `ReturnEvidenceStore` lưu ngoài `wwwroot`; `ReturnService.CanViewEvidence` chỉ cho người mua của yêu cầu, người bán của đơn và Admin | **Đạt.** Có kiểm tra tự động trong `tests/BookHaven.Finance.Checks/ReturnChecks.cs`; seller khác mở link ảnh bị chặn (đã thử khi làm ADM-05) |
| Seller A không sửa sách của Seller B | `tiemsach.cu@` mở `/Seller/Products/Edit/{id}` sách của `nhasach.phuongnam@`, và POST ẩn/hiện sách đó | **Đạt.** GET 404; POST bị từ chối, `IsPublished` không đổi. Có kiểm tra tự động trong `tests/BookHaven.Checks` |
| Seller A không xem đơn của Seller B | `tiemsach.cu@` mở `/Seller/Orders/Details/{id}` đơn của shop kia | **Đạt.** 404 |
| Thông báo | `NotificationCenter.OpenAsync(userId, id)` lọc theo người nhận | **Đạt** |

## 6. Giấy tờ shop và số tài khoản (NFR-08)

| Kiểm tra | Cách làm | Kết quả |
|---|---|---|
| Ảnh giấy tờ seller | Lưu `App_Data/shop-documents` (ngoài `wwwroot`). Chỉ trả qua `Admin/SellerApprovals/Document` | **Đạt.** Seller, buyer, khách đều bị chặn; mở thẳng `/App_Data/...` trả 404 |
| Số tài khoản ngân hàng | Tìm `BankAccountNumber` trong view | **Đạt.** Chỉ hiện ở hồ sơ shop của chính chủ (Seller › Hồ sơ shop, form đăng ký shop) và trang duyệt seller của Admin |
| Tệp tải lên | `ShopDocumentStore`, `ReturnEvidenceStore`, `BookCoverStore` | **Đạt.** Kiểm tra đuôi, dung lượng, magic bytes; tên tệp là GUID do server sinh; chặn path traversal bằng `Path.GetFullPath` |
| Không commit dữ liệu thật | `.gitignore` bỏ `App_Data/`, `wwwroot/uploads/covers/`, `bookhaven-demo.db` | **Đạt** |

## 7. Tệp ebook (SEL-11, BUY-18, BR-18, NFR-08)

Bổ sung ngày 17/12/2026 (PR `fix/P1-06-duyet-ebook`). Cột "Kết quả" do người thử điền sau khi chạy thật.

| Kiểm tra | Cách làm | Kết quả |
|---|---|---|
| PDF và ảnh giấy tờ lưu ngoài `wwwroot` | `EbookFileStore` lưu `App_Data/ebooks`, tên tệp là GUID, kiểm tra đuôi, dung lượng, chữ ký `%PDF-` / magic bytes ảnh, chặn path traversal. Mở thẳng `/App_Data/ebooks/<tên tệp>` | **Đạt** (kiểm tra tự động trong `tests/BookHaven.Checks`). Thử thật 17/12: tệp PDF và ảnh có trên đĩa, nhưng mở thẳng `/App_Data/ebooks/<tên tệp>` (cả khi chưa đăng nhập và khi là Admin), `/ebooks/<tên tệp>`, `/..%2FApp_Data/...` đều trả 404 |
| Chỉ người đã mua đọc, tải được | `buyer.test@` mở `/Buyer/Library/Viewer/{skuId}`, `/Buyer/Library/File/{skuId}` của ebook chỉ `buyer@` mua | **Đạt.** Thử thật 17/12 với SKU 67: `buyer.test@` nhận 404 "Không tìm thấy trang" ở cả 2 link; `buyer@` mở được (200, `application/pdf`); khách bị chuyển sang trang đăng nhập. Mở `File` không trừ lượt tải |
| Hoàn tiền thì mất quyền | Sau khi thu hồi quyền (đổi trả ebook được chấp nhận), người mua mở lại 2 link trên | **Đạt** (kiểm tra tự động `Revoked license blocks ...`). Chưa thử tay vì phải tạo và duyệt 1 đơn đổi trả ebook; thử trong test trọn luồng (P5-08) |
| Tối đa 5 lượt tải | Tải lần thứ 6 | **Đạt** (kiểm tra tự động `6th download rejected`) |
| Ảnh giấy tờ quyền phân phối chỉ Admin xem | Seller và buyer mở `/Admin/ProductApprovals/LicenseImage?skuId=…` và `/Admin/ProductApprovals/EbookPdf?skuId=…` | **Đạt.** Thử thật 17/12 với SKU 73 (sách chờ duyệt) và SKU 67: `seller.test@`, `buyer.test@`, `buyer@` đều bị chuyển sang trang "Không có quyền truy cập"; khách bị chuyển sang trang đăng nhập. Admin nhận PDF (`application/pdf`, mở trong trình duyệt) và ảnh (`image/png`); SKU không có tệp trả 404 |
| Không duyệt ebook thiếu tệp | Admin bấm Duyệt sách có bản ebook chưa có tệp | **Đạt** (kiểm tra tự động `P1-06: Admin cannot approve ...`); nút Duyệt bị khóa trên giao diện |
| Không lưu bộ nhớ đệm | Header của các trang và tệp trên | **Đạt.** Thử thật 17/12: `EbookPdf`, `LicenseImage` (Admin) và `Library/File` trả `Cache-Control: no-store`; `Library/Viewer` trả `no-cache, no-store` |

## 8. Trang lỗi (NFR-12)

| Kiểm tra | Kết quả |
|---|---|
| Địa chỉ không tồn tại, sách không có hoặc chưa duyệt | 404 "Không tìm thấy trang" tiếng Việt, có nút Về trang chủ / Tìm sách |
| Thiếu token CSRF | 400 "Yêu cầu không hợp lệ" |
| Lỗi máy chủ (ngoài Development) | 500 "Hệ thống đang gặp sự cố", trang không dùng layout nên vẫn hiện được khi database lỗi |
| Ảnh/CSS không có | Chỉ trả mã 404, không dựng trang HTML |

## Nên làm thêm (không chặn demo)

1. **Header bảo mật:** chưa đặt `X-Content-Type-Options: nosniff`, `Referrer-Policy`, `Content-Security-Policy`. Nên thêm 1 middleware nhỏ khi deploy (Phần 4).
2. **Giới hạn tốc độ** cho đăng nhập, đăng ký: hiện chỉ có khóa sau 5 lần sai mỗi tài khoản. Có thể thêm `AddRateLimiter` nếu deploy công khai.
3. **Seller đổi tài khoản nhận tiền:** hiện chỉ cảnh báo + email, không duyệt lại. Đây là quyết định mặc định số 4 trong file phân công. Ghi lại để nhóm chốt.

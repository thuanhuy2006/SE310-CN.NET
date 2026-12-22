# SRS — Tài khoản, sổ địa chỉ, hồ sơ shop, duyệt seller & thông báo

Phụ trách: **Tạ Hoàng Hiệp (23520466)**. Trang sửa hồ sơ shop trong Seller Center do Trần Đại Thắng (23521432) thêm.
Yêu cầu: BUY-01, BUY-09, BUY-13, SEL-01, ADM-01, ADM-10 · NFR-05, NFR-06, NFR-08
Căn cứ: *BookHaven — Requirements & BA (MVP)* **v1.1** (mục 3, 5.1, 6, 8, 9, 10, 11) và code nhánh `develop`.
Test case: [test-case-tai-khoan-shop-thong-bao.md](test-case-tai-khoan-shop-thong-bao.md) · Tài khoản mẫu: [test-accounts.md](../test-accounts.md) · Điều khoản: [seller-terms.md](../seller-terms.md)

Mọi đường dẫn code bên dưới tính từ `src/BookHaven.Web/`.

## 1. ERD

```mermaid
erDiagram
    AspNetUsers ||--o{ AspNetUserRoles : "vai trò"
    AspNetRoles ||--o{ AspNetUserRoles : ""
    AspNetUsers ||--o| Shops : "OwnerId (duy nhất)"
    AspNetUsers |o--o{ Shops : "ReviewedById (Admin xử lý)"
    AspNetUsers ||--o{ Addresses : "UserId"
    AspNetUsers ||--o{ Notifications : "UserId"
    AspNetUsers {
        string Id PK
        string Email
        string FullName
        int AccessFailedCount
        datetimeoffset LockoutEnd
    }
    Shops {
        int Id PK
        string OwnerId FK
        string Name
        string BusinessType
        string TaxCode
        string DocumentPath
        string BankName
        string BankAccountNumber
        string BankAccountHolder
        string Status
        string ReviewNote
        string ReviewedById FK
        datetime ReviewedAt
        datetime TermsAcceptedAt
        datetime SubmittedAt
    }
    Addresses {
        int Id PK
        string UserId FK
        string RecipientName
        string Phone
        string Province
        string Ward
        string Street
        bool IsDefault
    }
    Notifications {
        int Id PK
        string UserId FK
        string Type
        int RefId
        string Title
        string Message
        string LinkUrl
        bool IsRead
        datetime CreatedAt
        datetime ReadAt
    }
```

- Xóa tài khoản thì xóa luôn địa chỉ và thông báo (`Cascade`). Tài khoản có shop thì không xóa được khi shop còn (`Restrict`).
- Mỗi tài khoản tối đa một shop (chỉ mục duy nhất trên `OwnerId`). Các module khác dùng `SellerId` là Id tài khoản, `Shops` chỉ bổ sung thông tin.
- `Shops.Status`, `Shops.BusinessType`, `Notifications.Type` lưu dạng chuỗi.
- `DocumentPath` chỉ lưu tên tệp. Ảnh nằm trong `App_Data/shop-documents`, ngoài `wwwroot`.

## 2. Vai trò và phân quyền (ADM-10)

| Vai trò | Được cấp khi | Khu vực |
|---|---|---|
| Buyer | Đăng ký tài khoản | `/Buyer/...` |
| Seller | Admin duyệt hồ sơ shop. Tài khoản vẫn giữ vai trò Buyer | `/Seller/...` |
| Admin | Tạo lúc khởi động từ cấu hình `BootstrapAdmin` (`Data/AdminBootstrap.cs`) | `/Admin/...` |

- Controller của mỗi khu vực kế thừa `BuyerBaseController`, `SellerBaseController` hoặc `AdminBaseController`, có `[Authorize(Roles = ...)]`.
- Chưa đăng nhập: chuyển tới `/Identity/Account/Login`. Sai vai trò: chuyển tới `/Identity/Account/AccessDenied`.
- Trang `/Notifications` chỉ cần đăng nhập, dùng chung cho ba vai trò, mỗi người chỉ thấy thông báo của mình.
- Dữ liệu cá nhân được lọc thêm theo người đang đăng nhập. Mở dữ liệu của người khác nhận trang 404.

## 3. Màn hình

### 3.1 Đăng ký — `/Identity/Account/Register` (BUY-01)

```
┌ Tạo tài khoản ─────────────────────────┐
│ Họ tên              [                ] │
│ Email               [                ] │
│ Mật khẩu            [                ] │
│ Nhập lại mật khẩu   [                ] │
│ [ ] Tôi đồng ý với điều khoản sử dụng  │
│     và chính sách bảo mật              │
│ [            Đăng ký               ]   │
└────────────────────────────────────────┘
```

| Trường | Kiểm tra | Thông báo lỗi |
|---|---|---|
| Họ tên | Bắt buộc | "Vui lòng nhập họ tên." |
| | Tối đa 100 ký tự | "Họ tên tối đa 100 ký tự." |
| Email | Bắt buộc | "Vui lòng nhập email." |
| | Đúng dạng email | "Email không hợp lệ." |
| | Chưa có tài khoản dùng | "Tài khoản '…' đã tồn tại." và "Email '…' đã được sử dụng." |
| Mật khẩu | Bắt buộc | "Vui lòng nhập mật khẩu." |
| | 8 đến 100 ký tự | "Mật khẩu phải từ 8 đến 100 ký tự." |
| | Có chữ số | "Mật khẩu phải có ít nhất một chữ số (0-9)." |
| | Có chữ thường | "Mật khẩu phải có ít nhất một chữ thường (a-z)." |
| | Có chữ hoa | "Mật khẩu phải có ít nhất một chữ hoa (A-Z)." |
| | Có ký tự đặc biệt | "Mật khẩu phải có ít nhất một ký tự đặc biệt (ví dụ @, #, !)." |
| Nhập lại mật khẩu | Bắt buộc | "Vui lòng nhập lại mật khẩu." |
| | Trùng mật khẩu | "Mật khẩu nhập lại không khớp." |
| Đồng ý điều khoản | Phải chọn | "Bạn cần đồng ý điều khoản sử dụng và chính sách bảo mật." |

Đăng ký xong, tài khoản có vai trò Buyer, được đăng nhập ngay và về trang trước đó (hoặc trang chủ). Không cần xác nhận email.

### 3.2 Đăng nhập — `/Identity/Account/Login` (BUY-01, NFR-06)

| Trường | Kiểm tra | Thông báo lỗi |
|---|---|---|
| Email | Bắt buộc, đúng dạng | "Vui lòng nhập email." / "Email không hợp lệ." |
| Mật khẩu | Bắt buộc | "Vui lòng nhập mật khẩu." |
| Ghi nhớ đăng nhập | Tùy chọn | |

- Sai email hoặc mật khẩu: "Email hoặc mật khẩu không đúng." Thông báo không cho biết email có tồn tại hay không.
- Sai 5 lần liên tiếp: khóa 5 phút và chuyển tới `/Identity/Account/Lockout` ("Tài khoản tạm khóa"). Trong lúc khóa, nhập đúng mật khẩu vẫn không vào được.
- Đăng nhập xong chỉ chuyển tới địa chỉ nội bộ. `returnUrl` trỏ ra ngoài thì về trang chủ.
- Đăng xuất: `/Identity/Account/Logout`. Hồ sơ: `/Identity/Account/Manage`, sửa họ tên và số điện thoại. Đổi mật khẩu: `/Identity/Account/Manage/ChangePassword`, phải nhập mật khẩu hiện tại.
- Các trang Identity khác của thư viện (xóa tài khoản, 2FA, đổi email...) trả 404, danh sách trang được mở ở `Infrastructure/IdentityPageAllowList.cs`.

### 3.3 Sổ địa chỉ — `/Buyer/Addresses`, `/Create`, `/Edit/{id}` (BUY-09)

```
┌ Sổ địa chỉ ─────────────────────── [Thêm địa chỉ] ┐
│ ┌ Nguyễn Văn A   [Mặc định] ┐ ┌ Công ty ─────────┐ │
│ │ 0901234567                │ │ 0901234567       │ │
│ │ 12 Lê Lợi, P. Bến Thành,  │ │ ...              │ │
│ │ TP. Hồ Chí Minh           │ │ [Sửa]            │ │
│ │ [Sửa] [Xóa]               │ │ [Đặt làm mặc     │ │
│ │                           │ │  định] [Xóa]     │ │
│ └───────────────────────────┘ └──────────────────┘ │
└────────────────────────────────────────────────────┘
```

| Trường | Kiểm tra | Thông báo lỗi |
|---|---|---|
| Người nhận | Bắt buộc, tối đa 100 | "Vui lòng nhập tên người nhận." / "Tên người nhận tối đa 100 ký tự." |
| Số điện thoại | Bắt buộc; `0` hoặc `+84` rồi 9–10 chữ số | "Vui lòng nhập số điện thoại." / "Số điện thoại không hợp lệ." |
| Tỉnh / Thành phố | Bắt buộc, tối đa 60 | "Vui lòng nhập tỉnh / thành phố." / "Tỉnh / thành phố tối đa 60 ký tự." |
| Phường / Xã / Đặc khu | Bắt buộc, tối đa 60 | "Vui lòng nhập phường / xã." / "Phường / xã tối đa 60 ký tự." |
| Số nhà, tên đường | Bắt buộc, tối đa 150 | "Vui lòng nhập số nhà, tên đường." / "Số nhà, tên đường tối đa 150 ký tự." |
| Đặt làm địa chỉ mặc định | Tùy chọn | |

Quy tắc:

- Tối đa 10 địa chỉ mỗi tài khoản: "Sổ địa chỉ tối đa 10 địa chỉ. Hãy xóa bớt địa chỉ cũ."
- Sổ không rỗng thì luôn có đúng một địa chỉ mặc định. Địa chỉ đầu tiên tự thành mặc định. Xóa địa chỉ mặc định thì địa chỉ mới nhất còn lại thay thế.
- Địa chỉ theo địa giới hành chính 2 cấp, không có Quận/Huyện.
- Trang thanh toán điền sẵn địa chỉ mặc định. Mở sổ địa chỉ từ trang thanh toán thì có nút "Giao đến địa chỉ này".
- Đơn hàng lưu bản sao địa chỉ. Sửa sổ địa chỉ không đổi đơn đã đặt.
- Thành công: "Đã thêm địa chỉ.", "Đã cập nhật địa chỉ.", "Đã đặt làm địa chỉ mặc định.", "Đã xóa địa chỉ."

### 3.4 Mở shop — `/Buyer/ShopRegistration` (SEL-01)

```
┌ Mở shop trên BookHaven ───────────────┬ Trạng thái hồ sơ ─┐
│ Tên shop          [                 ] │ [Cần bổ sung]     │
│ Loại hình [Cá nhân v]  MST [        ] │ Lý do từ Admin:   │
│ Ảnh giấy tờ       [Chọn tệp]          │ Ảnh CCCD bị mờ    │
│ Ngân hàng [    ] Số TK [   ] Chủ [  ] │                   │
│ [ ] Đồng ý Điều khoản dành cho NB     │                   │
│ [Gửi hồ sơ]                           │                   │
└───────────────────────────────────────┴───────────────────┘
```

| Trường | Kiểm tra | Thông báo lỗi |
|---|---|---|
| Tên shop | Bắt buộc, 3–150 ký tự | "Vui lòng nhập tên shop." / "Tên shop từ 3 đến 150 ký tự." |
| | Chưa shop nào dùng | "Tên shop đã có người dùng, vui lòng chọn tên khác." |
| Loại hình kinh doanh | Cá nhân, Hộ kinh doanh, Doanh nghiệp | |
| Mã số thuế | 10 số, 12 số hoặc 10 số-3 số | "Vui lòng nhập mã số thuế." / "Mã số thuế gồm 10 số, 12 số (số CCCD) hoặc dạng 10 số-3 số." |
| Ngân hàng | Bắt buộc, tối đa 100 | "Vui lòng nhập tên ngân hàng." |
| Số tài khoản | 6–20 chữ số | "Vui lòng nhập số tài khoản." / "Số tài khoản gồm 6–20 chữ số." |
| Chủ tài khoản | Bắt buộc, tối đa 100, lưu chữ hoa | "Vui lòng nhập tên chủ tài khoản." |
| Ảnh giấy tờ | Bắt buộc lần đầu | "Vui lòng tải lên ảnh giấy tờ." |
| | Không rỗng, tối đa 5 MB | "Tệp ảnh giấy tờ đang rỗng." / "Ảnh giấy tờ không được vượt quá 5 MB." |
| | JPG, PNG, WEBP theo đuôi tệp | "Chỉ chấp nhận ảnh JPG, PNG hoặc WEBP." |
| | Nội dung đúng là ảnh | "Nội dung tệp không phải ảnh hợp lệ." |
| Điều khoản | Phải chọn | "Bạn cần đồng ý Điều khoản dành cho Người bán." |

Gửi xong: "Đã gửi hồ sơ. Admin sẽ duyệt trong thời gian sớm nhất." Gửi lại mà không chọn ảnh mới thì giữ ảnh cũ; chọn ảnh mới thì xóa ảnh cũ.

Vòng đời hồ sơ:

```mermaid
stateDiagram-v2
    [*] --> ChoDuyet: Gửi hồ sơ
    ChoDuyet --> DaDuyet: Admin duyệt, cấp vai trò Seller
    ChoDuyet --> CanBoSung: Admin yêu cầu bổ sung (kèm lý do)
    ChoDuyet --> BiTuChoi: Admin từ chối (kèm lý do)
    CanBoSung --> ChoDuyet: Người bán gửi lại
    BiTuChoi --> ChoDuyet: Người bán gửi lại
```

Gửi khi hồ sơ đang chờ: "Hồ sơ đang chờ duyệt, chưa sửa được lúc này." Khi đã duyệt: "Shop của bạn đã được duyệt."

### 3.5 Hồ sơ shop trong Seller Center — `/Seller/ShopProfile` (SEL-01)

Hiện trạng thái, loại hình, mã số thuế, ngày nộp, ngày duyệt. Shop đã duyệt sửa được tên shop và tài khoản nhận tiền, cùng quy tắc với mục 3.4, không phải duyệt lại. Khi tài khoản nhận tiền thay đổi, hệ thống báo cho Admin, đồng thời gửi thông báo và email cảnh báo cho chủ shop. Trong thông báo chỉ hiện 4 số cuối.

### 3.6 Duyệt seller — `/Admin/SellerApprovals`, `/Details/{id}` (ADM-01)

- Danh sách mặc định hiện hồ sơ chờ duyệt, nộp trước xếp trước. Lọc theo Chờ duyệt, Cần bổ sung, Đã duyệt, Bị từ chối, Tất cả.
- Trang chi tiết hiện thông tin shop, chủ shop, tài khoản nhận tiền và ảnh giấy tờ. Ảnh trả qua `/Admin/SellerApprovals/Document/{id}`.

| Thao tác | Điều kiện | Kết quả |
|---|---|---|
| Duyệt hồ sơ | Đang chờ duyệt | Cấp vai trò Seller. "Đã duyệt hồ sơ. Tài khoản đã có quyền Seller." |
| Gửi yêu cầu bổ sung | Đang chờ duyệt, lý do 5–500 ký tự | "Đã yêu cầu người bán bổ sung hồ sơ." |
| Từ chối hồ sơ | Đang chờ duyệt, lý do 5–500 ký tự | "Đã từ chối hồ sơ." |

Lỗi: "Vui lòng ghi lý do (ít nhất 5 ký tự).", "Lý do tối đa 500 ký tự.", "Hồ sơ không còn ở trạng thái chờ duyệt."

Người vừa được duyệt mở lại `/Buyer/ShopRegistration` thì hệ thống làm mới phiên đăng nhập và chuyển vào Seller Center, không cần đăng xuất.

### 3.7 Thông báo — `/Notifications` và chuông trên header (BUY-13)

Chuông hiện số thông báo chưa đọc. Trang danh sách xếp mới nhất trước, 20 thông báo mỗi trang. Bấm một thông báo thì đánh dấu đã đọc và mở trang liên quan. Có nút "Đánh dấu tất cả đã đọc".

| Sự kiện | Người nhận | Web | Email |
|---|---|---|---|
| Đặt hàng thành công (COD: ngay khi đặt; VNPay: khi thanh toán thành công) | Người mua | ✔ | ✔ xác nhận đơn: mã, sách theo shop, phí ship, tổng tiền, người nhận |
| | Từng người bán | ✔ đơn mới | |
| Đơn con đổi trạng thái | Người mua | ✔ | ✔ |
| Người mua hoặc hệ thống hủy đơn; yêu cầu trả hàng | Người bán | ✔ | |
| Có hồ sơ shop mới hoặc gửi lại | Mọi Admin | ✔ | |
| Kết quả duyệt shop | Chủ shop | ✔ | ✔ |
| Đổi tài khoản nhận tiền | Chủ shop | ✔ | ✔ |
| | Mọi Admin | ✔ | |

Thông báo kết quả duyệt sách thuộc ADM-02, dùng chung `NotificationCenter`.

## 4. Quy tắc và yêu cầu phi chức năng

| Mã | Cách hiện thực |
|---|---|
| NFR-05 | Mật khẩu băm bằng ASP.NET Core Identity. Cookie đăng nhập đặt `HttpOnly`. |
| NFR-06 | Khóa 5 phút sau 5 lần sai. Mọi POST của MVC kiểm tra anti-forgery token. Email mã hóa HTML dữ liệu người dùng nhập. Link trong thông báo chỉ nhận đường dẫn nội bộ. |
| NFR-08 | Ảnh giấy tờ chỉ Admin mở được. Số tài khoản đầy đủ chỉ hiện cho chủ shop và Admin. Địa chỉ, thông báo lọc theo chủ sở hữu. |
| Không gửi trùng | Thông báo đặt hàng chỉ tạo một lần cho mỗi đơn tổng. Thông báo đổi trạng thái bỏ qua khi trạng thái không đổi. |
| Lỗi email | Email xếp hàng và gửi nền, thử tối đa 2 lần. Lỗi chỉ ghi log, không làm hỏng đơn hàng. |

Cấu hình email ở mục `Email`. Mặc định gửi tới `localhost:2525`. Cách dùng Gmail xem [demo-tren-may.md](../demo-tren-may.md).

## 5. Giao tiếp với module khác

| Thành phần | Nơi dùng |
|---|---|
| `INotificationService` | Đơn hàng, thanh toán, đổi trả gọi khi đặt hàng và khi đơn đổi trạng thái |
| `NotificationCenter` | Duyệt sách và hồ sơ shop |
| `IAddressService` | Trang thanh toán |
| `Shops.Name` | Hiển thị tên shop ở cửa hàng, đơn hàng, email |
| Vai trò Seller | Seller Center |

## 6. Giới hạn hiện tại

- Chưa có trang quên mật khẩu. Requirement không yêu cầu.
- Thông báo web khi mua đơn chỉ có ebook vẫn nhắc xác nhận trong 48 giờ (cả người mua và người bán), dù đơn ebook không qua bước xác nhận. Email không có câu này.
- Form mở shop hiện bản tóm tắt điều khoản, chưa có link tới bản đầy đủ.

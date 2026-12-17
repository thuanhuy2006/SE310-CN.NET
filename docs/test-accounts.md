# Tài khoản test (dữ liệu demo)

> ⚠ **Không xóa / không đổi email các tài khoản này** — cả nhóm dùng chung để kiểm thử và demo.
> Muốn thêm tài khoản: thêm vào `src/BookHaven.Web/Data/AccountsDemoSeed.cs` rồi cập nhật bảng dưới.

Các tài khoản được tạo **tự động mỗi lần chạy app ở Development + SQLite** (`bookhaven-demo.db`).
Xóa database demo thì lần chạy sau chúng được tạo lại y như cũ. SQL Server chỉ tạo các tài khoản này khi gọi lệnh [Setup dành cho demo](../database/README.md) ở Development. Production không tự tạo tài khoản mẫu.

SQL demo có thêm các seller `shop1@bookhaven.local` đến `shop7@bookhaven.local`. Xem mật khẩu chung của bản SQL demo bằng `.\database\bookhaven.ps1 Password`. Phần dưới đây mô tả cách chạy SQLite.

**Mật khẩu:** tất cả dùng chung **mật khẩu Admin nhập lúc khởi động** (`.\start.ps1` hỏi mật khẩu, hoặc biến
môi trường `BootstrapAdmin__Password`). Repo không chứa mật khẩu nào. Chạy app mà không có mật khẩu Admin thì
các tài khoản test (trừ shop của 2 seller demo) sẽ không được tạo.

| Email | Role | Dùng để test | Tạo bởi |
|---|---|---|---|
| `admin@bookhaven.local` | Admin | Trang quản trị: duyệt seller, đơn toàn sàn, phí, chi trả, tranh chấp, nội dung | `AdminBootstrap` |
| `buyer@bookhaven.local` | Buyer | Người mua có sẵn đơn hàng và đánh giá mẫu | `OrderingDemoSeed` (Quý) |
| `buyer.test@bookhaven.local` | Buyer | Người mua "sạch" (chưa có đơn): giỏ hàng, checkout, mở shop | `AccountsDemoSeed` (Hiệp) |
| `seller.test@bookhaven.local` | Buyer + Seller | Seller Center với shop "Shop Test" đã duyệt. Có 3 sách **chờ duyệt** mẫu (1 sách có ebook) để Admin thử Duyệt / Từ chối | `AccountsDemoSeed` (Hiệp) |
| `pending.test@bookhaven.local` | Buyer | Có sẵn hồ sơ "Shop Chờ Duyệt Test" ở trạng thái **Chờ duyệt** → Admin thử duyệt / yêu cầu bổ sung / từ chối (ADM-01) | `AccountsDemoSeed` (Hiệp) |
| `nhasach.phuongnam@bookhaven.local` | Seller | Shop "Nhà sách Phương Nam" — có sách và đơn hàng mẫu, test Seller Center (đơn, ví, đổi trả) | `OrderingDemoSeed` (Quý), shop + mật khẩu do `AccountsDemoSeed` |
| `tiemsach.cu@bookhaven.local` | Seller | Shop "Tiệm sách cũ" — có các ấn bản ebook demo | `OrderingDemoSeed` (Quý), shop + mật khẩu do `AccountsDemoSeed` |

## Lưu ý khi kiểm thử

- Sau khi **xóa `bookhaven-demo.db`**, nhớ **đăng xuất rồi đăng nhập lại** trên trình duyệt: cookie cũ vẫn giữ
  Id tài khoản trước đó (không còn trong database mới) nên thao tác lưu sẽ lỗi.
- Hồ sơ của `pending.test` chỉ ở trạng thái Chờ duyệt cho tới khi Admin xử lý; muốn thử lại từ đầu thì xóa database demo.
- Dữ liệu tài khoản ngân hàng, mã số thuế trong các shop mẫu là **dữ liệu giả** (NFR-08).

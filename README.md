# BookHaven

Sàn thương mại điện tử đa người bán, chuyên sách giấy và ebook. Đồ án môn Công nghệ .NET (SE310), nhóm 2, Trường Đại học Công nghệ Thông tin.

Hệ thống có 3 cổng web trong một ứng dụng:

- **Người mua:** tìm sách không dấu, giỏ hàng nhiều shop, thanh toán COD hoặc VNPay, theo dõi đơn, đổi trả, đánh giá, đọc và tải ebook đã mua.
- **Seller Center:** mở shop, đăng sách và ebook PDF, xử lý đơn, đổi trả, ví và rút tiền.
- **Quản trị:** duyệt shop, duyệt sách, thể loại, đơn toàn sàn, tranh chấp, phí, chi trả, nội dung, dashboard.

Đây là đồ án học tập. Shop, người dùng và giao dịch đều là dữ liệu mẫu; vận chuyển, hoàn tiền và chi trả được mô phỏng.

## Thành viên

| Họ tên | MSSV |
|---|---|
| Tạ Hoàng Hiệp | 23520466 |
| Trần Đại Thắng | 23521432 |
| Nguyễn Thành Tài | 21521397 |
| Dương Nguyễn Phú Quý | 24521489 |
| Hồ Huy Thuận | 24521735 |

Ai làm chức năng nào: [docs/backlog.md](docs/backlog.md).

## Công nghệ

ASP.NET Core MVC (.NET 10), Entity Framework Core 10, ASP.NET Core Identity, SQL Server (SQLite khi chạy nhanh), Bootstrap 5.3, MailKit, VNPay sandbox, xUnit. Giao diện là Razor, không cần Node.js.

## Cấu trúc thư mục

```
src/BookHaven.Web/
  Areas/Buyer, Seller, Admin   3 cổng web, mỗi cổng một vai trò
  Areas/Identity               đăng ký, đăng nhập, tài khoản
  Controllers, Views           trang chủ, trang sách, thông báo, trang lỗi
  Models                       entity theo cụm: Accounts, Catalog, Ordering, Finance, Storefront
  Services                     nghiệp vụ, chia cụm như Models
  Data                         DbContext, migration, dữ liệu mẫu
tests/                         kiểm tra tự động
database/                      script SQL Server, sao lưu, khôi phục
docs/                          tài liệu
```

## Chạy nhanh (SQLite)

```powershell
.\start.ps1
```

Yêu cầu .NET 10 SDK và ASP.NET Core Runtime 10.0.16 trở lên trong nhánh 10.0 để dùng bản vá Identity. SDK 10.0.405 đã kèm runtime này. Kiểm tra bằng `dotnet --list-runtimes`. Script nhận SDK cục bộ tại `%USERPROFILE%\.codex\runtimes\dotnet-10` nếu có. Mở http://localhost:5100, đăng nhập `admin@bookhaven.local` bằng mật khẩu nhập lúc khởi động. Những lần sau dùng mật khẩu lần đầu; script không đổi mật khẩu tài khoản đã tồn tại. Không có mật khẩu mặc định trong repo.

Development mặc định dùng SQLite `bookhaven-demo.db` (bỏ qua trong Git), tự tạo schema lần đầu; dữ liệu giữ sau khi tắt app. Không chạy migration SQL Server lên SQLite. Khi schema thay đổi, tạo database demo mới hoặc chuyển sang SQL Server; không xóa database có dữ liệu cần giữ.

Demo trên máy (nhóm không deploy): cài máy demo, VNPay sandbox, Gmail, chạy HTTPS, đóng gói và khôi phục bộ dữ liệu demo, cách xử lý khi trục trặc, xem [docs/demo-tren-may.md](docs/demo-tren-may.md). `start.ps1` chạy được trên Windows PowerShell 5.1.

## SQL Server demo, dữ liệu mẫu và backup (phần 3)

Trên Windows với Docker Desktop đang chạy, dùng PowerShell tại thư mục chứa BookHaven.sln.

```powershell
.\database\bookhaven.ps1 Setup
.\database\bookhaven.ps1 Run
```

Mở http://localhost:5101. Xem [hướng dẫn SQL Server](database/README.md) để lấy mật khẩu, thử 5.000 sách, sao lưu, phục hồi và đối chiếu. `start.ps1` vẫn dùng SQLite mặc định ở cổng 5100.

Máy không có Docker: chạy bằng SQL Server LocalDB theo mục [Chạy bằng SQL Server LocalDB](database/README.md#chạy-bằng-sql-server-localdb-không-cần-docker).

## SQL Server của nhóm

Cấu hình `Database__Provider=SqlServer`, `ConnectionStrings__DefaultConnection` qua biến môi trường hoặc user-secrets. Không commit mật khẩu.

```powershell
dotnet tool restore
dotnet ef database update --project src/BookHaven.Web
```

Factory migration luôn dùng SQL Server. Cấu hình connection string trước lệnh trên. Ứng dụng không tự áp migration lên database chung. Chạy với `ASPNETCORE_ENVIRONMENT=Production`, cấu hình HTTPS và tài khoản bootstrap qua `BootstrapAdmin__Email`, `BootstrapAdmin__Password`. Bỏ hai biến bootstrap sau lần tạo Admin đầu.

## Tài khoản test

Chạy ở Development với SQLite, app tự tạo tài khoản cho từng vai trò, dùng chung mật khẩu Admin nhập lúc khởi động. Danh sách và mục đích: [docs/test-accounts.md](docs/test-accounts.md). **Không xóa hoặc đổi email các tài khoản này** trong `Data/AccountsDemoSeed.cs`, vì cả nhóm dùng chung.

## Kiểm tra

```powershell
dotnet test BookHaven.sln                              # unit test xUnit
dotnet run --project tests/BookHaven.Checks
dotnet run --project tests/BookHaven.Storefront.Checks
dotnet run --project tests/BookHaven.Orders.Checks
dotnet run --project tests/BookHaven.Finance.Checks
dotnet run --project tests/BookHaven.Accounts.Checks
```

5 bộ `*.Checks` là ứng dụng console, chạy nghiệp vụ thật trên SQLite trong bộ nhớ và in dòng `PASS` kèm số lượt đạt. Test trên giao diện thật bằng Chrome: [tests/e2e](tests/e2e/README.md).

| Bộ kiểm tra | Phạm vi | Số lượt đạt (22/12/2026) |
|---|---|---|
| `BookHaven.UnitTests` (xUnit) | Công thức tiền, chuyển trạng thái đơn, phân trang, trang tài khoản | 310 |
| `BookHaven.Checks` | Thể loại, sách và SKU, duyệt sách, ebook PDF | 144 |
| `BookHaven.Storefront.Checks` | Tìm kiếm, lọc, đánh giá, dashboard, trang sách, Tủ ebook | 112 |
| `BookHaven.Orders.Checks` | Giỏ hàng, checkout, VNPay, vòng đời đơn | 357 |
| `BookHaven.Finance.Checks` | Xử lý đơn, đổi trả, ví, chi trả | 132 |
| `BookHaven.Accounts.Checks` | Sổ địa chỉ, thông báo | 65 |

## Tài liệu

| Tài liệu | Nội dung |
|---|---|
| [Backlog](docs/backlog.md) | 30 yêu cầu, người làm, PR, trạng thái |
| [Ma trận kiểm thử](docs/ma-tran-kiem-thu.md) | Yêu cầu → test case → kết quả |
| [Kết quả test trọn luồng](docs/ket-qua-test-tron-luong.md) · [Lỗi tìm thấy](docs/loi-tim-thay.md) | Ca test, ảnh, lỗi đã sửa và hạn chế |
| [Wireframe](docs/wireframes/README.md) | 10 màn hình người mua, 5 màn hình Seller Center |
| [Báo cáo](docs/bao-cao/BookHaven-Bao-cao.docx) · [Kịch bản demo](docs/bao-cao/kich-ban-demo.md) | Bản nộp và lời dẫn demo |
| [ERD tổng](docs/erd-tong.md) | Sơ đồ dữ liệu toàn hệ thống |
| Tài khoản, shop, thông báo | [SRS](docs/accounts/SRS-tai-khoan-shop-thong-bao.md) · [Test case](docs/accounts/test-case-tai-khoan-shop-thong-bao.md) |
| Quản lý và kiểm duyệt sách | [SRS](docs/catalog/SRS-quan-ly-kiem-duyet-sach.md) · [Test case](docs/catalog/test-case-quan-ly-kiem-duyet-sach.md) |
| Ebook PDF | [SRS](docs/ebook/SRS-ebook-pdf.md) · [Test case](docs/ebook/test-case-ebook-pdf.md) |
| Trang chủ, tìm kiếm, đánh giá, nội dung, dashboard | [SRS](docs/storefront/SRS-storefront.md) · [Test case](docs/storefront/test-case-tim-kiem-danh-gia.md) |
| Giỏ hàng, thanh toán, đơn hàng, phí | [SRS](docs/orders/SRS-don-hang.md) · [Test case](docs/orders/test-case-dat-hang.md) |
| Xử lý đơn, đổi trả, ví, chi trả | [Tổng quan](docs/finance/README.md) · [Xử lý đơn](docs/finance/SRS-xu-ly-don.md) · [Đổi trả](docs/finance/SRS-doi-tra.md) · [Ví và chi trả](docs/finance/SRS-vi-chi-tra.md) · Test case: [xử lý đơn](docs/finance/test-case-xu-ly-don.md), [đổi trả](docs/finance/test-case-doi-tra.md), [chi trả](docs/finance/test-case-chi-tra.md) |
| [Rà soát bảo mật](docs/security-checklist.md) | CSRF, XSS, phân quyền, dữ liệu cá nhân |
| [Demo trên máy](docs/demo-tren-may.md) | Cài máy demo, VNPay, Gmail, bộ dữ liệu demo, số đo tốc độ |
| [Database](database/README.md) | SQL Server, dữ liệu mẫu, sao lưu và khôi phục |
| [Điều khoản người bán](docs/seller-terms.md) · [Hồ sơ ấn bản ebook](docs/shop-editions.md) | Nội dung mẫu |

## Quy trình Git

- Tạo nhánh từ `develop` mới nhất: `feature/<mã yêu cầu>-<mô tả>`, `fix/...`, `docs/...`, `test/...`.
- Mở PR vào `develop`, ít nhất 1 người khác review. Không push thẳng lên `develop`.
- Commit dạng `feat(ADM-02): mô tả ngắn`.
- Mỗi PR tối đa 1 migration, tạo sau khi đã pull `develop` mới nhất.
- Trước khi mở PR, chạy đủ các bộ kiểm tra ở trên.
- Không commit mật khẩu, khóa VNPay, file `.bak`. Dùng `dotnet user-secrets` hoặc biến môi trường.

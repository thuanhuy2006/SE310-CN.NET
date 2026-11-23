# BookHaven — ADM-03

Phần khởi đầu của Thắng: CRUD thể loại sách tối đa 2 cấp trên ASP.NET Core MVC (.NET 10), EF Core, Identity, Bootstrap. Repo nguồn chưa có commit khi bắt đầu; đây là nền tối thiểu để review và ghép với phần Hiệp, chưa phải toàn bộ hệ thống.

## Chạy demo

```powershell
.\start.ps1
```

Yêu cầu .NET 10 SDK. Script nhận SDK cục bộ tại `%USERPROFILE%\.codex\runtimes\dotnet-10` nếu có. Mở http://localhost:5100, đăng nhập `admin@bookhaven.local` bằng mật khẩu nhập lúc khởi động, chọn **Thể loại sách**. Những lần sau dùng mật khẩu lần đầu; script không đổi mật khẩu tài khoản đã tồn tại. Không có mật khẩu mặc định trong repo.

Máy hiện tại không có SQL Server. Development dùng SQLite `bookhaven-demo.db` (bỏ qua trong Git), tự tạo schema lần đầu; dữ liệu giữ sau khi tắt app. Không chạy migration SQL Server lên SQLite. Khi schema thay đổi, tạo database demo mới hoặc chuyển sang SQL Server; không xóa database có dữ liệu cần giữ.

## SQL Server của nhóm

Cấu hình `Database__Provider=SqlServer`, `ConnectionStrings__DefaultConnection` qua biến môi trường hoặc user-secrets. Không commit mật khẩu.

```powershell
dotnet tool restore
dotnet ef database update --project src/BookHaven.Web
```

Factory migration luôn dùng SQL Server. Cấu hình connection string trước lệnh trên. Ứng dụng không tự áp migration lên database chung. Chạy với `ASPNETCORE_ENVIRONMENT=Production`, cấu hình HTTPS và tài khoản bootstrap qua `BootstrapAdmin__Email`, `BootstrapAdmin__Password`. Bỏ hai biến bootstrap sau lần tạo Admin đầu.

## Kiểm tra

```powershell
dotnet build BookHaven.sln
dotnet run --project tests/BookHaven.Checks
```

Kiểm tra CRUD, tên rỗng/dài/trùng, cha không tồn tại, cấp 3, tự làm cha, chuyển nhánh có con, phiên bản cũ, xóa cha có con. Mutation yêu cầu Admin và anti-forgery token; Razor encode tên thể loại.

## Ghép module

- Category: Id, Name, NormalizedName, ParentId, Version. FK tự tham chiếu RESTRICT; tên không trùng trong cùng cha. Version chống ghi đè thay đổi đồng thời, không phải rowversion của SKU.
- Khi SEL-02 có Product, thêm FK Product.CategoryId với DeleteBehavior.Restrict và kiểm tra xóa thể loại đã có sách. Hiện chưa có Product.
- Hiệp ghép Identity/DbContext/migration vào nền chung; giữ role Admin và kiểm tra quyền controller. Buyer/Seller mới có tên role, chưa có chức năng.
- Nhánh hiện tại: feature/ADM-03-categories. PR về develop khi nhóm có nhánh đó, một người khác review.
- Tiếp theo: SEL-02 sách/SKU. Phí hoa hồng thuộc phần Quý.

Đã đạt: build không warning/error, 15 kiểm tra nghiệp vụ với SQLite, 16 kiểm tra HTTP (đăng nhập, CRUD, cây 2 cấp, CSRF, encode XSS). Migration SQL Server và script idempotent sinh thành công; chưa chạy trên SQL Server thực tế. UI/demo trước được giữ trong workspace bên ngoài repo.

## Giỏ hàng, checkout, thanh toán, đơn hàng (Quý)

BUY-07, BUY-08, BUY-10, ADM-04, ADM-06 trên nhánh `feature/BUY-08-checkout`. Tài liệu: [SRS](docs/orders/SRS-don-hang.md), [test case](docs/orders/test-case-dat-hang.md).

- Demo: `.\start.ps1` tự seed 2 shop, 6 sách (có ebook) và người mua `buyer@bookhaven.local` dùng chung mật khẩu Admin nhập lúc khởi động. Database demo cũ tạo trước nhánh này thiếu bảng mới: đổi tên/xóa `bookhaven-demo.db` nếu không cần giữ dữ liệu.
- Menu: **Sách** (trang tạm) → **Giỏ hàng** (chọn món) → Thanh toán (COD hoặc VNPay) → **Đơn mua**. Admin: **Đơn toàn sàn**, **Cấu hình phí**.
- Mốc thời gian BR-02/03/06 cấu hình ở section `Ordering` (Development đặt thời hạn đổi trả 5 phút để demo).
- VNPay: chưa cấu hình `VnPay:TmnCode`/`VnPay:HashSecret` thì Development dùng trang giả lập; cấu hình sandbox bằng user-secrets. IPN: `GET /Buyer/Payment/VnPayIpn`.
- Kiểm tra: `dotnet run --project tests/BookHaven.Orders.Checks` (344 kiểm tra theo requirement v1.1: 8 trạng thái mục 7, tách đơn, tồn kho đồng thời, phí, VNPay idempotent).
- Migration `AddOrdering` đã chạy thử trên SQL Server LocalDB.
- Bản giả cần thay khi ghép: `Models/Catalog/CatalogPlaceholder.cs` (Product/SKU — Thắng), `Areas/Buyer/Controllers/CatalogController.cs` (trang tạm), các lớp `Fake*` trong `Services/Integration/ModuleContracts.cs` (Hiệp, Thuận, Thắng). Khi SEL-02 merge, tạo lại migration `AddOrdering` sau migration của Thắng.

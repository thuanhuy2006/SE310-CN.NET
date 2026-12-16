# BookHaven — ADM-03

Phần khởi đầu của Thắng: CRUD thể loại sách tối đa 2 cấp trên ASP.NET Core MVC (.NET 10), EF Core, Identity, Bootstrap. Repo nguồn chưa có commit khi bắt đầu; đây là nền tối thiểu để review và ghép với phần Hiệp, chưa phải toàn bộ hệ thống.

## Chạy demo

```powershell
.\start.ps1
```

Yêu cầu .NET 10 SDK. Script nhận SDK cục bộ tại `%USERPROFILE%\.codex\runtimes\dotnet-10` nếu có. Mở http://localhost:5100, đăng nhập `admin@bookhaven.local` bằng mật khẩu nhập lúc khởi động, chọn **Thể loại sách**. Những lần sau dùng mật khẩu lần đầu; script không đổi mật khẩu tài khoản đã tồn tại. Không có mật khẩu mặc định trong repo.

Development mặc định dùng SQLite `bookhaven-demo.db` (bỏ qua trong Git), tự tạo schema lần đầu; dữ liệu giữ sau khi tắt app. Không chạy migration SQL Server lên SQLite. Khi schema thay đổi, tạo database demo mới hoặc chuyển sang SQL Server; không xóa database có dữ liệu cần giữ.

## React tại `/shop/`

Yêu cầu Node.js 20.19+ (nhánh 20) hoặc 22.12+ và .NET 10 SDK. Từ thư mục repo:

```powershell
npm.cmd --prefix src/BookHaven.Web/ClientApp ci --include=dev
npm.cmd --prefix src/BookHaven.Web/ClientApp run lint
npm.cmd --prefix src/BookHaven.Web/ClientApp run build
```

- **ASP.NET:** chạy backend tại cổng 5100 như mục Chạy demo. Từ `/`, chọn **Khám phá cửa hàng Foliom** hoặc mở `http://127.0.0.1:5100/shop/`. Sau khi sửa React, chạy lại `npm run build` với `--prefix` như trên; `dotnet build` không chạy npm.
- **Vite:** giữ backend HTTP `127.0.0.1:5100`, chạy `npm.cmd --prefix src/BookHaven.Web/ClientApp run dev`, mở `http://127.0.0.1:5173/shop/` (hoặc cổng Vite báo). Vite proxy `/api`, `/Identity`, `/Buyer`, `/Seller`, `/Admin` và tài nguyên Razor (`/css`, `/lib`, `/js`, `/_content`, `/uploads`, `/covers`, `BookHaven.Web*.styles.css`). Vào `/` qua ASP.NET; không có fallback cho URL con của `/shop/`.
- **Publish:** `dotnet publish src/BookHaven.Web -c Release -o .gptalks/qa-publish` tự cài npm từ lockfile, build và chép asset vào `wwwroot/shop` của bản publish. Chạy `dotnet BookHaven.Web.dll` từ thư mục publish với cấu hình backend tương ứng; runtime không cần Node. `ClientApp/node_modules` và `wwwroot/shop` sinh cục bộ, không theo dõi trong Git.

React đọc SKU đã công bố và dùng chung giỏ với Razor cho tài khoản Buyer. Identity, checkout COD/VNPay, đơn mua, Seller và Admin vẫn là Razor; không đổi quyền. Các ấn bản demo đã xác minh có bìa và nguồn tại [hồ sơ ấn bản](docs/shop-editions.md); SKU chưa xác minh dùng placeholder. Tìm kiếm toàn văn và đọc thử chưa kết nối backend.

### Kiểm tra `/shop/`

Smoke HTTP trên backend đang chạy: `powershell -NoProfile -File tests/Shop.Smoke.ps1 -BaseUrl http://127.0.0.1:5100`. Kiểm tra tự động API + COD (Node 22.13+; chạy build frontend như trên trước):

```powershell
dotnet build BookHaven.sln --artifacts-path .gptalks/qa-build
dotnet test BookHaven.sln --artifacts-path .gptalks/qa-build --no-build
dotnet run --artifacts-path .gptalks/qa-build --no-build --project tests/BookHaven.Checks
dotnet run --artifacts-path .gptalks/qa-build --no-build --project tests/BookHaven.Orders.Checks
dotnet run --artifacts-path .gptalks/qa-build --no-build --project tests/BookHaven.Finance.Checks
node tests/Shop.Api.Checks.mjs dotnet .gptalks/qa-build/bin/BookHaven.Web/debug/BookHaven.Web.dll
```

Để kiểm tra bản publish, dùng `node tests/Shop.Api.Checks.mjs dotnet .gptalks/qa-publish/BookHaven.Web.dll .gptalks/qa-publish`. Check tự mở backend loopback/cổng động và SQLite tạm, xác thực bằng Identity, đặt COD từ giỏ thật và tải lại chi tiết đơn; không dùng cổng 5100 hoặc DB demo.

## SQL Server demo, dữ liệu mẫu và backup (phần 3)

Trên Windows với Docker Desktop đang chạy, dùng PowerShell tại thư mục chứa BookHaven.sln.

```powershell
.\database\bookhaven.ps1 Setup
.\database\bookhaven.ps1 Run
```

Mở http://localhost:5101. Xem [hướng dẫn SQL Server](database/README.md) để lấy mật khẩu, thử 5.000 sách, sao lưu, phục hồi và đối chiếu. `start.ps1` vẫn dùng SQLite mặc định ở cổng 5100.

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

Đã đạt: build không warning/error, 15 kiểm tra nghiệp vụ với SQLite, 16 kiểm tra HTTP (đăng nhập, CRUD, cây 2 cấp, CSRF, encode XSS). Đã chạy cả 5 migration trên SQL Server 2022 Developer trong Docker. UI/demo trước được giữ trong workspace bên ngoài repo.

## Giỏ hàng, checkout, thanh toán, đơn hàng (Quý)

BUY-07, BUY-08, BUY-10, ADM-04, ADM-06 trên nhánh `feature/BUY-08-checkout`. Tài liệu: [SRS](docs/orders/SRS-don-hang.md), [test case](docs/orders/test-case-dat-hang.md).

- Demo: `.\start.ps1` tự seed 2 shop, 6 sách (có ebook) và người mua `buyer@bookhaven.local` dùng chung mật khẩu Admin nhập lúc khởi động. Database demo cũ tạo trước nhánh này thiếu bảng mới: đổi tên/xóa `bookhaven-demo.db` nếu không cần giữ dữ liệu.
- Menu: **Sách** (trang tạm) → **Giỏ hàng** (chọn món) → Thanh toán (COD hoặc VNPay) → **Đơn mua**. Admin: **Đơn toàn sàn**, **Cấu hình phí**.
- Mốc thời gian BR-02/03/06 cấu hình ở section `Ordering` (Development đặt thời hạn đổi trả 5 phút để demo).
- VNPay: chưa cấu hình `VnPay:TmnCode`/`VnPay:HashSecret` thì Development dùng trang giả lập; cấu hình sandbox bằng user-secrets. IPN: `GET /Buyer/Payment/VnPayIpn`.
- Kiểm tra: `dotnet run --project tests/BookHaven.Orders.Checks` (344 kiểm tra theo requirement v1.1: 8 trạng thái mục 7, tách đơn, tồn kho đồng thời, phí, VNPay idempotent).
- Migration `AddOrdering` đã chạy thử trên SQL Server LocalDB.
- Bản giả cần thay khi ghép: `Models/Catalog/CatalogPlaceholder.cs` (Product/SKU — Thắng), `Areas/Buyer/Controllers/CatalogController.cs` (trang tạm), các lớp `Fake*` trong `Services/Integration/ModuleContracts.cs` (Hiệp, Thuận, Thắng). Khi SEL-02 merge, tạo lại migration `AddOrdering` sau migration của Thắng.

## Storefront, tìm kiếm, đánh giá, nội dung & dashboard (Tài)

BUY-02, BUY-03, BUY-04, BUY-06, BUY-12, ADM-09 (Must) và ADM-11 (Should) trên nhánh
`feature/storefront-search-review-dashboard`. Tài liệu: [SRS](docs/storefront/SRS-storefront.md),
[test case](docs/storefront/test-case-tim-kiem-danh-gia.md).

- Demo: `.\start.ps1` tự thêm 2 banner, 3 trang chính sách mẫu (quy chế hoạt động, chính
  sách đổi trả, chính sách bảo mật), đánh dấu vài sách nổi bật và seed 1 đánh giá mẫu cho
  `buyer@bookhaven.local`, sau khi `OrderingDemoSeed`/`DemoEditions` đã chạy. Database demo
  cũ thiếu bảng mới: đổi tên/xóa `bookhaven-demo.db` nếu không cần giữ dữ liệu.
- Menu: **Trang chủ** (`/`, banner + sách nổi bật) → **Tìm sách** (tìm không dấu + lọc thể
  loại/định dạng/giá) → bấm tên shop trên thẻ sách để vào **trang shop** của seller. Buyer
  đã đăng nhập: **Tài khoản của tôi → Đánh giá của tôi** (chờ đánh giá sau khi đơn đã giao,
  xem lại đánh giá đã gửi). Admin: **Quản trị → Nội dung** (banner, sách nổi bật, trang
  chính sách) và **Tổng quan** (4 chỉ số ADM-11).
- Giao diện Razor dùng chung layout "Foliom Spatial Glass" (`_FoliomLayout.cshtml`, đã có từ
  PR #10) ở mọi trang mới của module này để nhất quán với trang chủ/Identity; trang quản trị
  tiếp tục dùng `_AdminLayout.cshtml` có sẵn.
- Tìm không dấu không phụ thuộc collation SQL Server — dùng cột `Product.NormalizedTitle`
  tính sẵn (xem `Services/Storefront/VietnameseSearch.cs`), chạy được trên cả SQLite và SQL
  Server.
- BR-13 (đánh giá): điều kiện là `Order.DeliveredAt` đã có giá trị (không dựa vào trạng thái
  hiện tại của đơn) + chưa đánh giá cặp (đơn, sản phẩm) đó — chốt chặn cuối là unique index
  `(OrderId, ProductId)` trên bảng `Review`.
- Upload ảnh banner: đuôi tệp + MIME + magic bytes + giới hạn 2 MB + tên tệp GUID, lưu trong
  `wwwroot/uploads/banners/` (ảnh công khai, khác ảnh bằng chứng đổi trả của Thuận phải lưu
  ngoài wwwroot).
- Kiểm tra: `dotnet run --project tests/BookHaven.Storefront.Checks` (60 kiểm tra: tìm kiếm
  không dấu, lọc thể loại/định dạng/giá, phân trang, toàn bộ ma trận BR-13, số liệu dashboard,
  kiểm tra upload banner, CRUD trang chính sách, demo seed không vi phạm khóa ngoại và chạy
  lại không lỗi).
- Migration `AddStorefront` chỉ thêm 3 bảng (`Reviews`, `Banners`, `StaticPages`) và 4 cột
  trên `Products`; đã rebase trên các migration mới nhất của develop.
- Bản giả cần thay khi ghép: `Models/Catalog/CatalogPlaceholder.cs` thêm 4 cột
  (`NormalizedTitle`, `IsFeatured`, `FeaturedSortOrder`, `CreatedAt` — Thắng mang sang
  `Product` thật khi SEL-02 merge); `Services/Storefront/SellerDisplay.cs` dùng email làm
  tên shop tạm thời (Hiệp thay bằng `Shop.Name` khi SEL-01 merge).

## Tài khoản test (Hiệp)

Chạy ở Development + SQLite, app tự tạo tài khoản test cho từng role (Admin, Buyer, Seller, seller đang chờ duyệt), dùng chung mật khẩu Admin nhập lúc khởi động. Danh sách và mục đích từng tài khoản: [docs/test-accounts.md](docs/test-accounts.md). **Không xóa hoặc đổi email các tài khoản này** trong `Data/AccountsDemoSeed.cs` — cả nhóm dùng chung để kiểm thử.

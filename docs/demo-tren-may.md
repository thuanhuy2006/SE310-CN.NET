# Chạy demo BookHaven trên máy (không deploy)

Nhóm không đưa web lên mạng. Buổi demo chạy trên máy cá nhân, được phép theo mục 8 của requirement v1.1. Có **2 máy**: máy chính và máy dự phòng. Cả hai chạy SQL Server LocalDB (database `BookHavenDemo`), HTTPS, VNPay sandbox và Gmail thật.

> Tài liệu này thuộc Phần 4 (P4-04 → P4-08). Phần database (tạo `BookHavenDemo`, nạp dữ liệu mẫu, backup) do Phần 3 viết trong [database/README.md](../database/README.md#chạy-bằng-sql-server-localdb-không-cần-docker). Ở đây chỉ dẫn link sang.

## 1. Cài máy demo (làm 1 lần)

1. Cài **.NET 10 SDK bản mới nhất** (từ 10.0.405). Kiểm tra bằng `dotnet --list-runtimes`: phải có `Microsoft.AspNetCore.App 10.0.16` trở lên. Thiếu bản này thì web và `dotnet ef` không chạy.
2. Cài **SQL Server LocalDB**. Kiểm tra bằng `sqllocaldb info`: phải thấy `MSSQLLocalDB`. Lệnh `sqlcmd` cũng phải chạy được.
3. Tin cậy chứng chỉ HTTPS của máy. Windows hỏi thì chọn **Yes**:
   ```powershell
   dotnet dev-certs https --trust
   ```
4. Lấy code mới nhất:
   ```powershell
   git checkout develop
   git pull
   ```
5. **Dung lượng:** LocalDB lưu database ở ổ C (`C:\Users\<tên>\`). Ổ C nên còn trống vài GB. Bộ dữ liệu demo (mục 6) để ở ổ khác, ví dụ ổ D.

## 2. Đặt mã VNPay và Gmail (mỗi máy 1 lần)

Mã VNPay sandbox và mật khẩu ứng dụng Gmail **chỉ gửi riêng** cho người giữ máy. Không commit, không dán vào nhóm chat. Mỗi máy đặt bằng `dotnet user-secrets` (lưu trong hồ sơ Windows, không nằm trong repo). Chạy từ thư mục có `BookHaven.sln`:

```powershell
# VNPay sandbox: có TmnCode là app tự bỏ trang giả lập
dotnet user-secrets set "VnPay:TmnCode" "<TmnCode>" --project src/BookHaven.Web
dotnet user-secrets set "VnPay:HashSecret" "<HashSecret>" --project src/BookHaven.Web

# Gmail của nhóm: UserName và FromAddress cùng là Gmail nhóm
dotnet user-secrets set "Email:Host" "smtp.gmail.com" --project src/BookHaven.Web
dotnet user-secrets set "Email:Port" "587" --project src/BookHaven.Web
dotnet user-secrets set "Email:Security" "StartTls" --project src/BookHaven.Web
dotnet user-secrets set "Email:UserName" "<gmail nhóm>" --project src/BookHaven.Web
dotnet user-secrets set "Email:Password" "<mật khẩu ứng dụng 16 ký tự>" --project src/BookHaven.Web
dotnet user-secrets set "Email:FromAddress" "<gmail nhóm>" --project src/BookHaven.Web
```

`dotnet user-secrets list --project src/BookHaven.Web` hiện cả giá trị bí mật, nên đừng chụp màn hình hay gửi kết quả lệnh này cho người khác.

Ghi chú về VNPay sandbox:

- Đăng ký tại `https://sandbox.vnpayment.vn/devreg/`. Form không nhận `localhost`, nên ô **Địa chỉ Website** ghi một tên miền ví dụ, như `https://bookhaven.example.com`, và ô **IPN URL** ghi `https://bookhaven.example.com/Buyer/Payment/VnPayIpn`. Hai ô này chỉ để đăng ký, không ảnh hưởng tới máy demo.
- Chạy `localhost` không cần IPN. Khi VNPay chuyển trình duyệt về `/Buyer/Payment/VnPayReturn`, app tự kiểm tra chữ ký và ghi nhận thanh toán đúng 1 lần. Địa chỉ trả về lấy theo địa chỉ đang mở web, nên dùng được cả `http` và `https`.
- Chỉ thanh toán bằng **thẻ test** VNPay gửi trong email đăng ký. Không quét QR hay nhập thẻ thật.

## 3. Tạo database demo

Làm theo mục [Chạy bằng SQL Server LocalDB](../database/README.md#chạy-bằng-sql-server-localdb-không-cần-docker) trong `database/README.md`: tạo `BookHavenDemo` bằng `dotnet ef database update` rồi nạp dữ liệu mẫu bằng `--seed-sql-demo`. Mật khẩu đặt ở `BootstrapAdmin__Password` lúc nạp là mật khẩu chung của mọi tài khoản mẫu ([danh sách tài khoản](test-accounts.md)).

Máy dự phòng không cần nạp lại từ đầu: khôi phục bộ dữ liệu demo của máy chính theo mục 6.

## 4. Chạy app bằng HTTPS

Mở PowerShell **mới** (để không dính biến môi trường cũ), ở thư mục có `BookHaven.sln`:

```powershell
$env:ASPNETCORE_ENVIRONMENT = 'Development'
$env:Database__Provider = 'SqlServer'
$env:ConnectionStrings__DefaultConnection = 'Server=(localdb)\mssqllocaldb;Database=BookHavenDemo;Trusted_Connection=True;TrustServerCertificate=True'
$env:BootstrapAdmin__Email = 'admin@bookhaven.local'
$env:BootstrapAdmin__Password = '<mật khẩu demo>'
dotnet run --project src\BookHaven.Web --no-launch-profile --urls "https://localhost:7100;http://localhost:5100"
```

- Mở `https://localhost:7100`. Thanh địa chỉ không có cảnh báo "Không bảo mật".
- Mở `http://localhost:5100` thì trình duyệt tự chuyển sang `https://localhost:7100`. Vì vậy link trong email (mặc định `http://localhost:5100`) vẫn dùng được, không cần đặt `Email:AppBaseUrl`.
- Dừng app bằng Ctrl+C.

Chạy nhanh bằng SQLite (không HTTPS, dùng khi tập hoặc thử): `.\start.ps1`. Script hỏi mật khẩu Admin và chạy ở `http://localhost:5100`. VNPay và Gmail vẫn lấy từ user-secrets.

## 5. Kiểm tra trước giờ demo

- [ ] `git status` sạch, đang ở `develop` mới nhất.
- [ ] Đã khôi phục bộ dữ liệu demo (mục 6) và chạy app theo mục 4.
- [ ] Admin › **Chạy job**: dòng quá hạn thanh toán ghi "**Tự hủy sau 15 phút**", BackgroundService đang bật. Nếu ghi số khác, đóng cửa sổ PowerShell và mở lại (xem mục 8).
- [ ] Thanh toán VNPay chuyển sang `sandbox.vnpayment.vn` (máy có mạng).
- [ ] Đặt 1 đơn COD bằng tài khoản người mua có email thật, nhận được email xác nhận.
- [ ] Đăng nhập được các tài khoản dùng trong kịch bản demo.
- [ ] Máy dự phòng đã khôi phục cùng bộ dữ liệu demo và chạy thử 1 lần.

## 6. Bộ dữ liệu demo: đóng gói và khôi phục

Bộ dữ liệu demo gồm **3 thứ, lấy trong cùng một lần dừng app**:

- `BookHavenDemo.bak`: database.
- `App_Data`: giấy tờ shop, PDF và ảnh giấy tờ ebook, ảnh bằng chứng đổi trả.
- `uploads`: ảnh bìa và ảnh tải lên trong `wwwroot/uploads`.

`.bak` chỉ chứa database. Thiếu 2 thư mục còn lại, hoặc lấy khác thời điểm với `.bak`, thì sẽ có sách trỏ tới tệp không tồn tại. Không commit bộ này lên Git.

### Đóng gói (trên máy chính)

Dừng app trước. Dán **cả khối** dưới đây vào PowerShell một lần. Khối lệnh dừng ngay khi có lỗi và không tạo bộ demo thiếu `.bak`. Thư mục tạm `moi` phải chưa tồn tại, khối lệnh sẽ báo nếu còn sót từ lần trước:

```powershell
& {
    $ErrorActionPreference = 'Stop'
    if (Test-Path D:\BookHavenDemoBundle\moi) { throw 'Thư mục D:\BookHavenDemoBundle\moi đã có (lần đóng gói trước dừng giữa chừng). Xóa hoặc đổi tên thư mục đó rồi thử lại.' }
    New-Item -ItemType Directory D:\BookHavenDemoBundle\moi | Out-Null
    sqlcmd --% -S "(localdb)\MSSQLLocalDB" -E -I -b -i database\backup.sql -v SourceDb=BookHavenDemo BackupPath="D:\BookHavenDemoBundle\moi\BookHavenDemo.bak"
    if ($LASTEXITCODE -ne 0 -or !(Test-Path D:\BookHavenDemoBundle\moi\BookHavenDemo.bak)) { throw 'Backup lỗi, chưa tạo bộ demo. Xóa thư mục D:\BookHavenDemoBundle\moi rồi thử lại.' }
    Copy-Item -Recurse src\BookHaven.Web\App_Data D:\BookHavenDemoBundle\moi\App_Data
    if (Test-Path src\BookHaven.Web\wwwroot\uploads) { Copy-Item -Recurse src\BookHaven.Web\wwwroot\uploads D:\BookHavenDemoBundle\moi\uploads }
    Rename-Item D:\BookHavenDemoBundle\moi ('bo-demo-' + (Get-Date -Format yyyyMMdd-HHmm))
    'Đã đóng gói bộ demo.'
}
```

Chép thư mục `bo-demo-...` sang máy dự phòng và một nơi lưu ngoài máy (USB, Drive nhóm).

### Khôi phục (trước mỗi lần tập và trước buổi demo)

**Khối lệnh này xóa `BookHavenDemo` đang có** rồi tạo lại từ bộ demo. Dừng app trước, sửa dòng `$b` thành đúng thư mục bộ demo, rồi dán **cả khối** vào PowerShell một lần. Khối lệnh kiểm tra bộ demo có `.bak` **trước khi xóa database**, và dừng ngay khi một bước lỗi:

```powershell
& {
    $ErrorActionPreference = 'Stop'
    $b = 'D:\BookHavenDemoBundle\bo-demo-20261220-1500'
    if (!(Test-Path "$b\BookHavenDemo.bak")) { throw "Không thấy $b\BookHavenDemo.bak. Chưa xóa gì." }
    New-Item -ItemType Directory -Force D:\BookHavenDemoBundle | Out-Null
    Copy-Item "$b\BookHavenDemo.bak" D:\BookHavenDemoBundle\khoi-phuc.bak -Force
    sqlcmd -S "(localdb)\MSSQLLocalDB" -E -b -Q "IF DB_ID('BookHavenDemo') IS NOT NULL BEGIN ALTER DATABASE BookHavenDemo SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE BookHavenDemo; END"
    if ($LASTEXITCODE -ne 0) { throw 'Không xóa được BookHavenDemo (app còn chạy?).' }
    sqlcmd --% -S "(localdb)\MSSQLLocalDB" -E -I -b -i database\restore.sql -v SourceDb=BookHavenDemo TargetDb=BookHavenDemo BackupPath="D:\BookHavenDemoBundle\khoi-phuc.bak"
    if ($LASTEXITCODE -ne 0) { throw 'Khôi phục database lỗi. Đừng chạy app, thử bộ demo khác.' }
    Remove-Item -Recurse -Force src\BookHaven.Web\App_Data, src\BookHaven.Web\wwwroot\uploads -ErrorAction SilentlyContinue
    Copy-Item -Recurse "$b\App_Data" src\BookHaven.Web\App_Data
    if (Test-Path "$b\uploads") { Copy-Item -Recurse "$b\uploads" src\BookHaven.Web\wwwroot\uploads }
    Remove-Item D:\BookHavenDemoBundle\khoi-phuc.bak
    'Đã khôi phục bộ demo.'
}
```

- `restore.sql` kiểm tra checksum và chạy `DBCC CHECKDB` sau khi khôi phục.
- Dòng `sqlcmd` có `--%` phải giữ đường dẫn **không dấu cách** và **gõ thẳng**, không dùng biến `$b`. Vì vậy khối lệnh chép `.bak` ra `khoi-phuc.bak` trước.
- Bộ demo đóng gói trước ngày 22/12/2026 thiếu cột của migration `AddEbookApprovedVersion`. Khôi phục xong phải chạy `dotnet ef database update --project src/BookHaven.Web` (với biến môi trường như mục 4) rồi mới mở app, sau đó đóng gói lại. Database SQLite cũ thì xóa để app tạo lại.
- Khôi phục xong thì đăng xuất, đăng nhập lại trên trình duyệt.

## 7. Khi có trục trặc lúc demo

| Tình huống | Cách xử lý |
|---|---|
| Mất mạng | `dotnet user-secrets remove "VnPay:TmnCode" --project src/BookHaven.Web`, chạy lại app → thanh toán dùng **trang giả lập**. Tắt gửi email: `dotnet user-secrets set "Email:Enabled" "false" --project src/BookHaven.Web` (thông báo trên web vẫn chạy). Có mạng lại thì đặt lại `VnPay:TmnCode` và xóa `Email:Enabled`. |
| Gmail không gửi được | Đơn hàng không bị ảnh hưởng, lỗi chỉ ghi log. Cho xem thông báo trên web (biểu tượng chuông). |
| Trình duyệt cảnh báo chứng chỉ | Chạy lại `dotnet dev-certs https --trust`, mở lại trình duyệt. |
| Cổng 7100 hoặc 5100 đang bận | Đổi số cổng trong `--urls`, ví dụ `https://localhost:7200;http://localhost:5200`, và đặt thêm `$env:Email__AppBaseUrl = 'https://localhost:7200'` trước `dotnet run` để link trong email trỏ đúng cổng mới. |
| Dữ liệu demo bị thao tác hỏng | Dừng app, khôi phục bộ demo (mục 6). |
| Máy chính hỏng | Chuyển sang máy dự phòng đã khôi phục sẵn cùng bộ demo. |
| Cả 2 máy trục trặc | Phát clip `demo-bookhaven-nhom-2.mp4` đã quay sẵn. |

## 8. Ghi chú khi tập demo

- **Thử nhanh đơn quá hạn thanh toán:** trước `dotnet run`, đặt `$env:Ordering__PaymentTimeout = '00:01:00'` (định dạng giờ:phút:giây; `'00:00:10'` là 10 giây). Hạn này cũng là hạn của trang VNPay. Thử xong thì **đóng cửa sổ PowerShell** để về lại 15 phút. Job tự chạy nền mỗi phút, không cần bấm "Chạy job".
- **Hạn đổi trả ở Development chỉ 5 phút** (`appsettings.Development.json`), nên đơn đã giao tự sang "Hoàn tất" sau 5 phút và demo được tới bước chi trả.
- **PowerShell 5.1** (có sẵn trên Windows):
  - `start.ps1` chạy được.
  - Lệnh `sqlcmd` có đường dẫn trong ngoặc kép phải giữ `--%` ngay sau `sqlcmd`.
  - `database/search.ps1` cần chạy `Add-Type -AssemblyName System.Net.Http` trong cùng cửa sổ trước, hoặc dùng PowerShell 7.

## 9. Số đo phi chức năng (P4-07, ngày 18/12/2026)

Đo trên máy chính: Ryzen 5 7535HS, RAM 16 GB, SSD NVMe, Windows 11, .NET 10.0.16, LocalDB SQL Server 2019. App chạy Development, 1 người dùng.

| Chỉ tiêu | Ngưỡng | Kết quả | Đạt |
|---|---|---|---|
| NFR-02: tìm kiếm không dấu, `BookHavenPerf` 1.003 sách, 5 từ khóa (`database/search.ps1`) | < 1 giây | 13–26 ms mỗi truy vấn | ✅ |
| NFR-01: trang chủ (máy chủ trả HTML, trung bình / lâu nhất) | < 3 giây | 10,8 / 11,1 ms | ✅ |
| NFR-01: trang chi tiết sách | < 3 giây | khoảng 5,8 / 6,6 ms | ✅ |
| NFR-01: danh mục, lọc thể loại, lọc + giá + sắp xếp | < 1 giây | 6,0 – 11,5 ms (lâu nhất 19,6 ms) | ✅ |
| NFR-01: giỏ hàng, đơn mua, Tủ ebook (đã đăng nhập) | < 1 giây | 4,6 – 7,2 ms (lâu nhất 17,6 ms) | ✅ |
| NFR-01: hiện xong nội dung chính trên Chrome (LCP, 360px) | < 3 giây | trang chủ 0,96 s; Tìm sách 0,22 s; chi tiết sách 0,21 s; giỏ hàng 0,13 s; thanh toán 0,16 s | ✅ |
| NFR-11: giao diện 360px trên Chrome và Edge (DevTools) | Hiển thị đúng | 6 trang người mua hiển thị đúng, không tràn ngang | ✅ |

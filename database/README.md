# Phần 3 · SQL Server, dữ liệu mẫu và sao lưu

## Chạy lần đầu trên Windows

Dùng PowerShell 7, Docker Desktop ở chế độ Linux containers và .NET SDK 10. Chạy từ thư mục có `BookHaven.sln`. Docker Compose tải SQL Server 2022 Developer và chấp nhận EULA của Microsoft cho môi trường phát triển, kiểm thử. Cần cổng 14333 và 5101 trống.

```powershell
.\database\bookhaven.ps1 Setup
.\database\bookhaven.ps1 Password
.\database\bookhaven.ps1 Run
```

Mở [trang chủ](http://localhost:5101/) hoặc [danh mục](http://localhost:5101/Buyer/Catalog). Đăng nhập bằng mật khẩu vừa hiển thị và một trong các email sau.

| Tài khoản | Mục đích |
|---|---|
| admin@bookhaven.local | Quản trị và báo cáo |
| buyer@bookhaven.local | Xem các đơn hàng mẫu |
| seller.test@bookhaven.local | Quản lý Shop Test |
| shop1@bookhaven.local đến shop7@bookhaven.local | Đối chiếu dữ liệu từng shop |
| pending.test@bookhaven.local | Kiểm thử phê duyệt shop |

Xem thêm [tài khoản của nhóm](../docs/test-accounts.md). Dùng Ctrl+C để dừng web. Lệnh `.\database\bookhaven.ps1 Stop` dừng SQL Server, giữ volume. Lần sau chỉ cần `Run`. Khi nhóm thêm migration, dừng web, chạy `Backup` rồi chạy lại `Setup`. Migration `RemoveBannersAddNormalizedPublisher` của nhóm xóa bảng Banners cũ.

- `Setup` dùng EF Core Code First để tạo hoặc cập nhật schema. Sau đó lệnh `--seed-sql-demo` chạy trong Development rồi thoát. `Run` không tự chạy migration hoặc nạp đơn mẫu.
- `start.ps1` vẫn dùng SQLite ở cổng 5100 như trước. Script SQL phục hồi biến môi trường khi thoát. Không dùng migration SQL Server cho SQLite.
- SQL Server chỉ mở tại `127.0.0.1,14333`. Mật khẩu ngẫu nhiên cho SQL, ứng dụng và người dùng demo được lưu riêng theo tài khoản Windows bằng Export-Clixml trong `%LOCALAPPDATA%\BookHaven-*.xml`. Giữ các file này cùng môi trường Docker hiện tại. Không commit hoặc gửi mật khẩu, file XML, file .bak cho người khác.
- SSMS là công cụ tùy chọn. Có thể cài bằng `winget install --id Microsoft.SQLServerManagementStudio.22 --exact --source winget` và xác nhận quyền quản trị Windows. Để xem bằng SSMS, chọn SQL Server Authentication, máy chủ `127.0.0.1,14333`, database `BookHavenDemo`, login `BookHavenApp`, mật khẩu từ `.\database\bookhaven.ps1 SqlPassword`. Bật Trust server certificate cho máy demo. Login này có quyền đọc và ghi dữ liệu. Script dùng tài khoản quản trị riêng cho migration và backup.
- Nếu Docker chưa chạy, mở Docker Desktop và chờ engine sẵn sàng. Nếu cổng 14333 đã có dịch vụ khác, đổi đồng thời cổng host trong compose.yaml và bookhaven.ps1. Tránh xóa volume để xử lý lỗi đăng nhập.

## Dữ liệu mẫu và kiểm tra

```powershell
.\database\bookhaven.ps1 Check
```

Trên database mới, cấu hình mặc định tạo 14 tài khoản, 10 shop đã duyệt, 1 shop chờ duyệt, 300 đầu sách, 332 SKU, 22 đơn và 16 vận đơn. Bộ dữ liệu chung gồm 1 đơn kèm đánh giá và 1 đơn có 2 ebook. 20 đơn COD còn lại được tạo qua giỏ hàng và checkout, có các bước xác nhận, giao, hoàn tất hoặc hủy. Các tên sách bổ sung theo tập là dữ liệu giả lập. Ngoài ra có 3 sách **chờ duyệt** của Shop Test (`seller.test@`) để demo kiểm duyệt, và mọi SKU ebook được gắn 1 bản sao PDF mẫu cùng ảnh giấy tờ mẫu (`src/BookHaven.Web/Data/SeedFiles`, lưu vào `src/BookHaven.Web/App_Data/ebooks`), nên mua, đọc và tải ebook được ngay.

`-Books` từ 200 đến 500 chọn BookHavenDemo. Từ 1000 đến 5000 chọn BookHavenPerf. Số lượng là mức tối thiểu. Chạy lại không xóa sách nếu giảm số lượng. Seed nhận diện sách theo tên, shop theo chủ và đơn theo ghi chú `BookHaven demo #NN` của buyer mẫu. Không sửa các ghi chú này nếu cần chạy lại. Đơn dùng giao dịch riêng theo nghiệp vụ. Nếu seed bị gián đoạn, kiểm tra giỏ buyer và các đơn đã tạo trước khi chạy lại. Script không tự dọn giỏ.

`Check` kiểm tra số sách, shop, trạng thái đơn, SKU, tiêu đề tìm kiếm và tổng tiền đơn. Kỳ vọng trạng thái dành cho bản demo vừa tạo. Trạng thái có thể thay đổi sau khi người dùng thao tác hoặc job chạy.

### Đo tìm kiếm với 5.000 sách

```powershell
.\database\bookhaven.ps1 Setup -Books 5000
.\database\bookhaven.ps1 Run -Books 5000
```

Trong cửa sổ PowerShell thứ hai, chạy `.\database\search.ps1`. Script gửi một truy vấn làm nóng rồi đo HTTP cho 5 từ khóa không dấu, kiểm tra có kết quả và mỗi truy vấn dưới 1 giây. Dừng web demo trước khi chạy bản hiệu năng vì cùng dùng cổng 5101.

## Sao lưu và phục hồi thử

Dừng web và các tiến trình ghi dữ liệu trước khi đối chiếu. Các đường dẫn tương đối tính từ thư mục chứa solution. Chỉ phục hồi bản sao lưu đáng tin cậy.

```powershell
.\database\bookhaven.ps1 Backup
$bak = Get-ChildItem .\database\backups\BookHavenDemo_*.bak |
    Sort-Object LastWriteTime -Descending | Select-Object -First 1
$copy = 'BookHavenTest_' + (Get-Date -Format yyyyMMdd_HHmmss)
.\database\bookhaven.ps1 Restore -File $bak.FullName -Target $copy
.\database\bookhaven.ps1 Compare -Target $copy
```

- `backup.sql` tạo bản full COPY_ONLY có CHECKSUM, nén (trừ bản Express/LocalDB, không hỗ trợ nén) và RESTORE VERIFYONLY. Sau đó script xuất .bak từ container ra `database/backups`. Sao chép bản cần giữ sang nơi lưu trữ an toàn khác máy. Backup chỉ chứa CSDL. Ảnh, ebook và tệp upload nằm ngoài CSDL phải được lưu riêng.
- `restore.sql` kiểm tra checksum, chuyển file dữ liệu và log sang đường dẫn mới rồi chạy DBCC CHECKDB. Script từ chối database đích đã tồn tại. Các file logic theo mặc định của EF là tên database nguồn và tên đó cộng `_log`. Phục hồi trên SQL Server mới cần ánh xạ lại login nếu khác máy.
- `compare.sql` đối chiếu mọi dòng theo hai chiều trên tất cả bảng dbo của BookHaven. Nếu nguồn đã thay đổi sau backup thì kết quả có thể khác. Script không đồng bộ hoặc ghi đè. Bản phục hồi có tên riêng để kiểm tra trong SSMS.
- Khi sao lưu, phục hồi hoặc so sánh BookHavenPerf, thêm `-Books 5000` vào cả ba lệnh và chọn file `BookHavenPerf_*.bak`.

## Chạy bằng SQL Server LocalDB (không cần Docker)

Dùng khi máy không có Docker, ví dụ máy demo. Cần .NET 10 bản mới nhất và SQL Server LocalDB (`sqllocaldb info` để kiểm tra). Chạy từ thư mục có `BookHaven.sln`. Tên database phải là `BookHavenDemo` (200–500 sách) hoặc `BookHavenPerf` (1.000–5.000 sách), lệnh nạp dữ liệu từ chối tên khác.

```powershell
$env:ASPNETCORE_ENVIRONMENT = 'Development'; $env:DOTNET_ENVIRONMENT = 'Development'
$env:Database__Provider = 'SqlServer'
$env:ConnectionStrings__DefaultConnection = 'Server=(localdb)\mssqllocaldb;Database=BookHavenDemo;Trusted_Connection=True;TrustServerCertificate=True'
$env:BootstrapAdmin__Email = 'admin@bookhaven.local'
$env:BootstrapAdmin__Password = '<mật khẩu tự chọn>'   # dùng chung cho mọi tài khoản mẫu
dotnet tool restore
dotnet ef database update --project src/BookHaven.Web
dotnet run --project src/BookHaven.Web --no-launch-profile -- --seed-sql-demo
dotnet run --project src/BookHaven.Web --no-launch-profile --urls http://localhost:5100
```

- Lệnh `--seed-sql-demo` nạp dữ liệu rồi thoát. Chạy lại không tạo trùng. Muốn 1.000 sách: đổi `Database=BookHavenPerf` và đặt `$env:Demo__Books = 1000` trước lệnh nạp.
- Sao lưu và phục hồi bằng `sqlcmd` (thư mục chứa file `.bak` phải có sẵn; `backup.sql` từ chối ghi đè file `.bak` đã có và `restore.sql` từ chối database đích đã tồn tại, nên mỗi lần dùng tên mới hoặc xóa bản cũ trước). Trong PowerShell, giữ `--%` ngay sau `sqlcmd`: nếu thiếu, PowerShell bỏ dấu ngoặc kép quanh đường dẫn và `sqlcmd` báo `Invalid argument`. Trong cmd thì bỏ `--%`.

```powershell
New-Item -ItemType Directory -Force D:\BookHavenBackup | Out-Null
sqlcmd --% -S "(localdb)\MSSQLLocalDB" -E -I -b -i database\backup.sql -v SourceDb=BookHavenDemo BackupPath="D:\BookHavenBackup\demo.bak"
sqlcmd --% -S "(localdb)\MSSQLLocalDB" -E -I -b -i database\restore.sql -v SourceDb=BookHavenDemo TargetDb=BookHavenRestore BackupPath="D:\BookHavenBackup\demo.bak"
sqlcmd -S "(localdb)\MSSQLLocalDB" -E -I -b -i database\compare.sql -v SourceDb=BookHavenDemo TargetDb=BookHavenRestore
sqlcmd -S "(localdb)\MSSQLLocalDB" -E -I -b -i database\check.sql -v SourceDb=BookHavenDemo BookCount=300
```

- Bản `sqlcmd` viết bằng Go (cài qua `winget`) có thể không nhận tên `(localdb)`. Khi đó lấy địa chỉ `np:\\.\pipe\...` từ `sqllocaldb info MSSQLLocalDB` và truyền vào `-S`.
- `.bak` tạo trên SQL Server 2022 không khôi phục được trên bản 2019. Máy đóng gói và máy nhận nên cùng phiên bản.
- `.bak` chỉ chứa database. Muốn chuyển bộ demo sang máy khác, chép kèm `src/BookHaven.Web/App_Data` (giấy tờ shop, PDF ebook) và `src/BookHaven.Web/wwwroot/uploads` (ảnh bìa), lấy cùng lúc với `.bak`.

## Kết quả chạy thử ngày 16/12/2026

| Hạng mục | Kết quả trên máy phát triển |
|---|---|
| SQL Server 2022 Developer | Áp dụng đủ 11 migration đến AddEbookFiles |
| Chạy lại Setup trên BookHavenDemo | 32 bảng khớp bản trước khi chạy lại |
| Backup và Restore | 32 bảng khớp, từ chối ghi đè đích đã tồn tại |
| Tìm kiếm BookHavenPerf | 5.000 sách, 5 truy vấn sau làm nóng mất 36–72 ms mỗi truy vấn |
| LocalDB SQL Server 2022, chạy lại ngày 22/12/2026 sau migration `AddEbookApprovedVersion` | Sao lưu, khôi phục, 32 bảng khớp, `check.sql` đạt ([ảnh kết quả lệnh](../docs/bao-cao/anh/p3-sao-luu-khoi-phuc.jpg)) |
| SQLite | Cả 5 chương trình kiểm thử .NET đều đạt |

Đây là phép đo cục bộ, một người dùng. Môi trường demo dùng mật khẩu chung cho các tài khoản web và không dành cho triển khai công khai.

# Test trên giao diện (Playwright)

Chạy app thật trên database riêng, thao tác bằng Chrome, chụp ảnh từng bước và ghi Đạt / Không đạt. Kết quả gần nhất: [docs/ket-qua-test-tron-luong.md](../../docs/ket-qua-test-tron-luong.md).

| File | Nội dung |
|---|---|
| `tron_luong.py` | 24 ca E2E: từ đăng ký, bán, mua, đổi trả tới chi trả |
| `chuc_nang.py` | 25 ca FN: từng chức năng và các trường hợp bị chặn |
| `ra_soat.py` | 21 ca RS: dữ liệu xấu, hai cửa sổ cùng lúc, trả tiền trễ, và bấm mọi liên kết theo từng vai trò |
| `quay_demo.py` | Quay clip demo MP4 khoảng 4 phút rưỡi, có con trỏ và phụ đề |
| `harness.py` | Bật app, nhận email trên máy, đọc database, chụp ảnh |

## Chuẩn bị (1 lần)

Cần Windows, Chrome, Python 3.12, .NET như trong [README](../../README.md). Chạy tại thư mục có `BookHaven.sln`:

```powershell
py -m venv $env:TEMP\bh-e2e\venv
& $env:TEMP\bh-e2e\venv\Scripts\pip install playwright==1.66.1 aiosmtpd pillow imageio-ffmpeg
```

## Chạy trên SQLite

```powershell
dotnet publish src/BookHaven.Web -c Release -o $env:TEMP\bh-e2e\app
Copy-Item src\BookHaven.Web\Data\SeedFiles $env:TEMP\bh-e2e\app\Data\SeedFiles -Recurse -Force   # PDF mẫu, bản publish không kèm
$env:E2E_APP_DIR  = "$env:TEMP\bh-e2e\app"
$env:E2E_WORK_DIR = "$env:TEMP\bh-e2e\lan-1"     # mỗi lần chạy dùng một thư mục mới
$env:E2E_SHOT_DIR = "$env:TEMP\bh-e2e\anh-1"
$env:PYTHONIOENCODING = 'utf-8'
& $env:TEMP\bh-e2e\venv\Scripts\python tests\e2e\tron_luong.py
```

Đổi `E2E_WORK_DIR` rồi chạy `chuc_nang.py`, `ra_soat.py`. Hai bộ đầu mất khoảng 1 phút rưỡi, `ra_soat.py` khoảng 3 phút. `quay_demo.py` chạy bằng thời lượng clip, tệp MP4 nằm trong `E2E_SHOT_DIR`, không commit lên Git.

## Chạy trên SQL Server LocalDB

Tên database bắt buộc là `BookHavenDemo` (lệnh nạp dữ liệu từ chối tên khác). **Lệnh `drop` xóa hẳn database này**: máy đang giữ bộ dữ liệu demo thì không chạy ở đó. Test cần database trống vì mỗi lần chạy dùng mật khẩu mới.

```powershell
$env:Database__Provider = 'SqlServer'
$env:ConnectionStrings__DefaultConnection = 'Server=(localdb)\mssqllocaldb;Database=BookHavenDemo;Trusted_Connection=True;TrustServerCertificate=True'
$env:E2E_SQL_CONNECTION = $env:ConnectionStrings__DefaultConnection
dotnet ef database drop -f --project src/BookHaven.Web
dotnet ef database update --project src/BookHaven.Web
& $env:TEMP\bh-e2e\venv\Scripts\python tests\e2e\tron_luong.py
```

## Biến môi trường

| Biến | Ý nghĩa |
|---|---|
| `E2E_APP_DIR`, `E2E_WORK_DIR`, `E2E_SHOT_DIR` | Bắt buộc: bản publish, thư mục làm việc (database, log, kết quả JSON), thư mục ảnh |
| `E2E_SQL_CONNECTION` | Đặt thì chạy SQL Server, bỏ trống thì SQLite |
| `E2E_DOTNET` | Đường dẫn `dotnet.exe` nếu runtime 10.0.16 không nằm trong PATH |
| `E2E_PORT`, `E2E_SMTP_PORT` | Mặc định 5190 và 2590. Đổi khi chạy 2 bộ cùng lúc |
| `E2E_BROWSER` | Mặc định `chrome` |
| `E2E_STOP_ON_FAIL` | Đặt giá trị bất kỳ để dừng ở ca hỏng đầu tiên |

Mật khẩu sinh ngẫu nhiên mỗi lần, không ghi ra file. Email đi vào máy chủ SMTP giả trên máy, VNPay dùng trang giả lập, nên không có gì gửi ra ngoài.

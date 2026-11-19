$ErrorActionPreference = 'Stop'
$taskDotnet = Get-Command dotnet -ErrorAction SilentlyContinue | Select-Object -ExpandProperty Source
$taskLocalSdk = Join-Path $env:USERPROFILE '.codex\runtimes\dotnet-10\dotnet.exe'
if (Test-Path -LiteralPath $taskLocalSdk) { $taskDotnet = $taskLocalSdk }
if (!$taskDotnet) { throw 'Cài .NET 10 SDK trước khi chạy.' }
$taskPassword = Read-Host 'Mật khẩu Admin (lần đầu: chữ hoa/thường, số, ký tự đặc biệt)' -AsSecureString
try {
    $env:BootstrapAdmin__Email = 'admin@bookhaven.local'
    $env:BootstrapAdmin__Password = [System.Net.NetworkCredential]::new('', $taskPassword).Password
    $env:ASPNETCORE_ENVIRONMENT = 'Development'
    & $taskDotnet run --project (Join-Path $PSScriptRoot 'src\BookHaven.Web') --no-launch-profile --urls 'http://localhost:5100'
    if ($LASTEXITCODE -ne 0) { throw 'Không khởi động được ứng dụng. Xem lỗi phía trên.' }
} finally {
    Remove-Item Env:BootstrapAdmin__Password -ErrorAction SilentlyContinue
    Remove-Item Env:BootstrapAdmin__Email -ErrorAction SilentlyContinue
}

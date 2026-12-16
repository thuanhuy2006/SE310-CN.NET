param(
    [ValidateSet('Setup','Run','Check','Backup','Restore','Compare','Stop','Password','SqlPassword')]
    [string]$Action = 'Setup',
    [ValidateRange(200,5000)][int]$Books = 300,
    [string]$File,
    [ValidatePattern('^[A-Za-z][A-Za-z0-9_]{0,79}$')]
    [string]$Target = ('BookHavenRestore_' + (Get-Date -Format yyyyMMdd_HHmmss))
)
$ErrorActionPreference = 'Stop'
if ($Books -gt 500 -and $Books -lt 1000) { throw 'Use 200-500 or 1000-5000 books.' }
$db = if ($Books -ge 1000) { 'BookHavenPerf' } else { 'BookHavenDemo' }
$root = Split-Path $PSScriptRoot
$web = Join-Path $root 'src/BookHaven.Web'
$compose = @('compose','-f',(Join-Path $PSScriptRoot 'compose.yaml'))
$variables = @('DOTNET_ROOT','PATH','MSSQL_SA_PASSWORD','SQLCMDPASSWORD','SourceDb','BookCount',
    'BackupPath','TargetDb','AppPassword','ASPNETCORE_ENVIRONMENT','DOTNET_ENVIRONMENT','Database__Provider',
    'ConnectionStrings__DefaultConnection','BootstrapAdmin__Email','BootstrapAdmin__Password','Demo__Books')
$saved = @{}
foreach ($name in $variables) { $saved[$name] = [Environment]::GetEnvironmentVariable($name) }

function Get-LocalPassword([string]$name) {
    $path = Join-Path $env:LOCALAPPDATA "BookHaven-$name.xml"
    if (!(Test-Path -LiteralPath $path)) {
        if ($Action -ne 'Setup') { throw "Run Setup first. Missing $path" }
        $value = ConvertTo-SecureString ('Bh1!' + [guid]::NewGuid().ToString('N')) -AsPlainText -Force
        [pscredential]::new($name,$value) | Export-Clixml -LiteralPath $path -NoClobber
    }
    (Import-Clixml -LiteralPath $path).GetNetworkCredential().Password
}
function Assert-Success([string]$step) {
    if ($LASTEXITCODE -ne 0) { throw "$step failed ($LASTEXITCODE)." }
}
function Invoke-DemoSql([string]$scriptName) {
    Get-Content -Raw (Join-Path $PSScriptRoot $scriptName) |
        docker @compose exec -T -e SQLCMDPASSWORD -e SourceDb -e BookCount -e BackupPath -e TargetDb -e AppPassword sql /opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -C -b -W
    Assert-Success $scriptName
}

Push-Location $root
try {
    if ($Action -eq 'SqlPassword') { Get-LocalPassword 'SqlApp'; return }
    if ($Action -eq 'Password') { Get-LocalPassword 'DemoUser'; return }
    $env:MSSQL_SA_PASSWORD = Get-LocalPassword 'SqlDev'
    if ($Action -eq 'Stop') {
        docker @compose stop sql
        Assert-Success 'Stop'
        return
    }
    docker @compose up -d --wait sql
    Assert-Success 'SQL Server'
    $env:SQLCMDPASSWORD = $env:MSSQL_SA_PASSWORD
    $env:SourceDb = $db
    $env:BookCount = $Books
    if ($Action -eq 'Check') { Invoke-DemoSql 'check.sql'; return }
    if ($Action -eq 'Compare') {
        if (!$PSBoundParameters.ContainsKey('Target')) { throw 'Specify -Target for Compare.' }
        $env:TargetDb = $Target
        Invoke-DemoSql 'compare.sql'
        return
    }
    if ($Action -eq 'Backup') {
        $folder = Join-Path $PSScriptRoot 'backups'
        New-Item -ItemType Directory -Force $folder | Out-Null
        $name = $db + '_' + (Get-Date -Format yyyyMMdd_HHmmss_fff) + '.bak'
        $env:BackupPath = "/var/opt/mssql/data/$name"
        $destination = Join-Path $folder $name
        if (Test-Path -LiteralPath $destination) { throw 'Backup already exists.' }
        Invoke-DemoSql 'backup.sql'
        docker @compose cp "sql:$env:BackupPath" $destination
        Assert-Success 'Export backup'
        Write-Output $destination
        return
    }
    if ($Action -eq 'Restore') {
        if (!$File -or $File -notlike '*.bak' -or !(Test-Path -LiteralPath $File -PathType Leaf)) {
            throw 'Specify -File with a trusted .bak path (absolute or relative to repository root).'
        }
        $env:TargetDb = $Target
        $env:BackupPath = '/var/opt/mssql/data/' + [guid]::NewGuid().ToString('N') + '.bak'
        docker @compose cp (Resolve-Path -LiteralPath $File).Path "sql:$env:BackupPath"
        Assert-Success 'Import backup'
        try {
            Invoke-DemoSql 'restore.sql'
            Write-Output "Restored $Target"
        } finally {
            docker @compose exec -T sql rm -f -- $env:BackupPath
        }
        return
    }

    $sdk = Join-Path $HOME '.codex\runtimes\dotnet-10'
    if (Test-Path "$sdk\dotnet.exe") {
        $env:DOTNET_ROOT = $sdk
        $env:PATH = "$sdk;$env:PATH"
    }
    $env:DOTNET_ENVIRONMENT = $env:ASPNETCORE_ENVIRONMENT = 'Development'
    $env:Database__Provider = 'SqlServer'
    $server = "Server=127.0.0.1,14333;Database=$db;TrustServerCertificate=True"
    $env:ConnectionStrings__DefaultConnection = "$server;User Id=sa;Password=$env:MSSQL_SA_PASSWORD"
    $env:BootstrapAdmin__Email = $env:BootstrapAdmin__Password = $null
    $env:AppPassword = Get-LocalPassword 'SqlApp'
    if ($Action -eq 'Setup') {
        dotnet tool restore
        Assert-Success 'Tool restore'
        dotnet restore $web
        Assert-Success 'Project restore'
        dotnet ef database update --project $web
        Assert-Success 'Migrations'
        Invoke-DemoSql 'login.sql'
    }
    $env:ConnectionStrings__DefaultConnection = "$server;User Id=BookHavenApp;Password=$env:AppPassword"
    $env:MSSQL_SA_PASSWORD = $env:SQLCMDPASSWORD = $null
    if ($Action -eq 'Setup') {
        $env:Demo__Books = $Books
        $env:BootstrapAdmin__Email = 'admin@bookhaven.local'
        $env:BootstrapAdmin__Password = Get-LocalPassword 'DemoUser'
        dotnet run --no-build --project $web --no-launch-profile -- --seed-sql-demo
        Assert-Success 'Seed'
        $env:SQLCMDPASSWORD = $env:MSSQL_SA_PASSWORD = Get-LocalPassword 'SqlDev'
        Invoke-DemoSql 'check.sql'
    } else {
        dotnet run --project $web --no-launch-profile --urls http://localhost:5101
        Assert-Success 'Run'
    }
} finally {
    Pop-Location
    foreach ($name in $variables) { [Environment]::SetEnvironmentVariable($name,$saved[$name]) }
}

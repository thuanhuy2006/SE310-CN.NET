param([Parameter(Mandatory = $true)][string]$BaseUrl)

$ErrorActionPreference = 'Stop'
$BaseUrl = $BaseUrl.TrimEnd('/')
function Get-Ok([string]$Path) {
    $response = Invoke-WebRequest -UseBasicParsing -Uri "$BaseUrl$Path" -MaximumRedirection 0
    if ($response.StatusCode -ne 200) { throw "$Path returned $($response.StatusCode)" }
    Write-Host "200 $Path"
    $response
}

$shop = Get-Ok '/shop/'
$asset = [regex]::Match($shop.Content, 'src="(/shop/assets/[^"/]+\.js)"')
if (-not $asset.Success) { throw 'Missing built shop JavaScript' }
$js = Get-Ok $asset.Groups[1].Value
if ($js.Headers['Content-Type'] -notmatch 'javascript') { throw 'Invalid JavaScript content type' }
$stylesheet = [regex]::Match($shop.Content, 'href="(/shop/assets/[^"/]+\.css)"')
if (-not $stylesheet.Success) { throw 'Missing built shop stylesheet' }
$css = Get-Ok $stylesheet.Groups[1].Value
if ($css.Headers['Content-Type'] -notmatch 'text/css') { throw 'Invalid stylesheet content type' }
foreach ($path in '/', '/Home/Privacy', '/Buyer/Catalog', '/Identity/Account/Login') {
    $null = Get-Ok $path
}

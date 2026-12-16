# Run while bookhaven.ps1 Run -Books 5000 is serving on port 5101.
$ErrorActionPreference = 'Stop'
$base = 'http://localhost:5101/Buyer/Catalog?Q='
$terms = @('lap trinh', 'ky nang', 'lich su', 'du lieu', 'tai chinh')
$client = [System.Net.Http.HttpClient]::new()
try {
    # Warm up Razor, EF and the connection pool before measuring HTTP responses.
    $null = $client.GetStringAsync($base + 'lap%20trinh').GetAwaiter().GetResult()
    foreach ($term in $terms) {
        $url = $base + [uri]::EscapeDataString($term)
        $timer = [Diagnostics.Stopwatch]::StartNew()
        $html = $client.GetStringAsync($url).GetAwaiter().GetResult()
        $timer.Stop()
        if ($html -notmatch 'role="status">\s*<strong>([1-9][0-9]*)</strong>') { throw "No results for $term" }
        [pscustomobject]@{ Query = $term; Results = $Matches[1]; Milliseconds = $timer.ElapsedMilliseconds }
        if ($timer.ElapsedMilliseconds -ge 1000) { throw "Search exceeded 1 second: $term" }
    }
} finally {
    $client.Dispose()
}

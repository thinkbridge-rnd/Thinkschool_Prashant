# Day 11: runs the 4 load tests in order and prints one table.
#
#   1. no index   + slow endpoint (N+1)      -> the "before" picture
#   2. no index   + fast endpoint (1 query)  -> what fixing only the N+1 gives
#   3. with index + slow endpoint (N+1)      -> what fixing only the index gives
#   4. with index + fast endpoint (1 query)  -> both fixes, the "after" picture
#
# Start the API first, in another window:   cd QuotesApi; dotnet run --launch-profile http
# Then, from day-11\piece-1:                 .\run-load-tests.ps1
#                                             .\run-load-tests.ps1 -K6 C:\tools\k6.exe -Vus 10 -Duration 30s

param(
    [string]$K6 = "k6",                          # path to k6.exe if it is not on PATH
    [int]$Vus = 10,                              # parallel virtual users
    [string]$Duration = "30s",                   # length of each test
    [string]$SqlServer = "localhost\SQLEXPRESS",
    [string]$Database = "QuotesDay11",
    [string]$BaseUrl = "http://localhost:5235"
)

$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot
New-Item -ItemType Directory -Force results | Out-Null

function Invoke-Sql([string]$file) {
    sqlcmd -S $SqlServer -d $Database -E -l 60 -t 120 -W -i $file | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "sqlcmd failed on $file" }
}

function Invoke-LoadTest([string]$variant, [string]$label) {
    Write-Host "`n--- $label ---" -ForegroundColor Cyan
    # One warm-up request so the first-call costs (JIT, query compilation) are not measured.
    Invoke-WebRequest -UseBasicParsing "$BaseUrl/api/authors/latest-quotes/$variant" -TimeoutSec 120 | Out-Null
    & $K6 run --quiet -e VARIANT=$variant -e LABEL=$label -e VUS=$Vus -e DURATION=$Duration -e BASE_URL=$BaseUrl load-tests\latest-quotes.js
}

# Is the API up?
try { Invoke-WebRequest -UseBasicParsing "$BaseUrl/health" -TimeoutSec 10 | Out-Null }
catch { throw "The API is not running on $BaseUrl. Start it first: cd QuotesApi; dotnet run --launch-profile http" }

Invoke-Sql "sql\02-drop-index.sql"
Invoke-LoadTest "slow" "1-slow-no-index"
Invoke-LoadTest "fast" "2-fast-no-index"

Invoke-Sql "sql\04-add-index.sql"
Invoke-LoadTest "slow" "3-slow-with-index"
Invoke-LoadTest "fast" "4-fast-with-index"

# Summary table from the JSON files k6 wrote.
Write-Host "`n=== Summary ($Vus VUs, $Duration each) ===" -ForegroundColor Green
Get-ChildItem results\*.json | Sort-Object Name | ForEach-Object {
    $r = Get-Content $_.FullName -Raw | ConvertFrom-Json
    [pscustomobject]@{
        Test      = $r.label
        Requests  = $r.requests
        'Req/s'   = [math]::Round($r.requestsPerSecond, 1)
        'p50 ms'  = [math]::Round($r.p50, 1)
        'p99 ms'  = [math]::Round($r.p99, 1)
        'Failed%' = [math]::Round($r.failedRate * 100, 2)
    }
} | Format-Table -AutoSize

# Day 11: load-tests one endpoint and prints p50/p99.
#
#   -Test slow   (default) drops the index, then tests /latest-quotes/slow    -> results\slow-no-index.json
#   -Test fixed            adds the index back, then tests /latest-quotes/fixed -> results\fixed-with-index.json
#
# Start the API first, in another window:   cd QuotesApi; dotnet run --launch-profile http
# Then, from day-11\piece-1:                 .\run-load-tests.ps1
#                                             .\run-load-tests.ps1 -Test fixed
#                                             .\run-load-tests.ps1 -K6 C:\tools\k6.exe -Vus 10 -Duration 30s

param(
    [ValidateSet("slow", "fixed")]
    [string]$Test = "slow",                      # which endpoint to test
    [string]$K6 = "k6",                          # path to k6.exe if it is not on PATH
    [int]$Vus = 10,                              # parallel virtual users
    [string]$Duration = "30s",                   # length of the test
    [string]$SqlServer = "localhost\SQLEXPRESS",
    [string]$Database = "QuotesDay11",
    [string]$BaseUrl = "http://localhost:5235"
)

$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot
New-Item -ItemType Directory -Force results | Out-Null

# Is the API up?
try { Invoke-WebRequest -UseBasicParsing "$BaseUrl/health" -TimeoutSec 10 | Out-Null }
catch { throw "The API is not running on $BaseUrl. Start it first: cd QuotesApi; dotnet run --launch-profile http" }

# slow = the problem (index missing).   fixed = the fix (index back).
if ($Test -eq "slow") { $sqlFile = "sql\02-drop-index.sql"; $label = "slow-no-index" }
else                  { $sqlFile = "sql\04-add-index.sql";  $label = "fixed-with-index" }

# -I = QUOTED_IDENTIFIER ON (needed for the filtered index). -t 0 = no timeout (an index build can be slow on a busy laptop).
sqlcmd -S $SqlServer -d $Database -E -I -l 60 -t 0 -W -i $sqlFile | Out-Null
if ($LASTEXITCODE -ne 0) { throw "sqlcmd failed on $sqlFile" }

# One warm-up request so first-call costs (JIT, query compilation) are not measured.
Write-Host "Warm-up request..." -ForegroundColor Cyan
Invoke-WebRequest -UseBasicParsing "$BaseUrl/api/authors/latest-quotes/$Test" -TimeoutSec 180 | Out-Null

# The load test: p50 / p90 / p99 printed at the end, full numbers in results\<label>.json
& $K6 run --quiet -e ENDPOINT=$Test -e LABEL=$label -e VUS=$Vus -e DURATION=$Duration -e BASE_URL=$BaseUrl load-tests\latest-quotes.js

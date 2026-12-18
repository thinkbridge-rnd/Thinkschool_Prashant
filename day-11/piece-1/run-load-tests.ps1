# Day 11: load-tests the slow endpoint with the index missing, and prints p50/p99.
#
# Start the API first, in another window:   cd QuotesApi; dotnet run --launch-profile http
# Then, from day-11\piece-1:                 .\run-load-tests.ps1
#                                             .\run-load-tests.ps1 -K6 C:\tools\k6.exe -Vus 10 -Duration 30s

param(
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

# Make sure the index is missing: that is the state being profiled.
sqlcmd -S $SqlServer -d $Database -E -l 60 -t 120 -W -i "sql\02-drop-index.sql" | Out-Null
if ($LASTEXITCODE -ne 0) { throw "sqlcmd failed on sql\02-drop-index.sql" }

# One warm-up request so first-call costs (JIT, query compilation) are not measured.
Write-Host "Warm-up request..." -ForegroundColor Cyan
Invoke-WebRequest -UseBasicParsing "$BaseUrl/api/authors/latest-quotes/slow" -TimeoutSec 180 | Out-Null

# The load test: p50 / p90 / p99 printed at the end, full numbers in results\slow-no-index.json
& $K6 run --quiet -e LABEL=slow-no-index -e VUS=$Vus -e DURATION=$Duration -e BASE_URL=$BaseUrl load-tests\latest-quotes.js

<#
.SYNOPSIS
  Day 5 Piece 5: send traffic to the deployed QuotesApi so Application Insights has requests to show.

.DESCRIPTION
  Anonymous calls (always): GET /health, GET /api/quotes, GET /api/quotes?page=2&size=5,
  GET /api/quotes/999999 (404), GET /api/auth/me without a token (401).

  POST /api/quotes (optional): only with -Email. The password is read with Read-Host -AsSecureString,
  the access token is kept in a variable and is never printed or written to a file.
  Note: in Azure the app runs as Production, where no seed user is created, so there is normally no
  account to log in with. Without -Email the POST is skipped.

.EXAMPLE
  ./scripts/generate-traffic.ps1
  ./scripts/generate-traffic.ps1 -Rounds 30
  ./scripts/generate-traffic.ps1 -BaseUrl https://<app>.<env>.<region>.azurecontainerapps.io -Email someone@example.com
#>
[CmdletBinding()]
param(
    [string]$BaseUrl = 'https://quotes-api-azd.orangeplant-435071ac.centralindia.azurecontainerapps.io',
    [int]$Rounds = 15,
    [string]$Email
)

$ErrorActionPreference = 'Stop'
$BaseUrl = $BaseUrl.TrimEnd('/')

function Invoke-Call([string]$Method, [string]$Path, [hashtable]$Headers = @{}, [string]$Body) {
    # Returns the status code only: response bodies (which could hold tokens) are never printed.
    $params = @{ Uri = "$BaseUrl$Path"; Method = $Method; Headers = $Headers; UseBasicParsing = $true; TimeoutSec = 180 }
    if ($Body) { $params.Body = $Body; $params.ContentType = 'application/json' }
    try { (Invoke-WebRequest @params).StatusCode }
    catch {
        # 4xx/5xx: Windows PowerShell 5.1 (WebException) and PowerShell 7 (HttpResponseException) both
        # carry the response; a network failure has none and is rethrown.
        if ($_.Exception.Response) { [int]$_.Exception.Response.StatusCode } else { throw }
    }
}

# 1. Wake the app first: with min replicas 0 the first call can take up to ~2 minutes (cold start + SQL resume).
Write-Host "Warming up $BaseUrl/health ..."
$sw = [Diagnostics.Stopwatch]::StartNew()
$status = Invoke-Call GET '/health'
Write-Host ("  /health -> {0} in {1:N1}s" -f $status, $sw.Elapsed.TotalSeconds)
$health = Invoke-RestMethod "$BaseUrl/health" -UseBasicParsing
Write-Host "  version $($health.version), revision $($health.revision), database $($health.checks.database.status)"

# 2. Optional login for POST /api/quotes.
$authHeaders = $null
if ($Email) {
    $secure = Read-Host "Password for $Email" -AsSecureString
    $plain = [Runtime.InteropServices.Marshal]::PtrToStringAuto([Runtime.InteropServices.Marshal]::SecureStringToBSTR($secure))
    try {
        $login = Invoke-RestMethod "$BaseUrl/api/auth/login" -Method Post -ContentType 'application/json' `
            -Body (@{ email = $Email; password = $plain } | ConvertTo-Json) -UseBasicParsing
        $authHeaders = @{ Authorization = "Bearer $($login.access_token)" }
        Write-Host '  login -> 200 (token kept in memory, not shown)'
    } catch {
        Write-Warning "Login failed ($($_.Exception.Message)); POST /api/quotes will be skipped."
    } finally {
        $plain = $null
    }
}

# 3. The traffic.
$counts = @{}
for ($i = 1; $i -le $Rounds; $i++) {
    $calls = @(
        @('GET', '/health'),
        @('GET', '/api/quotes'),
        @('GET', '/api/quotes?page=2&size=5'),
        @('GET', '/api/quotes/999999'),
        @('GET', '/api/auth/me')
    )
    foreach ($c in $calls) {
        $key = "$($c[0]) $($c[1]) -> $(Invoke-Call $c[0] $c[1])"
        $counts[$key] = 1 + [int]$counts[$key]
    }
    if ($authHeaders) {
        $body = @{ author = 'Traffic script'; text = "Day 5 Piece 5 test quote $i" } | ConvertTo-Json
        $key = "POST /api/quotes -> $(Invoke-Call POST '/api/quotes' $authHeaders $body)"
        $counts[$key] = 1 + [int]$counts[$key]
    }
}

Write-Host ''
Write-Host "Sent at $((Get-Date).ToUniversalTime().ToString('HH:mm:ss'))Z:"
$counts.GetEnumerator() | Sort-Object Name | ForEach-Object { Write-Host ("  {0,-45} x{1}" -f $_.Name, $_.Value) }
Write-Host ''
Write-Host 'Telemetry reaches Application Insights after ~2-5 minutes. Then run queries/requests-performance.kql.'

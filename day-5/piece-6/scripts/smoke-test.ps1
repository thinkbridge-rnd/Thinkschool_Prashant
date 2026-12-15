<#
.SYNOPSIS
  End-of-week smoke test: hit every endpoint of the deployed QuotesApi and check the status codes.

.DESCRIPTION
  Anonymous checks (always): health + database, Swagger, quotes list/paging/by-id, every auth endpoint's
  rejection path, the protected endpoints without a token, http -> https redirect.

  Authenticated round trip (only with -Email): login -> /me -> create quote -> read it -> delete it ->
  read again (404) -> refresh -> reuse the old refresh token (must be rejected) -> logout.
  The password is read with Read-Host -AsSecureString; tokens stay in memory and are never printed.
  Note: Azure runs as Production, where no seed user exists, so normally there is no account to use.

  Exit code 0 = every check passed, 1 = at least one failed.

.EXAMPLE
  ./scripts/smoke-test.ps1
  ./scripts/smoke-test.ps1 -Email someone@example.com
#>
[CmdletBinding()]
param(
    [string]$BaseUrl = 'https://quotes-api-azd.orangeplant-435071ac.centralindia.azurecontainerapps.io',
    [string]$Email
)

$ErrorActionPreference = 'Stop'
$BaseUrl = $BaseUrl.TrimEnd('/')
$results = [System.Collections.Generic.List[object]]::new()

function Invoke-Api([string]$Method, [string]$Path, [hashtable]$Headers = @{}, $Body, [int]$TimeoutSec = 30) {
    $params = @{ Uri = "$BaseUrl$Path"; Method = $Method; Headers = $Headers; UseBasicParsing = $true; TimeoutSec = $TimeoutSec; MaximumRedirection = 0 }
    if ($null -ne $Body) { $params.Body = ($Body | ConvertTo-Json -Compress); $params.ContentType = 'application/json' }
    $sw = [Diagnostics.Stopwatch]::StartNew()
    try {
        $r = Invoke-WebRequest @params
        [pscustomobject]@{ Status = [int]$r.StatusCode; Content = $r.Content; Ms = $sw.ElapsedMilliseconds; Headers = $r.Headers }
    } catch {
        $resp = $_.Exception.Response
        if (-not $resp) { return [pscustomobject]@{ Status = -1; Content = $_.Exception.Message; Ms = $sw.ElapsedMilliseconds; Headers = @{} } }
        $body = try { (New-Object IO.StreamReader($resp.GetResponseStream())).ReadToEnd() } catch { '' }
        [pscustomobject]@{ Status = [int]$resp.StatusCode; Content = $body; Ms = $sw.ElapsedMilliseconds; Headers = $resp.Headers }
    }
}

function Check([string]$Name, $Response, [int[]]$Expected, [scriptblock]$Extra = $null) {
    $ok = $Expected -contains $Response.Status
    $note = ''
    if ($ok -and $Extra) { $note = & $Extra $Response; if ($note -like 'FAIL*') { $ok = $false } }
    $results.Add([pscustomobject]@{
        Result = $(if ($ok) { 'PASS' } else { 'FAIL' }); Check = $Name
        Got = $Response.Status; Expected = ($Expected -join '/'); Ms = $Response.Ms; Note = $note })
}

# ---- 0. Wake up (scale-to-zero + serverless SQL: the first call can take up to ~2 minutes) ----------
Write-Host "Smoke test: $BaseUrl"
$warm = Invoke-Api GET '/health' -TimeoutSec 240
Write-Host ("Warm-up /health -> {0} in {1:N1} s" -f $warm.Status, ($warm.Ms / 1000))

# ---- 1. Anonymous: the happy paths ----------------------------------------------------------------------
Check 'GET /health (app + database)' (Invoke-Api GET '/health') 200 {
    param($r) $h = $r.Content | ConvertFrom-Json
    if ($h.status -ne 'Healthy' -or $h.checks.database.status -ne 'Healthy') { "FAIL: status=$($h.status) db=$($h.checks.database.status)" }
    else { "v$($h.version) $($h.environment) rev=$($h.revision)" } }
Check 'GET /swagger/v1/swagger.json' (Invoke-Api GET '/swagger/v1/swagger.json') 200 {
    param($r) $paths = ($r.Content | ConvertFrom-Json).paths.PSObject.Properties.Name; "$($paths.Count) paths documented" }
Check 'GET /swagger/index.html' (Invoke-Api GET '/swagger/index.html') 200
Check 'GET /api/quotes' (Invoke-Api GET '/api/quotes') 200 {
    param($r) $p = $r.Content | ConvertFrom-Json; "totalCount=$($p.totalCount)" }
Check 'GET /api/quotes?page=2&size=5' (Invoke-Api GET '/api/quotes?page=2&size=5') 200
Check 'GET /api/quotes/999999 (missing)' (Invoke-Api GET '/api/quotes/999999') 404

# ---- 2. Anonymous: every protected or credential endpoint must refuse -----------------------------------
Check 'GET /api/auth/me, no token' (Invoke-Api GET '/api/auth/me') 401
Check 'GET /api/auth/me, garbage token' (Invoke-Api GET '/api/auth/me' @{ Authorization = 'Bearer not-a-token' }) 401
Check 'POST /api/quotes, no token' (Invoke-Api POST '/api/quotes' -Body @{ author = 'x'; text = 'y' }) 401
Check 'DELETE /api/quotes/1, no token' (Invoke-Api DELETE '/api/quotes/1') 401
Check 'POST /api/auth/login, empty body' (Invoke-Api POST '/api/auth/login' -Body @{ email = ''; password = '' }) 400
Check 'POST /api/auth/login, wrong password' (Invoke-Api POST '/api/auth/login' -Body @{ email = 'nobody@quotes.local'; password = 'wrong-password' }) 401
Check 'POST /api/auth/refresh, missing token' (Invoke-Api POST '/api/auth/refresh' -Body @{ refresh_token = '' }) 400
Check 'POST /api/auth/refresh, unknown token' (Invoke-Api POST '/api/auth/refresh' -Body @{ refresh_token = 'unknown-token-000000000000000000000000000' }) 401
Check 'POST /api/auth/logout, unknown token' (Invoke-Api POST '/api/auth/logout' -Body @{ refresh_token = 'unknown-token-000000000000000000000000000' }) 204
Check 'GET / (no endpoint; fallback policy)' (Invoke-Api GET '/') 401

$http = $BaseUrl -replace '^https://', 'http://'
try { $redir = Invoke-WebRequest "$http/health" -UseBasicParsing -MaximumRedirection 0 -ErrorAction Stop; $code = [int]$redir.StatusCode }
catch { $code = if ($_.Exception.Response) { [int]$_.Exception.Response.StatusCode } else { -1 } }
Check 'GET http://.../health -> https' ([pscustomobject]@{ Status = $code; Ms = 0 }) 301, 308

# ---- 3. Authenticated round trip (optional) -------------------------------------------------------------
if ($Email) {
    $secure = Read-Host "Password for $Email" -AsSecureString
    $plain = [Runtime.InteropServices.Marshal]::PtrToStringAuto([Runtime.InteropServices.Marshal]::SecureStringToBSTR($secure))
    $login = Invoke-Api POST '/api/auth/login' -Body @{ email = $Email; password = $plain }
    $plain = $null
    Check 'POST /api/auth/login' $login 200
    if ($login.Status -eq 200) {
        $tokens = $login.Content | ConvertFrom-Json
        $auth = @{ Authorization = "Bearer $($tokens.access_token)" }
        Check 'GET /api/auth/me' (Invoke-Api GET '/api/auth/me' $auth) 200

        $created = Invoke-Api POST '/api/quotes' $auth @{ author = 'Smoke test'; text = "Week 1 smoke test $(Get-Date -Format o)" }
        Check 'POST /api/quotes' $created 201
        if ($created.Status -eq 201) {
            $id = ($created.Content | ConvertFrom-Json).id
            Check "GET /api/quotes/$id" (Invoke-Api GET "/api/quotes/$id") 200
            Check "DELETE /api/quotes/$id" (Invoke-Api DELETE "/api/quotes/$id" $auth) 204, 403
            Check "GET /api/quotes/$id after delete" (Invoke-Api GET "/api/quotes/$id") 404, 200
        }

        $refreshed = Invoke-Api POST '/api/auth/refresh' -Body @{ refresh_token = $tokens.refresh_token }
        Check 'POST /api/auth/refresh' $refreshed 200
        Check 'POST /api/auth/refresh, REUSED old token' (Invoke-Api POST '/api/auth/refresh' -Body @{ refresh_token = $tokens.refresh_token }) 401
        if ($refreshed.Status -eq 200) {
            $new = $refreshed.Content | ConvertFrom-Json
            Check 'POST /api/auth/logout' (Invoke-Api POST '/api/auth/logout' -Body @{ refresh_token = $new.refresh_token }) 204
        }
        $tokens = $null; $auth = $null
    }
}

# ---- Report -----------------------------------------------------------------------------------------------
$results | Format-Table Result, Check, Got, Expected, Ms, Note -AutoSize | Out-String -Width 220 | Write-Host
$failed = @($results | Where-Object Result -eq 'FAIL').Count
$slow = @($results | Where-Object { $_.Ms -gt 1500 })
Write-Host ("{0} checks, {1} passed, {2} failed" -f $results.Count, ($results.Count - $failed), $failed)
if ($slow) { Write-Host "Slow (> 1.5 s): $($slow.Check -join '; ')" }
exit $(if ($failed) { 1 } else { 0 })

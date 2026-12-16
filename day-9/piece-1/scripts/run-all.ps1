<#
    Day 9 Piece 1 - run every anomaly at every isolation level.

    For each (anomaly, level):
      1. reset the 6 rows
      2. start Session A (reader, at that level) and Session B (writer) as two
         separate sqlcmd processes = two separate SQL Server sessions, at the same time
      3. merge both outputs by timestamp into results\<anomaly>\<level>.txt
    Then write results\summary.md: anomaly x level -> HAPPENED / PREVENTED.

    Run from day-9\piece-1 (after sql\00-setup.sql). Each reader's level is the line marked <<ISO>>; this script writes a temp copy per level:
        powershell -ExecutionPolicy Bypass -File scripts\run-all.ps1
        powershell -ExecutionPolicy Bypass -File scripts\run-all.ps1 -Server "localhost\SQLEXPRESS"
#>
param(
    [string]$Server   = 'localhost\SQLEXPRESS',
    [string]$Database = 'IsolationDay9'
)

$ErrorActionPreference = 'Stop'
$root    = Split-Path $PSScriptRoot -Parent
$sqlDir  = Join-Path $root 'sql'
$results = Join-Path $root 'results'

$levels    = @('READ UNCOMMITTED', 'READ COMMITTED', 'REPEATABLE READ', 'SERIALIZABLE')
$anomalies = @('02-dirty-read', '03-non-repeatable-read', '04-phantom-read')

$summary = @{}

# Start clean so no timeline from an older run is left behind.
Get-ChildItem $results -ErrorAction SilentlyContinue | Remove-Item -Recurse -Force
New-Item -ItemType Directory -Force $results | Out-Null

foreach ($anomaly in $anomalies) {
    $outDir = Join-Path $results $anomaly
    New-Item -ItemType Directory -Force $outDir | Out-Null
    $readerSql = Join-Path $sqlDir "$anomaly\session-A-reader.sql"
    $writerSql = Join-Path $sqlDir "$anomaly\session-B-writer.sql"

    foreach ($level in $levels) {
        $slug = $level.ToLower().Replace(' ', '-')
        Write-Host "== $anomaly @ $level" -ForegroundColor Cyan

        # -l 30: SQL Express logins are sometimes slow; the default 8 s login timeout can expire.
        for ($try = 1; $try -le 3; $try++) {
            & sqlcmd -S $Server -d $Database -E -b -l 30 -i (Join-Path $sqlDir '01-reset.sql') | Out-Null
            if ($LASTEXITCODE -eq 0) { break }
            if ($try -eq 3) { throw "reset failed" }
        }

        $outA = Join-Path $env:TEMP "day9-$slug-A.txt"
        $outB = Join-Path $env:TEMP "day9-$slug-B.txt"

        # The reader is plain T-SQL (it also runs in VS Code / SSMS), with its level on the
        # line marked <<ISO>>. Write a temp copy with that one line set to this run's level.
        $readerText = Get-Content $readerSql -Raw
        $isoLine    = '(?m)^SET TRANSACTION ISOLATION LEVEL [A-Z ]+;(?=.*<<ISO>>)'
        if ([regex]::Matches($readerText, $isoLine).Count -ne 1) { throw "No single <<ISO>> line in $readerSql" }
        $readerRun  = Join-Path $env:TEMP "day9-$slug-reader.sql"
        Set-Content -Path $readerRun -Value ([regex]::Replace($readerText, $isoLine, "SET TRANSACTION ISOLATION LEVEL $level;")) -Encoding UTF8

        # Two processes = two connections = two sessions (two different spids).
        # The start barrier (dbo.WaitForPartner) lines them up even if one logs in seconds later.
        $argsA = "-S `"$Server`" -d $Database -E -W -b -l 30 -i `"$readerRun`" -o `"$outA`""
        $argsB = "-S `"$Server`" -d $Database -E -W -b -l 30 -i `"$writerSql`" -o `"$outB`""
        $pB = Start-Process sqlcmd -ArgumentList $argsB -NoNewWindow -PassThru
        $pA = Start-Process sqlcmd -ArgumentList $argsA -NoNewWindow -PassThru
        if (-not $pA.WaitForExit(90000)) { $pA.Kill(); throw "Session A timed out" }
        if (-not $pB.WaitForExit(90000)) { $pB.Kill(); throw "Session B timed out" }

        # Merge the two sessions into one timeline, ordered by the HH:mm:ss.ffffff stamp;
        # lines with the same stamp keep the order their own session printed them in.
        $i = 0
        $lines = @(Get-Content $outA) + @(Get-Content $outB) |
                 ForEach-Object { $_.Trim() } |
                 Where-Object { $_ -match '^\d\d:\d\d:\d\d\.\d{6} \|' } |
                 ForEach-Object { [pscustomobject]@{ Ts = $_.Substring(0, 15); N = $i++; Line = $_ } } |
                 Sort-Object Ts, N |
                 ForEach-Object { $_.Line }
        $header = "-- $anomaly | Session A (reader) at $level | Session B (writer) at READ COMMITTED"
        Set-Content -Path (Join-Path $outDir "$slug.txt") -Value (@($header) + $lines) -Encoding UTF8
        $lines | ForEach-Object { Write-Host "   $_" }

        $result = $lines | Where-Object { $_ -match 'RESULT:' } | Select-Object -Last 1
        if (-not $result) { throw "No RESULT line for $anomaly @ $level - see $outA" }
        $summary["$anomaly|$level"] = if ($result -match '\| HAPPENED') { 'HAPPENED' } else { 'prevented' }

        Remove-Item $outA, $outB, $readerRun -ErrorAction SilentlyContinue
    }
}

# anomaly x level matrix
$names = @{ '02-dirty-read' = 'Dirty read'; '03-non-repeatable-read' = 'Non-repeatable read'; '04-phantom-read' = 'Phantom read' }
$md  = @('# Day 9 Piece 1 - measured results', '',
         "Server: $Server, database: $Database (READ_COMMITTED_SNAPSHOT OFF). Generated $(Get-Date -Format 'yyyy-MM-dd HH:mm').", '',
         '| Anomaly | READ UNCOMMITTED | READ COMMITTED | REPEATABLE READ | SERIALIZABLE | Lowest level that prevents it |',
         '|---|---|---|---|---|---|')
foreach ($anomaly in $anomalies) {
    $cells  = $levels | ForEach-Object { $summary["$anomaly|$_"] }
    $lowest = ($levels | Where-Object { $summary["$anomaly|$_"] -eq 'prevented' } | Select-Object -First 1)
    $md += "| $($names[$anomaly]) | $($cells -join ' | ') | **$lowest** |"
}
Set-Content -Path (Join-Path $results 'summary.md') -Value $md -Encoding UTF8
Write-Host ''
$md | ForEach-Object { Write-Host $_ }

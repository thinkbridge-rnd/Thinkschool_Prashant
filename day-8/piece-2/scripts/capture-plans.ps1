<#
    Day 8 Piece 2: capture the ACTUAL execution plan of the query before and after the covering index,
    save each as a .sqlplan file (double-click to open graphically in SSMS), and print the logical reads.

    Runs the whole before -> after sequence:
      1. sql\99-cleanup.sql                IX_Quotes_AuthorId key-only
      2. capture plans\before.sqlplan
      3. sql\02-create-covering-index.sql IX_Quotes_AuthorId (AuthorId) INCLUDE (CreatedAt, Likes)
      4. capture plans\after.sqlplan

    Usage (from day-8\piece-2):
        powershell -ExecutionPolicy Bypass -File scripts\capture-plans.ps1
#>
param(
    [string]$Server   = "localhost\SQLEXPRESS",
    [string]$Database = "IndexesDay8"
)
$ErrorActionPreference = "Stop"
$root  = Split-Path -Parent $PSScriptRoot
$plans = Join-Path $root "plans"
New-Item -ItemType Directory -Force $plans | Out-Null

$query = "SELECT Id, CreatedAt, Likes FROM dbo.Quotes WHERE AuthorId = 42;"

function Invoke-SqlFile([string]$file) {
    & sqlcmd -S $Server -E -W -b -i (Join-Path $root $file) | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "sqlcmd failed on $file" }
}

function Get-ActualPlan([string]$label) {
    $cn = New-Object System.Data.SqlClient.SqlConnection "Server=$Server;Database=$Database;Integrated Security=true;TrustServerCertificate=true"
    $messages = New-Object System.Collections.Generic.List[string]
    $cn.add_InfoMessage({ param($s, $e) $messages.Add($e.Message) })
    $cn.Open()
    try {
        $cmd = $cn.CreateCommand()
        # Warm-up run, not measured: the first run after an index rebuild reads extra pages (cold-cache prefetch)
        $cmd.CommandText = $query
        $warm = $cmd.ExecuteReader(); while ($warm.Read()) { }; $warm.Close()
        # STATISTICS XML returns the actual plan as an extra result set after the query's rows
        $cmd.CommandText = "SET STATISTICS IO ON; SET STATISTICS XML ON; $query SET STATISTICS XML OFF; SET STATISTICS IO OFF;"
        $reader = $cmd.ExecuteReader()
        $rows = 0; $planXml = $null
        do {
            while ($reader.Read()) {
                if ($reader.GetName(0) -like "Microsoft SQL Server*XML Showplan*") { $planXml = $reader.GetString(0) }
                else { $rows++ }
            }
        } while ($reader.NextResult())
        $reader.Close()
    } finally { $cn.Close() }

    $path = Join-Path $plans "$label.sqlplan"
    [System.IO.File]::WriteAllText($path, $planXml, [System.Text.Encoding]::UTF8)

    [xml]$x = $planXml
    $ns = New-Object System.Xml.XmlNamespaceManager $x.NameTable
    $ns.AddNamespace("p", "http://schemas.microsoft.com/sqlserver/2004/07/showplan")
    $ops = $x.SelectNodes("//p:RelOp", $ns) | ForEach-Object {
        $idx  = $_.SelectSingleNode("./*/p:Object", $ns)
        $name = $_.PhysicalOp
        if ($_.SelectSingleNode("./p:IndexScan[@Lookup='1' or @Lookup='true']", $ns)) { $name = "Key Lookup (Clustered)" }
        $rt   = $_.SelectSingleNode("./p:RunTimeInformation/p:RunTimeCountersPerThread", $ns)
        "{0,-24} {1,-22} rows={2,-4} executions={3}" -f $name, ($(if ($idx) { $idx.Index } else { "" })), $rt.ActualRows, $rt.ActualExecutions
    }
    $reads = ($messages | Where-Object { $_ -match "Table 'Quotes'" } | ForEach-Object { if ($_ -match "logical reads (\d+)") { [int]$Matches[1] } }) | Select-Object -First 1

    Write-Host ""
    Write-Host "===== $($label.ToUpper()) =====" -ForegroundColor Cyan
    Write-Host "rows returned : $rows"
    Write-Host "logical reads : $reads"
    Write-Host "plan operators:"
    $ops | ForEach-Object { Write-Host "   $_" }
    Write-Host "saved         : $path"
    return $reads
}

Invoke-SqlFile "sql\99-cleanup.sql"
$before = Get-ActualPlan "before"
Invoke-SqlFile "sql\02-create-covering-index.sql"
$after  = Get-ActualPlan "after"

Write-Host ""
Write-Host ("===== LOGICAL READS: {0} -> {1}  (delta -{2}, {3:N0}x fewer) =====" -f $before, $after, ($before - $after), ($before / [math]::Max($after,1))) -ForegroundColor Green

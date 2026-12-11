<#
.SYNOPSIS
  Day 5 Piece 3: deploy QuotesApi to Azure Container Apps.

.DESCRIPTION
  Creates (or updates; safe to re-run):
    1. Resource group          thinkschool-rg            (centralindia)
    2. Container Apps env      thinkschool-env           shared boundary: networking + Log Analytics logging
    3. Container registry      thinkschoolacr<suffix>    Basic, admin user OFF (the app pulls with its managed identity)
    4. Image                   quotes-api:<tag>          built by the .NET SDK and pushed straight to ACR (no Dockerfile)
    5. Azure SQL               thinkschool-sql-<suffix>  database QuotesApi on the FREE offer (serverless, auto-pause)
    6. Container app           quotes-api                external ingress on 8080, HTTP scale rule 0..3 replicas

  Secrets (SQL password, JWT signing key) are generated on the first run and stored only as Container App secrets;
  later runs read them back from the app. Nothing secret is written to disk or to the repository.

.EXAMPLE
  ./infra/deploy.ps1                       # everything, image tag 0.1.0
  ./infra/deploy.ps1 -ImageTag 0.2.0       # build + push 0.2.0 and roll out a new revision
#>
[CmdletBinding()]
param(
    [string]$ResourceGroup = 'thinkschool-rg',
    [string]$Location      = 'centralindia',
    [string]$EnvironmentName = 'thinkschool-env',
    [string]$AppName       = 'quotes-api',
    [string]$ImageTag      = '0.1.0'
)

$ErrorActionPreference = 'Stop'
$projectDir = Join-Path $PSScriptRoot '..\QuotesApi'

function Invoke-Az {
    # az.cmd: fail the script on a non-zero exit code (PowerShell 5.1 does not do it for native commands).
    $out = & az @args
    if ($LASTEXITCODE -ne 0) { throw "az $($args[0..2] -join ' ') ... failed (exit $LASTEXITCODE)" }
    $out
}

function New-RandomSecret([int]$bytes) {
    $b = New-Object byte[] $bytes
    [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($b)
    [Convert]::ToBase64String($b)
}

# Globally unique names (ACR, SQL server) need a suffix. Derived from the subscription + resource group, so
# every run of this script picks the same names: re-running updates instead of creating duplicates.
$subscriptionId = Invoke-Az account show --query id -o tsv
$sha = [Security.Cryptography.SHA256]::Create().ComputeHash([Text.Encoding]::UTF8.GetBytes("$subscriptionId/$ResourceGroup"))
$suffix = -join ($sha[0..2] | ForEach-Object { $_.ToString('x2') })
$acrName   = "thinkschoolacr$suffix"
$sqlServer = "thinkschool-sql-$suffix"
$database  = 'QuotesApi'
$sqlAdmin  = 'quotesadmin'

Write-Host "== 1. Resource group $ResourceGroup ($Location)"
Invoke-Az group create -n $ResourceGroup -l $Location -o none

Write-Host '== Resource providers (one-time per subscription)'
foreach ($ns in 'Microsoft.App', 'Microsoft.OperationalInsights', 'Microsoft.ContainerRegistry', 'Microsoft.Sql') {
    Invoke-Az provider register -n $ns --wait -o none
}

Write-Host "== 2. Container Apps environment $EnvironmentName"
# Also creates a Log Analytics workspace: every container's console output lands in ContainerAppConsoleLogs_CL.
$envExists = (Invoke-Az containerapp env list -g $ResourceGroup --query "[?name=='$EnvironmentName'].name" -o tsv)
if (-not $envExists) {
    Invoke-Az containerapp env create -n $EnvironmentName -g $ResourceGroup -l $Location -o none
}

Write-Host "== 3. Container registry $acrName"
$acrExists = (Invoke-Az acr list -g $ResourceGroup --query "[?name=='$acrName'].name" -o tsv)
if (-not $acrExists) {
    Invoke-Az acr create -n $acrName -g $ResourceGroup -l $Location --sku Basic --admin-enabled false -o none
}
$registry = "$acrName.azurecr.io"

Write-Host "== 4. Build + push $registry/quotes-api:$ImageTag (dotnet publish, no Dockerfile)"
Invoke-Az acr login -n $acrName -o none   # docker credentials for ACR; the .NET SDK reuses them to push
& dotnet publish $projectDir --os linux --arch x64 /t:PublishContainer `
    "-p:ContainerRegistry=$registry" "-p:ContainerImageTag=$ImageTag" -v minimal
if ($LASTEXITCODE -ne 0) { throw 'dotnet publish /t:PublishContainer failed' }
$image = "$registry/quotes-api:$ImageTag"

# Secrets: reuse the app's existing ones, generate on the first run.
$appExists = (Invoke-Az containerapp list -g $ResourceGroup --query "[?name=='$AppName'].name" -o tsv)
if ($appExists) {
    $secrets = Invoke-Az containerapp secret list -n $AppName -g $ResourceGroup --show-values -o json | Out-String | ConvertFrom-Json
    $sqlPassword = ($secrets | Where-Object name -eq 'sql-password').value
    $jwtKey      = ($secrets | Where-Object name -eq 'jwt-signing-key').value
} else {
    # Letters + digits only (upper, lower, digit satisfies Azure SQL's complexity rule), so nothing in it
    # needs escaping on the command line. 33 random bytes = 44 Base64 characters with no '=' padding.
    $sqlPassword = 'Q1' + ((New-RandomSecret 24) -replace '[+/=]', 'x')
    $jwtKey      = New-RandomSecret 33
}

Write-Host "== 5. Azure SQL $sqlServer / $database (free offer)"
$sqlExists = (Invoke-Az sql server list -g $ResourceGroup --query "[?name=='$sqlServer'].name" -o tsv)
if (-not $sqlExists) {
    Invoke-Az sql server create -n $sqlServer -g $ResourceGroup -l $Location `
        --admin-user $sqlAdmin --admin-password $sqlPassword --minimal-tls-version 1.2 -o none
    # 0.0.0.0 - 0.0.0.0 = "Allow Azure services": lets the container app reach the server (it has no fixed IP).
    Invoke-Az sql server firewall-rule create -s $sqlServer -g $ResourceGroup -n AllowAzureServices `
        --start-ip-address 0.0.0.0 --end-ip-address 0.0.0.0 -o none
}
$dbExists = (Invoke-Az sql db list -s $sqlServer -g $ResourceGroup --query "[?name=='$database'].name" -o tsv)
if (-not $dbExists) {
    # Free offer: 100,000 vCore seconds + 32 GB per month at no cost. When used up it pauses until next month
    # instead of billing. Serverless: pauses itself when idle, resumes on the next connection (~1 minute).
    Invoke-Az sql db create -s $sqlServer -g $ResourceGroup -n $database `
        -e GeneralPurpose -f Gen5 -c 2 --compute-model Serverless `
        --use-free-limit --free-limit-exhaustion-behavior AutoPause -o none
}
$connectionString = "Server=tcp:$sqlServer.database.windows.net,1433;Database=$database;User ID=$sqlAdmin;Password=$sqlPassword;Encrypt=True;TrustServerCertificate=False;Connection Timeout=60"

Write-Host "== 6. Container app $AppName"
# Secrets live in the app, encrypted; env vars point at them with secretref:, so the values never appear in
# the revision's configuration. ConnectionStrings__Quotes / Jwt__SigningKey override appsettings.json.
$secretArgs = @("sql-connection=$connectionString", "sql-password=$sqlPassword", "jwt-signing-key=$jwtKey")
$envArgs = @('ConnectionStrings__Quotes=secretref:sql-connection', 'Jwt__SigningKey=secretref:jwt-signing-key')

if (-not $appExists) {
    Invoke-Az containerapp create -n $AppName -g $ResourceGroup --environment $EnvironmentName `
        --image $image `
        --registry-server $registry --registry-identity system `
        --ingress external --target-port 8080 `
        --cpu 0.5 --memory 1.0Gi `
        --min-replicas 0 --max-replicas 3 `
        --scale-rule-name http-concurrency --scale-rule-type http --scale-rule-http-concurrency 20 `
        --secrets @secretArgs `
        --env-vars @envArgs `
        -o none
} else {
    # A new image (or any template change) creates a new revision.
    Invoke-Az containerapp update -n $AppName -g $ResourceGroup --image $image -o none
}

$fqdn = Invoke-Az containerapp show -n $AppName -g $ResourceGroup --query properties.configuration.ingress.fqdn -o tsv
Write-Host ''
Write-Host "Deployed: https://$fqdn"
Write-Host "Health:   https://$fqdn/health   (first call can take ~1 min: scale from zero + SQL resume)"
Write-Host "Swagger:  https://$fqdn/swagger"

<#
Day 4 Piece 6: creates the Azure resources (main.bicep) and points the local API at the new Key Vault.

Needs: Azure CLI, signed in to a subscription (az login), and permission to create resources and role
assignments in it (Owner, or Contributor + User Access Administrator).

  ./deploy.ps1 -AlertEmail you@example.com
  ./deploy.ps1 -AlertEmail you@example.com -ResourceGroup rg-quotesapi -Location centralindia
#>
param(
    [Parameter(Mandatory)] [string] $AlertEmail,
    [string] $ResourceGroup = 'rg-quotesapi',
    [string] $Location = 'centralindia'
)

$ErrorActionPreference = 'Stop'

function Invoke-Az {
    $output = & az @args
    if ($LASTEXITCODE -ne 0) { throw "az $($args -join ' ') failed (exit $LASTEXITCODE)" }
    return $output
}

# Your own user gets "Key Vault Secrets User", so the API on this machine can read the connection string.
$me = Invoke-Az ad signed-in-user show --query id -o tsv

Write-Host "Creating resource group $ResourceGroup in $Location..."
Invoke-Az group create --name $ResourceGroup --location $Location --output none

Write-Host 'Deploying App Insights, Key Vault, action group and alert...'
$json = Invoke-Az deployment group create `
    --resource-group $ResourceGroup `
    --template-file "$PSScriptRoot/main.bicep" `
    --parameters alertEmail=$AlertEmail keyVaultReaderPrincipalId=$me `
    --query properties.outputs --output json
# Windows PowerShell 5.1 parses each piped line on its own: join the lines into one JSON document first.
$outputs = ($json -join "`n") | ConvertFrom-Json

$vaultUri = $outputs.keyVaultUri.value

# Only the vault address goes into user secrets. The connection string itself stays in Key Vault.
dotnet user-secrets set 'KeyVault:Uri' $vaultUri --project "$PSScriptRoot/../QuotesApi" | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'dotnet user-secrets set failed' }

Write-Host ''
Write-Host "App Insights : $($outputs.appInsightsName.value)"
Write-Host "Key Vault    : $vaultUri   (saved to user secrets as KeyVault:Uri)"
Write-Host "Alert        : $($outputs.alertName.value) -> $AlertEmail"
Write-Host ''
Write-Host 'Role assignments can take a few minutes to apply. If the API logs a 403 from Key Vault, wait and retry.'

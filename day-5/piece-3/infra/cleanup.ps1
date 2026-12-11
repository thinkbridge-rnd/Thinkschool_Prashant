<#
.SYNOPSIS
  Deletes everything deploy.ps1 created: the whole resource group (container app, environment,
  Log Analytics workspace, container registry, SQL server + database). Stops all charges.
#>
param([string]$ResourceGroup = 'thinkschool-rg')

az group delete -n $ResourceGroup --yes --no-wait
Write-Host "Deleting $ResourceGroup in the background (a few minutes). Check: az group exists -n $ResourceGroup"

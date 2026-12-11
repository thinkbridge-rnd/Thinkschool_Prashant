// Day 5 Piece 4: infrastructure for "azd up". Subscription scope, so the resource group is part of the
// template and "azd down" can delete everything in one go.
targetScope = 'subscription'

@minLength(1)
@maxLength(64)
@description('azd environment name (azd env new <name>); names the resource group and tags every resource.')
param environmentName string

@minLength(1)
@description('Azure region for all resources.')
param location string

@description('Set by azd (SERVICE_QUOTES_API_RESOURCE_EXISTS): true once the container app exists.')
param quotesApiExists bool = false

@description('Optional: deploy into this existing Container Apps environment (EXISTING_CONTAINER_APPS_ENVIRONMENT). Empty = create one.')
param existingEnvironmentName string = ''

@description('Resource group of that existing environment (EXISTING_CONTAINER_APPS_ENVIRONMENT_RG).')
param existingEnvironmentResourceGroup string = ''

@description('Optional: existing Application Insights to send telemetry to (EXISTING_APPLICATIONINSIGHTS_NAME). Empty = telemetry exporter off.')
param existingAppInsightsName string = ''

@description('Resource group of that Application Insights (EXISTING_APPLICATIONINSIGHTS_RG).')
param existingAppInsightsResourceGroup string = ''

// Secrets: azd generates each one on the first "azd provision", stores it in the local azd environment
// (.azure/<env>/config.json, never committed) and passes the same value on every later run. Nothing secret
// is written in this repository.
// Azure SQL needs upper + lower + digits; no special characters, so nothing needs escaping in the
// connection string.
@secure()
@metadata({
  azd: {
    type: 'generate'
    config: { length: 32, noSpecial: true, minUpper: 2, minLower: 2, minNumeric: 2 }
  }
})
param sqlAdminPassword string

// The API decodes Jwt:SigningKey as Base64. 44 letters/digits is valid Base64 (44 is a multiple of 4,
// no padding needed) and decodes to 33 bytes, above the 32-byte minimum for HMAC-SHA256.
@secure()
@metadata({
  azd: {
    type: 'generate'
    config: { length: 44, noSpecial: true }
  }
})
param jwtSigningKey string

var tags = { 'azd-env-name': environmentName }

resource rg 'Microsoft.Resources/resourceGroups@2024-03-01' = {
  name: 'rg-${environmentName}'
  location: location
  tags: tags
}

module resources 'resources.bicep' = {
  scope: rg
  name: 'resources'
  params: {
    location: location
    tags: tags
    resourceToken: toLower(uniqueString(subscription().id, environmentName, location))
    quotesApiExists: quotesApiExists
    existingEnvironmentName: existingEnvironmentName
    existingEnvironmentResourceGroup: existingEnvironmentResourceGroup
    existingAppInsightsName: existingAppInsightsName
    existingAppInsightsResourceGroup: existingAppInsightsResourceGroup
    sqlAdminPassword: sqlAdminPassword
    jwtSigningKey: jwtSigningKey
  }
}

// Outputs become azd environment values (azd env get-values). azd needs the registry endpoint to push.
output AZURE_LOCATION string = location
output AZURE_RESOURCE_GROUP string = rg.name
output AZURE_CONTAINER_REGISTRY_ENDPOINT string = resources.outputs.registryLoginServer
output AZURE_CONTAINER_APPS_ENVIRONMENT_NAME string = resources.outputs.environmentName
output SERVICE_QUOTES_API_NAME string = resources.outputs.appName
output SERVICE_QUOTES_API_URI string = resources.outputs.appUri
output AZURE_SQL_SERVER string = resources.outputs.sqlServerFqdn

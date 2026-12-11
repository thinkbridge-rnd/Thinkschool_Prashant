targetScope = 'subscription'

@minLength(1)
@maxLength(64)
@description('Name of the existing AZD environment')
param environmentName string

// Reference the existing resource group.
resource rg 'Microsoft.Resources/resourceGroups@2021-04-01' existing = {
  name: 'rg-${environmentName}'
}

// Reference existing Azure infrastructure.
module resources 'resources.bicep' = {
  name: 'resources'
  scope: rg
}

// Deployment outputs.
output AZURE_CONTAINER_REGISTRY_ENDPOINT string = resources.outputs.AZURE_CONTAINER_REGISTRY_ENDPOINT

output AZURE_RESOURCE_QUOTES_API_ID string = resources.outputs.AZURE_RESOURCE_QUOTES_API_ID

output AZURE_CONTAINER_APPS_ENVIRONMENT_ID string = resources.outputs.AZURE_CONTAINER_APPS_ENVIRONMENT_ID

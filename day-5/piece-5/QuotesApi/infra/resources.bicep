

targetScope = 'resourceGroup'

// Existing Container Registry in rg-thinkschool-azd.
resource containerRegistry 'Microsoft.ContainerRegistry/registries@2023-07-01' existing = {
  name: 'cr5tfm2zqx4orac'
}

// Existing user-assigned managed identity.
// resource quotesApiIdentity 'Microsoft.ManagedIdentity/userAssignedIdentities@2023-01-31' existing = {
//   name: 'id-5tfm2zqx4orac'
// }

// Existing Container Apps Environment.
// This resource is in the separate resource group thinkschool-rg.
resource containerAppsEnvironment 'Microsoft.App/managedEnvironments@2024-03-01' existing = {
  name: 'thinkschool-env'
  scope: resourceGroup('thinkschool-rg')
}

// Existing Container App in the current resource group.
resource quotesApi 'Microsoft.App/containerApps@2024-03-01' existing = {
  name: 'quotes-api-azd'
}

// Outputs used by Azure Developer CLI.
output AZURE_CONTAINER_REGISTRY_ENDPOINT string = containerRegistry.properties.loginServer

output AZURE_RESOURCE_QUOTES_API_ID string = quotesApi.id

output AZURE_CONTAINER_APPS_ENVIRONMENT_ID string = containerAppsEnvironment.id

// targetScope = 'subscription'

// @minLength(1)
// @maxLength(64)
// @description('Name of the environment that can be used as part of naming resource convention')
// param environmentName string

// @minLength(1)
// @description('Primary location for all resources')
// param location string


// param quotesApiExists bool

// @description('Id of the user or app to assign application roles')
// param principalId string

// @description('Principal type of user or app')
// param principalType string

// // Tags that should be applied to all resources.
// // 
// // Note that 'azd-service-name' tags should be applied separately to service host resources.
// // Example usage:
// //   tags: union(tags, { 'azd-service-name': <service name in azure.yaml> })
// var tags = {
//   'azd-env-name': environmentName
// }

// // Organize resources in a resource group
// resource rg 'Microsoft.Resources/resourceGroups@2021-04-01' = {
//   name: 'rg-${environmentName}'
//   location: location
//   tags: tags
// }

// module resources 'resources.bicep' = {
//   scope: rg
//   name: 'resources'
//   params: {
//     location: location
//     tags: tags
//     principalId: principalId
//     principalType: principalType
//     quotesApiExists: quotesApiExists
//   }
// }
// output AZURE_CONTAINER_REGISTRY_ENDPOINT string = resources.outputs.AZURE_CONTAINER_REGISTRY_ENDPOINT
// output AZURE_RESOURCE_QUOTES_API_ID string = resources.outputs.AZURE_RESOURCE_QUOTES_API_ID



// targetScope = 'subscription'

// @minLength(1)
// @maxLength(64)
// @description('Name of the existing AZD environment')
// param environmentName string

// @minLength(1)
// @description('Primary location for resources')
// param location string

// param quotesApiExists bool

// @description('Id of the user or app to assign application roles')
// param principalId string

// @description('Principal type of user or app')
// param principalType string

// // Tags applied to resources created by this deployment.
// var tags = {
//   'azd-env-name': environmentName
// }

// // Reference the existing resource group instead of creating a new one.
// resource rg 'Microsoft.Resources/resourceGroups@2021-04-01' existing = {
//   name: 'rg-${environmentName}'
// }

// // Deploy application resources inside the existing resource group.
// module resources 'resources.bicep' = {
//   scope: rg
//   name: 'resources'
//   params: {
//     location: location
//     tags: tags
//     principalId: principalId
//     principalType: principalType
//     quotesApiExists: quotesApiExists
//   }
// }

// // Deployment outputs
// output AZURE_CONTAINER_REGISTRY_ENDPOINT string = resources.outputs.AZURE_CONTAINER_REGISTRY_ENDPOINT
// output AZURE_RESOURCE_QUOTES_API_ID string = resources.outputs.AZURE_RESOURCE_QUOTES_API_ID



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

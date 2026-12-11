// Everything inside the resource group: the same shape as Piece 3's az commands, now declarative.
param location string
param tags object
param resourceToken string
param quotesApiExists bool

@secure()
param sqlAdminPassword string

@secure()
param jwtSigningKey string

@description('Optional: an existing Container Apps environment to deploy into, instead of creating one.')
param existingEnvironmentName string = ''
param existingEnvironmentResourceGroup string = ''

// Not "quotes-api": Piece 3's app already has that name in the shared environment, and the app name is
// the first label of its public URL (<app>.<environment domain>).
var appName = 'quotes-api-azd'
var sqlAdminLogin = 'quotesadmin'
var databaseName = 'QuotesApi'

// A free/trial subscription may hold only ONE Container Apps environment in total
// (MaxNumberOfGlobalEnvironmentsInSubExceeded). Piece 3's thinkschool-env is that one, so this piece can
// deploy into it. Without the parameter, the template creates its own environment + Log Analytics.
var reuseEnvironment = !empty(existingEnvironmentName)

resource sharedEnv 'Microsoft.App/managedEnvironments@2024-03-01' existing = if (reuseEnvironment) {
  name: existingEnvironmentName
  scope: resourceGroup(existingEnvironmentResourceGroup)
}

// ---- Application Insights (Day 5 Piece 5): REUSED, not created ---------------------------------------
// The subscription already has one (QuoteApi in QuotesApi-Insights, Day 4 Piece 6). This template only
// reads its connection string. Empty name = no Application Insights: the app runs without the exporter.
@description('Optional: an existing Application Insights resource to send telemetry to.')
param existingAppInsightsName string = ''
param existingAppInsightsResourceGroup string = ''

var useAppInsights = !empty(existingAppInsightsName)

resource appInsights 'Microsoft.Insights/components@2020-02-02' existing = if (useAppInsights) {
  name: existingAppInsightsName
  scope: resourceGroup(existingAppInsightsResourceGroup)
}

// The connection string holds the ingestion key, so it is stored as a Container App secret and the env
// var points at it with secretRef, like the SQL connection string and the JWT key.
var appInsightsSecrets = useAppInsights ? [
  { name: 'appinsights-connection', value: appInsights!.properties.ConnectionString }
] : []

var appInsightsEnv = useAppInsights ? [
  { name: 'APPLICATIONINSIGHTS_CONNECTION_STRING', secretRef: 'appinsights-connection' }
] : []

// ---- Logging: every container's stdout lands in ContainerAppConsoleLogs_CL -----------------------------
resource logs 'Microsoft.OperationalInsights/workspaces@2023-09-01' = if (!reuseEnvironment) {
  name: 'log-${resourceToken}'
  location: location
  tags: tags
  properties: {
    sku: { name: 'PerGB2018' }
    retentionInDays: 30
  }
}

// ---- Container Apps environment (Consumption plan) -------------------------------------------------------
resource env 'Microsoft.App/managedEnvironments@2024-03-01' = if (!reuseEnvironment) {
  name: 'cae-${resourceToken}'
  location: location
  tags: tags
  properties: {
    appLogsConfiguration: {
      destination: 'log-analytics'
      logAnalyticsConfiguration: {
        customerId: logs!.properties.customerId
        sharedKey: logs!.listKeys().primarySharedKey
      }
    }
  }
}

// ---- Registry: azd pushes the image here; admin user off ----------------------------------------------
resource registry 'Microsoft.ContainerRegistry/registries@2023-07-01' = {
  name: 'cr${resourceToken}'
  location: location
  tags: tags
  sku: { name: 'Basic' }
  properties: { adminUserEnabled: false }
}

// User-assigned identity, created BEFORE the app, so AcrPull is already granted when the app's first
// revision pulls. (Piece 3's system-assigned identity only exists after the app does, which is why az
// had to create a placeholder revision first.)
resource identity 'Microsoft.ManagedIdentity/userAssignedIdentities@2023-01-31' = {
  name: 'id-${resourceToken}'
  location: location
  tags: tags
}

var acrPullRoleId = subscriptionResourceId('Microsoft.Authorization/roleDefinitions', '7f951dda-4ed3-4680-a7ca-43fe172d538d')

resource acrPull 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  scope: registry
  name: guid(registry.id, identity.id, acrPullRoleId)
  properties: {
    roleDefinitionId: acrPullRoleId
    principalId: identity.properties.principalId
    principalType: 'ServicePrincipal'
  }
}

// ---- Azure SQL on the free offer -------------------------------------------------------------------------
resource sqlServer 'Microsoft.Sql/servers@2023-08-01-preview' = {
  name: 'sql-${resourceToken}'
  location: location
  tags: tags
  properties: {
    administratorLogin: sqlAdminLogin
    administratorLoginPassword: sqlAdminPassword
    minimalTlsVersion: '1.2'
    publicNetworkAccess: 'Enabled'
  }
}

// 0.0.0.0 - 0.0.0.0 = "Allow Azure services": the container app has no fixed outbound IP.
resource allowAzure 'Microsoft.Sql/servers/firewallRules@2023-08-01-preview' = {
  parent: sqlServer
  name: 'AllowAzureServices'
  properties: {
    startIpAddress: '0.0.0.0'
    endIpAddress: '0.0.0.0'
  }
}

// Free offer: 100,000 vCore-seconds + 32 GB a month. When used up it pauses until next month (no bill).
// Serverless: pauses itself after 60 idle minutes, resumes on the next connection (~1 minute).
resource database 'Microsoft.Sql/servers/databases@2023-08-01-preview' = {
  parent: sqlServer
  name: databaseName
  location: location
  tags: tags
  sku: {
    name: 'GP_S_Gen5'
    tier: 'GeneralPurpose'
    family: 'Gen5'
    capacity: 2
  }
  properties: {
    useFreeLimit: true
    freeLimitExhaustionBehavior: 'AutoPause'
    autoPauseDelay: 60
    minCapacity: json('0.5')
    maxSizeBytes: 34359738368
  }
}

var connectionString = 'Server=tcp:${sqlServer.properties.fullyQualifiedDomainName},1433;Database=${databaseName};User ID=${sqlAdminLogin};Password=${sqlAdminPassword};Encrypt=True;TrustServerCertificate=False;Connection Timeout=60'

// ---- The container app -----------------------------------------------------------------------------------
// First provision: azd hasn't built our image yet, so the app starts with a placeholder (the official .NET
// sample, which also listens on 8080). "azd deploy" then swaps in the real image as a new revision.
// Later provisions keep whatever image is running (fetch-container-image).
module fetchImage 'modules/fetch-container-image.bicep' = {
  name: 'quotes-api-fetch-image'
  params: {
    exists: quotesApiExists
    name: appName
  }
}

var currentImage = !empty(fetchImage.outputs.containers) ? fetchImage.outputs.containers[0].image : 'mcr.microsoft.com/dotnet/samples:aspnetapp'

resource app 'Microsoft.App/containerApps@2024-03-01' = {
  name: appName
  location: location
  // azd-service-name: how "azd deploy" finds the app for service quotes-api in azure.yaml.
  tags: union(tags, { 'azd-service-name': 'quotes-api' })
  identity: {
    type: 'UserAssigned'
    userAssignedIdentities: { '${identity.id}': {} }
  }
  dependsOn: [ acrPull ]
  properties: {
    managedEnvironmentId: reuseEnvironment ? sharedEnv.id : env.id
    configuration: {
      activeRevisionsMode: 'Single'
      ingress: {
        external: true
        targetPort: 8080          // ASPNETCORE_HTTP_PORTS=8080 in the .NET base image
        transport: 'auto'
        allowInsecure: false      // http:// is redirected to https://
      }
      registries: [
        {
          server: registry.properties.loginServer
          identity: identity.id   // pull with the managed identity, no password
        }
      ]
      // Piece 4's two secrets unchanged; the App Insights one is appended only when configured.
      secrets: concat([
        { name: 'sql-connection', value: connectionString }
        { name: 'jwt-signing-key', value: jwtSigningKey }
      ], appInsightsSecrets)
    }
    template: {
      containers: [
        {
          name: 'main'
          image: currentImage
          resources: {
            cpu: json('0.5')
            memory: '1Gi'
          }
          env: concat([
            { name: 'ConnectionStrings__Quotes', secretRef: 'sql-connection' }
            { name: 'Jwt__SigningKey', secretRef: 'jwt-signing-key' }
          ], appInsightsEnv)
        }
      ]
      scale: {
        minReplicas: 0
        maxReplicas: 3
        rules: [
          {
            name: 'http-concurrency'
            http: { metadata: { concurrentRequests: '20' } }
          }
        ]
      }
    }
  }
}

output registryLoginServer string = registry.properties.loginServer
output environmentName string = reuseEnvironment ? existingEnvironmentName : env.name
output appName string = app.name
output appUri string = 'https://${app.properties.configuration.ingress.fqdn}'
output sqlServerFqdn string = sqlServer.properties.fullyQualifiedDomainName

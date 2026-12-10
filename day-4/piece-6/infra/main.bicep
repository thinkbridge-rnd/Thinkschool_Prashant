// Day 4 Piece 6: Application Insights for QuotesApi.
// Creates: Log Analytics workspace -> Application Insights (workspace-based) -> Key Vault holding its
// connection string -> email action group -> alert "POST /api/quotes average response time > 500 ms over 5 min".
// Deploy with deploy.ps1 (next to this file).

@description('Short name used in every resource name.')
param appName string = 'quotesapi'

param location string = resourceGroup().location

@description('Email address that receives the alert.')
param alertEmail string

@description('Object ID allowed to read Key Vault secrets: your user for local development, or the App Service managed identity in production. Empty: no role assignment.')
param keyVaultReaderPrincipalId string = ''

@allowed([
  'User'
  'ServicePrincipal'
])
param keyVaultReaderPrincipalType string = 'User'

@description('Alert threshold: average response time of POST /api/quotes, in milliseconds.')
param createQuoteThresholdMs int = 500

var suffix = uniqueString(resourceGroup().id)

// Built-in role "Key Vault Secrets User": read secret values, nothing else.
var keyVaultSecretsUserRoleId = '4633458b-17de-408a-b874-0445c86b69e6'

resource workspace 'Microsoft.OperationalInsights/workspaces@2023-09-01' = {
  name: '${appName}-logs-${suffix}'
  location: location
  properties: {
    sku: {
      name: 'PerGB2018'
    }
    retentionInDays: 30
  }
}

resource appInsights 'Microsoft.Insights/components@2020-02-02' = {
  name: '${appName}-ai-${suffix}'
  location: location
  kind: 'web'
  properties: {
    Application_Type: 'web'
    WorkspaceResourceId: workspace.id
  }
}

// RBAC-authorized vault: access is granted with role assignments, not access policies.
resource vault 'Microsoft.KeyVault/vaults@2023-07-01' = {
  name: take('${appName}-kv-${suffix}', 24) // vault names: at most 24 characters
  location: location
  properties: {
    tenantId: tenant().tenantId
    sku: {
      family: 'A'
      name: 'standard'
    }
    enableRbacAuthorization: true
    enableSoftDelete: true
    softDeleteRetentionInDays: 7
  }
}

// "--" becomes ":" in .NET configuration: the app reads it as AzureMonitor:ConnectionString.
resource connectionStringSecret 'Microsoft.KeyVault/vaults/secrets@2023-07-01' = {
  parent: vault
  name: 'AzureMonitor--ConnectionString'
  properties: {
    value: appInsights.properties.ConnectionString
  }
}

resource keyVaultReader 'Microsoft.Authorization/roleAssignments@2022-04-01' = if (!empty(keyVaultReaderPrincipalId)) {
  name: guid(vault.id, keyVaultReaderPrincipalId, keyVaultSecretsUserRoleId)
  scope: vault
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', keyVaultSecretsUserRoleId)
    principalId: keyVaultReaderPrincipalId
    principalType: keyVaultReaderPrincipalType
  }
}

resource actionGroup 'Microsoft.Insights/actionGroups@2023-01-01' = {
  name: '${appName}-oncall'
  location: 'global'
  properties: {
    groupShortName: 'quotesoncall' // at most 12 characters; shown in the email/SMS
    enabled: true
    emailReceivers: [
      {
        name: 'on-call email'
        emailAddress: alertEmail
        useCommonAlertSchema: true
      }
    ]
  }
}

// A log search alert, not a metric alert: the standard "Server response time" metric cannot be split by
// request name, so it could only watch the whole API. This query watches POST /api/quotes only.
// The request name is "{method} {route}"; the route template of MapPost("") in the /api/quotes group is
// "/api/quotes/". Both spellings are matched so a route change does not silently disable the alert.
resource slowCreateQuoteAlert 'Microsoft.Insights/scheduledQueryRules@2023-12-01' = {
  name: '${appName}-create-quote-slow'
  location: location
  properties: {
    displayName: 'QuotesApi: POST /api/quotes average response time > ${createQuoteThresholdMs} ms (5 min)'
    description: 'Average duration of POST /api/quotes over the last 5 minutes is above ${createQuoteThresholdMs} ms. Users creating quotes are waiting. Start in App Insights > Performance > POST /api/quotes/ and look at the slowest dependency (SQL) in the sample traces.'
    severity: 2
    enabled: true
    scopes: [
      appInsights.id
    ]
    evaluationFrequency: 'PT5M'
    windowSize: 'PT5M'
    criteria: {
      allOf: [
        {
          query: 'requests\n| where name in ("POST /api/quotes/", "POST /api/quotes")'
          timeAggregation: 'Average'
          metricMeasureColumn: 'duration' // milliseconds
          operator: 'GreaterThan'
          threshold: createQuoteThresholdMs
          failingPeriods: {
            numberOfEvaluationPeriods: 1
            minFailingPeriodsToAlert: 1
          }
        }
      ]
    }
    autoMitigate: true // resolves itself (and emails "Resolved") once the average is back under the threshold
    actions: {
      actionGroups: [
        actionGroup.id
      ]
    }
  }
}

output keyVaultUri string = vault.properties.vaultUri
output appInsightsName string = appInsights.name
output alertName string = slowCreateQuoteAlert.name

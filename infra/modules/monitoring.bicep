param location string
param token string
param tags object
param principalId string
param projectPrincipalId string
param foundryName string
param projectName string

var publisher = '3913510d-42f4-4e42-8a64-420c390055eb' // Monitoring Metrics Publisher

resource workspace 'Microsoft.OperationalInsights/workspaces@2025-07-01' = {
  name: 'origin-${token}-log'
  location: location
  tags: tags
  properties: {
    sku: { name: 'PerGB2018' }
    retentionInDays: 30
    publicNetworkAccessForQuery: 'SecuredByPerimeter'
    publicNetworkAccessForIngestion: 'SecuredByPerimeter'
  }
}

resource monitor 'Microsoft.Insights/components@2020-02-02' = {
  name: 'origin-${token}-appi'
  location: location
  tags: tags
  kind: 'web'
  properties: {
    Application_Type: 'web'
    WorkspaceResourceId: workspace.id
    DisableLocalAuth: true
  }
}

resource telemetry 'Microsoft.Authorization/roleAssignments@2022-04-01' = [
  for identity in [
    { id: principalId, type: 'User' }
    { id: projectPrincipalId, type: 'ServicePrincipal' }
  ]: {
    name: guid(monitor.id, identity.id, publisher)
    scope: monitor
    properties: {
      principalId: identity.id
      principalType: identity.type
      roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', publisher)
    }
  }
]

resource foundry 'Microsoft.CognitiveServices/accounts@2026-09-01' existing = { name: foundryName }
resource project 'Microsoft.CognitiveServices/accounts/projects@2026-09-01' existing = {
  parent: foundry
  name: projectName
}

resource connection 'Microsoft.CognitiveServices/accounts/projects/connections@2026-09-01' = {
  name: 'application-insights'
  parent: project
  properties: {
    category: 'AppInsights'
    // The Foundry trace ingestion API supports this value before the Bicep discriminator does.
    #disable-next-line BCP036
    authType: 'ProjectManagedIdentity'
    target: monitor.id
    metadata: {
      ApplicationInsightsConnectionString: monitor.properties.ConnectionString
      ResourceId: monitor.id
    }
  }
  dependsOn: [telemetry]
}

output workspaceId string = workspace.id
output monitorName string = monitor.name

param location string
param token string
param tags object
param principalId string
param developerIp string

var imageDeploymentName = 'origin-image'
var textDeploymentName = 'origin-text'
var allowedIps = empty(developerIp) ? [] : [{ value: split(developerIp, '/')[0] }]
var blobReader = '2a2b9908-6ea1-4ae2-8e65-a410df84e7d1' // Storage Blob Data Reader
var blobContributor = 'ba92f5b4-2d11-453d-a403-e96b0029c9fe' // Storage Blob Data Contributor

resource detector 'Microsoft.CognitiveServices/accounts@2026-09-01' = {
  name: 'origin-safety-${token}'
  location: location
  tags: tags
  kind: 'ContentSafety'
  sku: { name: 'S0' }
  identity: { type: 'SystemAssigned' }
  properties: {
    customSubDomainName: 'origin-safety-${token}'
    disableLocalAuth: true
    publicNetworkAccess: 'Enabled'
    networkAcls: { defaultAction: 'Deny', ipRules: allowedIps }
  }
}

resource speech 'Microsoft.CognitiveServices/accounts@2026-09-01' = {
  name: 'origin-speech-${token}'
  location: location
  tags: tags
  kind: 'SpeechServices'
  sku: { name: 'S0' }
  properties: {
    customSubDomainName: 'origin-speech-${token}'
    disableLocalAuth: true
    publicNetworkAccess: 'Enabled'
    networkAcls: { defaultAction: 'Deny', ipRules: allowedIps }
  }
}

resource foundry 'Microsoft.CognitiveServices/accounts@2026-09-01' = {
  name: 'origin-ai-${token}'
  location: location
  tags: tags
  kind: 'AIServices'
  sku: { name: 'S0' }
  identity: { type: 'SystemAssigned' }
  properties: {
    allowProjectManagement: true
    customSubDomainName: 'origin-ai-${token}'
    disableLocalAuth: true
    publicNetworkAccess: 'SecuredByPerimeter'
  }
}

resource project 'Microsoft.CognitiveServices/accounts/projects@2026-09-01' = {
  name: 'origin-desk'
  parent: foundry
  location: location
  identity: { type: 'SystemAssigned' }
  properties: {
    displayName: 'Origin Desk'
    description: 'Content provenance across text, image, audio, video and documents.'
  }
  dependsOn: [text]
}

resource image 'Microsoft.CognitiveServices/accounts/deployments@2025-06-01' = {
  parent: foundry
  name: imageDeploymentName
  sku: { name: 'DataZoneStandard', capacity: 1 }
  properties: {
    model: { format: 'OpenAI', name: 'gpt-image-1.5', version: '2025-12-16' }
  }
}

resource text 'Microsoft.CognitiveServices/accounts/deployments@2025-06-01' = {
  parent: foundry
  name: textDeploymentName
  sku: { name: 'DataZoneStandard', capacity: 1 }
  properties: {
    model: { format: 'OpenAI', name: 'gpt-5-mini', version: '2025-08-07' }
  }
  dependsOn: [image]
}

resource storage 'Microsoft.Storage/storageAccounts@2025-06-01' = {
  name: 'origin${token}'
  location: location
  tags: tags
  kind: 'StorageV2'
  sku: { name: 'Standard_LRS' }
  properties: {
    allowBlobPublicAccess: false
    allowSharedKeyAccess: false
    defaultToOAuthAuthentication: true
    minimumTlsVersion: 'TLS1_2'
    publicNetworkAccess: 'SecuredByPerimeter'
    supportsHttpsTrafficOnly: true
  }
}

resource blobs 'Microsoft.Storage/storageAccounts/blobServices@2025-06-01' = {
  parent: storage
  name: 'default'
}

resource input 'Microsoft.Storage/storageAccounts/blobServices/containers@2025-06-01' = {
  parent: blobs
  name: 'provenance-input'
  properties: { publicAccess: 'None' }
}

resource expiry 'Microsoft.Storage/storageAccounts/managementPolicies@2025-06-01' = {
  parent: storage
  name: 'default'
  properties: {
    policy: {
      rules: [{
        name: 'expire-provenance-inputs'
        enabled: true
        type: 'Lifecycle'
        definition: {
          filters: { blobTypes: ['blockBlob'], prefixMatch: ['${input.name}/'] }
          actions: { baseBlob: { delete: { daysAfterModificationGreaterThan: 1 } } }
        }
      }]
    }
  }
}

resource stagingWriter 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(input.id, principalId, blobContributor)
  scope: input
  properties: {
    principalId: principalId
    principalType: 'User'
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', blobContributor)
  }
}

resource stagingReader 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(input.id, detector.id, blobReader)
  scope: input
  properties: {
    principalId: detector.identity.principalId
    principalType: 'ServicePrincipal'
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', blobReader)
  }
}

module monitoring 'monitoring.bicep' = {
  name: 'monitoring'
  params: {
    location: location
    token: token
    tags: tags
    principalId: principalId
    projectPrincipalId: project.identity.principalId
    foundryName: foundry.name
    projectName: project.name
  }
}

module access 'roles.bicep' = {
  name: 'runtime-access'
  params: {
    detectorName: detector.name
    foundryName: foundry.name
    speechName: speech.name
    principalId: principalId
  }
}

module perimeter 'perimeter.bicep' = {
  name: 'network-access'
  params: {
    location: location
    token: token
    tags: tags
    developerIp: developerIp
    foundryId: foundry.id
    storageId: storage.id
    workspaceId: monitoring.outputs.workspaceId
  }
}

module diagnostics 'diagnostics.bicep' = {
  name: 'diagnostics'
  params: {
    workspaceId: monitoring.outputs.workspaceId
    accountNames: [detector.name, speech.name, foundry.name]
    storageName: storage.name
  }
  dependsOn: [perimeter]
}

output detectorEndpoint string = detector.properties.endpoint
output blobEndpoint string = storage.properties.primaryEndpoints.blob
output openAiEndpoint string = 'https://${foundry.name}.openai.azure.com'
output imageDeployment string = image.name
output textDeployment string = text.name
output speechEndpoint string = speech.properties.endpoint
output speechId string = speech.id
output foundryAccount string = foundry.name
output monitorName string = monitoring.outputs.monitorName

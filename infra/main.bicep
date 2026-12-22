targetScope = 'subscription'

param environmentName string
param location string
param principalId string
@description('Approved developer public IPv4 address with /32. An empty value leaves the network closed to local use.')
param developerIp string = ''

var token = uniqueString(subscription().id, environmentName, location)
var tags = { 'azd-env-name': environmentName }

resource resourceGroup 'Microsoft.Resources/resourceGroups@2025-04-01' = {
  name: 'rg-origin-${environmentName}'
  location: location
  tags: tags
}

module backend 'modules/backend.bicep' = {
  name: 'backend-${token}'
  scope: resourceGroup
  params: {
    location: location
    token: token
    tags: tags
    principalId: principalId
    developerIp: developerIp
  }
}

output AZURE_RESOURCE_GROUP string = resourceGroup.name
output PROVENANCE_DETECTOR_ENDPOINT string = backend.outputs.detectorEndpoint
output PROVENANCE_BLOB_ENDPOINT string = backend.outputs.blobEndpoint
output PROVENANCE_OPENAI_ENDPOINT string = backend.outputs.openAiEndpoint
output PROVENANCE_IMAGE_DEPLOYMENT string = backend.outputs.imageDeployment
output PROVENANCE_TEXT_DEPLOYMENT string = backend.outputs.textDeployment
output PROVENANCE_SPEECH_ENDPOINT string = backend.outputs.speechEndpoint
output PROVENANCE_SPEECH_RESOURCE_ID string = backend.outputs.speechId
output PROVENANCE_FOUNDRY_ACCOUNT string = backend.outputs.foundryAccount
output PROVENANCE_MONITOR_NAME string = backend.outputs.monitorName

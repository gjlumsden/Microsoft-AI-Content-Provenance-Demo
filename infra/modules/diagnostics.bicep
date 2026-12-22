param workspaceId string
param accountNames string[]
param storageName string

resource accounts 'Microsoft.CognitiveServices/accounts@2026-09-01' existing = [
  for name in accountNames: { name: name }
]

// The stable version does not expose category groups.
#disable-next-line use-recent-api-versions
resource accountSettings 'Microsoft.Insights/diagnosticSettings@2021-05-01-preview' = [
  for (name, index) in accountNames: {
    name: 'origin-${name}'
    scope: accounts[index]
    properties: {
      workspaceId: workspaceId
      metrics: [{ category: 'AllMetrics', enabled: true }]
      logs: [{ categoryGroup: 'allLogs', enabled: true }]
    }
  }
]

resource storage 'Microsoft.Storage/storageAccounts@2025-06-01' existing = { name: storageName }
resource blobs 'Microsoft.Storage/storageAccounts/blobServices@2025-06-01' existing = {
  name: 'default'
  parent: storage
}

#disable-next-line use-recent-api-versions
resource blobSettings 'Microsoft.Insights/diagnosticSettings@2021-05-01-preview' = {
  name: 'origin-input'
  scope: blobs
  properties: {
    workspaceId: workspaceId
    metrics: [{ category: 'Transaction', enabled: true }]
    logs: [{ categoryGroup: 'allLogs', enabled: true }]
  }
}

param detectorName string
param foundryName string
param speechName string
param principalId string

var cognitiveUser = 'a97b65f3-24c7-4388-baec-2e87135dc908' // Cognitive Services User
var openAiUser = '5e0bd9bd-7b93-4f28-af87-19fc36ad61bd' // Cognitive Services OpenAI User
var speechUser = 'f2dc8367-1007-4938-bd23-fe263f013447' // Cognitive Services Speech User

var accounts = [
  { name: detectorName, role: cognitiveUser }
  { name: foundryName, role: openAiUser }
  { name: speechName, role: speechUser }
]

resource targets 'Microsoft.CognitiveServices/accounts@2026-09-01' existing = [
  for account in accounts: { name: account.name }
]

resource roles 'Microsoft.Authorization/roleAssignments@2022-04-01' = [
  for (account, index) in accounts: {
    name: guid(targets[index].id, principalId, account.role)
    scope: targets[index]
    properties: {
      principalId: principalId
      principalType: 'User'
      roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', account.role)
    }
  }
]

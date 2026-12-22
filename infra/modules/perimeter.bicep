param location string
param token string
param tags object
param developerIp string
param foundryId string
param storageId string
param workspaceId string

resource perimeter 'Microsoft.Network/networkSecurityPerimeters@2025-07-01' = {
  name: 'origin-${token}'
  location: location
  tags: tags
  properties: {}
}

resource localProfile 'Microsoft.Network/networkSecurityPerimeters/profiles@2025-07-01' = {
  name: 'local'
  parent: perimeter
  properties: {}
}

resource storageProfile 'Microsoft.Network/networkSecurityPerimeters/profiles@2025-07-01' = {
  name: 'storage'
  parent: perimeter
  properties: {}
}

resource localAccess 'Microsoft.Network/networkSecurityPerimeters/profiles/accessRules@2025-07-01' = if (!empty(developerIp)) {
  name: 'developer'
  parent: localProfile
  properties: {
    direction: 'Inbound'
    addressPrefixes: [developerIp]
  }
}

resource storageAccess 'Microsoft.Network/networkSecurityPerimeters/profiles/accessRules@2025-07-01' = if (!empty(developerIp)) {
  name: 'developer'
  parent: storageProfile
  properties: {
    direction: 'Inbound'
    addressPrefixes: [developerIp]
  }
}

// Content Safety cannot join a perimeter; container RBAC restricts the subscription route to the detector identity.
resource detectorAccess 'Microsoft.Network/networkSecurityPerimeters/profiles/accessRules@2025-07-01' = {
  name: 'detector-subscription'
  parent: storageProfile
  properties: {
    direction: 'Inbound'
    subscriptions: [{ id: subscription().id }]
  }
}

resource membership 'Microsoft.Network/networkSecurityPerimeters/resourceAssociations@2025-07-01' = [
  for member in [
    { name: 'foundry', id: foundryId, profileId: localProfile.id }
    { name: 'workspace', id: workspaceId, profileId: localProfile.id }
    { name: 'storage', id: storageId, profileId: storageProfile.id }
  ]: {
    name: member.name
    parent: perimeter
    properties: {
      accessMode: 'Enforced'
      privateLinkResource: { id: member.id }
      profile: { id: member.profileId }
    }
    dependsOn: [localAccess, storageAccess, detectorAccess]
  }
]

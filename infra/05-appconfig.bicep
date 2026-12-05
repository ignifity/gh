// Step 5: App Configuration. Trigger rules, gates, prompt versions, feature flags. Entra auth only.
// Deploy:  az deployment group create -g gatehousedev -f infra/05-appconfig.bicep -p deployerPrincipalId=$(az ad signed-in-user show --query id -o tsv)
// Verify:  az appconfig show -g gatehousedev -n gatehouseappcfg --query "{sku:sku.name, localAuthDisabled:disableLocalAuth, proxy:dataPlaneProxy.authenticationMode}"
//          az appconfig kv list -n gatehouseappcfg --auth-mode login -o table
// Free tier: one per subscription, 1,000 requests a day. Enough for dev with a refresh interval of a few minutes.
// Local auth is off, so the seed values below are written through Azure Resource Manager in pass-through mode:
// the request runs as the deploying principal, which must hold App Configuration Data Owner on the store first.
// A first run can fail with 403 while that role propagates; rerun the same command.

param configStoreName string = 'gatehouseappcfg'
param identityName string = 'gatehouseid'
param location string = resourceGroup().location
param deployerPrincipalId string = ''

// Built-in roles. Verified on 1 Nov 2026 with: az role definition list --name "<role>" --query "[0].name" -o tsv
var appConfigDataReader = '516239f1-63e1-4d78-a4de-a74fb236a071'
var appConfigDataOwner = '5ae67dd6-50cb-40e7-96ff-dc2bfa4b606b'

resource identity 'Microsoft.ManagedIdentity/userAssignedIdentities@2023-01-31' existing = {
  name: identityName
}

resource store 'Microsoft.AppConfiguration/configurationStores@2024-06-01' = {
  name: configStoreName
  location: location
  sku: {
    name: 'free'
  }
  properties: {
    disableLocalAuth: true
    publicNetworkAccess: 'Enabled'
    dataPlaneProxy: {
      authenticationMode: 'Pass-through'
      privateLinkDelegation: 'Disabled'
    }
  }
}

resource dataReader 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(store.id, identity.id, appConfigDataReader)
  scope: store
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', appConfigDataReader)
    principalId: identity.properties.principalId
    principalType: 'ServicePrincipal'
  }
}

resource dataOwner 'Microsoft.Authorization/roleAssignments@2022-04-01' = if (!empty(deployerPrincipalId)) {
  name: guid(store.id, deployerPrincipalId, appConfigDataOwner)
  scope: store
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', appConfigDataOwner)
    principalId: deployerPrincipalId
    principalType: 'User'
  }
}

// Seed values. Required values have no defaults in code; they must exist here or startup fails and names the fix.
// The trigger rules are one JSON array (2 Nov process has two types, so the two scalar keys of 1 Nov are gone).
// A test in Gatehouse.Intake.Tests keeps this value equal to the one the tests prove.
var triggerRules = '[{"workItemType":"AISystem","toState":"Drafting","eventType":"AssessmentRequested","phase":1},{"workItemType":"AISystem","toState":"Approved","eventType":"GateApproved"},{"workItemType":"AISystem","toState":"Rejected","eventType":"DraftRejected"},{"workItemType":"Requirement","toState":"Drafting","eventType":"RequirementRequested","phase":1},{"workItemType":"Requirement","toState":"Approved","eventType":"GateApproved"},{"workItemType":"Requirement","toState":"Rejected","eventType":"DraftRejected"}]'
var seed = [
  { key: 'Gatehouse:Trigger:Rules', value: triggerRules }
  { key: 'Gatehouse:Gates:Phase1:Enabled', value: 'true' }
  { key: 'Gatehouse:Gates:Phase2:Enabled', value: 'false' }
  { key: 'Gatehouse:Gates:Phase3:Enabled', value: 'false' }
  { key: 'Gatehouse:Agents:Assessment:PromptVersion', value: 'assessment-v11' } // names prompts/assessment-v11.md; the hub hashes this into the run id. Must equal the live value (decisions, 9 Nov 2026). Live since the pin of 11 Nov 2026
  { key: 'Gatehouse:Agents:Assessment:Model', value: 'gatehouse-judge' } // the judge deployment on gatehouseai (spoke-design decision 1)
  { key: 'Gatehouse:Assessment:SnapshotId', value: 'snap-0dc5fea249299ab9' } // the pinned standards snapshot every assessment judges against (381 chunks: the five instruments and the Guide on the use of generative AI, the first one beside them; published and pinned 11 Nov 2026 in the evening. For part of 13 Nov 2026 the pin was snap-2f81eba62891b4b9, which held a seventh document that was added and retired that day; the retirement gave this id again and the owner pinned it again)
  { key: 'Gatehouse:Agents:Requirements:PromptVersion', value: '0' }
  { key: 'Gatehouse:Agents:Requirements:Model', value: 'to-set-in-slice-1' }
  { key: 'Gatehouse:Cache:ResponseCacheEnabled', value: 'false' }
  { key: 'Gatehouse:Cache:SemanticCacheEnabled', value: 'false' }
]

resource keyValues 'Microsoft.AppConfiguration/configurationStores/keyValues@2024-06-01' = [for item in seed: {
  parent: store
  name: item.key
  properties: {
    value: item.value
    contentType: 'text/plain'
  }
  dependsOn: [ dataOwner ]
}]

output endpoint string = store.properties.endpoint

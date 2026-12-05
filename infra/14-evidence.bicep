// Step 14: the evidence store, in its own resource group so the lab teardown never touches it.
// Operator run (role assignments and a lock). The hub writes one JSON copy of every assessment
// here, named by its content hash; the run record and the timeline point at it, and an approval
// will point at it. Until 6 Nov 2026 those copies sat in gatehousest next to the Functions host
// files, where gatehouseid holds Storage Blob Data Owner for the host (step 9). That role allows
// every container action, including removing a retention policy, so evidence protected there
// could be unprotected by the very identity that writes it. Here the writer can only add files.
//
// What protects a file, from the inside out:
//   1. The name carries the SHA-256 of the content, and the timeline keeps the full hash.
//   2. A time based retention policy on the container (write once): blobs can be created and
//      read, never overwritten or deleted while the policy runs. Unlocked during the pilot; an
//      unlocked policy protects the same way but can be changed, a locked one only extended.
//   3. Roles: gatehouseid gets Storage Blob Data Contributor on this one container (no policy
//      actions); the operator gets Storage Blob Data Reader. Nobody holds a data owner role here.
//   4. A CanNotDelete lock on the account, which also blocks deleting the policy, a child resource.
//   5. Soft delete for blobs and containers, Microsoft's advice before any immutability policy.
//   6. Every read, write and delete logged to Log Analytics: who looked at the evidence, and when.
//   7. Geo zone redundant copies, both regions in Canada (Canada Central, paired with Canada East).
//
// Deploy, from the folder holding this file (Cloud Shell, bash):
//   az storage account check-name -n gatehouseevidence --query nameAvailable
//   az group create -n gatehouseevidence -l canadacentral -o none
//   az deployment group create -g gatehouseevidence -f 14-evidence.bicep -p identityPrincipalId=$(az identity show -g gatehousedev -n gatehouseid --query principalId -o tsv) readerPrincipalId=$(az ad signed-in-user show --query id -o tsv) --query properties.provisioningState
// Verify:
//   az storage account show -g gatehouseevidence -n gatehouseevidence --query "{sku:sku.name, sharedKey:allowSharedKeyAccess, publicBlob:allowBlobPublicAccess, tls:minimumTlsVersion}"
//   az storage container immutability-policy show -g gatehouseevidence --account-name gatehouseevidence -c evidence --query "{state:state, days:immutabilityPeriodSinceCreationInDays}"
//   az lock list -g gatehouseevidence --query "[].{name:name, level:level}" -o table
//   az role assignment list --scope $(az storage account show -g gatehouseevidence -n gatehouseevidence --query id -o tsv)/blobServices/default/containers/evidence --include-inherited --query "[].{who:principalName, role:roleDefinitionName}" -o table
// Production, once and on purpose (irreversible; the account cannot be deleted until the last
// blob's retention ends): az storage container immutability-policy lock -g gatehouseevidence
// --account-name gatehouseevidence -c evidence --if-match <etag from the show command>. After the
// lock, a redeploy may not rewrite the policy (to check), so take it out of this file then.
// To check on first deploy: Standard_GZRS in Canada Central (fall back to Standard_ZRS if refused),
// and that a redeploy rewrites the unlocked policy without an If-Match header.

param location string = resourceGroup().location
param accountName string = 'gatehouseevidence'

// The lab's workspace, so evidence access shows up next to the rest of the logs.
param labResourceGroup string = 'gatehousedev'
param workspaceName string = 'gatehouselogs'

// BCP120: a role assignment's name must be known at deployment start, so principal ids arrive
// as parameters (as in step 13). A rebuilt gatehouseid gets a new id and so a new assignment.
param identityPrincipalId string

@description('Object id of the person who reads evidence. Empty skips the grant.')
param readerPrincipalId string = ''

// How long each store keeps what it holds is a rule of the organization, kept in one file:
// rules/data-rules.json, retentionDays (essential outcome 3A; docs/data-control-design.md).
// This template reads that part of the file, and no other part, so one edit by pull request
// changes the rule and what is deployed. The data check of the pipeline reads the live value
// back against the same file. 0 days means: kept until a person deletes it.
var retention = loadJsonContent('../rules/data-rules.json', '$.retentionDays')
// evidenceWriteOnce: the days each file stays write once after it is created. While the policy
// is unlocked, a changed rule and a redeploy change it. evidenceSoftDelete: 1 to 365 days.
// The rules refuse a number outside these bounds before any deploy (ops/run_data_check.py).

// Built-in roles. Verify each with: az role definition list --name "<role name>" --query "[].name" -o tsv
var storageBlobDataContributor = 'ba92f5b4-2d11-453d-a403-e96b0029c9fe'
var storageBlobDataReader = '2a2b9908-6ea1-4ae2-8e65-a410df84e7d1'

resource workspace 'Microsoft.OperationalInsights/workspaces@2022-10-01' existing = {
  name: workspaceName
  scope: resourceGroup(labResourceGroup)
}

resource account 'Microsoft.Storage/storageAccounts@2023-05-01' = {
  name: accountName
  location: location
  kind: 'StorageV2'
  sku: {
    name: 'Standard_GZRS'
  }
  properties: {
    accessTier: 'Hot'
    allowSharedKeyAccess: false
    defaultToOAuthAuthentication: true
    allowBlobPublicAccess: false
    allowCrossTenantReplication: false
    minimumTlsVersion: 'TLS1_2'
    supportsHttpsTrafficOnly: true
    // Public endpoint with Entra only for the pilot; a private endpoint is production work.
    publicNetworkAccess: 'Enabled'
  }
}

resource blobService 'Microsoft.Storage/storageAccounts/blobServices@2023-05-01' = {
  parent: account
  name: 'default'
  properties: {
    deleteRetentionPolicy: {
      enabled: true
      days: retention.evidenceSoftDelete
    }
    containerDeleteRetentionPolicy: {
      enabled: true
      days: retention.evidenceSoftDelete
    }
  }
}

resource evidence 'Microsoft.Storage/storageAccounts/blobServices/containers@2023-05-01' = {
  parent: blobService
  name: 'evidence'
  properties: {
    publicAccess: 'None'
  }
}

// Container level WORM, time based. No versioning needed: an overwrite is refused outright.
resource writeOnce 'Microsoft.Storage/storageAccounts/blobServices/containers/immutabilityPolicies@2023-05-01' = {
  parent: evidence
  name: 'default'
  properties: {
    immutabilityPeriodSinceCreationInDays: retention.evidenceWriteOnce
    allowProtectedAppendWrites: false
  }
}

// The hub adds evidence and reads it back to confirm a retry; nothing else, nowhere else.
resource hubWritesEvidence 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(evidence.id, identityPrincipalId, storageBlobDataContributor)
  scope: evidence
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', storageBlobDataContributor)
    principalId: identityPrincipalId
    principalType: 'ServicePrincipal'
  }
}

resource operatorReadsEvidence 'Microsoft.Authorization/roleAssignments@2022-04-01' = if (!empty(readerPrincipalId)) {
  name: guid(account.id, readerPrincipalId, storageBlobDataReader)
  scope: account
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', storageBlobDataReader)
    principalId: readerPrincipalId
    principalType: 'User'
  }
}

resource accessLog 'Microsoft.Insights/diagnosticSettings@2021-05-01-preview' = {
  name: 'evidence-access'
  scope: blobService
  properties: {
    workspaceId: workspace.id
    logs: [
      { category: 'StorageRead', enabled: true }
      { category: 'StorageWrite', enabled: true }
      { category: 'StorageDelete', enabled: true }
    ]
  }
}

resource noDelete 'Microsoft.Authorization/locks@2020-05-01' = {
  name: 'evidence-no-delete'
  scope: account
  properties: {
    level: 'CanNotDelete'
    notes: 'Audit evidence for Gatehouse runs. Removing this lock is a recorded decision in docs/decisions.md.'
  }
  dependsOn: [
    writeOnce
    hubWritesEvidence
    operatorReadsEvidence
    accessLog
  ]
}

output evidenceBlobEndpoint string = account.properties.primaryEndpoints.blob

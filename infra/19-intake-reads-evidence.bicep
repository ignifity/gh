// Step 19: the identity of the Intake may read the evidence container (essential outcome 3,
// access; docs/data-control-design.md, decision 17). Operator run (one role assignment),
// deployed into the resource group of the evidence account, like infra/14-evidence.bicep.
//
// A read door of the Intake gives the evidence file of a run to a caller who asks for it
// (ReadRunFunction). Until the door has an identity of its own it reads the file as
// gatehouseid, which may also add a file. The door's own identity reads and nothing else:
// Storage Blob Data Reader on the one container. The hub stays the only writer.
//
// The role is in a file of its own, and not in infra/14-evidence.bicep, so that giving it
// does not deploy the account, its lock and its write once policy again.
//
// Deploy, from the repository root (Cloud Shell, bash), after infra/18-intake-identity.bicep:
//   az deployment group what-if -g gatehouseevidence -f infra/19-intake-reads-evidence.bicep -p intakePrincipalId=$(az identity show -g gatehousedev -n gatehouseintakeid --query principalId -o tsv)
//   az deployment group create -g gatehouseevidence -f infra/19-intake-reads-evidence.bicep -p intakePrincipalId=$(az identity show -g gatehousedev -n gatehouseintakeid --query principalId -o tsv) --query properties.provisioningState -o tsv
// Verify:
//   az role assignment list --scope $(az storage account show -g gatehouseevidence -n gatehouseevidence --query id -o tsv)/blobServices/default/containers/evidence --query "[].{role:roleDefinitionName, kind:principalType}" -o table
// The account has a lock that forbids a delete. Under that lock a resource can still be
// changed, and it is the read only lock that prevents the assignment of a role on a storage
// account or a container (Microsoft Learn, Lock your Azure resources to protect your
// infrastructure, read 13 November 2026).
// To check on first deploy: that the what-if names one role assignment to create and nothing
// else.

param accountName string = 'gatehouseevidence'
param containerName string = 'evidence'

// BCP120: the name of a role assignment must be known when the deployment starts, so the id
// of the identity arrives as a parameter, as in infra/14-evidence.bicep.
param intakePrincipalId string

// Built-in role, with the id infra/14-evidence.bicep uses for the operator's reading role.
// Verify with: az role definition list --name "Storage Blob Data Reader" --query "[].name" -o tsv
var storageBlobDataReader = '2a2b9908-6ea1-4ae2-8e65-a410df84e7d1'

resource account 'Microsoft.Storage/storageAccounts@2023-05-01' existing = {
  name: accountName
}

resource blobService 'Microsoft.Storage/storageAccounts/blobServices@2023-05-01' existing = {
  parent: account
  name: 'default'
}

resource evidence 'Microsoft.Storage/storageAccounts/blobServices/containers@2023-05-01' existing = {
  parent: blobService
  name: containerName
}

resource intakeReadsEvidence 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(evidence.id, intakePrincipalId, storageBlobDataReader)
  scope: evidence
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', storageBlobDataReader)
    principalId: intakePrincipalId
    principalType: 'ServicePrincipal'
  }
}

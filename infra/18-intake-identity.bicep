// Step 18: an identity of its own for the Intake, the door that faces the internet (essential
// outcome 3, access; docs/data-control-design.md, decision 17). Operator run (an identity and
// role assignments).
//
// Until this step the Intake signs in as gatehouseid, the identity of the hub. So a fault in
// the door would hold every role of the hub: it could write a run record, add to the timeline,
// take work from the queues. This file makes gatehouseintakeid and gives it what the code of
// the door uses, read call by call on 13 November 2026, and nothing else:
//
//   App Configuration Data Reader        the store: the door reads its settings at the start
//   EventGrid Data Sender                the topic: the door publishes an event
//   Key Vault Secrets User               the vault: the platform hands the door the secret of the
//                                        service hook, the one secret the vault holds
//   Storage Blob Data Owner              the account of the Functions host: its keys, its leases
//                                        and its package, and the pages the indexer fetched. It is
//                                        the least Microsoft Learn names for a host that signs in
//                                        with an identity (Configure connections to remote services
//                                        in Azure Functions, read 13 November 2026)
//   Monitoring Metrics Publisher         Application Insights: the door sends its log
//   Cognitive Services OpenAI User       the AI account: the indexer asks for an embedding
//   Gatehouse metadata reader            the Cosmos account: what the client library reads first
//   Cosmos DB Built-in Data Contributor  the container of deliveries: the id of a delivery, and a
//                                        results file kept for the hub
//   Cosmos DB Built-in Data Reader       the container of runs: a read door reads a run record
//
// What it does not get: a role that writes a run record, any role on the timeline, a role on
// the Service Bus, the registry, Content Safety, the account of a judge in Canada. Two more
// things the door uses are not in this file, because they are not in this resource group or
// not roles of Azure: the reader on the evidence container (infra/19-intake-reads-evidence.bicep)
// and the role in the PostgreSQL database of the standards (infra/deploy.md, step 18).
//
// This file changes nothing that runs. The Intake signs in as the new identity only when its
// own file is deployed with the name of it (infra/09-intake.bicep, -p identityName=...), ten
// minutes or more after this one: a new role can take up to ten minutes to take effect
// (Microsoft Learn, Troubleshoot Azure RBAC, read 13 November 2026).
//
// Deploy, from the repository root (Cloud Shell, bash):
//   az deployment group what-if -g gatehousedev -f infra/18-intake-identity.bicep
//   az deployment group create -g gatehousedev -f infra/18-intake-identity.bicep --query properties.provisioningState -o tsv
// Verify:
//   az role assignment list --assignee $(az identity show -g gatehousedev -n gatehouseintakeid --query principalId -o tsv) --all --query "[].{role:roleDefinitionName, on:scope}" -o table
//   az cosmosdb sql role assignment list -g gatehousedev -a gatehousecosmos --query "[?principalId=='$(az identity show -g gatehousedev -n gatehouseintakeid --query principalId -o tsv)'].{role:roleDefinitionId, on:scope}" -o table
// To check on first deploy: that the what-if names one identity, six role assignments and
// three data roles of Cosmos to create, and nothing to change or to delete.

param identityName string = 'gatehouseintakeid'
param location string = resourceGroup().location
param configStoreName string = 'gatehouseappcfg'
param eventGridTopicName string = 'gatehouseeg'
param keyVaultName string = 'gatehousekv'
param storageAccountName string = 'gatehousest'
param appInsightsName string = 'gatehouseinsights'
param aiAccountName string = 'gatehouseai'
param cosmosAccountName string = 'gatehousecosmos'
param cosmosDatabaseName string = 'gatehouse'

// Built-in roles, each with the id the file that gave it to gatehouseid uses.
// Verify each with: az role definition list --name "<role name>" --query "[].name" -o tsv
var appConfigDataReader = '516239f1-63e1-4d78-a4de-a74fb236a071'
var eventGridDataSender = 'd5a91429-5739-47e2-a06b-3470a27159e7'
var keyVaultSecretsUser = '4633458b-17de-408a-b874-0445c86b69e6'
var storageBlobDataOwner = 'b7e6dc6d-f1e8-4753-8033-0f276bb0955b'
var monitoringMetricsPublisher = '3913510d-42f4-4e42-8a64-420c390055eb'
var cognitiveServicesOpenAIUser = '5e0bd9bd-7b93-4f28-af87-19fc36ad61bd'

// The two data roles every Cosmos account has, assigned inside the account.
var cosmosDataReader = '00000000-0000-0000-0000-000000000001'
var cosmosDataContributor = '00000000-0000-0000-0000-000000000002'

resource identity 'Microsoft.ManagedIdentity/userAssignedIdentities@2023-01-31' = {
  name: identityName
  location: location
  tags: {
    product: 'gatehouse'
    box: '1-service-identity'
  }
}

resource configStore 'Microsoft.AppConfiguration/configurationStores@2024-06-01' existing = {
  name: configStoreName
}

resource topic 'Microsoft.EventGrid/topics@2025-02-15' existing = {
  name: eventGridTopicName
}

resource vault 'Microsoft.KeyVault/vaults@2023-07-01' existing = {
  name: keyVaultName
}

resource storage 'Microsoft.Storage/storageAccounts@2023-05-01' existing = {
  name: storageAccountName
}

resource appInsights 'Microsoft.Insights/components@2020-02-02' existing = {
  name: appInsightsName
}

resource aiAccount 'Microsoft.CognitiveServices/accounts@2024-10-01' existing = {
  name: aiAccountName
}

resource cosmos 'Microsoft.DocumentDB/databaseAccounts@2024-05-15' existing = {
  name: cosmosAccountName
}

// The role infra/06-cosmos.bicep defines, found by the name that file gives it.
resource metadataReaderRole 'Microsoft.DocumentDB/databaseAccounts/sqlRoleDefinitions@2024-05-15' existing = {
  parent: cosmos
  name: guid(cosmos.id, 'Gatehouse metadata reader')
}

resource readsSettings 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(configStore.id, identity.id, appConfigDataReader)
  scope: configStore
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', appConfigDataReader)
    principalId: identity.properties.principalId
    principalType: 'ServicePrincipal'
  }
}

resource publishesEvents 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(topic.id, identity.id, eventGridDataSender)
  scope: topic
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', eventGridDataSender)
    principalId: identity.properties.principalId
    principalType: 'ServicePrincipal'
  }
}

// The vault holds one secret, the value of the service hook header, and nothing reads it but
// the door. So the role on the vault is the role on that secret. Microsoft recommends a vault
// for each application with the roles on the vault, and not a role on a single secret
// (Microsoft Learn, Provide access to Key Vault keys, certificates, and secrets with Azure
// role-based access control, read 13 November 2026).
resource readsTheHookSecret 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(vault.id, identity.id, keyVaultSecretsUser)
  scope: vault
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', keyVaultSecretsUser)
    principalId: identity.properties.principalId
    principalType: 'ServicePrincipal'
  }
}

// The name is the one infra/09-intake.bicep gives the same assignment, so that the deploy of
// that file with this identity finds it made and makes no second one.
resource hostStorageOwner 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(storage.id, identity.id, storageBlobDataOwner)
  scope: storage
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', storageBlobDataOwner)
    principalId: identity.properties.principalId
    principalType: 'ServicePrincipal'
  }
}

resource sendsItsLog 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(appInsights.id, identity.id, monitoringMetricsPublisher)
  scope: appInsights
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', monitoringMetricsPublisher)
    principalId: identity.properties.principalId
    principalType: 'ServicePrincipal'
  }
}

// The role opens every deployment of the account, the judge among them. Whether Azure can
// give it for one deployment is to check (decision 17, the limits).
resource asksForEmbeddings 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(aiAccount.id, identity.id, cognitiveServicesOpenAIUser)
  scope: aiAccount
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', cognitiveServicesOpenAIUser)
    principalId: identity.properties.principalId
    principalType: 'ServicePrincipal'
  }
}

var deliveriesScope = '${cosmos.id}/dbs/${cosmosDatabaseName}/colls/deliveries'
var runsScope = '${cosmos.id}/dbs/${cosmosDatabaseName}/colls/runs'

resource readsCosmosMetadata 'Microsoft.DocumentDB/databaseAccounts/sqlRoleAssignments@2024-05-15' = {
  parent: cosmos
  name: guid(cosmos.id, identity.id, metadataReaderRole.id)
  properties: {
    roleDefinitionId: metadataReaderRole.id
    principalId: identity.properties.principalId
    scope: cosmos.id
  }
}

resource writesDeliveries 'Microsoft.DocumentDB/databaseAccounts/sqlRoleAssignments@2024-05-15' = {
  parent: cosmos
  name: guid(deliveriesScope, identity.id, cosmosDataContributor)
  properties: {
    roleDefinitionId: '${cosmos.id}/sqlRoleDefinitions/${cosmosDataContributor}'
    principalId: identity.properties.principalId
    scope: deliveriesScope
  }
  dependsOn: [ readsCosmosMetadata ] // Cosmos role assignments are created one at a time
}

// Read and nothing else: the door answers a read door from a run record and never writes one.
resource readsRuns 'Microsoft.DocumentDB/databaseAccounts/sqlRoleAssignments@2024-05-15' = {
  parent: cosmos
  name: guid(runsScope, identity.id, cosmosDataReader)
  properties: {
    roleDefinitionId: '${cosmos.id}/sqlRoleDefinitions/${cosmosDataReader}'
    principalId: identity.properties.principalId
    scope: runsScope
  }
  dependsOn: [ writesDeliveries ]
}

// No id is given out: the notes ask Azure for the identity by its name where one is needed.
output identityName string = identity.name

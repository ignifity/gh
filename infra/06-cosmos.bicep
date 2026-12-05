// Step 6: Cosmos DB NoSQL, serverless, data plane RBAC only. Database gatehouse, containers runs, deliveries and traceability.
// Deploy:  az deployment group create -g gatehousedev -f infra/06-cosmos.bicep
// Verify:  az cosmosdb show -g gatehousedev -n gatehousecosmos --query "{localAuthDisabled:disableLocalAuth, serverless:capabilities[].name}"
//          az cosmosdb sql container list -g gatehousedev -a gatehousecosmos -d gatehouse --query "[].{name:name, pk:resource.partitionKey.paths}" -o table
//          az cosmosdb sql role definition list -g gatehousedev -a gatehousecosmos --query "[].{name:roleName, actions:permissions[0].dataActions}" -o json
//          az cosmosdb sql role assignment list -g gatehousedev -a gatehousecosmos --query "[].{principal:principalId, role:roleDefinitionId, scope:scope}" -o table
//
// The timeline is append only by permission, not only by code (findings F11, 9 Nov 2026). gatehouseid holds:
//   Gatehouse metadata reader (readMetadata) on the account, which every SDK needs to start;
//   Cosmos DB Built-in Data Contributor on runs and on deliveries only;
//   Gatehouse timeline writer (readMetadata, items/create) on traceability: no read, replace, upsert,
//   delete or query, so neither the hub nor anyone holding its identity can change or remove an entry.
// Before 9 Nov the identity held Data Contributor on the whole account. Incremental deployment never
// deletes a resource the template no longer names, so that assignment stays until the operator deletes
// it, after the scoped ones are proven (deploy.md): add first, remove second, or the hub and the
// Intake lose access in between. No person gets a data role from this file: until 11 Nov 2026 it gave
// the deployer Data Contributor on the account, with which a person could change or delete an entry of
// the timeline. A person who wants to look gives themselves the built in Data Reader by hand
// (infra/deploy.md, the operator's reading roles), and rules/data-rules.json names it.

param accountName string = 'gatehousecosmos'
param databaseName string = 'gatehouse'
param identityName string = 'gatehouseid'
// Canada East, not resourceGroup().location: Canada Central refuses new Cosmos accounts (capacity, Nov 2026).
param location string = 'canadaeast'

// Cosmos data plane built-in role, assigned inside the account, not through Azure RBAC.
var cosmosDataContributor = '00000000-0000-0000-0000-000000000002'
var readMetadata = 'Microsoft.DocumentDB/databaseAccounts/readMetadata'
var createItems = 'Microsoft.DocumentDB/databaseAccounts/sqlDatabases/containers/items/create'

resource identity 'Microsoft.ManagedIdentity/userAssignedIdentities@2023-01-31' existing = {
  name: identityName
}

resource account 'Microsoft.DocumentDB/databaseAccounts@2024-05-15' = {
  name: accountName
  location: location
  kind: 'GlobalDocumentDB'
  properties: {
    databaseAccountOfferType: 'Standard'
    consistencyPolicy: {
      defaultConsistencyLevel: 'Session'
    }
    locations: [
      {
        locationName: location
        failoverPriority: 0
        isZoneRedundant: false
      }
    ]
    capabilities: [
      {
        name: 'EnableServerless'
      }
    ]
    disableLocalAuth: true
    publicNetworkAccess: 'Enabled'
    minimalTlsVersion: 'Tls12'
  }
}

// How long each store keeps what it holds is a rule of the organization, kept in one file:
// rules/data-rules.json, retentionDays (essential outcome 3A; docs/data-control-design.md).
// This template reads that part of the file, and no other part, so one edit by pull request
// changes the rule and what is deployed. The data check of the pipeline reads the live value
// back against the same file. 0 days means: kept until a person deletes it.
var retention = loadJsonContent('../rules/data-rules.json', '$.retentionDays')
var day = 86400

resource database 'Microsoft.DocumentDB/databaseAccounts/sqlDatabases@2024-05-15' = {
  parent: account
  name: databaseName
  properties: {
    resource: {
      id: databaseName
    }
  }
}

resource runs 'Microsoft.DocumentDB/databaseAccounts/sqlDatabases/containers@2024-05-15' = {
  parent: database
  name: 'runs'
  properties: {
    resource: {
      id: 'runs'
      partitionKey: {
        paths: [ '/workItemId' ]
        kind: 'Hash'
      }
      // -1: the time to live is on and a record has none of its own, so nothing expires. With a
      // number of days in the rules, a run record is deleted that long after its last change.
      defaultTtl: retention.runs == 0 ? -1 : retention.runs * day
    }
  }
}

// Service hook delivery ids for the Intake Function's dedupe (Redis is cut until after 22 Dec).
// Create with "if not exists": the first write wins, the second is a conflict and is dropped.
// Old ids expire after seven days; by then Azure DevOps has long stopped retrying a delivery.
// Since 12 Nov 2026 the container also holds a results file a system sent through the results
// door, while it waits for the hub to attach it to the card (docs/evidence-and-measures-design.md,
// section 4.10). It is one document for one delivery, and it leaves by the same time to live.
resource deliveries 'Microsoft.DocumentDB/databaseAccounts/sqlDatabases/containers@2024-05-15' = {
  parent: database
  name: 'deliveries'
  properties: {
    resource: {
      id: 'deliveries'
      partitionKey: {
        paths: [ '/id' ]
        kind: 'Hash'
      }
      defaultTtl: retention.deliveryIds == 0 ? -1 : retention.deliveryIds * day
    }
  }
}

resource traceability 'Microsoft.DocumentDB/databaseAccounts/sqlDatabases/containers@2024-05-15' = {
  parent: database
  name: 'traceability'
  properties: {
    // With 0 days in the rules the container has no time to live at all, as it always had:
    // an entry of the timeline never expires. With a number, an entry is deleted that long
    // after it was written. The hub can still only add an entry.
    resource: union({
      id: 'traceability'
      partitionKey: {
        paths: [ '/requirementId' ]
        kind: 'Hash'
      }
    }, retention.timeline == 0 ? {} : { defaultTtl: retention.timeline * day })
  }
}

// Metadata only, on the account: the SDKs read the account's regions and each container's partition
// key before any data call. It reads no item (data plane security reference, required metadata).
resource metadataReaderRole 'Microsoft.DocumentDB/databaseAccounts/sqlRoleDefinitions@2024-05-15' = {
  parent: account
  name: guid(account.id, 'Gatehouse metadata reader')
  properties: {
    roleName: 'Gatehouse metadata reader'
    type: 'CustomRole'
    assignableScopes: [ account.id ]
    permissions: [
      {
        dataActions: [ readMetadata ]
      }
    ]
  }
}

// Create and nothing else. Native Cosmos RBAC has no notDataActions: what is not listed is denied.
resource timelineWriterRole 'Microsoft.DocumentDB/databaseAccounts/sqlRoleDefinitions@2024-05-15' = {
  parent: account
  name: guid(account.id, 'Gatehouse timeline writer')
  properties: {
    roleName: 'Gatehouse timeline writer'
    type: 'CustomRole'
    assignableScopes: [ account.id ]
    permissions: [
      {
        dataActions: [ readMetadata, createItems ]
      }
    ]
  }
  dependsOn: [ metadataReaderRole ] // one change to the account's roles at a time
}

var runsScope = '${account.id}/dbs/${database.name}/colls/${runs.name}'
var deliveriesScope = '${account.id}/dbs/${database.name}/colls/${deliveries.name}'
var traceabilityScope = '${account.id}/dbs/${database.name}/colls/${traceability.name}'

resource identityMetadataRole 'Microsoft.DocumentDB/databaseAccounts/sqlRoleAssignments@2024-05-15' = {
  parent: account
  name: guid(account.id, identity.id, metadataReaderRole.id)
  properties: {
    roleDefinitionId: metadataReaderRole.id
    principalId: identity.properties.principalId
    scope: account.id
  }
  dependsOn: [ timelineWriterRole ]
}

resource identityRunsRole 'Microsoft.DocumentDB/databaseAccounts/sqlRoleAssignments@2024-05-15' = {
  parent: account
  name: guid(runsScope, identity.id, cosmosDataContributor)
  properties: {
    roleDefinitionId: '${account.id}/sqlRoleDefinitions/${cosmosDataContributor}'
    principalId: identity.properties.principalId
    scope: runsScope
  }
  dependsOn: [ identityMetadataRole ] // Cosmos role assignments are created one at a time
}

resource identityDeliveriesRole 'Microsoft.DocumentDB/databaseAccounts/sqlRoleAssignments@2024-05-15' = {
  parent: account
  name: guid(deliveriesScope, identity.id, cosmosDataContributor)
  properties: {
    roleDefinitionId: '${account.id}/sqlRoleDefinitions/${cosmosDataContributor}'
    principalId: identity.properties.principalId
    scope: deliveriesScope
  }
  dependsOn: [ identityRunsRole ]
}

resource identityTimelineRole 'Microsoft.DocumentDB/databaseAccounts/sqlRoleAssignments@2024-05-15' = {
  parent: account
  name: guid(traceabilityScope, identity.id, timelineWriterRole.id)
  properties: {
    roleDefinitionId: timelineWriterRole.id
    principalId: identity.properties.principalId
    scope: traceabilityScope
  }
  dependsOn: [ identityDeliveriesRole ]
}

output accountEndpoint string = account.properties.documentEndpoint

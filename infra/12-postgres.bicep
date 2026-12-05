// Step 12: PostgreSQL Flexible Server for the standards knowledge base (pgvector).
// Operator run (creates a server and an Entra administrator), not pipeline run.
// Deploy:  az deployment group create -g gatehousedev -f infra/12-postgres.bicep -p identityPrincipalId=$(az identity show -g gatehousedev -n gatehouseid --query principalId -o tsv) deployerPrincipalId=$(az ad signed-in-user show --query id -o tsv) deployerPrincipalName=$(az ad signed-in-user show --query userPrincipalName -o tsv)
// Verify:  az postgres flexible-server show -g gatehousedev -n gatehousepg --query "{state:state, version:version, auth:authConfig}"
//          az postgres flexible-server parameter show -g gatehousedev -s gatehousepg -n azure.extensions --query value
// To check on first deploy: Burstable capacity in the region (fall back like Cosmos did),
// and whether PG 16 is offered there; the vector extension must appear in azure.extensions.
// Entra only: passwordAuth is Disabled, no administratorLogin anywhere (rule 3, no secrets).
// Network: public access with one firewall rule, from 0.0.0.0 to 0.0.0.0, for version 1.
// Azure reads that rule as every address of Azure, the resources of other customers among
// them (Microsoft Learn, Add firewall rules in Azure Database for PostgreSQL flexible server,
// read 12 November 2026). What protects the server is the sign in. The data rules accept the
// rule by name (rules/data-rules.json, networkAllowed), and the data check reads it back.
// Private networking is Phase 2.

param serverName string = 'gatehousepg'
param identityName string = 'gatehouseid'
// An administrator's name must be known when the deployment starts (BCP120, proven
// 4 Nov), so the identity's principal id arrives as a parameter, not a runtime read.
param identityPrincipalId string
param location string = resourceGroup().location
param deployerPrincipalId string = ''
param deployerPrincipalName string = ''

resource server 'Microsoft.DBforPostgreSQL/flexibleServers@2024-08-01' = {
  name: serverName
  location: location
  sku: {
    name: 'Standard_B1ms'
    tier: 'Burstable'
  }
  properties: {
    version: '16'
    storage: {
      storageSizeGB: 32
    }
    authConfig: {
      activeDirectoryAuth: 'Enabled'
      passwordAuth: 'Disabled'
      tenantId: subscription().tenantId
    }
    backup: {
      backupRetentionDays: 7
      geoRedundantBackup: 'Disabled'
    }
    highAvailability: {
      mode: 'Disabled'
    }
  }
}

// The hub's identity signs in as itself; the deployer administers.
resource identityAdmin 'Microsoft.DBforPostgreSQL/flexibleServers/administrators@2024-08-01' = {
  parent: server
  name: identityPrincipalId
  properties: {
    principalName: identityName
    principalType: 'ServicePrincipal'
    tenantId: subscription().tenantId
  }
}

resource deployerAdmin 'Microsoft.DBforPostgreSQL/flexibleServers/administrators@2024-08-01' = if (!empty(deployerPrincipalId)) {
  parent: server
  name: deployerPrincipalId
  properties: {
    principalName: deployerPrincipalName
    principalType: 'User'
    tenantId: subscription().tenantId
  }
  dependsOn: [ identityAdmin ] // administrators deploy one at a time
}

resource standardsDb 'Microsoft.DBforPostgreSQL/flexibleServers/databases@2024-08-01' = {
  parent: server
  name: 'standards'
}

// Allowlist the vector extension; CREATE EXTENSION still runs in the schema script.
resource extensions 'Microsoft.DBforPostgreSQL/flexibleServers/configurations@2024-08-01' = {
  parent: server
  name: 'azure.extensions'
  properties: {
    value: 'VECTOR'
    source: 'user-override'
  }
  dependsOn: [ standardsDb ]
}

// Version 1 network stance: reachable from any address of Azure, and from no other address.
resource azureServicesRule 'Microsoft.DBforPostgreSQL/flexibleServers/firewallRules@2024-08-01' = {
  parent: server
  name: 'AllowAllAzureServicesAndResourcesWithinAzureIps'
  properties: {
    startIpAddress: '0.0.0.0'
    endIpAddress: '0.0.0.0'
  }
}

output serverName string = server.name
output serverFqdn string = server.properties.fullyQualifiedDomainName

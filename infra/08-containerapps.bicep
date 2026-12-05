// Step 8: Container Apps environment and the container registry. The hub app itself comes with slice 1.
// Deploy:  az deployment group create -g gatehousedev -f infra/08-containerapps.bicep
// Verify:  az containerapp env show -g gatehousedev -n gatehouseenv --query "{state:properties.provisioningState, logs:properties.appLogsConfiguration.destination, domain:properties.defaultDomain}"
//          az acr show -g gatehousedev -n gatehouseacr --query "{sku:sku.name, adminUser:adminUserEnabled, loginServer:loginServer}"
// ACR names are global. If gatehouseacr is taken, pass -p registryName=gatehouseacr<suffix> and log it.

param environmentName string = 'gatehouseenv'
param registryName string = 'gatehouseacr'
param workspaceName string = 'gatehouselogs'
param identityName string = 'gatehouseid'
param location string = resourceGroup().location

// Built-in role: AcrPull. Verify: az role definition list --name AcrPull --query "[].name" -o tsv
var acrPull = '7f951dda-4ed3-4680-a7ca-43fe172d538d'

resource identity 'Microsoft.ManagedIdentity/userAssignedIdentities@2023-01-31' existing = {
  name: identityName
}

resource workspace 'Microsoft.OperationalInsights/workspaces@2022-10-01' existing = {
  name: workspaceName
}

resource registry 'Microsoft.ContainerRegistry/registries@2023-07-01' = {
  name: registryName
  location: location
  sku: {
    name: 'Basic'
  }
  properties: {
    adminUserEnabled: false // pulls use the managed identity; the pipeline pushes with its own identity
    publicNetworkAccess: 'Enabled'
  }
}

resource pull 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(registry.id, identity.id, acrPull)
  scope: registry
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', acrPull)
    principalId: identity.properties.principalId
    principalType: 'ServicePrincipal'
  }
}

// Consumption environment. The workspace shared key is read here at deploy time, never stored in the repo.
resource environment 'Microsoft.App/managedEnvironments@2024-03-01' = {
  name: environmentName
  location: location
  properties: {
    appLogsConfiguration: {
      destination: 'log-analytics'
      logAnalyticsConfiguration: {
        customerId: workspace.properties.customerId
        sharedKey: workspace.listKeys().primarySharedKey
      }
    }
    zoneRedundant: false
    workloadProfiles: [
      {
        name: 'Consumption'
        workloadProfileType: 'Consumption'
      }
    ]
  }
}

output environmentId string = environment.id
output registryLoginServer string = registry.properties.loginServer

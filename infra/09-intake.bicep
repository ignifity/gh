// Step 9: the Intake Function app, Flex Consumption. Receives Azure DevOps service hooks and
// publishes CloudEvents to gatehouse-events. .NET 10 isolated is GA on Functions but not on
// Linux Consumption, so the plan is Flex Consumption (FC1).
// Before the first deploy, confirm the region offers Flex:
//   az functionapp list-flexconsumption-locations --query "[].name" -o tsv | grep -i canada
// Deploy:  az deployment group create -g gatehousedev -f infra/09-intake.bicep
// Verify:  az functionapp show -g gatehousedev -n gatehousefn --query "{state:state, runtime:properties.functionAppConfig.runtime, identity:identity.type}"
//          az functionapp config appsettings list -g gatehousedev -n gatehousefn --query "[].name" -o tsv
// Function app names are global. If gatehousefn is taken, pass -p functionAppName=gatehousefn<suffix> and log it.

param functionAppName string = 'gatehousefn'
param planName string = 'gatehousefnplan'
param storageAccountName string = 'gatehousest'
// The identity the app signs in as. Since 14 November 2026 it is the identity of the door itself,
// gatehouseintakeid (infra/18-intake-identity.bicep; docs/data-control-design.md, decision 17).
// Its roles and its role in the database of the standards must be there before a deploy
// (infra/deploy.md, step 18). To move the app back to the identity of the hub, which still
// holds what the door used: -p identityName=gatehouseid.
param identityName string = 'gatehouseintakeid'
param keyVaultName string = 'gatehousekv'
param configStoreName string = 'gatehouseappcfg'
param cosmosAccountName string = 'gatehousecosmos'
param eventGridTopicName string = 'gatehouseeg'
param appInsightsName string = 'gatehouseinsights'
param location string = resourceGroup().location

// What the standards indexer of the Intake calls (step 13): the PostgreSQL server that holds the
// standards, and the account and the deployment of the embedding model.
param postgresServerName string = 'gatehousepg'
param aiAccountName string = 'gatehouseai'
param embeddingDeploymentName string = 'text-embedding-3-small'

// A sign in at the doors, beside the key (docs/data-control-design.md, decision 19). The operator
// makes the application of the doors in Microsoft Entra ID and gives its client id here at deploy
// time, with the object ids of the identities that may call a door. Neither is in the
// repository. As it stands, with no id, the authentication of the platform is off and a door
// asks for its key alone: a deploy of this file without the ids is also the way back.
@description('The client id of the application of the doors in Microsoft Entra ID. Empty: the doors ask for no sign in.')
param doorsApplicationId string = ''
@description('The object ids of the identities that may call a door. Read only when doorsApplicationId is given.')
param doorsCallers array = []
@description('Who refuses a call without a token, when a sign in is asked for. true: the platform, before any code of Gatehouse runs. false: the code of the door.')
param doorsRefusedByThePlatform bool = true

// The deployment package container; the host storage is the same account.
var deploymentContainerName = 'function-releases'

// Built-in role: Storage Blob Data Owner. The Functions host needs it on its storage when
// AzureWebJobsStorage uses an identity instead of a key (shared keys are off on gatehousest).
// Verify: az role definition list --name "Storage Blob Data Owner" --query "[].name" -o tsv
var storageBlobDataOwner = 'b7e6dc6d-f1e8-4753-8033-0f276bb0955b'

resource identity 'Microsoft.ManagedIdentity/userAssignedIdentities@2023-01-31' existing = {
  name: identityName
}

resource storage 'Microsoft.Storage/storageAccounts@2023-05-01' existing = {
  name: storageAccountName
}

resource vault 'Microsoft.KeyVault/vaults@2023-07-01' existing = {
  name: keyVaultName
}

resource configStore 'Microsoft.AppConfiguration/configurationStores@2024-06-01' existing = {
  name: configStoreName
}

resource cosmos 'Microsoft.DocumentDB/databaseAccounts@2024-05-15' existing = {
  name: cosmosAccountName
}

resource topic 'Microsoft.EventGrid/topics@2025-02-15' existing = {
  name: eventGridTopicName
}

resource appInsights 'Microsoft.Insights/components@2020-02-02' existing = {
  name: appInsightsName
}

resource postgres 'Microsoft.DBforPostgreSQL/flexibleServers@2024-08-01' existing = {
  name: postgresServerName
}

resource blobService 'Microsoft.Storage/storageAccounts/blobServices@2023-05-01' existing = {
  parent: storage
  name: 'default'
}

resource deploymentContainer 'Microsoft.Storage/storageAccounts/blobServices/containers@2023-05-01' = {
  parent: blobService
  name: deploymentContainerName
  properties: {
    publicAccess: 'None'
  }
}

resource hostStorageOwner 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(storage.id, identity.id, storageBlobDataOwner)
  scope: storage
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', storageBlobDataOwner)
    principalId: identity.properties.principalId
    principalType: 'ServicePrincipal'
  }
}

resource plan 'Microsoft.Web/serverfarms@2024-04-01' = {
  name: planName
  location: location
  kind: 'functionapp'
  sku: {
    name: 'FC1'
    tier: 'FlexConsumption'
  }
  properties: {
    reserved: true // Linux
  }
}

resource functionApp 'Microsoft.Web/sites@2024-04-01' = {
  name: functionAppName
  location: location
  kind: 'functionapp,linux'
  identity: {
    type: 'UserAssigned'
    userAssignedIdentities: {
      '${identity.id}': {}
    }
  }
  properties: {
    serverFarmId: plan.id
    httpsOnly: true
    // Key Vault references resolve with the system identity by default; this app has none,
    // so the user assigned identity must be named here or SERVICEHOOK_HEADER_VALUE never resolves.
    keyVaultReferenceIdentity: identity.id
    functionAppConfig: {
      deployment: {
        storage: {
          type: 'blobContainer'
          value: '${storage.properties.primaryEndpoints.blob}${deploymentContainerName}'
          authentication: {
            type: 'UserAssignedIdentity'
            userAssignedIdentityResourceId: identity.id
          }
        }
      }
      scaleAndConcurrency: {
        maximumInstanceCount: 40 // the floor the service accepts; one organization's service hooks never need more
        instanceMemoryMB: 2048
      }
      runtime: {
        name: 'dotnet-isolated'
        version: '10.0'
      }
    }
    siteConfig: {
      appSettings: [
        // Host storage by identity: gatehousest has shared keys off, so no connection string exists.
        { name: 'AzureWebJobsStorage__accountName', value: storageAccountName }
        { name: 'AzureWebJobsStorage__credential', value: 'managedidentity' }
        { name: 'AzureWebJobsStorage__clientId', value: identity.properties.clientId }
        { name: 'APPLICATIONINSIGHTS_CONNECTION_STRING', value: appInsights.properties.ConnectionString }
        // Application Insights takes no key alone (DisableLocalAuth in infra/03-monitoring.bicep),
        // so the host of the Functions signs in to it, as gatehouseid, which holds Monitoring
        // Metrics Publisher there. Without this setting every line of the Intake is refused: in
        // the first 14 days of the prototype none arrived (the owner's read of 12 November 2026).
        // The value is the form Microsoft Learn gives for a user assigned identity ("App settings
        // reference for Azure Functions"). A client id is a name, not a secret.
        { name: 'APPLICATIONINSIGHTS_AUTHENTICATION_STRING', value: 'Authorization=AAD;ClientId=${identity.properties.clientId}' }
        // The five settings IntakeSettings requires; local.settings.sample.json is the same list.
        { name: 'APPCONFIG_ENDPOINT', value: configStore.properties.endpoint }
        { name: 'EVENTGRID_TOPIC_ENDPOINT', value: topic.properties.endpoint }
        { name: 'COSMOS_ENDPOINT', value: cosmos.properties.documentEndpoint }
        { name: 'SERVICEHOOK_HEADER_VALUE', value: '@Microsoft.KeyVault(SecretUri=${vault.properties.vaultUri}secrets/servicehook-header)' }
        { name: 'AZURE_CLIENT_ID', value: identity.properties.clientId }
        // The five settings the standards indexer reads (IndexStandardsFunction.SettingNames):
        // names and addresses, no secret. They were set by hand on 4 November 2026, and a deploy
        // of this file sets the list of settings as a whole, so it would have taken them away.
        // The owner read their live values on 12 November 2026. Each line gives that value,
        // worked out from the name of the resource, so a deploy changes none of them
        // (tests/process/test_intake_template.py). The indexer signs in as the identity: its
        // name is its user in PostgreSQL.
        { name: 'INDEXER_PG_HOST', value: postgres.properties.fullyQualifiedDomainName }
        { name: 'INDEXER_PG_USER', value: identityName }
        { name: 'INDEXER_OPENAI_ENDPOINT', value: 'https://${aiAccountName}.openai.azure.com' }
        { name: 'INDEXER_EMBED_DEPLOYMENT', value: embeddingDeploymentName }
        { name: 'INDEXER_BLOB_ENDPOINT', value: 'https://${storageAccountName}.blob.${az.environment().suffixes.storage}' }
      ]
    }
  }
  dependsOn: [
    hostStorageOwner
  ]
}

var doorsAskForASignIn = !empty(doorsApplicationId)
var platformRefuses = doorsAskForASignIn && doorsRefusedByThePlatform
// An empty list of identities would let every identity of the tenant in. So when a sign in is
// asked for and no caller is named, the list holds one id that no identity has: every caller is
// refused with 403 until the operator names one.
var nobody = '00000000-0000-0000-0000-000000000000'

// The settings of the built-in authentication of the app (Microsoft Learn, Configure your App
// Service or Azure Functions app to use Microsoft Entra sign-in, read 14 November 2026). They
// are written also when no sign in is asked for, and say off then. A resource that is made only
// under a condition would leave the settings as they were, and the way back would be no way.
resource doorsSignIn 'Microsoft.Web/sites/config@2024-04-01' = {
  parent: functionApp
  name: 'authsettingsV2'
  properties: {
    platform: {
      enabled: doorsAskForASignIn
    }
    globalValidation: {
      requireAuthentication: platformRefuses
      // 401 and no page to sign in on: a door is called by a system.
      unauthenticatedClientAction: platformRefuses ? 'Return401' : 'AllowAnonymous'
      // Azure DevOps sends no token. Its door asks for no key either: it holds every call to the
      // secret value of one header, which only Azure DevOps and the vault have.
      excludedPaths: platformRefuses ? [ '/api/servicehook' ] : []
    }
    // With no id no provider is named at all: a provider without an application is not a setting.
    identityProviders: doorsAskForASignIn ? {
      azureActiveDirectory: {
        enabled: true
        registration: {
          clientId: doorsApplicationId
          openIdIssuer: '${az.environment().authentication.loginEndpoint}${tenant().tenantId}/v2.0'
        }
        validation: {
          allowedAudiences: [ doorsApplicationId, 'api://${doorsApplicationId}' ]
          defaultAuthorizationPolicy: {
            allowedPrincipals: {
              identities: empty(doorsCallers) ? [ nobody ] : doorsCallers
            }
          }
        }
      }
    } : {}
    // A door holds a token against its settings and keeps none.
    login: {
      tokenStore: {
        enabled: false
      }
    }
  }
}

output functionAppName string = functionApp.name
output serviceHookUrl string = 'https://${functionApp.properties.defaultHostName}/api/servicehook'

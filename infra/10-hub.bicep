// Step 10 file: the hub Container App. Consumes gatehouse-work sessions, writes run records,
// and runs the assessment spoke (judge model, standards retrieval, evidence, Azure DevOps gate).
// The image must exist in ACR before the first deploy; deploy.md step 11 builds it with az acr build.
// Deploy:  az deployment group create -g gatehousedev -f infra/10-hub.bicep -p imageTag=<tag>
// Verify:  az containerapp show -g gatehousedev -n gatehouse-hub --query "{state:properties.provisioningState, image:properties.template.containers[0].image, minReplicas:properties.template.scale.minReplicas}"
//          az containerapp logs show -g gatehousedev -n gatehouse-hub --tail 50
//
// Operator steps BEFORE the spoke's first deploy (spoke-design, operator commands), in order:
//   1. The judge deployment on gatehouseai:
//      az cognitiveservices account deployment create -g gatehousedev -n gatehouseai --deployment-name gatehouse-judge --model-name gpt-5.4-mini --model-version 2026-03-17 --model-format OpenAI --sku-name GlobalStandard --sku-capacity 50
//   2. gatehouseid as a member of the Azure DevOps organization (portal: Organization settings,
//      Users, Add users, search gatehouseid, Basic, project Gatehouse, Project Contributors, no
//      email invite). The hub signs in to Azure DevOps as this managed identity: no PAT, no
//      secret, and every card write shows as gatehouseid. Possible because the subscription and
//      the organization share one tenant (checked 5 Nov 2026; decision 13's PAT is retired).
//   3. The three assessment settings into App Configuration (seeded in 05-appconfig.bicep):
//      az deployment group create -g gatehousedev -f infra/05-appconfig.bicep -p deployerPrincipalId=$(az ad signed-in-user show --query id -o tsv)
//
// The scale rule authenticates as the managed identity (custom.identity), because local auth is
// off on the namespace; gatehouseid already holds Azure Service Bus Data Receiver from step 7.
// API 2025-02-02-preview carries the scale rule identity; move to the stable version when one has it (to check).

param appName string = 'gatehouse-hub'
param environmentName string = 'gatehouseenv'
param registryName string = 'gatehouseacr'
param identityName string = 'gatehouseid'
param serviceBusNamespaceName string = 'gatehousesb'
param cosmosAccountName string = 'gatehousecosmos'
param configStoreName string = 'gatehouseappcfg'
param aiAccountName string = 'gatehouseai'
param postgresServerName string = 'gatehousepg'
// The evidence account (infra/14-evidence.bicep, its own resource group). The hub writes nothing
// to gatehousest any more; that account is the Functions host's.
param evidenceAccountName string = 'gatehouseevidence'

// The Content Safety resource for Prompt Shields (infra/15-contentsafety.bicep, Canada East).
param contentSafetyAccountName string = 'gatehousecs'
param adoOrganizationUrl string = 'https://dev.azure.com/cloudagile-inc'
param adoProject string = 'Gatehouse'
param imageTag string
param location string = resourceGroup().location

resource identity 'Microsoft.ManagedIdentity/userAssignedIdentities@2023-01-31' existing = {
  name: identityName
}

resource environment 'Microsoft.App/managedEnvironments@2024-03-01' existing = {
  name: environmentName
}

resource registry 'Microsoft.ContainerRegistry/registries@2023-07-01' existing = {
  name: registryName
}

resource cosmos 'Microsoft.DocumentDB/databaseAccounts@2024-05-15' existing = {
  name: cosmosAccountName
}

resource configStore 'Microsoft.AppConfiguration/configurationStores@2024-06-01' existing = {
  name: configStoreName
}

resource hub 'Microsoft.App/containerApps@2025-02-02-preview' = {
  name: appName
  location: location
  identity: {
    type: 'UserAssigned'
    userAssignedIdentities: {
      '${identity.id}': {}
    }
  }
  properties: {
    environmentId: environment.id
    configuration: {
      activeRevisionsMode: 'Single'
      registries: [
        {
          server: registry.properties.loginServer
          identity: identity.id
        }
      ]
    }
    template: {
      containers: [
        {
          name: 'hub'
          image: '${registry.properties.loginServer}/gatehouse-hub:${imageTag}'
          resources: {
            cpu: json('0.25')
            memory: '0.5Gi'
          }
          env: [
            { name: 'SERVICEBUS_NAMESPACE', value: '${serviceBusNamespaceName}.servicebus.windows.net' }
            { name: 'COSMOS_ENDPOINT', value: cosmos.properties.documentEndpoint }
            { name: 'APPCONFIG_ENDPOINT', value: configStore.properties.endpoint }
            { name: 'AZURE_CLIENT_ID', value: identity.properties.clientId }
            // The spoke's endpoints, all derived from resource names already in this group;
            // same values the indexer proved live on 4 November (infra/13-indexer-roles.bicep).
            { name: 'OPENAI_ENDPOINT', value: 'https://${aiAccountName}.openai.azure.com' }
            { name: 'POSTGRES_HOST', value: '${postgresServerName}.postgres.database.azure.com' }
            { name: 'POSTGRES_USER', value: identityName }
            { name: 'EVIDENCE_BLOB_ENDPOINT', value: 'https://${evidenceAccountName}.blob.${az.environment().suffixes.storage}' }
            { name: 'CONTENT_SAFETY_ENDPOINT', value: 'https://${contentSafetyAccountName}.cognitiveservices.azure.com' }
            { name: 'ADO_ORG_URL', value: adoOrganizationUrl }
            { name: 'ADO_PROJECT', value: adoProject }
          ]
        }
      ]
      scale: {
        minReplicas: 0
        maxReplicas: 1 // sessions, one worker; the concurrency setting is slice 2 work
        rules: [
          {
            name: 'work-queue'
            custom: {
              type: 'azure-servicebus'
              metadata: {
                queueName: 'gatehouse-work'
                namespace: serviceBusNamespaceName
                messageCount: '1'
              }
              identity: identity.id
            }
          }
          {
            // The audit projection runs in the same app, so an audit message must wake it
            // even when the work queue is empty (gate and reminder events go to audit only).
            name: 'audit-queue'
            custom: {
              type: 'azure-servicebus'
              metadata: {
                queueName: 'gatehouse-audit'
                namespace: serviceBusNamespaceName
                messageCount: '1'
              }
              identity: identity.id
            }
          }
        ]
      }
    }
  }
}

output hubName string = hub.name

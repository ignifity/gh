// Step 2: the service identity (box 1) and the roles it needs on resources that already exist.
// Roles on resources created in later steps ride in those steps, so each step deploys alone.
// Deploy:  az deployment group create -g gatehousedev -f infra/02-identity.bicep
// Verify:  az identity show -g gatehousedev -n gatehouseid --query "{principalId:principalId, clientId:clientId}"
//          az role assignment list --assignee <principalId> --all -o table

@description('User assigned managed identity for the hub, the Intake Function and the MCP Function.')
param identityName string = 'gatehouseid'

@description('The Foundry resource created in the portal in week 0. The identity calls Azure OpenAI through it.')
param foundryAccountName string = 'gatehouseai'

param location string = resourceGroup().location

// Built-in role: Cognitive Services OpenAI User. Verify the id with:
// az role definition list --name "Cognitive Services OpenAI User" --query "[].name" -o tsv
var cognitiveServicesOpenAIUser = '5e0bd9bd-7b93-4f28-af87-19fc36ad61bd'

resource identity 'Microsoft.ManagedIdentity/userAssignedIdentities@2023-01-31' = {
  name: identityName
  location: location
  tags: {
    product: 'gatehouse'
    box: '1-service-identity'
  }
}

resource foundry 'Microsoft.CognitiveServices/accounts@2023-05-01' existing = {
  name: foundryAccountName
}

resource openAiUser 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(foundry.id, identity.id, cognitiveServicesOpenAIUser)
  scope: foundry
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', cognitiveServicesOpenAIUser)
    principalId: identity.properties.principalId
    principalType: 'ServicePrincipal'
  }
}

output identityId string = identity.id
output principalId string = identity.properties.principalId
output clientId string = identity.properties.clientId

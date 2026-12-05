// Step 13: the indexer's access. Operator run (role assignments).
// gatehouseid can already write Blob (step 9 gave it Storage Blob Data Owner) and sign in
// to Postgres as an Entra administrator (step 12); the one missing grant is calling the
// embedding deployment on gatehouseai.
// Deploy:  az deployment group create -g gatehousedev -f infra/13-indexer-roles.bicep -p identityPrincipalId=$(az identity show -g gatehousedev -n gatehouseid --query principalId -o tsv)
// The five settings of the indexer on the Function app are identifiers, not secrets. They were
// set by hand on 4 November 2026. Since 12 November 2026 infra/09-intake.bicep gives them, with
// the values the owner read from the live app, so nobody sets them by hand again.
// Verify:  az role assignment list --scope $(az cognitiveservices account show -g gatehousedev -n gatehouseai --query id -o tsv) -o table
// To check on first deploy: the OpenAI User role definition id below. The host of the OpenAI
// endpoint is openai.azure.com: the setting the owner read from the live app on 12 November 2026.

param accountName string = 'gatehouseai'
// BCP120: a role assignment's name must be known at deployment start, so the principal
// id arrives as a parameter, never as a runtime read.
param identityPrincipalId string

// Cognitive Services OpenAI User: call models, read nothing else.
var openAiUser = '5e0bd9bd-7b93-4f28-af87-19fc36ad61bd'

resource account 'Microsoft.CognitiveServices/accounts@2024-10-01' existing = {
  name: accountName
}

resource identityCallsModels 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(account.id, identityPrincipalId, openAiUser)
  scope: account
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', openAiUser)
    principalId: identityPrincipalId
    principalType: 'ServicePrincipal'
  }
}

// Step 15: Content Safety for Prompt Shields, the guardrail at the input point. Operator run
// (a role assignment). Before any model call the hub sends everything people wrote on the card
// to Prompt Shields, once per run; a suspected hidden instruction stops the run (decisions,
// 6 Nov 2026). Microsoft lists Prompt Shields for the standalone Content Safety API in Canada
// East, not Canada Central (Learn, region availability, read 6 Nov 2026), so this one resource
// lives in Canada East, beside Cosmos; the text stays in Canada. Entra ID only: local keys off,
// a custom subdomain (required for Entra tokens), gatehouseid as Cognitive Services User.
//
// Deploy, from the folder holding this file (Cloud Shell, bash):
//   az deployment group create -g gatehousedev -f 15-contentsafety.bicep -p identityPrincipalId=$(az identity show -g gatehousedev -n gatehouseid --query principalId -o tsv) --query properties.provisioningState
// Verify:
//   az cognitiveservices account show -g gatehousedev -n gatehousecs --query "{kind:kind, sku:sku.name, location:location, endpoint:properties.endpoint, localAuthDisabled:properties.disableLocalAuth}"
//   az role assignment list --scope $(az cognitiveservices account show -g gatehousedev -n gatehousecs --query id -o tsv) --query "[].{who:principalName, role:roleDefinitionName}" -o table
// To check on first deploy: that the name gatehousecs is free as a subdomain (the deployment
// fails if not; pick another and pass -p accountName=...), and that S0 is accepted for kind
// ContentSafety in Canada East. Prompt Shields at S0 is about one call per run here.

param location string = 'canadaeast'
param accountName string = 'gatehousecs'

// BCP120: the role assignment's name must be known at deployment start (as in step 13).
param identityPrincipalId string

// Built-in role. Verify with: az role definition list --name "Cognitive Services User" --query "[].name" -o tsv
var cognitiveServicesUser = 'a97b65f3-24c7-4388-baec-2e87135dc908'

resource contentSafety 'Microsoft.CognitiveServices/accounts@2024-10-01' = {
  name: accountName
  location: location
  kind: 'ContentSafety'
  sku: {
    name: 'S0'
  }
  properties: {
    customSubDomainName: accountName
    disableLocalAuth: true
    // Public endpoint with Entra only for the pilot; a private endpoint is production work.
    publicNetworkAccess: 'Enabled'
  }
}

resource hubCallsPromptShields 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(contentSafety.id, identityPrincipalId, cognitiveServicesUser)
  scope: contentSafety
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', cognitiveServicesUser)
    principalId: identityPrincipalId
    principalType: 'ServicePrincipal'
  }
}

output endpoint string = contentSafety.properties.endpoint

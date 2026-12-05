// Step 17: a judge that processes in Canada (essential outcome 3A, residency). Operator run
// (an account, a model deployment and a role assignment).
//
// The judge the hub serves with, gatehouse-judge on gatehouseai, is a Global Standard
// deployment: a prompt may be processed in any Azure region, and the rules of the
// organization accept that with a reason (rules/data-rules.json, processingOutside). A
// Standard deployment processes a prompt in the region of the deployment (Microsoft Learn,
// Deployment types for Microsoft Foundry Models, read 13 Nov 2026). The model the hub serves
// with is not offered as Standard in a Canadian region. gpt-4o of 2024-11-20 is, in Canada
// East and not in Canada Central (Microsoft Learn, Region availability for Foundry Models
// sold by Azure, the table of Standard deployments, read 13 Nov 2026). gatehouseai is in
// Canada Central, so the deployment needs an account of its own in Canada East.
//
// This file makes that account, the deployment and the role of the hub on it. It changes
// nothing the hub does. The hub knows a judge only when App Configuration names it, and it
// serves with it only when one more key says so (infra/deploy.md, step 17; Judges.cs). Another
// model has another error, so it is graded on the register before it serves a card: an
// evaluation batch names the judge (docs/evaluation.md).
//
// Entra ID only, as on every account of the prototype: local keys off, a custom subdomain
// (required for Entra tokens), gatehouseid as Cognitive Services OpenAI User. The version of
// the model does not move by itself: what was graded is what answers.
//
// Deploy, from the folder holding this file (Cloud Shell, bash):
//   az deployment group what-if -g gatehousedev -f 17-judge-in-canada.bicep -p identityPrincipalId=$(az identity show -g gatehousedev -n gatehouseid --query principalId -o tsv)
//   az deployment group create -g gatehousedev -f 17-judge-in-canada.bicep -p identityPrincipalId=$(az identity show -g gatehousedev -n gatehouseid --query principalId -o tsv) --query properties.provisioningState -o tsv
// Verify:
//   az cognitiveservices account show -g gatehousedev -n gatehouseaieast --query "{kind:kind, location:location, endpoint:properties.endpoint, localAuthDisabled:properties.disableLocalAuth}"
//   az cognitiveservices account deployment list -g gatehousedev -n gatehouseaieast --query "[].{name:name, model:properties.model.name, version:properties.model.version, type:sku.name, capacity:sku.capacity}" -o table
// To check on first deploy: that the name gatehouseaieast is free as a subdomain (the
// deployment fails if not; pick another and pass -p accountName=...), that the subscription
// has quota for gpt-4o as Standard in Canada East (a refusal names the quota; pass a smaller
// -p capacity=...), and that the service takes the API version below for both resources.

param location string = 'canadaeast'
param accountName string = 'gatehouseaieast'
param deploymentName string = 'gatehouse-judge-canada'
param modelName string = 'gpt-4o'
param modelVersion string = '2024-11-20'

// Thousands of tokens a minute. One evaluation run of a system asks about 90 questions with
// about 150,000 tokens of input, and the hub waits out a rate limit (RateLimitRetry), so a
// small number slows a batch and breaks nothing.
@minValue(1)
param capacity int = 50

// BCP120: the role assignment's name must be known at deployment start (as in step 13).
param identityPrincipalId string

// Built-in role. Verify with: az role definition list --name "Cognitive Services OpenAI User" --query "[].name" -o tsv
var cognitiveServicesOpenAIUser = '5e0bd9bd-7b93-4f28-af87-19fc36ad61bd'

resource account 'Microsoft.CognitiveServices/accounts@2024-10-01' = {
  name: accountName
  location: location
  kind: 'OpenAI'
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

// Standard, and not GlobalStandard or DataZoneStandard: the type is what keeps processing in
// the region. The daily data check reads it back (ops/run_data_check.py, check_deployments).
resource judge 'Microsoft.CognitiveServices/accounts/deployments@2024-10-01' = {
  parent: account
  name: deploymentName
  sku: {
    name: 'Standard'
    capacity: capacity
  }
  properties: {
    model: {
      format: 'OpenAI'
      name: modelName
      version: modelVersion
    }
    versionUpgradeOption: 'NoAutoUpgrade'
  }
}

resource hubCallsTheJudge 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(account.id, identityPrincipalId, cognitiveServicesOpenAIUser)
  scope: account
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', cognitiveServicesOpenAIUser)
    principalId: identityPrincipalId
    principalType: 'ServicePrincipal'
  }
}

output endpoint string = account.properties.endpoint
output deployment string = judge.name
output processesIn string = location

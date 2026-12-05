// Gatehouse: the grader of gate 1 of Forebay (archive/forebay/gate-1-build.md, slice 7).
// Deploy:  az deployment group create -g gatehousedev -f infra/22-forebay-grader.bicep -p pipelinePrincipalId=$(az identity show -g gatehousedev -n gatehouse-deploy --query principalId -o tsv)
//
// Two things, on the account that holds the judge:
//   1. A deployment of its own for the grader: another model than the one that drafts, one
//      pinned version, never upgraded by itself (archive/forebay/gate-1/test-set/README.md, section 5,
//      point 5). gpt-5.4 of 2026-03-05 is offered as Global Standard in Canada Central and in
//      Canada East, with reasoning and structured outputs (Microsoft Learn, "Region
//      availability for Foundry Models sold by Azure" and "Foundry Models sold by Azure", read
//      27 November 2026). Global Standard may process a prompt in any Azure region:
//      rules/data-rules.json accepts that for this deployment and says why.
//   2. The role with which the pipeline calls a model, for the identity of the pipeline. The
//      grader runs in the pipeline and never in the hub. Contributor on the resource group does
//      not let the identity call a model. The role is given on the account, so it opens the
//      judge and the embedding model to the pipeline too, as rules/data-rules.json says.
//      Whether Azure can give it for one deployment is to check.
//
// Paid by the token: a deployment that is not called costs nothing.
// To check on the first deploy: that the subscription has quota for this model.

param accountName string = 'gatehouseai'
param deploymentName string = 'forebay-grader'
param modelName string = 'gpt-5.4'
param modelVersion string = '2026-03-05'

@minValue(1)
param capacity int = 50

// The principal of the identity the pipeline signs in as (gatehouse-deploy, infra/11-deploy-identity.bicep).
param pipelinePrincipalId string

var cognitiveServicesOpenAIUser = '5e0bd9bd-7b93-4f28-af87-19fc36ad61bd'

resource account 'Microsoft.CognitiveServices/accounts@2024-10-01' existing = {
  name: accountName
}

resource grader 'Microsoft.CognitiveServices/accounts/deployments@2024-10-01' = {
  parent: account
  name: deploymentName
  sku: {
    name: 'GlobalStandard'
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

resource pipelineCallsTheGrader 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(account.id, pipelinePrincipalId, cognitiveServicesOpenAIUser)
  scope: account
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', cognitiveServicesOpenAIUser)
    principalId: pipelinePrincipalId
    principalType: 'ServicePrincipal'
  }
}

output deployment string = grader.name
output model string = '${modelName} ${modelVersion}'

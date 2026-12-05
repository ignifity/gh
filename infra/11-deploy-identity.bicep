// Step 12: the deploy identity for GitHub Actions. One user assigned identity, gatehouse-deploy,
// with Contributor on this resource group only, trusted by GitHub through workload identity
// federation: GitHub's OIDC token for pushes to main is exchanged for this identity, so no
// secret exists anywhere. The runtime identity gatehouseid keeps its narrow data plane roles;
// deploying and running stay separate principals on purpose.
// Deploy:  az deployment group create -g gatehousedev -f infra/11-deploy-identity.bicep
// Verify:  az identity federated-credential list -g gatehousedev --identity-name gatehouse-deploy -o table
//          az role assignment list -g gatehousedev --assignee $(az identity show -g gatehousedev -n gatehouse-deploy --query principalId -o tsv) --query "[].roleDefinitionName" -o tsv
// Note: Contributor cannot create role assignments, so the pipeline deploys only files without
// them (10-hub.bicep and code); files with role assignments stay operator run.

param identityName string = 'gatehouse-deploy'
param gitHubOrganization string = 'cloudagile-inc'
param gitHubRepository string = 'gatehouse'
// GitHub embeds these immutable ids in the OIDC subject (proven by the first run on 3 Nov,
// AADSTS700213), so a renamed or recreated repository cannot reuse the trust.
// Verify: gh api repos/cloudagile-inc/gatehouse --jq '.owner.id, .id'
param gitHubOrganizationId string = '351024274'
param gitHubRepositoryId string = '1441696088'
param location string = resourceGroup().location

// Built-in role: Contributor. Verify: az role definition list --name Contributor --query "[].name" -o tsv
var contributor = 'b24988ac-6180-42a0-ab88-20f7382dd24c'

resource identity 'Microsoft.ManagedIdentity/userAssignedIdentities@2023-01-31' = {
  name: identityName
  location: location
}

// Trust pushes to main of the one repository, nothing else. The subject string is exact:
// a pull request or another branch presents a different subject and is refused.
resource mainBranchTrust 'Microsoft.ManagedIdentity/userAssignedIdentities/federatedIdentityCredentials@2023-01-31' = {
  parent: identity
  name: 'github-main'
  properties: {
    issuer: 'https://token.actions.githubusercontent.com'
    subject: 'repo:${gitHubOrganization}@${gitHubOrganizationId}/${gitHubRepository}@${gitHubRepositoryId}:ref:refs/heads/main'
    audiences: [ 'api://AzureADTokenExchange' ]
  }
}

resource deployerRole 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(resourceGroup().id, identity.id, contributor)
  scope: resourceGroup()
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', contributor)
    principalId: identity.properties.principalId
    principalType: 'ServicePrincipal'
  }
}

output clientId string = identity.properties.clientId
output tenantId string = tenant().tenantId
output subscriptionId string = subscription().subscriptionId

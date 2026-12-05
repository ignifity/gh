// Step 4: Key Vault. RBAC only, no access policies. Holds one secret in version 1: the service hook header value.
// Deploy:  az deployment group create -g gatehousedev -f infra/04-keyvault.bicep -p deployerPrincipalId=$(az ad signed-in-user show --query id -o tsv)
// Verify:  az keyvault show -g gatehousedev -n gatehousekv --query "{rbac:properties.enableRbacAuthorization, softDelete:properties.enableSoftDelete, purgeProtection:properties.enablePurgeProtection}"
// Key Vault names are global. If gatehousekv is taken, pass -p keyVaultName=gatehousekv<suffix> and log it.

param keyVaultName string = 'gatehousekv'
param identityName string = 'gatehouseid'
param location string = resourceGroup().location

@description('Your own object id, so you can write the secret from the laptop in the foundation stage. Leave empty in the pipeline.')
param deployerPrincipalId string = ''

// Built-in roles. Verify: az role definition list --name "Key Vault Secrets User" --query "[].name" -o tsv (same for Officer)
var keyVaultSecretsUser = '4633458b-17de-408a-b874-0445c86b69e6'
var keyVaultSecretsOfficer = 'b86a8fe4-44ce-4948-aee5-eccb2c155cd7'

resource identity 'Microsoft.ManagedIdentity/userAssignedIdentities@2023-01-31' existing = {
  name: identityName
}

resource vault 'Microsoft.KeyVault/vaults@2023-07-01' = {
  name: keyVaultName
  location: location
  properties: {
    tenantId: subscription().tenantId
    sku: {
      family: 'A'
      name: 'standard'
    }
    enableRbacAuthorization: true
    enableSoftDelete: true
    softDeleteRetentionInDays: 7
    // Purge protection stays off in dev so the teardown script can purge and the name can be reused.
    // Turn it on for a client install.
    publicNetworkAccess: 'Enabled'
  }
}

resource secretsUser 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(vault.id, identity.id, keyVaultSecretsUser)
  scope: vault
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', keyVaultSecretsUser)
    principalId: identity.properties.principalId
    principalType: 'ServicePrincipal'
  }
}

resource secretsOfficer 'Microsoft.Authorization/roleAssignments@2022-04-01' = if (!empty(deployerPrincipalId)) {
  name: guid(vault.id, deployerPrincipalId, keyVaultSecretsOfficer)
  scope: vault
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', keyVaultSecretsOfficer)
    principalId: deployerPrincipalId
    principalType: 'User'
  }
}

output vaultUri string = vault.properties.vaultUri

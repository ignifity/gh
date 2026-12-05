// Step 1: the resource group. Subscription scope.
// Deploy:  az deployment sub create --location canadacentral --template-file infra/01-resourcegroup.bicep
// Verify:  az group show --name gatehousedev --query "{name:name, location:location, state:properties.provisioningState}"

targetScope = 'subscription'

@description('Resource group for everything in Gatehouse dev.')
param resourceGroupName string = 'gatehousedev'

@description('All Gatehouse resources live in Canada Central.')
param location string = 'canadacentral'

resource rg 'Microsoft.Resources/resourceGroups@2022-09-01' = {
  name: resourceGroupName
  location: location
  tags: {
    product: 'gatehouse'
    environment: 'dev'
    owner: 'cloudagile'
  }
}

output resourceGroupId string = rg.id

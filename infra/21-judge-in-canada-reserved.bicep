// Step 22 of infra/deploy.md: a judge that processes in Canada, on reserved capacity, for one
// test (essential outcome 3A, residency). Operator run. It makes one model deployment on an
// account that is there already, and nothing else.
//
// The judge the hub serves with may process a prompt in any Azure region. The one model a new
// customer can deploy by the token in a Canadian region, gpt-4o, was graded on 14 November 2026
// and failed its rule. Microsoft offers newer models in both Canadian regions as Regional
// Provisioned, which processes a prompt in the region of the deployment like Standard does
// (Microsoft Learn, Deployment types for Microsoft Foundry Models, read 11 November 2026, and
// Region availability for Foundry Models sold by Azure, read 15 November 2026). This file
// deploys one of them, gpt-5.2 of 2025-12-11, so that it can be graded by the same rule.
//
// Reserved capacity is paid by the hour from the moment the deployment is made until it is
// deleted, whether a prompt is sent or not (Microsoft Learn, Operate provisioned deployments in
// production, read 15 November 2026). So this deployment is made for a test and deleted the
// same day. The step says when.
//
// The capacity is in units of reserved capacity (PTU). gpt-5.2 takes 50 at least as Regional
// Provisioned, in steps of 50, and one unit carries 3,400 tokens of input a minute, with a
// token of output counted as 8 (Microsoft Learn, Determine PTU sizing for a workload, read
// 15 November 2026).
//
// The account is gatehouseaieast, in Canada East, which step 17 made. gatehouseai, in Canada
// Central, can be named in its place when Canada East has no quota or no capacity: the hub
// holds its role on both. The version of the model does not move by itself.
//
// Deploy, from the folder holding this file (Cloud Shell, bash):
//   az deployment group what-if -g gatehousedev -f 21-judge-in-canada-reserved.bicep
//   az deployment group create -g gatehousedev -f 21-judge-in-canada-reserved.bicep --query properties.provisioningState -o tsv
// Delete, when the test is read:
//   az cognitiveservices account deployment delete -g gatehousedev -n gatehouseaieast --deployment-name gatehouse-judge-canada-reserved

param accountName string = 'gatehouseaieast'
param deploymentName string = 'gatehouse-judge-canada-reserved'
param modelName string = 'gpt-5.2'
param modelVersion string = '2025-12-11'

// Units of reserved capacity. Not thousands of tokens a minute, as for a Standard deployment.
@minValue(50)
param capacity int = 50

resource account 'Microsoft.CognitiveServices/accounts@2024-10-01' existing = {
  name: accountName
}

// ProvisionedManaged is Regional Provisioned. Not GlobalProvisionedManaged and not
// DataZoneProvisionedManaged: the type is what keeps processing in the region. The daily data
// check reads it back (ops/run_data_check.py, check_deployments).
resource judge 'Microsoft.CognitiveServices/accounts/deployments@2024-10-01' = {
  parent: account
  name: deploymentName
  sku: {
    name: 'ProvisionedManaged'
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

output endpoint string = account.properties.endpoint
output deployment string = judge.name
output processesIn string = account.location
output units int = judge.sku.capacity

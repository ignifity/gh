// Step 3: Log Analytics and Application Insights.
// Deploy:  az deployment group create -g gatehousedev -f infra/03-monitoring.bicep
// Verify:  az monitor log-analytics workspace show -g gatehousedev -n gatehouselogs --query "{sku:sku.name, retention:retentionInDays, dailyCapGb:workspaceCapping.dailyQuotaGb}"
//          az monitor log-analytics workspace table show -g gatehousedev --workspace-name gatehouselogs --name AppTraces --query "{days:retentionInDays, total:totalRetentionInDays}"
//          az monitor app-insights component show -g gatehousedev -a gatehouseinsights --query "{workspace:workspaceResourceId, localAuthDisabled:disableLocalAuth}"

param workspaceName string = 'gatehouselogs'
param appInsightsName string = 'gatehouseinsights'
param identityName string = 'gatehouseid'
param location string = resourceGroup().location

@description('Daily ingestion cap in GB. One GB a day keeps the workspace inside the budget.')
param dailyQuotaGb int = 1

// How long each store keeps what it holds is a rule of the organization, kept in one file:
// rules/data-rules.json, retentionDays (essential outcome 3A; docs/data-control-design.md).
// This template reads that part of the file, and no other part, so one edit by pull request
// changes the rule and what is deployed. The data check of the pipeline reads the live value
// back against the same file. 0 days means: kept until a person deletes it.
var retention = loadJsonContent('../rules/data-rules.json', '$.retentionDays')

// The rule of the logs is for every line of a log (docs/data-control-design.md, decision 13).
// This file sets it in two places: the default of the workspace, which several hundred tables
// follow, and the one setting that makes 30 days exact.
//
// It does not set the tables of Application Insights, which keep a line 90 days whatever the
// default says. A deployment sets a table as a whole, and the what-if of 12 November 2026
// showed the schema of each of those tables as something to remove. Microsoft Learn gives a
// command for a change of the days alone ("Manage data retention in a Log Analytics
// workspace", read 12 November 2026). So the operator sets those tables with the block that
// scripts/log_retention_commands.py prints from the same rule, and the data check of the
// pipeline reads every table back.
var logDays = retention.logs

// Built-in role: Monitoring Metrics Publisher, needed because local auth is off on App Insights.
// Verify: az role definition list --name "Monitoring Metrics Publisher" --query "[].name" -o tsv
var monitoringMetricsPublisher = '3913510d-42f4-4e42-8a64-420c390055eb'

resource identity 'Microsoft.ManagedIdentity/userAssignedIdentities@2023-01-31' existing = {
  name: identityName
}

resource workspace 'Microsoft.OperationalInsights/workspaces@2022-10-01' = {
  name: workspaceName
  location: location
  properties: {
    sku: {
      name: 'PerGB2018'
    }
    retentionInDays: logDays // 30 to 730 days on this plan; the rules refuse another number
    workspaceCapping: {
      dailyQuotaGb: dailyQuotaGb
    }
    features: {
      disableLocalAuth: false // the Container Apps environment reads the shared key at deploy time (step 8)
      // A workspace set to 30 days may keep a line 31 days. With this setting it keeps exactly
      // 30, and what is removed cannot be brought back. It has a meaning for 30 days only
      // (the same page of Microsoft Learn).
      immediatePurgeDataOn30Days: logDays == 30
    }
  }
}

resource appInsights 'Microsoft.Insights/components@2020-02-02' = {
  name: appInsightsName
  location: location
  kind: 'web'
  properties: {
    Application_Type: 'web'
    WorkspaceResourceId: workspace.id
    IngestionMode: 'LogAnalytics'
    DisableLocalAuth: true // telemetry is sent with the managed identity, not the instrumentation key
    // Not a rule of Gatehouse and not what decides. This component keeps its data in the
    // workspace, and Microsoft Learn gives the workspace as the place where its retention is
    // set ("Create and configure Application Insights resources", read 12 November 2026): its
    // tables there. The number stays as it was deployed, so a deploy changes nothing here.
    RetentionInDays: 30
  }
}

resource metricsPublisher 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(appInsights.id, identity.id, monitoringMetricsPublisher)
  scope: appInsights
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', monitoringMetricsPublisher)
    principalId: identity.properties.principalId
    principalType: 'ServicePrincipal'
  }
}

output workspaceId string = workspace.id
output workspaceCustomerId string = workspace.properties.customerId
output appInsightsConnectionString string = appInsights.properties.ConnectionString

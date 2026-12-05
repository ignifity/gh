# Foundation deploy, step by step

Eight files, each deployable alone, in this order. Run from the repo root, signed in as the Hotmail account. Every step ends with a verify command; do not move on until it prints what the comment says.

First deployed in full on 1 November 2026 (fourteen resources, about forty minutes including three fixes). What that run taught, so the next person does not relearn it:

1. The shell blocks are bash. On Windows run them in Git Bash, or use the PowerShell equivalents in section 0a. The `az` commands are the same in both.
2. `az login` on an account with several directories needs `--tenant` for the one that holds the subscription (the "qussai khader" directory), or it fails with an MFA error against every other directory.
3. Step 5: App Configuration with local auth off only accepts seed values through Azure Resource Manager when the store is in pass-through data plane mode and the deployer holds App Configuration Data Owner first. Both are in the file now.
4. Step 6: Canada Central refused new Cosmos DB accounts for capacity on 1 November. The file defaults to Canada East. A failed create leaves a dead account that must be deleted before a retry; a healthy account is never deleted to retry, redeploy over it.
5. Step 7: a session enabled queue needs a SessionId on every delivery. `worker-sub` maps it from `data.workItemId`, so every event must carry that field as a number.
6. Service Bus Explorer in the portal asks to re-enable local auth. Do not. Click "Switch to Microsoft Entra authentication" instead.

## 0a. PowerShell equivalents

```powershell
az login --tenant <tenant id of the directory that holds the subscription>
az account set --subscription "CloudAgile Gatehouse"
az bicep install
foreach ($f in 1..8) { az bicep build --file (Get-Item "infra/0$f-*.bicep").FullName }

$roles = "Cognitive Services OpenAI User","Monitoring Metrics Publisher","Key Vault Secrets User","Key Vault Secrets Officer","App Configuration Data Reader","App Configuration Data Owner","Azure Service Bus Data Sender","Azure Service Bus Data Receiver","Azure Service Bus Data Owner","EventGrid Data Sender","Storage Blob Data Contributor","AcrPull"
foreach ($r in $roles) { "{0,-36} {1}" -f $r, (az role definition list --name $r --query "[0].name" -o tsv) }

$ME = az ad signed-in-user show --query id -o tsv
```

The `az deployment` and verify commands in steps 1 to 8 run unchanged in PowerShell; `$ME` and `$TOPIC` work as variables in both shells. The proof in step 7 is the one block that differs; its PowerShell version is given there.

Identity rule used here: step 2 creates the service identity (box 1). Each later step assigns that identity the role it needs on the resource it creates, so every step stays deployable alone and every role is scoped to one resource. Steps 4, 5 and 12 take `deployerPrincipalId` and give you, the person who deploys, what you need to set the secret, to set the settings and to administer the database. Since 11 November 2026 no other step gives a person a role: a person who wants to look at data gives themselves a reading role by hand (section 16), and `rules/data-rules.json` names it.

## 0. Once, before step 2

```bash
az login
az account set --subscription "CloudAgile Gatehouse"
az bicep upgrade
az bicep build --file infra/01-resourcegroup.bicep   # repeat for 02 to 08; warnings about API versions mean: use the version the warning suggests

# The role ids in the files were written from memory. Print the real ones and compare before deploying.
for r in "Cognitive Services OpenAI User" "Monitoring Metrics Publisher" "Key Vault Secrets User" "Key Vault Secrets Officer" \
         "App Configuration Data Reader" "App Configuration Data Owner" "Azure Service Bus Data Sender" \
         "Azure Service Bus Data Receiver" "Azure Service Bus Data Owner" "EventGrid Data Sender" \
         "Storage Blob Data Contributor" "AcrPull"; do
  printf '%-40s %s\n' "$r" "$(az role definition list --name "$r" --query '[0].name' -o tsv)"
done

export ME=$(az ad signed-in-user show --query id -o tsv)
```

## 1. Resource group

```bash
az deployment sub create --location canadacentral --template-file infra/01-resourcegroup.bicep
az group show --name gatehousedev --query "{name:name, location:location, state:properties.provisioningState}"
```

## 2. Identity

```bash
az deployment group create -g gatehousedev -f infra/02-identity.bicep
az identity show -g gatehousedev -n gatehouseid --query "{principalId:principalId, clientId:clientId}"
az role assignment list --assignee $(az identity show -g gatehousedev -n gatehouseid --query principalId -o tsv) --all -o table
```

Roles take minutes to hours to become active. A 401 or 403 right after this step means wait, not debug.

## 3. Monitoring

```bash
az deployment group create -g gatehousedev -f infra/03-monitoring.bicep
az monitor log-analytics workspace show -g gatehousedev -n gatehouselogs --query "{sku:sku.name, retention:retentionInDays, dailyCapGb:workspaceCapping.dailyQuotaGb}"
az monitor app-insights component show -g gatehousedev -a gatehouseinsights --query "{workspace:workspaceResourceId, localAuthDisabled:disableLocalAuth}"
```

## 4. Key Vault

```bash
az deployment group create -g gatehousedev -f infra/04-keyvault.bicep -p deployerPrincipalId=$ME
az keyvault show -g gatehousedev -n gatehousekv --query "{rbac:properties.enableRbacAuthorization, softDelete:properties.enableSoftDelete}"
```

If the name is taken, add a suffix with `-p keyVaultName=gatehousekvXX` and log it in decisions.md. The one secret (the service hook header value) is written in slice 1 by the pipeline, not now.

## 5. App Configuration

```bash
az deployment group create -g gatehousedev -f infra/05-appconfig.bicep -p deployerPrincipalId=$ME
az appconfig show -g gatehousedev -n gatehouseappcfg --query "{sku:sku.name, localAuthDisabled:disableLocalAuth}"
az appconfig kv list -n gatehouseappcfg --auth-mode login -o table
```

## 6. Cosmos

```bash
az deployment group create -g gatehousedev -f infra/06-cosmos.bicep
az cosmosdb show -g gatehousedev -n gatehousecosmos --query "{localAuthDisabled:disableLocalAuth, capabilities:capabilities[].name}"
az cosmosdb sql container list -g gatehousedev -a gatehousecosmos -d gatehouse --query "[].{name:name, pk:resource.partitionKey.paths}" -o table
az cosmosdb sql role assignment list -g gatehousedev -a gatehousecosmos -o table
```

### 6a. The timeline append only by permission (once, on an account deployed before 9 Nov 2026; findings F11)

Before 9 Nov gatehouseid held Cosmos DB Built-in Data Contributor on the whole account, so it could replace or delete timeline entries. The file now gives it a metadata reader on the account, Data Contributor on runs and on deliveries, and a create only role on traceability. Incremental deployment never deletes the old account wide assignment, so add first, delete second, then prove with a real card:

```bash
az deployment group create -g gatehousedev -f infra/06-cosmos.bicep
ID=$(az identity show -g gatehousedev -n gatehouseid --query principalId -o tsv)
az cosmosdb sql role assignment list -g gatehousedev -a gatehousecosmos \
  --query "[?principalId=='$ID'].{name:name, role:roleDefinitionId, scope:scope}" -o table   # five rows: the old one and four new
OLD=$(az cosmosdb sql role assignment list -g gatehousedev -a gatehousecosmos \
  --query "[?principalId=='$ID' && !contains(scope, '/dbs/') && ends_with(roleDefinitionId, '00000000-0000-0000-0000-000000000002')].name" -o tsv)
echo "$OLD"   # exactly one id; stop if empty or more than one
az cosmosdb sql role assignment delete -g gatehousedev -a gatehousecosmos --role-assignment-id "$OLD" --yes
```

Proof: move any card one state; within a minute its timeline entry appears in Data Explorer (traceability, create), the Intake records the delivery (deliveries, upsert) and a run record changes state (runs, replace), with no 403 in the hub's or the Function's logs. Rollback if anything answers 403: `az cosmosdb sql role assignment create -g gatehousedev -a gatehousecosmos --role-definition-id 00000000-0000-0000-0000-000000000002 --principal-id "$ID" --scope "/"`.

## 7. Messaging

```bash
az deployment group create -g gatehousedev -f infra/07-messaging.bicep
az servicebus queue list -g gatehousedev --namespace-name gatehousesb --query "[].{name:name, sessions:requiresSession, lock:lockDuration, maxDelivery:maxDeliveryCount}" -o table
az eventgrid topic show -g gatehousedev -n gatehouseeg --query "{schema:inputSchema, localAuthDisabled:disableLocalAuth, identity:identity.type}"
TOPIC=$(az eventgrid topic show -g gatehousedev -n gatehouseeg --query id -o tsv)
az eventgrid event-subscription list --source-resource-id $TOPIC --query "[].{name:name, types:filter.includedEventTypes, state:provisioningState}" -o table
az storage container list --account-name gatehousest --auth-mode login --query "[].name" -o table
```

If an event subscription fails with a permission error on the queue or the blob container, the topic's role assignments have not propagated yet. Wait ten minutes and rerun the same command; the deployment is idempotent.

Run this step again when the list of event types of `worker-sub` changes in the file. The hub acts only on the types that list names: a type the code publishes and the list does not is answered 202 at its door and never taken. On 11 November 2026 the list gained `RecordsDeletionRequested`, the request to delete the run records of one system (`docs/data-control-design.md`, section 7). On 12 November it gained `ResultsProvided`, the results a system sends through the results door (`docs/evidence-and-measures-design.md`, section 4.10). One deploy of the file brings both. Look before you change, then read back:

```bash
az deployment group what-if -g gatehousedev -f infra/07-messaging.bicep
az deployment group create -g gatehousedev -f infra/07-messaging.bicep --query properties.provisioningState -o tsv
TOPIC=$(az eventgrid topic show -g gatehousedev -n gatehouseeg --query id -o tsv)
az eventgrid event-subscription show --name worker-sub --source-resource-id $TOPIC --query "{types:filter.includedEventTypes, subject:filter.subjectBeginsWith}"
```

The what-if should name one change, the list of types of `worker-sub`. The last command should print seven types and `workitems/`: the five of the board, `RecordsDeletionRequested` and `ResultsProvided`. The proof that the queue still gets its session is the next request: a preview of a deletion that ends as Checked.

Proof the messaging works, before any code exists:

```bash
# publish one CloudEvent as yourself (you need EventGrid Data Sender on the topic for this; add it once with the next line)
az role assignment create --assignee $ME --role "EventGrid Data Sender" --scope $TOPIC
ENDPOINT=$(az eventgrid topic show -g gatehousedev -n gatehouseeg --query endpoint -o tsv)
TOKEN=$(az account get-access-token --resource https://eventgrid.azure.net --query accessToken -o tsv)
curl -s -X POST "$ENDPOINT" -H "Authorization: Bearer $TOKEN" -H "Content-Type: application/cloudevents+json" \
  -d '{"specversion":"1.0","type":"RequirementRequested","source":"/gatehouse/test","subject":"workitems/1/revisions/1","id":"test-0001","time":"2026-11-01T12:00:00Z","data":{"workItemId":1,"revision":1,"phase":1}}'
# then: both queues show one message, and only the audit queue shows a second one if you send a type outside the worker filter
az servicebus queue show -g gatehousedev --namespace-name gatehousesb -n gatehouse-work --query countDetails.activeMessageCount
az servicebus queue show -g gatehousedev --namespace-name gatehousesb -n gatehouse-audit --query countDetails.activeMessageCount
```

The same proof in PowerShell (done 1 November 2026: both counts 1, session id 1, zero dead letters):

```powershell
az role assignment create --assignee $ME --role "EventGrid Data Sender" --scope $TOPIC
$ENDPOINT = az eventgrid topic show -g gatehousedev -n gatehouseeg --query endpoint -o tsv
$TOKEN = az account get-access-token --resource https://eventgrid.azure.net --query accessToken -o tsv
$body = '{"specversion":"1.0","type":"RequirementRequested","source":"/gatehouse/test","subject":"workitems/1/revisions/1","id":"test-0001","time":"2026-11-01T19:00:00Z","data":{"workItemId":1,"revision":1,"phase":1}}'
Invoke-RestMethod -Method Post -Uri $ENDPOINT -Headers @{ Authorization = "Bearer $TOKEN"; "Content-Type" = "application/cloudevents+json" } -Body $body
Start-Sleep 20
az servicebus queue show -g gatehousedev --namespace-name gatehousesb -n gatehouse-work --query countDetails.activeMessageCount
az servicebus queue show -g gatehousedev --namespace-name gatehousesb -n gatehouse-audit --query countDetails.activeMessageCount
```

The same proof for the AISystem object (events `AssessmentRequested` and `ReassessmentRequired`, added to `worker-sub` on 2 November 2026; before that only the audit queue received them). Use a new event id and work item id so you can tell it from the first test:

```powershell
$body = '{"specversion":"1.0","type":"AssessmentRequested","source":"/gatehouse/test","subject":"workitems/2/revisions/1","id":"test-0002","time":"2026-11-02T20:00:00Z","data":{"workItemId":2,"revision":1,"phase":1}}'
Invoke-RestMethod -Method Post -Uri $ENDPOINT -Headers @{ Authorization = "Bearer $TOKEN"; "Content-Type" = "application/cloudevents+json" } -Body $body
Start-Sleep 20
az servicebus queue show -g gatehousedev --namespace-name gatehousesb -n gatehouse-work --query countDetails.activeMessageCount
az servicebus queue show -g gatehousedev --namespace-name gatehousesb -n gatehouse-audit --query countDetails.activeMessageCount
```

Expect each count to go up by one (to 2 if the first test message is still there), and the new message in `gatehouse-work` to show session id 2.

After the proof, take the role away again. The data check is red while you hold it, because the rules do not name it:

```bash
az role assignment delete --assignee $ME --role "EventGrid Data Sender" --scope $TOPIC
```

To see the message: portal, `gatehousesb`, Queues, `gatehouse-work`, Service Bus Explorer, "Switch to Microsoft Entra authentication", Peek from start. The body is the CloudEvent; the properties show Session Id 1.

## 8. Container Apps environment and ACR

```bash
az deployment group create -g gatehousedev -f infra/08-containerapps.bicep
az containerapp env show -g gatehousedev -n gatehouseenv --query "{state:properties.provisioningState, logs:properties.appLogsConfiguration.destination, domain:properties.defaultDomain}"
az acr show -g gatehousedev -n gatehouseacr --query "{sku:sku.name, adminUser:adminUserEnabled, loginServer:loginServer}"
```

## 9. Box 2: the sign in app, by CLI (Entra objects are not Bicep)

Creates `gatehouse-signin` with a federated credential that trusts the managed identity. No secret is created. Field names to check against "Configure an application to trust a managed identity" on Microsoft Learn before running.

```bash
APP=$(az ad app create --display-name gatehouse-signin --sign-in-audience AzureADMyOrg --query appId -o tsv)
MI_PRINCIPAL=$(az identity show -g gatehousedev -n gatehouseid --query principalId -o tsv)
TENANT=$(az account show --query tenantId -o tsv)
az ad app federated-credential create --id $APP --parameters "{
  \"name\": \"gatehouseid-trust\",
  \"issuer\": \"https://login.microsoftonline.com/$TENANT/v2.0\",
  \"subject\": \"$MI_PRINCIPAL\",
  \"audiences\": [\"api://AzureADTokenExchange\"]
}"
az ad app federated-credential list --id $APP -o table
```

Record the app id in `docs/architecture-identity.md`, not in code. The pipeline identity `gatehouse-deploy` and its service connection come with the first pipeline in the foundation stage.

## 10. The Intake Function app (week 2, deploys infra/09-intake.bicep)

**A deploy of the file sets the list of the app's settings as a whole.** A setting that is set by hand and that the file does not name is gone after the next deploy of the file: put it into the file first. On 12 November 2026 the live app had five settings the file did not give, the ones of the standards indexer (step 13, set by hand on 4 November). A deploy would have taken them away, and the indexer would have stopped. The owner read their values that day, which are names and addresses and no secret, and the file gives them since. A test holds the names of the file against the fifteen names the owner read from the live app, and the five values against the ones he read (`tests/process/test_intake_template.py`). Before a deploy of the file over the live app, read the names once more, hold them against the file, and read the what-if:

```bash
az functionapp config appsettings list -g gatehousedev -n gatehousefn --query "[].name" -o tsv
az deployment group what-if -g gatehousedev -f infra/09-intake.bicep
```

The log of the Intake arrives in Application Insights only when the app signs in to it, because Application Insights takes no key alone (step 3). The file names that setting since 12 November 2026. On the live app the owner set it by hand that day, with the first line below, and a new app gets it from the file. The line prints nothing, and the second line prints the names of the settings, fifteen:

```bash
az functionapp config appsettings set -g gatehousedev -n gatehousefn --settings "APPLICATIONINSIGHTS_AUTHENTICATION_STRING=Authorization=AAD;ClientId=$(az identity show -g gatehousedev -n gatehouseid --query clientId -o tsv)" -o none
az functionapp config appsettings list -g gatehousedev -n gatehousefn --query "[].name" -o tsv
```

The app starts again by itself. A few minutes after the next call to a door, the two tables have lines. Each query counts the lines of the last day:

```bash
WS=$(az monitor log-analytics workspace show -g gatehousedev -n gatehouselogs --query customerId -o tsv)
az monitor log-analytics query -w $WS --analytics-query "AppRequests | where TimeGenerated > ago(1d) | count" -o table
az monitor log-analytics query -w $WS --analytics-query "AppTraces | where TimeGenerated > ago(1d) | count" -o table
```

.NET 10 isolated is GA on Functions but not offered on Linux Consumption, so the plan is Flex Consumption. First check the region offers it (Canada Central and Canada East both did on 3 November 2026; the list changes, so check anyway):

```bash
az functionapp list-flexconsumption-locations --query "[].name" -o tsv | grep -i canada
```

If Canada Central is missing, deploy the app in Canada East like Cosmos and log it: `-p location=canadaeast`.

Deploy, then write the one inbound secret. The value never appears in chat, files or the repository; it exists in this shell and in Key Vault:

```powershell
az deployment group create -g gatehousedev -f infra/09-intake.bicep
az functionapp show -g gatehousedev -n gatehousefn --query "{state:state, runtime:properties.functionAppConfig.runtime, identity:identity.type}"

# Works on Windows PowerShell 5.1; Fill and ToHexString exist only in PowerShell 7 (learned 3 Nov).
$rng = [System.Security.Cryptography.RandomNumberGenerator]::Create()
$bytes = New-Object byte[] 32
$rng.GetBytes($bytes)
$HOOK = -join ($bytes | ForEach-Object { $_.ToString("x2") })
az keyvault secret set --vault-name gatehousekv --name servicehook-header --value $HOOK --query "attributes.enabled"
```

Build and publish the Function code from the repo root. config-zip works on Flex (proven 3 Nov). Do not use Compress-Archive or ZipFile::CreateFromDirectory on Windows PowerShell 5.1: both write backslash entry names, the Linux validator then finds no `.azurefunctions` directory at the root, and the deploy fails with InvalidPackageContentException. The loop below forces forward slashes:

```powershell
dotnet publish src/Gatehouse.Intake -c Release -o publish_intake

Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
$src = (Resolve-Path publish_intake).Path
$dest = Join-Path $PWD intake.zip
Remove-Item $dest -ErrorAction SilentlyContinue
$zip = [System.IO.Compression.ZipFile]::Open($dest, 'Create')
Get-ChildItem $src -Recurse -File -Force | ForEach-Object {
  $rel = $_.FullName.Substring($src.Length + 1).Replace('\', '/')
  [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $_.FullName, $rel) | Out-Null
}
$zip.Dispose()

az functionapp deployment source config-zip -g gatehousedev -n gatehousefn --src intake.zip
```

Create the two service hook subscriptions in Azure DevOps. The Web Hooks consumer takes custom headers as key:value, one per line; the header value is visible to anyone who can view the subscription, which is fine: it proves the caller is Azure DevOps and grants nothing. Two lessons from the first run (3 Nov): `az functionapp show` returns empty fields for a Flex app, so the hook URL is written literally (it is the 09 deployment output), and Azure DevOps refuses `changedFields` on workitem.created, so the created subscription gets its own body.

```powershell
$ORG = "https://dev.azure.com/cloudagile-inc"
$PROJECT = az rest --method get --uri "$ORG/_apis/projects/Gatehouse?api-version=7.1" --resource 499b84ac-1321-427f-aa17-267ca6975798 --query id -o tsv
$HOOKURL = "https://gatehousefn.azurewebsites.net/api/servicehook"

@{ publisherId = "tfs"; eventType = "workitem.updated"; resourceVersion = "1.0"
   consumerId = "webHooks"; consumerActionId = "httpRequest"
   publisherInputs = @{ projectId = $PROJECT; changedFields = "System.State" }
   consumerInputs = @{ url = $HOOKURL; httpHeaders = "X-Gatehouse-Hook:$HOOK"
                       resourceDetailsToSend = "all"; messagesToSend = "none"; detailedMessagesToSend = "none" }
} | ConvertTo-Json -Depth 5 | Set-Content hook-updated.json
az rest --method post --uri "$ORG/_apis/hooks/subscriptions?api-version=7.1" --resource 499b84ac-1321-427f-aa17-267ca6975798 --body '@hook-updated.json' --headers "Content-Type=application/json" --query "{id:id, event:eventType, status:status}"

@{ publisherId = "tfs"; eventType = "workitem.created"; resourceVersion = "1.0"
   consumerId = "webHooks"; consumerActionId = "httpRequest"
   publisherInputs = @{ projectId = $PROJECT }
   consumerInputs = @{ url = $HOOKURL; httpHeaders = "X-Gatehouse-Hook:$HOOK"
                       resourceDetailsToSend = "all"; messagesToSend = "none"; detailedMessagesToSend = "none" }
} | ConvertTo-Json -Depth 5 | Set-Content hook-created.json
az rest --method post --uri "$ORG/_apis/hooks/subscriptions?api-version=7.1" --resource 499b84ac-1321-427f-aa17-267ca6975798 --body '@hook-created.json' --headers "Content-Type=application/json" --query "{id:id, event:eventType, status:status}"
Remove-Item hook-updated.json, hook-created.json
Remove-Item Env:HOOK -ErrorAction SilentlyContinue; $HOOK = $null
```

Both answers show an id and status enabled. If `az rest` refuses the Azure DevOps resource, the fallback is the subscription dialog in the portal (Project settings, Service hooks, Web Hooks) with the same values typed in.

End to end proof, the first card to event: move AI System #2 (or any AISystem) from New to Drafting in Azure DevOps, then:

```bash
az servicebus queue show -g gatehousedev --namespace-name gatehousesb -n gatehouse-work --query "countDetails.activeMessageCount"
az servicebus queue show -g gatehousedev --namespace-name gatehousesb -n gatehouse-audit --query "countDetails.activeMessageCount"
```

Both counts go up by one, zero dead letters, and the service hook history (Project settings, Service hooks, the subscription, History) shows a 200 with body "Published: AssessmentRequested for work item ...". Moving the card again to the same state sends a new delivery id, so it publishes again; that is one run per revision, which is the design, and the hub drops twins by run id.

## 11. The hub Container App (week 2, deploys infra/10-hub.bicep)

The image is built inside ACR from the repository (no local Docker), then the app deploys from it. The tag is the commit, so the running image is traceable to the code:

```powershell
git pull
$TAG = git rev-parse --short HEAD
az acr build -r gatehouseacr -t gatehouse-hub:$TAG -f src/Gatehouse.Hub/Dockerfile .
az deployment group create -g gatehousedev -f infra/10-hub.bicep -p imageTag=$TAG
az containerapp show -g gatehousedev -n gatehouse-hub --query "{state:properties.provisioningState, image:properties.template.containers[0].image, minReplicas:properties.template.scale.minReplicas}"
```

Proof, the first run records. The messages waiting in `gatehouse-work` wake the app (scale from zero takes a minute or two) and each start event becomes one run record in Cosmos, state Preparing. Expect the work queue at 0, the audit queue unchanged (nothing consumes it until the projection lands), dead letters at 0, and one `Started` log line per message:

```powershell
az servicebus queue show -g gatehousedev --namespace-name gatehousesb -n gatehouse-work --query "{active:countDetails.activeMessageCount, dead:countDetails.deadLetterMessageCount}"
az containerapp logs show -g gatehousedev -n gatehouse-hub --tail 30
```

To see the documents: portal, `gatehousecosmos`, Data Explorer (switch to Entra authentication when it asks), database `gatehouse`, container `runs`, Items. The two hand posted test events of 1 and 2 November become records for work items 1 and 2; the real card is work item 3 with `requestedBy` filled.

A new assessment after this: move any AISystem card to Drafting and a `Started` line plus a new record appear within about a minute.

## 12. The deploy pipeline (week 2, deploys infra/11-deploy-identity.bicep once)

After this step, a merge to main deploys itself: `.github/workflows/deploy.yml` runs the tests, builds the hub image in ACR tagged with the commit, deploys `infra/10-hub.bicep`, and publishes the Intake Function code. Sign in is workload identity federation as `gatehouse-deploy`: GitHub's OIDC token for pushes to main is exchanged for the identity, no secret exists anywhere, and the identity holds Contributor on `gatehousedev` only. Contributor cannot create role assignments, so Bicep files that contain them (02, 04 to 09, 11) stay operator run; the pipeline deploys only 10-hub.bicep and code.

Once, as the operator (laptop or Cloud Shell):

```powershell
az deployment group create -g gatehousedev -f infra/11-deploy-identity.bicep --query "properties.outputs"
```

The outputs print clientId, tenantId and subscriptionId. Put them on the repository as Actions variables (Settings, Secrets and variables, Actions, Variables), names AZURE_CLIENT_ID, AZURE_TENANT_ID, AZURE_SUBSCRIPTION_ID. They are identifiers, not secrets, which is the point of federation. The deploy job skips while AZURE_CLIENT_ID is unset, so the workflow can merge first.

Proof: merge any change under src/ and watch Actions. The run must show test then deploy green, a new gatehouse-hub revision on the commit's image tag, and the Function still answering (the hook history keeps showing 200). First one proven on 3 Nov 2026.

## 13. The evidence store (deploys infra/14-evidence.bicep into its own resource group)

Audit evidence lives in the account `gatehouseevidence`, resource group `gatehouseevidence`, apart from the lab, so the teardown below never touches it. Write once (a time based retention policy, unlocked during the pilot), soft delete, a delete lock, access logs to Log Analytics, and only two roles: the hub adds files to the one container, the operator reads. Deploy it before merging the change that points the hub at it, from the repository root (Cloud Shell, bash; with only the file uploaded, use `-f 14-evidence.bicep`):

```bash
az storage account check-name -n gatehouseevidence --query nameAvailable
az group create -n gatehouseevidence -l canadacentral -o none
az deployment group create -g gatehouseevidence -f infra/14-evidence.bicep -p identityPrincipalId=$(az identity show -g gatehousedev -n gatehouseid --query principalId -o tsv) readerPrincipalId=$(az ad signed-in-user show --query id -o tsv) --query properties.provisioningState
```

Verify with the commands at the top of the file. After a lab rebuild, gatehouseid has a new principal id: run the deployment again so the new identity can write.

Reading a file: the card comment and the timeline carry its full URI; download with `az storage blob download --account-name gatehouseevidence -c evidence -n <name after /evidence/> -f <file> --auth-mode login`. Runs before 6 Nov 2026 kept their copies in `gatehousest`, container `evidence`.

## 14. Content Safety for Prompt Shields (deploys infra/15-contentsafety.bicep)

The guardrail at the input point: before any model call, the hub sends everything people wrote on the card to Prompt Shields. Microsoft lists Prompt Shields for the standalone API in Canada East, not Canada Central, so this one resource lives in Canada East. Entra only, gatehouseid as Cognitive Services User. Deploy it before merging the change that sets `CONTENT_SAFETY_ENDPOINT` on the hub, from the repository root (with only the file uploaded, use `-f 15-contentsafety.bicep`):

```bash
az deployment group create -g gatehousedev -f infra/15-contentsafety.bicep -p identityPrincipalId=$(az identity show -g gatehousedev -n gatehouseid --query principalId -o tsv) --query properties.provisioningState
```

Verify with the commands at the top of the file. Role assignments take a few minutes to apply; a run in that window fails its pass and retries.

## 15. A system that listens (deploys infra/16-listener.bicep, once for each system)

Another system follows what happens in Gatehouse through a subscription of its own on the event topic (`interfaces/README.md`, "Follow what happens"). The organization decides who listens, so the operator deploys this file, once for each system. It makes three things: a queue `gatehouse-listener-<name>`, a subscription `listener-<name>` that puts the events of the types the system asked for on that queue as CloudEvents 1.0, and one role for the identity of that system, to receive from that queue and from nothing else. The system gets no key and no role on the topic.

The first listener is the pipeline of this repository, which stands for another system as it does at the doors. Its identity is `gatehouse-deploy`:

```bash
az deployment group what-if -g gatehousedev -f infra/16-listener.bicep -p listenerName=pipeline listenerPrincipalId=$(az identity show -g gatehousedev -n gatehouse-deploy --query principalId -o tsv)
az deployment group create -g gatehousedev -f infra/16-listener.bicep -p listenerName=pipeline listenerPrincipalId=$(az identity show -g gatehousedev -n gatehouse-deploy --query principalId -o tsv) --query properties.provisioningState -o tsv
az servicebus queue show -g gatehousedev --namespace-name gatehousesb -n gatehouse-listener-pipeline --query "{timeToLive:defaultMessageTimeToLive, messages:messageCount}"
az eventgrid event-subscription show --name listener-pipeline --source-resource-id $(az eventgrid topic show -g gatehousedev -n gatehouseeg --query id -o tsv) --query "{types:filter.includedEventTypes, schema:eventDeliverySchema, state:provisioningState}"
```

The what-if should name three things to create and nothing to change. The file reads `rules/data-rules.json` for the days a queue keeps a message, like the messaging file, so it is deployed from a folder that holds both, or as the file the session compiles.

By default a listener is told when a person approved, when a person rejected, and of every other move of a card (`GateApproved`, `DraftRejected`, `StateChanged`). Another list goes in with `-p eventTypes='["GateApproved"]'`. An event names the work item, its revision, the two states and who made the move, and nothing of what the card holds.

`StateChanged` is every change of a state in the project, and most of them are closes of Finding work items: on 12 November the pipeline was told of 99 events, and 91 were such closes. Since that day an event says the type of its work item, and a listener can be given the cards of systems alone, with `-p workItemTypes='["AISystem"]'` beside the other parameters. The file then puts one filter on the subscription (`advancedFilters`, the key `data.workItemType`). A listener that is deployed again without the parameter hears what it heard. To read the filter back, add `filters:filter.advancedFilters` to the query of the last command above.

After the deploy the role is live and the rules of the organization do not name it yet, so the data check is red on it. The pull request that names it in `rules/data-rules.json` says why, and asks for a data check. Then a request in `ops/events.json` reads what waits on the queue (`.github/workflows/events.yml`).

To take a listener away: the subscription first, then the queue. The role goes with the queue.

```bash
az eventgrid event-subscription delete --name listener-pipeline --source-resource-id $(az eventgrid topic show -g gatehousedev -n gatehouseeg --query id -o tsv)
az servicebus queue delete -g gatehousedev --namespace-name gatehousesb -n gatehouse-listener-pipeline
```

## 16. The operator's reading roles (by hand, since 11 November 2026)

No template gives a person a role on the data of the prototype. A person who needs to look gives themselves a reading role, and the pull request that names it in `rules/data-rules.json` says why. Until the rules name it, the data check is red: that is how a role given by hand is seen.

```bash
# Cloud Shell, bash. Reading roles for the person who is signed in.
ME=$(az ad signed-in-user show --query id -o tsv)
SB=$(az servicebus namespace show -g gatehousedev -n gatehousesb --query id -o tsv)
ST=$(az storage account show -g gatehousedev -n gatehousest --query id -o tsv)
COSMOS=$(az cosmosdb show -g gatehousedev -n gatehousecosmos --query id -o tsv)
az role assignment create --assignee-object-id $ME --assignee-principal-type User --role "Azure Service Bus Data Receiver" --scope $SB   # peek at a dead letter
az role assignment create --assignee-object-id $ME --assignee-principal-type User --role "Storage Blob Data Reader" --scope $ST          # list and read blobs
az cosmosdb sql role assignment create -g gatehousedev -a gatehousecosmos --role-definition-id 00000000-0000-0000-0000-000000000001 --principal-id $ME --scope $COSMOS   # read records in Data Explorer
```

The fingerprint the rules name a person by:

```bash
az ad signed-in-user show --query id -o tsv | tr -d '\n' | tr 'A-Z' 'a-z' | sha256sum | cut -c1-12
```

## 17. A judge that processes in Canada (deploys infra/17-judge-in-canada.bicep)

The judge the hub serves with is a Global Standard deployment, so a prompt may be processed in any Azure region, and the rules of the organization accept that with a reason. This step makes a second judge that processes in Canada: an account in Canada East with a Standard deployment of gpt-4o of 2024-11-20. A Standard deployment processes a prompt in the region of the deployment, and Microsoft lists that model as Standard in Canada East (Microsoft Learn, read 13 November 2026). It is paid by the token, so it costs nothing while nobody calls it.

The step changes nothing the hub does. The hub knows the judge when App Configuration names it, and an evaluation batch can then name it. The hub serves a card with it only when one more key says so, and that key is set after the judge was graded.

From the repository root (with only the file uploaded, use `-f 17-judge-in-canada.bicep`):

```bash
ID=$(az identity show -g gatehousedev -n gatehouseid --query principalId -o tsv)
az deployment group what-if -g gatehousedev -f infra/17-judge-in-canada.bicep -p identityPrincipalId=$ID
az deployment group create -g gatehousedev -f infra/17-judge-in-canada.bicep -p identityPrincipalId=$ID --query properties.provisioningState -o tsv
az cognitiveservices account deployment list -g gatehousedev -n gatehouseaieast --query "[].{name:name, model:properties.model.name, version:properties.model.version, type:sku.name, capacity:sku.capacity}" -o table
```

The what-if should name three things to create and nothing to change. The last line should show one deployment, `gatehouse-judge-canada`, of type `Standard`. A refusal for quota names the quota: pass a smaller `-p capacity=...`.

Then name the judge to the hub: three keys, and a restart, because the hub reads its settings when it starts.

```bash
SUB=$(az account show --query id -o tsv)
CFG="https://management.azure.com/subscriptions/$SUB/resourceGroups/gatehousedev/providers/Microsoft.AppConfiguration/configurationStores/gatehouseappcfg/keyValues"
JUDGE="Gatehouse%3AAgents%3AAssessment%3AJudges%3Acanada-east-gpt-4o"
ENDPOINT=$(az cognitiveservices account show -g gatehousedev -n gatehouseaieast --query properties.endpoint -o tsv)
az rest --method put --uri "$CFG/$JUDGE%3AEndpoint?api-version=2024-06-01" --body "{\"properties\":{\"value\":\"$ENDPOINT\"}}" --query properties.value
az rest --method put --uri "$CFG/$JUDGE%3ADeployment?api-version=2024-06-01" --body '{"properties":{"value":"gatehouse-judge-canada"}}' --query properties.value
az rest --method put --uri "$CFG/$JUDGE%3AReasoning?api-version=2024-06-01" --body '{"properties":{"value":"false"}}' --query properties.value
az containerapp revision restart -g gatehousedev -n gatehouse-hub --revision $(az containerapp revision list -g gatehousedev -n gatehouse-hub --query "[?properties.active].name | [0]" -o tsv)
```

`Reasoning` is `false` because gpt-4o is not a reasoning model and refuses a reasoning effort. After the restart the first lines of the hub say which judges it knows: "Named for evaluation runs: canada-east-gpt-4o". A judge that is half named is left out and named there with the reason, and the hub still starts.

After the deploy the account and the role are live and the rules of the organization do not name them yet, so the data check is red on them. The pull request that names them in `rules/data-rules.json` says why, and asks for a data check.

Done on 14 November 2026 by Qussai. The data check of that day read the account in Canada East, its one deployment, `gatehouse-judge-canada` of gpt-4o 2024-11-20, as Standard, so a prompt is processed in the geography of the account, and that no key opens it. It was red on two lines for this step, the network of the account and the role of the hub on it, and the rules name both since.

To serve with the judge, after it was graded: one more key, `Gatehouse:Agents:Assessment:Judge`, with the name of the judge as its value, and a restart. A name that no usable judge has stops the start of the hub with the reason, because a hub must never serve with another judge than the one the operator named. To go back, delete the key and restart.

To take the judge away: the three keys first and a restart, then the deployment and the account.

## 18. An identity of its own for the door (deploys infra/18-intake-identity.bicep and infra/19-intake-reads-evidence.bicep, then infra/09-intake.bicep again)

The Intake is the door that faces the internet, and until this step it signs in as `gatehouseid`, the identity of the hub. So a fault in the door would hold every role of the hub. This step gives the door an identity of its own, `gatehouseintakeid`, with what its code uses and nothing else (`docs/data-control-design.md`, decision 17). It cannot write a run record, add to the timeline or take work from the queues.

The order is: give first, move second. Parts A and B change nothing that runs. Part C moves the app, and one line moves it back.

Done on 14 November 2026 by Qussai, in one sitting: part A and part B at 14:28 Ottawa, part C at 14:57. `docs/decisions.md` has what each what-if showed and what the pipeline read back.

The blocks say `infra/...` and so need a copy of the repository. A Cloud Shell that keeps no files between two sessions has none, and then every line of a block fails on the missing file and changes nothing. None of the three templates of this step reads another file, so each can be compiled on a machine that has the repository at the commit of main, with `az bicep build --file infra/18-intake-identity.bicep --outfile 18-intake-identity.json`, uploaded alone, and given to `-f` by its name. The log then names the commit and the SHA-256 of each file, and the operator prints the hash of what he uploaded before the first line. That is how it was done on 14 November.

**A. The identity and its roles.** From the repository root:

```bash
az deployment group what-if -g gatehousedev -f infra/18-intake-identity.bicep
az deployment group create -g gatehousedev -f infra/18-intake-identity.bicep --query properties.provisioningState -o tsv
DOOR=$(az identity show -g gatehousedev -n gatehouseintakeid --query principalId -o tsv)
az deployment group create -g gatehouseevidence -f infra/19-intake-reads-evidence.bicep -p intakePrincipalId=$DOOR --query properties.provisioningState -o tsv
az role assignment list --all --assignee $DOOR --query "[].roleDefinitionName" -o tsv | sort
az cosmosdb sql role assignment list -g gatehousedev -a gatehousecosmos --query "[?principalId=='$DOOR'].scope" -o tsv | sed 's#.*/gatehousecosmos##; s#^$#the account#'
```

The what-if should name one identity, six role assignments and three data roles of Cosmos to create, and nothing to change. Each deploy prints `Succeeded`. The line of the roles prints seven names: App Configuration Data Reader, Cognitive Services OpenAI User, EventGrid Data Sender, Key Vault Secrets User, Monitoring Metrics Publisher, Storage Blob Data Owner and Storage Blob Data Reader. The last line prints three places: `the account`, `/dbs/gatehouse/colls/deliveries` and `/dbs/gatehouse/colls/runs`. Until 14 November the line printed the account as an empty line, which read as a line that hangs.

**B. The role in the database of the standards.** The indexer reads and writes the standards as the identity of the app. The new identity gets a role of the database that is no administrator: it reads, adds and changes rows of two tables, reads and adds rows of two more, and deletes nothing. That is, table by table, what the statements of the indexer do, and a test holds the two together. The two tables of snapshots are read because PostgreSQL asks the right to read for an insert that leaves a row that is there (PostgreSQL 16 documentation, INSERT, read 13 November 2026). The access token is the password, as on 4 November 2026. It stays in the shell and is taken out again by the last line.

```bash
export PGPASSWORD=$(az account get-access-token --resource-type oss-rdbms --query accessToken -o tsv)
PG="host=gatehousepg.postgres.database.azure.com user=$(az ad signed-in-user show --query userPrincipalName -o tsv) sslmode=require"
psql "$PG dbname=postgres" -c "select * from pgaadauth_create_principal('gatehouseintakeid', false, false);"
psql "$PG dbname=standards" -c 'GRANT SELECT, INSERT, UPDATE ON documents, chunks TO "gatehouseintakeid";' -c 'GRANT SELECT, INSERT ON snapshots, snapshot_chunks TO "gatehouseintakeid";'
psql "$PG dbname=standards" -c "select table_name, string_agg(privilege_type, ', ' order by privilege_type) as may from information_schema.role_table_grants where grantee = 'gatehouseintakeid' group by table_name order by table_name;"
unset PGPASSWORD PG
```

The first `psql` answers `Created role for gatehouseintakeid`. If it says that the principal was not found, the identity is a minute old and the directory has not caught up: wait a minute and run the line again. The second answers `GRANT` twice. The third prints four rows: `chunks` and `documents` with `INSERT, SELECT, UPDATE`, `snapshot_chunks` and `snapshots` with `INSERT, SELECT`.

If a `GRANT` is refused, stop here and say so: the tables then belong to another role than yours, and the grant is that role's to give. Nothing that runs has changed.

**C. Move the app.** Ten minutes or more after part A: a new role can take up to ten minutes to take effect (Microsoft Learn, Troubleshoot Azure RBAC, read 13 November 2026). No card should be on its way through an assessment.

```bash
az functionapp config appsettings list -g gatehousedev -n gatehousefn --query "[].name" -o tsv | sort | tr '\n' ' '
az deployment group what-if -g gatehousedev -f infra/09-intake.bicep -p identityName=gatehouseintakeid | sed -E 's/[0-9a-fA-F]{8}(-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12}/(an id)/g'
az deployment group create -g gatehousedev -f infra/09-intake.bicep -p identityName=gatehouseintakeid --query properties.provisioningState -o tsv
az functionapp config appsettings list -g gatehousedev -n gatehousefn --query "[].name" -o tsv | sort | tr '\n' ' '
APP=$(az resource show -g gatehousedev -n gatehousefn --resource-type Microsoft.Web/sites --query id -o tsv)
az resource show --ids $APP --query "keys(identity.userAssignedIdentities)" -o tsv | sed 's#.*/##'
az rest --method get --uri "$APP/config/configreferences/appsettings?api-version=2022-03-01" --query "value[].{setting:name, secret:properties.secretName, status:properties.status}" -o table
```

Run the first two lines alone and read the what-if before the create. The `sed` takes every id out of what it prints, so the output can be pasted. On 14 November 2026 it named three resources to modify. On the app: the new identity added, and the identity for the storage of the code and for the Key Vault reference changed to it. That is the change. The rest is not one. The role assignment on the storage account is reported with another principal, and the address of the storage of the code as changed: both are set from a `reference`, which a what-if cannot work out, so it reports them as changed whatever they are (Microsoft Learn, ARM template deployment what-if operation, read 14 November 2026). The assignment is the one part A made: the two files form its name the same way. Two properties of the container and two of the app are reported as deleted or added: defaults of Azure. One hidden tag of the portal, the link of the app to Application Insights, is reported as deleted, and nothing that runs reads it.

The what-if does not show the four settings that follow the identity, `AzureWebJobsStorage__clientId`, `APPLICATIONINSIGHTS_AUTHENTICATION_STRING`, `AZURE_CLIENT_ID` and `INDEXER_PG_USER`: a read of an app gives no setting back, so there is nothing to compare. It does not show the old identity leaving the app either. So the reads after the create are the check. The two lists of names are the same fifteen. The line of the identities prints `gatehouseintakeid` and no other name. The last line prints the secret `servicehook-header` with the status `Resolved`, in two rows: the setting, and the same setting under the prefix `APPSETTING_`, with which App Service gives it to the app as an environment variable (Microsoft Learn, Environment variables and app settings in Azure App Service, read 14 November 2026). A change of the configuration restarts the app and fetches each referenced secret again, so that status is of the new identity (Microsoft Learn, Use Key Vault references as app settings, the same day). If the status is another one right after the create, wait a minute and run the last line again before anything else.

If the status stays another one, or a list of names is shorter, move the app back, with the line below, and say what the line printed. Since 13 November 2026 the door stops when it is handed a reference in place of its secret, so in that state it takes nothing.

```bash
az deployment group create -g gatehousedev -f infra/09-intake.bicep -p identityName=gatehouseid --query properties.provisioningState -o tsv
```

That line is the way back for as long as `gatehouseid` holds what the door used. Since 14 November 2026 the file names `gatehouseintakeid` by default, so a deploy of the file without a parameter keeps the door on its own identity. When the roles that only the door used are taken from `gatehouseid`, there is no way back by one line any more.

**After the move.** The identity, its roles and the app that signs in as it are live, and the rules of the organization do not name them yet. So the data check is red on them, and it says which identity the app signs in as: that is how the move is read back. The session then reads a card through the read door, asks the indexer for a dry run and asks for one evaluation run, and the pull request that names the identity in `rules/data-rules.json` says why and asks for a data check. On 14 November 2026 the check was red on the 13 lines the session had written down before it ran, the read, the dry run and the evaluation run came as expected, and the rules name the identity since.

What this step leaves as it is: `gatehouseid` keeps the roles that only the door used. They are taken away in a later step, after the door has run some days as itself (decision 17).

The three reads of part C ran against the live app on 14 November 2026 and print what this step says.

## 19. A sign in at the doors, beside the key (an application in Microsoft Entra ID by CLI, then infra/09-intake.bicep again, with ids that are in no file)

Every door but the service hook opens with a Function key. A key says that a caller holds a secret. It does not say who the caller is, and a key that leaks opens the door for whoever has it. This step asks a caller to sign in with Microsoft Entra ID beside the key: the built-in authentication of the Function app then holds a token against the tenant, one application and a list of callers, before any code of the door runs (`docs/data-control-design.md`, decision 19). The key stays. A call then needs both.

Everything this step needs was merged and off before it was done: the scripts of the pipeline sign in at a door that asks for it, the template writes the settings, the rules and the daily check name what the door asks, and the door writes who signed in. No id is in the repository. The operator makes the application, and gives its id and the id of the caller to the template at deploy time.

The order is: the application first, which changes nothing that runs. Then the sign in with nobody on the list, so that it is seen that the list is held: for those minutes the doors refuse everybody, the pipeline too. In those minutes a card is sent, which shows at once whether Azure DevOps still gets through. Then the pipeline on the list. One line is the way back at every point.

Done on 18 November 2026, from 15:08 to about 15:33 Ottawa, with the template compiled from main at 96e6521. Each line printed what this step says it prints, the card was taken, and neither the block of "the code of the door refuses" nor the way back was needed. The sign in is on, and the pipeline is the one caller. What he pasted and what the pipeline read back is in `docs/evidence/2026-11-18-a-sign-in-at-the-doors`. The step stays as it was written, for an operator who does it on another app, or again after the way back.

It is one sitting of about half an hour, most of it waiting for two pull requests of the session. Three things about the time:

* After the three daily checks of that day have run. The Actions page of the repository shows them. A check that runs while the doors refuse everybody is red for that reason.
* No batch should be running, and no card should be on its way through an assessment when part B starts.
* Parts B and C belong together. Do not stop between them: until part C the pipeline cannot call a door.

The blocks name the template as `gatehouse-09-intake.json`. The session compiles `infra/09-intake.bicep` at the commit of main and sends the file. `docs/decisions.md` names the commit and the SHA-256 of the file. The operator uploads it and prints its hash before the first line, as on 14 November (step 18). The template reads no other file.

```bash
sha256sum gatehouse-09-intake.json
```

**A. The application of the doors.** Entra objects are not Bicep. The application only names the doors: it is what a caller asks a token for. Nobody signs in as it, so it gets no secret. The block can be run twice: it makes the application only when there is none of that name.

```bash
APP_ID=$(az ad app list --display-name gatehouse-doors --query "[0].appId" -o tsv)
[ -z "$APP_ID" ] && APP_ID=$(az ad app create --display-name gatehouse-doors --sign-in-audience AzureADMyOrg --requested-access-token-version 2 --query appId -o tsv)
az ad sp show --id $APP_ID --query displayName -o tsv 2>/dev/null || az ad sp create --id $APP_ID --query displayName -o tsv
az ad app show --id $APP_ID --query "{audience:signInAudience, tokenVersion:api.requestedAccessTokenVersion, secrets:length(passwordCredentials), keys:length(keyCredentials)}" -o json
```

The third line prints `gatehouse-doors`. The fourth prints `AzureADMyOrg`, `2`, `0` and `0`. The version of the token matters: the template holds a token against the issuer of version 2 of the tenant, and an application that is made without that version gets tokens of version 1 (Microsoft Learn, az ad app create, `--requested-access-token-version`, read 15 November 2026).

Nothing that runs has changed. If the second line is refused, the account may not register applications in the tenant: stop and say so.

**B. The sign in on, with nobody on the list, and a card.** The doors refuse everybody until part C. This part shows two things that no test can: that the platform holds a caller against the list, and that a deploy that names no caller lets nobody in.

```bash
APP=$(az resource show -g gatehousedev -n gatehousefn --resource-type Microsoft.Web/sites --query id -o tsv)
LIST="identityProviders.azureActiveDirectory.validation.defaultAuthorizationPolicy.allowedPrincipals.identities"
az functionapp config appsettings list -g gatehousedev -n gatehousefn --query "[].name" -o tsv | sort | tr '\n' ' '; echo
az deployment group what-if -g gatehousedev -f gatehouse-09-intake.json -p doorsApplicationId=$APP_ID | sed -E 's/[0-9a-fA-F]{8}(-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12}/(an id)/g'
az deployment group create -g gatehousedev -f gatehouse-09-intake.json -p doorsApplicationId=$APP_ID --query properties.provisioningState -o tsv
az rest --method get --uri "$APP/config/authsettingsV2?api-version=2024-04-01" --query "properties.{on:platform.enabled, required:globalValidation.requireAuthentication, action:globalValidation.unauthenticatedClientAction, outside:globalValidation.excludedPaths, callers:length($LIST || \`[]\`), nobody:contains($LIST || \`[]\`, '00000000-0000-0000-0000-000000000000'), keepsTokens:login.tokenStore.enabled}" -o json
az functionapp config appsettings list -g gatehousedev -n gatehousefn --query "[].name" -o tsv | sort | tr '\n' ' '; echo
```

Run the first four lines alone and read the what-if before the create. The `sed` takes every id out of what it prints, so the output can be pasted. The what-if should name the settings of the authentication of the app, `authsettingsV2`, as what changes. Beside it, it reports what it reported on 14 November (step 18, part C): the role assignment on the storage account and the address of the storage of the code, which are set from a `reference` and are no change. If it shows nothing of the authentication, go on: the read after the create is the check.

The create prints `Succeeded`. The read prints `on` true, `required` true, `action` `Return401`, `outside` with the one path `/api/servicehook`, `callers` 1, `nobody` true and `keepsTokens` false. The one caller is an id that no identity has: an empty list would let every identity of the tenant in. The two lists of names of settings are the same fifteen.

Then send card 13 once more: move it to Drafting, as on 14 November. Azure DevOps sends no token. Its door is the one path the settings leave outside, and it holds every call to the secret value of one header, as before. The history of the service hook, in the settings of the project in Azure DevOps, shows within seconds whether the door took the call, and a run of the card follows within five minutes.

Then say in the chat what the read printed and whether the door took the card. The session merges one pull request, whose rule and requests a script writes so that no sentence is written by hand (`scripts/sign_in_requests.py`): the rules say that nobody may call, the daily check reads the live settings against that, and a read asks the door with the key and the token of the pipeline (`ops/read.json`, with `"expectNotOnTheList": true`). Expected: the check is green on the new sentence, and the read says three things. A call without a key is refused, 401. A call with the key and without a token is refused, 401. The same call with the token of the pipeline is refused, 403: the door took the token, and its caller is not on the list.

Two things can go another way here, and only the live app can show which:

* Azure DevOps is refused, and no run follows. Then the platform does not hold the path outside when it is set through a template. Microsoft Learn names a configuration file as the way to set one (Authentication and authorization in Azure App Service and Azure Functions, read 15 November 2026). Run the block of "the code of the door refuses" below, and send the card again.
* The pipeline cannot get the keys of the doors, or the check cannot read the Functions of the door. Then Azure Resource Manager is itself refused by the platform. Run the same block.

**C. The pipeline on the list.**

```bash
PIPELINE=$(az identity show -g gatehousedev -n gatehouse-deploy --query principalId -o tsv)
az deployment group create -g gatehousedev -f gatehouse-09-intake.json -p doorsApplicationId=$APP_ID doorsCallers="[\"$PIPELINE\"]" --query properties.provisioningState -o tsv
az rest --method get --uri "$APP/config/authsettingsV2?api-version=2024-04-01" --query "properties.{on:platform.enabled, required:globalValidation.requireAuthentication, callers:length($LIST || \`[]\`), nobody:contains($LIST || \`[]\`, '00000000-0000-0000-0000-000000000000')}" -o json
printf %s "$PIPELINE" | tr 'A-F' 'a-f' | sha256sum | cut -c1-12
```

The create prints `Succeeded`. The read prints `on` true, `required` true, `callers` 1 and `nobody` false. The last line prints twelve signs. They are no id: they stand for the object id of the pipeline and cannot be turned back into it. Paste them in the chat. They are what the daily check prints after the name `gatehouse-deploy`, what the rules will say, and what the door writes on the timeline for who signed in.

The session merges one pull request: the rules name the pipeline as the one caller, with those signs, and a read and a preview of the register go through the doors. Expected: the check is green on the new sentence. The read says that a call without a key is refused and that a call with the key and without a token is refused, and then reads the record of card 13. The preview says who asked for it: the note of the workflow, and beside it "signed in as principal" and the same twelve signs. The request of the preview names those signs (`ops/reassessment.json`, with `"expectSignedIn"`), so the job is red when the door wrote another identity or none.

If the preview is red on that line, the platform did not tell the code that its authentication is on, or gave the caller under a name the door does not read. The doors are then still held by the platform, and only the line of who signed in is missing. The session says what the log of the app says and corrects the door.

If the shell was closed in between, these lines bring the four names back:

```bash
APP_ID=$(az ad app list --display-name gatehouse-doors --query "[0].appId" -o tsv)
APP=$(az resource show -g gatehousedev -n gatehousefn --resource-type Microsoft.Web/sites --query id -o tsv)
LIST="identityProviders.azureActiveDirectory.validation.defaultAuthorizationPolicy.allowedPrincipals.identities"
PIPELINE=$(az identity show -g gatehousedev -n gatehouse-deploy --query principalId -o tsv)
```

**The code of the door refuses, in place of the platform.** Only for the two cases of part B. The platform then lets a call without a token through to the code, and the code of the door refuses it with 401. The settings still tell the platform to hold every token against the list. Whether it does so in this setting is not said on Microsoft Learn, so it is shown the same way, with nobody on the list first:

```bash
az deployment group create -g gatehousedev -f gatehouse-09-intake.json -p doorsApplicationId=$APP_ID doorsRefusedByThePlatform=false --query properties.provisioningState -o tsv
```

Say so in the chat. The session reads as after part B, and expects the same three answers. The 401 to a call with the key and without a token then comes from the code of the door, which no run has shown before. If the token of the pipeline is answered with anything but 403, the list is not held in this setting: take the way back, and the doors stay with their keys. When the read is as expected, put the pipeline on the list:

```bash
az deployment group create -g gatehousedev -f gatehouse-09-intake.json -p doorsApplicationId=$APP_ID doorsCallers="[\"$PIPELINE\"]" doorsRefusedByThePlatform=false --query properties.provisioningState -o tsv
```

**The way back.** A deploy of the template without the ids turns the sign in off, and the door is what it was before this step:

```bash
az deployment group create -g gatehousedev -f gatehouse-09-intake.json --query properties.provisioningState -o tsv
```

The rules then say again that the door asks for no sign in, by a pull request of the session, or the daily check is red on that line. The application can stay: nothing uses it while the sign in is off. To take it away: `az ad app delete --id $APP_ID`.

**What only the live app can show, and this step shows.** That Azure Resource Manager still lists the keys and the Functions of the door for the pipeline (part B). That the platform holds a caller against the list (part B). That the path of the service hook is outside when it is set through a template (the card of part B). That the plan of the Intake gets the variable in which the platform says that its authentication is on, and gives the caller under a name the door reads (part C, the line of the preview). That a deploy of the code of the door still goes through: the first pull request after this step that deploys shows it. On 18 November each of the others was shown, and no deploy has run since. And how long a token lasts: the scripts ask for one at the first call of a run, and a run that waits longer than a token lasts is asked for in one run and read in another.

**What this step leaves as it is.** The door of the service hook holds its secret header and no sign in. One identity for one system, which may send results only for its own card, is not built: every caller on the list may use every door it has the key of. A person who calls a door by hand is not on the list, and is refused until the operator puts that person on it.

## 20. A red daily check tells a person (a variable and a secret of the repository; nothing in Azure)

Three checks start by themselves once a day. Until this step a red one is a line in the list of runs, and nobody is told. With it, a red daily check opens an issue of the repository, assigned to one person, whom GitHub then tells by the ways that person chose in the account, and the first green run after it closes the issue (`docs/data-control-design.md`, decision 20). The issue names the check, the day, what a red run means and the address of the run. It holds no line of a log.

Everything is merged and off. Turning it on is a variable and a secret of the repository, and the owner's:

1. In the repository on GitHub: Settings, then Secrets and variables, then Actions, then the tab Variables, then New repository variable. Name `TELL_A_PERSON`, value `on`.
2. On the same page, the tab Secrets, then New repository secret. Name `TELL_A_PERSON_WHO`. In the box Secret: the name of the GitHub account that is to be told, the name alone, with no @ before it. Then Add secret. The name is in no file. Without the secret the issue is assigned to nobody, and GitHub tells who watches the repository.
3. In Settings, then General, then Features: Issues must be ticked.

Why the name is a secret, when it is no key. GitHub hides the value of a secret in the log of a run, and it does not hide the value of a variable. Its pages say so, read on 18 November 2026: "By default, variables render unmasked in your build outputs" (Variables), and "GitHub Actions automatically redacts the contents of all GitHub secrets that are printed to workflow logs" (Secrets). The log of a run lists what each step is given, so a name in a variable stands in the log of every run that could open an alert. Make it a secret of the repository, and not of the organization: "Organization-level secrets and variables are not accessible by private repositories for GitHub Free" (Using secrets in GitHub Actions). GitHub gives back the name of a secret and the day it was saved, and never its value (REST API endpoints for GitHub Actions Secrets).

With the GitHub CLI, the same:

```bash
gh variable set TELL_A_PERSON --body on -R cloudagile-inc/gatehouse
gh secret set TELL_A_PERSON_WHO -R cloudagile-inc/gatehouse
gh variable list -R cloudagile-inc/gatehouse | grep TELL_A_PERSON
gh secret list -R cloudagile-inc/gatehouse | grep TELL_A_PERSON
```

The second line asks for the value: paste the name of the account there. The third line prints `TELL_A_PERSON` with its value, and no other variable of the repository. The fourth prints the name of the secret, and not its value.

**When the name is still in a variable.** From 17 to 18 November 2026 this step put the name in a variable, `TELL_A_PERSON_WHO`. No workflow reads a variable of that name any more: the name reaches a step from the secret alone. So a variable that was left assigns nobody, and its value stands in no log of a new run. A repository that was set up the way of 17 November is cleaned up so: do point 2 above, and then delete the variable: the tab Variables, and delete `TELL_A_PERSON_WHO` there. With the GitHub CLI: `gh variable delete TELL_A_PERSON_WHO -R cloudagile-inc/gatehouse`. Leave `TELL_A_PERSON` as it is. Until point 2 is done, the issue of an alert is assigned to nobody, whatever the variable holds.

Then say so in the chat. The session rehearses the alert with two pull requests: the first opens an issue that says first that it is a rehearsal and that no check is red, and the second closes it. Say in the chat when the message of GitHub arrived, and on what: that is the proof that the alert reaches a person, and the session cannot see it. The session reads the two logs: the line of the name must show three stars, and the script must say that the issue was assigned to the person the repository names.

The logs of the runs before the secret keep the name for as long as GitHub keeps them: 90 days, unless the repository says another number. To take the log of one run away: Actions, then the workflow, then the run, then the menu at the top right, then Delete all logs. It asks for write access to the repository. That is yours to decide: the run stays in the list, its log is deleted, and GitHub's page names no way back.

To turn it off: delete the variable `TELL_A_PERSON`, or give it another value than `on`. Issues that are open stay open until somebody closes them.

What this step leaves as it is: a run that never started tells nobody. A schedule of GitHub starts hours late. And the issue itself shows whom it is assigned to, to whoever may read the issues of the repository: that is how GitHub tells the person.

## 21. A budget for the month, with three messages to a person (deploys infra/20-budget.bicep on the subscription)

The plan of 1 November asks for a budget alert at 50 dollars (`docs/plan.md`, section 9). Until this step no template set one. This step makes it: a budget for the month on the subscription, with three messages to one address. One comes when what was spent is more than 80 percent of the budget, one when it is more than the budget, and one when Azure reckons that the month will end above it.

A budget tells. It stops nothing: a resource goes on, and it is billed (Microsoft Learn, Tutorial: Create and manage budgets, read on 15 November 2026: "Resources aren't affected, and your consumption isn't stopped"). What stops the lab is the teardown below.

The amount is in the currency the subscription is billed in. The budget counts everything in the subscription. The address is given here and is in no file. You deploy as the owner of the subscription, as in step 1.

Look first whether a budget is already there: the closeout of week 0 says that an alert at 50 was set by hand (`docs/Week0_closeout.md`).

```bash
az account set --subscription "CloudAgile Gatehouse"
az rest --method get --url "/subscriptions/{subscriptionId}/providers/Microsoft.Consumption/budgets?api-version=2023-11-01" --query "value[].{name:name, amount:properties.amount, grain:properties.timeGrain, messages:length(keys(properties.notifications))}"
```

When the line prints a budget, the new one comes beside it, and you get the messages of both. When the new one is there, the old one can go, in the portal under Cost Management, Budgets. That is yours to decide.

Your Cloud Shell keeps no copy of the repository. Upload the compiled file `gatehouse-20-budget.json` that the session gave you, and hold its SHA-256 against the one the session named. From a clone of the repository, use `infra/20-budget.bicep` in its place.

```bash
az account set --subscription "CloudAgile Gatehouse"
sha256sum gatehouse-20-budget.json
START=$(date -u +%Y-%m-01T00:00:00Z)
az deployment sub what-if --location canadacentral --template-file gatehouse-20-budget.json -p startDate=$START contactEmail=<your address>
az deployment sub create --location canadacentral --template-file gatehouse-20-budget.json -p startDate=$START contactEmail=<your address> --query properties.provisioningState
az rest --method get --url "/subscriptions/{subscriptionId}/providers/Microsoft.Consumption/budgets/gatehouse-month?api-version=2023-11-01" --query "{amount:properties.amount, grain:properties.timeGrain, start:properties.timePeriod.startDate, messages:length(keys(properties.notifications))}"
```

The what-if names one thing to create, the budget `gatehouse-month`, and nothing to change. The create prints `Succeeded`. The last line prints the amount 50, the grain `Monthly`, the first day of this month and 3 messages. It prints no address and no id: `az rest` puts the id of the subscription in by itself (Microsoft Learn, az rest, read on 15 November 2026).

On 18 November the create printed `Failed`, with `DeploymentOutputEvaluationFailed` on the output `amount`, after the budget was made: Azure gives the amount back as 50.0, and the output was of type int. Since then the template gives back the amount that was asked. A budget made by the template before is right, and the last line is the proof of it (`docs/evidence/2026-11-18-a-budget-for-the-month`).

Then say in the chat what the last line printed. That is the proof that the budget is there, and the session cannot see it.

Another amount: add `amount=<number>` to the what-if and to the create. To deploy it again in a later month, give the start date that the last line printed, and not the first day of the new month.

So that a message is not lost: add `azure-noreply@microsoft.com` to the senders you trust (the same page of Microsoft Learn says so).

What this step leaves as it is. A message is late: Azure knows a cost 8 to 24 hours after it was made, holds the budget against the costs once a day, and sends a message within an hour of that (the same page). So a budget does not catch a batch that runs away in one afternoon. A budget ends ten years after its start, and Azure then deletes it.

## 22. A judge in Canada on reserved capacity, for one test (deploys infra/21-judge-in-canada-reserved.bicep, and deletes it the same day)

The judge the hub serves with may process a prompt in any Azure region. The judge of step 17, gpt-4o, processes in Canada, and it failed its rule on 14 November. Microsoft offers a newer model, gpt-5.2 of 2025-12-11, in both Canadian regions as Regional Provisioned, which processes a prompt in the region of the deployment (Microsoft Learn, read 11 and 15 November 2026). This step makes that deployment for one test, names it to the hub, and deletes it when the test is read.

Reserved capacity is not paid by the token. It is paid by the hour, from the moment the deployment is made until it is deleted, whether a prompt is sent or not (Microsoft Learn, Operate provisioned deployments in production, read 15 November 2026: "Hourly billing begins the moment a provisioned deployment is created and stops when the deployment is deleted"). The price of an hour is not in this file: the portal shows it, and it is to check. So the parts below are done in one sitting, and part E is not left for another day.

**A. The quota. Look, change nothing.** In the Foundry portal: Manage, then Quota, then Provisioned throughput unit. Choose the subscription and the region Canada East. The test needs 50 units, which is the least gpt-5.2 takes as Regional Provisioned. With 100 the runs should take about half the time: that is an estimate, from the tokens of the test of 14 November. With less than 50 in Canada East, look at Canada Central: the template takes either. With less than 50 in both, the form behind Request Quota asks for more, and Microsoft answers in about two working days.

**B. Make the deployment. From here on it is billed.** Upload the compiled file `gatehouse-21-judge-in-canada-reserved.json` that the session gave you, and hold its SHA-256 against the one the session named. From a clone of the repository, use `infra/21-judge-in-canada-reserved.bicep` in its place.

```bash
az account set --subscription "CloudAgile Gatehouse"
sha256sum gatehouse-21-judge-in-canada-reserved.json
ACCOUNT=gatehouseaieast
az deployment group what-if -g gatehousedev -f gatehouse-21-judge-in-canada-reserved.json -p accountName=$ACCOUNT
az deployment group create -g gatehousedev -f gatehouse-21-judge-in-canada-reserved.json -p accountName=$ACCOUNT --query properties.provisioningState -o tsv
az cognitiveservices account deployment list -g gatehousedev -n $ACCOUNT --query "[].{name:name, model:properties.model.name, version:properties.model.version, type:sku.name, capacity:sku.capacity}" -o table
```

The what-if names one thing to create, the deployment `gatehouse-judge-canada-reserved`, and nothing to change. The create prints `Succeeded`. The last line shows the deployment with the model `gpt-5.2`, the version `2025-12-11`, the type `ProvisionedManaged` and the capacity 50. Write down the time: the hours count from here.

For 100 units add `capacity=100` after `accountName=$ACCOUNT`, in the what-if and in the create. When Azure refuses for quota or says that the region has no capacity, nothing was made and nothing is billed: set `ACCOUNT=gatehouseai`, which is the account in Canada Central, and run the three lines again.

**C. Name the judge to the hub: three keys and a restart.** Not while the hub works on a card: wait until the card you sent has its comment.

```bash
SUB=$(az account show --query id -o tsv)
CFG="https://management.azure.com/subscriptions/$SUB/resourceGroups/gatehousedev/providers/Microsoft.AppConfiguration/configurationStores/gatehouseappcfg/keyValues"
JUDGE="Gatehouse%3AAgents%3AAssessment%3AJudges%3Acanada-gpt-5-2"
ENDPOINT=$(az cognitiveservices account show -g gatehousedev -n $ACCOUNT --query properties.endpoint -o tsv)
az rest --method put --uri "$CFG/$JUDGE%3AEndpoint?api-version=2024-06-01" --body "{\"properties\":{\"value\":\"$ENDPOINT\"}}" --query properties.value
az rest --method put --uri "$CFG/$JUDGE%3ADeployment?api-version=2024-06-01" --body '{"properties":{"value":"gatehouse-judge-canada-reserved"}}' --query properties.value
az rest --method put --uri "$CFG/$JUDGE%3AReasoning?api-version=2024-06-01" --body '{"properties":{"value":"true"}}' --query properties.value
az containerapp revision restart -g gatehousedev -n gatehouse-hub --revision $(az containerapp revision list -g gatehousedev -n gatehouse-hub --query "[?properties.active].name | [0]" -o tsv)
```

The first of the three lines must print an https address. If it prints nothing, the shell lost `ACCOUNT`: set it again as in part B and run the block again. `Reasoning` is `true` because gpt-5.2 reasons, and the prompt names how hard. After the restart the first lines of the hub say which judges it knows: "Named for evaluation runs: canada-east-gpt-4o, canada-gpt-5-2". The key that says which judge serves is not touched: the hub serves as before.

Then say in the chat that B and C are done, with what the lines printed. The session asks for the test by pull request: one run first, to see that the hub reaches the judge, and then the runs of the rule.

**D. Wait.** The session says when the runs of the judge in Canada are done. Nothing is to do in between, and nothing may be deployed.

**E. Delete the deployment. The billing stops here.**

```bash
az cognitiveservices account deployment delete -g gatehousedev -n $ACCOUNT --deployment-name gatehouse-judge-canada-reserved
az cognitiveservices account deployment list -g gatehousedev -n $ACCOUNT --query "[].name" -o tsv
```

The last line no longer names `gatehouse-judge-canada-reserved`. Write down the time, and say in the chat that it is deleted and from when to when it stood. The account stays, with what it held before. If a new shell lost `ACCOUNT`, set it again to the account of part B.

**F. Later, when no run is in flight: take the three keys away.** They name a deployment that is gone. A run that names the judge would fail and say so, and nothing else reads them. The hub forgets them at a restart.

```bash
az rest --method delete --uri "$CFG/$JUDGE%3AEndpoint?api-version=2024-06-01"
az rest --method delete --uri "$CFG/$JUDGE%3ADeployment?api-version=2024-06-01"
az rest --method delete --uri "$CFG/$JUDGE%3AReasoning?api-version=2024-06-01"
az containerapp revision restart -g gatehousedev -n gatehouse-hub --revision $(az containerapp revision list -g gatehousedev -n gatehouse-hub --query "[?properties.active].name | [0]" -o tsv)
```

To check on first use: that Azure Resource Manager takes the delete of a key. If it does not, the keys stay and harm nothing.

What this step leaves as it is. It shows whether a model that processes in Canada passes the rule. It does not make that model the judge that serves: that is one more key, as in step 17, and reserved capacity for every hour of every day, which a department buys as a reservation. While the deployment stands the daily check of the live resources has one line more, and that line is as the rules say: the type processes in the region.

## 23. The grader of gate 1 of Forebay (deploys infra/22-forebay-grader.bicep)

The grader answers the questions of the test set of gate 1 about a draft, one question a call (`archive/forebay/gate-1/test-set/README.md`, section 5). It is another model than the one that drafts, on a deployment of its own, and the pipeline calls it, never the hub. This step makes the deployment `forebay-grader` on the account `gatehouseai`, and gives the identity of the pipeline the role with which it may call a model of that account.

Do this step and merge the pull request that names both in `rules/data-rules.json` on the same day. The daily data check is red when Azure holds a role that the rules do not name, when the rules name a role that is not there, and when a deployment may process outside Canada and the rules do not accept that for it.

First see what it would change. It should create the deployment and one role assignment, and change nothing else:

```
az deployment group what-if -g gatehousedev -f infra/22-forebay-grader.bicep -p pipelinePrincipalId=$(az identity show -g gatehousedev -n gatehouse-deploy --query principalId -o tsv)
```

Then make it:

```
az deployment group create -g gatehousedev -f infra/22-forebay-grader.bicep -p pipelinePrincipalId=$(az identity show -g gatehousedev -n gatehouse-deploy --query principalId -o tsv)
```

Then see both:

```
az cognitiveservices account deployment show -g gatehousedev -n gatehouseai --deployment-name forebay-grader --query "{model:properties.model.name, version:properties.model.version, sku:sku.name, upgrade:properties.versionUpgradeOption}" -o json
az role assignment list --assignee $(az identity show -g gatehousedev -n gatehouse-deploy --query principalId -o tsv) --all --query "[].{role:roleDefinitionName, scope:scope}" -o table
```

To check on the first deploy: that the subscription has quota for `gpt-5.4` as Global Standard. A deployment that is refused for quota takes a smaller `capacity`.

To take it away, delete the deployment and the role assignment, and take both entries out of the data rules in a pull request of the same day:

```
az cognitiveservices account deployment delete -g gatehousedev -n gatehouseai --deployment-name forebay-grader
az role assignment delete --assignee $(az identity show -g gatehousedev -n gatehouse-deploy --query principalId -o tsv) --role "Cognitive Services OpenAI User" --scope $(az cognitiveservices account show -g gatehousedev -n gatehouseai --query id -o tsv)
```

## When a retention rule changes

How long each store keeps what it holds is in `rules/data-rules.json`, `retentionDays`, and the templates read it (essential outcome 3A). After a pull request changed a number there, the data check of the pipeline is red on that store until its template is deployed again. Deploy the one file of the store, from an up to date copy of the repository. Look first, then deploy, then ask for a data check by pull request (`ops/data-check.json`).

A template that reads the rules does not build from one uploaded Bicep file: it needs `rules/data-rules.json` beside the folder `infra`. A Cloud Shell that keeps no files between two sessions has no copy of the repository, so `git pull` is not enough there. Two ways. Clone the repository in the Cloud Shell first, with a sign in to GitHub, and run the commands from its root. Or deploy the compiled template: on a machine that has the repository at the commit of main, run `az bicep build --file infra/07-messaging.bicep --outfile 07-messaging.json`, upload that one file, and give it to `-f` in the same commands. The log then names the commit the file was compiled from and its SHA-256. The what-if is read in both cases. The same holds for the four templates of the table and for step 7.

| Rule | Template | What it sets |
| --- | --- | --- |
| `logs` | No file for a change of the days: the block below. `infra/03-monitoring.bicep` only when the rule is 30 days | The days the log workspace keeps a line by default, and the days of each of the twelve tables of Application Insights, which do not follow the default. 30 to 730. With 30 days the file sets the one setting that makes 30 exact |
| `runs`, `timeline`, `deliveryIds` | `infra/06-cosmos.bicep` | The time to live of each container. 0 means nothing expires. This file also holds role assignments, so its what-if lists them too: they must not change |
| `messages` | `infra/07-messaging.bicep` | The time a message may wait in each queue. 0 means until it is read |
| `evidenceWriteOnce`, `evidenceSoftDelete` | `infra/14-evidence.bicep`, with its two parameters, into the resource group `gatehouseevidence` (section 13) | The write once time of the evidence container, while its policy is unlocked, and the soft delete of the account |

For a store whose days a file sets, here the messages:

```bash
git pull
az deployment group what-if -g gatehousedev -f infra/07-messaging.bicep
az deployment group create -g gatehousedev -f infra/07-messaging.bicep --query properties.provisioningState -o tsv
az servicebus queue list -g gatehousedev --namespace-name gatehousesb --query "[].{name:name, timeToLive:defaultMessageTimeToLive}" -o table
```

The what-if should name one change, the number of the rule. A what-if also lists settings Azure gave by default and the template does not name, and a role assignment whose identity it cannot work out before the deploy. Those are not changes (the what-ifs of 12 November, in the log). A time to live on run records or on the timeline deletes records by itself once it is deployed: read the what-if twice.

**The logs are set with commands, not with a file.** The tables of Application Insights have a time of their own, and a deployment sets a table as a whole: the what-if of 12 November showed the schema of each as something to remove, so the monitoring file names no table. Microsoft Learn gives a command for a change of the days alone. The block is printed from the rule, on a machine that has the repository, and nobody types a number:

```bash
python3 scripts/log_retention_commands.py rules/data-rules.json gatehousedev gatehouselogs
```

It prints two lines for Cloud Shell: one sets the default of the workspace, one sets each of the twelve tables, the days at once and the days in all, and prints each table with its two numbers. Then ask for a data check by pull request: it reads every table of the workspace and is red until the block has been run.

## Teardown (after every lab weekend)

```bash
az group delete --name gatehousedev --yes --no-wait
# Key Vault soft delete keeps the name for 7 days; purge so the next deploy can reuse it
az keyvault purge --name gatehousekv --location canadacentral
# App Configuration also soft deletes; purge the same way
az appconfig purge --name gatehouseappcfg --location canadacentral --yes
```

The evidence store is not part of the teardown: resource group `gatehouseevidence` holds a delete lock and write once evidence, and costs pennies at rest.

The Foundry resource `gatehouseai` is in the same resource group, so teardown deletes it too. Do not run the teardown before a step 0 Bicep for Foundry exists (decision of 1 November 2026). Cosmos is in Canada East; the purge commands above are unaffected, but if the account is ever moved back to Canada Central, delete it only after the region access request is approved.

## Monthly cost at rest, rough

Service Bus Standard about 10 USD, Log Analytics and App Insights under 3 USD at the 1 GB cap, Cosmos serverless under 1 USD idle, ACR Basic about 5 USD, everything else free or pennies. About 20 USD a month with nothing running, inside the 50 dollar alert, which is why the teardown script exists.

## AI-500

Domain: secure, govern and deploy. Two lines: every resource here has local auth off and one identity with one role per resource, which is what "identity based access and RBAC" means on the exam; and the whole foundation is infrastructure as code deployed by a pipeline with workload identity federation, which is the CI/CD sub skill.

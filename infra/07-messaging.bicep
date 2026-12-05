// Step 7: messaging. Storage (Event Grid dead letters; the evidence has an account of its own since step 14), Service Bus (two queues), Event Grid topic with two subscriptions.
// Deploy:  az deployment group create -g gatehousedev -f infra/07-messaging.bicep
// Verify:  az servicebus queue list -g gatehousedev --namespace-name gatehousesb --query "[].{name:name, sessions:requiresSession, lock:lockDuration, maxDelivery:maxDeliveryCount}" -o table
//          az eventgrid topic show -g gatehousedev -n gatehouseeg --query "{schema:inputSchema, localAuthDisabled:disableLocalAuth, identity:identity.type}"
//          az eventgrid event-subscription list --source-resource-id $(az eventgrid topic show -g gatehousedev -n gatehouseeg --query id -o tsv) --query "[].{name:name, types:filter.includedEventTypes, state:provisioningState}" -o table
//          az storage container list --account-name gatehousest --auth-mode login --query "[].name" -o table
// Service Bus Standard is required for sessions; it is the largest fixed cost in the foundation (about 10 USD a month).

param storageAccountName string = 'gatehousest'
param serviceBusNamespaceName string = 'gatehousesb'
param eventGridTopicName string = 'gatehouseeg'
param identityName string = 'gatehouseid'
param location string = resourceGroup().location

// Built-in roles. Verify each with: az role definition list --name "<role name>" --query "[].name" -o tsv
var serviceBusDataSender = '69a216fc-b8fb-44d8-bc22-1f3c2cd27a39'
var serviceBusDataReceiver = '4f6d3b9b-027b-4f4c-9142-0e5a2a2247e0'
var eventGridDataSender = 'd5a91429-5739-47e2-a06b-3470a27159e7'
var storageBlobDataContributor = 'ba92f5b4-2d11-453d-a403-e96b0029c9fe'

resource identity 'Microsoft.ManagedIdentity/userAssignedIdentities@2023-01-31' existing = {
  name: identityName
}

// How long each store keeps what it holds is a rule of the organization, kept in one file:
// rules/data-rules.json, retentionDays (essential outcome 3A; docs/data-control-design.md).
// This template reads that part of the file, and no other part, so one edit by pull request
// changes the rule and what is deployed. The data check of the pipeline reads the live value
// back against the same file. 0 days means: kept until a person deletes it.
var retention = loadJsonContent('../rules/data-rules.json', '$.retentionDays')
// For a queue, 0 days is the longest time Service Bus knows: a message stays until it is read.
var messageTimeToLive = retention.messages == 0 ? 'P10675199DT2H48M5.4775807S' : 'P${retention.messages}D'

// Storage: no shared keys, two containers.
resource storage 'Microsoft.Storage/storageAccounts@2023-05-01' = {
  name: storageAccountName
  location: location
  kind: 'StorageV2'
  sku: {
    name: 'Standard_LRS'
  }
  properties: {
    allowSharedKeyAccess: false
    allowBlobPublicAccess: false
    minimumTlsVersion: 'TLS1_2'
    supportsHttpsTrafficOnly: true
  }
}

resource blobService 'Microsoft.Storage/storageAccounts/blobServices@2023-05-01' = {
  parent: storage
  name: 'default'
}

resource evidenceContainer 'Microsoft.Storage/storageAccounts/blobServices/containers@2023-05-01' = {
  parent: blobService
  name: 'evidence'
  properties: {
    publicAccess: 'None'
  }
}

resource deadLetterContainer 'Microsoft.Storage/storageAccounts/blobServices/containers@2023-05-01' = {
  parent: blobService
  name: 'eventgrid-deadletter'
  properties: {
    publicAccess: 'None'
  }
}

// Service Bus Standard, Entra auth only, two queues.
resource serviceBus 'Microsoft.ServiceBus/namespaces@2024-01-01' = {
  name: serviceBusNamespaceName
  location: location
  sku: {
    name: 'Standard'
    tier: 'Standard'
  }
  properties: {
    disableLocalAuth: true
    minimumTlsVersion: '1.2'
  }
}

resource workQueue 'Microsoft.ServiceBus/namespaces/queues@2024-01-01' = {
  parent: serviceBus
  name: 'gatehouse-work'
  properties: {
    requiresSession: true // session id is the work item id: one run per work item at a time
    lockDuration: 'PT5M'
    maxDeliveryCount: 5
    deadLetteringOnMessageExpiration: true
    defaultMessageTimeToLive: messageTimeToLive
    enablePartitioning: false
  }
}

resource auditQueue 'Microsoft.ServiceBus/namespaces/queues@2024-01-01' = {
  parent: serviceBus
  name: 'gatehouse-audit'
  properties: {
    requiresSession: false
    lockDuration: 'PT1M'
    maxDeliveryCount: 10
    deadLetteringOnMessageExpiration: true
    defaultMessageTimeToLive: messageTimeToLive
  }
}

// Event Grid custom topic. Its own system identity delivers to Service Bus and dead letters to Blob.
resource topic 'Microsoft.EventGrid/topics@2025-02-15' = {
  name: eventGridTopicName
  location: location
  identity: {
    type: 'SystemAssigned'
  }
  properties: {
    inputSchema: 'CloudEventSchemaV1_0'
    disableLocalAuth: true
    publicNetworkAccess: 'Enabled'
    // The oldest TLS a publisher may use. The topic was made without this setting and took
    // TLS 1.0: the what-if of 12 November 2026 showed it. The one publisher is the Intake.
    minimumTlsVersionAllowed: '1.2'
  }
}

// Roles for the topic's identity: send to Service Bus, write dead letters to Blob.
resource topicSendsToServiceBus 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(serviceBus.id, topic.id, serviceBusDataSender)
  scope: serviceBus
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', serviceBusDataSender)
    principalId: topic.identity.principalId
    principalType: 'ServicePrincipal'
  }
}

resource topicWritesDeadLetters 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(storage.id, topic.id, storageBlobDataContributor)
  scope: storage
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', storageBlobDataContributor)
    principalId: topic.identity.principalId
    principalType: 'ServicePrincipal'
  }
}

// Roles for the service identity: publish events, and receive on Service Bus.
// It sends no message: the topic delivers to the queues as its own identity. It writes no blob
// through a role of this file: the evidence is in an account of its own (step 14), and the
// Functions host has its role on this account from step 9. The two roles this file gave for
// that until 11 Nov 2026 were held and never used, and the data check named them.
resource identityPublishes 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(topic.id, identity.id, eventGridDataSender)
  scope: topic
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', eventGridDataSender)
    principalId: identity.properties.principalId
    principalType: 'ServicePrincipal'
  }
}

resource identityReceives 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(serviceBus.id, identity.id, serviceBusDataReceiver)
  scope: serviceBus
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', serviceBusDataReceiver)
    principalId: identity.properties.principalId
    principalType: 'ServicePrincipal'
  }
}

// No person gets a role from this file. A person who wants to peek at a dead letter or list the
// blobs gives themselves a reading role by hand (infra/deploy.md, the operator's reading roles),
// and rules/data-rules.json names it, so that the data check sees who holds what.

// Subscriptions. Event Grid validates the destination at creation, so the topic's roles must exist first.
resource workerSub 'Microsoft.EventGrid/topics/eventSubscriptions@2025-02-15' = {
  parent: topic
  name: 'worker-sub'
  properties: {
    eventDeliverySchema: 'CloudEventSchemaV1_0'
    deliveryWithResourceIdentity: {
      identity: {
        type: 'SystemAssigned'
      }
      destination: {
        endpointType: 'ServiceBusQueue'
        properties: {
          resourceId: workQueue.id
          // The work queue requires sessions, so every delivery must carry a SessionId.
          // The session is the work item: one run per work item at a time (architecture, section 3).
          // Verified 1 Nov 2026 on Microsoft Learn: delivery properties, SessionId static or dynamic, JsonPath into the event.
          deliveryAttributeMappings: [
            {
              name: 'SessionId'
              type: 'Dynamic'
              properties: {
                sourceField: 'data.workItemId'
              }
            }
          ]
        }
      }
    }
    deadLetterWithResourceIdentity: {
      identity: {
        type: 'SystemAssigned'
      }
      deadLetterDestination: {
        endpointType: 'StorageBlob'
        properties: {
          resourceId: storage.id
          blobContainerName: deadLetterContainer.name
        }
      }
    }
    // The types the hub acts on. RecordsDeletionRequested is a deletion of the run records of
    // one system (11 Nov 2026; docs/data-control-design.md, section 7). ResultsProvided names a
    // results file a system sent through the results door (12 Nov 2026;
    // docs/evidence-and-measures-design.md, section 4.10). A type the code names
    // and this list does not would be published, answered 202 at its door, and never taken:
    // tests/Gatehouse.Intake.Tests/AuditRoutingContractTests.cs holds the two together.
    filter: {
      includedEventTypes: [
        'AssessmentRequested'
        'ReassessmentRequired'
        'RequirementRequested'
        'GateApproved'
        'DraftRejected'
        'RecordsDeletionRequested'
        'ResultsProvided'
      ]
      subjectBeginsWith: 'workitems/'
    }
    retryPolicy: {
      maxDeliveryAttempts: 10
      eventTimeToLiveInMinutes: 1440
    }
  }
  dependsOn: [ topicSendsToServiceBus, topicWritesDeadLetters ]
}

resource auditSub 'Microsoft.EventGrid/topics/eventSubscriptions@2025-02-15' = {
  parent: topic
  name: 'audit-sub'
  properties: {
    eventDeliverySchema: 'CloudEventSchemaV1_0'
    deliveryWithResourceIdentity: {
      identity: {
        type: 'SystemAssigned'
      }
      destination: {
        endpointType: 'ServiceBusQueue'
        properties: {
          resourceId: auditQueue.id
        }
      }
    }
    deadLetterWithResourceIdentity: {
      identity: {
        type: 'SystemAssigned'
      }
      deadLetterDestination: {
        endpointType: 'StorageBlob'
        properties: {
          resourceId: storage.id
          blobContainerName: deadLetterContainer.name
        }
      }
    }
    retryPolicy: {
      maxDeliveryAttempts: 10
      eventTimeToLiveInMinutes: 1440
    }
  }
  dependsOn: [ topicSendsToServiceBus, topicWritesDeadLetters ]
}

output topicEndpoint string = topic.properties.endpoint
output serviceBusHostName string = '${serviceBus.name}.servicebus.windows.net'
output storageBlobEndpoint string = storage.properties.primaryEndpoints.blob

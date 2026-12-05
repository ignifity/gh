// Step 16: a system that listens. Deploy this file once for each system that follows the events
// of Gatehouse (essential outcome 2A; interfaces/README.md, "Follow what happens").
// The organization that runs Gatehouse decides who listens: the deploy is the operator's.
// Deploy:  az deployment group create -g gatehousedev -f infra/16-listener.bicep -p listenerName=pipeline listenerPrincipalId=$(az identity show -g gatehousedev -n gatehouse-deploy --query principalId -o tsv)
// Verify:  az servicebus queue show -g gatehousedev --namespace-name gatehousesb -n gatehouse-listener-pipeline --query "{timeToLive:defaultMessageTimeToLive, messages:messageCount}"
//          az eventgrid event-subscription show --name listener-pipeline --source-resource-id $(az eventgrid topic show -g gatehousedev -n gatehouseeg --query id -o tsv) --query "{types:filter.includedEventTypes, schema:eventDeliverySchema, state:provisioningState}"
//
// What the system gets: a queue of its own, a subscription that puts each event of the types
// below on that queue as a CloudEvent 1.0, and one role, to receive from that queue and from
// nothing else. With -p workItemTypes='["AISystem"]' it is told of the cards of systems alone,
// and not of the findings under them. An event says that something happened and names the work item. It carries no
// registration, no finding and no file: a read door gives the record (interfaces/openapi.json).
// What it does not get: a key, a role on the topic, or a look at the queues of the hub.

@description('A short name for the system that listens: small letters, digits and hyphens.')
@minLength(3)
@maxLength(20)
param listenerName string

@description('The object id of the identity the system signs in as. It gets one role: to receive from its own queue.')
param listenerPrincipalId string

@description('What that identity is. A managed identity or an application is a ServicePrincipal.')
@allowed([ 'ServicePrincipal', 'User', 'Group' ])
param listenerPrincipalType string = 'ServicePrincipal'

@description('The types of event the system is told about, as interfaces/events/gatehouse-event.schema.json names them. By default: a person approved, a person rejected, and every other move of a card.')
param eventTypes array = [ 'GateApproved', 'DraftRejected', 'StateChanged' ]

@description('The types of work item the system is told about, as the board names them: AISystem for the card of a system, Finding for a finding under it. Empty, the default: every event of the types above. With a type named here, an event that names no type is not delivered: such an event comes from a door and not from the board.')
param workItemTypes array = []

param serviceBusNamespaceName string = 'gatehousesb'
param eventGridTopicName string = 'gatehouseeg'
param storageAccountName string = 'gatehousest'
param deadLetterContainerName string = 'eventgrid-deadletter'

// Built-in role: Azure Service Bus Data Receiver, the id infra/07-messaging.bicep uses.
// Verify: az role definition list --name "Azure Service Bus Data Receiver" --query "[].name" -o tsv
var serviceBusDataReceiver = '4f6d3b9b-027b-4f4c-9142-0e5a2a2247e0'

// How long a queue keeps a message is a rule of the organization (rules/data-rules.json,
// retentionDays, messages), read here as infra/07-messaging.bicep reads it. The data check of
// the pipeline reads every queue of the namespace back, this one among them.
var retention = loadJsonContent('../rules/data-rules.json', '$.retentionDays')
var messageTimeToLive = retention.messages == 0 ? 'P10675199DT2H48M5.4775807S' : 'P${retention.messages}D'

resource serviceBus 'Microsoft.ServiceBus/namespaces@2024-01-01' existing = {
  name: serviceBusNamespaceName
}

resource topic 'Microsoft.EventGrid/topics@2025-02-15' existing = {
  name: eventGridTopicName
}

resource storage 'Microsoft.Storage/storageAccounts@2023-05-01' existing = {
  name: storageAccountName
}

// The queue of this listener. No session: a listener takes the events in the order they come.
resource queue 'Microsoft.ServiceBus/namespaces/queues@2024-01-01' = {
  parent: serviceBus
  name: 'gatehouse-listener-${listenerName}'
  properties: {
    requiresSession: false
    lockDuration: 'PT1M'
    maxDeliveryCount: 10
    deadLetteringOnMessageExpiration: true
    defaultMessageTimeToLive: messageTimeToLive
  }
}

// The one role of the listener: on its own queue. The id of the identity arrives as a
// parameter, because the name of a role assignment must be known when the deployment starts.
resource listens 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(queue.id, listenerPrincipalId, serviceBusDataReceiver)
  scope: queue
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', serviceBusDataReceiver)
    principalId: listenerPrincipalId
    principalType: listenerPrincipalType
  }
}

// The subscription. The topic delivers as its own identity, which may send to every queue of
// the namespace (infra/07-messaging.bicep), and puts what it cannot deliver with the dead
// letters of the other two subscriptions.
resource listenerSub 'Microsoft.EventGrid/topics/eventSubscriptions@2025-02-15' = {
  parent: topic
  name: 'listener-${listenerName}'
  properties: {
    eventDeliverySchema: 'CloudEventSchemaV1_0'
    deliveryWithResourceIdentity: {
      identity: {
        type: 'SystemAssigned'
      }
      destination: {
        endpointType: 'ServiceBusQueue'
        properties: {
          resourceId: queue.id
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
          blobContainerName: deadLetterContainerName
        }
      }
    }
    filter: {
      includedEventTypes: eventTypes
      // Only the work items of a type the listener asked for. An event of a change on the board
      // says the type in data.workItemType (interfaces/events/gatehouse-event.schema.json).
      // Microsoft Learn, Understand event filtering for Event Grid subscriptions, read 12
      // November 2026: for CloudEvents the key of a filter can be a field of the data,
      // StringIn takes an event whose value is one of the values, texts are compared without
      // regard to case, and an event that does not hold the key is not matched.
      advancedFilters: empty(workItemTypes) ? [] : [
        {
          operatorType: 'StringIn'
          key: 'data.workItemType'
          values: workItemTypes
        }
      ]
    }
    retryPolicy: {
      maxDeliveryAttempts: 10
      eventTimeToLiveInMinutes: 1440
    }
  }
}

output queueName string = queue.name
output subscriptionName string = listenerSub.name

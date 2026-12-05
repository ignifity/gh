# Gatehouse architecture: identity (replaces the Identity row and adds this section)

Three boxes. Every call authenticates as one of them. No secret exists anywhere, with one inbound exception named at the end.

```
+-------------------------+      federated credential      +---------------------------+
| 1. Service identity     | -----------------------------> | 2. Sign in app            |
| user assigned managed   |   (MI token exchanged for      | app registration          |
| identity gatehouseid    |    the app's token, no secret) | gatehouse-signin          |
| on Container Apps and   |                                | holds delegated scopes,   |
| Functions               |                                | OAuth connections, RSC    |
+-------------------------+                                +---------------------------+
            |                                                          |
            | acts as itself: Azure, Azure DevOps REST                 | acts for a person: on behalf of,
            | records who asked and who decided                        | Teams sign in (version 2)
            v                                                          v
+---------------------------------------------------------------------------------------+
| 3. User: the person in Azure DevOps (or Teams) identified by Entra object id            |
| approves by changing the state; recorded as decided_by {id, name}; never impersonated   |
| by the service in version 1                                                             |
+---------------------------------------------------------------------------------------+
```

## Box 1: service identity

* One user assigned managed identity, `gatehouseid`, created in the same Bicep module as its role assignments. Attached to every Container App and Function.
* Roles, scoped to the resource, never the subscription: Cosmos DB Built-in Data Contributor (a Cosmos data plane role, assigned inside Cosmos), Azure Service Bus Data Sender and Receiver, EventGrid Data Sender, Storage Blob Data Contributor on the evidence container, Key Vault Secrets User, App Configuration Data Reader, AcrPull, Cognitive Services OpenAI User on gatehouseai, Cognitive Services User on Content Safety and Language.
* Azure DevOps: the managed identity is added to the organization as a user with Basic access and the project permissions it needs (work items, wiki, service hooks). This requires the organization to be connected to the Entra tenant that holds the identity; with an organization created from a Microsoft account that connection is a setup step (to check).
* Writes to Azure DevOps happen as this identity. Every write records `requested_by` and `decided_by` as `{id, name}` taken from the service hook payload, so the audit trail names people while the service never pretends to be one.
* Roles take hours to propagate. The Bicep deploys identity and roles first; the pipeline waits for a 200 from each service before deploying workers.

## Box 2: sign in app

* One app registration, `gatehouse-signin`, with a federated credential whose subject is box 1. The service presents its managed identity token and Entra returns the app's token. No client secret, no certificate.
* Version 1 use: none at runtime. It exists so the on behalf of flow is one configuration away, and so the pipeline's service connection (workload identity federation) can reuse the pattern.
* Version 2 use: delegated Graph scopes for reading a Teams chat as the asker, the Bot OAuth connection of type Entra ID v2 with federated credentials, and the app named in the Teams manifest `webApplicationInfo.id`, which is where resource specific consent is granted. Defined in Bicep, not the portal.
* Consent and tokens are keyed per caller, never per connection. One person's consent is never another person's identity.

## Box 3: user

* Identity comes from Azure DevOps: the `changedBy` of the state change in the service hook payload, by Entra object id and display name.
* The approval is the state change on a specific work item revision. The run record stores `approval_hash = hash(artifact, phase, context hash, prompt version, standards snapshot id, input hash)`. Before the next phase starts, the worker recomputes the hash from the wiki page revision and the run record; a mismatch means the artifact was edited after the draft, and the run stops with a comment asking for a new draft or an explicit "approve as edited".
* The service never acts as the user in version 1. Teams in version 2 adds on behalf of calls through box 2 for reading the user's own chat and files; Azure DevOps writes stay as box 1 with the user recorded.

## What Teams needs from each box (version 2, designed now)

| Box | Teams needs |
|---|---|
| 1 | The Azure Bot resource's app id is this managed identity; Bot Framework authentication on `/api/messages` uses it |
| 2 | `webApplicationInfo.id` in the manifest; the Bot OAuth connection with federated credentials; delegated `Chat.Read` and `Files.Read` for group chat files |
| 3 | One sign in per person, token stored by the Bot token service per caller; `requested_by` and `decided_by` shown on every page |

## Pipeline identity

The Azure DevOps service connection uses workload identity federation to a second app registration, `gatehouse-deploy`, with Contributor and User Access Administrator on resource group `gatehousedev` only. It is the only principal allowed to create role assignments.

## The one inbound secret

Azure DevOps service hooks call the Function with a shared header value. That value is generated by the pipeline, stored in Key Vault, read by the Function through box 1, and rotated on a schedule. It is inbound only: it proves the caller is Azure DevOps, it grants nothing. Everything outbound is an identity.

## AI 500

Domain: secure, govern and deploy. Remember: per agent identity scoping and lateral movement prevention mean one identity per service with resource scoped roles, and on behalf of means a user token is exchanged for a downstream token without the service holding the user's credentials.

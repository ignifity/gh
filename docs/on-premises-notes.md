# What Microsoft documents for an organization's own hardware (read on 13 November 2026)

Additional Outcome 1 of the challenge asks that the solution "Support deployment in on-premises, private cloud, and Canadian-hosted cloud environments". Gatehouse runs in Canadian-hosted cloud. Nothing of it was run anywhere else. The first draft of Question 1b said so, and it said that no page of Microsoft was read on what stands in for each service on an organization's own hardware (`docs/proposal-question-1b.md`, Part 4). The plan had the same open point: "private cloud through Azure Local to check" (`docs/plan.md`, section 5).

This page closes the read. It is notes, and not a design: nothing here was tried, and nothing here is decided. It is material for the answer to Question 1b and for package G of `docs/phase-2-steps.md`.

## How it was read

* Microsoft Learn, on 13 November 2026, 23 pages. They are listed at the end, each with its address and the day the page says it was last updated.
* The Microsoft Learn connector did not connect that morning. Each page was found by a search on learn.microsoft.com and read with the tool that fetches a page and answers questions on it. The words in quotation marks are the words of the page as that tool gave them. The tool can shorten. **Before a sentence of this page goes into the form, a person reads it on the page.**
* A page that does not say preview is written here as "the page does not say". That is not the same as generally available.
* What the repository says of Gatehouse is taken from its files, and the file is named.

## Part 1. The ground: Azure Local

| What | In the words of the page | Page |
|---|---|---|
| What it is | "Azure Local is a distributed infrastructure solution that you can use to run Azure services and workloads in your own environment." | 3 |
| Where it runs | "Azure Local runs on customer-managed, on-premises infrastructure." | 3 |
| What Microsoft calls a private cloud | "Sovereign Private Cloud is a portfolio of Microsoft solutions designed to help organizations run cloud services in" sovereign, regulated and disconnected environments. "Azure Local is the foundation of the Sovereign Private Cloud" | 22 |
| Connected | "systems maintain periodic connectivity to Azure for management, updates, and integration with Azure services". "at a minimum, Azure Local must sync successfully with Azure once per 30 consecutive days" | 3 |
| The Azure region of a connected system | "Azure Local is supported for the following regions:". The public regions the page lists are East US, West Europe, Australia East, Southeast Asia, India Central, Canada Central, Japan East and South Central US. Canada Central is among them. The page does not say what is stored in that region | 23 |
| Disconnected | "Disconnected operations enable you to run Azure Local in environments without a connection to the Azure public cloud." It is not for everyone: "Disconnected operations are intended for organizations with a validated requirement." | 5 |
| What a disconnected system offers | The page lists Azure Local virtual machines, AKS on Azure Local, Azure Key Vault, Azure Policy, the Azure portal, Azure Resource Manager, Azure Container Registry, Kubernetes, Microsoft 365 Local, and four AI services: Document Intelligence, Language, Translator and Vision | 5 |
| Kubernetes on it | "AKS on Azure Local creates new Kubernetes clusters on Azure Local directly from Azure." The clusters are tied to Azure: "Because clusters connect to Azure automatically when you create them." | 20 |
| The size | "1 to 64 machines are supported." "A minimum of 32-GB RAM per machine with Error-Correcting Code (ECC)." | 23 |

The status of disconnected operations: the page read does not say preview. The search showed an older version of the page with "(preview)" in its title. To check.

## Part 2. Each piece of Gatehouse

The column "Today" says what the prototype uses. The column "On an organization's own hardware" says what a page of Microsoft documents, in its words. The last column says what follows for Gatehouse. That column is the session's reading and not a word of Microsoft.

| Piece | Today | On an organization's own hardware | Status, in the words of the page | What follows |
|---|---|---|---|---|
| The engine (the hub) | A container on Container Apps (`docs/Gatehouse_architecture.md`) | A container runs on Kubernetes, so on AKS on Azure Local. There is also Container Apps on Azure Arc, which "lets you run Container Apps workloads on supported Kubernetes infrastructure outside Azure datacenters", "including AKS on Azure Local" (page 1) | The word preview is not on page 1, and the list of extensions does not mark it as preview (page 18) | Container Apps on Azure Arc does not carry the hub as it is. Its table of limits says "Managed identities" are "Not available", and its "Supported Azure regions" are Australia East, East Asia, East US, North Central US, Southeast Asia, Sweden Central, UK South, West Europe and West US: none in Canada. The hub would run as a plain container on Kubernetes |
| How the engine signs in | As a managed identity, to every service (`src/Gatehouse.Hub/Program.cs`) | Workload identity federation "lets you configure a user-assigned managed identity or app registration in Microsoft Entra ID to trust tokens from an external identity provider (IdP), such as Kubernetes" (page 13) | The title of the page says "(preview)" | It rests on Microsoft Entra ID, so on a connection. How a system with no connection signs in to its own services is to design. This is the largest change of the list |
| The doors (the Intake) | Azure Functions, isolated worker | Functions run on Kubernetes with KEDA. It "is an open-source effort that you can use free of cost", and "Best-effort support is provided by contributors and from the community". For support by Microsoft the page points to Functions hosted on Container Apps (page 7), and the page on that hosting does not mention Azure Arc (page 19) | Supported by a community, not by Microsoft | The doors do run outside Azure, as the draft of Question 1b says, and with the support of a community only. To decide in Phase 2: keep them as functions, or host the same code as a web application inside the container |
| Events | The Intake sends one CloudEvent to an Event Grid topic through `IEventPublisher`, and Event Grid puts it on the queues (`infra/07-messaging.bicep`) | "Event Grid on Kubernetes with Azure Arc is an offering that allows you to run Event Grid on your own Kubernetes cluster." "Define your events using the CNCF's Cloud Events 1.0 schema specification." (page 11) | "currently in public preview", "not recommended for production workloads" | The events of Gatehouse are CloudEvents (`interfaces/`), an open format, so their form stays. What carries them, and what puts an event on a queue, is to decide |
| The message bus | Service Bus queues. The hub reads them in two small classes, `WorkQueueWorker` and `AuditQueueWorker`, with the client of Service Bus. The work queue uses sessions, one for each work item | Only an emulator was found. It "offers a local development experience", and the page says "Don't use the Service Bus emulator for production workloads as it doesn't offer an SLA." (page 8). Service Bus is not in the list of a disconnected system (page 5) | No offer for production was found | **No interface stands in front of the bus.** The two classes hand each message on as text, and the rest of the engine does not know the bus. For another broker the two classes are written again, and the broker has to keep the order of the messages of one work item, which sessions do today. Which broker: to decide |
| The records of runs | Cosmos DB, behind `IRunStore` and `ITraceabilityStore` | Only an emulator was found. It is "designed for development purposes", and "We do not recommend the use of the emulator for production workloads." (page 17) | No offer for production was found | Another store stands behind the two interfaces. PostgreSQL is already a part of the product. Which store: to decide |
| The knowledge base | PostgreSQL with pgvector, as a managed server of Azure, behind `IStandardsStore` and `IAssessmentStore` | The overview of the data services of Azure Arc says "Currently, the following Azure Arc-enabled data services are available:" and names SQL Managed Instance alone (page 12) | The page names no PostgreSQL | PostgreSQL and pgvector are open source, and the organization would run the server itself. This is common knowledge and was not read on a page of Microsoft: the versions are to check |
| The evidence | Blob Storage, in a container that is written once: "Container level WORM, time based" (`infra/14-evidence.bicep`). Behind `IEvidenceStore` | Azure Container Storage enabled by Azure Arc is "a first-party storage system designed for Arc-connected Kubernetes clusters". It gives volumes of files, and the page names no interface for blobs (page 16) | Page 16 says it "is currently in PREVIEW". The list of extensions does not mark it (page 18). The two pages differ: to check | A store that refuses an overwrite is what the evidence rests on. What gives that on an organization's own hardware is to design |
| The model | An Azure OpenAI deployment in a Foundry project, behind `IJudge` | "Foundry Local on Azure Local brings AI inference to your Azure Local environment." It offers "OpenAI-compatible REST patterns for application integration" and can "Operate in disconnected environments where internet connectivity isn't available" (page 2). Its catalog names Phi-4, Phi-4 Mini Instruct, Mistral 7B Instruct v0.2, Mixtral-8x7B Instruct, DeepSeek R1 Distill Qwen 7B and 14B, Qwen2.5 7B and 14B Instruct, Qwen2.5 Coder 7B Instruct, gpt-oss-20b, the Nemotron family and Whisper Large v3 Turbo, and says the table "isn't exhaustive". A model can also be brought from a registry (page 14) | "Foundry Local is available in preview." | The model the error was measured on is not in this catalog. A model on the organization's own hardware is another model with another error, so the test is run again on it. The promise of the answer already says this. The other way of the promise stays open: the engine on premises and a model in a Canadian region |
| The embeddings | An Azure OpenAI deployment, behind `IEmbedder` | Foundry Local on Azure Local can "Serve text chat, text embeddings, and compatible speech models" (page 2). No embedding model is named on page 14 | Preview | Another embedding model means the knowledge base is indexed again, and the retrieval is tested again. To check which models there are |
| The scan of what a person wrote | Prompt Shields of Azure AI Content Safety, behind `IPromptShield` | "Containers let you use a subset of the Azure AI Content Safety features in your own environment." One of the three containers is Prompt Shields. They need Azure for the bill: "Content safety containers aren't licensed to run without being connected to Azure for metering." Without a connection "you must submit a request form and wait for approval" (page 9) | "The content safety container is available in public preview." | The scan can stay, on a connected system. Foundry Local on Azure Local names its own guardrails as a feature "(in preview)" (page 2) |
| The board | Azure DevOps Services, behind `IWorkItemGate` | Azure DevOps Server "is available for organizations that need to keep their data on-premises" and "includes the same core services as Azure DevOps Services but requires your own infrastructure and maintenance" (page 4). The page on service hooks applies to Azure DevOps Server and lists Webhooks (page 15) | A product of its own | Three things, said under the table |
| Keys and settings | Key Vault and App Configuration. The pin, which names the snapshot and the prompt version, is in App Configuration | Key Vault is in the list of a disconnected system (page 5). For a connected cluster an extension "automatically syncs secrets from an instance of Azure Key Vault to a Kubernetes cluster for offline access" (page 18). For App Configuration only an emulator was found, "a local development tool" (page 21) | No offer for App Configuration was found | Where the pin lives on an organization's own hardware is to design. It must stay a setting that only the operator changes |
| Logs, and the daily check of the resources | Log Analytics. The check reads Azure Resource Manager and holds what it finds against `rules/` | A disconnected system has its own Azure Resource Manager and Azure Policy (page 5). The extensions for a connected cluster include "Container insights in Azure Monitor" and "Azure Policy" (page 18) | The pages do not say | The check asks Azure Resource Manager about kinds of resources. Which of them answer on Azure Local is to check. Many of its rules, the region of a resource among them, mean something else there |

**The board on a server. Three things follow from the pages.**

1. The process. Gatehouse's process is an inherited process (`process/README.md`). On a server the model is chosen when a collection is made: "For Azure DevOps Server 2019 and Azure DevOps Server 2020, you can choose between **XML** ... and **Inheritance**", and "The process choice you make is irreversible." The other model, On-premises XML, "is available for all on-premises deployments" (page 6). So the process goes onto a collection that was made with Inheritance, or it is built again as XML.
2. The sign in. "OAuth 2.0 and Microsoft Entra ID authentication are available for Azure DevOps Services only, not Azure DevOps Server." "For on-premises scenarios, use .NET client libraries, Windows authentication, or personal access tokens." (page 10). Today the hub signs in to the board as a managed identity and holds no secret for it (`src/Gatehouse.Hub/WorkItemGate.cs`). On a server it would hold a Windows account or a personal access token. That is a secret the prototype does not have.
3. The board and the engine are two choices. An organization can run the engine on its own hardware and keep the board in Azure DevOps Services, or move both.

## Part 3. What follows, in short

1. There is a documented ground for Additional Outcome 1: Azure Local, with Kubernetes on it, connected to Azure or disconnected from it. In Microsoft's words this ground is also the private cloud. A connected system can be registered in Canada Central.
2. Nothing of Gatehouse was run on it. This page does not change that.
3. Three things carry over as they are: the engine as a container, PostgreSQL with its vector extension, and the open format of the events.
4. Four pieces have a counterpart that the pages mark as preview: the model, the scan of what a person wrote, the events, and the sign in of a workload.
5. Four pieces have no counterpart for production in the pages read: the message bus, the records of runs, the settings, and the store that is written once. For the records and the store the code already has an interface to stand behind. The settings are read through the configuration of .NET, which takes another source. For the bus there are two small classes.
6. The sign in changes most. Today the engine and the doors sign in to each service they call with Microsoft Entra ID, as a managed identity, and a key does not open those services (`rules/data-rules.json`). On a connected system that can stay, with a feature in preview. On a server of Azure DevOps it cannot.
7. A model on the organization's own hardware is another model. Its error is measured, not assumed.
8. The doors run outside Azure with the support of a community, not of Microsoft.

## Part 4. What this changed in the draft of Question 1b

* **One sentence was too wide, and it is corrected.** The draft said that the code reaches the message bus, the store of records and the model "each through an interface of its own". That holds for the store and the model. The bus is read by two classes that use the client of Service Bus. The answer now says so, a claim points at the class, and the test of the draft refuses the old sentence.
* **A reading to decide.** The answer says "A private cloud of the organization in Azure is the same deployment." That reads private cloud as the organization's own tenant in Azure. Microsoft's pages use the words for Azure Local on the organization's own hardware. If the evaluators read it that way, private cloud falls under "On premises was not tried". Part 4 of the draft names this.
* **A choice to decide.** The answer names no product for the ground on premises. It could name Kubernetes on the organization's own hardware, which is true of every reading above. Part 4 of the draft names this too.

## Part 5. Not read, and to check

* Whether the status of disconnected operations for Azure Local is preview today, and who is eligible. The page names an agreement with Microsoft and a "validated requirement".
* What a connected Azure Local system stores in its Azure region. Page 23 does not say.
* The hardware that Foundry Local on Azure Local asks for, and its price. Page 2 says one of its two engines is "GPU only".
* Whether a model of the family the prototype uses can be had on an organization's own hardware by another offer of Microsoft. No page read says so.
* The version of Azure DevOps Server that is current, and whether its interface has every call the hub makes: the fields of a card, its comments and its attachments.
* A broker for the messages, and a store for the records, that the organization already runs. This is a question for the organization and not for a page.
* What Shared Services Canada means by on-premises and by private cloud. The full words of the outcome are to check on the challenge page or on CanadaBuys (`docs/proposal-question-1b.md`).

## The pages

Each was read on 13 November 2026. "Last updated" is the day the page shows.

| # | Page | Address | Last updated |
|---|---|---|---|
| 1 | Container Apps on Azure Arc overview | https://learn.microsoft.com/en-us/azure/container-apps/azure-arc-overview | 2026-09-21 |
| 2 | What is Foundry Local on Azure Local? | https://learn.microsoft.com/en-us/azure/azure-sovereign-clouds/private/foundry-local/overview | 2026-11-10 |
| 3 | Azure Local overview and key benefits | https://learn.microsoft.com/en-us/azure/azure-sovereign-clouds/private/azure-local/azure-local-overview | 2026-04-26 |
| 4 | What is Azure DevOps? The address of the comparison of the service with the server led to this page | https://learn.microsoft.com/en-us/azure/devops/user-guide/about-azure-devops-services-tfs?view=azure-devops | 2026-03-09 |
| 5 | Disconnected operations for Azure Local | https://learn.microsoft.com/en-us/azure/azure-sovereign-clouds/private/azure-local/disconnected-operations-overview | 2026-05-14 |
| 6 | Customize your work tracking experience | https://learn.microsoft.com/en-us/azure/devops/reference/customize-work?view=azure-devops | 2026-02-17 |
| 7 | Azure Functions on Kubernetes with KEDA | https://learn.microsoft.com/en-us/azure/azure-functions/functions-kubernetes-keda | 2024-08-20 |
| 8 | Azure Service Bus emulator overview | https://learn.microsoft.com/en-us/azure/service-bus-messaging/overview-emulator | 2026-09-19 |
| 9 | Content safety containers overview | https://learn.microsoft.com/en-us/azure/ai-services/content-safety/how-to/containers/container-overview | 2026-02-05 |
| 10 | Authentication methods for Azure DevOps integrations | https://learn.microsoft.com/en-us/azure/devops/integrate/get-started/authentication/authentication-guidance?view=azure-devops | 2026-08-05 |
| 11 | Azure Event Grid on Kubernetes, overview | https://learn.microsoft.com/en-us/azure/event-grid/kubernetes/overview | 2026-06-10 |
| 12 | Introducing Azure Arc-enabled data services | https://learn.microsoft.com/en-us/azure/azure-arc/data/overview | 2026-02-05 |
| 13 | Workload identity federation in Azure Arc-enabled Kubernetes (preview) | https://learn.microsoft.com/en-us/azure/azure-arc/kubernetes/conceptual-workload-identity | 2025-11-18 |
| 14 | Model catalog and sourcing in Foundry Local on Azure Local | https://learn.microsoft.com/en-us/azure/azure-sovereign-clouds/private/foundry-local/concept-model-catalog | 2026-06-12 |
| 15 | Integrate with service hooks | https://learn.microsoft.com/en-us/azure/devops/service-hooks/overview?view=azure-devops | 2026-05-08 |
| 16 | What is Azure Container Storage enabled by Azure Arc (preview)? | https://learn.microsoft.com/en-us/azure/azure-arc/container-storage/overview | 2026-02-05 |
| 17 | Emulator (Docker/local), Azure Cosmos DB | https://learn.microsoft.com/en-us/azure/cosmos-db/emulator | 2026-09-01 |
| 18 | Available extensions for Azure Arc-enabled Kubernetes clusters | https://learn.microsoft.com/en-us/azure/azure-arc/kubernetes/extensions-release | 2026-10-14 |
| 19 | Azure Functions on Azure Container Apps overview | https://learn.microsoft.com/en-us/azure/container-apps/functions-overview | 2026-09-04 |
| 20 | What is AKS on Azure Local? | https://learn.microsoft.com/en-us/azure/aks-hybrid-edge/local/aks-local-overview | 2026-09-03 |
| 21 | App Configuration emulator overview | https://learn.microsoft.com/en-us/azure/azure-app-configuration/emulator-overview | 2026-09-04 |
| 22 | What is Sovereign Private Cloud? | https://learn.microsoft.com/en-us/azure/azure-sovereign-clouds/private/overview/sovereign-private-cloud | 2026-04-28 |
| 23 | System requirements for Azure Local | https://learn.microsoft.com/en-us/azure/azure-local/concepts/system-requirements-23h2?view=azloc-2609 | 2026-09-04 |

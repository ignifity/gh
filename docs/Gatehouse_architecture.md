# Gatehouse: architecture, version 2 (31 October 2026)

Everything runs in one Azure subscription, one Azure DevOps organization and one GitHub organization, Canada Central. Azure DevOps holds the work (Boards, Wiki, Pipelines); GitHub holds the code, because the coding agent in slice 3 is GitHub Copilot's cloud agent and it works on GitHub repositories. All identities are Entra ID. No API keys where a managed identity works. C# and .NET 10 everywhere except the evaluation runner, which is Python.

Gatehouse is one engine that runs two kinds of registered object. The first, built for the 22 December bid, is the **AISystem**: an AI system is registered in Azure DevOps and assessed against written requirements, one finding per requirement. The second was the **Requirement**, a product of its own named Forebay (`archive/forebay/plan.md`): a software requirement that goes on to backlog, design, build and release. Forebay stopped on 28 November 2026. The sections about it are kept as history, and its gate 1 engine is reused by the Gatehouse intake (`docs/intake/plan.md`). The engine, the gates, the run record and the audit trail are the same for both. Only the agent and the output change. For a plain words overview see `Gatehouse_in_plain_words.md`.

## 1. The picture in words

Azure DevOps is the front door and the user interface in version 1. A person creates or updates a Requirement work item. Azure DevOps sends a service hook to the Intake Function. The Function checks the header value, applies the trigger rules from configuration, drops duplicates, and publishes one event to the Event Grid topic `gatehouse-events`. Two subscriptions read the topic: `worker-sub` forwards the events that mean work to the Service Bus queue `gatehouse-work`; `audit-sub` forwards every event to the queue `gatehouse-audit`. The Worker Container App takes a session from `gatehouse-work`, runs the state machine for that run, calls the spokes (readiness, retrieval, the agent, validation), writes the artifact to Azure DevOps, saves the run record, and sets the work item to Awaiting approval. A person approves by changing the state. The next service hook is the next event. Nothing advances without that state change.

The same path serves the AISystem object. A person registers an AISystem work item (owner, intended use, risk tier, frameworks) and attaches evidence. Moving it to Drafting is the request. The Worker runs the assessment phase, publishes the findings, and sets the item to Awaiting approval. A reviewer approves or rejects. See sections 5a and 7a.

## 2. Hub and spoke with gates

Three components, split from day one:

| Component | Runs on | Job |
|---|---|---|
| Intake Function | Azure Functions, isolated worker | Receive the service hook, check the header value, evaluate trigger rules from App Configuration (which work item type, which state change, gate on or off), deduplicate by delivery id in Redis, publish one event. It never calls a model and never writes to Azure DevOps |
| Worker (the hub) | Container Apps, one app, one process per run | The state machine with ETag transitions, the gates, the approval hash, the evidence copies, the run record, and publication. It is the only component that writes to Azure DevOps, Cosmos and Blob |
| Front door | Teams, version 2 | Conversation intake and proactive approvals. In version 1 the front door is Azure DevOps itself |

The spokes are the agents and the checks the hub calls: readiness assessment, standards retrieval, the phase agent (requirements, backlog, design, release notes), schema and groundedness validation, Content Safety and PII. Each spoke takes input and returns output.

Rule: spokes never call tools that write. The hub does. An agent proposes a wiki page or a set of work items as data; the hub validates it, hashes it, and writes it. This keeps every write behind the same gates, the same identity and the same log line.

Orchestration patterns used, named for the exam: sequential (phase after phase), orchestrator and subagent (hub and spokes), parallel in slice 2 (backlog and design note drafted from the same approved requirements and joined at the hub before Gate 2), hub and spoke as the overall shape.

## 3. Messaging

One Event Grid custom topic, `gatehouse-events`. Events are CloudEvents. The subject is `workitems/{workItemId}/revisions/{revision}`; the data carries work item id, revision, phase, event type, requested_by `{id, name}` and the run id when known.

Event types in version 1: `AssessmentRequested` (an AISystem enters Drafting), `ReassessmentRequired` (the standards snapshot changed, see section 7a), `RequirementRequested` (a Requirement enters Drafting or a gate opens, Forebay), `GateApproved`, `DraftRejected`, `DraftReady` (the hub finished a draft), `RunFailed`, `GateReminder` (timer Function, stale gate). The names `AssessmentRequested` and `ReassessmentRequired` are the design; the trigger rules in App Configuration decide which work item type and state change raises them.

An `AssessmentRequested` event may carry an evaluation request in its data: `evaluation {promptVersion, snapshotId, label}` (10 Nov 2026). The hub then judges the card as it stands on that prompt version and that snapshot, whatever is live, saves the run record and the evidence, and never writes on the card. The subject names revision 0, which means the latest revision; the evidence keeps the revision that was read. It is the same event type on purpose: the type filter of `worker-sub` is infrastructure, and an evaluation needs no change to it. Since 11 Nov 2026 the evaluation request may name a register entry in place of a card: `evaluation {promptVersion, snapshotId, label, entry}` with work item id 0. The event names the entry and carries no content; the hub reads the registration from the register files of its own image (`docs/spoke-design.md`, decision 24).

| Subscription | Filter | Destination | Dead letter |
|---|---|---|---|
| `worker-sub` | `AssessmentRequested`, `ReassessmentRequired`, `RequirementRequested`, `GateApproved`, `DraftRejected` | Service Bus queue `gatehouse-work` | Blob container `eventgrid-deadletter` |
| `audit-sub` | all events | Service Bus queue `gatehouse-audit` | Blob container `eventgrid-deadletter` |

Queue `gatehouse-work`: sessions on, session id is the work item id so one run per work item is processed at a time; peek lock; the worker renews the lock while a phase runs; max delivery count 5; dead letter on expiry and on exceeded deliveries; lock duration 5 minutes. A message that throws is abandoned and delivered again. Its fifth delivery is the last one: when that one throws too, the hub ends the run of an assessment as Failed, with the reason on the record and on the timeline, and for a run of a card it writes one comment on the card that says so and what starts a new assessment, before Service Bus sets the message aside (18 Nov 2026; `docs/spoke-design.md`, decision 51). Queue `gatehouse-audit`: no sessions, the audit projection consumes it into the Cosmos `traceability` container as a timeline.

Two saved KQL queries ship in the repo: Event Grid dead letters (from the Blob container's diagnostic logs) and Service Bus dead letters (from the namespace metrics). Both appear in the workbook.

Idempotency: the run id is a hash of work item id, revision, phase and prompt version. The same event twice produces the same run id; the second is dropped at the Cosmos create with "if not exists".

## 4. Components

| Component | Azure service | Job |
|---|---|---|
| Front door, version 1 | Azure DevOps Boards, Wiki, Pipelines | Work items, artifacts, release gates. Inherited process Gatehouse with the AISystem and Requirement types, defined as data in `process/` and applied by a script (section 12) |
| Code | GitHub, two repositories: `gatehouse` (the product) and `stacks` (the sample application); the Azure Boards app for GitHub connects them to the project | Pull requests, branch protection as Gate 4, `AB#` links from pull requests to work items. Azure Pipelines builds from GitHub |
| Intake | Azure Functions, isolated worker, .NET 10 | Service hooks in, events out; timer for stale gates; standards indexer on a schedule. Since 10 Nov 2026 also two doors with a Function key: `POST /api/evaluations` asks for an evaluation run, `GET /api/runs/{workItemId}/{runId}` reads one run or its evidence file (section 10) |
| Events | Event Grid custom topic `gatehouse-events` with two subscriptions | Decouples Azure DevOps from the hub; replay by resending the event |
| Queues | Service Bus `gatehouse-work` (sessions) and `gatehouse-audit` | Ordered work per work item; audit timeline |
| Hub | Container Apps, KEDA scaler on `gatehouse-work`, revisions with traffic split | State machine, gates, approval hash, publication, the only writer |
| Spokes | Microsoft Agent Framework for .NET, Azure OpenAI deployments in the Foundry project `gatehouse` | Readiness, requirements, backlog, design, release notes agents. Prompts and output schemas in the repo with a version number |
| MCP server | Azure Functions, exposed and consumed by Gatehouse | Designed, not built (said 11 Nov 2026): read only tools over the run store and traceability (status, reason, what shipped) so a coding agent or a chat agent can ask Gatehouse. No write tools. What is built in its place is plain HTTP: the two read doors of the Intake, written down in `interfaces/openapi.json` (section 10) |
| Coding agent (slice 3) | GitHub Copilot cloud agent, started by the hub through the GitHub REST API (also reachable from Azure Boards and MCP) | Receives an approved task and design note as the session prompt, opens a pull request on `stacks` with `AB#` in the description. Gatehouse tracks the pull request through the Boards link; Gate 4 is the human review. The GitHub App credential the hub uses is the second secret in Key Vault (to check whether the agent API accepts GitHub App tokens) |
| Run store | Cosmos DB NoSQL, database `gatehouse`, containers `runs` and `traceability` | One document per run with ETag transitions; change feed builds the traceability projection |
| Memory tiers | Session: the run record for the current phase. Shared team: the traceability projection and the approved artifacts per project. Long term semantic: the standards knowledge base. Lifecycle: retention policy per tier, documented in the README. Tenant isolation: one subscription, one organization, one Cosmos database per tenant; nothing multi tenant in version 1 | Named so the exam vocabulary maps to real containers |
| Standards knowledge base | Azure Database for PostgreSQL Flexible Server with pgvector | Chunks of approved standards with status, scope, document type and a stable source URL; indexed by a Function from a Blob container. Query filter is built by the application, never from input |
| Cache and dedupe | Azure Managed Redis | Delivery ids; gate state; response cache keyed by input hash and prompt version; semantic cache for retrieval queries behind a flag; rate limiting of model calls |
| Evidence | Blob Storage account `gatehouseevidence` in its own resource group: container `evidence` with a time based retention policy (write once), soft delete, a delete lock and access logs; the writer can only add files. Dead letters stay in `gatehousest`, container `eventgrid-deadletter` | Copies of inputs, contexts and outputs per run, keyed by hash; the standards snapshot per run |
| Guardrails | Azure AI Content Safety (prompt shields), Azure AI Language (PII), schema validation, citation check | Four intervention points: user input, tool call, tool response, output. Results are part of the context hash. Built 6 Nov 2026 for the assessment spoke: Prompt Shields at the user input point over every registration field, once per run, before any model call, fail closed (standalone API on `gatehousecs` in Canada East, the Canadian region Microsoft lists for it); the prompt fences the registration as data (`assessment-v3`). Reviewer comments are never sent to the judge |
| Settings | App Configuration | Trigger rules, gate on and off per phase, prompt version per agent, model per agent, feature flags, cache flags. Refreshed without redeploy. Required values have no defaults |
| Secrets | Key Vault | The inbound service hook header value and nothing else; rotation on a schedule |
| Identity | See section 6 | |
| Observability | Application Insights on Log Analytics, OpenTelemetry SDK, Foundry tracing | Built: the logs of the hub go to Log Analytics through its Container Apps environment (`infra/08-containerapps.bicep`), and each run record holds its usage. The Intake is set up to log to Application Insights (`infra/09-intake.bicep`), but until 12 November 2026 no line of it arrived: Application Insights takes no key alone and the app had no setting to sign in. The file names that setting, and the owner set it on the live app on 12 November 2026 (`infra/deploy.md`, step 10). That a line arrives is not seen yet. Designed, not built (said 11 Nov 2026): the OpenTelemetry SDK, Foundry tracing and the rest of this row. One trace per run with run id, phase, prompt version, token counts and a correlation id that travels from the service hook through the event, the queue message and the agent call. Agent replay from the evidence store plus the trace. Content free diagnostics and a usage line per run. KQL workbook: gate time, cost per run, failures, dead letters |
| Evaluation | Foundry evaluations, Python runner in `tests/evaluation` | Golden set per agent, LLM as judge, synthetic data generation, groundedness, relevance, schema pass rate. A pipeline stage gates the prompt version. One AI Red Teaming Agent run before the demo |
| Infrastructure | Bicep, one file per resource group area, Azure DevOps pipeline with workload identity federation | One command deploys the whole thing; one script tears it down. Release by pin file; Container Apps revision traffic split documented as canary and blue green |
| Website | Azure Static Web Apps | The CloudAgile page with the demo video |

## 5. Data model

Requirement work item (Azure DevOps, custom type): Title, Description (text, pasted notes, or nothing with an attachment), Attachments, State (New, Drafting, Awaiting approval, Approved, Rejected), Gatehouse Run ID, Gatehouse Phase (0 to 5), Gatehouse Approved By and Approved On (set from the service hook, read only by rule), Gatehouse Artifact (wiki page link).

Run record (Cosmos, container `runs`, partition key the work item id):

| Field | Meaning |
|---|---|
| id | Run id, hash of work item id, revision, phase, prompt version |
| state | Preparing, Drafting, DecisionRequired, DraftPendingApproval, Approved, Published, Rejected, Superseded, Failed, Evaluated, Checked; every transition is an ETag protected replace |
| scope | The scope decisions of the run, one for each group of instruments that share scope clauses: the answer, the votes it came from (the question is asked three times), the clause that decided, evidence, confidence and reason. Saved before any requirement is judged, so a resumed run never decides twice. With a prompt that asks each scope clause alone (assessment-v11 on) the decision also holds `clauses`, the answer of each clause with its votes, and `judged`, whether the requirements of its instruments were judged: always, unless the answer is no |
| reassessment | Only on a check of the register against a snapshot of the standards, which is a record under work item id 0: the mode (preview or flag), the label, the snapshot the hub assessed against at that time, and one entry for each AISystem card: what was found (current, not affected, affected, registration changed, files changed, measures changed, attestation ended, no approval on record, not approved, cannot compare), why, the approval it was held against, what an assessment of it reads differently, and whether the card was sent back to New. Such a record ends as Checked or Failed |
| evaluation | Only on an evaluation run: its label, why it stopped when it ended without findings, and the register entry it judged when it named one in place of a card (the record is then under work item id 0). Such a run ends as Evaluated or Failed and can never reach Approved |
| stopped | Why a run of a card stopped short of a reviewer's decision, in one sentence, written in the same write as the state (12 Nov 2026): in DecisionRequired it waits for a person who must change the card, in Superseded it ended and is in front of nobody, and in Failed it did not end, because its work message failed on its last delivery (18 Nov 2026). The reason of a run that did not end names the kind of the error and never its text. Null on a run that went its whole way |
| workItemId, revision, phase, promptVersion, model | What ran |
| inputHash, standardsSnapshotId, contextHash, outputHash | Reproducibility; the context hash includes the guardrail results |
| binding | What an approval of this run binds to, fixed when the assessment ends: `registrationSha256` (the six registration fields as the judge read them), `evidenceSha256` (the evidence file), and `approvalHash` = hash(evidence file location, phase, evidence hash, prompt version, standards snapshot id, registration hash). Not on an evaluation run |
| decision | The decision a person made on this run: approved or rejected, who (`{id, name}`), when, the revision of the card the move was made at, the event that reported it, the approval hash, the kind of identity, and whether the card holds it. Who, when and the revision are read from the card, not from the event |
| requestedBy | `{id, name}` of who asked for the run, from the service hook |
| artefacts | The files a person attached to the card, as the assessment found them at the revision it assessed (essential outcome 4D; 11 Nov 2026): for each one the id of the attachment, the name, the size and the SHA-256 of the bytes the hub read, where the hub keeps its copy (the evidence store, `artefacts/` and the hash, write once), who attached it and when from the history of the card, and the comment beside it. A file the hub holds no copy of is named with the reason. The fingerprint of the list is part of the approval hash (`binding.artefactsSha256`), so a file added, replaced, renamed or taken away after the assessment voids an approval. Null on a run from before, and on an evaluation run |
| measures | The measures of the organization as the assessment held them against the results files of the card (essential outcome 6; 11 Nov 2026): the id of the catalog of measures, one outcome for each measure (the measure as it was defined, with the fingerprint of its definition; the result, one of met, not met, unable to determine and not applicable; the reason in a sentence; the value, the sample, the day it was measured and what produced it; the results file it came from with its hash and who attached it; the baseline, which is the value in the newest approved assessment of the system, the run it is from, and the change from it), each results file among the files of the card with what it holds or why it was not read, and the files of `measures/` that are not a measure. Worked out in code, without a model. A measure that is not met or cannot be determined is also a Finding work item. Null on a run from before, and on an evaluation run |
| attestations | The attestations among the files of the card (essential outcome 4D; 12 Nov 2026): a file whose name ends with `.attestation.json`, in which a person gives their word about one requirement. For each one: the requirement by its id with the version, the statement, the last day it holds, who attached the file and when and at which revision of the card, the finding it stands beside, and whether it counts or why not. Who attests is the person who attached the file, never a name in the file. An attestation counts while it names the system of the card, its requirement is the one the run judged, its last day has not passed and is at most 366 days after it was attached, and the registration is the one that stood when it was attached. No model reads it and it changes no result. Null on a run from before, and on an evaluation run |
| provided | Only on the record of a delivery of results, which is a record under work item id 0 (essential outcomes 2A and 6C; 12 Nov 2026): one results file a system sent through the results door, and what the hub did with it. The system, the label of the delivery, the name the file has on the card, its SHA-256 and its size, the id of the attachment the hub made, whether the file was on the card already, and why nothing was attached when nothing was. No number of the file. Such a record ends as Checked or Failed |
| citations | Input and standards references used; every one points at something in the context |
| guardrails | Input, tool call, tool response and output results |
| artifact | Wiki page id and version, work items created |
| evidence | Blob URIs by hash |
| correlationId, timings, tokens, cost | For the trace and the workbook |

Traceability (Cosmos, container `traceability`, from the change feed and the audit queue): requirement id to feature ids to story ids to task ids to pull request ids to pipeline run ids, plus the event timeline. One query answers "what shipped this requirement", "which requirement does this pull request serve" and "why is this run waiting".

Standards chunk (PostgreSQL): id, document, title, version, status (must equal `published` to be retrieved), scope, type (standard, guideline, principle), text, embedding, source URL, effective date.

## 5a. The AISystem object

AISystem work item (Azure DevOps, custom type in the same inherited process). It is live in the organization and exported to `process/gatehouse-process.export.json`.

| Field | Reference name | Required | Meaning |
|---|---|---|---|
| System owner | `Custom.GatehouseSystemOwner` | yes | The person accountable for the AI system (an identity) |
| Intended use | `Custom.GatehouseIntendedUse` | yes | What the system is for, in plain text |
| Risk tier | `Custom.GatehouseRiskTier` | yes | Pick list "Gatehouse Risk Tier": Level I, Level II, Level III, Level IV. These are the four impact levels of the Government of Canada Algorithmic Impact Assessment (canada.ca page, read 2 November 2026) |
| Frameworks | `Custom.GatehouseFrameworks` | yes | Text, values separated by semicolons. Azure DevOps has no multi select pick list, so the hub validates the values. This selects the standards scope for retrieval: the five instruments of the floor always, and beside them any instrument the card names that the pinned snapshot holds (11 Nov 2026; essential outcome 4B; spoke-design decision 32) |
| Last assessed snapshot | `Custom.GatehouseLastAssessedSnapshot` | no | The standards snapshot id of the last approved assessment. Written by the hub when it records an approval, compared when a new snapshot is published |

The five Gatehouse engine fields (Run ID, Phase, Approved By, Approved On, Artifact) are attached to AISystem too, so one engine serves both types. The hub writes them, with Last assessed snapshot, when it records an approval (10 Nov 2026): the run that was approved, who approved and when as the card itself records it, and the evidence file. The form has two groups: "AI system" and "Gatehouse run".

States, in the order Azure DevOps requires (state category in brackets): New (Proposed), Drafting (In progress), Rejected (In progress), Awaiting approval (Resolved), Approved (Completed). Rejected is In progress and not Removed, because Removed hides the item from boards. Note that on Requirement, Rejected is in the Proposed category. The difference is harmless today and is a follow up to align.

A change in the standards does not add a sixth state. The hub raises `ReassessmentRequired` and moves the system back to New.

Finding. The assessment writes one finding for each requirement it judges, on the run record and in the evidence file. A finding that needs a person (not met, partially met, unable to determine) is also a Finding work item, a child of the AISystem card (11 Nov 2026; spoke-design decision 27). The type is `process/finding.definition.json`: states New, In remediation, Resolved, Closed; fields for the run, the finding, the requirement, the instrument, the result and the confidence the assessment gave; and two fields for a reviewer, Reviewed Result and Override Reason, with a rule that a reviewed result needs a reason. The hub makes the work items when an assessment ends and closes the ones of an earlier assessment. When a person approves, the hub reads the reviewed results as they stood at the approval and records each one that differs from the assessment's as an override: who gave it, on which revision of the work item, and the fingerprint of the reason, never its text. **The type is made on the board by the process script, as one operator block; a board without it is assessed as before.** The finding schema, validated before publication:

| Field | Meaning |
|---|---|
| requirementId | The id of the requirement chunk in the standards knowledge base |
| standardsSnapshotId | The snapshot the requirement came from |
| evidence | The evidence items considered, by hash and name |
| result | One of: met, partially met, not met, not applicable, unable to determine. Nothing else is accepted |
| confidence | How sure the agent is (scale to decide) |
| citation | The requirement text and evidence passages used; every citation must point at something in the context |
| explanation | A human readable reason, so a reviewer can accept, reject or edit it |

## 6. Identity

See `architecture-identity.md`: three boxes (service managed identity, sign in app with federated credentials, user), the approval hash check before each phase, the pipeline identity, and the one inbound secret.

## 7. A phase, step by step

1. Service hook arrives at the Intake Function. Header value checked against Key Vault. Trigger rules from App Configuration say whether this type and state change means work. Redis says new or seen. Seen means stop.
2. The Function publishes `RequirementRequested` or `GateApproved` to `gatehouse-events` with subject `workitems/{id}/revisions/{rev}`.
3. `worker-sub` delivers to `gatehouse-work`; `audit-sub` delivers to `gatehouse-audit`. The hub takes the session for the work item.
4. The hub creates the run record (if not exists), copies the inputs to Blob, runs the input guardrails. On `GateApproved` it first recomputes the approval hash from the wiki page version and the previous run; a mismatch stops with a comment.
5. Readiness: the hub asks the readiness spoke whether the input is enough. Not enough means DecisionRequired: a comment listing what is missing, state back to New. Enough means continue, with assumptions and open questions listed first in the artifact.
6. Retrieval from pgvector with the application built filter. Empty result is a visible note in the artifact. Response cache checked by input hash and prompt version.
7. The phase spoke drafts. The hub validates the schema, checks every citation, runs the output guardrails, computes hashes.
8. Publication by the hub, in write order: the run record first, then the wiki page upsert by path with the page version, then child work items, then links, then the work item fields and state Awaiting approval, then a comment with the run id and what to review. A failure between writes leaves nothing an operator cannot find on retry.
9. The hub emits `DraftReady`. A person reads and sets Approved or Rejected. The next service hook starts phase plus one or ends the run.
10. The trace closes with the correlation id. The workbook shows it a minute later.

## 7a. An assessment run, and reassessment

An assessment run uses the same ten steps as section 7, with these differences:

1. The trigger is an AISystem entering Drafting (`AssessmentRequested`). The phase is the assessment phase, the same engine position as phase 1 of the Requirement flow.
2. Readiness checks that the required fields and enough evidence exist. If not, DecisionRequired: a comment says what is missing and the state goes back to New.
3. Retrieval is filtered by the `frameworks` field and by standards that have status `published`. The snapshot id of what was retrieved goes into the run record.
4. The assessment spoke returns one finding per requirement. On a snapshot whose chunks have reviewed roles (10 Nov 2026) that means: first one scope decision for each group of instruments that share scope clauses, does the instrument cover this system; the question is asked three times and an instrument is left out only when no vote says yes, because leaving one out hides its requirements; from assessment-v9 on the model does not make this decision itself: it says whether the system is of the kind the covering clauses describe and whether it is inside an exclusion, people mark which clauses are exclusions, and the application works out the answer; an instrument that does not cover the system gets one finding, not applicable, and none of its requirements is judged; from assessment-v11 on each scope clause is asked alone, every condition must hold and no exclusion may, and an instrument whose scope the registration leaves open is judged all the same, with one finding that says which fact is missing (11 Nov 2026); then only the chunks people marked to be judged, each with the detail attached to it and the definitions its text uses. Which instruments bind the organization is not decided by a run: the manifest says so. On a snapshot without roles every chunk is judged alone, as before. The hub validates the schema and the citations, then publishes in write order: the run record, the wiki page, one work item per finding, links, then the AISystem state Awaiting approval, then a comment.
5. A reviewer reads the findings on the card and moves it to Approved or Rejected. The hub checks the decision and records it (built 10 Nov 2026; spoke-design decision 21). The event is only a signal: the hub reads from the card itself which state it came from, who moved it and when. An approval counts when a person made it, from Awaiting approval, on the newest assessment of the card, the registration still gives the approval hash the run was bound to when it ended, and the standards the findings were made against still stand for this system (the pinned snapshot, or another one in which its assessment reads the same things). The same holds for the measures of the organization (11 Nov 2026; spoke-design decision 31): when a measure that is for the system was added, changed or retired while the assessment waited, the approval does not count and the card goes back to New. An edit of the registration between the assessment and the approval voids the approval: the hub takes the card back to New with a comment that says why, and a move to Drafting starts a new assessment. An approval in the wrong order is taken back to Awaiting approval. The hub never moves a card forward. A reviewer's point becomes an edit to the registration, or later an override of one finding with a reason (decision of 6 November); "approve as edited" is not built.
6. On an approval that counts the run becomes Approved with who, when and the approval hash, the timeline gets the entry, and the hub writes on the card, in one write with a comment: the snapshot id to Last assessed snapshot, the run id, Approved By, Approved On, the evidence file and the phase.

Reassessment (the hub side built 10 Nov 2026; spoke-design decision 22). A `ReassessmentRequired` event that carries a check of the register holds every AISystem card against one snapshot of the standards. The hub asks the board which systems there are. For each card in Approved it takes the approval it has on record, checks that the registration still gives the approval hash, and compares what an assessment of that system reads in the snapshot it was approved against and in the snapshot of the check: the judged clauses, their detail, their definitions and the scope clauses of the system's own instruments. A system is affected only when something its own assessment reads changed, and it is named with each line that changed. In the mode preview nothing is written on a card, so the effect of a new snapshot can be read before it is pinned. In the mode flag, which needs the snapshot to be the one the hub assesses against, each affected system goes back to New with a comment that names the changes, and a person starts the new assessment by moving the card to Drafting. The approval stays on record. This is outcome 1 (continuous alignment) in the plan. A check is asked for at the Intake (`POST /api/reassessments`, a Function key) and by pull request (`ops/reassessment.json`; docs/standards.md): a flag is locked to a preview that names the same systems.

Gatehouse is itself the first registered system. All registered systems in the register are invented (synthetic data only).

## 8. Slice 3: build and release

This is the build and release of Forebay, which stopped on 28 November 2026. History only.

Gatehouse does not write application code. For each approved task, the hub starts a GitHub Copilot cloud agent session on the `stacks` repository with the task, the design note and the repository conventions as the prompt, records the session id in the run record, and tracks the pull request the agent opens (the pull request names the work item with `AB#`, so Azure Boards shows it on the Task). Gate 4 is the human review of that pull request through GitHub branch protection. Copilot's cloud agent is available on all paid Copilot plans and can be started from the REST API, the GitHub MCP server, Azure Boards and Teams, which is why it fits the hub and the version 2 front door. The Stacks lab weekend gives the real application the tasks ship into. Gate 5 uses native Azure DevOps environment approvals; the release notes agent drafts from the stories.

## 9. Teams, version 2

Designed now, built later: conversation intake (a file or notes in a chat creates the Feature and the `RequirementRequested` event with requested_by set to the person); a proactive `DraftReady` message with an Adaptive Card whose action payload carries the approval hash; approve or reject from the card with decided_by recorded, a stale hash refused; status and reason questions answered from the run record through the MCP server; one sign in per person, tokens keyed per caller, never reused for another. The identity model already has the boxes for it.

## 10. Evaluation before a prompt goes live

Each agent has a golden set in the repo: synthetic inputs and the expected shape and content of the output, part written by hand and part generated. The Python runner scores groundedness, relevance and schema pass rate and uses an LLM as judge for content. The pipeline stage fails below the threshold. App Configuration points the hub at a prompt version only after that stage passed. One AI Red Teaming Agent run against the requirements agent before the demo, with findings in the repo.

What is built of this on 10 Nov 2026, for the assessment prompt. The golden set is the three invented systems in `register/` with their expected findings, and the scorer is `scripts/gatehouse_process/grade_assessment.py`. An evaluation run judges a card on a prompt version and a snapshot the request names, whatever is live, and never touches the card (section 3, and decision 15 of `docs/spoke-design.md`). Two doors on the Intake serve it, each behind its own Function key:

* `POST /api/evaluations` with `{workItemId, promptVersion, snapshotId, label, requestedBy}`, or with `entry` in place of `workItemId` for a register entry that is not on the board (11 Nov 2026; the run is then read at work item id 0). It checks every part, publishes the event and answers 202 with the run id. The id is the hub's own formula, so the caller can read the run with it. A label already used is a replay and adds nothing.
* `GET /api/runs/{workItemId}/{runId}` answers the run record as the hub stored it: state, prompt version, snapshot, each finding with its requirement, evidence, result and confidence, and where the evidence file is. With `?evidence=true` it answers the evidence file. It is read only. It follows the evidence location of a record only when that location is an evidence file in an evidence container.

* `GET /api/systems/{workItemId}/assessment` answers the latest assessment of one system the same way, for a caller that knows the system and not the run (11 Nov 2026): the newest run of that work item that is not an evaluation run, in whatever state it is. With `?approved=true` it is the newest one a person approved. With `?evidence=true` it answers that run's evidence file. A system without such an assessment is a 404 that says so.

The two read doors are the interface another system reads an assessment through (essential outcome 2A): the findings, the snapshot, the prompt version, the Finding work items, and the decision of the reviewer with who decided, when, on which content, and each finding the reviewer gave another result. The decision is on the run record since 10 November, so the door answers who approved. The pipeline reads through it by pull request (`ops/read.json`, workflow `read`), the way another system would. Each read by the pipeline first knocks once with no key at all and is red when the door answers that call (11 Nov 2026). Since 18 Nov 2026 a caller also signs in with Microsoft Entra ID and must be on the list of the organization (`docs/data-control-design.md`, decision 19). Limits today: the pipeline is the one caller on that list, and every caller on it may use every door it has the key of. The record of an approval stays when the registration or the standards change afterwards; whether it still covers the system is the state of the card, which the door does not read. Not built: Foundry evaluations and an LLM as judge of content.

One door takes information about a system from the system itself (essential outcomes 2A and 6C; 12 Nov 2026): `POST /api/results`, the results door. The pipeline that measures a system sends a results file, the same file a person can attach to the card with a name that ends with `.measures.json`. The door reads it with the reader of the hub and refuses what does not fit, with the reason. Content never rides in an event, so the door keeps the file in its own store, the container `deliveries`, where a document leaves by itself after seven days, and publishes a `ResultsProvided` event that names the file by its label, its name on the card, its hash and its size (the Claim Check pattern). The hub fetches the file, holds it against what the event names and against the hash, reads it again, and attaches it to the card with a comment that says it came through the door, what the sender calls itself and the label of the delivery. The record of the delivery lives under work item id 0. The same content has the same name, so it is on a card once. A card holds at most 20 files from the door. The next assessment collects and evaluates the file like one a person attached, and says that a system sent it. A file on a card is part of what an approval is bound to, so results that arrive after an approval void it at the next check of the register. The pipeline of this repository sends the results of Gatehouse itself this way, by pull request (`ops/results.json`, workflow `results`). Limits today: the caller holds a Function key and not an Entra sign in, so the sender is a note and not a proven identity, and a holder of the key can send for any system. The design is `docs/evidence-and-measures-design.md`, section 4.10.

The interfaces are written down in open formats (essential outcome 2C; 11 Nov 2026), in the folder `interfaces/`: `openapi.json` describes every door of the Intake in OpenAPI 3.1, with the record of a run, the evidence file and the report of the indexer as JSON Schema 2020-12, and `events/gatehouse-event.schema.json` describes one event on the topic, a CloudEvents 1.0 envelope. `interfaces/README.md` says how another system reads an assessment and follows the events. The files are held true three ways. Tests hold them against the code on every pull request: every door with its verb, path, switches and guard against the source of the Intake, every name in a run record with its kind and whether it may be null or absent against the record types by reflection, every list of words against the constants, and the events and answers the code builds against the schemas. CI holds both files against the standard validators. And each read of the live prototype by the pipeline holds the record it gets against `RunRecord` and is red when they differ (`ops/run_read.py`, `ops/interface_check.py`).

## 11. What stays out of version 1 on purpose

Teams, a custom dashboard, multi tenant anything, Jira and Confluence connectors, SharePoint indexing, an agent that merges its own pull request.

## 12. Repository layout

```
gatehouse/
  README.md
  docs/              charter, architecture, identity, plan, AI-500 coverage, lessons, decisions, ADRs
  infra/             Bicep, one file per step, deploy.md
  src/
    Gatehouse.Core/        contracts, schemas, run record, state machine, hashes
    Gatehouse.Agents/      Agent Framework spokes, prompts with versions, golden sets
    Gatehouse.Hub/         the Worker Container App
    Gatehouse.Intake/      the Intake Function, stale gate timer, standards indexer
    Gatehouse.Mcp/         the MCP server Function (designed, not built)
    Gatehouse.DevOps/      Azure DevOps client: work items, wiki, links, service hooks
  tests/             unit tests per project, real fixtures with content replaced, evaluation (Python)
  interfaces/        the published interfaces: openapi.json (the doors of the Intake) and events/gatehouse-event.schema.json
  process/           aisystem.definition.json (the AISystem type as data), the exported inherited process, the service hook definitions
  scripts/           gatehouse_process (apply the AISystem type, export the process), teardown, seed standards, seed demo requirements, release by pin

stacks/              a second GitHub repository: the demo application the coding agent works on
```

## 13. Naming

Resource group `gatehousedev`. Resources prefixed gatehouse with the service after it: `gatehouseid`, `gatehouselogs`, `gatehouseai` (App Insights is `gatehouseinsights`), `gatehousekv`, `gatehouseappcfg`, `gatehousecosmos`, `gatehousesb`, `gatehouseeg`, `gatehousest` (storage), `gatehouseenv`, `gatehouseacr`, `gatehouseredis`, `gatehousepg`. Key Vault and ACR names are global; if taken, add a short suffix and record it in decisions.md.

# Gatehouse in plain words

Written 2 November 2026, updated 5 November 2026. This page explains Gatehouse without technical words. The technical version is `Gatehouse_architecture.md`. Every name here is invented for the project: the library, the patrons and the AI systems in the register are not real.

## Start here if you are new

Read this page top to bottom, then in this order:

1. The system map, an interactive page with the Azure setup as a clickable diagram and the user journey in six steps. Ask Qussai to share it with you.
2. `docs/solicitation.md`, the competition's facts: dates, money, scoring, every claim with its source.
3. `docs/proposal.md`, who writes what, and the plan to score points question by question.
4. `docs/decisions.md`, every decision with its date and reason. This is the project's memory. When you wonder why something is the way it is, the answer is here.
5. `docs/Gatehouse_architecture.md`, the technical design.

How we work: every change goes by pull request, even documentation. Nothing from any client or employer ever enters this repository. All data is invented. Decisions are logged the day they happen. If you work with Claude on this repository, it reads these same files, so you can ask it anything this page makes you curious about.

## What Gatehouse is

Gatehouse is a tool that helps an organization check that its AI systems follow the rules. A person writes down an AI system in Azure DevOps (a work tracking website from Microsoft). An AI agent reads the rules and the evidence and writes a draft report. A person reads the draft and says yes or no. Nothing moves forward until a person says yes.

Everything is written down: what the agent read, what it wrote, who approved, and when. So later anyone can ask "why did we approve this?" and get an answer.

## Why we are building it now

The Government of Canada (Shared Services Canada) asked for tools that give visibility, traceability and compliance control over AI decisions. The programme is Innovative Solutions Canada. The proposal closes on 22 December 2026 at 14:00 Eastern. There is a checkpoint on 14 November: if the prototype is not in sight, we stop. This is the stop rule.

## What the competition asks, in simple words

Shared Services Canada wants a tool that:

* keeps a register of a department's AI systems
* checks each system against the government's AI rules, with five named documents as the minimum rule book
* writes each check result in plain language: which rule, what evidence, one of five results, how certain
* puts a person in charge: a human approves, rejects or edits every AI drafted result
* keeps a permanent record of everything, with proof nothing was changed afterwards
* notices when the rules change and flags every system checked under the old rules
* keeps the data in the department's own hands with proper access control
* connects through open standards
* can also assess the risk of the AI system's own data and outputs

Extra points for Canadian cloud, both official languages, serving several organizations, and reports and alerts.

One proposal wins. Four questions are pass or fail, the rest are scored out of 130 and 65 is the floor. Everything goes into a web form by 22 December at 14:00 Eastern.

## How Gatehouse answers each ask

| They ask | We answer with | Status |
|---|---|---|
| A register | One AISystem card per system on the board; cards 4, 5 and 6 exist | Runs today |
| Checks against the five documents | The knowledge base: those five documents cut into 136 requirements, each linked to its exact clause | Runs today |
| Plain language results with certainty | The finding: requirement, evidence quoted from the card, one of the five results, a confidence level, a citation | This week's build |
| A person in charge | The gate: the AI drafts, the card waits in Awaiting approval, a person decides, the approval is sealed with a fingerprint | Built on 10 November; the first live approval is still to do |
| A permanent record | The timeline: one entry per event, written so replays cannot double history, plus exact copies of inputs kept by fingerprint | Runs today, proven |
| Notice rule changes | Every check is stamped with a snapshot of the rule book; with a new snapshot, every approved system whose check would read something else is named with what changed and sent back for a new check | Stamping runs today. The comparison and the flag are built in the hub on 10 November; the first live check is still to do |
| Data in the department's hands | Deployed inside the client's own Azure tenant in Canada, Entra ID sign in only, no passwords anywhere | Runs today |
| Open standards | The doors written in OpenAPI, the events as CloudEvents, every shape in JSON Schema, all in the folder `interfaces/`. Tests hold the files against the code | Written and tested on 11 November |
| Risk of the AI system's own data and outputs | Our one true gap, proposed as the funded Phase 2 research on the same engine | Phase 2 |

## The pieces a business reader counts

Eleven components: the registry, the policy library, the assessment engine, the change watcher, the reviewer gate, the audit log, dashboards (light in the prototype), alerts (light in the prototype), open interfaces, security and data control, and the risk monitor (Phase 2 only). The first ten exist, run, or land this week; the risk monitor is the funded work.

## The program's phases

* Phase 1, proof of feasibility: a small study contract. This challenge skips it on purpose; it accepts only solutions already validated at TRL 5 or above.
* Phase 2, prototype development: the contract we are bidding for, up to 20 months to deliver a working prototype. One award.
* Pathway to commercialization: after Phase 2, federal departments may buy the proven product without a new competition.

## The engine and the two kinds of card

Think of a factory with one machine and two kinds of parts.

* The **machine (the engine)** is the same every time. It takes a card, runs the steps, asks for approval, and keeps the record.
* The **card** is what we put into the machine. Each kind of card is a "work item type" in Azure DevOps.

| Card | What it is | When |
|---|---|---|
| **AISystem** | One AI system that needs checking. It has an owner, an intended use, a risk level and a list of rules to check against | First. This is what the bid needs |
| **Requirement** | One software requirement that becomes stories, design, code and a release | Not built: Forebay, which was to do it, stopped on 28 November 2026 (`archive/forebay/plan.md`) |

The AISystem card is the first one because the bid is about AI governance. The Requirement card comes after. The machine does not change, only the card and the agent.

## A day in the life of an AISystem card

```mermaid
flowchart LR
    A["Person creates<br/>an AISystem card<br/>(state: New)"] --> B["Person moves it to<br/>Drafting"]
    B --> C["Gatehouse reads the rules<br/>and the evidence"]
    C --> D["Agent writes one finding<br/>per rule, with proof"]
    D --> E["Card moves to<br/>Awaiting approval"]
    E --> F{"Reviewer<br/>decides"}
    F -->|Yes| G["Approved"]
    F -->|No| H["Rejected"]
    H --> B
    G --> I["Rules change?<br/>Card goes back to New<br/>for a new check"]
    I --> B
```

The steps in words:

1. **New.** A person creates the card. They fill in: who owns the system, what it is for, its risk level (Level I to Level IV, from the Government's Algorithmic Impact Assessment), and which rule books apply.
2. **Drafting.** The person moves the card to Drafting. This is the "please check this" button.
3. **The check.** Gatehouse finds the rules that apply and reads the evidence attached to the card. The agent writes one finding for each rule.
4. **A finding** says: which rule, what evidence was used, the result, how sure the agent is, and where the words came from. The result can only be one of five: met, partially met, not met, not applicable, unable to determine.
5. **Awaiting approval.** The card waits. The agent cannot move it. Only a person can. Each finding that needs a person (not met, partially met, unable to determine) is now a small card of its own under the system's card, a Finding card. It has an owner and a state, so the work it asks for can be followed.
6. **Approved or Rejected.** The reviewer reads the findings and decides. A reviewer who knows that one of these findings is wrong can give it another result on its Finding card, with a reason. Gatehouse checks the decision and records who approved, when, and the fingerprint of what they approved. It also records each finding the reviewer changed: who changed it, from which result to which, and a fingerprint of the reason. The reason itself stays on the Finding card and is never sent to the AI. If the registration was edited after the check, the approval does not count: Gatehouse moves the card back and says why. After a rejection, a person edits the registration and moves the card to Drafting again.
   A person can also give their word on one rule: an attestation. It is a small file on the card that names the system and the rule, says what the person stands behind, and names the last day it holds. Gatehouse records who attached it, by their sign in, and shows it beside the finding of that rule. The AI never reads it, and it changes no result by itself. A reviewer who accepts it changes the result of the finding, with a reason. An attestation stops counting when its last day has passed, when the registration is edited, or when the wording of the rule changes. Then the person attaches it again.
   A system can also show numbers. The organization writes down its measures, each with a threshold: for example, accuracy on a test set of at least 90 percent. The owner of a system attaches a small file with what was measured. Or the pipeline that measures the system sends that file to Gatehouse itself, through a door made for it. Gatehouse compares each number with its threshold in plain code, without the AI, and shows the result with the findings. A file a pipeline sent is marked as sent by a system, not by a person. When new numbers arrive after an approval, the approval no longer covers the card, and a person looks again.
7. **Rules change.** When the rule books are updated, Gatehouse compares, for each approved system, what its check read in the old rule book and what it would read in the new one. A system goes back to New only when something its own check reads has changed, with a comment that names each change. A person then starts the new check. This is how the checks stay current.

## The pieces, in one picture

```mermaid
flowchart TB
    P["Person in Azure DevOps"] --> IN["Intake<br/>receives the change"]
    IN --> EV["Event Grid<br/>announces what happened"]
    EV --> Q["Service Bus<br/>one queue of work,<br/>one queue for the audit trail"]
    Q --> HUB["Worker (the hub)<br/>runs the steps<br/>and is the only one who writes"]
    HUB --> AG["Agents (the spokes)<br/>read and draft, never write"]
    AG --> KB["Rules library<br/>(PostgreSQL)"]
    HUB --> REC["Run record (Cosmos)<br/>and evidence store (Blob)"]
    HUB --> P
```

In words: a change in Azure DevOps is announced as an event. The event goes into a queue. The hub takes the work, asks the agents for a draft, and writes the result back to Azure DevOps. The agents only think. The hub does all the writing, so every change passes the same checks and leaves the same record.

## The rules of the product

1. The agent never moves a card past a gate. People do.
2. Every draft says what it was based on, with references.
3. Every run can be repeated: same input, same prompt, same rule book version, same output.
4. In version 1 there is no new screen. Azure DevOps is the screen.

## If two rule books disagree

Mostly they do not; they sit at different levels. The Directive is mandatory rules, the Policy is broad, the Strategy and the ethics guide are direction. The usual case is one being stricter than another. Either way, Gatehouse never reconciles documents on its own. Each requirement is assessed against its own clause, conflicting findings appear side by side with their citations, and the human reviewer owns the call. The tool surfaces tension; it never hides it.

## How sure the engine is (confidence)

Three levels, high, medium and low, set by written rules: high when the requirement clearly applies and the evidence quotes the card directly, medium when the card only partly covers it, low when the card is silent, which pairs naturally with the result unable to determine. The proof the scale is honest is a calibration test: the correct answers for our three sample systems were written before the engine existed, and a wrong finding marked high confidence fails the build. Phase 2 replaces self report with measured signals, such as whether two independent runs agree.

## What competitors will likely build

Four shapes: a standalone governance portal with questionnaires, a configured GRC product such as Purview or ServiceNow, a policy chatbot over the documents, or a model testing bench that grades the AI system itself. All four make governance a separate destination. Gatehouse's bet is the opposite: governance inside the tools where work already happens, evidence quoted and cited instead of self reported questionnaires, a sealed human gate, and a living rule book that flags everyone when it changes.

## What is built and what is not

| Item | Status on 5 November 2026 |
|---|---|
| Azure foundation (the Bicep files) | Deployed, sixteen resources plus the Postgres server |
| AISystem card with its fields, five states and form | Live; cards 4, 5 and 6 registered with invented systems and written expected findings |
| The chain from a card move to a run record | Live and proven on a real card, zero lost messages |
| The audit timeline | Live and proven |
| The knowledge base (rules library) | Filled: 136 requirements from the five documents, snapshot stamped |
| The assessment engine (the spoke) | In build this week |
| The reviewer gate with the sealed approval | Built on 10 November; the first live approval is still to do |
| Rule change flagging | Built in the hub on 10 November; the first live check is still to do |
| Finding cards (one for each finding that needs a person) and the reviewer's own result | Built in the hub on 11 November. The card type is made on the board by one operator block; the first live run is still to do |
| Read doors for another system (the latest assessment of a system, one run, its evidence file) | Live and proven on 11 November: the pipeline read cards 4, 5 and 6 through them |
| The published interfaces (`interfaces/`: OpenAPI for the doors, CloudEvents and JSON Schema for the events) | Written on 11 November. Tests hold them against the code, and every read of the live prototype holds the record against them |
| Requirement card, backlog, design, build and release flow | Stopped on 28 November 2026 with Forebay (`archive/forebay/plan.md`). Its gate 1 engine is reused by the intake (`docs/intake/plan.md`) |
| Stacks (the sample library card application) | Stopped with Forebay |
| Website, Teams | Version 2, after 22 December |

## Words you will see

| Word | Meaning |
|---|---|
| Azure DevOps | The Microsoft website where the cards live (Boards), and where the pages and the pipelines live |
| Work item or card | One record in Azure DevOps, like an index card with fields and a state |
| Work item type | The kind of card: AISystem, Requirement, Bug and so on |
| Process | The set of card types and rules for a project. Ours is called Gatehouse |
| State | Where the card is in its life: New, Drafting, Awaiting approval, Approved, Rejected |
| Gate | A point where a person must say yes before anything moves on |
| Hub and spoke | One central worker (hub) that calls helpers (spokes). Only the hub writes |
| Agent | A program that uses an AI model to read and draft |
| Finding | The agent's answer for one rule: result, evidence, confidence, source |
| Finding card | A card under the system's card for one finding that needs a person. It has an owner and a state |
| Reviewed result | The result a reviewer gives a finding in place of the agent's, with a reason. The approval then covers the finding with that result |
| Evidence | The documents attached to prove how a system works |
| Attestation | The word of a named person about one rule, for one system, until a day. A file on the card whose name ends with `.attestation.json`. The person is the one who attached it |
| Measure | A number the organization wants to know about a system, with a threshold it must reach or must not pass |
| Results file | What was measured for a system on a day. A file on the card whose name ends with `.measures.json` |
| Results door | The address the pipeline of a system sends its results file to. Gatehouse puts the file on the card and says that a system sent it |
| Standards or rule book | The public Government of Canada texts the systems are checked against, for example the Directive on Automated Decision-Making |
| Snapshot | A saved version of the rule books at one moment. Each check says which snapshot it used |
| Run record | The saved log of one check: what was read, written, by which prompt, and who approved |
| Approval hash | A fingerprint of exactly what the reviewer saw: the findings and the registration. An approval counts only for that content |
| Event | A short message saying something happened ("this card moved to Drafting") |
| Queue | A waiting line for work |
| Bicep | The files that describe the Azure resources, so they can be created and removed with one command |
| Synthetic data | Invented data. We use only this |
| Clean room | Nothing from any client or employer enters the project |

## Two things still open

* The exact scale for confidence in a finding: the proposal on the table is three levels with written rules and a calibration test; it gets decided and logged with the spoke build.
* The Finding card type is defined in the repository. It is made on the board by one operator block, and then the first live run proves it.
* The process scripts stayed in Python; they are tested in CI on every pull request.

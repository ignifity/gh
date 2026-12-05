# Gatehouse interfaces

What another system needs to work with Gatehouse, written down in open formats. Nothing here is a format of our own: the doors are described in OpenAPI, the events are CloudEvents, and every shape is JSON Schema.

| File | What it describes | Standard |
| --- | --- | --- |
| `openapi.json` | The HTTP doors of the Intake Function: what each takes, what it answers, and the record of a run | OpenAPI 3.1, with JSON Schema 2020-12 inside |
| `events/gatehouse-event.schema.json` | One event on the Event Grid topic | CloudEvents 1.0 in JSON, described in JSON Schema 2020-12 |

The files are not written by hand and then forgotten. Tests hold them against the code on every pull request, and every read of the live prototype by the pipeline holds the record it gets against `openapi.json`. See "How the files are kept true" below.

## Read an assessment

Two doors read. Both only read, and both answer the record of a run as the hub stored it (the schema `RunRecord`).

| Door | What it answers |
| --- | --- |
| `GET /api/systems/{workItemId}/assessment` | The latest assessment of one system: the newest run of its work item that is not an evaluation run. The newest is the run of the latest sending of the card, the one that was started at the highest revision of the card, whenever its record was made. With `?approved=true`, the newest one a person approved |
| `GET /api/runs/{workItemId}/{runId}` | One run by its id. Work item id 0 holds the checks of the register, the runs of register entries, the records of deletions and the records of deliveries of results. The id of the run of a card is `run-` and the first 16 hexadecimal signs of the SHA-256 of four parts joined by bars: the work item, the revision of the card the run was started at, the phase (1 for the assessment of a system) and the prompt version, as in `3\|25\|1\|assessment-v11`. So a reader that knows them asks for a run that is not the latest: one that a newer assessment replaced, or one that ended in front of nobody. The pipeline does (`ops/run_read.py`) |

With `?evidence=true` either door answers the evidence file of the run (the schema `EvidenceFile`): the registration as it was read, each requirement word for word, each finding, and what the input guardrail said. For a run that drafted a registration the file is another one (the schema `DraftEvidenceFile`, from version 0.21.0): the source of the test set as the hub read it, with its text, the hash of its file and of its text, its kind and whether its text is held as paragraphs (`wrapped`, true for a PDF); the version and the hash of the checklist; the answer of the model sign for sign, the same answer as a draft, how many fields it gives as stated, what code found in it, and what the draft still lacks for a card (`lacksForACard`, null when code found a problem). When code refused a quote because the source does not hold it, and the prompt holds a second ask, the model is asked once more: the file then holds the first answer under `firstAnswer`, with what code found in it, and under `secondAsk` whether the second answer was taken, and why not in one fixed sentence chosen by code. `answer` is always the answer that stands. The second answer is taken when it is in the schema and neither answer names a key twice. Then code writes the answer that stands: the first answer, with the quotes of the fields that had a refused quote taken from the second, and every other word of the first. A quote is taken only where the same field of the second answer has the same status and the same text as in the first, and some quote: `notMended` names the refused fields that kept their first quotes. `secondAsk` also holds the second answer as the model wrote it (`answerText`), and `changedElsewhere` says whether it differed from the first anywhere else, which code ignored.

A record holds, for one assessment:

* the findings, one for each requirement: the requirement, where to read it, the result (one of five), the evidence, the confidence and the reason;
* the scope decisions: which instruments cover the system, and how each scope clause was answered;
* the snapshot of the standards and the prompt version the run was judged with;
* the approval binding: the fingerprints an approval is tied to;
* the decision of the reviewer: who, when, at which revision of the card, and each finding the reviewer gave another result. The reason of a reviewer stays in Azure DevOps. The record keeps its fingerprint, never its text;
* the Finding work items the run made on the board;
* the files a person attached to the card (`artefacts`, from version 0.2.0): for each one its name, its size, the SHA-256 of its content, who attached it and when, and where the hub keeps its copy, or why it keeps none;
* the measures of the organization (`measures`, from version 0.3.0): which catalog of measures the hub held, and for each measure the threshold, the result, the value it rests on, the results file the value came from and who attached it. The hub works them out in code, without a model. Each one also says its baseline, the value in the newest approved assessment of the system, and how far the value moved from it;
* the attestations among those files (`attestations`, from version 0.7.0): for each one the requirement it is about, what the person attests to, the last day it holds, who attached the file and when, the finding it stands beside, and whether it counts, or why it does not. An attestation is the word of a person. No model reads it and it changes no result;
* which files the judge read as evidence (from version 0.11.0): on each file `read` and, when it was not read, `notRead` with the reason. On each finding that was judged with files, `quotedFrom`: the registration, or a file with the start of the hash of its content. The hub works that out from the texts. The model is never asked which file it read. On an evaluation run, `files` of `evaluation` names the files of the register entry. The evidence file names the files the judge was given under `filesRead`. All of these are absent or null on a record from before, and on a run whose prompt reads no file;
* a Word file and a PDF file among those files (from version 0.16.0): until then the judge read text files only. The hub takes the text out of a Word file (.docx) and of a PDF file, whole or not at all, and `notRead` says why when it does not: the file is protected, it is damaged, it holds text a person who opens it does not see, or it holds no text, as a scan. The evidence file keeps the text of each file the judge was given, word for word, under `fileTexts`, with the count of its characters and the SHA-256 of the text. For a Word file and a PDF file that text stands nowhere else;
* which judge an evaluation run was asked of (from version 0.12.0): `judge` of `evaluation`, the name the configuration of the hub gives a model deployment, when the request named one. A request names a judge to have a run judged by another deployment than the one the hub serves with, for example one that processes in Canada. The `model` of a record is the deployment that judged, for every run. A run that names a judge the hub does not know ends with the reason, and its record names no model;
* which quotes are not word for word (from version 0.14.0): on each finding `notWordForWord`, the quoted passages of its evidence that are the words of no source, neither the registration, nor a file that was read, nor the requirement. The hub works that out from the texts, at every confidence, and changes no result for it. A reviewer holds such a quote against its source before deciding;
* on the record of the check of the register that the daily timer asked for (`watch` of `reassessment`, from version 0.13.0): what the timer saw when it held the official pages against what is published. Whether the pages give what is published, the snapshot a publish would make now, how many chunks the pages give, and each document that differs, with how many requirements a publish would add and retire and how many of them changed. Or why the pages could not be held, and then nothing is taken as unchanged. Names and counts, and no text of a page. The record of a check that a caller asked for holds no watch;
* the commit of the code that made it (`hubCommit`, from version 0.4.0): the commit of the repository the image of the hub was built from;
* on the record of a deletion (`deletion`, from version 0.5.0): which run records the hub held on one system, by id, state and date, whether each was deleted, the fingerprint of the list, and where the evidence files are that stay. Nothing of what the records held;
* why the run stopped short of a decision (`stopped`, from version 0.9.0): one sentence on a run that waits for a person who must change the card, or that ended and is in front of nobody. A reader that finds another state than it expected finds the reason beside it, and does not need the card or the timeline for it. A run of a card that did not end says why there too, in the state `Failed` (from version 0.17.0): the hub tried the assessment as often as the queue delivers its message, the last try failed too, and nothing tries it again. The sentence says how many tries there were and what kind of error the last one met, a call to the model that judges with its HTTP status or the name of the kind of the error, and never the text of the error. The card of such a run has a comment of the hub that says the same and what starts a new assessment. An evaluation run that did not end says so in `stopped` of `evaluation`, as it says every other reason;
* on the record of a delivery of results (`provided`, from version 0.8.0): the system, the label of the delivery, the name the file has on the card, its hash and its size, and what the hub did: the attachment it made, or that the file was on the card already, or why nothing was attached. No number of the file;
* where the evidence file is.

A person is always an id and a display name. A record never holds an email.

An example, with the key in a variable and never in a file:

```
curl -H "x-functions-key: $GATEHOUSE_KEY" "https://$GATEHOUSE_HOST/api/systems/4/assessment?approved=true"
```

## Ask for work

| Door | What it does |
| --- | --- |
| `POST /api/evaluations` | Asks for an evaluation run: a card or a register entry judged on a named prompt version and snapshot. It may name the judge the run is asked of (`judge`, from version 0.12.0). It writes a record and an evidence file and never touches a card. From version 0.21.0 the same door also takes a request for a draft registration of the intake: `source`, the name of a source of the test set that ships with the hub, without the ending of its file, `promptVersion`, a prompt of the intake, and `label`. Such a request names no work item, no register entry and no snapshot. The hub drafts the registration of an AI system from that source, keeps the draft and what code found in it in an evidence file, and writes on no card of the board. The record is read under work item id 0, and it names the source in `entry` of `evaluation` |
| `POST /api/reassessments` | Asks the hub to hold the whole register against one snapshot of the standards, and to say which systems must be assessed again and why. The door takes no label that begins with `timer/` and no `requestedBy` that is the name of the daily timer: those belong to the timer, which asks through no door |
| `POST /api/deletions` | Asks the hub to name the run records it holds on one system, or to delete the ones a preview named. A delete carries the fingerprint of that preview. The door reads and deletes nothing itself |
| `POST /api/index-standards` | Runs the standards indexer. A dry run by default, a publish with `?publish=true`. It answers one report for each instrument (the schema `IndexReport`). An instrument that the organization retired is in the report with the day, the reason and what took its place (`RetiredOn`, `RetiredWhy`, `ReplacedBy`, from version 0.10.0), and with every requirement of it that a publish retires |
| `POST /api/servicehook` | Where Azure DevOps reports that a work item changed. It is for Azure DevOps service hooks and for nothing else |

Each of the first three answers 202 with the id of the run and the path to read it at.

## What starts by itself

One Function of the Intake is no door: `DailyWatch`, a timer of the Functions host, every day at 09:30 UTC (`docs/spoke-design.md`, decision 47). It takes no call and has no key, so the OpenAPI file does not name it. It holds the official pages against what is published, with a dry run of the indexer, and asks the hub for a preview of the register against the snapshot the hub is pinned to. It publishes nothing, sends no card back and moves no pin.

A reader finds the record of a day without asking a door for its id. The id of the record of a check is `run-` and the first 16 hexadecimal signs of the SHA-256 of the text `reassessment|` followed by a fingerprint. The fingerprint is the SHA-256, in hexadecimal, of three parts, each written as its length, a colon, the part and a line feed: the snapshot the hub is pinned to, the word `preview`, and the label of the day, `timer/` and the day as in `timer/2026-11-14`. For the snapshot `snap-0dc5fea249299ab9` and that day the id is `run-bd3f1bec244112f3`. The record is read at `GET /api/runs/0/{runId}`, and the pipeline does so every day (`ops/run_reassessment.py`).

## Send the results of a system

A system that is measured by its own pipeline sends what it measured. This is the one door that takes information about a system from the system itself.

| Door | What it does |
| --- | --- |
| `POST /api/results` | Takes one results file for one system. The hub attaches it to the card of the system, and the next assessment holds it against the measures of the organization |

The body names the system, gives the delivery a label, and holds the file (the schemas `ResultsAsk` and `MeasuresFile`):

```
{
  "workItemId": 3,
  "label": "nightly-2026-11-12",
  "results": {
    "measuredOn": "2026-11-11",
    "producedBy": "The evaluation batches of 11 November",
    "results": [
      { "measure": "gatehouse-wrong-findings", "value": 10.1, "sample": 525 }
    ]
  },
  "requestedBy": "the evaluation pipeline of Gatehouse"
}
```

```
curl -X POST -H "x-functions-key: $GATEHOUSE_RESULTS_KEY" -H "Content-Type: application/json" --data @delivery.json "https://$GATEHOUSE_HOST/api/results"
```

What to know:

* The file is the same file a person can attach to a card with a name that ends with `.measures.json`. A file that does not fit the shape is refused at the door, 400, with the reason. The file may be 32,768 characters long.
* The door answers 202 with the id of the record of the delivery, the name the file gets on the card and the SHA-256 of the file as it arrived. The sender can hold that hash against its own. The record is read at `GET /api/runs/0/{runId}`.
* The name on the card is `door-`, the day the numbers were measured, the first twelve signs of the hash, and `.measures.json`. So the same file is on a card once, whatever was sent twice.
* Every delivery has a label, as the run of the pipeline that sends it. The same delivery twice is one record. The same file under a new label is a new delivery, and its record says that the file was on the card already.
* The card says beside the file that it came through this door, what the sender calls itself, and the label. The sender held a key. It is a system and not a signed in person, and no record says otherwise.
* A file on a card is part of what an approval is bound to. Results that arrive after an approval void it at the next check of the register: new numbers mean a new assessment and a new approval by a person.
* A card holds at most 20 files from this door. After that a delivery is refused until a person takes old ones away.
* The door writes nothing on the board. It keeps the file for the hub, for 7 days at most, and publishes an event that names it. The hub, the only writer on the board, attaches the file.

## Who may call

Every door but the service hook takes a Function key, in the `x-functions-key` header. The organization that runs Gatehouse holds the keys and gives one to a system it wants to let in. The service hook takes the shared value Azure DevOps sends in the `X-Gatehouse-Hook` header. An organization can also ask a caller to sign in with Microsoft Entra ID beside the key: the next section says how. The prototype asks for it since 18 November 2026.

Every read is on the timeline. A read door that gives a run record or an evidence file first puts one entry on the timeline of the work item: which run, through which door, when, and who the caller says it is. The caller says so in the header `X-Gatehouse-Caller`, and the pipeline does at every call. It is a note and not a proven identity, at a door that takes a key alone. At a door that asks for a sign in, the entry also holds who signed in. One entry stands for the reads of one run by one caller through one door in one hour. A read that cannot be put on the timeline is answered 503 and gives nothing.

Before every read, the pipeline knocks once with no key at all. The door must refuse that call, and the read is red when the door answers it (`ops/run_read.py`). It knocks the same way before it asks for a deletion and before it sends results (`ops/run_deletion.py`, `ops/run_results.py`).

The key of the results door lets its holder send results for any system. The organization gives it to the pipelines it trusts. One identity for one system, which may send only for its own card, is not built: the sign in of the next section says who sent a file, and does not hold a sender to one system.

## Sign in at a door

Every door but the service hook opens with a Function key. An organization can also ask a caller to sign in with Microsoft Entra ID beside the key (from version 0.15.0). The prototype asks for it since 18 November 2026: its operator turned it on with nobody on the list, the door refused a caller with a token that is not on the list, and the pipeline of the repository is the one caller since (`docs/evidence/2026-11-18-a-sign-in-at-the-doors`).

* Where it is on, a call carries two things: the key of the door in `x-functions-key`, and a token for the application of the doors in `Authorization: Bearer`. The platform holds the token against the tenant, the application and a list of callers before the door runs.
* A call with no token is answered 401. A call of an identity that is not on the list is answered 403.
* A caller does not need to be told whether a door asks for it. It reads the settings of the built-in authentication of the Function app from Azure Resource Manager, without their secrets, and asks for a token for the application the settings name. `ops/door_sign_in.py` does that for every script of the pipeline.
* Who signed in is written with what was asked for: on the event, on the record and on the timeline, in the place of the id of who asked (`requestedBy.id` on a record, `requested_by.id` on an event), as the word `principal` and twelve signs. The signs are the first twelve hexadecimal signs of the SHA-256 of the object id of the identity in small letters. The data rules name each caller with the same signs (`rules/data-rules.json`, `access.signIn`), so an entry leads to a name, and no object id is in any of them.
* The door of the service hook stays outside. Azure DevOps sends no token, and that door holds every call to the secret value of one header.

## Follow what happens

Gatehouse publishes one event for each step in the life of a governed work item, on an Event Grid topic that takes and delivers CloudEvents 1.0 (`infra/07-messaging.bicep`). Another system follows along with its own event subscription on that topic. The organization that runs Gatehouse creates the subscription, so it decides who listens.

How a system listens. The operator deploys one file for it, `infra/16-listener.bicep`, with a short name for the system and the identity it signs in as. The system then has a queue of its own on the Service Bus namespace, `gatehouse-listener-` and its name, where each event of the types it asked for waits as a CloudEvent in JSON, for as many days as the rules of the organization give a message. It holds one role, to receive from that queue. It reads with any client of Service Bus, or over HTTP with a token of Microsoft Entra ID: a lock on the first message, and a delete once it has dealt with it. The same event can come twice, so a listener counts an event by its `id`.

An event of a move names the work item, its revision, the state it came from and the state it is in, and who made the move, by the id and the name the board gives. It also says the type the board gives the work item (`workItemType`): `AISystem` for the card of a system, `Finding` for a finding of an assessment. Every change of a state in the project is an event, and most are closes of findings, so a system that follows the cards passes over the other types, or the operator gives it the cards alone (`-p workItemTypes='["AISystem"]'` at the deploy of the listener). For the record of a decision the listener then asks a read door.

The pipeline of this repository is the first listener, and it reads the way any other would (`ops/run_events.py`, `.github/workflows/events.yml`): it holds each event against the schema in this folder, says it in one line without an id of a person, and takes it off the queue.

An event says that something happened and carries no content: no registration, no finding, no comment, no results file. A reader that wants the content asks a read door. The event of a delivery of results names the file by its name, its hash and its size. The file itself waits in the store of the door until the hub takes it.

| Event type | When | Published today |
| --- | --- | --- |
| `AssessmentRequested` | A system entered Drafting, or an evaluation run was asked for | Yes |
| `GateApproved` | A person moved a card to Approved | Yes |
| `DraftRejected` | A person moved a card to Rejected | Yes |
| `ReassessmentRequired` | A check of the register against a snapshot was asked for, by a caller of the door or by the daily timer of the Intake. The event of the timer also says what the timer saw of the official pages (`watch`): names and counts, and no text | Yes |
| `RecordsDeletionRequested` | The run records of one system were asked to be named, or deleted | Yes |
| `RecordRead` | A run record, or its evidence file, was read through a door. For the audit timeline | Yes |
| `ResultsProvided` | A system sent a results file through the results door | Yes |
| `WorkItemCreated`, `StateChanged` | Every other creation and state change, for the audit timeline | Yes |
| `RequirementRequested` | A Requirement work item entered Drafting. That object belonged to a second product on the same engine, which stopped on 28 November 2026. With `draftEvaluation` in its data the event is about no work item: it asks for a draft registration from a source of the test set of the intake that ships with the hub, as an evaluation run. The name of the event is older than the intake, which gets an event of its own when it goes live | For a card: the rule exists, the hub keeps a record and drafts nothing. For a draft evaluation: the hub makes the draft and writes on no card. The evaluation door asks for one (from version 0.21.0) |
| `DraftReady`, `RunFailed`, `GateReminder` | Names kept for later | No |

## What is not here

* No Model Context Protocol server. The read doors are plain HTTP.
* No OpenTelemetry export. The Intake logs to Application Insights (`infra/09-intake.bicep`), and the logs of the hub go to Log Analytics through its Container Apps environment (`infra/08-containerapps.bicep`).
* No door writes a finding or a decision. A person decides in Azure DevOps, and the hub reads the decision from the card.
* No door deletes. The deletion door publishes a request, and the hub, the only writer, names the records or deletes them (`docs/data-control-design.md`, section 7).
* No door attaches a file. The results door keeps the file and publishes a request, and the hub attaches it (`docs/evidence-and-measures-design.md`, section 4.10).
* No door takes a registration, a document or an attestation. A person writes those on the card.

## How the files are kept true

| What is held | Against what | Where |
| --- | --- | --- |
| Every door: its name, verb, path, switches and how it is guarded. The one Function that is no door, the daily timer, is held to be the only one | The source of the Intake | `tests/process/test_interfaces.py` |
| Every name in a run record, its kind, and whether it may be null or absent | The record types of the hub, by reflection | `tests/Gatehouse.Hub.Tests/InterfaceTests.cs` |
| Every list of words (states, results, confidence, outcomes, event types) | The constants of the code | The same C# tests |
| The events and the answers the code builds | The schemas | The same C# tests |
| The shape of a results file (`MeasuresFile`), and what the results door takes | The reader of the hub and the door itself, file by file: what one takes, the other takes | The same C# tests |
| `openapi.json` and the event schema | The standard validators (openapi-spec-validator, jsonschema) | `tests/process/test_interfaces.py`, installed by CI |
| Every record the pipeline reads from the live prototype | `RunRecord` in `openapi.json` | `ops/run_read.py`, on every read, and `ops/run_reassessment.py` for the record of a check |
| The doors the live app has: the verb and the route of each, and the key Azure asks a caller for | The data rules (`rules/data-rules.json`, `access.functions`), which a test holds against the source of the Intake | `ops/run_data_check.py`, every day |
| What the live app asks of a caller beside a key: a sign in, or none, and who may call | The data rules (`rules/data-rules.json`, `access.signIn`) | `ops/run_data_check.py`, every day |

The schemas of a record are closed: a name the file does not hold is a difference. So `info.version` in `openapi.json` changes when a name is added, and a reader that wants to last should pass over a name it does not know. The data of an event is closed the same way, and the same holds for a listener: on 12 November 2026 the data of an event got the name `workItemType`.

Version 0.21.0 changed what a draft evaluation is about. Before it, from version 0.18.0, a request for a draft named a card of a test set (`card`), and the hub drafted requirements from that card. That kind of draft is gone and is not kept beside the new one. A draft evaluation now names a source of the test set of the intake (`source`), and the hub drafts the registration of an AI system from it. So three things changed together: the request and the answer of the evaluation door hold `source` in place of `card`, and the prompt version is `registration-draft-vN`; `draftEvaluation` in the data of an event holds `source` in place of `card`; and `DraftEvidenceFile` holds the source, the checklist, the count of stated fields and what the draft lacks for a card, in place of the card and the count of items. A request or an event that names a card is refused. The read door answers the evidence file of a draft registration, and no longer the file of a draft of the earlier kind: those files stay in the evidence container, and no door reads them.

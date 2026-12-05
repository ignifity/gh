# Gatehouse: working notes for Claude

Gatehouse is a CloudAgile Inc. product for the Government of Canada. A registered object in Azure DevOps goes through gated phases: AI agents draft, a named person approves, and nothing moves without that approval. The first object is an AI system assessment for the Shared Services Canada challenge on Innovative Solutions Canada (closes 8 December 2026, 14:00 Eastern).

One product runs in this repository: Gatehouse, which assesses AI systems. Forebay, a second product that took a Requirement card through five gates to a release, stopped on 28 November 2026 (docs/decisions.md), and its pages are in archive/forebay/. Its gate 1 engine is the engine of the Gatehouse intake since slice 3 of docs/intake/plan.md (2 December 2026): from a rough source the AI drafts an AISystem registration, the owner approves the draft, then Gatehouse assesses it. What runs today is for evaluation runs only, deployed dark: the contract of a draft registration and the checks code makes on it in Python and in C#, the reader of a prompt file, the second ask of the model when code refuses a quote, the spoke that drafts from a source of the test set, the form of the evaluation door that asks for such a run, and the batch runner. No source a person gave is drafted and no card of the board is touched. The Forebay kind is deleted, and what the log cites of it is in archive/forebay/. docs/intake/plan.md is the plan, and its section 17 says how slice 3 is built. The date of 8 December for its slices that deploy was lifted by Qussai on 2 December 2026: each merge that deploys waits for his yes in the session, after a fresh review. The design rules below hold for the intake too.

Start with docs/Gatehouse_in_plain_words.md, docs/plan.md and the newest entries at the end of docs/decisions.md. docs/runbook.md has the way the work is done: the loop of one change, what a merge starts, what a session never does, and what follows a block of the owner.

## Rules

1. Clean room. Nothing from any client enters this repository, ever: no files, prompts, templates, code, names or notes. Build only from Microsoft and Government of Canada public documentation.
2. Synthetic data only. Every registered AI system in register/ is invented, and so are Tamarack Public Library and its patrons.
3. No secrets in code, files, commits or chat. Secrets live only in Key Vault and pipeline secure variables. The service hook header value is the only inbound secret.
4. Every change by pull request, even when working alone. CI must be green to merge. Squash merge. Commit messages are plain, with no trailers: the organization ruleset rejects the Claude-Session trailer.
5. Facts only. Check Microsoft Learn (the microsoft-learn MCP server or learn.microsoft.com) before stating anything about an Azure service, and the ISC page or CanadaBuys before stating anything about the challenge. Mark anything unverified as "to check".
6. Writing: short, plain English, no dashes in prose. English is the owner's second language.
7. "Log it" means a dated entry at the end of docs/decisions.md, in the same pull request as the change.
8. Never deploy, change Azure resources or change App Configuration from here unless Qussai asks for it in the session. The steps in infra/deploy.md are his, in Cloud Shell.

## Design rules that must not break

* The agent never moves a work item past a gate. People do, in Azure DevOps.
* Spokes never call tools that write. Only the hub writes to Azure DevOps, Cosmos and Blob.
* An approval binds to the exact content approved through the approval hash. Any change voids it.
* Reviewer comments are never sent to the model. The timeline keeps a fingerprint, never the text.
* An empty grounding result is a visible note, never silence.
* A read door tells the timeline about a read before it answers it, and gives nothing it could not tell.
* A run record is deleted only by the hub, and only for a list a preview named: a delete carries the fingerprint of that preview. The record of the deletion and the timeline keep what was done, with no content.
* An attestation is the word of the person who attached it, by the sign in and never by a name in the file. No model reads it and it changes no result: a reviewer who accepts it overrides the finding with a reason.
* Content never rides in an event. The results door keeps the file it takes in the container of deliveries, and its event names the file by its hash. Only the hub attaches it to a card, and the card says that a system sent it, not a person.
* A file of a card reaches the judge only as text that was scanned first, whole or not at all. The hub says which file a quote comes from, and never the model. The scope of an instrument is decided from the registration alone.
* A Word file or a PDF of a card is read in a process of its own, never in the hub: a file from outside can end the process that reads it. That process is given nothing of the hub, it may hold no more memory than the hub has room for, and it is stopped when it takes too long.
* Prompts are versioned files in prompts/. A new version is graded before it goes live.

## Layout

| Path | What it holds |
| --- | --- |
| src/Gatehouse.Core | Contracts, findings, the assessment prompt, run identity and hashes. Under Drafting/: a quote held word for word and a value held against a strict schema. Under Registration/, for the intake: the checks code makes on a draft registration, the reader of a prompt file, the second ask, the questions code asks the owner, and the description of a card |
| src/Gatehouse.Intake | The Intake Function: service hooks in, events out, the standards indexing endpoint, the timer that starts the daily check, and who signed in at a door that asks for a sign in. The evaluation door also takes a request for a draft registration from a source of the test set of the intake |
| src/Gatehouse.Hub | The hub Container App: the assessment spoke, audit, evidence. The only writer. Under Drafting/, for the intake: what the hub reads from its image (the prompts, the schema, the checklist and the sources of the test set), and the spoke that drafts a registration for an evaluation run |
| src/Gatehouse.Standards | Policy parsing, chunking and the index runner for the standards knowledge base |
| tests/ | One xUnit project per src project; tests/process holds the Python script tests |
| infra/ | Bicep, one numbered file per step, and deploy.md |
| prompts/ | Versioned assessment prompts. A file sets how the judge is asked: the reasoning effort, the order of the answer, from assessment-v12 on an answer by part, from which the code works out the result, and from assessment-v15 on the two messages for a card whose text files the judge reads as evidence. Beside them the prompts of the intake, registration-draft-vN: the hub keeps them in a catalog of their own, for evaluation runs, and none is live; a file may also hold the two messages of a second ask. |
| register/ | Invented AI systems and their expected findings, the list of the entries kept without answers, which are run to see how far runs agree, three entries that carry files as a card does, and under test-sets/ the invented cases of a system Gatehouse evaluates itself, which the hub does not ship |
| standards/ | The manifest of Government of Canada instruments to index, with the ones the organization retired, and the role files that say what is judged |
| measures/ | The measures of the organization: one file a measure, with the threshold a system's results are held against |
| rules/ | The data rules of the organization: the regions information may be in, the model deployments that may process outside them, the days each store keeps what it holds, the tables of the logs that may keep a line longer, the keys that may still open a resource, the oldest TLS a caller may use, from where each resource may take calls, who may hold which role on what, which identity each app signs in as, what starts each Function of the door: a call and the key it is asked for, or a clock, and what the door asks of a caller beside a key: a sign in, or none |
| evaluation/ | What each graded run answered, cut down to what a grade reads, so that the error can be worked out again when the answers change |
| scripts/gatehouse_process/ | Python helpers for the Azure DevOps process, for grading, for putting the marks of a person who reviews the expected findings into them, and for grading the kept runs again |
| process/ | The exported Azure DevOps process, and the definitions from which the scripts make a type or hold the order of its states: AISystem, Finding, and for Forebay the order of the states of Requirement |
| ops/ | Requests for operations the pipeline runs by pull request (the indexer, evaluation batches, a check of the register against a snapshot, a read of the latest assessment of a system or of one run by the revision it was started at, a look at the markup of a page of the standards, a check of the live resources against the data rules, a deletion of the run records of one system, the measured results of one system sent through the results door, numbers somebody measured elsewhere or numbers Gatehouse measures itself from a test set with a stand-in program for the invented system, the events a system that listens is told about, a rehearsal of the alert, and for the intake a batch of draft registrations from development sources of the test set, asked for in one request and read and graded by code in another, each run and then the batch against the expected rows; a held out source is refused; and the questions of the sample of the guard of the grader of the intake, asked of the grader model, with the guard computed when the marks are there, or the rows of the drafts of a batch that was read, graded by it for measures 3 and 5 when the guard held), and their scripts, with the one that tells a person when a daily check is red |
| interfaces/ | The published interfaces: the OpenAPI file of the doors and the schema of the events. Tests hold them against the code |
| docs/ | Plan, architecture, decisions, the runbook, solicitation and proposal material |
| docs/intake/ | The plan of the Gatehouse intake: a rough source drafted into an AISystem registration that the owner approves |
| archive/forebay/ | Forebay, stopped on 28 November 2026. History only: which name goes where, its plan, the build plan of gate 1, and Stacks, its sample application. Since slice 3 of the intake also what its code read and what the log cites: under gate-1/ the schema and the cases of a draft of gate 1, the grader questions, the guard and its marks, the record of the one read of the held out cards, and the test set; under prompts/ its six prompts; under ops/ the grader script, its workflow, its tests and the last requests, which no workflow runs. Never open `gate-1/test-set/cards/06*`, `07*`, `09*`, their rows or `blind/` in a session that writes a prompt. A test holds that nothing outside this folder names Forebay, but for a short list of files it names, each with its reason, and that no code reads this folder |
| registration/ | The intake in code: the checklist of facts a draft registration holds, with the parts of each fact, which are the questions code asks the owner, and its label, which code writes above its quotes in the description of a card, its strict schema, the cases that hold the checks of code on a draft in both languages, and the rows that hold a quote word for word in both. Under test-set/ the test set of the intake: 13 invented sources and the rows a draft of each is held against. Never open test-set/held-out/ in a session that writes a prompt of the intake. Under grader/ the two questions of the grader of the intake and its prompt, registration-grader-question-vN: the grader is a second model that says whether a text says only what its quotes say, and whether the quotes of a draft say what the words of an expected row say. Under guard/ what the grader is held against before any number of it counts: the sample of rows, the drafts written by hand to be wrong, the file that says how each was made to fail, which no grader and no helper is given, the marks of Qussai and of the helper model, and the file a person writes when the guard held, without which no batch is graded. The schema, the checklist and the development sources ship with the hub, so a change of one deploys; the rows, the cases, the README, the held out sources, the grader and the guard do not ship and do not deploy |
| scripts/registration/ | Python for the intake: the checks code makes on a draft registration against its source, the questions code asks the owner about a draft, what a draft still lacks for a card, and the description of the card; the reader of the test set, and the grading of a batch of drafts by code against its rows, which prints ids, codes and counts and never a word of a source; the rows the grader is asked about a draft, made in one place for the sample and for a graded batch; the sample of the guard of the grader, made from the evidence files of a batch and from drafts written by hand, and what a person needs to mark it, a workbook and a text for the helper model, and the reader of the marks that come back |
| scripts/drafting/ | Python a draft is held by, whatever it is of: a quote held word for word against its source, and a schema held to the limits of strict output |
| scripts/merge_when_green.py | The gate of a merge: it merges a pull request only when its branch is not behind main and the checks its change needs are green |
| scripts/log_retention_commands.py | Prints, from the data rules, the commands with which the operator sets how long the log workspace and its tables keep a line |
| scripts/read_run_log.py | Prints the log of a run of the pipeline, or the lines of one step, without the time before each line and without an id. A job the log holds as one file is cut into the steps GitHub names for it |
| scripts/wrong_versions.py | Tries wrong versions of a change, one place each, in a copy of the tree, and says which of them no test noticed |
| scripts/sign_in_requests.py | Writes the rule and the requests of the pull request that follows a deploy of the operator in step 19 of infra/deploy.md, the sign in at the doors, and prints what each run should say |

## Build and test (the same as CI)

```
dotnet test tests/Gatehouse.Core.Tests --configuration Release
dotnet test tests/Gatehouse.Intake.Tests --configuration Release
dotnet test tests/Gatehouse.Hub.Tests --configuration Release
dotnet test tests/Gatehouse.Standards.Tests --configuration Release
python -m unittest discover -s tests/process -v
```

.NET 10 and Python 3.12. CI runs once for a change, as a pull request: the script tests for every pull request (ci.yml), and the C# tests for a change they could see (ci-dotnet.yml). Nothing runs again on main. Merge with `python3 scripts/merge_when_green.py <number> "<title> (#<number>)" "<message>"`. It merges only a branch that is not behind main and whose checks are green, so what was tested is what lands.

Some script tests compile the Bicep files (tests/process/test_retention_templates.py). CI has `az bicep`. On a machine without it they are skipped: set `BICEP` to the path of a Bicep CLI to run them.

The minutes of the pipeline are counted: the plan includes 2,000 a month, and November 2026 used them in eleven days. One pull request for one change. Put the request, its evidence and its log entry in one pull request when the result is not needed in between.

A push to main that touches a path listed in .github/workflows/deploy.yml deploys, so keep pull requests small and say in the description whether one deploys.

## Local tools

graphify-out/ holds the local Graphify knowledge graph and stays out of git.

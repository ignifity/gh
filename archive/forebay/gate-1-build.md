# Forebay: the build plan of gate 1 (26 November 2026)

Step 3 of `archive/forebay/plan.md`: gate 1 built and shown. This page cuts the step into slices, one pull request each. It was written by the session that builds gate 1. That session has not opened the three held out cards, their rows or the folder `blind/`. Qussai answered the questions of section 6 on 26 November 2026. Slice 1 is on main, nothing else is built, and nothing deploys before his yes.

A number in brackets is a page of Microsoft Learn read on 26 November 2026. Section 7 names each page and what it says.

## 1. What a top professional would do that was not asked

1. **Fix the contract of a draft before the prompt.** The schema of a draft, and what code checks on it, come first. The prompt, the hub, the grader, the comment on the card and the approval hash all rest on that contract. The schema is held against the written limits of strict output [1] in a test, so the first live call is not the first test.
2. **Build dark.** A merge that deploys changes nothing for a card until a setting names a prompt. The path of an AISystem card is not touched, and its tests stay as they are and green. The offer to Canada is being read until after 8 December, and the live prototype is its proof.
3. **Prove the grader before any number of it counts.** The guard of the test set comes before the first graded batch: the sample a helper and a person mark, wrong drafts written by hand, a pinned grader on another deployment [3].
4. **Keep the held out cards unread by construction.** Code and tests name the development cards one by one and never by a pattern. The held out files move by `git mv`, unread. The report of the held out run prints counts by kind and row numbers, and no text of a card or of a draft.
5. **Take no example from the test set.** An example in the prompt is written from a card that is in no test. A test reads every card of the set, the held out ones too, and holds that the prompt quotes none.
6. **Decide what failure looks like before the good case.** What the card says when the scan stops it, when the model refuses, when a quote is not in the card, and when the card is not enough to work on.
7. **Count the cost before the batch.** One prompt version on the nine development cards is 18 drafts and 332 calls of the grader (83 rows, two runs, each question twice).
8. **Try wrong versions of every check** (`docs/runbook.md`, section 3), and record with each batch the hash of the prompt, of the schema and of the question of the grader, and the versions of both models.

## 2. The raw material and the tools

Raw material: `archive/forebay/plan.md`; the README of the test set, the nine development cards and their 83 rows; `archive/forebay/Stacks_library_card_credential.md`; section 3 of the charter; `docs/spoke-design.md` and `docs/evaluation.md`; the engine as it stands (`HubProcessor.cs`, `Judge.cs`, `WorkItemGate.cs`, `DecisionDesk.cs`, `RunIdentity.cs`, `ConfidenceRules.cs`, `infra/05-appconfig.bicep`); the pages of section 7.

Tools: Python with the standard library for grading; `scripts/wrong_versions.py`; the local runner of the C# tests; the evaluation workflow; the Microsoft Learn connector for each fact about a service; Context7 for `Azure.AI.OpenAI` and for the Python library of the grader, in the slice that calls them; a fresh session that reviews each slice before Qussai reads it.

Considered and not used in step 3: the evaluators of Foundry [4]. The rows of the test set are yes or no questions with a guard a person marks, and the custom evaluators that would fit are in preview. They are a candidate for an AI-500 lab.

## 3. What proves the result right

* For each slice: its tests, the wrong versions tried with how many were missed at first, and for C# the counts of CI.
* For the grader: the guard of section 5 of the README of the test set holds, on rows that a helper model and a person marked as that section says.
* For a prompt version: the thresholds of that README on two runs of each development card, then the held out cards read once.
* For gate 1 (section 7 of the plan): one invented Stacks requirement drafted on the live board, approved by a person, the approval bound to what was approved. Each case of section 6 of the plan that gate 1 can meet, refused once live, in an evidence folder with a row in `docs/test-report.md`. At least one approval by a second person.

## 4. What the plan rests on

* **Where the code lives.** C# in the engine projects, in folders `src/Gatehouse.Core/Forebay/` and `src/Gatehouse.Hub/Forebay/`, with no new project. Prompts as `prompts/forebay-gate-1-vN.md`. What the hub and the scripts both read in a new folder `forebay/` at the root: the schema, the shared cases, later the test set. Python in `scripts/forebay/`. Requests in `ops/`. Pages in `archive/forebay/`.
* **From slice 3 on, a change of what the hub ships of `forebay/` deploys.** Slice 3 puts the schema of a draft into the image of the hub and into the paths of `.github/workflows/deploy.yml`, by its own name and not as the whole folder: the cases beside it are for tests, do not ship, and a change of them needs no deploy. A later slice that ships another file of the folder adds its path in the same way, and a test holds that what the project file of the hub takes from `forebay/` is what the workflow starts on. Without that, the hub and the grader could read two versions of one schema.
* **A draft is JSON in a strict schema** [1]: an outcome, and eight lists (goals, in scope, out of scope, requirements, business rules, assumptions, open questions, sentences not followed). Each item holds quotes of the card and one text. The schema cannot ask for at least one quote, because strict output does not take `minItems` [1]. Code does.
* **Code checks every draft twice**: the hub before a reviewer sees it, and the grader in the pipeline. One file of cases holds both to the same answers.
* **A draft for grading is an evaluation run of the hub**, as for an assessment: the hub reads a card of the test set from its own image and never writes on a card.
* **The grader runs in the pipeline, not in the hub**: its own pinned deployment [3], the pipeline's sign in, no key. A change of the grader then deploys nothing, and the product holds no code that grades itself.
* **Files of a card are not read at gate 1 in step 3.** The approval hash covers them. When a card has files, the hub says on the card that they were not read. The hub says it and not the model, so the schema has no field for it.

## 5. The slices

| # | Slice | What it proves | Deploys | Waits for |
|---|---|---|---|---|
| 1 | The contract of a draft: the schema, the checks of code in Python, the shared cases | Code can hold a draft: the schema is inside the limits of strict output [1], each quote is in the card word for word, no item is without a source, the outcome agrees with what the draft holds. Each check notices its wrong version | No | Nothing |
| 2 | The order of the states of Requirement as a definition file, and the check that tries every move without saving | Test 1 of section 6 of the plan. The definition and its tests against the stand in board run in CI and are green. The check against the live board is not a test of CI: it is run as the one of AISystem is, and it says no until the rules exist | No | Qussai: three commands with his sign in for the rules of the state order (`process/README.md`, Requirement), and the reviewers group with its two rules in the portal |
| 3 | The core, dark: the draft as a type, the same checks in C#, the hash of a gate, the reader of a prompt file. The schema of a draft joins the image and the paths that deploy | The hub and the grader give the same answer on every shared case. A change of the card, of the draft, of the prompt version or of the gate before changes the hash | Yes, dark: nothing calls it | His yes |
| 4 | The prompt, version 1 | The file is read, names schema 1 and quotes no card of the test set | Yes, dark: no setting names it | His yes |
| 5 | The spoke, for evaluation runs only: the hub half. The test set moves to `forebay/gate-1/test-set/`, and its cards into the image. A RequirementRequested event may ask for a draft of a card of the test set | The hub makes a draft from a card of its image, with a stand in for the model: scanned first, one call, no tool, checked, kept by its SHA-256. It writes on no card. A Requirement card still stops as today | Yes, dark for cards: no door asks for a draft yet | His yes |
| 5b | The door half, cut from slice 5 on 27 November 2026: the evaluation door of the Intake takes a request that names a card of the test set, the read door follows the evidence of a draft, and the published interface says both (version 0.18.0) | A request at the door becomes the event of slice 5, the answer names the run the hub will make, and the read door gives its record and its evidence. With stand ins. A request that names no card is read as before | Yes, dark for cards | His yes |
| 6 | The request and the runner of a batch (`ops/draft-evaluation.json`, `ops/run_draft_evaluation.py`), and the first batch: version 1, nine development cards, two runs, graded by code only. Two pull requests: one asks, and a later one reads and grades, so that no runner waits while the hub drafts | Live: the deployment takes the strict schema, and drafts exist. The first numbers of code | No. The merge starts a batch | His word on the thresholds (question 6), before any run |
| 7 | The grader and its guard: one question a call, the card and the draft and nothing else, asked twice. The sheet the helper and Qussai mark | The guard holds: 75 of 83, no wrong pass on the strict rows. Or the grader changes and the sample is marked again | No | Qussai: the deployment of the grader, a role for the pipeline, the rule that names both. His marks on 35 rows, and one paste to Gemini and back |
| 8 | The prompt, graded: one pull request a version, then the held out cards, once | A version meets every threshold on the development cards, and the held out cards do not show a prompt that learned its nine | Yes, dark, each version | His yes, each |
| 9 | The draft on a card: the hub works out the phase from its own records, the comment, the move to Awaiting approval, the card that is not enough | With stand ins: the hub moves a card only from Drafting to Awaiting approval, a draft with a quote that is not in the card does not reach a reviewer as clean, a card that is not enough gets its list and no draft. Test 4 of section 6 of the plan: a phase field changed by hand changes nothing, and a phase is refused while the one before it is not approved | Yes, dark until the setting | His yes |
| 10 | The decision on a card: an approval counts only from a person, and is bound by the hash of the gate. The read door gives the chain of a Requirement | Tests 3, 5 and 6 of section 6 of the plan, with stand ins: an approval by another kind of identity is taken back, a change after the approval voids it. One read returns the requirement, its draft, who approved and when, and the hash of what was approved (section 7 of the plan, for gate 1 alone) | Yes, dark until the setting | His yes |
| 11 | Gate 1 shown: one invented Stacks card on the board, the walk, each refusal once, the evidence | Section 7 of the plan, for gate 1 | No | Qussai: the settings of App Configuration, the moves of the card, a second person once |

Seven slices deploy, and slice 8 once for each version of the prompt. After three versions that miss the thresholds the session stops and says what it sees, before a fourth.

Qussai's own part, about four hours in all: a yes for each merge that deploys, the rules in the portal, the deployment and the role of the grader, his marks on 35 rows (about 45 minutes, with one paste to Gemini and back), the settings, and the walk on the board. He asked on 26 November that his part be kept as small as it can be: each slice says what it needs of him, and prepares it so that it is one step.

## 6. The questions, and what Qussai answered

On 26 November 2026 at 16:54 Ottawa he said yes to the advice of each question, and for question 4 he chose a helper. So what section 4 rests on is decided, and no longer a proposal.

1. Where the code lives: as section 4 says, in folders named Forebay of the engine projects, with no project of its own.
2. Where the grader runs: in the pipeline, on its own deployment, and not in the hub.
3. Which models: the model that drafts is the deployment that judges today, so nothing new is made in Azure for it. The grader is another model, chosen in slice 7 from what the subscription offers.
4. Who marks the 83 rows: a model of another vendor, Gemini, marks all of them as a helper. Qussai marks the 25 strict rows and 10 of the rest. Section 5 of the README of the test set says how, and what may be said of such a sample.
5. A card that is not enough stays in Drafting with the list of what is missing. A person moves it back, edits it and sends it again. The hub does not move it back.
6. The table of thresholds of the README of the test set stays as proposed. He can still change it until the first run, which is slice 6, and not after.

## 7. What was read on Microsoft Learn on 26 November 2026

Read as the excerpts the Learn connector returns for a search, not as whole pages.

1. "Structured outputs" (`learn.microsoft.com/azure/foundry/openai/how-to/structured-outputs`). Every field must be required. `additionalProperties: false` on every object. Up to 100 object properties and up to five levels of nesting. Not supported: `minLength`, `maxLength`, `pattern`, `format`, `minimum`, `maximum`, `multipleOf`, `minItems`, `maxItems`, `uniqueItems`, `contains` and others the page lists. The root cannot be `anyOf`. The output follows the order of the keys of the schema. Definitions are supported. Not supported with Assistants or Foundry Agent Service.
2. "Work tracking, process, and project limits": a long text field takes 1M characters. The notes of Sprint 247 of Azure Boards: 1,000 comments for a work item through the REST interface. Neither says how long one comment may be: to check.
3. "Working with models" and "Model versions in Microsoft Foundry Models": a deployment with `versionUpgradeOption` set to `NoAutoUpgrade` never changes its version by itself, and stops working when the version is retired.
4. "Custom evaluators (preview)", "General purpose evaluators" and "Use a decision model as an evaluation judge (preview)": Foundry has evaluators in which a model judges, with a deployment named as the judge, and custom ones by rubric or by prompt, in preview.

Read on 27 November 2026, for slice 4, in the same way:

5. "Azure OpenAI reasoning models" (`learn.microsoft.com/azure/foundry/openai/how-to/reasoning`). A developer message is functionally the same as a system message. The values of `reasoning_effort` a model takes vary by model, and so does the default. `medium` is called a balanced starting point for a task that involves judgment. The page advises a clear goal, firm constraints and an explicit contract of the answer, and to treat the effort as a knob to tune and not as the first thing to reach for.
6. "System message design": a system message influences the model and does not guarantee that it complies, so it is layered with other mitigations, and what the model does when it lacks information is said in so many words.

## 8. To check before the slice that needs it

* The size one comment of a card may have (slice 9) [2].
* How the description of a card of the board, which is HTML, becomes the text a quote is held against (slice 9). A card of the test set is plain text, so slice 5 did not need it.
* Which models the subscription offers for the grader, in which region, and what the data rules must say (slice 7).
* The role the pipeline needs to call a deployment, and the Python library for the call, with Context7 (slice 7).
* How the hub reads the kind of an identity (slice 10), as `archive/forebay/plan.md` lists.
* How the check of the state order is run for a new type (slice 2).
* That the deployment that drafts takes the reasoning effort `medium`, which `prompts/forebay-gate-1-v1.md` asks for (slice 6, the first live call) [5].
* Done in slice 5: the hub keeps the prompts of gate 1 out of the catalog of assessment prompts and reads them into a catalog of their own, so the line of slice 4 in its log at each start is gone.
* A run of three angle brackets in a card becomes two in the user message, so a quote of that place is not in the card word for word. Slice 5 holds a quote against the card as it is, and not against what the model was shown: such a quote is then a problem a person sees, never a silent pass. To decide in slice 9 whether that is right for a card of the board.
* Every event about work item 0 is in one session of the queue: a run of a register entry, the daily check of the register, and now a run of a draft. A batch of drafts and the daily check then wait for each other. To look at before the first batch (slice 6): how long a batch holds the session, and whether a draft should have a session of its own.
* The judge is not in the id of a run of a draft, as it is not in the id of a run of an assessment. A second request that changes only the judge is the same run. A batch that compares two judges gives each its own label (slice 6).
* Only the runner of a batch refuses a held out card, by the line Held out of its rows. The hub ships every card and the door drafts any card it is given, so a call by hand with the key of the door could draft one. To decide in slice 8, where the held out cards are read once: whether the door or the hub refuses them unless the request says that this is that one read. From the review of slice 6.
* A run that failed after its evidence was written asks the model again when it is delivered again, and keeps both files. The record names the last. To decide when it happens whether the first answer should stand (slice 6).

## 9. AI-500

Domain 2, advanced prompt engineering: a prompt has a lifecycle, and a strict schema takes away a class of errors but not all, because it cannot say "at least one". Domain 3, evaluate: a model that grades is itself measured against a person before its numbers count, and it never sees the expected answer.

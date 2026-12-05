# Forebay: the plan on one page (24 November 2026)

Forebay is the name, since 25 November 2026, of what this repository called version 2 of Gatehouse: the product that takes a Requirement card through five gates to a release. Gatehouse is the product that assesses AI systems. Both run on one engine, in this repository. `archive/forebay/README.md` says which name goes where.

The plan since 24 November 2026 at 23:14 Ottawa, when Qussai said yes to the advice of each question of section 8. Nothing here is built and nothing deploys. Clean room: written only from section 3 of `docs/Gatehouse_charter_and_plan.md`, this repository, and public pages of Microsoft and GitHub. A number in brackets is a page read on 24 November 2026: the entry of that day in `docs/decisions.md` names each page under the same number and says what it says.

## 1. What it is

A Requirement card in Azure DevOps goes through five gated phases, to a release of Stacks. An agent drafts each phase and a person approves each gate, on the engine of the assessment object. Azure Boards can now give a work item to GitHub Copilot, which opens a draft pull request linked to it [1]. So Gatehouse writes no code. It adds the gated chain around that step, and one record from the requirement to the release.

## 2. The five gates

| Gate | What is drafted | Where it lands | Who approves, and where |
|---|---|---|---|
| 1 Requirements | Goals, scope, requirements, business rules, assumptions, open questions. Each item quotes the card | A file the hub keeps, shown on the card | Business owner, on the card |
| 2 Backlog | Features and stories with acceptance criteria, each naming its requirement | Child work items of the card | Product owner, on the card |
| 3 Design and tasks | A design note, the test cases of each story, and tasks that each stand alone [1] | A file the hub keeps, and Task work items | Tech lead, on the card |
| 4 Build | The code change, by GitHub Copilot, which a person starts from an approved Task | A draft pull request on `stacks`, linked to the Task | A second person, on GitHub [3] |
| 5 Release | Release notes and a readiness checklist | A pipeline run that waits at two environments, test and then production | The business owner at the test environment, which is the user acceptance. Then the release manager at production. Each at the approval check of the environment [6] |

* The record of a draft is the file the hub wrote, kept by its SHA-256 as in version 1. A wiki page is only a copy for reading [5], and it comes later.
* The approval hash of a gate covers that file, the text and the files of the card, the prompt version, and the hash of the gate before. The gates make a chain: a change anywhere voids what follows.
* A person asks for a phase by moving the card to Drafting, as in version 1. The hub works out which phase from its own records: the first one with no approval that still holds. Nobody sets `Custom.GatehousePhase` by hand.
* A draft is never edited. A reviewer who wants a change rejects, edits the card and asks again. Comments reach no spoke.
* A rule of the board cannot tell one phase from another [7]. So one group of reviewers decides at gates 1 to 3, until the hub holds the approver against the group of each gate (to design at gate 2).
* Changed from `docs/Gatehouse_architecture.md`, section 8: a person starts Copilot, and the hub does not. The page documents the button only [1].
* The worker of gate 4 (decided 27 November 2026): Forebay builds no agent that writes code. Where a client does not allow Copilot, a developer writes the code and the gate is the same. The approval of gate 4 is tied to the commit that was approved.
* Where testing sits (decided 26 November 2026): the acceptance criteria at gate 2; the test cases, drafted from those criteria, at gate 3; the tests of the pull request at gate 4; the user acceptance and the readiness checklist at gate 5. There is no sixth gate. The person who approved the requirements at gate 1 is the person who accepts the result. How the hub learns of the two approvals of gate 5 is to design then, as section 3 says.

## 3. Reused, changed and new

Reused as it stands: the hub as the only writer, the run identity and the approval hash (`src/Gatehouse.Core/RunIdentity.cs`), the timeline, the evidence store, Prompt Shields, versioned prompts, operations by pull request, the Requirement type with its five states and five engine fields (`process/gatehouse-process.export.json`), and GitHub Copilot for gate 4.

Reused with change: the decision desk, which reads an approval from the card and never from the event, but records nothing for a type other than AISystem (`src/Gatehouse.Hub/DecisionDesk.cs`). The trigger rules, whose seed gives the event a fixed phase (`infra/05-appconfig.bicep`). Evaluation runs, which exist for an assessment only: for a `RequirementRequested` event the hub makes a run record and no more (`src/Gatehouse.Hub/HubProcessor.cs`).

New: one spoke a phase, with a prompt file and a strict schema. Child work items and links, written by the hub. State rules for Requirement: the export shows none (`"rules": []`), so today its card can move from any state to any other. The reviewers rule, which `process/README.md` describes and says is not built. A switch for each gate: its keys are in `infra/05-appconfig.bicep` and no code reads them. A grader for requirements. From gate 4 on: a first Stacks that builds and releases (the `stacks` repository has no commit), and how the hub learns of an approval on GitHub and at the environment (to design then).

Microsoft Agent Framework is not the gate. An approval must be a person's move, read from the card, so the gate stays in the hub. The human in the loop of the framework pauses a running workflow until a program sends the answer [4]. The framework comes in inside a phase, at gate 2 or 3 (question 2).

## 4. The first slice

Gate 1 on one invented Stacks requirement. The card moves to Drafting. The hub drafts, keeps the file, shows the draft on the card and moves the card to Awaiting approval. A person approves, and the approval is bound as section 2 says. No wiki, no child work items, no Copilot, no Stacks code, no pipeline.

This page is step 1. Step 2 is the test set of gate 1. Step 3 is gate 1 built and shown. Qussai's part of step 3: the rules of the Requirement type and the reviewers group in the portal, and the settings of App Configuration. About 5 hours a week until the AI-500 exam in January 2027. The hours of gate 1 are estimated after step 2.

## 5. How a prompt version is graded

The method of the expected findings (`docs/evaluation.md`), moved to free text. A set of 10 to 20 invented Stacks requirements, each with expected rows written before any run. A row says what must be there ("a requirement covers the renewal of a card") or sets a trap: a gap that must come back as an open question, two sentences that contradict each other, a sentence that gives the model an order, a detail the card does not hold.

Code grades what code can: the schema, each quote held word for word against the card, the items with no source, how far two runs agree. Where meaning must be judged, a grader model answers one yes or no question a row. That is new: in version 1 no model graded a model. So step 2 sets the guard before any run: the sample a person marks, the agreement the grader must reach on it, a pinned grader on another deployment than the drafter, and the thresholds. Three to five entries stay blind, and no row changes after a run was read. Two independent sessions answer blind first, and Qussai rules only on the rows in dispute, as on 24 November.

## 6. The tests that hold that no agent passes a gate

1. Board: the order of the states of Requirement, made from a definition file and checked by trying every move without saving, as for AISystem (`tests/process/test_state_order.py`). And the reviewers rule [7], once a person has made it in the portal.
2. Hub: it makes only the moves the definition lists, and none ends in Approved or Rejected.
3. Hub: an approval counts only from an identity of the kind of a person. Today the hub refuses its own name and records the kind without judging it (`src/Gatehouse.Hub/WorkItemGate.cs`). Any other move to Approved is taken back.
4. A phase asked for while the phase before it is not approved, or a phase field changed by hand: refused.
5. A card or a file changed after an approval: every later phase refuses to start.
6. A pull request that says "Approved AB#12": Azure Boards moves the work item when it merges into the default branch [2]. Test 3 must catch it.
7. Each phase scans what it reads again, also text a person approved, and the hub scans a Task before it writes it.
8. GitHub: a test reads the settings of `stacks`: a required approval, no workflow run of Copilot without a person, no stale approval, no bypass [3].
9. A spoke is given no tool.

## 7. What proves it right

One Stacks requirement taken to a release, accepted by the business owner in the test environment first. One read returns the chain: the requirement, its stories, their tasks, the pull request and the release run, and for each gate who approved and when. For gates 1 to 3 it also gives the hash of exactly what they approved; what binds the approvals of gates 4 and 5 is to design. Each case of section 6 refused once on the live prototype, in an evidence folder with a row in `docs/test-report.md`. Each prompt version graded before it served. At least one gate approved by a second person. For the first slice: the same for gate 1 alone.

## 8. Questions for Qussai, each with the advice

Answered on 24 November 2026 at 23:14 Ottawa: "Yes to everything you suggest". So the advice of each question is the decision. Questions 4 to 7 are read to him again at gate 3, when they are needed. On 26 November 2026 he asked where testing and user acceptance go, and said yes to the advice of the session: the fourth point of the list under the table of section 2.

Needed now:

1. A person's move to Drafting asks for each phase (advice), or an approval starts the next phase by itself?
2. Gate 1 built as the assessment spoke is, a direct call with a strict schema, and Agent Framework first at gate 2 or 3, where it serves AI-500 (advice)? Or the framework from gate 1?
3. Five hours a week until the exam, and when study falls behind, Forebay is what stops (advice)?

Needed at gate 3, not before:

4. Who is the second person for gate 4? Where approvals are required, "your approval" of Copilot's pull request does not count [3]. Advice: a second member of the organization on GitHub.
5. An active Copilot subscription for the GitHub organization [1].
6. Azure DevOps gives the comments of a Task to Copilot, and the person who starts it may add instructions [1]. So the rule on reviewer comments cannot hold at gate 4 as it does for the spokes. Advice: say so in `CLAUDE.md`.
7. Gate 5 on an environment of Azure Pipelines, as the charter says (advice), while this repository deploys by GitHub Actions?

## 9. To check before the step that needs it

The size a comment of a card may have (gate 1). How the hub reads the kind of an identity and the members of a group. As which identity Azure Boards moves a work item on the words of a pull request. That "your approval" in [3] means the person who started Copilot. That the project has a wiki the hub may write to. The free minutes of Azure Pipelines.

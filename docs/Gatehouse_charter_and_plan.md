# Gatehouse: charter

Working name: Gatehouse (a gate with a person in it). Rename any time. Owner: Qussai Khader, CloudAgile Inc. Started 17 October 2026. Revised 1 November 2026: GitHub for code, .NET 10, AI-500, Stacks as the sample application, the plan moved to `plan.md`, and the SSC challenge as the first object.

## 1. What it is

Gatehouse takes a registered object in Azure DevOps through gated phases, on Microsoft only, with a human gate between every phase. AI agents draft; people approve; everything is traceable from the first input to the last artifact, with what the agent read, what it wrote and who approved, on the exact content they saw.

Two objects use the same engine:

1. An AI system assessment (version 1, first, for the Shared Services Canada challenge through Innovative Solutions Canada): an `AISystem` work item is assessed against Government of Canada requirements, one finding per requirement with evidence, result, confidence and citation; a reviewer approves; a change in the requirements flags every system for reassessment. See `plan.md`.
2. A business requirement taken all the way to a release (named Forebay since 25 November 2026, version 2 before; stopped on 28 November 2026, and its plan is history in `archive/forebay/plan.md`): requirements, backlog, design, build and release, each phase drafted by an agent and approved by a person. Section 3 describes it.

One sentence for a client: "Your Azure DevOps already holds the work. Gatehouse adds the agents that do the drafting and the gates that keep people in charge."

## 2. Business case

Who buys it: Government of Canada departments and regulated Canadian organizations that already run Microsoft 365, Azure and Azure DevOps. They cannot add new vendors easily, cannot let data leave the tenant, and must show who approved what.

The problem: assessments, requirements, backlog, design and release notes are written by hand, late, and inconsistently. Traceability is rebuilt by hand before every audit. AI tools exist but sit outside the delivery process, with no approvals and no record.

What Gatehouse does about it:

1. Drafts the artifacts from the client's own inputs and the client's own standards.
2. Stops at a gate after every phase. Nothing moves until a named person approves in Azure DevOps.
3. Keeps the trail: input to finding to approval, or requirement to story to task to pull request to release, plus what the agent read, what it wrote and who approved, per run.
4. Lives in the client's tenant: Azure DevOps, Foundry and Azure OpenAI, Entra ID. No data leaves.

Why Microsoft only is the point, not a limitation: procurement already approved the platform, security already reviewed it, the team already knows Boards and Pipelines. Protected B deployments are a known path on Azure Canada regions.

What CloudAgile sells: an engagement, not a licence. A fixed price install (Bicep into the client's subscription, process template into their Azure DevOps, standards indexed, gates configured), a training day, and optional work per gate (custom checks, Teams approvals, a client specific agent). Gatehouse is the accelerator that makes the engagement two weeks instead of three months.

What the demo has to show, in ten minutes: an object typed into Azure DevOps, a page of findings or requirements appearing with citations, a person approving at each gate, and one traceability view that answers "why did we approve this". Then one slide: what it took to install.

## 3. Phases and gates (the requirement object: Forebay, stopped on 28 November 2026)

| Phase | Input | Agent writes | Where it lands | Gate | Who approves |
|---|---|---|---|---|---|
| 0 Intake | A Requirement work item: text, or an attached document | Nothing yet; checks for sensitive data and prompt injection | The work item | None | |
| 1 Requirements | The intake plus the client's standards | Structured requirements: goals, scope, functional and non functional requirements, business rules, assumptions, open questions, citations | Wiki page linked to the work item; fields on the item; state Awaiting approval | Gate 1 Requirements approved | Business owner |
| 2 Backlog | The approved requirements | Features and user stories with acceptance criteria, each linked to a requirement ID | Child work items under the Requirement | Gate 2 Backlog approved | Product owner |
| 3 Design and tasks | The approved backlog and the standards | A design note (decision record style), tasks under each story | Wiki page; Task work items | Gate 3 Design approved | Tech lead |
| 4 Build | The tasks | The code change itself as a pull request, with test cases and a description, generated from the approved tasks and the repository's conventions | GitHub branch and pull request | Gate 4 Pull request approved | Reviewer, via branch protection |
| 5 Release | The merged work | Release notes from the stories, a readiness checklist | Pipeline run with an environment approval | Gate 5 Release approved | Release manager |

The assessment object (version 1) uses phase 0 and phase 1 of the same engine: intake of the `AISystem` item and its evidence, then one assessment phase that writes findings instead of requirements, with Gate 1 as the reviewer's approval. Reassessment is phase 1 again on a new standards snapshot.

Cross cutting, every phase: a run record (what was read, what was written, prompt version, model, who approved, when), a traceability view, evaluation of every prompt version before it is allowed to run, and a kill switch per gate.

Rules of the product:

1. The agent never moves a work item past a gate. People do, in Azure DevOps.
2. Every artifact says what it was grounded on, with citations to the input and the standards.
3. Every run is reproducible: same input, same prompt version, same standards snapshot, same output hash.
4. No new UI in version 1. Azure DevOps is the UI. A read only dashboard comes later.

The sample application for the requirement object is Stacks, a library card as a verifiable credential (see `Stacks_library_card_credential.md`), kept minimal. A second, unrelated application comes later to prove the pipeline is domain agnostic. Nothing from any client.

## 4. The exam

The exam is AI-500 (Multi-Agent AI Solutions Expert), not AI-200 (decision of 22 October 2026). Every sub skill of the study guide is mapped to a Gatehouse item or a small lab in `ai500-coverage.md`, updated in the same pull request as any plan change. The exam is booked within two weeks of the prototype working end to end; it moved to January 2027 on 1 November 2026.

## 5. Plan

See `plan.md`. The plan is dated and rewritten when the date changes; this charter is not.

## 6. Decisions in force

| Decision | Choice |
|---|---|
| Language | C# and .NET 10 everywhere: Functions isolated worker, Container Apps workers, Microsoft Agent Framework for .NET. Python only for the evaluation runner |
| Work tracking | Azure DevOps Boards with the inherited process Gatehouse, Pipelines and Wiki. Organization cloudagile-inc |
| Code | GitHub, organization cloudagile-inc, repositories gatehouse (the product) and stacks (the sample application), connected to Azure Boards. Every change by pull request |
| Models and AI services | Foundry project in the CloudAgile subscription, Azure OpenAI deployments (a small model for mechanical steps, a large one for drafting), Content Safety, Language for PII, Foundry evaluations |
| Hosting | Container Apps, not Foundry hosted agents. We own the runtime and it avoids preview surprises |
| Infrastructure | Bicep, deployed from an Azure DevOps pipeline with workload identity federation |
| Subscription | CloudAgile Gatehouse, pay as you go, 50 dollar monthly budget alert, Canada Central (Cosmos in Canada East since 1 November 2026); a teardown script |
| Teams | Version 2. A Microsoft 365 developer tenant, never a client tenant |
| Website | Azure Static Web Apps, free tier, one page: what it does, the video, the architecture, a Bookings link for a demo |
| Name | Gatehouse as codename; check the name for conflicts before the website |

## 7. Rules

1. Clean room. Nothing from any client enters this project: no files, no prompts, no templates, no notebook text, no names. Different language, different tracker, different data model. Built from Microsoft and Government of Canada public documentation and our own heads. The Claude project for Gatehouse holds no client document.
2. No secrets anywhere but Key Vault and the pipeline's secure variables. Not in the repository, not in chat, not in these documents.
3. Every change by pull request, even alone. The pull request description is the log.
4. Synthetic data only. Tamarack Public Library, every patron and every registered AI system are invented. Test documents are invented.
5. Cost. Teardown script runs after every lab weekend. Budget alert at 50 dollars.
6. Writing. Short, plain, no dashes in prose.
7. Health. Fixed hours per week, a stop date, two days off a week, and no work on the weekends you are not available. The product is a marathon run at a jog.

## 8. Week 0, done

The Azure DevOps organization and the process, the subscription and the Foundry project, the GitHub repositories with the documents, the Claude project, and the first work item were all done by 1 November 2026. See `Week0_closeout.md` and `decisions.md`.

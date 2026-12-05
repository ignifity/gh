# Gatehouse: the plan to 22 December (1 November 2026, revised the same day for 20 hours a week)

Replaces `Gatehouse_plan.md` of 31 October. One date now drives everything: the SSC challenge closes on 22 December 2026 at 14:00 Eastern. Everything in this plan either makes the proposal true or gets cut.

Since 23 November 2026 the closing is Tuesday 8 December 2026 at 14:00 Eastern: Amendment 002 shortened the solicitation period (`docs/amendments-001-002.md`). Where a section below still says 22 December, read 8 December, and the last day for an enquiry is 28 November and not 12 December. Section 4 holds the plan to 8 December, and section 5 was mended the same day where it said more than the code. Sections 1 to 3 and 6 to 10 are kept as they were written.

## 1. What changed and why

The challenge (Innovative Solutions Canada, sponsor Shared Services Canada, tender CB-189-51083224, solicitation documents CB-331-17030872) asks for a solution that keeps registered AI systems aligned with Government of Canada requirements, assesses and reassesses them against those requirements, keeps the assurance trail, and keeps a human reviewer in charge. That is Gatehouse with one new object type. The gated pipeline, the run record, the approval hash, the evidence store, the standards knowledge base with versions and the Azure DevOps front door are all already designed. What is missing is the object the pipeline processes: an AI system assessment instead of a software requirement.

So the first object Gatehouse processes is no longer "Gatehouse takes a Requirement through gated phases". It is "Gatehouse assesses a registered AI system against the Directive on Automated Decision-Making". Gatehouse itself is the first registered AI system. Stacks moves to version 2.

Three facts from the solicitation page that shape the plan:

1. Only Phase 2 is open, and the solution must be at TRL 5 to 9 with evidence of R&D, validation and a test environment. A design and eight Bicep files are not TRL 5. By 22 December there must be a running prototype that assesses several registered systems end to end with a human review, in a test environment, with a test report, a recording and run records to show.
2. Mandatory criteria are pass or fail: in scope and clearly meeting all essential outcomes (Q1a), TRL evidence (Q2), an ISC innovation definition (Q3a), and a measurable advance on the state of the art (Q3b, scored 0 to 20). Point rated criteria need 65 of 130.
3. Written questions go to the contracting authority at least 10 calendar days before closing, so by 12 December. Contract up to 2,000,000 CAD, up to 20 months, 1 to 2 contracts expected.

Everything above is from the ISC challenge page read on 1 November 2026. CanadaBuys takes precedence over that page; the solicitation documents themselves (CB-331-17030872) must still be read in full on CanadaBuys and any difference logged. To check.

## 2. The TRL target

From the ISC scale, read 1 November 2026:

| Level | ISC wording, shortened | What it means for Gatehouse |
|---|---|---|
| TRL 4 | Products and processes validated in a laboratory environment | Components run on a laptop against fakes |
| TRL 5 | Basic products and processes integrated so they can be tested in a simulated environment | Intake, hub, standards base, assessment spoke and publication deployed together in `gatehousedev` and run on synthetic systems |
| TRL 6 | Prototype tested in a relevant environment, a simulated operational environment | The same, plus a real Azure DevOps project as the front door, a register of several systems, a human review, a reassessment after a standards change, and a test report |
| TRL 7 | Prototype demonstrated in an operational environment | Not before a client tenant; this is Phase 2 work |

Floor on 6 December: TRL 5. Target for the proposal: TRL 6, with the exit TRL of Phase 2 stated as 8 (Q6). The evidence for Q2 is the repository, the test report, the run records and the video, not a description.

## 3. The budget of hours

Planned: 20 hours a week, 2 November to 21 December, about 134 hours. Cap: 30 hours in a week only when a dated blocker needs it (roles propagating, a service hook that will not fire, a platform error), never to add scope. Two days a week with no Gatehouse work. The playbook rule stands: load, not motivation; a run at a jog, and this is a faster jog, not a sprint of seven weeks.

Stop rule for this date: on 14 November, if the foundation is not deployed or the outcome map in section 5 shows an essential outcome Gatehouse cannot meet or credibly plan, do not bid. Write the lessons, keep building, and bid on the next challenge. A proposal that fails Q1a or Q2 costs the hours and earns nothing.

## 4. The calendar

Since 23 November 2026 this section holds the plan to 8 December. Until that day it held seven weeks that counted back from 22 December, with a submission on 21 December. Amendment 002 moved the closing to Tuesday 8 December 2026 at 14:00 Eastern (`docs/amendments-001-002.md`), so that calendar is gone. What was built in its weeks is in `docs/test-report.md` and `docs/decisions.md`.

**Submitted on 24 November 2026**, confirmation number 025609 (`docs/proposal-as-submitted.md`, and the entry of that day in `docs/decisions.md`). The table below was the plan. What is left of it is the closing, and a new submission only if a new amendment changes an answer.

Nothing is added to the build before 8 December except what the amendments force. One thing since 2 December 2026: Qussai lifted that date for the intake, which is no part of the bid, and each of its merges that deploys waits for his yes (`docs/decisions.md`). Agents draft, check and review. They send nothing and submit nothing.

| Date | What | Gate of the day |
|---|---|---|
| Tue 24 Nov | The messages for the letters and the resumes go out | Every named person knows the date of 27 November |
| Wed 25 and Thu 26 Nov | Questions 1a, 4 and 6 are drafted again for option 2, the cloud line is done again for our own hosting in Canada, and the seventh draft of Questions 5 to 10 starts | The new drafts and the new budget exist as files |
| Fri 27 Nov | The signed letters and the resumes are due. It is the last working day for an enquiry: the formal last day is Saturday 28 November (Call, 2.4) | Letters and resumes in |
| Sat 28 and Sun 29 Nov | Qussai reviews the expected findings and merges that pull request himself. He reads every answer once, the pass or fail ones first | Every question has a text he has read |
| Mon 30 Nov | Last decisions | The full draft is frozen at 22:00 |
| Tue 1 Dec | An independent review, by a session that wrote none of it, against Attachment 2 of the Call and the 20 answers of Amendment 001 | A compliance matrix, each finding marked |
| Wed 2 Dec | Qussai says yes or no to each fix | Final texts at 22:00 |
| Thu 3 and Fri 4 Dec | The texts go into the form under Qussai's sign in, on two business days, so that a problem of the form can still reach the contracting authority | The form holds the frozen texts |
| Sat 5 Dec | A last read, the certifications, and the submission before 12:00 | Submitted, with the confirmation email |
| Sun 6 Dec | Day off, and the day to fall back on if Saturday failed | |
| Mon 7 Dec | The buffer, kept empty. A new submission only if a new amendment changes an answer | Nothing open |
| Tue 8 Dec | The closing, at 14:00 Eastern. No change after 10:00 | Closed |

Hours planned: about 16 in the week of 23 November and about 14 in the week of 30 November. The cap of 30 is the reserve and is not planned for. If time runs short, the first things to go are the second sitting of the review of the expected findings, the optional attachment of one page and Section B of the form. The pass or fail questions 1a, 2, 3a and 3b, the financial proposal under the ceiling, the certifications and the empty Monday are never dropped.

## 5. Essential outcomes mapped to Gatehouse

Built means it runs in the prototype. Planned means it is designed in the repository documents and described in the proposal as Phase 2 work. Gap means the proposal must say so and the Phase 2 plan must cover it.

| Outcome | Gatehouse item | By the closing |
|---|---|---|
| 1 Continuous alignment: flag systems for reassessment when requirements change | Standards snapshot id per run; a new snapshot raises `ReassessmentRequired` on every AISystem whose last run used an older one. A reminder to a reviewer whose card waits and an escalation to a second person are not built: `GateReminder` is the name of an event with no code behind it. Both are Phase 2 work (task 2.5) | Built for the flag (one snapshot change demonstrated on three systems). Reminders and escalation: not built, Phase 2 |
| 2 Interoperability through standards based APIs | Azure DevOps service hooks in, Azure DevOps REST out, CloudEvents on Event Grid, HTTP read doors described in OpenAPI, Bicep and JSON schemas in the open. One connector exists: Azure DevOps | Built |
| 2a Exchange governance information (metadata, assessments, findings, evidence, approvals, decisions) | The run record, read through two HTTP doors (the latest assessment of a system, one run, its evidence file), and the event topic another system can subscribe to | Built (read side, proven live 11 Nov); write side by connector is Phase 2 |
| 2b Collect and maintain governance information across systems | One Cosmos database per tenant, one AISystem work item per system, the traceability projection | Built for three systems |
| 2c Open standards, documented interfaces | OpenAPI 3.1 for the doors, CloudEvents 1.0 for the events, JSON Schema 2020-12 for every shape, Azure DevOps REST; the files are in `interfaces/` and tests hold them against the code; no proprietary format of our own. No MCP server and no OpenTelemetry export are built, and none is claimed (11 Nov) | Built |
| 3 Access and data control per GoC requirements | Entra ID only, one identity per service, resource scoped roles, RBAC on Azure DevOps and Cosmos; deployed in the client's tenant, Canada Central | Built (three box identity in Bicep) |
| 3a Residency, retention, access and deletion policies without the vendor | Retention per memory tier, Cosmos TTL, Blob lifecycle and immutability, all Bicep parameters the organization owns | Built (parameters and one policy demonstrated) |
| 4 Assess and reassess against requirements, translate requirements into traceable controls, find non conformities | The assessment spoke; one finding per requirement chunk; the run record links finding to requirement id and snapshot | Built |
| 4a Add, modify, version, replace, retire requirements and frameworks; minimum set: Policy on Service and Digital, Directive on ADM, AIA, AI Strategy, AI ethics | The standards knowledge base with status and version per document, loaded by the indexer from a Blob container the organization controls | Built for the Directive, the Policy and the AIA questions; AI Strategy and ethics planned |
| 4b Different criteria per system by use, risk, requirements; NIST, ISO, EU AI Act extensible | The `frameworks` field on the AISystem item selects the standards scope for the retrieval filter | Built (scope filter); other frameworks are new documents in the same base |
| 4c Human readable explanation per finding: requirement, evidence, result, confidence | The finding schema, validated before publication | Built |
| 4d Collect, link and retain assurance artifacts and who provided each, with RBAC | Run record, evidence store keyed by hash, requested_by and decided_by with Entra id, Azure DevOps permissions | Built |
| 4e Results as met, partially met, not met, not applicable, unable to determine | The result enum in the finding schema; nothing else is accepted | Built |
| 5 Human review: validate, reject, modify, annotate, with audit logs | The gate: state change in Azure DevOps, approval hash, edit means "approve as edited", comments as annotations, audit timeline | Built |
| 6 Risk assessment of data, models and outputs feeding governance | Gatehouse measures itself in its own code, with no evaluation library: the share of its findings that are wrong against the expected findings, the runs that left out an instrument that covers the system, and the difference between two batches (`ops/run_evaluation.py`). For every other system the owner sends its measured results through the results door, and Gatehouse holds them against the thresholds in `measures/`. Amendment 001, answers 1 and 6, says that this alone does not meet the outcome (`docs/amendments-001-002.md`) | Built for Gatehouse itself. Phase 2, by option 2 as decided on 23 November: Gatehouse evaluates the department's systems natively, in its own code. To read the organization's evaluation results as evidence is no longer the plan: it is the design answer 6 rejects |
| 6a Data risk and quality with baselines, thresholds, issue record | One file a measure in `measures/`, with its threshold and, where the file sets one, a move from the last approved value. A miss is a Finding work item. The data measures of the invented systems hold numbers their owner sent | Built for results that an owner sends. Phase 2: Gatehouse works the data measures out itself |
| 6b Organization defined risk, performance, quality measures with thresholds | The organization defines and changes its measures by pull request, one file a measure. There is no screen | Built, by pull request |
| 6c Evaluate AI outputs for accuracy, quality, fairness, consistency, safety | The runner grades Gatehouse's own findings against expected findings and counts how far two runs agree. It scores no groundedness and no relevance. Content Safety is a guard on what goes in and measures no output. The accuracy and the fairness of the library systems are invented numbers their owner sent | Built for Gatehouse itself. Phase 2: the native evaluation of the outputs of a registered system |

Additional outcomes: Canadian hosted cloud yes (Canada Central, any Azure Canada region; private cloud through Azure Local: read on 13 November and not tried, `docs/on-premises-notes.md`); bilingual no in the prototype, planned for Phase 2 (the standards are already bilingual public texts); multi organization no, one deployment per organization in version 1, said plainly; reports and alerts partly (three checks a day and an issue for a named person when one is red; no workbook and no reminder are built, and a message into Teams is not built).

The honest line for Q1a: every essential outcome in groups 1 to 5 runs in the prototype or is a named Phase 2 item on built infrastructure; group 6 is the Phase 2 R&D. Whether that passes "clearly meets all essential outcomes" is the biggest risk of the bid. Ask the contracting authority, in writing, before 12 December, whether outcomes planned for Phase 2 delivery count toward Q1a. Log the answer. The enquiry was sent on 23 November (`docs/decisions.md`), and since Amendment 001 the line for group 6 is option 2: the native evaluation Gatehouse runs on itself is shown, and the native evaluation of the department's systems is Phase 2 work.

## 6. The 14 November checkpoint

Go if all four are true:

1. The foundation deploys from one command into `gatehousedev` and tears down from one script.
2. The solicitation documents have been read in full and nothing in them contradicts section 5.
3. The eligibility checklist passes: CloudAgile Inc. is incorporated in Canada, under 500 FTE, R&D in Canada, wages and executives in Canada, affiliates counted.
4. Two people are committed to the proposal writing, with the ten questions split and dated.

If any is false, no bid, and the plan reverts to the 31 October version at the jog.

## 7. The cut list

Cut until after 22 December: Redis and both caches (dedupe by Cosmos "if not exists" is enough), the parallel backlog and design step, Slices 2 and 3 as such, the small labs, Stacks, the website page, the AI Red Teaming run, the evaluation stage in CI (the runner runs by hand, results committed), Teams. Every cut item keeps its row in the architecture; the proposal's Phase 2 plan is where they come back with dates.

If week 4 slips: first drop the MCP server to a written interface, then drop the retention demo to parameters only, then the reassessment demo to a written walkthrough. Never drop the human review. It is the sponsor's first question and the one line that makes Gatehouse different.

## 8. Carried over from Week 0 and placed

| Item | When |
|---|---|
| Project instructions rule 10, .NET 10, AI-500, GitHub for code, the SSC challenge as the first object | Week 1, this document is the input |
| Charter and Stacks say Azure Repos, PermitPortal, .NET 9 | Week 1, one pull request |
| Old Azure subscriptions | Week 1 |
| Spouse and brother into the GitHub organization | Week 2, after the checkpoint, so the proposal names a team that exists in the repository history |
| Third developer: commitment letter and resume | Before 14 November, for Q7 |
| Claude Team plan versus separate projects | Week 2, decide in ten minutes, log it |

## 9. Rules that travel with the plan

1. Every change by pull request; CI green to merge.
2. No secrets outside Key Vault and pipeline secure variables; the service hook header value is the only one.
3. Teardown after every lab weekend; budget alert at 50 dollars.
4. The agent never moves a work item past a gate. People do.
5. Spokes never call tools that write. The hub does.
6. An empty grounding result is a visible note, never silence.
7. Build is not release. Release is a file.
8. Every claim in the proposal points at a file, a screenshot, the test report or the video. Nothing in the proposal that the prototype or the repository cannot show.
9. Clean room still holds. Nothing from any client enters the prototype or the proposal.
10. Twenty hours a week planned, thirty as a cap for a dated blocker, two days off a week.

## 10. Sources

ISC challenge page, read 1 November 2026: https://ised-isde.canada.ca/site/innovative-solutions-canada/en/artificial-intelligence-ai-decision-making-process-visibility-traceability-and-compliance-governance

ISC Technology Readiness Levels, read 1 November 2026: https://ised-isde.canada.ca/site/innovative-solutions-canada/en/technology-readiness-levels

CanadaBuys solicitation documents CB-331-17030872: to read in full in week 1; CanadaBuys takes precedence over the page.

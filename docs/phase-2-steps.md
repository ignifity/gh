# What the draft answers promise for Phase 2 (13 November 2026)

Question 6 of the Call is the project plan of Phase 2, in a table of the form: 20 points. Kawtar structures it, and Qussai supplies the milestones (`docs/proposal.md`). The draft answers to Questions 4 and 1b already make promises for Phase 2, one under each risk and each additional outcome. An evaluator reads the answers together. A promise in one answer that is no milestone of the plan is a hole, and a milestone that no answer speaks of is a surprise.

This page lists every such promise, word for word, and sorts them into packages of work. It is material for Question 6 and not a plan: it has no dates, no effort and no money. Those are Kawtar's and Qussai's.

A test holds the list (`tests/process/test_phase_2_steps.py`). Every paragraph of a risk in the draft of Question 4, and of an additional outcome in the draft of Question 1b, ends with a promise that begins with the words Phase 2. Each must be in the table below, word for word. So a promise that is added to an answer, or reworded, turns the test red until this page follows, and the person who writes the plan sees it.

Changed on 18 November 2026: the promise of risk 4. It was a message to a person on the day a page differs. That is built since 17 November, by an issue that a red daily check opens, and on 18 November it was seen without a rehearsal. What is left is the hour: the check that tells a person waits for a schedule of the pipeline, and the timer, which starts at its hour, tells nobody. So the promise is now that the check of the timer tells the person itself. Qussai decided on 19 November that this is the step to promise, beside the French pages.

## Part 1. Every promise, word for word

| Answer | Where | The promise, word for word | Package | What is there today to build on |
|---|---|---|---|---|
| 4 | Risk 1, a finding is wrong | Phase 2: expected findings written by people of the department for its own systems, the error stated for each instrument, and a threshold that the department sets. | B | The test systems with expected findings, the grader, the kept runs and the measure with its threshold |
| 4 | Risk 2, two assessments of one system differ | Phase 2: two steps that the measurements point to. Keep a finding, and do not judge it again, when nothing it rests on has changed, so that a reassessment changes only what the change touches. And show the reviewer where runs disagree: in our runs a finding on which three runs agreed was right in 93.8 percent of the cases, and one on which they split two to one in 81.7 percent. | C | The approval hash already says what a finding rests on. The count of three runs is worked out from the kept runs |
| 4 | Risk 3, the expected findings are wrong | Phase 2: the experts of the department approve the expected findings for their own instruments. | B | The review guide, the packs and the script that puts the marks of a reviewer into the answers |
| 4 | Risk 4, the official texts change | Phase 2: the check that the timer starts at its hour tells the person itself, so that an alert no longer waits for the schedule of the pipeline, and the French pages are read as well. | E | A timer does a dry run every day, and the record of the day says whether the pages still give what is published: since 14 November. Since 17 November a check of the pipeline that is red opens an issue assigned to a person, and on 18 November it did so by itself, for a new line on one page. That check runs on the schedule of the pipeline, which starts hours after its hour, and the timer tells nobody. The French pages are fetched and kept |
| 4 | Risk 5, the model changes | Phase 2: each new model, and each new version of one, is graded on the department's own systems before it serves, and the error of each model is stated. | D | Evaluation runs that judge without writing on a card. The record names the model deployment. Since 14 November a second deployment exists for tests, and it was graded beside the one in service |
| 4 | Risk 6, a registration steers the model | Phase 2: a set of hostile registrations, graded like the other test systems. | F | The scan of every field before a model is called, and the register of test systems. In graded runs the scan stopped a file that asks the judge for a result, and on 17 November a card carried a file made to stop its reader, which stopped its reader and nothing else |
| 4 | Risk 7, a registration says too little | Phase 2: longer documents, and documents of other kinds, such as a scan, a workbook or slides. The prototype reads a file whole or not at all, up to about four pages. It keeps every other file under the hash of its content and does not read it. | F | Files are kept under the hash of their content, and the approval covers them. Since 14 November the judge reads the text files of a card as evidence, and the record names the file of each quote. Since 15 November the hub also takes the text out of a Word file and out of a PDF, and on 16 November a card of the board was judged with one of each. The same day a second card was judged with a Word file that Microsoft Word saved and a PDF of the print to PDF of Windows |
| 4 | Risk 8, a prompt is processed outside Canada | Phase 2: a model that processes in Canada and passes the same test, on the department's own systems. Until one does, the error of each model is stated beside where it processes. | D | The rule that names where a model may process, and the daily check that reads the deployments. Since 14 November a model deployment that processes in Canada exists. It was graded and did not pass its rule |
| 4 | Risk 9, the cost and the time of many systems | Phase 2: findings that a change does not touch are kept, as under risk 2, and the load of a full register is measured. | C | The comparison of two snapshots in code, which names only the systems a change touches |
| 1b | Additional Outcome 1, deployment | Phase 2: a deployment on premises, with a model that is hosted there or in a Canadian region, and the same measurement of the error on it. | G | A container, functions and a PostgreSQL database, and interfaces in front of the model and the stores. What Microsoft documents for an organization's own hardware was read on 13 November, piece by piece (`docs/on-premises-notes.md`). Two models that process in a Canadian region were graded on 14 and on 16 November, and neither passed its rule |
| 1b | Additional Outcome 2, bilingual | Phase 2: the French texts in the knowledge base beside the English ones, findings and comments in the language of the card, the documentation in both languages, and the error measured in French as it is in English. | H | The French page of each instrument is in the manifest and is kept at every run |
| 1b | Additional Outcome 3, several organizations | Phase 2: one platform for several organizations, where each has its own standards, measures, reviewers and records, and none reads those of another. | G | Standards, measures and rules are files of one organization. Criteria already differ by system and by group |
| 1b | Additional Outcome 4, reports, alerts, notifications and integration | Phase 2: both. | I | The record of the register check, the events on a queue, and findings as work items. Since 17 November a daily check that is red opens an issue assigned to a person, and a rehearsal showed its email arriving within a minute. On 18 November one did so by itself. That is no message into a collaboration tool |

## Part 2. The packages

The letters are the session's sorting, for Kawtar to change.

| Package | What it is | Which promises | Why it is one package |
|---|---|---|---|
| A | Into a department: the prototype runs in the tenant of a department, on its own AI systems, with its own reviewers | The answer to Question 2 names this as the step to level 7, and the answer to Question 4 opens with it | It is the frame of Phase 2. Every other package is tested inside it |
| B | The error, measured by the department | Risk 1, Risk 3 | Both need the same thing first: expected findings by the department's own people |
| C | Findings that hold still | Risk 2, Risk 9 | One mechanism, keeping a finding when nothing it rests on changed, answers both the noise of a reassessment and its cost |
| D | The model | Risk 5, Risk 8, and the model of Additional Outcome 1 | Each is a new deployment that is graded on the same test before it serves |
| E | The official texts | Risk 4 | An alert at the hour of the daily check, and the French pages |
| F | What the assessment reads | Risk 6, Risk 7 | Hostile registrations, documents longer than the prototype reads and attached documents of kinds it does not read are new kinds of input, graded like the other test systems |
| G | Where it runs, and for whom | Additional Outcome 1, Additional Outcome 3 | On premises, and one platform for several organizations |
| H | Both official languages | Additional Outcome 2, and the French pages of Risk 4 | Texts, findings, comments and documentation in French, with the error measured in French |
| I | Reports and collaboration | Additional Outcome 4 | A message into a collaboration tool, and a report as a document |

## Part 3. What other pages name for Phase 2, and no draft answer promises

These are not held by the test. Each is a gap of the prototype that the answer to Question 1a states as it is today, and none is promised in an answer yet. To decide: which of them become milestones.

| What | Where it is said | Package it would belong to |
|---|---|---|
| A sign in with Microsoft Entra ID on the doors that gives each system an identity of its own, which may send results only for its own card. The sign in itself is on in the prototype since 18 November, with the pipeline as the one caller on the list (`docs/data-control-design.md`, decision 19; `docs/evidence/2026-11-18-a-sign-in-at-the-doors`). What is left is one identity for one system, and a person who calls a door by hand | `interfaces/README.md`, "Who may call" and "Sign in at a door". `docs/proposal-question-1a.md`, Part 4 | A |
| A network of its own for each resource | `docs/outcomes-audit.md`, gap 7: private endpoints are Phase 2 | A |
| A second system from outside that exchanges information with Gatehouse | `docs/outcomes-audit.md`, gap 3 | A |
| A framework that is replaced by its successor, on a live system. A retirement was shown on 13 November | `docs/outcomes-audit.md`, gap 9. `docs/proposal-question-1a.md`, Part 4 | E |
| The software requirement as a second kind of registered object | `docs/Gatehouse_architecture.md`: version 2 | Not sorted. It is a new object and not a promise of an answer |

Until 14 November 2026 this list had a sixth line: a separate identity for the door that faces the internet. It is done on the prototype since that day (`docs/test-report.md`, outcome 3), so it is no work of Phase 2.

## What this page does not do

* It does not say how long a package takes, in which order they come, or what they cost. What each package can start on, and what it cannot end before, is in `docs/proposal-question-6-material.md`, with no dates.
* It does not say which promises to drop. A promise that the plan cannot carry is taken out of the answer, and the test then asks for it to leave this page too.
* It does not hold the exit level of Phase 2. The plan of 1 November names level 8 (`docs/plan.md`, section 2).

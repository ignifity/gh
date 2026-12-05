# The proposal as submitted (24 November 2026)

The offer for challenge EN578-24ISC4/100, "Artificial Intelligence (AI) decision-making process visibility, traceability and compliance governance", was submitted on Innovative Solutions Canada on 24 November 2026. The page of the offer says: confirmation number 025609, date received 8:02:44 PM, November 24 2026, status "Proposal submitted".

This file holds the words of each box as they were submitted. They come from the final build of the seventh draft (the project page `claude/Gatehouse_proposal_seventh_draft_2026-11-23.md`). A session typed them into the form on 24 November, on Qussai's yes, and held them against the form before he submitted. Where a draft in `docs/proposal-question-*.md` differs from this file, this file is what Canada has.

Who did what: the session typed the texts below and items 1, 3, 4, 5 and 8 of Section A. Qussai filled the rest of Section A, skipped Section B, certified Sections C and F, signed as the authorized officer and clicked Submit Offer himself.

Left out on purpose, since no name and no detail of a resume goes into the repository:

* Question 7, one row a person, and Question 9, which describes a person of the team. Both are in the project pages.
* The names of the two sub-contractors of Section E.
* The addresses and the contact of Section A.

## Section A

### Item 8, the principal line of business

287 of 300 characters. SHA-256, first 16: `165f2ee6fe97176c`.

```text
CloudAgile Inc. is a Canadian software company, federally incorporated in December 2023. It sells architecture and development on .NET and Microsoft Azure and advice on AI systems. Its first product is Gatehouse: governance for AI systems, with a named person who approves at every gate.
```

## Section D

Project name: Gatehouse.

### Project abstract

497 of 500 characters. SHA-256, first 16: `f21d7c084dae184b`.

```text
Gatehouse is governance for AI systems, built into the tool where delivery work lives. An AI system is registered as a work item. Gatehouse assesses its registration against the official text of each Government of Canada instrument that applies, one finding for each requirement, with the evidence, the result, a confidence and the clause. A named person approves or rejects each assessment. When a requirement changes, Gatehouse names the approved systems the change touches. It is all on record.
```

Background IP, "Does the company own, or have the rights to, the required background Intellectual Property (IP) required to complete the project?": **Yes**. With Yes the form asks for no text.

### Question 1a, the essential outcomes

5,983 of 6,000 characters with a line break as one, 5,995 as two. SHA-256, first 16: `ade692a34623c2e0`.

```text
Gatehouse is governance for AI systems, built into the tool where delivery work lives. An AI system is a work item on the organization's Azure DevOps board. Gatehouse assesses its registration against the official text of each Government of Canada instrument that applies, one finding for each requirement, and a named person approves or rejects on the board. The basis: the official texts cut by clause and frozen in versioned snapshots; a language model that judges one requirement at a time in a strict schema, while the application decides scope, checks quotes and never passes a gate; an error measured against expected findings; and records that name the standards, the prompt, the code, the files and who decided. The proofs below were made on the prototype in Azure, in Canada, on invented systems.

1. On the prototype we published a changed set of requirements. A check identified the one approved system it affected, with 52 requirements new, 21 changed and 147 retired, and a flag indicated that a reassessment is required. The card named each change by clause, and a reviewer approved the new assessment. One in progress under older requirements cannot be approved: tests hold that. The check also runs daily, and a red one opens an issue assigned to a named person. Phase 2: a person is told which findings changed.

2. The board, an enterprise DevOps system, calls Gatehouse through its service hook, and Gatehouse writes back through its REST API. The judge is a model deployment on the AI platform of the organization. Governance solutions and other systems use HTTP doors and an event topic. 2A. Our test pipeline, as another system would, read an assessment through a door, sent measured results and received 99 events as a listener. 2B. One check lists every registered system, with its state and whether its approval still stands. 2C. The doors are described in OpenAPI 3.1 and the events in CloudEvents 1.0.

3. People sign in with Microsoft Entra ID, and services as managed identities with roles on single resources: administrative access is those roles. For support, the vendor needs no role where the organization hosts, and where we host, each of our roles is a line of the rules. One file of rules says who may hold which role, which keys may open a resource, the oldest TLS and from where each resource takes calls. Access is monitored: a daily check reads all of it back from Azure. The controls are held against each mandatory requirement of the Government of Canada cloud guardrails on access. 3A. The same file sets residency, retention and access, managed without the vendor: every Azure resource with a region is in Canada, a retention rule was changed and the check passed on all 699 log tables, and 16 run records of one system were deleted after a person agreed to that exact list. Where a prompt may be processed is read from the platform: today any Azure region. From month 1 of Phase 2, contract data is processed in Canada, by a model in a Canadian region at its measured error.

4. Each requirement is a traceable control with an identifier, a version and its clause. A finding that is not met is a non-conformity: a work item with an owner. On eight systems the prompt had never seen, 85 of 957 findings differed from the expected ones, 8.9 percent. 4A. The five documents of the challenge are in the knowledge base. Authorized users change the set by pull request: a sixth framework was added with no change to the code, clauses were modified, every requirement and every set has a version, and a publish retires and never deletes. A whole framework is retired or replaced by one entry: a retirement was run on the prototype and sent back the one system that named it, and tests hold a replacement. 4B. The scope clauses assign each instrument by the facts of a system, a card can name a further framework, thresholds differ by risk tier, and a measure can be set for a group of systems. 4C. Each finding states the requirement, the evidence, the result, a confidence and the reason. 4D. Files are kept by the hash of their content with who provided them, the judge reads text, Word and PDF files of a card as evidence, the record names the file of each quote, and exceptions and attestations are on record. 4E. Five results: met, partially met, not met, not applicable, unable to determine.

5. Gatehouse itself lets a reviewer authorised on the board validate or reject an assessment, modify a finding by giving it another result with a reason, and annotate with comments that are never sent to the model. The audit log keeps each decision, bound to the content by a hash, in a timeline that takes new entries only.

6. The proposed solution evaluates each registered AI system natively, in its own code, with no third-party or open-source evaluation tool. Today its pipeline does so for itself and for a stand-in program for an invented AI system, on 240 invented cases, twice. 6A. A baseline is the expected reference level of a measure, a threshold the point where a result requires review or action. Each measure is a file with a threshold, and its baseline is the last approved value. The stand-in's fairness gap moved 3.6 points from it, 1.5 allowed, and its records were 96.7 percent complete against at least 98: not met, each a work item. 6B. Authorized users define and configure measures by pull request, also ones that no framework names. A threshold was changed, the approved system it is for was flagged, and its new assessment was approved 83 minutes later. 6C. Stand-in outputs: accuracy 96.3 percent, met; fairness, a gap of 8.5 points, not met; consistency, two runs agree on 96.7 percent. Gatehouse monitors its own findings at each batch: 7.4 percent of 1,274 wrong, at most 15; two batches 2.2 points apart, at most 3; 1 of 32 runs left out a covering instrument: not met. Each result is in the approved assessment. Quality and safety measures can be defined today; Phase 2 runs them on the department's AI systems.
```

### Question 1b, the additional outcomes

2,990 of 3,000 characters with a line break as one, 2,998 as two. SHA-256, first 16: `e31b6e39df0dd6d1`.

```text
Gatehouse addresses the four Additional Outcomes. For each: what runs today on the prototype, what does not, and what Phase 2 adds.

1. Deployment. It runs today in Canadian-hosted cloud: every resource that has a region is in Canada Central or Canada East, and a daily check reads that back from Azure. For support, the vendor needs no role where the organization hosts, and where we host, each of our roles is a line of the rules. One thing may leave Canada today: the model in service may process a prompt in any Azure region. Two models that process in Canada were graded on the same test and were less accurate, so neither serves. On premises was not tried, and neither was a private cloud on the organization's own hardware: the engine is a container, the doors are functions and the knowledge base is a PostgreSQL database, all of kinds that also run outside Azure. Phase 2: a deployment on premises, with a model hosted there or in a Canadian region, and the same measurement of the error on it.

2. Bilingual. The standards are bilingual at the source: the French page of each instrument is fetched and kept beside the English one at every run. The assessment reads and writes English today. Phase 2: the French texts in the knowledge base, findings and comments in the language of the card, the documentation in both languages, and the error measured in French as it is in English.

3. Several organizations, departments or domains: one deployment serves one organization today, with its own standards, measures and rules, each a file it changes without the vendor. Inside it criteria differ by system and by group: a card names a further framework, and a measure is set for a risk tier or for named systems. A domain, such as human resources, finance, security or service delivery, is not a field of a registration yet, and a shared platform is not built. Phase 2: a domain on each registration, with its own measures, reviewers and reports, and one platform for several organizations, where none reads what belongs to another.

4. Reports, alerts, notifications and integration. Reports: one check lists every registered system with its state and whether its approval still stands, and each assessment counts its findings by result. Alerts: three checks start by themselves every day, on the live resources, on the register and on the official pages. A check that is red opens an issue assigned to a named person, and the first green run closes it. Notifications: in a rehearsal that message arrived by email within a minute, and a card that is sent back says what changed. Ticketing: each finding that needs a person is a work item on the board, with an owner. Integration: each step of a card is an event in an open format that another system receives on a queue of its own. Not built: a message into a collaboration tool, a report as a document, a reminder or an escalation for a review left open, and an exchange with the Government of Canada AI Register. Phase 2: all four.
```

Question 2a, the current level, from the list of the form: **TRL 6**.

### Question 2b

2,485 of 2,500 characters with a line break as one, 2,487 as two. SHA-256, first 16: `6702414c930c8d3c`.

```text
Gatehouse is at TRL 6, "Product and/or process prototype demonstration in a relevant environment". The prototype is one integrated system, not a part of one. It runs where a federal organization would run it: in Microsoft Azure in Canada, with an Azure DevOps board in front. The highest validation that was conducted is a test of the whole prototype there, on invented AI systems of an invented public library: in the words of the scale, "testing a prototype in a simulated operational environment". There was no field test, and no department has used it. That step is level 7, and it is the first object of Phase 2.

Objectives: to judge an AI system against the official texts one requirement at a time with a measured error, to version the requirements so that a change names the systems it touches, to bind the decision of a person to the exact content, and to do this inside the delivery tool. Method: small changes, each merged only when its automated tests pass: 349 changes by 18 November, with 2,860 tests of the code. What each live run should show was written before it, and the result was held against it. Each version of the prompt is graded before it serves. Results: on eight systems the prompt had never seen, 85 of 957 findings differed from the expected findings, 8.9 percent. The version that serves gave 9.4 and 8.8 percent on the same systems on 14 and 16 November. Two assessments of one system agree on about 84 of 100 requirements. A second design did not raise it on 40 runs. Gatehouse also scored a stand-in for an invented system. Two models that process in Canada were graded beside the one in service: 15.3 and 16.3 percent of their findings were wrong, so neither serves. On the live prototype a changed set of requirements sent one approved system back, with 52 requirements new, 21 changed and 147 retired. Data: the findings of the graded runs, kept so that each error can be worked out again, on invented systems and the public texts of six documents of the Government of Canada. Environments: automated tests in the pipeline, and the live prototype in Azure, read back every day against the rules of the organization. Who: Qussai Khader, founder of CloudAgile Inc., set the design and made every decision of a person. The code was written with an AI coding agent, under rules that make every change pass the tests and log every decision. Every error is measured against a draft. Our founder reviewed the 32 disputed expected findings and changed 28.
```

### Question 3a, innovation

1,983 of 2,000 characters. SHA-256, first 16: `51c139223f639a89`.

```text
Gatehouse meets the third definition of innovation of the program: "An improvement in functionality, cost or performance over an existing technology/process that is considered state-of-the-art or the current industry best practice." The existing process is the assessment of an AI system against the governance requirements of the Government of Canada. Its best practice today is a questionnaire that people answer, the Algorithmic Impact Assessment, and AI governance platforms such as Microsoft Purview Compliance Manager, Credo AI and ServiceNow AI Control Tower, in which people or the platform give evidence against controls, some with AI agents that draft or assess. Gatehouse improves the functionality of this process in two ways, both shown on a running prototype. It judges the description of a system against the words of each requirement and states how often that judgement is wrong: on eight systems the prompt had never seen, 85 of 957 findings differed from the expected findings, 8.9 percent. And when a requirement changes, it names the approved systems that the change touches, clause by clause, and leaves the others alone: for one approved system, 52 requirements new, 21 changed and 147 retired. Our answer to Question 3b holds both against the public pages of twelve platforms, read on 18 November 2026: none states how often an automated judgement is right, and none says that an approval already given is held against a change. This is not the next version of an existing product. Whether a language model can judge an AI system against a rule, with a measured agreement with people, is a question for which research published an open benchmark only in October 2025. Nor is it incremental or good engineering alone: the result was not known in advance, and two models and one design of the prompt were graded and stayed out. Gatehouse brings that measurement into a product, for the instruments of the Government of Canada. A person approves every assessment.
```

### Question 3b, advance on the state of the art

1,994 of 2,000 characters. SHA-256, first 16: `b693ac71fad2e0c8`.

```text
Gatehouse offers two significant improvements over the existing approaches. In November 2026 we read the public pages of what a department can use: the Government's Algorithmic Impact Assessment, a questionnaire that sets an impact level, and twelve platforms: Microsoft Purview Compliance Manager, Credo AI, IBM watsonx.governance, OneTrust, ServiceNow AI Control Tower, Trustible, Saidot, Collibra, Monitaur, Holistic AI, Asenion and Modulos. Most hold rules as templates or controls, with evidence that people give or the platform collects. 1. The judgement has a measured error. On eight systems the prompt had never seen, 85 of 957 findings differed from the expected findings, 8.9 percent, and each prompt is graded before it serves. Credo AI, Saidot, Modulos and Asenion describe AI agents that assess, draft or check. No page states how often such a judgement is right. Until a reviewer has approved the expected findings, the error is measured against a draft. 2. A change of the rules names the systems it touches. For one approved system a check named 52 new requirements, 21 changed and 147 retired, by clause, and an untouched system keeps its approval. At Microsoft a person accepts or defers an update, at Trustible a gap analysis is refreshed, and at Saidot linked systems receive the change. No page says that an approval already given is held against the change. Also: an approval is bound by a hash to the exact content. Competitive advantage: the existing market niche is AI governance for federal institutions, whose register listed over 400 systems in 42 institutions in November 2025. Of the challenge's five instruments, the pages offer one: Asenion has a pack for the Directive on Automated Decision-Making. Gatehouse brings all five in their own words, states its error, reassesses only systems a change touches, and is made for the buyer's own tenant. It could define a new market space: measured assessment against the rules of provinces, cities and regulated firms.
```

### Question 4, science and technology risks

1,979 of 2,000 characters with a line break as one, 1,981 as two. SHA-256, first 16: `19402714506df713`.

```text
Ten risks. The first nine were seen in tests of the prototype, the first two measured.

1. A finding is wrong. On eight systems the prompt had never seen, 85 of 957 findings differed from the expected ones, 8.9 percent. A person approves every assessment, and a high confidence needs the registration's own words. Phase 2: expected findings by the department's experts, and a threshold it sets. 2. Two assessments differ: they agree on about 84 of 100 requirements. Phase 2: keep a finding when nothing it rests on changed. 3. The expected findings are wrong: a draft; our founder reviewed only the 32 in dispute. Phase 2: the department's experts approve them. 4. The official texts change. A daily check holds the pages against what is published, and a red one tells a named person. Phase 2: the alert at the hour of the check, and the French pages. 5. The model changes: a test run judges without writing on a card. Two others were graded so, and both stayed out. Phase 2: each new model graded on the department's systems first. 6. A registration steers the model: every field and every file the judge reads is scanned first. Phase 2: a set of hostile registrations, graded. 7. A registration says too little: 35 of 39 requirements could not be decided on one sentence, and 3 of 36 on a fuller one. Each is a work item for the owner, and the files of a card are read as evidence. Phase 2: longer documents and other kinds. 8. A prompt is processed outside Canada: it may be today. Both models that process in Canada failed the rule. Phase 2: one that passes. 9. Cost and time: 12 assessments took 875 calls. Phase 2: keep findings a change does not touch. 10. Native evaluation of a department's systems is not built: Gatehouse scores itself and one stand-in. It needs access to each system, representative test sets and fairness measures that fit. Phase 2: built and graded first on invented systems with known answers, and the department approves each test set and measure.
```

### Question 5, project risks

1,987 of 2,000 characters with a line break as one, 1,997 as two. SHA-256, first 16: `eb950254fd3860f1`.

```text
Human resources. Risk: the team is small, so a person who leaves slows the work. Mitigation: the knowledge is in the repository: over 360 dated decisions, every change by pull request with tests, every deployment step written down. Three people build, two of them architects. Key roles have a named stand in.

Financial. Risk: payment comes after the work, and cloud and model costs follow the use. Mitigation: the company can carry about five months of the full project cost from its own funds, without borrowing. Each assessment records its tokens: about 0.50 dollars today. A cloud budget warns a named person at 80 percent.

Project management. Risk: the scope grows, and the plan depends on the department's people. Mitigation: six milestones, each with a visible criterion. Month 1 settles what the department gives. We host in Canada, so no task waits for a tenant. New parts are first graded on invented systems. Acceptance is planned for month 18 of 20.

Intellectual property. Risk: material of another gets into the product, or ownership is unclear. Mitigation: a clean room since day one: nothing from any client, only public documentation and invented data. Everyone signs first that their work belongs to the company. Package licences are checked at each release.

Material availability. Risk: capacity in a Canadian region, a model that processes in Canada, and machines for the test on own hardware. Mitigation: two Canadian regions are in use. Each model is graded by a rule written first: two that process in Canada failed it in November 2026, so the plan gives that test nine months. The machines are agreed in month 1.

Supply chain. Risk: a package, a cloud service, the model or the AI coding tool changes or is withdrawn. Mitigation: each package has one exact version. Phase 2 adds a lock file, a bill of materials and images named by digest. The model and the stores sit behind interfaces and can be replaced. So can the AI tool: its rules are in the repository.
```

### Question 6, the project plan

**Milestone 1: Agreement, and Gatehouse hosted in Canada**

Task 1.1

* Task description: Kick off. Name the department's reviewers, testers and operator and the AI systems to register. Agree the data rules, the test period, the security assessment, who hosts (we do, unless Canada chooses to) and who brings the machines for own hardware.
* Deliverable: The project charter. The list of the AI systems to register, of the reviewers, of the testers and of the operator. The test period. The data rules of the department, as a file that the daily check reads.
* Time to complete the task: 1 month: month 1. At the same time as other tasks of this milestone.
* Success criterion: A signed project charter that says where the prototype is hosted and for how long Canada tests. The list of systems, reviewers and testers. The data rules of the department as a file.

Task 1.2

* Task description: Deploy Gatehouse from the templates of the prototype in our hosted environment in Canada, or in the department's tenant if Canada chooses. Sign in with Microsoft Entra ID, which is built, at every door. Accounts for Canada's testers. The daily check.
* Deliverable: Gatehouse running in Canada, hosted by us, or in the department's tenant if Canada chooses. User accounts for Canada's testers for the agreed period. The record of each daily check.
* Time to complete the task: 4 months: months 1 to 4. At the same time as milestones 2 and 3, and as other tasks of this milestone.
* Success criterion: The daily check is green against the department's rules where Gatehouse runs. A tester of Canada signed in with an account we gave and read an assessment.

Task 1.3

* Task description: Give each resource a private network: first in our own test environment, then in the environment Canada tests in.
* Deliverable: The templates with a private endpoint for each resource, and the resources of that environment behind them.
* Time to complete the task: 4 months: months 2 to 5. At the same time as milestones 2 and 3, and as other tasks of this milestone.
* Success criterion: The daily check reads from where each resource takes calls. None takes them from outside the agreed network, or the department's rules name it with a reason.

Task 1.4

* Task description: An independent secure design review with a threat model, by the security lead, who does not build. The team mends what the review finds.
* Deliverable: The report of the design review, with the threat model and the state of each finding.
* Time to complete the task: 4 months: months 2 to 5. At the same time as milestones 2 and 3, and as other tasks of this milestone.
* Success criterion: The report of the design review has no open finding of high severity.

Task 1.5

* Task description: Each release gets a lock file, a bill of materials, images named by digest and a check of the package licences.
* Deliverable: The lock file, the bill of materials and the list of licences, kept with each release.
* Time to complete the task: 3 months: months 2 to 4. At the same time as milestones 2 and 3, and as other tasks of this milestone.
* Success criterion: The pipeline refuses a release whose lock file, bill of materials or licence check is missing.

**Milestone 2: Own systems assessed, official texts watched**

Task 2.1

* Task description: The alert of the prototype, which tells a person when a daily check fails, goes into the tool the department uses. The French pages are watched too.
* Deliverable: The alert in the department's tool. The record of each day's watch of the English and French pages.
* Time to complete the task: 3 months: months 2 to 4. At the same time as milestones 1 and 3, and as other tasks of this milestone.
* Success criterion: A message reached a person of the department on a day a page changed, or on a test page when none did.

Task 2.2

* Task description: A framework is replaced by its successor on a live system. The replacement is built in the prototype, and tests hold it.
* Deliverable: The record of the replacement, with the approved systems it touches.
* Time to complete the task: 3 months: months 2 to 4. At the same time as milestones 1 and 3, and as other tasks of this milestone.
* Success criterion: After a framework was replaced, each approved system says which of its findings the change touches.

Task 2.3

* Task description: Register the department's systems. Training of reviewers. Its reviewers approve or reject the first assessments.
* Deliverable: The department's AI systems as cards on the board. The first assessments, with a finding for each requirement. The training material for reviewers.
* Time to complete the task: 4 months: months 3 to 6. At the same time as milestones 1, 3 and 4, and as other tasks of this milestone.
* Success criterion: An assessment of one of the department's own AI systems, in the environment Canada chose, approved or rejected by one of the department's own reviewers.

Task 2.4

* Task description: A second system exchanges information with Gatehouse through the published interfaces. The first is the Government of Canada AI Register: its entries are read in as registrations, and a registration is written out in its format.
* Deliverable: The connection to the published doors and events, with its steps written down. The fields of the AI Register mapped to the fields of a registration.
* Time to complete the task: 4 months: months 3 to 6. At the same time as milestones 1, 3 and 4, and as other tasks of this milestone.
* Success criterion: A system of the department was told of an event and sent a result through the published doors. An entry of the AI Register became a registration.

Task 2.5

* Task description: Alerts and escalation for governance work that is not complete: a reminder to the reviewer whose card waits and to the owner of an open finding, then an escalation to a second person the organization names, after the days its rules set.
* Deliverable: The reminder and the escalation, with the days as a rule of the organization. Each reminder and each escalation on the audit timeline.
* Time to complete the task: 3 months: months 4 to 6. At the same time as milestones 1, 3 and 4, and as other tasks of this milestone.
* Success criterion: On a test card left without a decision, the reviewer was reminded, and a second person was told on the day the rule names. Both are on the timeline.

**Milestone 3: Native evaluation, measured error, held findings**

Task 3.1

* Task description: The department's experts write expected findings for its systems. The error is measured for each instrument against them, with the grader of the prototype. The department sets the threshold it accepts.
* Deliverable: The expected findings of the department. Its test report, with the error for each instrument. The threshold, as a measure.
* Time to complete the task: 5 months: months 5 to 9. At the same time as milestones 1, 2 and 4, and as other tasks of this milestone.
* Success criterion: The test report of the department states the error for each instrument, against expected findings its own people wrote, and the measure holds the department's threshold.

Task 3.2

* Task description: After a change of the standards, judge again only the findings the change touches. Tell a person which findings changed between the past and the new assessment. Show the reviewer where two runs disagree.
* Deliverable: A reassessment that keeps the findings a change does not touch. On the card and in the message, each finding whose result changed. For the reviewer, the findings on which runs disagree.
* Time to complete the task: 7 months: months 4 to 10. At the same time as milestones 1, 2 and 4, and as other tasks of this milestone.
* Success criterion: A reassessment after a change says how many findings were kept and names each finding whose result changed. The reviewer sees where two runs disagree.

Task 3.3

* Task description: Measure the calls and the time of a full register.
* Deliverable: The measurement of a full register, in the test report.
* Time to complete the task: 4 months: months 7 to 10. At the same time as milestone 4, and as other tasks of this milestone.
* Success criterion: The test report states the calls and the time of a full register.

Task 3.4

* Task description: A checkpoint at month 6 decides, by conditions written in advance, what is dropped first if time is short.
* Deliverable: The record of the checkpoint: where each milestone stands, and what was decided.
* Time to complete the task: 1 month: month 6. At the same time as milestones 2 and 4, and as other tasks of this milestone.
* Success criterion: The decision is on record, with the conditions it was held against.

Task 3.5

* Task description: Native evaluation of outputs: Gatehouse itself sends a test set to a registered AI system and scores the outputs for accuracy, quality, fairness, consistency and safety, in its own code, with no third-party or open-source evaluation tool.
* Deliverable: The evaluation runner inside Gatehouse, and the connection to a system that the department approves. Each score on the card as a result measured by Gatehouse, held against its threshold, with the test set named by its hash.
* Time to complete the task: 6 months: months 5 to 10. On invented systems in months 5 to 7, on the department's systems from month 8. At the same time as milestones 1, 2 and 4, and as other tasks of this milestone.
* Success criterion: On invented systems with known answers, each of the five scores is the one worked out by hand. For one AI system of the department, Gatehouse produced the five scores from the outputs it collected itself.

Task 3.6

* Task description: Native assessment of data: Gatehouse profiles a sample of the data of a registered AI system against a baseline: complete records, age, and the spread of each field. A result past its threshold is a finding with a work item.
* Deliverable: The data profile inside Gatehouse. The baseline of each system as a record. Each result on the card, held against its threshold.
* Time to complete the task: 4 months: months 6 to 9. At the same time as milestones 2 and 4, and as other tasks of this milestone.
* Success criterion: A sample of an invented system that was changed on purpose is found against its baseline. A sample of one system of the department is profiled, and each issue is on record with a work item.

Task 3.7

* Task description: With the department's experts, for each of its systems: a test set that represents its use, the groups and the fairness measures that fit it, and the baseline and threshold of each measure. The department approves each one.
* Deliverable: For each system of the department: the test set, the measures with their baselines and thresholds, and the record of who approved them.
* Time to complete the task: 4 months: months 5 to 8. At the same time as milestones 1, 2 and 4, and as other tasks of this milestone.
* Success criterion: Each system of the department that is evaluated has a test set and measures that a named person of the department approved. A system that cannot be reached is listed as not evaluated, with the reason.

**Milestone 4: Evidence, models and both official languages**

Task 4.1

* Task description: Scans, workbooks and slides as evidence, read by a service that reads a page as a person sees it. The prototype reads a Word file and a PDF today.
* Deliverable: The reader of scans, workbooks and slides, with tests on files of each kind.
* Time to complete the task: 5 months: months 6 to 10. At the same time as milestones 2 and 3, and as other tasks of this milestone.
* Success criterion: The test report states the error on systems whose documents were read.

Task 4.2

* Task description: A set of hostile registrations and files, graded like the other test systems and reviewed by the security lead.
* Deliverable: The set of hostile inputs, and its results in the test report.
* Time to complete the task: 4 months: months 6 to 9. At the same time as milestones 2 and 3, and as other tasks of this milestone.
* Success criterion: The test report states how many hostile inputs were stopped.

Task 4.3

* Task description: From month 1 contract data is processed in Canada (clause 16.2 e of the draft contract) by a model deployed in a Canadian region, at its measured error. Each model is graded by the same rule on the department's systems, toward a better one in Canada.
* Deliverable: The error of each model in the test report, beside where the model processes.
* Time to complete the task: 9 months: months 6 to 14. At the same time as milestones 2, 3 and 5, and as other tasks of this milestone.
* Success criterion: The test report states the error of each model on the same systems. A model that processes in Canada passed the test, or the report says by how much it did not.

Task 4.4

* Task description: Findings and comments in French that cite the French text. The error in French.
* Deliverable: The French texts in the knowledge base. Test systems and expected findings in French.
* Time to complete the task: 7 months: months 8 to 14. At the same time as milestones 3 and 5, and as other tasks of this milestone.
* Success criterion: A card written in French gets findings in French that cite the French text. The test report states the error in French beside the one in English.

Task 4.5

* Task description: Documentation in both languages. A report as a document.
* Deliverable: The documentation in English and in French. The report of an assessment, as a document.
* Time to complete the task: 5 months: months 10 to 14. At the same time as milestones 3 and 5, and as other tasks of this milestone.
* Success criterion: The documentation is complete in both languages. A reviewer of the department gets the report of an assessment as a document.

**Milestone 5: Where it runs, and for whom**

Task 5.1

* Task description: One assessment from end to end on an organization's own hardware, with a model hosted there or in a Canadian region.
* Deliverable: The deployment on own hardware, with its steps written down, and the error measured there.
* Time to complete the task: 5 months: months 12 to 16. At the same time as milestones 4 and 6, and as other tasks of this milestone.
* Success criterion: An assessment ran on own hardware, with the error measured on the model used there.

Task 5.2

* Task description: A domain, such as human resources or finance, on each registration, with its own measures, reviewers and reports. Two organizations on one platform, each with its own standards, measures and records. An isolation test by the security lead.
* Deliverable: The domain as a field of a registration, with measures, reviewers and reports by domain. One platform that serves two organizations. The report of the isolation test.
* Time to complete the task: 6 months: months 12 to 17. At the same time as milestones 4 and 6, and as other tasks of this milestone.
* Success criterion: A report lists the systems of one domain, held against the measures of that domain. A test shows that neither organization reads what belongs to the other.

**Milestone 6: Acceptance by the department, and final report**

Task 6.1

* Task description: A penetration test by the security lead, who does not build, with one retest. The team mends what the test finds.
* Deliverable: The reports of the penetration test and of the retest.
* Time to complete the task: 3 months: months 15 to 17. At the same time as milestone 5, and as other tasks of this milestone.
* Success criterion: No open finding of high severity from the penetration test.

Task 6.2

* Task description: The department's acceptance test against the essential outcomes, where Gatehouse runs: our hosted environment in Canada, or its own tenant if Canada chose it.
* Deliverable: The test report of the department, with what was shown for each essential outcome.
* Time to complete the task: 3 months: months 16 to 18. At the same time as milestone 5, and as other tasks of this milestone.
* Success criterion: The test report of the department has a line for each essential outcome. The department signs the acceptance.

Task 6.3

* Task description: Handover: runbooks, training of the operator, the measures of Gatehouse itself held by the department.
* Deliverable: The runbooks. The training of the operator. The card of Gatehouse in the department's register, with its measures.
* Time to complete the task: 2 months: months 17 and 18. At the same time as milestone 5, and as other tasks of this milestone.
* Success criterion: An operator deploys a release from the runbooks alone: the department's own operator, if Canada hosts. The department holds the measures of Gatehouse on its own card.

Task 6.4

* Task description: The final report. Two months in hand for what was late.
* Deliverable: The final report of Phase 2.
* Time to complete the task: 2 months: months 19 and 20. No other task runs in these months.
* Success criterion: The final report is accepted.

Total time to complete Phase 2: **86 weeks**. Estimated exit level, from the list: **TRL 8**.

### Question 7, the team

Left out (above). Six rows: 4 with the status Employee and 2 with the status Subcontractor.

### Question 8, inclusivity

878 of 1,000 characters with a line break as one, 882 as two. SHA-256, first 16: `341b30f1846a46e3`.

```text
Action 1, in Phase 2. One paid co-op placement of four months for a student, through a college or university in Ottawa. It supports youth, and it is offered first to a student from another under-represented group: women, Indigenous students, students with disabilities, students of visible minorities and 2SLGBTQI+ students. It starts with milestone 3, on the test systems and the grading: real work that needs no clearance.

Action 2. Every posting and every request for a sub-contractor says that the work is remote with flexible hours, and goes to two organizations that serve under-represented groups in technology: Women in Communications and Technology, and the Black Professionals in Tech Network. The selection criteria are written before the names are read.

How it is held. The project manager reports both actions in the monthly report: done or not done, with a date.
```

### Question 9, financial controls

Left out (above).

### Question 10, commercialization strategy

2,977 of 3,000 characters with a line break as one, 2,993 as two. SHA-256, first 16: `d6216484018cd2b7`.

```text
What is sold. A yearly subscription, with help to install at a fixed price. The buyer's own pipeline installs Gatehouse in its cloud tenant from templates: the company needs no access, and no data leaves the tenant. The subscription pays for new versions, standards kept up to date and support. A first range, to test in Phase 2: 90,000 to 150,000 dollars a year, and 30,000 to 50,000 dollars for the installation.

Who buys first. The sponsoring department, then other federal institutions: the Government's register of AI uses listed over 400 systems from 42 institutions at its launch in November 2025. The directive on automated decisions is reviewed on a schedule, and each assessment must be held against every change, so a buyer needs a product, not a review done once.

The route. Phase 2 ends at level 8: a product the department has accepted on its own systems. For levels 7 to 9 the Call names the Testing Stream: within six months after Phase 2 Canada may invite the company, on the strength of its final report, and a Government organization funds a test of the product in its work. At level 9 the company applies to the Pathway to Commercialization. An invitation is not guaranteed, so the company also sells directly.

After the federal government. Gatehouse takes rules as documents: in the prototype a further framework was added, used and retired with no change to the code. So a province, a city or a regulated company brings its own rules. Phase 2 adds both official languages, a run on own hardware, and several organizations on one platform.

Why a buyer chooses it. No product page we read offers these three together: the Government of Canada instruments of the challenge, a stated rate of error, and an approval bound to the exact content approved.

Our record. CloudAgile Inc., incorporated in December 2023, has sold services since January 2024: architecture and development on .NET and Azure and advice on AI systems, for a federal department and an insurance company. It has sold no product yet: Gatehouse is its first. Its founder has delivered systems of the same kinds for clients: a public federal service with verifiable credentials, in production, and an agent framework with a human approval before anything is published. Gatehouse was built in a clean room, so all of it is the company's own, and under the draft contract the company owns the intellectual property of Phase 2. A trademark agent reviews the name before marketing.

Funding from outside the program. None. The company carries the costs of Phase 2 from its own funds.

Investments secured before. None. The founder owns the company, which pays its way from its sales.

The first year after Phase 2. Months 1 to 6: the final report that the Testing Stream selects on, a price list, a licence text, and demonstrations to two federal institutions with systems on the register, so that one may fund a test. Months 6 to 12: the first installation outside the sponsoring department.
```

## Section E

Labour cost rows. The form works out the total rate and the total.

| Labour category | Hours | Rate | Overhead | Profit | Total rate | Total |
|---|---|---|---|---|---|---|
| Architect and technical lead | 2,977 | 107.14 | 42.86 | 15.00 | 165.00 | 491,205.00 |
| Project manager and AI governance lead | 2,977 | 90.91 | 36.36 | 12.73 | 140.00 | 416,780.00 |
| Developer | 2,977 | 90.91 | 36.36 | 12.73 | 140.00 | 416,780.00 |
| Developer and architect | 2,910 | 90.91 | 36.36 | 12.73 | 140.00 | 407,400.00 |
| Student, one co-op placement of four months | 500 | 19.48 | 7.79 | 2.73 | 30.00 | 15,000.00 |
| Together | 12,341 | | | | | 1,747,165.00 |

Sub-contractor fees: two rows, 59,500.00 and 23,400.00, together 82,900.00. Material costs, shipping and travel: none.

| Other direct cost | Amount |
|---|---|
| French translation and review | 30,000.00 |
| Tools and licences: accounting, time tracking, code hosting | 10,000.00 |
| Cloud services and AI model use, in Canadian regions | 129,829.00 |
| Together | 169,829.00 |

| Table A of the form | Amount |
|---|---|
| Labour costs | 1,747,165.00 |
| Subcontractor fees | 82,900.00 |
| Material costs | 0.00 |
| Other direct costs | 169,829.00 |
| Sub-total | 1,999,894.00 |
| Maximum available funding for Phase 2 | 2,000,000.00 |
| Shipping costs, travel costs | 0.00 |
| Amount requested under ISC | 1,999,894.00 |
| Other sources of funding | None. |

The form works out the overhead as 22.69 percent of total direct costs. Its note: a rate of 40 percent or less is not negotiated with PSPC.

## How it was checked

* At 19:22 Ottawa, and again at 19:43 after Qussai had filled his part and the page was reloaded, the session held the form against the build: the 11 long boxes of Section D by SHA-256, all the same; item 8 of Section A the same; the 6 milestone titles, the 112 boxes of the tasks and the 36 boxes of the team found in the form; Section E as above; every section marked Completed, and the form said "Ready to submit".
* The first 16 characters of the SHA-256 of each text are given under it, so that the words here can be held against any copy.
* `count_boxes.py` of the seventh draft counted every box both ways against its limit: problems none.

# Question 5, material for the answer (13 November 2026)

Question 5 of the Call asks for the project risks of Phase 2 and for how each is mitigated. It is rated: 0, 5 or 10 points. It names six kinds of risk. It keeps the risks of science and technology out: those are Question 4. The words of the question and of its scale are in `docs/solicitation.md`, as the Call gives them.

Kawtar writes this answer (`docs/proposal.md`). This page is not a draft of it. It is what the repository can prove for each of the six kinds, said so that a sentence can be taken as it is, and beside it what the repository cannot say. It has no money and nothing about people. Those are Kawtar's and Qussai's.

How it is built:

* **Part 1** takes the six kinds of risk in the order of the question. For each one: the risk the repository points at, what stands against it today, what is not there, and what only Kawtar and Qussai can say.
* **Part 2** says for each sentence that ends with a letter and a number where its proof is, and which words of that file it rests on.
* **Part 3** is what a test counts in the repository itself, because no file says it: the packages, the lock file, the licence file and the like.
* **Part 4** is what five public pages say, read on 13 November 2026.
* **Part 5** is what this page does not do, and what is to decide.

A test holds Parts 1 to 3 (`tests/process/test_proposal_question_5_material.py`). A file that is named must exist, and a phrase that is quoted must be in its file word for word. The counts of Part 3 are counted again at every run. So when the repository changes, the test is red until this page follows, and it prints the sentence that is true now.

What the scale asks. The top step is given when "the potential risks" are identified and the mitigation strategies are described. The middle step is given for "minor gaps". So each of the six kinds needs its own labelled paragraph in the answer, with at least one risk and one thing that is done about it. A kind that is left out is a gap. The question asks how a risk "will be mitigated in Phase 2", and most sentences below say what stands today: the answer adds what Phase 2 does.

## Part 1. The six kinds of risk

### 1. Human Resources

**The risk.** The work rests on few people. When one of them leaves or is away, knowledge and access can go with that person. Phase 2 also needs people of the department: its reviewers, and its experts who write expected findings. Their time is not ours to plan.

**What stands against it today.**

* Every decision is written down on its day, with its reason, in one log. (H1)
* A change enters the product only through a pull request whose tests are green. So the state of the product is in the repository and not in the memory of a person. (H2)
* Each step of the deployment is written down, with a command that verifies it and with what the first deployment taught. (H3)
* An operation on the running system is asked for by a file in a pull request, and the pipeline runs it. No operation depends on the machine of one person. (H4)
* A new person starts from one page in plain words, which says what to read next. (H5)
* The person who reviews the expected findings works from a guide that asks for no knowledge of the code. (H6)

**What is not there.**

* A second person at the deployment. One person runs its steps and holds the access to the Azure resources and to the board. (H8)
* Whether another person has run those steps from the page is not in the repository.

**What only Kawtar and Qussai can say.**

* Who works on Phase 2, for how much of their time, and who stands in for whom. What was noted on the team on 4 November is in `docs/proposal.md` and is not repeated here.
* How a new person is found and brought in.
* What the department gives in people, and how that is agreed. The promises of Question 4 need its experts first (`docs/phase-2-steps.md`, package B).
* How the answer speaks of the part of the AI session. On 10 November the design and the build were handed to an AI session, with written limits on what stays with people. (H7) The scoring plan of 4 November wanted to show that a new person can carry on from the repository. Whether the work of the session since that day shows it is theirs to judge. The same entry of `docs/decisions.md` says what the proposal must not say of that work. The draft of Question 2 already says who did what, in the paragraph of its long form that begins with the words Who did it (`docs/proposal-question-2.md`). This answer, and the one on the team, must say the same.

### 2. Financial

**The risk.** The cost of the cloud and of the model follows the use, and it is known after the fact. The work is paid after it is done. The draft clauses of the Call pay by progress, at most once a month for costs incurred, or by milestone, when Canada has accepted the work of the milestone, and the contract says which (`docs/solicitation.md`). A financial proposal above the maximum of the challenge becomes the company's own contribution.

**What stands against it today.**

* Each record of a run holds the usage of the model over that run. So what an assessment costs is worked out from records, and not guessed. (F1)
* A request for a test batch says its estimate before it runs, and the log says what the batch cost. (F2)
* The services of the prototype are set to bill by use. The engine scales to no instance when there is no work. (F3) The store of records is serverless. (F4) The doors run on a consumption plan. (F5)
* The log workspace has a cap for each day. (F6)
* The minutes of the pipeline ran out once, in November. Since then a script counts them by day and by workflow, and the tests run once for a change. (F7)
* What the proof did not need was cut from the plan on its first day. (F8)
* The facts of the Call on money are kept with their source: the rule on a proposal above the maximum, and the share of sub-contractors. (F9)
* A template sets a budget for the month on the subscription, with three messages to a person: when four fifths of it are spent, when all of it is spent, and when Azure reckons that the month will end above it. It is deployed since 18 November, and no message of it was seen yet (`docs/evidence/2026-11-18-a-budget-for-the-month`). A budget tells, and it stops nothing. (F11)

**What is not there.**

* A price. The answer to Question 4 gives calls and minutes, and says that the price of the model is not verified. (F10)
* What the prototype costs in a month, and a budget of Phase 2.
* The load of a full register. Billing by use means that the cost follows the load, and that load is not measured yet. It is risk 9 of Question 4.
* A budget alert that was seen to work. The plan of 1 November asks for one (`docs/plan.md`, section 9). The closeout of week 0 says that an alert at 50 was set by hand (`docs/Week0_closeout.md`), and the template of 15 November is deployed since 18 November (step 21 of `infra/deploy.md`). The budget of week 0 is for a year, not a month (`docs/evidence/2026-11-18-a-budget-for-the-month`). No message of either was seen yet: one comes only when a threshold is passed.

**What only Kawtar and Qussai can say.**

* The budget, its reserve and the rates.
* How the company pays for the months before a payment comes. The Call pays after the work, by progress or by milestone (`docs/solicitation.md`), and the contract says which.
* Who keeps the books and who signs. Question 9 asks for the financial controls, and the two answers must say the same.

### 3. Project Management

**The risk.** The scope grows: the draft answers make thirteen promises for Phase 2, and other pages name five more things. The work depends on a department, with its tenant, its systems and its people, which the company does not steer. And a plan that is longer than the maximum of the challenge scores no point on Question 6.

**What stands against it today.**

* The plan of the prototype had, from its first day, a checkpoint with conditions and a rule for when to stop. (P1)
* It had a list of what is cut, an order in which to drop things if a week slips, and one thing that is never dropped. (P2)
* The scope has a rule: the build list does not grow because a question would read better with one more feature. (P3)
* Every promise that an answer makes for Phase 2 is listed word for word, and a test is red when an answer promises what the list does not have. (P4)
* The rule of a test is written before the test, and the result is held against it. (P5)
* Only what was tested is merged: a script merges a change only when its branch is not behind and its checks are green. (P6)
* Where each essential outcome stands is written phrase by phrase, with what is missing. (P7)
* A risk of this kind happened once, and it is on record with its cause and its cure: the pipeline stopped when the minutes of the month were used up. (P8)

**What is not there.**

* A plan of Phase 2. `docs/proposal-question-6-material.md` has a first order of the work, with no dates.
* An agreement with a department.

**What only Kawtar and Qussai can say.**

* Who decides what in Phase 2, and how the work with the department is steered. The notice says that the reviews are by phone or video (`docs/solicitation.md`).
* What is done when the people of the department have no time. One answer that the work itself allows: each new part is first graded on the invented systems, which exist, so that only its last step waits for the department (`docs/proposal-question-6-material.md`, Part 2).
* Which promises are dropped first if time runs short. The plan of the prototype had such an order. Phase 2 has none yet.

### 4. Intellectual Property

**The risk.** Something that belongs to another gets into the product: material of a client, a text under copyright, or a package whose licence does not allow the use. Or it is not clear who owns what Phase 2 makes.

**What stands against it today.**

* Nothing from a client enters the repository: no files, prompts, templates, code, names or notes. It is the first rule of the work. (I1)
* The product is built only from public documentation of Microsoft and of the Government of Canada. (I2)
* Every AI system of the register is invented, and so are the library and its patrons. (I3)
* The product ships with no official text. The organization that runs it fetches each text from its official address into a store of its own. (I4)
* The interfaces use open formats and no format of our own. (I5)
* The page of the program says that the innovator keeps the ownership of what is developed. It is a page about the program and no clause of a contract. (I6)

**What is not there.**

* A licence file, a notice file, and a list of the licences of the packages the product is built from (Part 3).
* A decision on the copies of clause texts in the repository. The review packs hold the text of each clause a reviewer reads, as a copy with its link. (I7) The terms of the Government's pages allow a copy that is not commercial, on three conditions, and ask for a written permission before a commercial redistribution (Part 4).
* A way for a text that is sold. Essential outcome 4B encourages frameworks from outside Canada, and none was added yet (`docs/outcomes-audit.md`). A standard whose text is sold cannot be fetched from a public page: the organization would bring a copy it has the right to use. To check, for each framework that an answer names.

**What only Kawtar and Qussai can say.**

* What the clauses of the Call mean for a product that is software and that the company sells to others. The Call was read for it on 14 November: the rights stay with the company, and Canada owns the prototype that is delivered and holds a licence for its own activities (`docs/solicitation.md`). This is for a person who knows the law.
* The agreements with a sub-contractor and with each person on who owns their work.
* Whether the name Gatehouse is free to use.
* How the answer speaks of code that an AI tool wrote, and what the terms of that tool say on who owns what it writes. To check on the page of its maker. The draft of Question 2 says that the code, the tests and the documents were written with an AI coding agent (`docs/proposal-question-2.md`, Part 1).

### 5. Material availability

**The risk.** For software the material is machines and capacity. In the cloud it is the capacity of a region, and of a model in Canada. On an organization's own hardware it is the machines themselves. The material of the tests counts too: the department's own systems, and expected findings for them.

**What stands against it today.**

* The prototype needs no machine of its own. Its resources are services in two Canadian regions. (M1)
* A region refused a new resource for capacity once, on the first day. The template names the other Canadian region since. (M2)
* The model is named by a setting and not by the code, and the order is written: a model is graded before it serves. So another deployment, or another model, can take its place. A second model was graded on 14 November, the one that processes in Canada and is paid by the token: it was less accurate and stayed out, which is risk 5 and risk 8 of Question 4. So a second model exists, and it is not a stand in of equal worth. (M3)
* What Microsoft documents for an organization's own hardware was read piece by piece, with the number of machines and their memory. (M4)
* The tests do not wait for material of a department: sixteen invented systems have expected findings. (M5)

**What is not there.**

* A run on an organization's own hardware. Nothing was run outside the cloud. (M6)
* The hardware that a model on such hardware asks for. The notes name it as not read. (M7)
* The same model. The model the error was measured on is not in the catalogue that Microsoft documents for own hardware. (M8)
* The capacity that a full register needs. It is risk 9 of Question 4.

**What only Kawtar and Qussai can say.**

* Who brings the machines for a deployment on premises, the department or the project, and by when.
* What the plan does while they are not there. The promise of Question 1b names two ways: a model that is hosted on premises, or one in a Canadian region.
* When the department gives its systems and its expected findings (`docs/phase-2-steps.md`, packages A and B).

### 6. Supply chain issues

**The risk.** Software is built from the parts of others: packages, base images, steps of the pipeline, services of a cloud, and a model. A part can change, be withdrawn, or be tampered with. Nearly all parts of the prototype come from one supplier.

**What stands against it today.**

* Every package is named with one exact version, in the code that runs and in the tests (Part 3).
* The pipeline signs in to Azure with a token of its own run. The one stored secret that workflows name is no key: it is the name of the account that is told of a red daily check. It is kept as a secret because GitHub hides the value of a secret in the log of a run (Part 3).
* The image of the engine names the commit it was built from. (S1) Each record names the commit of the code that made it. (S2) So a finding leads back to the exact code.
* A check holds the running resources against written rules: who may hold which role, and what starts each function of the door. (S3)
* The model, the store of evidence and the scan of what a person wrote each stand behind an interface of the code. (S4)
* The formats are open standards, so another system does not depend on a format of ours. (S5)
* Where the code is tied to one service, the notes say so: no interface stands in front of the message bus. (S6)

**What is not there.**

* A lock file. Without it, the packages that a package brings with it are not fixed (Part 3 and Part 4).
* A file for a robot that proposes updates, and a bill of materials (Part 3).
* A digest for the base images. They are named by a tag (Part 3). The steps of others in the pipeline are named by a commit since 14 November 2026, each with its version beside it, so a tag that is moved changes nothing that runs (Part 3).
* A stable version of every package. One package of the code that runs is a beta, and one package is used in two versions (Part 3).
* A stable counterpart for every piece on an organization's own hardware. Four pieces have one that Microsoft marks as preview. (S7)
* A second supplier. The retirement of a model version by its maker is risk 5 of Question 4, and it is not repeated here.

**What only Kawtar and Qussai can say.**

* Which of these gaps Phase 2 closes, and in which milestone.
* What the department asks of a supplier before software runs in its tenant. To ask.
* Whether the plan needs a second cloud or a second maker of models, or says plainly that it has one.

## Part 2. Where the proof of each sentence is

One row for each sentence of Part 1 that ends with a letter and a number. The words in quotation marks are in the file named, word for word. The letter is the kind of risk: H, F, P, I, M and S, in the order of Part 1.

| Proof | What Part 1 says | The file | The words it rests on |
|---|---|---|---|
| H1 | Every decision is in one log, with its day and its reason | `docs/Gatehouse_in_plain_words.md` | "every decision with its date and reason. This is the project's memory." |
| H2 | A change enters only through a pull request whose tests are green | `CLAUDE.md` | "Every change by pull request, even when working alone. CI must be green to merge." |
| H3 | Each step of the deployment is written down, with a command that verifies it and what the first deployment taught | `infra/deploy.md` | "Every step ends with a verify command; do not move on until it prints what the comment says." and "What that run taught, so the next person does not relearn it" |
| H4 | An operation is asked for by a file in a pull request, and the pipeline runs it | `CLAUDE.md` | "Requests for operations the pipeline runs by pull request" |
| H5 | A new person starts from one page in plain words | `docs/Gatehouse_in_plain_words.md` | "Start here if you are new" |
| H6 | The reviewer of the expected findings needs no knowledge of the code | `docs/review-guide.md` | "You know the instruments. You do not need to know the code." |
| H7 | On 10 November the design and the build were handed to an AI session, with written limits | `docs/decisions.md` | "Qussai hands the design and the build to the Claude session, and operations run by pull request" and "What stays with people, because only a person can do it or the bid needs it" |
| H8 | One person runs the steps of the deployment | `CLAUDE.md` | "The steps in infra/deploy.md are his, in Cloud Shell." |
| F1 | Each record holds the usage of the model over its run | `interfaces/openapi.json` | "Model usage over the run." |
| F2 | A request for a batch says its estimate, and the log says what the batch cost | `docs/decisions.md` | "the request says the estimate" and "What it cost." |
| F3 | The engine scales to no instance when there is no work | `infra/10-hub.bicep` | "minReplicas: 0" |
| F4 | The store of records is serverless | `infra/06-cosmos.bicep` | "EnableServerless" |
| F5 | The doors run on a consumption plan | `infra/09-intake.bicep` | "tier: 'FlexConsumption'" |
| F6 | The log workspace has a cap for each day | `infra/03-monitoring.bicep` | "One GB a day keeps the workspace inside the budget." |
| F7 | The minutes of the pipeline ran out once, and a script counts them since | `docs/decisions.md` | "GitHub stopped the pipeline when the minutes of the month were used up, and CI now runs once for a change" and "scripts/pipeline_minutes.py prints the count above, by day and by workflow" |
| F8 | What the proof did not need was cut from the plan | `docs/plan.md` | "Cut until after 22 December: Redis and both caches" |
| F9 | The facts of the Call on money are kept with their source | `docs/solicitation.md` | "A financial proposal above the maximum becomes the supplier's co-investment commitment" and "plan sub-contractor costs at or under one third of the financial proposal" |
| F10 | The price of the model is not verified | `docs/proposal-question-4.md` | "The price of the model is not verified" |
| F11 | A template sets a budget for the month, with three messages to a person | `infra/20-budget.bicep` | "A budget tells. It stops nothing" and "thresholdType: 'Forecasted'" |
| P1 | The plan had a checkpoint with conditions and a rule for when to stop | `docs/plan.md` | "Stop rule for this date: on 14 November" and "Go if all four are true" |
| P2 | It had a cut list, a drop order, and one thing that is never dropped | `docs/plan.md` | "If week 4 slips: first drop the MCP server to a written interface" and "Never drop the human review." |
| P3 | The build list does not grow because a question would read better | `docs/proposal.md` | "The build list does not grow because a question would read better with one more feature." |
| P4 | Every promise for Phase 2 is listed word for word, and a test holds the list | `docs/phase-2-steps.md` | "A promise in one answer that is no milestone of the plan is a hole" and "turns the test red until this page follows" |
| P5 | The rule of a test is written before the test | `docs/test-report.md` | "The rule of the test was logged before the run, and it passes" |
| P6 | Only what was tested is merged | `CLAUDE.md` | "It merges only a branch that is not behind main and whose checks are green, so what was tested is what lands." |
| P7 | Where each essential outcome stands is written phrase by phrase | `docs/outcomes-audit.md` | "every phrase of an essential outcome is a claim the proposal must prove" |
| P8 | The pipeline stopped once, and the cause is on record | `docs/decisions.md` | "nobody counted the minutes" |
| I1 | Nothing from a client enters the repository | `CLAUDE.md` | "Nothing from any client enters this repository, ever: no files, prompts, templates, code, names or notes." |
| I2 | Built only from public documentation of Microsoft and of the Government of Canada | `CLAUDE.md` | "Build only from Microsoft and Government of Canada public documentation." |
| I3 | Every AI system of the register is invented, and so are the library and its patrons | `CLAUDE.md` | "Every registered AI system in register/ is invented, and so are Tamarack Public Library and its patrons." |
| I4 | The organization that runs the product fetches each official text from its official address | `docs/standards.md` | "fetched from the official urls in the manifest" |
| I5 | Open formats and no format of our own | `docs/plan.md` | "no proprietary format of our own" |
| I6 | The page of the program says that the innovator keeps the ownership | `docs/solicitation.md` | "As the innovator, you retain ownership of any IP developed during the process" |
| I7 | The review packs hold a copy of each clause text with its link | `docs/review/README.md` | "Each row has the clause with its link and its text" |
| M1 | The resources of the prototype are services in two Canadian regions | `docs/test-report.md` | "The resources of the prototype's resource group are in Canada Central or Canada East" |
| M2 | A region refused a new resource for capacity once, and the template names the other since | `infra/deploy.md` | "Canada Central refused new Cosmos DB accounts for capacity on 1 November. The file defaults to Canada East." |
| M3 | A model is named by a setting, and it is graded before it serves. The first one that was graded this way did not pass | `docs/spoke-design.md` | "A judge is named with its account, and it is graded before it serves" and "The operator names judges in App Configuration" and "The first judge that was graded this way did not pass (14 Nov 2026)." |
| M4 | What Microsoft documents for own hardware was read, with the number of machines and their memory | `docs/on-premises-notes.md` | "1 to 64 machines are supported." and "A minimum of 32-GB RAM per machine" |
| M5 | Sixteen invented systems have expected findings | `docs/review-guide.md` | "Sixteen invented systems of an invented library have such a key" |
| M6 | Nothing was run outside the cloud | `docs/on-premises-notes.md` | "Nothing of it was run anywhere else." |
| M7 | The hardware that a model on own hardware asks for is not read | `docs/on-premises-notes.md` | "The hardware that Foundry Local on Azure Local asks for, and its price." |
| M8 | The model the error was measured on is not in the catalogue for own hardware | `docs/on-premises-notes.md` | "The model the error was measured on is not in this catalog." |
| S1 | The image names the commit it was built from | `src/Gatehouse.Hub/Dockerfile` | "The commit of main this image was built from." |
| S2 | Each record names the commit of the code that made it | `docs/test-report.md` | "A record names the commit of the code that made it" |
| S3 | A check holds the running resources against written rules | `CLAUDE.md` | "a check of the live resources against the data rules" and "who may hold which role on what" and "what starts each Function of the door" |
| S4 | The model, the store of evidence and the scan each stand behind an interface | `docs/on-premises-notes.md` | "An Azure OpenAI deployment in a Foundry project, behind `IJudge`" and "Behind `IEvidenceStore`" and "behind `IPromptShield`" |
| S5 | The formats are open standards | `docs/plan.md` | "OpenAPI 3.1 for the doors, CloudEvents 1.0 for the events, JSON Schema 2020-12 for every shape" |
| S6 | No interface stands in front of the message bus | `docs/on-premises-notes.md` | "No interface stands in front of the bus." |
| S7 | Four pieces have a counterpart on own hardware that Microsoft marks as preview | `docs/on-premises-notes.md` | "Four pieces have a counterpart that the pages mark as preview" |

## Part 3. What the test counts in the repository

No file says these things, so the test counts them at every run. The sentence in the second column is the one the test works out. When the repository changes, the test prints the new sentence.

| Count | What is true today | How it is counted |
|---|---|---|
| N1 | 17 packages in the code that runs and 3 in the tests, each named with one exact version. | The package references of the project files under `src` and `tests`. A version with a star or a bracket is not exact |
| N2 | 1 package of the code that runs is a version before a release: Azure.AI.OpenAI 2.9.0-beta.1 in Gatehouse.Hub. | A version with a word after a hyphen |
| N3 | 1 package of the code that runs is used in 2 versions: Azure.AI.OpenAI. | The same name with more than one version under `src` |
| N4 | No lock file. | No file named packages.lock.json |
| N5 | No file for a robot that proposes updates. | No dependabot file under `.github`, and no renovate file |
| N6 | No bill of materials. | No file whose name holds sbom, spdx or cyclonedx |
| N7 | No licence file and no notice file. | No file at the root whose name begins with LICENSE, LICENCE, NOTICE, COPYING or THIRD-PARTY |
| N8 | 2 base images, each named by a tag and none by a digest. | The lines that begin with FROM in every Dockerfile |
| N9 | 5 steps of others in the pipeline, 5 named by a commit. | The lines with uses in the workflows |
| N10 | 4 workflows name a stored secret. They name 1 secret: TELL_A_PERSON_WHO. The 11 workflows that sign in to Azure ask for a token of their own run. | The workflows that hold the word secrets followed by a dot, and the names that follow it. Each workflow with the login step holds id-token: write |
| N11 | A template sets a budget alert: infra/20-budget.bicep. | The Bicep files that name Microsoft.Consumption/budgets |

## Part 4. What five public pages say

Read on 13 November 2026. The first page was read through a tool that returns the text of a page and gives long sentences in pieces. The other four were read through the Microsoft Learn connector. The words in quotation marks are the words of the page as the tool gave them. **Before a sentence of this part goes into the form, a person reads it on the page.**

| Page | What it says | Why it matters here |
|---|---|---|
| The terms of the Government of Canada's pages: canada.ca/en/transparency/terms.html. Its page details say 5 September 2025 | Under the heading "Ownership and usage of content provided on this site": a copy that is not commercial needs no permission, on three conditions. In the words of the tool: care that the copy is accurate, the complete title and the author, and a statement that it is a copy of the version at its address. For the other case the page says "you may not reproduce materials on this site, in whole or in part, for the purposes of commercial redistribution" without a written permission, and "please contact the institution responsible for that content by referring to the institutions list." | Kind 4. The review packs hold copies of clause texts, each with its link. Whether a product that fetches the texts into the store of the organization that runs it redistributes them is a question for a person who knows the law. To check as well: the terms at the foot of the page of each instrument |
| NuGet, package references in project files: learn.microsoft.com/nuget/consume-packages/package-references-in-project-files | With the property RestorePackagesWithLockFile, "NuGet restore will generate a lock file (packages.lock.json) at the project root directory that lists all the package dependencies." In locked mode, "restore will either restore the exact packages as listed in the lock file or fail if you updated the defined package dependencies for the project after lock file was created." | Kind 6. It is what the missing lock file would give |
| Billing in Azure Container Apps: learn.microsoft.com/azure/container-apps/billing | "When a revision is scaled to zero replicas, no resource consumption charges are incurred." | Kind 2, the engine |
| Azure Cosmos DB serverless: learn.microsoft.com/azure/cosmos-db/serverless | "you're charged only for the request units (RUs) that your database operations consume and for the storage that your data consumes". The same page: "The tradeoff is that your costs become less predictable because you're billed based on the number of requests that your database processes." | Kind 2, the store of records. The second sentence is the risk in Microsoft's own words |
| Azure Functions Flex Consumption plan: learn.microsoft.com/azure/azure-functions/flex-consumption-plan | "When running in on demand mode, you are billed only for the amount of time your function code is executing on your available instances." | Kind 2, the doors |

## Part 5. What this page does not do, and what is to decide

| What | Why it matters | What this page does |
|---|---|---|
| It is no answer | The question asks how each risk "will be mitigated in Phase 2". Most sentences of Part 1 say what stands today | For each gap of Part 1, Kawtar and Qussai decide whether Phase 2 closes it. What is promised here must be a milestone of the plan, Question 6 |
| It gives no likelihood and no impact | The draft of Question 4 gives both for each risk, in plain words. The two answers will be read together | To decide: the same words in both answers, or none in this one |
| It leaves four things to Question 4 | The cost and the time of a full register (risk 9), a model version that its maker retires (risk 5), a model on an organization's own hardware (risk 5 and Question 1b), and a prompt that is processed outside Canada (risk 8) each have a side that is a project risk | Part 1 names each where it touches a kind, and does not repeat it. The two answers must not say one thing twice, and must not differ |
| It says nothing about people and money | Three of the six kinds are about them first | Each kind ends with what only Kawtar and Qussai can say. Questions 7 and 9 ask for the team and for the financial controls: one answer must not say what another does not |
| The counts move | A package that is added, or a lock file, changes Part 3 | The test is red until the page follows |
| The words of the Call | Since 14 November `docs/solicitation.md` keeps the words of the Call, page 53. They are the words of the page of the challenge, with another name for the offeror | To check: the limit of the form for this question |

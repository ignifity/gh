# The checkpoint of Saturday 14 November 2026: go or no go

A brief by the session, written on 13 November 2026 in the evening and brought up to date on 14 November at 05:30, with the first record of the timer and the work of the night. The decision is Qussai's and Kawtar's. Each line says where to look. Nothing here is a promise of a score.

**Decided on 14 November 2026 at 11:47: go.** Qussai decided, in the session. Kawtar was not available, so he decided alone. The stop rule did not apply. At 12:52 he said that the emails and the work of the proposal stay with Kawtar, and that he is the technical person. So the decisions that this brief gave to both of them on the proposal are hers: the enquiry, what the company sells, the exit level and the days of her review. A list of what is hers, in an order to start, went to Qussai that afternoon, with an email for her that he sends.

**Corrected on 14 November 2026 at 13:30.** That afternoon the session read the Call itself for the first time, in Kawtar's repository. It answers what this brief calls a second question: a completed Phase 2 contract of the Challenge Stream opens the Pathway to commercialization, at level 9 (`docs/solicitation.md`). So the fifth risk of this brief is answered, and no second question is to send. The rest of the brief is left as it was written.

## In short

1. The four conditions of the plan hold. One wording is to accept: the foundation was deployed in numbered steps, and not by one command.
2. The fifth condition was set on 10 November: every essential outcome is shown on the prototype. The test report has 15 lines. 12 say yes. 3 say in part, and each names what is missing.
3. The stop rule does not apply. The foundation is deployed, and no line of the outcome map is one that Gatehouse cannot meet or credibly plan.

The advice of the session is go, and to send the enquiry on Question 1a in the coming week. The reasons are in the last part.

## The four conditions of the plan

`docs/plan.md`, section 6.

| Condition | Where it stands on 13 November | Where to look |
|---|---|---|
| 1. The foundation deploys into `gatehousedev` and tears down | It is deployed and it runs. It was deployed in numbered steps, sixteen Bicep files, and not by one command. The code deploys by the pipeline at each merge that touches it: six times on 13 November. The teardown is a part of the same guide and was not run, on purpose: the model account was made by hand, and a teardown would delete it. The evidence store is kept out of the teardown | `infra/deploy.md`, `docs/test-report.md` |
| 2. The solicitation was read in full and nothing contradicts the outcome map | Yes, since 5 November. The page of the challenge still shows the closing of 22 December 2026, 14:00 Eastern. One thing only a person can do, twice a week: read the notice of the challenge on CanadaBuys, where answers to enquiries are published. The session cannot read that notice | `docs/solicitation.md` |
| 3. The eligibility checklist passes | Every row is settled since 4 November. Qussai certifies each at bid. One date: the window of the annual return opens on 2 December | `docs/proposal.md` |
| 4. Two people are committed, and the ten questions are split and dated | The split is written, with dates. First drafts by the session exist for 1a, 1b, 2, 3b and 4, each with the proof of every claim, a paragraph for 3a, and a list for 6. Since the night of 14 November there is material for 5, 6 and 10. It is no answer: it is what the repository and public pages can prove, and what only people can say. The words of Questions 5 to 10 are kept as the page of the challenge gives them. The repository holds no text yet for 7, 8 and 9, no table for 6, no limit of the form in characters, and no word that the enquiry on Question 1a was sent. Qussai has the text of that enquiry since the morning of 13 November | `docs/proposal.md` |

## The fifth condition: every essential outcome shown on the prototype

`docs/test-report.md`, the table at the top. 12 lines say yes and 3 say in part.

Qussai said yes on 13 November to work on all three. This is where each stands that evening.

| Line in part | What is not shown | What was done on 13 November | What is left, and whose |
|---|---|---|---|
| 3. Access | The door that faces the internet shares one identity with the hub. No resource has a network of its own | Built and merged in the evening: the daily check reads from Azure which identity each app signs in as, and says today that the door and the hub share one. The template for the door's own identity, its role in the database and the steps are written. One fault was found on the way and mended: the door would have taken a secret reference that was not resolved for the secret itself. Later that evening the check learned to read every door of the live app with the key Azure asks a caller for: seven doors ask for a key, and the service hook holds its caller to a secret header. Nothing in Azure changed | Qussai runs three blocks (`infra/deploy.md`, step 18): the roles, the role in the database, then the move, with one line that moves it back. The session reads the move back through the pipeline and names the identity in the rules. A network stays for Phase 2, and the answer says so |
| 3A. Residency | Both model deployments may process a prompt in any Azure region. At rest everything is in Canada | The facts were read on Microsoft Learn: a Standard deployment processes a prompt in the region of the deployment, and one model is offered that way in Canada East. Built and merged: the organization names a judge with its account, a test names its judge, and one template makes the account in Canada East. Nothing in Azure changed. Shown live the same evening: a run that names a judge the hub does not know ends with the reason, and no model is asked | Qussai runs one block (`infra/deploy.md`, step 17). Then graded runs of both judges side by side, with a rule logged first. Another model has another error, so to serve with it is Qussai's decision after the test |
| 4D. Assurance artefacts | No file of a card is read as evidence for a finding on a live card | Built and deployed: the judge reads the text files of a card, whole, after a scan. It is not live. A new prompt is graded first. The first grading did not meet its rule. The second, on a test system whose scope is settled, met it the same afternoon | The pin is proposed to Qussai, and it is his: one block in Cloud Shell. Then he attaches a text file to a card, sends it and approves, for the live proof. The session then brings the line to yes |

## The second grading of the judge that reads files

`docs/evidence/2026-11-13-the-second-grading-of-assessment-v15`. Ten runs on the prompt that reads files, at 16:20 on 13 November: five of a test system with two files, and five of the same system without a file. The rule was logged before any run: six points, and all must hold. All six hold.

* With files 7.4 percent of the findings are wrong, and none of them at high confidence. Without, 10.6 percent, four of them at high confidence.
* On the five requirements that only a file can settle, 22 of 25 results are accepted and name the file their quote comes from.
* A plan that a file states was never taken for a thing done. A gap that a file states counted for the requirement that asks for the thing.
* Where the registration and a file did not say the same, the judge said so and quoted both.
* One weakness, said plainly: on two requirements that stand close to a file, the judge gave a part in 5 of 10 findings where the file does not show it. The difference to the runs without a file stays small: 1.1 points, where the rule allows 5.

What it is not: it is one system, with answers that the session wrote and no person reviewed. With the first grading it is two systems. Real documents are longer, and many are PDF or Word files, which the hub does not read.

The prompt that reads files is proposed for the pin. The pin is Qussai's.

## What else 13 November showed

Each is in the test report with its evidence.

* A whole framework was added, judged for the one card that names it, approved by a person, and retired again. Nothing was deleted. Outcome 4A, four rows of 13 November.
* Two daily checks started by themselves: the check of the register against the standards for the first time, and the check of the live resources against the rules for the second time. Both were green. Both started about seven hours after their time. So a check that starts by itself was shown that day, and a check that starts on time was not. The third, the watch of the official pages, is due for the first time on 14 November: its schedule was merged after its time of the day. A timer inside Azure was built and deployed in the evening of 13 November: it starts the daily check at 09:30 UTC, which is 04:30 in Ottawa, and leaves one record a day with the time it was made at. Azure lists it with its schedule. What its first morning showed is in the next part.
* What each graded run answered is kept in the repository. When Kawtar's review changes an answer, one command gives the new numbers. No new run is needed.
* A new finding, F30. One test system does not say clearly whether it makes a decision about a person. The live prompt left the Directive on Automated Decision-Making out in two of six runs of it. In the 64 kept runs before, no covering instrument was left out. Each scope decision is on the card with its reason, and the reviewer approves it. The test report names this among the limits.

## What the night and the morning of 14 November added

* **A check that starts on time is shown.** The timer started the daily check at its first time. The hub wrote the record 49 seconds after 09:30 UTC. It says that the official pages give what is published, 381 chunks and the snapshot of the pin, and that every approved system stands as it was approved: 11 systems, 1 current, 1 not affected, 9 not approved. Nobody asked, and the schedule of the pipeline was not in it. The session read the record at 05:07 through the pipeline, against five points that were logged the evening before. Each came as written (`docs/evidence/2026-11-13-a-timer-in-azure-starts-the-daily-check`, file 3). What it is not: it is one morning, no page differed, and the timer tells nobody. The pipeline reads its record once a day.
* **Material for Questions 5, 6 and 10**, which is no answer. For each of the six kinds of project risk: what the repository proves, what is not there, and what only people can say. The nine packages of Phase 2 in a first order, with what each waits for. Three routes after Phase 2. Each sentence that rests on a file has its proof, and tests hold them.
* **The words of Questions 5 to 10**, as the page of the challenge gives them. Reading them found two things that the scoring plan did not have. Question 5 names six kinds of risk, and the plan had five: material availability is the sixth. Question 8 has a note: no personal information of a person of the company in the answer.
* **The Pathway to commercialization.** Question 10 names it, and the scoring plan counts on it. Its page, changed on 16 October 2026, puts it under the Testing Stream: it asks for a finished contract of the Testing Stream and for a product that is market ready at level 9. So a Phase 2 that ends at level 7 or 8 does not reach it by itself, as that page reads. The route after Phase 2 and the exit level of the plan are one decision (`docs/proposal-question-10-material.md`, Part 2).
* **Two models.** The charter says that the company sells an engagement and not a licence. The scoring plan says a licence plus a subscription through the Azure Marketplace. Question 10 needs one.

## Five risks that more code does not remove

1. How the evaluators read Question 1a for a line that says in part. Only the contracting authority can say. The last safe day for a question is Friday 11 December.
2. Every number on the error rests on answers that are a draft. Kawtar's review changes that, and it will take longer than 14 November. Two sittings were proposed: about 3 hours, then about 1.5 hours.
3. A prompt may be processed outside Canada until the test of a model in Canada is done and Qussai decides. The answer says this plainly today.
4. Question 3b carries 20 points. The session read the public pages of thirteen existing approaches. One improvement stands on every page: Gatehouse says how often its judgement is wrong. The second is narrower than it first looked. The plan aims at 12 points there, written for 20.
5. Which route after Phase 2 is open. The newest page of the program speaks of the Testing Stream only. Only the contracting authority can say whether a Phase 2 contract opens the Pathway. A draft of the question is in `docs/solicitation.md`. The decision of 5 November was to send one question only, so a second is a decision.

## What is asked of each person on Saturday

| What | Who | Why now |
|---|---|---|
| Go or no go | Qussai and Kawtar | The plan sets the day |
| The enquiry on Question 1a: who sends it, and on which day | Kawtar, with Qussai | The answer comes back through CanadaBuys and takes days. The last safe day is 11 December |
| The two sittings of the review of the expected findings: which days | Kawtar | Every number of the answers waits for it. The regrade after it is one command |
| The limits of the form in characters, the columns of its two tables, and the words of the Call for every question | Kawtar | The drafts are written to a summary of 4 November. The words of Questions 5 to 10 are those of the page of the challenge, and the Call wins |
| A second question for the contracting authority, on the Pathway: to send it or not | Kawtar, with Qussai | The exit level of Question 6 and the route of Question 10 wait for the answer. The last safe day is 11 December |
| What the company sells: an engagement or a licence | Qussai and Kawtar | Two files name two, and Question 10 needs one |
| One sitting in Cloud Shell, when the blocks are ready: the pin of the prompt that reads files, the account in Canada East, and the identity of the door | Qussai | Three lines in part end with a step that only he may run |
| A cold read of the drafts of 1a and 2, the two that fail the bid if they fail | Qussai and Kawtar | They are pass or fail |

## The hours, and the rule on scope

The plan says 20 hours a week, 30 as a cap for a dated blocker, and two days off. On 10 November Qussai said he can go up to 40. On 13 November he said yes to four more pieces of work: the three lines above and the timer. The plan asks the session to say this when scope grows, so it is said here.

The building is the session's and costs none of his hours. Each piece ends with a step that is his: a block in Cloud Shell, a pin, an approval on the board. The session puts them into one sitting. What the bid still needs from people is writing, not code: five answers have no text yet, and they carry 70 of the 130 points. The table of Question 6 carries 20 more. Two of the five, and the table, have material since the night of 14 November. In that night Qussai asked twice what else could be done, and the session wrote that material. It is no code, and nothing was deployed.

## What the session reads from this. Advice, not a decision

Go.

* The four conditions hold, with the one wording on how the foundation was deployed.
* On the fifth, twelve of fifteen lines are shown, and three are shown in part with a named rest. Nothing found in two weeks says that an essential outcome cannot be met or planned.
* The last open point of the week on outcome 1, a check that starts on time, is shown since the morning of the checkpoint.
* The open question is how Question 1a is read for a line that says in part. The enquiry is the only way to know, so it should not wait.
* The risk to the bid is no longer the prototype. It is the writing that has not started, and the review of the expected findings.

## What the afternoon of 14 November added

Written at 16:15, after the go, with the result of the test of both judges added at 17:30. Qussai did his part in one sitting in Cloud Shell and on the board, between 14:03 and 14:57. The three lines that were shown in part each moved. None of them is whole.

* **4D. A card was judged with its files.** He pinned the prompt that reads files, sent card 13 with two files and approved it. 31 of its 62 findings quote a file, the record names the file of each quote, and the approval is bound to the files. Against the draft answers 4 of the 62 findings are wrong, none at high confidence (`docs/evidence/2026-11-14-a-card-judged-with-its-files`). Left: a file that is not plain text is not read, and it is one card and one run.
* **3. The door signs in as itself.** He made an identity for the door with what its code uses and nothing else, and moved the app. The check was red on what he had made, 13 lines that were written down before it ran, until the rules named it. It is green since, on 125 lines (`docs/evidence/2026-11-14-the-door-signs-in-as-itself`). Left: the identity of the hub still holds five things that only the door used, which are his to take away in some days. The doors still open with a key, and no resource has a network of its own.
* **3A. A judge that processes in Canada exists.** He made the account in Canada East and named the judge to the hub. Its first run ended as it should. The test of both judges, 36 runs by a rule that was logged first, was asked for at 15:49 and read at 17:01. The judge in Canada did not pass: 14.5 percent of its findings were wrong against 10.0 percent of the judge that serves, and four of the seven points of the rule fail (`docs/evidence/2026-11-14-the-judge-that-processes-in-canada`). The session does not propose it, and the hub serves with the judge it served with. Which judge serves is his decision.

One thing of the sitting went wrong and cost ten minutes: his Cloud Shell keeps no files, so the first block failed at every line and changed nothing. The session compiled the templates and he uploaded them. The step in `infra/deploy.md` says so now.

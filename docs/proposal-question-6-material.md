# Question 6, material for the plan table (13 November 2026)

Question 6 of the Call asks for a feasible project plan of Phase 2, in a table of the form. It is rated: 0, 10 or 20 points. The words of the question and of its scale are in `docs/solicitation.md`, as the Call gives them.

Kawtar structures this answer, and Qussai supplies the milestones (`docs/proposal.md`). This page is not a plan. `docs/phase-2-steps.md` lists every promise that a draft answer makes for Phase 2 and sorts them into nine packages of work. This page puts those packages in a first order: what each can start on, what it cannot end before, what can run at the same time, and what would show it done. It has no dates, no effort and no money. Those are Kawtar's and Qussai's.

How it is built:

* **Part 1** is what the question asks of the table, and what its scale punishes.
* **Part 2** is the nine packages in a first order.
* **Part 3** is what can run at the same time, which the question asks to indicate.
* **Part 4** is what other pages name for Phase 2 and no answer promises.
* **Part 5** is the exit level, which the question asks to indicate.
* **Part 6** is where the words of other files that this page rests on are.
* **Part 7** is what this page does not know, and what is to decide.

A test holds the page (`tests/process/test_proposal_question_6_material.py`). The packages are the ones of `docs/phase-2-steps.md`, by letter and by name. Every package that another one waits for exists, and no package waits for itself, also not through others. The order of Part 3 and the longest chain are worked out from the table of Part 2 at every run. So a row that is changed in Part 2 turns the test red until Part 3 follows.

## Part 1. What the question asks of the table

The question has three sentences. The first asks to "Demonstrate a feasible Phase 2 project plan by completing the table in the Proposal Submission Form." The second asks to "Indicate if any milestones and activities will be completed concurrently;". The third asks to "Indicate the estimated exit TRL at the completion of Phase 2."

The Call does not say which columns the table of the form has. To check, by the person who opens the form. For another route the Call shows a table of a plan of Phase 2: a column for the milestones, one for the activities, one for the time and one for the success criteria, with a Gantt chart (`docs/solicitation.md`). The last column of Part 2 below is such a success criterion.

The scale has three steps. No point is given when a feasible plan is not shown, or when "the project plan exceeds the maximum duration indicated in the Challenge Notice". Ten points are given when the plan is "not clearly demonstrated and/or includes gaps". Twenty are given for "a feasible project plan for Phase 2".

What a gap is, in the reading of the session. An evaluator reads the plan beside the other answers. Three things would be a gap:

1. A promise that an answer makes and no milestone carries. `docs/phase-2-steps.md` and its test guard this.
2. A milestone that needs something that no earlier milestone gives. Part 2 and Part 3 guard this.
3. An exit level that no milestone reaches. Part 5 is about this.

## Part 2. The nine packages, in a first order

The letters and the names are those of `docs/phase-2-steps.md`, Part 2. "Can start" says what must be there before the work on a package begins. "Cannot end before" says which other package must have ended before this one can show that it is done. The last column is a proposal of the session, made from the words of the promises: something that can be shown to the department, so that a milestone ends with a proof and not with a date alone.

| Package | What it is | Can start | Cannot end before | What would show it done |
|---|---|---|---|---|
| A | Into a department | At the start | Nothing of this list | An assessment of one of the department's own AI systems, on its own board and in its own tenant, that one of its own reviewers approved or rejected. The record names the reviewer and the content that was approved |
| B | The error, measured by the department | When A has registered systems of the department and named its reviewers | A | The test report of the department states the error for each instrument, against expected findings that its own people wrote. The measure holds the threshold that the department set |
| C | Findings that hold still | At the start | A, for the load of a full register | After a change of the standards, a reassessment judges again only the findings that the change touches, and the record says how many were kept. The reviewer sees where runs disagree. The test report states the calls and the time of a full register |
| D | The model | At the start, on the invented systems | B, for the error on the department's own systems | The test report states the error of each model on the same systems. A deployment that processes in Canada was graded before it served |
| E | The official texts | At the start | Nothing of this list | A person is told at the hour of the daily check when the official pages no longer give what is published, and not hours later by a schedule of the pipeline. The record of each day already says whether they do, and a red check of the pipeline already opens an issue for a named person. The French pages of this promise are counted under H |
| F | What the assessment reads | At the start, on the invented systems | B, for systems with real documents and answers that a person reviewed | The test report states how many of a set of hostile registrations were stopped, and the error on systems whose documents were read as evidence |
| G | Where it runs, and for whom | At the start, for the design. On premises when the machines are there | A and D | One assessment from end to end on an organization's own hardware, with the error measured on the model that is used there. Two organizations on one platform, and a test that shows that neither reads the standards, the measures or the records of the other |
| H | Both official languages | At the start | B, for the error in French | A card written in French gets findings and comments in French that cite the French text. The documentation is in both languages. The test report states the error in French beside the one in English |
| I | Reports and collaboration | At the start | A, for the tool of the department | A message that Gatehouse sends into the collaboration tool of the department when a card needs a person, and a report as a document |

Three notes on the table.

* Packages D and F are built and graded on the invented systems first. Those systems exist, with expected findings. So when the people of the department are late with theirs, the last step of D and F waits, and their work does not. H can do the same once the invented systems have a registration in French, which is not written yet.
* The load of a full register, in C, could also be measured on an invented register of that size. Then C waits for nothing of this list. To decide.
* A promise that is kept before Phase 2 starts leaves its answer, and the test of `docs/phase-2-steps.md` then asks that it leaves that list. Its part of a row leaves this page with it.

## Part 3. What can run at the same time

Every package but B can start at the start. So the work itself does not force an order of the starts. What really runs side by side is first a question of how many people work at once, and this page does not know that. It says only what the work allows.

What the work does force is the order of the ends:

| The end comes | Packages | Why |
|---|---|---|
| First | A, E | They wait for nothing of this list |
| Second | B, C, I | Each waits for the department of A with its last step |
| Third | D, F, H | Each waits for the expected findings of B with its last step |
| Fourth | G | It waits for A and for the model of D |

The longest chain is A, then B, then D, then G: four packages that cannot end side by side. The other five can each run beside that chain. So the table of the form can indicate that C, E, F, H and I run concurrently with the chain, and that the four packages of the chain overlap in their work and end one after the other.

What follows for the plan. The end of Phase 2 hangs on the chain, and the chain begins with the department: its tenant, its systems and its people. A plan that puts the agreement with the department and the registration of its systems first, and that shows what the team builds on the invented systems while it waits, answers the largest project risk of Question 5 inside the plan itself.

## Part 4. What other pages name for Phase 2, and no answer promises

`docs/phase-2-steps.md`, Part 3, lists five things that other pages name for Phase 2 and that no draft answer promises. They are not repeated here. To decide for each: a milestone, or not in Phase 2.

Three of the five are sorted under package A in that list. Two of those are about access and security: a sign in with Microsoft Entra ID on the doors, and a network of its own for each resource. Of the first, the sign in itself is on in the prototype since 18 November 2026, and what is left for Phase 2 is one identity for each system that calls. A third, a separate identity for the door that faces the internet, was on the list until 14 November 2026 and is done on the prototype since. A department may ask for the two before software runs in its tenant. If it does, they come before the first milestone of A and not after it. To ask the department, or to state as an assumption of the plan.

## Part 5. The exit level

The question asks for "the estimated exit TRL at the completion of Phase 2", from a list of the form. The words of the scale are kept in `docs/solicitation.md`. The answer to Question 2 fails on a level whose words are paraphrased, and the same care is due here. Which levels the list of the form offers is to check in the form.

| Level | The title of the page | What the page says of it | What it asks of the plan, in the reading of the session |
|---|---|---|---|
| 7 | "Product and/or process prototype demonstration in an operational environment" | "requires demonstration of an actual prototype in an operational environment" | Package A gives the environment: a department, its systems and its reviewers. Package B says how well the prototype works there |
| 8 | "Actual product and/or process completed and qualified through test and demonstration" | "Innovation has been proven to work in its final form and under expected conditions." | Every package that the plan keeps has ended. And one step that no package holds today: the department accepts the product by a test of its own, under the load and the rules it expects |
| 9 | "Actual product and/or process proven successful" | "Actual application of the product and/or process innovation in its final form or function." | The department uses the product in its work, and no longer in a test. No package promises that today |

What the repository says so far. The plan of 1 November names level 8. (W1) The scoring plan of 4 November names 7 to 8. (W2) The draft of Question 2 argues for level 6 today, and says that the use by a department is the step to level 7. (W3)

What the Pathway to commercialization adds. Question 10 asks how the product is sold after Phase 2, and it names the Pathway of the program. The page of the Pathway asks for an innovation that is market ready at level 9. (W9) The Call says the same of the level, and it opens the Pathway to a completed Phase 2 contract. For an innovation between levels 7 and 9 it names the Testing Stream. (W10) It also says that an exit level of 7 or higher may bring a test by the department, with a report after it. (W11) So the exit level and the route of Question 10 are one decision. `docs/proposal-question-10-material.md`, Part 2, lays out the routes.

To decide: 7, 8 or 9. The reading of the session, for Kawtar and Qussai to challenge: the packages as they are promised reach 7 for certain. They reach 8 only with a last milestone in which the department qualifies the product. They reach 9 only when the department uses the product in its work, which no package promises. A plan that names a level without the milestone that reaches it has a gap in the sense of the scale.

## Part 6. Where the words of other files are

| Words | What this page says | The file | The words it rests on |
|---|---|---|---|
| W1 | The plan of 1 November names level 8 | `docs/plan.md` | "with the exit TRL of Phase 2 stated as 8" |
| W2 | The scoring plan of 4 November names 7 to 8 | `docs/proposal.md` | "Milestones from the architecture, 20 months, exit TRL 7 to 8." |
| W3 | The use by a department is the step to level 7 | `docs/proposal-question-2.md` | "No department has used the prototype. That step is level 7" |
| W4 | The notice gives the maximum of Phase 2 | `docs/solicitation.md` | "Maximum 20 months plus the final report." |
| W5 | The scoring plan of 4 November sizes the milestones from a measured velocity | `docs/proposal.md` | "state measured velocity" |
| W6 | The log says what the proposal must not say of the work since 10 November | `docs/decisions.md` | "for work from this date on" |
| W7 | A promise that the plan cannot carry leaves its answer | `docs/phase-2-steps.md` | "A promise that the plan cannot carry is taken out of the answer" |
| W8 | The reviews with the department are by phone or video | `docs/solicitation.md` | "Kick off, progress and final reviews by phone or video." |
| W9 | The page of the Pathway asks for an innovation that is market ready at level 9 | `docs/solicitation.md` | "if your innovation is market-ready at technology readiness level (TRL) 9" |
| W10 | The Call opens the Pathway to a completed Phase 2 contract at level 9, and names the Testing Stream for levels 7 to 9 | `docs/solicitation.md` | "who have received and completed a ISC Challenge Stream Phase 2 Contract or an ISC Testing Stream Contract, and whose innovation has reached TRL 9" and "to determine if the Innovation is between TRL 7- 9" |
| W11 | An exit level of 7 or higher may bring a test by the department | `docs/solicitation.md` | "Innovations with a proposed exit TRL of 7 or higher may require departmental testing and a Post-Test Report." |

## Part 7. What this page does not know, and what is to decide

| What | Why it matters | What this page does |
|---|---|---|
| Dates, effort and money | They make a plan out of an order | It has none. They are Kawtar's and Qussai's |
| How many people work at once | It decides what really runs side by side | Part 3 says what the work allows, and no more |
| The columns of the table | The Call does not say them for the form. It shows a table of a plan for another route (Part 1) | To check at the first sign in to the form |
| The maximum | The notice gives it, and a plan that is longer scores no point. (W4) | To decide: how much of the maximum the plan uses, and where its reserve is |
| The size of a package | The scoring plan of 4 November sizes the milestones from a measured velocity. (W5) The pull requests since 10 November are no measure for people: the session wrote and merged them, and the log says what the proposal must not say of that work. (W6) | To decide: from what the plan is sized |
| A promise that the plan cannot carry | It is taken out of the answer that makes it. (W7) | Part 2 shows what each promise waits for, so that the choice is seen early |
| The start of A | It needs an agreement with a department on its tenant, its systems, its reviewers, and on what it asks before software runs there | To ask, or to state as an assumption. The notice says how the reviews are held. (W8) |
| The final report | The notice names it after the months of the work. (W4) | A last row of the table |

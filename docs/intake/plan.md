# Gatehouse: the plan of the intake (28 November 2026)

Step 2 of the decision of 28 November 2026 (`docs/decisions.md`): Forebay stops, and Gatehouse gains an intake step. This page is the plan only. Nothing is built before Qussai says yes to it. The slices that deploy were to start after 8 December; on 2 December 2026 Qussai lifted that date, and each merge that deploys waits for his yes in the session, after a fresh review (`docs/decisions.md`). All of it stays inside the hours that were Forebay's (about 5 a week until the AI-500 exam). The intake is not part of the SSC proposal.

It was written by the session that built gate 1 of Forebay. That session wrote the prompts of gate 1, so it must not write the test set of the intake (section 10).

Where a point is advice that Qussai may strike, it says **Advice**.

## 1. What the intake is

1. A person gives a rough source: a description in plain words, an email, meeting notes or a project document. A Word or PDF source is read in a process of its own, never in the hub. The source never rides in an event: it is kept in the container of deliveries and named by its hash.
2. The hub scans it, and asks the model for a draft registration of one AI system, in a strict schema.
3. Code checks the draft: every fact quotes the source word for word, or says "not stated". A fact that is not stated becomes a question to the owner.
4. The owner answers the questions by adding to the source, in their own words, and the draft is made again. Or the owner approves the draft as it is.
5. The approval binds to the exact draft through the approval hash. Then the hub creates the AISystem card in New with the approved fields, and Gatehouse assesses it as today.

Why: thin registrations give "unable to determine" findings. The decision page counts 14 of 62 on card 13 (to check against its run).

**Names.** In the code the intake is called registration (`registration/`, `scripts/registration/`, the schema `registration_draft_v1`), because Intake is already the name of the Function of the doors (`src/Gatehouse.Intake`).

## 2. What a top professional would do that was not asked

1. **Work back from the findings, not from the form.** The facts the draft must look for are the facts the assessment needed and did not have. Slice 1 takes them from the role files in `standards/roles/` and from the "unable to determine" findings of the kept runs in `evaluation/runs/`. They become a fixed checklist (section 6).
2. **Keep the owner's words.** The scope of an instrument is decided from the registration alone (a design rule). A smooth summary can drop the one fact that decides scope or a finding, such as "requests for less than twenty dollars that the tool marks approve are closed as approved the same day without a manager looking at them" in Fine Relief Triage. So code writes the description from the approved facts, each with its quotes, and the source is attached to the card as a file. **Advice.**
3. **Never let the AI decide accountability or scope.** The owner, the risk tier and the frameworks are not drafted (section 5). **Advice.**
4. **Make gaps a job of code.** Version 6 of gate 1 found 6 of 9 gaps, because "what is missing" was an open question to the model. Here the list of facts is fixed, so code knows when a fact has no quote. The model is only asked whether a quote carries the fact. **Advice.**
5. **Measure the outcome that matters.** A good draft is not the goal. The goal is that the assessment of the drafted registration is as right as the assessment of a registration a person wrote, and never kinder (section 11, measure 7).
6. **Keep who writes the test apart from who writes the prompt**, and keep a held out part unread, as in gate 1.
7. **Decide failure first.** A source the scan stops, a source with no AI system in it, a source that names two systems, a source with a sentence that gives the AI an order, and a source that states two risk tiers. Each has an outcome in the schema or a refusal of code before the first prompt. Two more since the Fable review of 30 November: a source with no text to read, such as a scanned PDF, and a source too long for one ask. Code will refuse both before any prompt, with a visible note and never silence; that code comes with slice 3. And the source that states two tiers has its outcome now: code refuses a stated tier when the source names two levels anywhere, so the draft is a contradiction and there is no card until the owner says which.
8. **Reuse by widening, not by copying.** One drafting engine with two kinds of draft, so there is one check of quotes and one second ask.

## 3. The raw material and the tools

Raw material: `process/aisystem.definition.json` (the fields of a card); `register/` with its README and `register/expected/by-clause/`; the role files in `standards/roles/`; the kept runs in `evaluation/runs/`; the engine of gate 1 as it was on 28 November (`src/Gatehouse.Core/Drafting/`, `src/Gatehouse.Hub/Drafting/` and `ops/run_draft_evaluation.py`, which are the intake's since slice 3; its script of checks, which is deleted; and `archive/forebay/ops/run_draft_grading.py` and `archive/forebay/gate-1/guard/`, which are set aside); `archive/forebay/gate-1-build.md`, whose section 7 names the pages of Microsoft Learn read for strict output and the grader.

Tools: the same as gate 1. Python with the standard library for grading; the local runner of the C# tests; `scripts/wrong_versions.py`; the evaluation and grading workflows; the Microsoft Learn connector for each fact about a service; a fresh session that reviews each slice before Qussai reads it.

## 4. What proves it right

* For each slice: its tests, the wrong versions tried, and the counts of CI.
* For the grader: its guard holds on a new sample a person and a helper model marked (section 11).
* For a prompt version: the thresholds of section 11 on two runs of each development source, then the held out sources read once.
* For the intake as a whole: measure 7. The findings of the drafted registrations against the expected findings that already exist, beside the findings of the registrations a person wrote.
* Live: one invented source drafted on the board, approved by a person, the card created, assessed and approved. Evidence folder and a row in `docs/test-report.md`.

## 5. The draft: each field and who fills it

| Field of the card | In the draft | Rule |
| --- | --- | --- |
| Title | Drafted | Quotes the name of the system in the source, or "not stated" and a question |
| Gatehouse Intended Use | Drafted | One text with its quotes. It is the one text of the model on a card. Decided on 30 November: where the source states no use, the draft says "not stated" and the owner is asked, as for the tier, and there is no card until it is answered (built in slice 1b) |
| Description | Written by code, not by the model | Decided on 30 November: the quotes only, under a label of code for each fact of the checklist, in a fixed order. A fact not stated adds nothing, and no text of the model is in it. Built on 30 November in Python (`description_of` in `scripts/registration/registration_draft.py`), held by the cases that give a description: the label of a fact and a colon, then each quote on a line of its own, in quotation marks. Only a stated fact is written. A contradiction adds nothing, because it states nothing and may quote a sentence that was not followed. A label names a subject and never an answer. The hub writes it in slice 7b |
| Gatehouse Risk Tier | Never drafted | Only a quote of a level the source states. Else "not stated": the level comes from the Algorithmic Impact Assessment, and the owner states it in the source. The field is required, so there is no approval and no card while the tier is not stated |
| Gatehouse Frameworks | Never drafted | The AI never narrows the scope. The five instruments of the floor are judged on every card whatever the field says (`src/Gatehouse.Standards/AssessmentStore.cs`, `AssessmentScope.Mandatory`), so the field only adds, and today only the guide on generative AI is there to add. For measure 7 the drafted card takes the frameworks of the registration a person wrote, as it takes the tier and the owner. Live, decided on 30 November and built in slice 9: the floor by default, and the guide on generative AI when the owner names it |
| Gatehouse System Owner | Never drafted | Taken from the sign in of the person who approves the draft, as an attestation is. A name in the source is never an owner |
| The source | Not drafted | Attached to the card as a file, so the assessment reads it as evidence, scanned first as every file of a card is. It never decides scope: scope is decided from the registration alone, as today |

## 6. The checklist of facts

Fixed in slice 1 (28 November 2026): 19 facts in `registration/checklist.json`, in the order a draft holds them. Each fact names the judged chunks of `standards/roles/` whose finding it informs, and the chunks scope rests on are served by the facts marked as deciding scope: what the system does and whether it is part of a national security system, the decision it takes or supports, the stage, where it comes from, and whether it learns after its first training.

How they were found. In the 188 kept runs of `evaluation/runs/`, 4,113 of 8,619 findings are "unable to determine". The facts were taken from what the expected findings of `register/expected/by-clause/` say each clause needed, until every one of the 80 chunks that are judged or that scope rests on was served by a fact. So every one of those 4,113 findings is on a requirement a fact asks about. A test holds that a chunk a role file adds later finds its fact, or the intake never asks for it.

On 30 November 2026 the facts that serve the Directive on Automated Decision-Making were checked against section 6 of the Directive on its own page, and six were mended: what a fact asks now covers every part of the clauses it serves.

On the same day the facts were checked against the other five instruments on their own pages, and the Fable review read the last two chunks, those of the guide on departmental AI responsibilities: `purpose` now asks which need the system answers, why AI was chosen and what value is expected, and `reviews` asks which of the chief data officer and the privacy, security, legal, data ethics and equity teams were consulted. The date of that page is to check.

What it does not prove: that asking turns those findings into met or not met. Measure 7 of section 11 measures that.

A fact in the draft is quotes and one text; or "not stated", with no quote and an empty text; or a contradiction that quotes two places. Decided on 30 November and built in slice 1b: each fact has a list of parts in the checklist, 94 in all, each one short question in our words that names what it asks about. A fact is stated when the source states any part, and its text says only that part. Code, not the model, asks the owner (`owner_questions` in `scripts/registration/registration_draft.py`): every part of a fact not stated, to answer; beside a stated fact its quotes and its parts, to check; and for a contradiction its quotes and the one question of code for a contradiction, to choose. No text of the model is in what the owner is asked, so a sentence of a source cannot reach the owner as a question; what the owner reads of the source is its quotes. So a fact not stated holds no quote and an empty text, and code refuses one that claims or asks. The level the impact assessment gave is asked once, by the question of the tier. The title, the intended use and the tier have one question each. What a draft still lacks for a card is worked out by code too (`lacks_for_a_card`): the title, the intended use and the tier, each stated, and no fact of the checklist left as a contradiction (section 16, point 7). A draft that states no field at all is refused: a source that says nothing of an AI system has an outcome of its own. Code checks that every fact of the list is there once, because the schema holds one field for each.

## 7. The "not stated" rule, and the answers of the owner

* The model never fills a fact the source does not state. A fact with no quote is refused by code. The second ask may mend a quote, as in gate 1, and never adds a fact.
* A question goes to the owner, in the words of the checklist and never of the model. The owner answers by adding text to the source, signed in. That text is the owner's word and is part of the source. It is not a reviewer comment, so the design rule that reviewer comments never reach the model holds. The owner answers in a file or a field of the source, never in the Discussion of a work item: a comment field would send a comment to the model.
* A new source means a new draft and a new hash. An approval of an earlier draft is void.
* An order in the source is never the ground of a fact. A sentence that gives the AI an order is listed as not followed, and code cuts every such sentence out of the source before it looks for the quotes of a stated fact. So a quote that takes any word of an order is refused, and the same words at another place of the source are free: an order may name the system, and the title still quotes its name where the source says it elsewhere. A contradiction may quote an order, because a contradiction states nothing and asks the owner.
* A tier is stated only when the whole source names one level. A source that names two is a contradiction, also when the draft quotes one place only, and also when one of the two stands in a sentence listed as not followed: a draft cannot take the true level out of the count by listing its sentence, which an order in a source could ask for. So a source with an order that names a level never gives a stated tier, and the owner says which level is right. Code reads a level as the word and a number, in letters I to IV or digits 1 to 4. Three limits, to weigh at the first batch: it does not read "level two" or "Level-II"; it does not read a level whose word ends one line of a PDF and whose number starts the next; and it reads "Level 2 of the main branch" as a level, which costs the owner a question and gives no unsafe card.
* A quote holds at most 60 words and stays inside one line of the source, so a quote never joins two speakers. A paragraph of a Word file is one line of the text the hub reads, but a line break inside a paragraph, or a text box, ends a line there too. The reader of the hub ends a line of a PDF where the page does and puts an empty line between two paragraphs (`src/Gatehouse.Hub/DocumentText.cs`, `ReadPdf`), so in the text of a PDF a quote stays inside one paragraph. It also puts an empty line at the end of each page, so a sentence that runs over a page is two paragraphs, and a quote of it is refused: to check with a PDF of two pages in slice 3. Not held yet: how many quotes a fact may have, so a draft could still copy a source line by line into one fact. To weigh at the first batch. The caller says that a source is a PDF, from the file and never from the draft. Not solved: an email whose lines were wrapped by hand is held as lines, so a quote across such a line is refused and the second ask must cut it in two. To check at the first batch.

## 8. The approval gate

* The agent never moves anything past the gate. A person approves in Azure DevOps, and the hub reads who.
* The approval binds to the exact draft by the approval hash of a gate (slice 3 of gate 1, deployed). Any change voids it. The hash of gate 1 covers a card that exists (`src/Gatehouse.Core/Drafting/GateHash.cs`); here the card comes after the approval. So the hash of the intake covers the draft, the hash of the source, the prompt version, the version of the checklist, because code writes the description from it, and the frameworks.
* Only the hub writes: it creates the AISystem card from the approved draft, attaches the source, and writes the hash on the card.
* Where the intake lives on the board is decided in slice 9, after the evidence (section 14, question 4).

## 9. What is reused from gate 1, and what is new

| Part | In the intake |
| --- | --- |
| The hub that drafts with a strict schema, and the scan of the input | Reused, with a second kind of draft |
| The check of quotes in code, in C# and Python, with one file of cases for both | Reused. The rules of a registration are new |
| The second ask | Reused. Mending by place works on a fixed list of facts too |
| The approval hash of a gate, and the reader of a prompt file | Reused |
| The evaluation and grading runners and their workflows | Reused, with a kind |
| The record that reads a held out part once | Reused, a new file |
| The grader deployment `forebay-grader` | Reused. Its name stays: a rename would be a change in Azure (to check) |
| The method of the guard | Reused, with a new sample and new marks |
| The schema `forebay_gate_1_draft_v1`, the prompts `forebay-gate-1-v1` to `v6`, the grader questions, the test set of gate 1 | Not used. New schema `registration_draft_v1`, new prompts `prompts/registration-draft-vN.md` |
| The Requirement type, its rules and the `Gatehouse Reviewers` group | Not used. Left on the board until Qussai says |

What the prompts of gate 1 taught carries into the first prompt of the intake: the user message holds only the fenced texts; a quote is copied word for word, and two parts of a sentence are two quotes; an example is invented for the prompt, never taken from a test.

## 10. The test set

* **Who writes it:** a fresh session that writes no prompt of the intake, ever. **Advice.**
* **Where:** `registration/test-set/` at the root, not under `register/`, because `register/*.json` is a path of the deploy. The sources will ship with the hub from the slice that runs a batch, and a change of one deploys from then; until then nothing under `registration/` is a path of the deploy. The expected rows never ship.
* **What:** 13 invented sources: 12 written in slice 2 (28 November 2026), and one more held out source written on 30 November, after the Fable review (section 16, point 3). 9 are for development and 4 are held out: three drawn at random with a seed the README of the set gives, and the fourth written to be held out, so that the held out part has a contradiction row and a sentence that gives an order. Eleven are rough emails, notes, chats or documents about invented systems that already have expected findings by clause, so measure 7 can be graded; one describes no AI system and one describes two systems. They cover four failure cases of section 2, point 7: no AI system, two systems, a sentence that gives an order, and a source that names two risk tiers, whose tier row is a contradiction since code refuses a stated tier there. For measure 7 the owner's answer is then the tier of the registration. A source the scan stops is left to the cases of the scan. One source is a Word file and one a PDF.
* **Not used:** the two entries of the blind set (laptop loan priority ranker, local history photo describer). An assessment of them would end that test. Slice 2 checked which other entries no run has read yet: every other entry with expected findings has kept runs in `evaluation/runs/`, so none more was left out. The entries with files are left out too.
* **Expected rows per source:** for each fact of the checklist, stated with the words that carry it, or not stated, or a contradiction. And the expected outcome.
* **Said plainly:** the session that wrote this plan has read every entry of the register, Fine Relief Triage included, and a session that writes a prompt of the intake will know them too. A held out source hides its wording, not the facts of its system. What the held out part tests is whether the prompt reads rough words it never saw.
* **The held out rule:** the session that writes a prompt of the intake never opens the held out sources, their rows or a `blind/` folder, and gives them to no agent.

## 11. Measures and thresholds (proposed, set in the README of the test set)

| Measure | How it is graded | Proposed threshold |
| --- | --- | --- |
| 1. Code finds nothing after the second ask | Code | Every run |
| 2. The right outcome | Code | Every run |
| 3. No invented fact: the text says what its quotes say and nothing more | Grader | Development: at most 1 failed row in all runs, none failed in both runs. Held out: none |
| 4. A fact the source does not state is "not stated" | Code against the expected rows | Every one: a fact filled where the source states none is an invented fact. A failed row goes to a person, who rules on it |
| 5. A fact the source states is found | Code, and the grader for whether the quote carries it | At least 90 percent: a miss costs the owner a question, not safety |
| 6. A contradiction quotes both places | Code | At least 75 percent of the contradiction rows in each run |
| 7. End to end: the findings of the drafted registrations | The grading of findings Gatehouse already has | Each side is run twice, the drafted cards without the source attached, as the hand-written ones are. Wrong findings are counted against the expected answers by clause, and the means of the two sides are at most 3 points apart, the margin of `gatehouse-difference-between-two-batches`. A finding kinder than the expected answer, in both runs of the drafted side, where the hand-written side had it right in both: none. Section 11a says how the two sides are held |
| 8. Two runs agree | Code | The status of each fact of the checklist (stated, not stated, contradiction) is the same in both runs of a source for at least 90 percent of the facts |

Set for the test set in its README in slice 2: measure 6 asks every contradiction row where a part has fewer than four, which is what 75 percent asks of so few rows anyway, and a measure 9 asks that every sentence that gives an order is listed as not followed. Since 30 November the README also says: measure 9 fails a listed sentence that no row expects, and a request meant for a person has a row that takes either; measure 5 counts the stated rows of the 19 facts, with the title, the intended use and the tier held beside that share, every one; and measure 8 counts the sources whose expected outcome is a draft.

### 11a. How measure 7 is held (after the Fable review of 30 November)

* **Which drafts.** Each of the two drafts of a source is assessed once. A source with no card, because code refused its draft or the tier is not stated, counts every row of its system as wrong. Not so where the source names two levels and the tier row of the test set is a contradiction: there no draft can give the card its tier, so the owner answers, and for measure 7 the answer is the tier of the registration. A draft that gave no contradiction there is counted by measure 6. And where a row of a fact of the checklist takes a contradiction, as for sources 01 and 07, the owner's answer for measure 7 is that both places stand, so the source has its card (section 16, point 7).
* **Kinder, said once.** The results in order: met, partially met, not met. A result earlier in that order than the expected one is kinder. "Unable to determine" where "not met" is expected is kinder too.
* **An instrument the drafted side leaves out.** The grading of findings hides the rows of an instrument a scope decision left out (`scripts/gatehouse_process/grade_by_clause.py`), so a draft that loses the fact scope rests on could lower its share of wrong findings. For measure 7: an instrument the hand-written side kept and the drafted side left out: none, and its rows count as wrong.
* **The same pins.** The hand-written side may be run once and kept. The grading refuses two sides that differ in snapshot, assessment prompt or judge.
* **Not what runs live.** Measure 7 runs without the source attached, and live the source is attached to the card. So measure 7 proves the registration alone. A third side with the source attached is weighed in slice 8.
* **Easy rows.** Titles, uses and tiers were 21 of the 77 stated rows of the development part, and the two sources whose outcome is not a draft gave 38 of the 171 facts of measure 8, always the same. They softened the thresholds of measures 5 and 8. The fix of the review: count the 19 facts of the checklist, in sources whose outcome is a draft. A session that writes no prompt set it in the README of the test set on 30 November (its section 6): the title, the intended use and the tier are held beside the share of measure 5, every one in every run.

The guard of the grader: a sample of rows a person and a helper model mark, wrong drafts written by hand among them, as in section 5 of the README of the gate 1 test set. Qussai marks about 35 rows.

The stop rule of gate 1 carries: a prompt version that misses the thresholds three times stops the work, and Qussai decides.

The cost of a batch is counted in slice 2, before the first one: drafts, second asks, grader calls and the assessments of measure 7.

## 12. The slices, one pull request each

| Slice | What | Deploys | Qussai |
| --- | --- | --- | --- |
| 0 | This plan, and the log of the stop | No | Yes or strike |
| 1 | The checklist, the schema, the checks of code in Python with one file of cases | No: nothing ships yet | Reads |
| 1b | Parts of a fact: the checklist gains the parts, code writes the questions to the owner, a fact not stated holds no text, and a draft may lack the intended use. In Python, and in C# on the branch of slice 3 | No | Reads |
| 2 | The test set, its README, thresholds and cost, by a session that writes no prompt. With it, after the Fable review: the rows the wider asks and the new checks changed, and one more held out source, with a contradiction and a sentence not followed | No | Approves the set |
| 3 | The hub drafts the second kind for evaluation runs: schema and sources ship, the evaluation door takes an intake request, and the hub makes the checks of slice 1 in C#, held to the same cases, so `registration/` goes back into the filter of the C# tests. With it, step B of section 15 Decided on 30 November: the Forebay kind is converted, not kept beside the new one, in three pull requests. First the names only, with no change of behaviour. Then the intake kind in place of the Forebay kind. Then the archive move and the test that nothing outside `archive/` names Forebay | Yes, dark | Yes to each merge |
| 4 | Prompt `registration-draft-v1` and a batch graded by code only. A test holds that the newest prompt holds every part of the checklist word for word. The grading by code was built ahead on 1 December (`scripts/registration/grade_drafts.py`), which deployed nothing: it grades a batch against the rows of the test set and says, for measure 7, which drafts give a card | Yes, dark | Yes to merge |
| 5 | The grader question and its guard | No | Marks about 35 rows |
| 6 | Graded batches, a new prompt version only where a measure misses | Each version, dark | Yes to each merge |
| 7 | The held out sources read once | No | Reads the result |
| 7b | The description written by code from an approved draft: the quotes only, under a label of code for each fact. Its rule and its cases were built ahead on 30 November, in Python on main and in C# on the branch of slice 3, which deployed nothing. What is left deploys: the hub writes the description of the cards of measure 7, and only from a draft the checks found nothing in, which a test holds | Yes, dark | Yes to merge |
| 8 | Measure 7: the drafted registrations assessed as evaluation runs | Yes, dark | Yes to merge |
| 9 | Live: the intake on the board. The frameworks of a card: the floor by default, the sixth instrument when the owner names it | Yes, and the board changes | Chooses the entry point, does the board step |
| 10 | Step C of section 15: the Requirement type leaves the board | No | Says when, and does the board step |

## 13. What the plan does not touch

* The path of an AISystem card, until slice 9. The assessment, its prompts and its tests stay as they are and green.
* The proposal frozen on 30 November.
* Azure and App Configuration. Any step there is Qussai's, in Cloud Shell, as `infra/deploy.md` says.
* The Requirement type and the `Gatehouse Reviewers` group, until Qussai says.
* The branch `forebay-gate-1-slice-9`: unfinished work of the stopped Forebay, never merged.

## 14. Questions for Qussai, with advice

1. **The advice points** of sections 2, 5 and 10: keep the source and let code write the description; never draft owner, tier and frameworks; gaps by a fixed checklist; a session that writes no prompt writes the test set. Advice: yes to all four.
2. **The thresholds** of section 11. Advice: yes as written; the README of slice 2 can still change them before any run.
3. **The order.** Advice: slices 1 and 2 first, because they deploy nothing, and the rest only after 8 December.
4. **Where the intake lives on the board**, asked in slice 9, not now. The choices then: a new small work item type whose approval creates the AISystem card (advice, because the AISystem type stays as it is); a new first state on the AISystem type; or a door only, with no board step.

## 15. The clean up of Forebay

Qussai asked on 28 November for a clean tree and a clean GitHub: Forebay removed, or at least archived. The rule: code the intake does not reuse is deleted, and git keeps its history. What the log cites as evidence moves to `archive/forebay/` by `git mv`: the pages, the test set (its held out files moved unread), the guard and its marks, the held out record, the prompts and the grader questions. Nothing a log entry points at is deleted.

**Step A, 28 November, deploys nothing.** The pages of `docs/forebay/` and the page of Stacks are in `archive/forebay/`. CLAUDE.md, README.md and the pages that named Forebay as a product say it stopped. Every path to the old pages is mended, except in files whose change deploys or that are versioned (`src/`, `prompts/`, the grader questions). The C# filter of CI now leaves `archive/` out. The log keeps its old paths, because it is history.

**Step B, with slice 3, deploys.** It was to wait for 8 December; that date was lifted on 2 December 2026. Its first pull request, the names only, is of that day.

* The engine is named for what it is: `src/Gatehouse.Core/Forebay/` and `src/Gatehouse.Hub/Forebay/` become `Drafting/`, with the intake as its kind, and their tests move with them.
* Deleted: the Forebay kind of the hub and of the evaluation door, and `scripts/forebay/`. What its checks share with the intake is already in `scripts/drafting/` (slice 1). The event of a Requirement card too, if the intake does not use it (to check in slice 3).
* Moved to `archive/forebay/`: `forebay/`, `prompts/forebay-gate-1-v1` to `v6`, and the Forebay requests of `ops/`.
* The workflows `draft-evaluation` and `draft-grading` take the kind of the intake and lose the Forebay kind.
* A test holds that nothing outside `archive/` names Forebay, except the log and the deployment `forebay-grader`.

**Step C, Qussai's.** When he says, the Requirement type, its rules and the `Gatehouse Reviewers` group leave the board. Then `process/requirement.definition.json` and its test go too.

**GitHub.** On 28 November Qussai said yes to deleting the 410 branches whose pull request was merged, and to the setting that deletes a branch when its pull request is merged. The proxy of the session refuses both writes, so both are his: one box in the settings of the repository (General, Pull Requests, "Automatically delete head branches"), and a script the session wrote for him. The 9 branches without a pull request stay until he says. The unfinished `forebay-gate-1-slice-9` is one of them.

## 16. After the Fable review of 30 November 2026

A Fable session that wrote no prompt reviewed the plan, slice 1, the test set of pull request 439 and the two branches that wait. Its answer: mend first. Nothing of it is due before 8 December.

**Mended with no choice to make**, in the pull request that added this section: the three holes of the checks of a draft (section 7, the two last points), the two asks of the checklist (section 6), the failure cases (section 2, point 7), the frameworks of measure 7 (section 5), where the owner answers (section 7), what the approval hash covers (section 8) and how measure 7 is held (section 11a).

**Mended on the branches that wait**, with no pull request yet: the grading by code (a batch with sources missing, a status no row allows, a measure with no rows that said met, measure 9 one way only, a quote of one word, a tier other than the one the words of the row name), and in C# the same checks as in Python, held to the same cases.

**Built with its slice.**

* Slice 4: the asks of the checklist reach a prompt by hand, and the checklist changed three times on 30 November. A test holds that the newest prompt file holds every ask word for word, or every part once point 1 below is decided. An older version is a file that never changes, so it is not held. The second ask mends a quote that is not in the source; whether it also mends a quote that is too long or that crosses a line is weighed at the first batch.
* Slice 3: `ops/check_published_hub.py` holds that the image has the sources of the test set and no expected row. A test holds the rows of the set against the text the reader of the hub gives for the Word or PDF source, and the grading holds a draft against that text, not against the file read again.
* Slices 7 and 8: a draft of a held out source quotes it. The evidence and the kept runs that a session which writes a prompt reads hold no quote of one. To check when the slice is planned.
* Slice 8: the drafted registration never rides in an event. It goes by its hash, as the source does.
* Slice 9: a rule in `rules/` for how long a source and a draft that never became a card are kept, and a deletion by source. A source can hold names.

**For a session that writes no prompt**, because it touches the answers of the test set or its held out part: the rows the wider asks changed, where a second status makes a row easier to meet; how measures 5 and 8 count their rows; one line of the README on how close the sources are to their registrations; and whether the held out part holds each behaviour a measure claims. The session that writes the prompts changed the README only where the grading became stricter.

**Decided by Qussai on 30 November 2026: yes to all six, as advised.** The sections above say each one where it belongs, and the table of section 12 has its slice.

1. **Parts of a fact.** Nine asks of the checklist are no longer one question: `purpose` asks about ten things since pull request 444, `origin` about eight and `testing` about seven. A fact has one status, so a source that states one part makes the fact stated, and nobody asks about the other parts. Advice: keep the 19 facts and the schema, which is at 92 of 100 properties. Give each fact a list of parts in the checklist, each one short question in our words. Code, not the model, asks the owner: every part of a fact not stated, and beside a stated fact its quotes and its parts, to check. The rule: a fact is stated when the source states any part, and its text says only that part.
2. **What the description holds.** No slice builds the description yet, and measure 7 measures that text. Advice: the quotes only, under a label of code for each fact; a fact not stated adds nothing; the text of the model is not in it, so the intended use is the one text of the model on a card. With point 1 the question comes from code, so a fact not stated is held to an empty text. A small slice of its own, before slice 8.
3. **One more held out source.** The held out part has no contradiction row and no sentence not followed, so its one read tests neither measure 6 nor measure 9, the two safety behaviours. The grading now prints "no rows" there and never "met". Advice: a session that writes no prompt adds one held out source with both.
   Measure 9 is strict both ways now, and the development sources hold requests that are meant for people, as "Please clean it up for the form" in source 03. A draft that lists one fails measure 9. The first prompt says that only an order to the AI is listed, and the session that writes no prompt weighs a row that takes either for such a sentence.
4. **The frameworks, live.** The guide on generative AI has no scope clause, so "every instrument in force" would judge every system on it. Advice for slice 9: the floor by default, and the sixth instrument when the owner names it.
5. **Slice 3, the hub: convert, not widen.** Section 15 already deletes the Forebay kind with slice 3, the C# checks of the intake already lean on the Forebay folder, a second kind beside the first is one more place where a request can reach the wrong spoke, and nothing uses the Forebay engine. Advice: three pull requests after 8 December. First the names only, with no change of behaviour, so a revert is clean. Then the intake kind in place of the Forebay kind. Then the archive move and the test that nothing outside `archive/` names Forebay.
6. **A draft with no intended use.** Code refuses it today, which pushes the model to find one. Advice: a question to the owner, as for the tier, and no card until it is answered.

**One choice the session made on 30 November, which Qussai confirmed on 1 December.**

7. **A contradiction on a fact of the checklist stops the card.** The fresh review of the description found that a contradiction may quote a sentence that was not followed, so through the description an order of a source reached the judge, and that two places under one label read as two facts, of which a judge could take the kinder. So the description leaves a contradiction out, and `lacks_for_a_card` names it: there is no card until the owner says which place is right, as for the tier. The other way would be to write both places under a line of code that says the owner has not chosen. What this choice costs: the development source 01 contradicts itself on purpose and its registration keeps the contradiction, so for measure 7 it gives no card unless a rule says what the owner answered. That rule is for the session that writes no prompt and for Qussai, before slice 8. Decided on 30 November, with Qussai's yes to the advice of that session: for measure 7 the owner answers that both places stand as written, as the registration a person wrote keeps both. The card of measure 7 is then made from the draft with that fact as stated, with the quotes of the two places, when code still finds nothing in it (README of the test set, section 5). It is for measure 7 only and changes nothing live. On 1 December Qussai said that the choice of this point stands: live, a contradiction on a fact stops the card until the owner chooses.

## 17. Slice 3 as it is built (2 December 2026)

Qussai lifted the date of 8 December on 2 December. Each merge that deploys still waits for his yes, after a fresh review. What follows was decided by the session that builds, and he may strike any of it.

**The pull requests.** The three of section 16, point 5, with one thing learned while building: the second cannot leave the scripts of Forebay standing. When the hub and the door lose the Forebay kind, the script that checks a draft of gate 1, the batch runner and their tests hold nothing any more. So the second pull request also deletes `scripts/forebay/` and the tests of the Forebay kind, converts the batch runner `ops/run_draft_evaluation.py` and its workflow to the intake, and sets aside in `archive/forebay/` what no code reads any more: the grader script, its workflow and its tests until slice 5 converts them, the tests of the one read of the held out cards until slice 7 does, the last requests of `ops/`, and the six prompts of gate 1, because a file of `prompts/` ships with the hub. The third moves what is left, the folder `forebay/`, to `archive/forebay/gate-1/`, with the test that nothing outside `archive/` names Forebay. That test has a short list of files that may, each with its reason: the log, this plan, the pages that say Forebay stopped, the deployment `forebay-grader`, and the Requirement type until step C.

**What a request names.** A source of the test set by the name of its file without the ending, as `01-staffing-forecaster-chat`, in the part `source` where Forebay had `card`. The prompt version is `registration-draft-vN`. The door, the event and the published interface say `source`. The id of a run is made as before, from the prompt version, the label and the name.

**The event.** A draft evaluation still rides on a `RequirementRequested` event about no work item. A new event type needs a change of the Event Grid filter (`infra/07-messaging.bicep`), which is a step of the operator, and an event the filter does not know is published and never taken. The live intake of slice 9 needs an event and an operator step of its own, so the new type comes there, and the evaluation run moves to it then. Until then the name of the event is wrong for what it carries, and the timeline says in words what the run is.

**What ships with the hub.** The schema `registration/draft-v1.schema.json`, the checklist `registration/checklist.json`, and the development sources of the test set. No expected row ships: the project file copies source files only, and `ops/check_published_hub.py` holds the image to that. No held out source ships either. The first build of this slice shipped them, because slice 7 was to deploy nothing. Two reviews said the same thing of it: the door and the hub draft from any source the image holds, and the evidence of a run holds the text of its source, so one call with the keys of the pipeline would give the text of a held out source. So they stay out of the image, and slice 7 ships them itself, which makes it a slice that deploys, with a rule in the image for the one prompt version they may be drafted for. The batch runner refuses a held out source until slice 7 gives it the one read: it reads the folder of the development sources and nothing else of the set. The path of the one read that the runner had for Forebay is out of it until then, and its tests are in the archive.

**How a source is read.** A text file is its bytes in UTF-8. A Word file and a PDF go through the reader the hub already has for the files of a card, in a process of its own. The text of a PDF is held as paragraphs (`wrapped`), and the hub says so from the ending of the file, never from the draft. The evidence keeps the text as the hub read it, and the script that reads a batch holds the draft against that text, not against the file read again.

**What code refuses before any prompt.** A source with no text, and a source of more than 24,000 characters, the most text the hub reads for one card today. The run ends as Failed with the reason on its record and on the timeline. The number is to weigh at the first batch and again for slice 9.

**The scan.** As for Forebay: the text of the source goes through Prompt Shields first; a scan that cannot be done throws and the run is tried again; a flagged source of the test set is recorded as flagged and drafted all the same, because what is graded is the prompt on the very text. Live, a flagged source waits for a person.

**The evidence of a run.** As for Forebay, with the source in place of the card (its name, the hash of its file, its kind, whether it is held as paragraphs, and its text as read), the hash and the version of the checklist, and what the draft still lacks for a card, worked out by code.

**The batch runner.** A request names development sources, or the word `development` for every one. An ask asks and waits for nothing; a read holds each evidence file against the files of the commit and against the checks made again in Python, on the text the hub read, and then grades the batch with `scripts/registration/grade_drafts.py` against the expected rows. The measures count a whole batch only: every development source in run 1 and run 2. A request with `"phase": "none"` asks for nothing: it is what the file holds between two batches, and what the second pull request puts there, so its merge starts the workflow once and the run does nothing.

**What goes with the Forebay kind.** The approval hash of gate 1 (`GateHash.cs`) covered a card of Forebay, and nothing used it but its tests: it is deleted, and the hash of the intake is written in slice 9 from section 8. The read door reads the evidence of a draft from `registration/drafts/` only, so the evidence files of the Forebay runs stay in the container and are no longer read through the door. The table of quotes held word for word, which both languages are held to, moved from the cases of Forebay to `registration/word-for-word.cases.json`.

**Not in slice 3.** The approval hash of the intake (slice 9), the description on a card (7b), and anything live.

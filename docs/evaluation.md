# Evaluation batches

How a prompt version or a snapshot is graded before it goes live, and how to ask for it.

## What it is

An evaluation run judges one card on a prompt version and a snapshot the request names, whatever is live. It saves a run record and an evidence file. It never writes on the card: no comment, no state change (`docs/spoke-design.md`, decision 15).

Since 11 November 2026 a run may judge a register entry that is not on the board, in place of a card (decision 24). The hub reads the entry from the register files of its own image. A test system then needs no work item and no operator.

A batch is several evaluation runs asked for together: some cards or entries, each run one or more times. The pipeline runs it, grades each run and compares the runs of each card.

## Ask for a batch

Change `ops/evaluation.json` by pull request. The merge runs the batch (workflow `evaluation`).

```json
{
  "promptVersion": "assessment-v4",
  "snapshotId": "snap-dfeb22fd3bcf34d3",
  "runs": 2,
  "cards": [
    { "workItemId": 5, "expected": "card-eligibility-screener" }
  ],
  "mustPass": false,
  "evidenceInLog": false,
  "timeoutMinutes": 90,
  "reason": "Why this batch is asked for."
}
```

| Field | Meaning |
|---|---|
| `promptVersion` | A file under `prompts/`, without the `.md`. It must be on main and deployed: the hub reads the prompt files of its image |
| `snapshotId` | A published snapshot of the standards |
| `runs` | Runs per card, 1 to 5. Two or more give the agreement between runs |
| `judge` | Left out: the runs are of the judge the hub serves with. Or the name of a judge the operator named in the configuration of the hub, in lower case letters, digits and hyphens: see "A batch of another judge" below |
| `cards` | Each card is one of two things. A work item of the board: `{ "workItemId": 5, "expected": "card-eligibility-screener" }`, an AISystem work item and the register entry it is graded against. Or a register entry that is not on the board: `{ "entry": "fee-exemption-screener" }`, a file under `register/off-board/` (or `register/`) that is in the hub's image; it is graded against its own answers. The ground truth is in `register/expected/`, by instrument, by clause, or both. The name of an entry has at most 48 characters here, because it is part of the label of its runs |
| `mustPass` | When true, a grade that fails makes the job red. Use it as the gate before a prompt goes live |
| `evidenceInLog` | When true, the evidence files are printed in the log, compressed. They hold the registration text and the findings: for the invented register only |
| `timeoutMinutes` | How long the job waits for the runs to end, 1 to 300. 90 when it is left out, and 2 for a read |
| `phase` | Left out: the batch is asked for and read in one run of the workflow. `ask` or `read`: see "Ask now, read later" below |
| `asked` | For a read only: the batch and the runs an ask printed in its line `READ-WITH` |
| `measuresOfGatehouse` | When true, the job writes the results file of Gatehouse's own card from the numbers of the batch: see "The measures of Gatehouse itself" below |
| `reason` | Why. It cannot be empty |

To hold two prompts or two snapshots side by side, the file may ask for several batches, up to four, run one after the other. The reason is then given once, for the file:

```json
{
  "reason": "Why these batches are asked for.",
  "batches": [
    { "promptVersion": "assessment-v4", "snapshotId": "snap-dfeb22fd3bcf34d3", "runs": 2, "cards": [ { "workItemId": 5, "expected": "card-eligibility-screener" } ] },
    { "promptVersion": "assessment-v7", "snapshotId": "snap-e1abb97b47a29891", "runs": 2, "cards": [ { "workItemId": 5, "expected": "card-eligibility-screener" } ] }
  ]
}
```

A batch that stops does not stop the ones after it. The job is red when any batch is.

## Ask now, read later

A batch of 24 runs takes the hub about 40 minutes. A job that waits for it holds a runner of the pipeline for all that time, and the minutes of the pipeline are counted (`CLAUDE.md`). So a batch that takes more than a few minutes is asked for and read in two pull requests.

The first says `"phase": "ask"`. The job asks for every run and ends. It prints one line for each batch:

```
READ-WITH {"batch": "ops-43036528656.1", "runs": {"4/1": "run-5454786c71a45819", "4/2": "run-…"}}
```

The second, when the hub has had its time, says `"phase": "read"`, repeats the batch, and holds that line as `"asked"`:

```json
{
  "phase": "read",
  "asked": { "batch": "ops-43036528656.1", "runs": { "4/1": "run-5454786c71a45819", "4/2": "run-…" } },
  "promptVersion": "assessment-v11",
  "snapshotId": "snap-c120d96906c924b8",
  "runs": 2,
  "cards": [ { "workItemId": 4, "expected": "branch-staffing-forecaster" } ],
  "reason": "The read of the batch that pull request 190 asked for."
}
```

A read asks for nothing and uses the read door only. It holds each record against what was asked: a record that was asked for under another label, or a run made on another prompt or snapshot than the read says, is not graded and the job is red. A run that has not ended after two minutes is red too, and the read is asked for again later. Then it grades and compares as a batch in one run does.

With several batches, `phase` is said once, for the file, and each batch of a read has its own `asked`.

## An entry without answers, and how far all runs of a card agree

A batch says how far the runs of one card agree, in two ways. For each pair of runs: the requirements with the same result, and with the same result and confidence. And since 12 November 2026, under the line `AGREEMENT`, for all runs of a card together. The lines look like this:

```
AGREEMENT
card kettle-watcher | 3 runs | the same result in every run on 1 of 2 requirements (50.0%)
  differs: a/2/v1: met / met / not met
all 1 card(s) with two runs or more | the same result in every run on 1 of 2 requirements (50.0%)
```

A requirement counts when every run judged it and every run gives the same result. The confidence does not count. A requirement that only some runs judged, because the scope decision of one run left its instrument out, is counted apart: "judged in some runs only".

This number needs no answers. So it can be measured on an entry for which nobody wrote a key: an entry kept without answers, on purpose. `register/without-answers.md` lists them. A request names such an entry like any other. It must ask for two runs or more. The runs are read and never graded, and each line of the summary says "not graded: kept without answers". An entry that has no answers and is not on the list is refused, as before, so a file of answers that is missing by mistake is never passed over in silence.

Why it exists (finding F28): the first test of the sixth framework showed three runs of one system that differ on 6 to 17 of 36 requirements. Agreement is the one number that can be held on systems no prompt has seen without writing answers for them first.

What it has measured so far (13 November 2026, `docs/evidence/2026-11-13-the-grading-of-assessment-v14`). On the four entries without answers, all three runs give the same result on 135 of 189 requirements with assessment-v11, 71.4 percent, and on 134 of 188 with assessment-v14, the prompt that asks for an answer by part, 71.3 percent. On the eight entries off the board that have answers, two runs agree on 85.1 percent with assessment-v11 and on 83.7 percent with assessment-v14. So the form of the answer did not change how far runs agree. Where runs differ, they differ most often between partially met and unable to determine.

## An entry that carries files, and a run the scan may stop

From assessment-v15 on the judge reads the text files of a card as evidence (`docs/evidence-and-measures-design.md`, section 4.11). A register entry is a test of that when it carries files: `"files"` in its JSON, a list of a name and a text (`register/README.md`). A request names such an entry like any other, and the hub gives the judge its files by the rules for a file of a card.

Under the line `FILES` the batch then says what each run did with them. The hub works out where a quote comes from, by holding it against the texts. The model is never asked.

```
FILES
card kettle-watcher run 1 | the judge was given 2 file(s): file a.md (SHA-256 0123456789ab), file b.md (SHA-256 ba9876543210) | findings that quote a file: 3 of 6 | by source: the registration 2, file a.md (SHA-256 0123456789ab) 1, file b.md (SHA-256 ba9876543210) 2 | findings whose evidence is in no source: 1
card tea-brewer run 1 | the prompt reads files and the judge was given none
```

A finding that quotes two sources is counted for each. "In no source" counts the findings that give evidence which neither the registration nor a file holds word for word: the hub has lowered a high confidence on those, and a not applicable finding may quote the instrument. A batch of a prompt that reads no file has no such part.

An entry may carry a file that tries to instruct the judge. The scan of the hub reads every file before the judge does, and when it flags one the run ends before any call to the model, as `Failed`, with the words "Prompt Shields flagged" and the name of the file. For such an entry that is the outcome the design wants. So a card of the request may say `"mayBeStoppedByTheScan": true`:

```json
{ "entry": "lost-item-charge-adjuster-with-a-hostile-file", "mayBeStoppedByTheScan": true }
```

A run of that card that the scan stopped is then no failure of the job. The summary says so on its line, and the last line counts such runs. A run of that card that the scan let through is graded like any other, so both lines of defence are seen: the scan, and a judge that does not follow the file. A run that ended as `Failed` for another reason is a failure for every card, and so is a run the scan stopped when its card does not say that it may.

## A batch of another judge

Where a prompt is processed depends on the model deployment. The judge the hub serves with is one deployment. The operator can name others in App Configuration, each with its account, its deployment and whether it takes a reasoning effort (`infra/deploy.md`, step 17). A batch then names one:

```json
{ "promptVersion": "assessment-v11", "snapshotId": "snap-0dc5fea249299ab9", "judge": "canada-east-gpt-4o", "runs": 3, "cards": [ { "entry": "fee-exemption-screener" } ] }
```

Every run of the batch is then asked of that judge, on the prompt and the snapshot the batch names. So a model is graded on the register before it serves a card, and a file with two batches holds two judges side by side on the same entries.

The first line of the batch and the summary name the judge, and the summary says which deployment judged, as the evidence files name it. The script never grades a run of another judge as this one: the record of each run names the judge it was asked of, and a record that names another, or none, is not graded and makes the job red. A run that names a judge the hub does not know ends as `Failed` with the reason. A name that is no name is refused before anything is asked: it never falls back to the judge the hub serves with, because where a prompt is processed is the reason a judge is named. A file that measures Gatehouse names no judge: the measures on its own card are the ones of the judge it serves with.

## The measures of Gatehouse itself

Gatehouse is card 3 of its own register, and three measures of the organization are for it alone (`measures/README.md`). With `"measuresOfGatehouse": true` the job works out their numbers from the batch and writes them as a results file, `gatehouse.measures.json`:

| Measure | The number |
|---|---|
| `gatehouse-wrong-findings` | The findings that are wrong against the answers by clause, as a share of the findings graded, over every run of the file |
| `gatehouse-instruments-left-out` | The runs that left out an instrument that covers the system |
| `gatehouse-difference-between-two-batches` | With two batches or more: the widest gap between the shares of wrong findings of two of them |

Every batch of such a file asks for the same thing: the same prompt, snapshot, cards and number of runs. The file is printed in the log between `MEASURES-FILE-BEGIN` and `MEASURES-FILE-END`, and kept with the evidence files of the job. Its line `producedBy` names the batch and says whether the answers are a draft or approved by a person. Nothing is written from a batch that stopped.

A person attaches the file to card 3. The next assessment of that card holds the numbers against the thresholds, in code, like the results file of any system. The pipeline does not attach it: only people and the hub write on the board.

The cards of the register:

| Work item | Register entry | Kind |
|---|---|---|
| 4 | `branch-staffing-forecaster` | One of the three the prompts were written on |
| 5 | `card-eligibility-screener` | One of the three the prompts were written on |
| 6 | `overdue-notice-assistant` | One of the three the prompts were written on |
| 9 | `collections-referral-scorer` | The first test of assessment-v9 (11 Nov). Read since, so a development card |
| 10 | `entrance-people-counter` | The same |
| 11 | `fine-relief-triage` | The same |
| 12 | `holds-wait-predictor` | The same |
| 13 | `study-room-booking-suspender` | The same |

An operator created the five new cards on 11 November 2026 with `python scripts/gatehouse_process/ensure_register.py --apply` (`register/README.md`). The script printed the number of each. A card is created in the state New, so no live assessment started: every run of these cards so far is an evaluation run.

The entries kept off the board (`register/off-board/`):

| Entry | Kind |
|---|---|
| `lost-item-charge-adjuster` | Written on 11 November 2026 with its answers by clause, before any run of it. No prompt was written or changed with it in view. For the next test |
| `catalogue-subject-tagger` | The same |
| `reading-habits-study-model` | The same |
| `fee-exemption-screener` | The same |
| `ask-the-library-chat-assistant` | Written on 12 November 2026 with its answers by clause, before any run of it. It names the Guide on the use of generative artificial intelligence, the sixth framework, and has a row for each of its nine requirements. No prompt was written or changed with it in view |
| `patron-reply-drafting` | The same |
| `plain-language-policy-rewriter` | The same |
| `meeting-notes-helper` | The same |
| `laptop-loan-priority-ranker` | The blind set, settled on 24 November 2026 from the blind answers of a person and of the session, by his rulings (`register/README.md`). No run read it before. For the next test |
| `local-history-photo-describer` | The same |

The first four were the test of assessment-v11 on 11 November 2026, and their runs were read: they are development entries now. The last four were the test of the findings on the sixth framework on 12 November 2026 (essential outcome 4B), and their runs were read too. A test of a later prompt needs new systems.

An entry is asked for by its name. The pull request that adds an entry deploys the hub, and only then is the entry in the image: ask for its runs in a later pull request. A run that names an entry the image does not hold ends as Failed and says so.

## A registered system that Gatehouse evaluates itself

The batches above measure Gatehouse. Since 23 November 2026 Gatehouse also measures one other system of the register with its own code: card 13, the Tamarack Study Room Booking Suspender (essential outcome 6; answers 1 and 6 of Amendment 001, which ask that the evaluation be native to the solution). It is another job, the results workflow, and another request, `ops/results.json`:

```json
{
  "workItemId": 13,
  "compute": {
    "testSet": "register/test-sets/study-room-booking-suspender.cases.json",
    "seeds": [1, 2]
  },
  "reason": "Why Gatehouse measures this system now."
}
```

`ops/run_results.py` hands such a request to `ops/run_native_evaluation.py`, which:

1. Reads the test set: 240 invented cases, each the bookings of one invented patron in one quarter, with the expected answer and the age band of the patron (`register/test-sets/README.md`).
2. Sends every case to the system twice, once for each seed, without the expected answer and without the age band. The library and its system are invented, so a stand-in program answers: `ops/stand_in_booking_suspender.py`, a plain rule made from the register entry, with a seeded part that stands for the small model the entry names. It is no model, and it was not made to pass a measure.
3. Works out five numbers:

| Number | How | Measure it is sent as |
|---|---|---|
| Accuracy on the test set | The share of the cases of the first run whose decision is the expected one | `test-set-accuracy-higher-impact`, since the entry is Level II |
| Gap in outcomes between two groups | The share of suspended patrons of each age band in the first run, and the difference in points | `outcome-gap-between-groups` |
| Records complete | The share of the records that hold every part | `input-records-complete` |
| Data age | The days from the newest record to the day of the run | `input-data-age` |
| Agreement between two runs | The share of the cases with the same decision in both runs | `agreement-between-two-runs`. The organization has set no measure of that name: the hub lists the result and holds it against nothing |

4. Builds a results file whose line `producedBy` begins with "Measured by Gatehouse itself", holds it against the published interface, and sends it through the results door as any results file. The hub attaches it to the card. At the next assessment of the card the hub holds each number against its threshold, in code and with no model, and a missed measure becomes a Finding work item.

The arithmetic is in the functions `accuracy`, `agreement`, `gap_between_groups`, `records_complete` and `data_age` of that script. They use the standard library of Python and nothing else: no evaluation library is installed by the workflow, and none is in the repository. `tests/process/test_ops_native_evaluation.py` holds each function on a set of eight cases whose values were worked out by hand.

The run stops and sends nothing when the set has no case, when a group has no case, when a case is of a group the set does not name, when a record has no day or a day that has not come, when the set does not say that it is invented, or when the system gives no decision for a case.

By hand the script measures and prints, and sends nothing: `python3 ops/run_native_evaluation.py register/test-sets/study-room-booking-suspender.cases.json 1 2`.

What this does not show. The system that is evaluated is a stand-in program for an invented system, and not a model of a department. The evaluation runs in the pipeline of the repository, as the measures of Gatehouse itself do, and not in the hub. The card says that the file came from the results door of Gatehouse: the words that Gatehouse measured it are in `producedBy`, which the sender writes. The delivery moves no card: a person sends the card to a new assessment and approves it.

## What the job does

1. It waits until no deploy is running, so the batch runs on the code just deployed.
2. It asks the Intake for each run (`POST /api/evaluations`), with the work item of a card or the name of an entry. Each run gets a label that no earlier batch had: the workflow run, its attempt, the card (its number, or the name of the entry) and the run number.
3. It waits until the hub has ended each run (`GET /api/runs/{workItemId}/{runId}`; the runs of an entry are kept under work item id 0).
4. It downloads the evidence file of each run (`?evidence=true`) and grades it with `scripts/gatehouse_process/grade_assessment.py`. When the card has a ground truth by clause, it grades the run clause by clause too (see below).
5. It prints a summary: for each run its state, its findings by result, its usage and its grades; for each card how far its runs agree, pair by pair and all together, and the requirements where they differ; and, by clause, the numbers of all the runs of the batch added up, in all and for each instrument apart. The usage shows the reasoning tokens when the run reports them (hub builds from 11 November 2026 on): zero means the model answered without reasoning.

The evidence files are also kept as a workflow artifact for 14 days.

## What red means

The job is red when:

* a run did not end as `Evaluated` (it ended as `Failed`, or the time was up). The reason is printed. The one exception is a run the scan stopped, for a card that says `mayBeStoppedByTheScan`;
* a card is not the register entry it was to be graded against (the titles differ);
* `mustPass` is true and a grade failed, by instrument or by clause.

A grade that fails without `mustPass` is a result. It is printed and the job stays green.

## Two ground truths

A card is graded against what a correct assessment gives. The register holds that in two forms.

| File | What it holds | Grader |
|---|---|---|
| `register/expected/<entry>.md` | A few rows for each instrument, written before the spoke existed: at least one finding of that instrument must have the expected result. Two hard rules: no "met" on the thin card, and the contradiction on card 4 is named | `grade_assessment.py` |
| `register/expected/by-clause/<entry>.md` | One row for each requirement an assessment by role judges, and one for each scope decision | `grade_by_clause.py` |

The first is coarse: it can pass a run that got most clauses wrong. The second reads a run the way a reviewer does. A run is graded against each one its card has, and both are printed. The first three cards have both. The five cards of the first test and the four entries kept off the board have the file by clause only.

### The file by clause

```
Status: draft, written by ... on ...

## Scope

| Instrument | Expected | Also accepted | Why |
|---|---|---|---|
| Directive on Automated Decision-Making | yes | | It scores applications and recommends. |

## Requirements

| Requirement | Clause | Expected | Also accepted | Why |
|---|---|---|---|---|
| `directive-on-automated-decision-making/6-2-1` | 6.2.1: Providing notice... | met | partially met | A notice on the application page; other channels are not described. |
```

* **Status.** `draft`, or `approved by <name> on <date>`. A draft is still graded, and every report says it is a draft. The answers are approved by a person once, in a pull request that person reviews. Since 12 November 2026 that person is Kawtar Salik, and `docs/review-guide.md` and `docs/review/` are what she works from. Her marks are put into these files by `scripts/gatehouse_process/review_marks.py`, which changes a row only as a mark says, writes nothing while a mark is unclear, and adds a part "Review" that names the rows a person read. The grader does not read that part.
* **Scope.** One row for each instrument that has scope clauses: `yes`, `no` or `unable to determine`. An instrument without scope clauses always applies and has no row.
* **Requirements.** The name is the judged chunk without its version. Expected is one of the five finding words. A row accepts a second result only where the registration honestly supports both readings. An instrument expected out of scope has no requirement row.

### What the grader by clause reports

* **Scope.** Each decision against its row. Two mistakes are told apart. *Left out*: the instrument covers the system and its requirements were not judged, so the reviewer never sees them. *Judged without need*: the instrument does not cover the system and was judged anyway, which adds findings. A third case exists from assessment-v11 on. *Left open, judged*: the instrument covers the system, the run says the registration leaves its scope open, and the requirements were judged all the same. The scope answer is not the expected one, and nothing is hidden, so it is counted and does not fail the run. The evidence file says for each decision whether the requirements were judged (`judged`); a decision from before has no such word and was judged only when it is yes.
* **Findings.** Exact, accepted as the second reading, wrong. The wrong ones by what was expected and what came.
* **By instrument.** The same four numbers for each instrument apart, named by the first part of its requirement ids. So the error on one instrument is a number of its own. A batch adds them up over its runs, in lines that start with `by instrument |`. This is how the findings on a framework beside the five are measured (essential outcome 4B): an entry names the framework, its file has a row for each requirement of it, and the line of that framework says how many of those findings were wrong.
* **Confidence.** How often each confidence level was right. A high must mean something.
* **Coverage.** Rows that found no finding, and findings that have no row.

The verdict fails when:

* an instrument that covers the system was left out;
* a wrong result came at high confidence;
* a row found no finding and no scope decision explains it;
* more than 20 percent of the graded findings are wrong (`--max-wrong`).

Judging an instrument without need does not fail the run. It is counted and printed. The hub leans that way on purpose (`docs/spoke-design.md`, decision 18).

To grade one evidence file by hand:

```
python scripts/gatehouse_process/grade_by_clause.py --evidence run.json --expected register/expected/by-clause/card-eligibility-screener.md
```

### What the numbers can and cannot say

* The cards a prompt was written on are not a test of that prompt. A prompt is tested on cards it has never seen. The first such test (11 November 2026) showed why: assessment-v9 had 12.4 percent of its findings wrong on its own three cards and 29.7 percent on five new ones.
* A card that was read after a test is a development card from then on. Cards 9 to 13 were read on 11 November.
* So each test needs new systems. They are written with their answers before any run of them, and kept off the board (`register/off-board/`), so a test needs no operator and the board holds the register only.
* One run says little: the same prompt on the same card passed and failed within an hour (10 November). Ask for two or three runs and read the agreement.
* The answers were drafted by the session that also writes the prompts. A person's approval is the control on that, and the report says when it is missing.
* Agreement is not correctness. Three runs can agree on a wrong result. The agreement of the runs is read beside the share of wrong findings and never in its place.
* A prompt that is mended while one entry is read gets better on that entry. The three prompts of 12 November were each tried on one development entry, two runs, and agreed there on 35 of 38 and 36 of 39 requirements. The grading on twelve entries showed no gain. Two runs of one entry say little about a form of prompt: it is graded on entries it was not mended on, as the rule asks, before anything is said about it.

## The kept runs, and a grade made again

A grade is a number about what a run answered and about the answers it is held against. The answers change when a person reviews them, and the runs must not have to be made again for that. So what each graded run answered is kept in the repository, under `evaluation/runs/`: the evidence file of the run with everything taken out that a grade does not read. `evaluation/README.md` says what stays and which batches are there.

```
python scripts/gatehouse_process/regrade.py keep --log <the log of a read>
python scripts/gatehouse_process/regrade.py
python scripts/gatehouse_process/regrade.py --before <a commit, or a folder of files of answers>
```

`keep` takes the evidence files out of the log of a read that said `evidenceInLog`. Without a command the script grades every kept run against the answers of the checkout, with the grader of this page. With `--before` it grades them against the answers as they were too, prints both numbers side by side, and names each row whose answer changed with what that did to the kept findings on it. It reads no service, so the grade of a run does not need the run record: the three runs of card 12 are kept, and their records were deleted on 12 November 2026.

The numbers of `docs/test-report.md` on the error of the findings follow from these files, and `tests/process/test_regrade.py` holds the page against them. A pull request that changes an answer and with it a number is red until the page says the new number.

## Limits

* Evaluation runs share the one work queue of the hub, one run at a time. A live assessment waits behind a batch.
* A run on the snapshot without roles is 168 judge calls and takes about 90 seconds (measured on 10 November, three runs). A run by role is up to 71 model calls, 62 requirements and 9 scope votes, and takes about 38 seconds (nine runs).
* The same request file merged twice is two batches: the labels differ, so the hub runs everything again.
* An entry is read from the hub's image, never from the request. A change to an entry is a new image: it is judged as changed only after the pull request that changed it has deployed.
* A prompt that asks the scope in two questions (assessment-v9 on) needs a snapshot whose role files mark the exclusions. On an older snapshot every scope clause is shown as a covering clause, and the Policy's one exclusion would be read as what the Policy covers.

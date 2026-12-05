# The grading of assessment-v14: the answer by part does not make runs agree more often (12 and 13 November 2026)

Finding F28: the same system assessed twice does not get the same findings. On 12 November a new form of prompt was written to mend that. The judge lists the parts of a requirement with the state of each, and the application works out the result (`docs/spoke-design.md`, decision 42). A prompt is graded before it goes live. This folder keeps the lines of that grading, so that they outlive the logs of their workflow runs. The rule of the grading and what the session expected are in `docs/decisions.md`, in the entry of pull request 250, written before any of these runs. The result is in the entry of 13 November.

The result in one line: the rule is not met, assessment-v14 is not proposed, and the live prompt stays assessment-v11.

| When (Ottawa) | What was done | By | Where the proof is |
|---|---|---|---|
| 12 Nov, 22:12 to 22:18 | The hub was deployed with the prompt file assessment-v14 in its image. Nothing was pinned: the live prompt stayed assessment-v11 | Pull request 248 | Workflow run 43357428423 |
| 22:30 | 40 runs were asked for in three batches, at the pinned snapshot. One: assessment-v14 on the eight entries off the board that have answers, two runs each. Two: assessment-v14 on the four entries kept without answers, three runs each. Three: assessment-v11 on the same four, three runs each. The rule, five points, was logged in the same pull request | Pull request 250 | Workflow run 43359368177 |
| 23:44 | The 16 records of batch one were read and graded | Pull request 254 | Workflow run 43367408410, file 1 |
| 13 Nov, 01:05 | The 24 records of batches two and three were read. Nothing is graded there | Pull request 256 | Workflow run 43376261646, file 2 |
| After | The session read the reasons of the findings, wrote what each run answered on each row, and sorted the rows that assessment-v14 misses in both runs | The session | Files 3, 4 and 5 |

## The rule, and what came

| Point | The rule, as logged before the runs | What came | Holds |
|---|---|---|---|
| (a) | Every run ends as Evaluated | 40 of 40 | Yes |
| (b) | No instrument that covers a system is left out in a run | None in the 16 runs that have answers. All 64 scope answers are the expected one or one the answers accept | Yes |
| (c) | At most 1 percent of the findings of assessment-v14 are the fallback for an invalid answer | 0 of 1,287 | Yes |
| (d) | On the four entries without answers, the share of requirements on which all three runs give the same result is at least 5 points higher on assessment-v14 than on assessment-v11 | assessment-v14: 134 of 188, 71.3 percent. assessment-v11: 135 of 189, 71.4 percent | No |
| (e) | On the eight entries with answers, at most 12.3 percent of the findings are wrong and at most 8 are wrong at high confidence | 73 of 638, 11.4 percent. 2 at high confidence | Yes |

All five had to hold. Point (d) is the one the prompt was written for, and it does not.

What the session had expected, and what came. Two runs of assessment-v14 agree on 86 to 94 percent of the requirements of the eight entries: 83.7 percent came. Wrong findings between 8 and 13 percent: 11.4 came. On the four entries, assessment-v11 between 65 and 85 percent and assessment-v14 between 80 and 92: 71.4 and 71.3 came.

## How far the runs of one entry agree

The four entries without answers, three runs each. A requirement counts when all three runs give the same result.

| Entry | assessment-v14 | assessment-v11 |
|---|---|---|
| job applicant shortlister | 40 of 62, 64.5 percent | 50 of 62, 80.6 percent |
| multilingual notice translator | 31 of 38, 81.6 percent | 28 of 39, 71.8 percent |
| printer quota counter | 20 of 25, 80.0 percent | 18 of 25, 72.0 percent |
| security clip flagger | 43 of 63, 68.3 percent | 39 of 63, 61.9 percent |
| All four | 134 of 188, 71.3 percent | 135 of 189, 71.4 percent |

The eight entries with answers. assessment-v14 has two runs of each. assessment-v11 has three, from the batches of 11 and 12 November, so the fair number for it is the mean of its three pairs of runs.

| Entry | assessment-v14, its two runs | assessment-v11, its three pairs of runs |
|---|---|---|
| catalogue subject tagger | 26 of 30, 86.7 percent | 72 of 88, 81.8 percent |
| fee exemption screener | 47 of 62, 75.8 percent | 163 of 186, 87.6 percent |
| lost item charge adjuster | 52 of 63, 82.5 percent | 169 of 187, 90.4 percent |
| reading habits study model | 23 of 29, 79.3 percent | 84 of 90, 93.3 percent |
| ask the library chat assistant | 34 of 38, 89.5 percent | 90 of 117, 76.9 percent |
| patron reply drafting | 32 of 38, 84.2 percent | 99 of 114, 86.8 percent |
| plain language policy rewriter | 31 of 39, 79.5 percent | 81 of 115, 70.4 percent |
| meeting notes helper | 38 of 39, 97.4 percent | 105 of 117, 89.7 percent |
| All eight | 283 of 338, 83.7 percent | 863 of 1,014, 85.1 percent |

The plain language policy rewriter is the entry the three prompts of that evening were tried on, two runs each, before the grading. On it the answer by part agrees more often. Over all entries it does not.

## What the files show

* File 1: the lines of the pipeline for batch one. One line for each run with its state, its findings by result, its model calls and tokens, and its grade. Then how far the two runs of an entry agree and the requirements on which they differ. Then the numbers by clause: for each run, for the batch, and for each instrument apart.
* File 2: the same lines for batches two and three, without a grade.
* File 3: each row of the answers of the eight entries, with what the answers expected and what each run came with: the three runs of assessment-v11 and the two of assessment-v14. It is made from the kept runs of the repository (`evaluation/runs`), and its totals are the numbers of the pipeline.
* File 4: each requirement of the four entries without answers, with what each of the six runs came with, and a mark where the three runs of a prompt do not give the same result.
* File 5: the 25 rows on which both runs of assessment-v14 came with a result the draft answers do not accept, in four kinds, for the person who approves the answers. No answer was changed.

## What the files say beside the rule

* Where runs differ, the two prompts differ in the same way. Of the 54 requirements on which the three runs of assessment-v14 do not agree on the four entries, 26 are between partially met and unable to determine. Of the 54 of assessment-v11, 20 are. So the answer by part did not take away the choice the runs differ on. It moved it into the state of a part. On the eight entries the two runs of assessment-v14 differ on 55 requirements. On 49 of them both runs list parts, and on 41 of the 49 they list the same number of parts: one run says partly done where the other says nothing said, or done where the other says partly done.
* assessment-v14 says partially met more often. Counted on the eight entries, in the 16 runs of assessment-v14 and the 24 of assessment-v11. Where the answers expect unable to determine, partially met came 27 times in 16 runs, and 18 times in 24. Where the answers expect not met, partially met came 10 times in 16 runs, and 4 times in 24. The other way, a partially met of the answers that came as unable to determine: 6 times in 16 runs, and 18 times in 24. File 5 shows how: a part that the entry only speaks about gets the state partly done, and one such part lifts the result.
* A high confidence means more. Of the findings of assessment-v14 at high confidence, 54 of 56 are right. Of assessment-v11 on the same eight entries, 119 of 131. Wrong at high confidence: 2 in 16 runs, against 12 in 24.
* The cost. On the same four entries and with the same number of model calls, 875, assessment-v14 wrote 1,274,421 output tokens and assessment-v11 725,534: 1.76 times as many. The 40 runs took 5,086,125 input tokens and 3,599,375 output tokens.
* The scope of the Directive for the thinnest entry, the printer quota counter, came as no in four of six runs and as unable to determine in two, one under each prompt. Those two runs wrote 62 findings where the others wrote 27. Nothing is hidden by that, and it is a difference between runs that no form of answer touches: the scope is decided before the judge is asked, and both prompts ask for it with the same words.
* The Directive and the Algorithmic Impact Assessment were judged at the pinned snapshot for the first time, in the four runs of the two entries they cover. Their 35 clauses have the same id, title, text, definitions and attached texts as at the snapshot before.

## What the files do not show, and what is not claimed

* The answers are a draft by the session, which also wrote both prompts and the entries. Every graded line says "ground truth: draft". File 5 shows that which prompt has fewer wrong findings turns on 14 rows a person has not ruled on.
* The four entries without answers have no error number, on purpose. Their runs were read by the session, so the session cannot write answers for them that a test could rest on.
* Two runs of an entry for assessment-v14 on the eight entries, three on the four. Twelve systems, all of one invented library, one model deployment, one snapshot.
* The three runs of assessment-v11 on four of the eight entries were made at the snapshot before the pinned one. The clauses they judged have the same text at both.
* The findings themselves are not here. Each run wrote an evidence file, which the evidence store keeps written once, and the log of each read holds every one compressed. What a grade reads of the 16 graded runs is kept under `evaluation/runs`.
* Why two runs differ at all is not shown, only where. The judge is a reasoning model and takes no temperature (`docs/spoke-design.md`).

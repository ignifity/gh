# The error of assessment-v11, as it was measured (11 November 2026)

Essential outcome 4 asks that Gatehouse assesses a system against requirements. How often a finding is wrong is measured: an evaluation run assesses a system of the register and its findings are graded against answers written before the run. This folder keeps the lines of the two measures of assessment-v11 that the test report rests on, so that they outlive the logs of their workflow runs and the run records. What was expected is in `docs/decisions.md`, written before each batch, and so are the results.

| When | What was done | By | Where the proof is |
|---|---|---|---|
| 11 Nov | assessment-v11 on eight development systems, in two batches of four cards, three runs a card: 1,059 findings graded, 111 wrong (10.5 percent), 11 of them at high confidence. No instrument that covers a system was left out | The pipeline, by pull request | Workflow run 43036528656, file 1 |
| 11 Nov | The same prompt on four systems it was not written on, three runs each: 525 findings graded, 53 wrong (10.1 percent), 6 at high confidence | The pipeline, by pull request | Workflow run 43044521233, file 2 |

What the files show: one line for each run, with how many findings were graded, how many were exact, accepted as the second reading or wrong, how many were wrong at high confidence, and how the scope decisions came out. Then the line of the whole batch, and how often each level of confidence was right.

What the files do not show, and what is not claimed:

* The answers the findings are graded against are a draft by the session, which also wrote the prompt and the entries. Every line says so: "ground truth: draft". No person has approved them.
* The findings themselves are not here. Each run wrote an evidence file, which the evidence store keeps written once for 365 days.
* Three of the 24 runs of file 1 are runs of card 12, Tamarack Holds Wait Predictor. Their run records were among the 16 that were deleted on 12 November, after the yes of the owner (the folder `2026-11-12-a-deletion`). A delete takes a run record away from the read door. It did not take away these lines, the log of the workflow run or the evidence files.

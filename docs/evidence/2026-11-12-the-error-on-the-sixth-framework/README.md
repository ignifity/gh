# The error of the findings on the sixth framework, as it was measured (12 November 2026)

Essential outcome 4B asks that a system can be assessed against other frameworks than the minimum set. The Guide on the use of generative artificial intelligence was added as a sixth framework on 11 November. Until this evening nothing said how often a finding on it is wrong, because no expected findings existed for it. This folder keeps the lines of the first measurement, so that they outlive the logs of their workflow runs. What was expected is in `docs/decisions.md`, written before the runs were asked for, and so is the result.

| When (Ottawa) | What was done | By | Where the proof is |
|---|---|---|---|
| 19:15 | Four invented systems that use generative AI and name the guide were merged, with their expected findings by clause: 36 rows each, 9 of them on the guide. No run of them existed | Pull request 238 | `register/off-board/`, `register/expected/by-clause/` |
| 19:21 | The hub was deployed with the four entries in its image | The pipeline | Workflow run 43335581918 |
| 19:26 | Twelve runs were asked for: the live prompt, assessment-v11, at the pinned snapshot, three runs for each system | Pull request 239 | Workflow run 43337068527 |
| 19:45 | The twelve records were read and graded. 432 findings graded, 46 wrong (10.6 percent), 6 of them at high confidence. On the guide: 108 graded, 12 wrong (11.1 percent). On the three other instruments that were judged: 10.7, 8.3 and 10.8 percent | Pull request 240 | Workflow run 43339603245, file 1 |
| After | The session read the reason of each of the 46 wrong findings in the evidence files, and wrote what each run answered on each row | The session | Files 2 and 3 |

What the files show:

* File 1: one line for each run, with its state, its findings by result, its model calls and its grade. Then how far the runs of one system agree, and the requirements on which they differ. Then the numbers by clause: for each run, for the batch, and for each instrument apart.
* File 2: each row of the answers, with what the answers expected and what each of the three runs came with. The totals at its end are the session's own count, and they are the numbers of the pipeline in file 1.
* File 3: the twelve rows on which the session now thinks that its own answer was too narrow, for the person who approves the answers. No answer was changed.

What the files say beside the error:

* Every run ended. No instrument that covers a system was left out. The Directive on Automated Decision-Making was left out in all twelve runs, as the answers expect: none of the four systems decides about a person.
* The three runs of one system do not agree on every requirement. They differ on 13, 7, 17 and 6 of the 36 rows of the four systems. Two runs of the same system give the same result on 67 to 92 percent of their findings.
* How often a level of confidence was right: high 81 of 87, medium 133 of 145, low 172 of 200.

What the files do not show, and what is not claimed:

* The answers are a draft by the session, which also wrote the prompt and the entries. Every graded line says "ground truth: draft". No person has approved them.
* The findings themselves are not here. Each run wrote an evidence file, which the evidence store keeps written once for 365 days, and the log of the read holds each one compressed.
* Four systems, all of one invented library. None is covered by the Directive and by the guide at once.
* A requirement of the guide is one issue with a list of about a dozen practices. The answers accept a second reading on 19 of the 36 rows of the guide. A reader that always answered partially met would have been right on 22 of the 36.
* The four entries were read after this test. From now on they are development entries, and a later prompt is not tested on them.
* The number is of one prompt, assessment-v11, with one model, at one snapshot of the standards.

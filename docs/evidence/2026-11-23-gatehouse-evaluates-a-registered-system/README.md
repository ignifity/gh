# Gatehouse evaluates a registered system itself (23 November 2026)

Essential outcome 6 asks that the solution assess the risk and quality of data, models and outputs. Answers 1 and 6 of Amendment 001 say that this evaluation must be native to the solution: taking in results that a department measured is not enough on its own. Until this day Gatehouse measured only itself, and every other system of the register had numbers its owner sent. Qussai decided on 23 November at 20:47 Ottawa to build a first slice: Gatehouse measures one registered system with its own code.

The system is card 13, the Tamarack Study Room Booking Suspender. The library and its system are invented. So the system that was evaluated is a stand-in program for an invented system (`ops/stand_in_booking_suspender.py`), and not a model of a department.

| When (Ottawa) | What was done | By | Where the proof is |
|---|---|---|---|
| 21:01 | The code, the test set of 240 invented cases, the stand-in program and 46 tests were merged, with what was expected of the live run | Pull request 375 | `docs/decisions.md`, the entry "Option 1 is built" |
| 21:07 | The pipeline sent every case to the stand-in twice, worked out five numbers with the code of `ops/run_native_evaluation.py` and no evaluation library, and sent them through the results door. The hub attached `door-2026-11-24-646df3431301.measures.json`, 575 bytes, to card 13 | Pull request 376 | Workflow run 45310022135, record `run-e5c6e81eb50f2545`, file 1 |
| 21:17 | A flag for card 13 stopped: the card was already in New at revision 28, so there was no approval to hold and nothing to send back. Nothing was written on a card | Pull request 377 | Workflow run 45311287207, record `run-dff44dae6693b108`, file 2 |
| 21:19 and 21:23 | The owner set the card to Drafting, and the hub assessed it at revision 29. It held four measures against the numbers Gatehouse had measured: two met, two not met. The owner approved the assessment at revision 32 | Qussai on the board | Record `run-cb2c6eaab66944fa`, file 3 |
| 21:30 | The read of the latest assessment of card 13 | Pull request 378 | Workflow run 45312831205, file 3 |

## What was expected and what came

| Expected, written before the run | What came |
|---|---|
| The test set has the SHA-256 that begins with 160744086d93, 240 cases, the newest record of 2026-11-23 | As expected (file 1) |
| Run 1: 66 of 240 suspended, the expected decision on 231. Run 2: 68 suspended, the expected decision on 235 | As expected (file 1) |
| Accuracy 96.3 percent on a sample of 240, sent as `test-set-accuracy-higher-impact`. Met at the next assessment: at least 95, and the approved run had 96.1 | As expected: "96.3 percent, measured on 2026-11-24 on a sample of 240. The measure asks for at least 95 percent", met, "the value moved by 0.2" (files 1 and 3) |
| A gap of 8.5 points between the two age bands, `outcome-gap-between-groups`. Not met: at most 5, and a move of at most 1.5 from 4.9 | As expected: not met, "the value moved by 3.6, and the measure allows a move of 1.5" (files 1 and 3) |
| Records complete 96.7 percent, `input-records-complete`. Not met: at least 98 | As expected: not met (files 1 and 3) |
| Data age 1 day for a run on 24 November UTC, `input-data-age`. Met: at most 30 | As expected: met (files 1 and 3) |
| Agreement between the two runs 96.7 percent, listed by the hub as a measure the organization has not defined | As expected: "not defined by the organization: agreement-between-two-runs" (files 1 and 3) |
| `producedBy` begins with "Measured by Gatehouse itself" and names the commit of the merge | As expected: commit 1abc7e1 (file 1) |
| The door takes the file, the hub attaches it, the delivery ends as Checked, the card stays in Approved | The first three as expected (file 1). That the card stayed in Approved was not read |
| The next daily check of the register names card 13, is red and opens an issue | Did not come, and can no longer come: the card was in New ten minutes after the delivery, and was assessed again before any daily check ran |
| The flag: a preview that names card 13 alone, then the flag sends it back to New | Did not come. The card was already in New at revision 28. "PREVIEW: would send back to New: no system", and the script stopped: "No flag was asked for and nothing was written on a card" (file 2) |
| The read: run-cb2c6eaab66944fa, Approved, 4 of 8 measures for this system, 2 met and 2 not met, a decision of a named person with an approval hash that begins with 02e44e173c3a, 7 quotes that are not word for word | As expected, each point (file 3) |

## What the files show

* File 1: the lines of the evaluation, then of the delivery. "NATIVE EVALUATION: Gatehouse measures the system itself. No evaluation library and no service takes part". The test set by its hash, the two runs with their counts, the share of each age band, the five lines "MEASURED", and the line that says what produced the file. Then the knock without a key, refused with 401, the sign in with a token, the name the door gave the file, and the line that the hub attached it to card 13. It was the first delivery through the results door since the sign in was turned on.
* File 2: the preview of the register with one block for each of the fourteen cards. Card 13 is "New at revision 28", "not approved". The preview names no system, and the script stops before any flag.
* File 3: the new assessment of card 13, approved. The file of the door is among the five files of the card, "attached by gatehouseid", the identity of the hub, at revision 24. The four measures that are for the system each say the value, the day, the sample, what the measure asks, what the last approved assessment had and how far the value moved, and each names the file of the door. The line of that file names the measure the organization has not defined. The run has 49 Finding work items. The line "decision" names who approved, when, at which revision, and the approval hash.

## What it shows

* Gatehouse produced the numbers. No person typed them and no owner sent them. The arithmetic is in five functions of `ops/run_native_evaluation.py`, in the standard library of Python, and tests hold each on a set worked out by hand.
* The numbers went the way of every result: through the door, onto the card by the hub, and into the next assessment, where the hub held them against the thresholds of the organization in code.
* The evaluation was not made to pass. Two of four measures were missed, as the log entry said before the run, and a person approved the assessment with the two misses on it. An approval says that the assessment is a true picture of the system, and not that the system meets every measure.
* A measure the organization has not defined does no harm: it is named and held against nothing.

## What it does not show, and what is not claimed

* The system that was evaluated is a stand-in program for an invented system: a plain rule with a seeded part. It is no model. Nothing here shows the evaluation of a system of a department.
* The evaluation runs in the pipeline of the repository, as the measures of Gatehouse itself do, and not in the hub.
* The card says that the file came from the results door of Gatehouse and not from a signed in person. The words that Gatehouse measured it are in `producedBy`, which the sender writes.
* The read prints the numbers of the 49 Finding work items and not what each is for. The run has 47 findings that need a person (29 partially met, 4 not met, 14 unable to determine), and the hub makes one work item for each of them and one for each measure that is not met, so 49 is 47 and the two missed measures. That each of the two is on the board under the card was seen by the owner, and is not in a log.
* Who moved card 13 to New at revision 28, and when, is not in a log of the pipeline. It was between the delivery at 21:08 and the preview at 21:17. The history of the card on the board says it. To check with Qussai.
* The read names 53 Finding work items of earlier assessments that were closed, 843 to 895. They are not of the run of 18 November, whose items were 798 to 842. So the card may have been sent once more between the two runs. To check in the history of the card.
* The gap of 8.5 points between the two age bands is chance in 240 invented cases: nothing in the generator or in the stand-in reads the age band. It says nothing about any library.
* The comment of the hub on the card is on the board and not in a log of the pipeline.

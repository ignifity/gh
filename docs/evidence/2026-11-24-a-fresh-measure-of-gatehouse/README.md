# A fresh measure of Gatehouse (24 November 2026)

Gatehouse is registered on its own board as card 3, and three measures of the organization are for it: how often a finding is wrong, how many runs left out an instrument that covers their system, and how far two batches of the same inputs differ (`measures/`). Until today the card held numbers of assessment-v11, of 11 and 12 November. assessment-v15 serves since 14 November, and the expected findings the runs are graded against were reviewed by Qussai today. This folder keeps the fresh measure of the prompt that serves, graded against the answers as he left them.

What the session expected was logged before the runs (`docs/decisions.md`, the entry of pull request 382): (a) the ask is green; at the read, (b) 32 of 32 runs end as Evaluated; (c) no run leaves out an instrument that covers its system; (d) at most 15 percent of the findings are wrong; (e) the two batches are at most 3 points apart.

| When (Ottawa) | What was done | By | Where the proof is |
|---|---|---|---|
| 11:43 | The 32 runs were asked for: two batches of the same inputs, one run of each of the 16 entries that have answers and no file | Pull request 382 | Workflow run 45440504412 |
| 15:27 to 17:17 | Qussai reviewed the expected findings in dispute | Qussai | Pull request 384, merged by him at 17:33 |
| 17:38 | The read graded the 32 runs against the answers as he left them and printed the results file of Gatehouse | Pull request 385 | Workflow run 45502852602, file 1 |
| 17:42 | Qussai said yes to sending the file to card 3 and to taking the card through its gates again | Qussai, in the session | `docs/decisions.md`, the entry of 24 November on the delivery |
| 17:55 to 17:56 | The pipeline sent the file to card 3 through the results door, and the hub attached it as `door-2026-11-24-247eed7ec49f.measures.json`, 441 bytes. The card stayed in Approved | Pull request 386 | Workflow run 45505387439, file 2. Record `run-457ccfd621dbf4e4` |
| 18:01 to 18:02 | The preview named card 3 with the files changed, and no other system to send back. The flag sent card 3 back to New | Pull request 387 | Workflow run 45506242334, file 3. Records `run-2a5fc4ad36e4a01d` and `run-d7fcc36b8f6c68bc` |
| 18:24 and 18:27 | Card 3 to Drafting. The hub assessed it as run-f2497971ad121c58 at 18:24, and Qussai approved the assessment at 18:27, at revision 43 | Qussai, on the board | His words in the session at 18:27, "card 3 approved", with the comment of the hub. File 4 |
| 18:32 to 18:33 | The read door gave back the latest assessment of card 3: Approved, with the three measures of Gatehouse, two met and one not met | Pull request 388 | Workflow run 45510840467, file 4 |

## What came

| Point | Expected | What came |
|---|---|---|
| (b) | 32 of 32 runs end as Evaluated | 32 of 32 |
| (c) | No run leaves out an instrument that covers its system | **Not met.** One run of 32 left out two: in the first batch the lost item charge adjuster decided, with all three votes, that a charge worked out from the price and the age of an item and how often it was borrowed is no administrative decision about a client. So the Directive on Automated Decision-Making and the Algorithmic Impact Assessment were not judged. Its answers accept yes or unable to determine. Its run in the second batch judged both |
| (d) | At most 15 percent of the findings are wrong | 94 of 1,274, 7.4 percent, 8 of them at high confidence |
| (e) | The two batches are at most 3 points apart | 40 and 54 wrong of 637, 6.3 and 8.5 percent: 2.2 points |

The registration of the lost item charge adjuster is the one of finding F30 (13 November): it does not settle whether its charge is a decision about a client, and on 13 November the same prompt left the same two instruments out in two of six runs of it. The answers stay a draft: Qussai changed 28 rows of them today and approved none as a whole.

## The results file

The read wrote `gatehouse.measures.json` from the two batches, as `ops/run_evaluation.py` works it out:

| Measure | Value | Sample | What the organization asks |
|---|---|---|---|
| `gatehouse-wrong-findings` | 7.4 percent | 1,274 findings | at most 15 |
| `gatehouse-instruments-left-out` | 1 run | 32 runs | at most 0 |
| `gatehouse-difference-between-two-batches` | 2.2 points | 2 batches | at most 3 |

Its line `producedBy` says that the runs were graded by clause against draft answers. The kept runs give the same three numbers again: `tests/process/test_regrade.py`, the test of the measures sent to the card of Gatehouse on 24 November.

## Card 3, after the fresh measure reached it

The assessment ran the prompt that serves, assessment-v15, on the registration of revision 40: 36 findings, met 1, partially met 16, not met 9, not applicable 8, unable to determine 2. The approval of 13 November had been of assessment-v11, with 36 findings: met 2, partially met 17, not met 9, not applicable 6, unable to determine 2. The hub held the three measures against the newest result of each on the card, in code:

| Measure | What the assessment says | Against the last approved assessment |
|---|---|---|
| `gatehouse-wrong-findings` | Met: 7.4 percent on a sample of 1,274, at most 15 | 10.6 percent: moved by 3.2 |
| `gatehouse-difference-between-two-batches` | Met: 2.2 points on a sample of 2, at most 3 | 1.7 points: moved by 0.5 |
| `gatehouse-instruments-left-out` | **Not met**: 1 run on a sample of 32, at most 0 | 0 runs: moved by 1 |

Each line names `door-2026-11-24-247eed7ec49f.measures.json`, sent through the results door by a system. The run has 28 Finding work items, 945 to 972: one for each of its 27 findings that need a person, and one for the missed measure. Qussai approved it at 18:27 Ottawa with no finding overridden, approval hash 07ccbb14d3cf, written on the card. So the miss is in an approved assessment as it is, and the next one holds its numbers against these.


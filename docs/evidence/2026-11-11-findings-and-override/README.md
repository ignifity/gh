# Finding work items and an override, live (11 November 2026)

Qussai assessed and approved work item 6, Tamarack Overdue Notice Assistant, two times on the morning of 11 November, signed in to Azure DevOps as himself. The hub was pinned to assessment-v11 at `snap-c120d96906c924b8` just before. The card and its system are invented. The results are logged in `docs/decisions.md`, entries of 11 November: "The read of card 6" and "The second read of card 6".

| When (Ottawa) | What a person did | What Gatehouse did | Evidence here |
|---|---|---|---|
| About 10:50 | Moved the card to Drafting | Assessed it (run `run-4781f594283c3b7d`, 29 findings), made 25 Finding work items under the card (43 to 67), closed the 14 open ones of the assessment before, and moved the card to Awaiting approval | `1-card-6-in-awaiting-approval-with-its-findings.png`, `2-finding-67-made-by-the-hub.png` |
| 10:53 | Moved the card to Approved, without giving a finding another result | Recorded the approval, with no override | `3-card-6-approved-the-first-time.png` |
| About 11:01 | Moved the card to Drafting again | Assessed it again (run `run-7000952048f11373`, 30 findings), made 27 Finding work items (68 to 94), and closed the 25 of the run before | |
| 11:05 | On finding 94, set Gatehouse Reviewed Result to "not applicable", wrote a reason and saved. Then moved the card to Approved | Recorded the approval with one override: the finding, the result before and after, his name, the revision of the work item, and the fingerprint of the reason | `4-card-6-approved-again-after-the-override.png` |

What the files show:

* File 1: the card in Awaiting approval, last updated by gatehouseid, the identity of the hub. It has 54 links, and the first child is a Finding.
* File 2: finding 67. The title holds the result and the clause. It is assigned to the owner of the system. The description holds the result, the confidence, a link to the clause, the evidence, the reason, the run it comes from, the place of the evidence file, and what a reviewer can do. The form shows the requirement, the instrument, the result and the confidence. The parent is the card.
* File 3: the card in Approved, last updated by qussai khader.
* File 4: the card in Approved after the second approval, with 81 links. The fields under "Gatehouse run" still show the first approval (`run-4781f594283c3b7d`, approved on 3:53 PM, which is UTC: 10:53 in Ottawa). The picture was taken at the move, before the hub wrote the second approval.

What the files do not show:

* Finding 94 with its reviewed result and its reason. Qussai sent that screenshot too. It shows the words of the reason, and those stay on the work item, so it is not kept here. The record of the approval holds their fingerprint, which begins with `d93ab3c0ec9e`.
* The records of the two runs. The pipeline reads them through the read door (workflow runs 43053478633 and 43055582265), and the logs of those runs hold them.
* Which runs made the Finding work items 14 to 42. Qussai confirmed at 12:53 that he assessed the card two more times earlier that morning, before the run he approved at 10:53. So those items are of these two runs. Their records were not read.

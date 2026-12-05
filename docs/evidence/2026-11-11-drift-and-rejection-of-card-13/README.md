# A value that drifts, an exception and a rejection, live (11 November 2026)

Qussai worked on work item 13, Tamarack Study Room Booking Suspender, signed in to Azure DevOps as himself. The hub ran the code of pull requests 163 and 164, pinned to assessment-v11 at `snap-c120d96906c924b8`, with the measures of the organization `measures-b8d74bae846d3667`. The card, its system and both results files are invented. What was expected is in `docs/decisions.md`, written before each step, and so are the results.

| When (Ottawa) | What a person did | What Gatehouse did | Evidence here |
|---|---|---|---|
| 15:14 | Attached `study-room-november-10.measures.json` and moved the card to Drafting | Assessed the card (run `run-0f2ca5307d994bb9`). It held the measures of the organization against the file, in code: 3 met and 1 not met, the accuracy of 92.5 percent where the measure asks for 95. It made a Finding work item for the missed measure, number 243 | File 3, second part |
| 18:15 | Gave Finding 243 the reviewed result "partially met", with a reason | | |
| 18:16 | Moved the card to Approved (revision 5) | Recorded the approval. It covers the missed measure with the reviewer's result, and its note says so and names the Finding where the reason is | File 1 |
| 18:24 | Attached a second results file, `study-room-november-11.measures.json`, and left the card in Approved | Nothing. The card is not watched for files while it rests | File 2 |
| 18:25 | | The pipeline asked for a check of the register. It named card 13 as files changed: "1 added, 0 taken away, 0 renamed. The approval was bound to the files as they were." | Workflow run 43119721078 |
| About 18:33 | Moved the card to Drafting | Assessed it again (run `run-35bafde50ebddc16`), with both files. For each measure the newest result counted, and each was held against the value of the approved run. The gap between two groups is not met: 4.9 points is within the 5 the measure asks, but it moved by 1.8 from 3.1, and the measure allows a move of 1.5. It made Finding 324 for it and closed the 58 Finding work items of the first run | File 3, first part |
| 18:43 | Moved the card to Rejected (revision 12) | Recorded the rejection 49 seconds later and wrote it on the card. The card stays in Rejected | File 4 |
| 18:46 | | The pipeline read both runs through the read door | File 3 |

What the files show:

* File 1: the card in Approved with the note of the approval. "The approval covers 1 finding(s) with the result a reviewer gave in place of the assessment's: Measure: Accuracy on the test set, for a system of Level II and above: not met became partially met, by qussai khader (Finding work item 243, where the reason is)."
* File 2: the card in Approved with two attachments, the second one added "Just now", and the card last updated by a person.
* File 3: what the pipeline read, copied from the log of workflow run 43122335153. For each run: the state, the counts of the findings, the files with their size, their SHA-256, who attached each and at which revision, the measures with their sentences, the Finding work items, and the decision. The rejected run names the approved run as the baseline of each measure. The approved run has one override, with the fingerprint of the reason.
* File 4: the note of the rejection, as the board gives it, with the two revisions.

What the files do not show:

* The reason of the exception and the reason of the rejection. They are a person's words. They stay on the board. The record keeps the fingerprint of the first, and the hub never reads a comment.
* A picture of the card in Rejected. The session read the card through the API of the board and cannot keep a picture. File 4 is the text.
* The two records in full. They are in the log of workflow run 43122335153.
* A slip on the way. The second file was first attached to card 6 and not saved. The session saw the card number in the picture, the change was dropped, and the check of the register held card 6 as current. It is in the log.
* One thing to know. The model read the same registration in both runs, because no file reaches the model. Even so, 9 of the 62 requirements got another result in the second run. None went from met to not met or back.

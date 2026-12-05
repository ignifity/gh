# A deletion, in two halves (12 November 2026)

Essential outcome 3A asks that an organization can delete what Gatehouse holds on a system. A deletion has two halves. A preview names the run records the hub holds on one system and deletes nothing. A delete is locked to the fingerprint of a preview, and it is asked for only after the yes of a person on the list that preview names. This folder is the proof of both. What was expected is in `docs/decisions.md`, written before each run, and so are the results.

| When (Ottawa) | What was done | By | Where the proof is |
|---|---|---|---|
| 13:18 to 13:19 | A preview was asked for through the door, for card 12, Tamarack Holds Wait Predictor, an invented system that is under development. A request without a key was refused. The hub named 16 run records, each by its id, its state and the moment it was made and last written, gave the list the fingerprint `del-14807ec793caf191`, and named the 16 evidence files that stay. Nothing was deleted | Pull request 213 | Workflow run 43278461108, file 1 |
| 14:05 | The owner was told what the list holds: 16 evaluation runs of 11 November, none with a decision of a person, three of them of the batch behind a row of the test report | The session, in the chat | The log |
| 15:06 | The owner said yes, after he was asked once more in plain words, with the card, the number of records, the fingerprint, and that a delete cannot be undone | Qussai, in the chat | The log |
| 15:14 to 15:16 | The delete was asked for through the door, with the fingerprint. The script ran a preview first: the same fingerprint, the same 16 records. The hub read the records once more and deleted them. Each of the 16 was then not on record at the read door, and the door had no assessment of the system. The 16 evidence files stay | Pull request 222 | Workflow run 43298386932, file 2 |

What the files show:

* File 1: the preview of 13:19. The request and its reason, the door that refuses a call without a key, the record of the preview with the commit of the hub, the 16 records, the fingerprint, the evidence files that stay, and the last line, which says that nothing was deleted.
* File 2: the delete of 15:16. The preview of that run, with the same fingerprint. The record of the delete: who asked, the commit of the hub, the fingerprint and what the request expected, and the 16 records, each marked as deleted. Then one line for each record that is no longer at the read door, and the last lines: 16 deleted, 16 evidence files that stay.

What the files do not show, and what is not claimed:

* All 16 records were evaluation runs of 11 November, from six batches, and none had a decision of a person. Card 12 had no assessment of its own. A delete of the records of a system that a person approved was not tried.
* The evidence files are not deleted. They are written once and kept 365 days, and they go when their time is over. The timeline is kept: it is the audit. The card stays on the board.
* What rested on these records is kept elsewhere: the lines of the measure they were part of are in the folder `2026-11-11-the-error-of-assessment-v11`.
* The person who said yes is also the person who built the prototype with the session. In an organization the yes is of the owner of the system or of the person who answers for its records.

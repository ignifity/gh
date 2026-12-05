# A run read by the revision it was started at (12 November 2026)

Essential outcome 2A asks that another system can read the governance information Gatehouse holds. Until this evening the pipeline, which stands for another system, read one thing: the latest assessment of a card. A run that a newer one replaced could not be read, because nobody outside the hub knew its id. This folder is the proof of the first such read. What was expected is in `docs/decisions.md`, written before the merge of pull request 236, and so is the result.

| When (Ottawa) | What was done | By | Where the proof is |
|---|---|---|---|
| 16:14 | Card 3 was sent for an assessment at revision 23, and taken back to New at revision 24, within seconds | Qussai, on the board | File 1 here: the run was made at revision 23. The folder `2026-11-12-the-first-listener`, file 5: the move back to New |
| 16:17 | Card 3 was sent again, at revision 25. Both runs ended, and both waited | Qussai, on the board, and the hub | The log, entry "The new assessment of card 3 holds the measure against 15 percent" |
| 16:46 | The reviewer approved. The decision is on the newer run | Qussai, on the board | The folder `2026-11-12-the-first-attestation`, file 3 |
| 18:45 | The pipeline worked out the id of the older run from the card, the revision and the prompt version, asked the door of one run for it, and got the record: Superseded, no decision | Pull request 236 | Workflow run 43331516112, file 1 |
| 18:45 | The check of the register named the commit of the code that answered it: the merge that had been deployed ten minutes before | Pull request 236 | Workflow run 43331515970, file 2 |
| 18:45 | The queue of the listener held no event | Pull request 236 | Workflow run 43331516100, file 3 |

What the files show:

* File 1: the two runs of card 3, side by side. The id of the older one, `run-fc151f0d35920d43`, is `run-` and the first 16 signs of the SHA-256 of `3|23|1|assessment-v11`: the work item, the revision, the phase and the prompt version. The script made that id before it asked, and the record that came back has that id and that revision. The door of one run refused a call without a key, like the door of the latest assessment. The older run made the Finding work items 420 to 450, which the newer run closed. It holds no decision. Its state is Superseded. By the code the hub writes that state on an older run that still waits when a reviewer decides on the card, and the one decision on card 3 since 16:17 is the approval of 16:46. The record does not say when the state was written: the timeline does, and it was not read here.
* File 2: the check of the register. The line `code` names commit `ebad218`, the merge of pull request 235, whose deploy ended at 18:35. Eleven systems: two current, nine not approved, none to send back.
* File 3: the queue refused a call without a token, and no event waited.

What the files do not show, and what is not claimed:

* The older run holds no sentence that says why it stopped. The hub writes that sentence since the deploy of pull request 234, at 18:16, and this run was replaced at 16:46. A run that stops after that deploy is needed to show it, and none exists yet.
* The older run showed its findings on the card, and moved the card to Awaiting approval, although the card had been sent again. That was the fault of 16:17 (finding F27), which pull request 231 mended at 17:36. A card that is sent twice after the mend was not tried yet: it needs a person on the board.
* The two runs read the same registration with the same prompt against the same standards, and they differ: 39 findings and 36. The older run left the scope of the AI Strategy open and judged its three requirements. The newer run found that the AI Strategy does not cover the system. This is finding F28, which is open.
* The reader must know the revision. The door does not list the runs of a card. An event of a change on the board says the revision, so a system that listens has it.

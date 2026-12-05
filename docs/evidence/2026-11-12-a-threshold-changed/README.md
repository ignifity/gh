# A threshold changed, and the system it is for was sent back (12 November 2026)

Essential outcome 6B asks that an organization defines, evaluates and reassesses its measures, with thresholds it can set. A measure of the organization is a file, and its threshold is one number in it. This folder is the proof that a changed threshold reaches the approved system it is for, and no other, and that the next assessment of that system holds its results against the new number. What was expected is in `docs/decisions.md`, written before each step, and so are the results.

| When (Ottawa) | What was done | By | Where the proof is |
|---|---|---|---|
| 15:02 | Card 3, Gatehouse itself, was approved, under the measures as they were: the measure `gatehouse-wrong-findings` asked for at most 20 percent, and 10.1 percent was measured | Qussai, on the board | The folder `2026-11-12-gatehouse-assessed-itself`, file 6 |
| 15:23 | The threshold went from 20 to 15 percent, by one number in `measures/gatehouse-wrong-findings.json`, with the reason in the log. The merge deployed the hub, which ended green at 15:29 | Pull request 223 | Workflow run 43299913590 |
| 15:34 | A preview of the register named card 3: measures changed, 1 changed, `gatehouse-wrong-findings`. It named card 4 for four measures that were new for it on 11 November, and held card 6 as current. It wrote nothing on a card | Pull request 225 | Workflow run 43301452756, file 1 |
| 15:39 | The flag sent cards 3 and 4 back to New, each with a note that names the change. It ran a preview first, which named the same two cards at the same revisions | Pull request 226 | Workflow run 43302314407, file 2 |
| 16:14 to 16:19 | The owner of card 3 sent it for a new assessment. The card was sent twice within four minutes, so two assessments ran, and the newer one is the one the read door gives | Qussai, on the board. The hub | File 3 |
| 16:21 | The new record was read: the measures of today, `measures-ed99606508ad0e37`, and the measure of wrong findings held against the new number: 10.1 percent, at most 15 percent, met. The record also says what the last approved assessment had, and that the value moved by 0 | Pull request 228 | Workflow run 43309477180, file 3 |
| 16:46 | The new assessment was approved, bound to its content by its own approval hash | Qussai, on the board | File 4 |
| 16:49 | The approved record was read | Pull request 229 | Workflow run 43313987860, file 4 |

What the files show:

* File 1: the preview. Each of the eleven systems of the register with its state, its revision and its outcome. For card 3: the run that was approved, the measures it was held against, the measures of today, and the one measure that changed for this system.
* File 2: the flag. The preview of that run, then the record of the flag with the words "sent back to New" on the two cards, and the last line.
* File 3: the new assessment as the pipeline read it. The line of each measure names the threshold it was held against and the file its value came from.
* File 4: the same record after the approval: who approved, when, at which revision of the card, and the first signs of the approval hash.

What the files do not show, and what is not claimed:

* The whole chain took 83 minutes, from the merge of the threshold at 15:23 to the approval at 16:46. The pipeline and the hub needed 16 of them, up to the flag. The rest was the wait for a person, and two assessments.
* 11 of the 36 results of the new assessment differ from the one that was approved at 15:02, with the same registration. That is the model, not the threshold: no measure is read by the model. It is a finding of its own, in the log.
* A threshold that a system no longer meets after the change. This change was a tightening that the system still meets. A measure that is not met is shown on another card (`docs/test-report.md`, outcome 6).
* The number 15 was decided by the session, with its reason in the log, and the owner can change it with one line. In an organization the threshold is set by the people who answer for the risk.
* Card 4 was sent back by the same flag, because a flag sends back every system its preview names. Its approval was out of date since 11 November. It is an invented system and waits in New.

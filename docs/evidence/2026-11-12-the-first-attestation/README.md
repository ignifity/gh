# The first attestation on the live board (12 November 2026)

Essential outcome 4D asks that Gatehouse holds the assurance artefacts of a system and says who provided each. An attestation is one kind: the word of a named person about one requirement, as a file on the card of the system. This folder is the proof of the first one. What was expected is in `docs/decisions.md`, written before each step, and so are the results.

| When (Ottawa) | What was done | By | Where the proof is |
|---|---|---|---|
| 14:22 | The assessment of card 3 could not decide one requirement, the one on controlled test environments: the registration is silent on it | The hub | The folder `2026-11-12-gatehouse-assessed-itself`, file 3 |
| 15:40 | A file with one sentence on that requirement was written from what the repository shows, and sent to the owner of the system. He was asked to read the sentence and to attach the file only if it is true as he knows it | The session, in the chat | File 1 |
| 16:13 | The file was attached to card 3, and the card was sent for a new assessment | Qussai, on the board | File 2 |
| 16:17 | The assessment read the file from the card. The record names the file by its hash, who attached it and when, the requirement, the last day the statement holds, and that it counts. No model read it. The finding on the requirement is the assessment's own: partially met, resting on two sentences of the registration | The hub | File 2 |
| 16:45 | The reviewer gave that finding another result, met, with a reason, on its work item | Qussai, on the board | File 3 |
| 16:46 | The card was approved. The decision names the finding, the two results, who changed it and when, and a fingerprint of the reason | Qussai, on the board | File 3 |
| 16:49 | The approved record was read through the read door | Pull request 229 | Workflow run 43313987860, file 3 |

What the files show:

* File 1: the attestation as it was attached, 479 bytes. Its SHA-256 starts with `1928b73127cc`, which is the hash the record names for the file on the card: what was sent and what was attached are the same bytes. The file says which system, which requirement, what is attested and until when. It does not say who attests, and it has no place to: that is the person who attached it, by the sign in.
* File 2: the lines of the read on the file and on the attestation, and the finding of the assessment on the same requirement.
* File 3: the decision, and the one finding the reviewer gave another result.

What the files do not show, and what is not claimed:

* The person who attests is also the reviewer who accepted the attestation, and the owner of the system. The prototype has one person on its board. In an organization these are different people, and the record names each of them.
* The sentence was drafted by the session, which is an AI model, from the files of the repository. It became the word of a person when he read it and attached it. Nobody checked the statement beyond that.
* The reason of the reviewer is on the work item and nowhere else. The record keeps its fingerprint, and it is never sent to a model.
* An attestation that does not count, one whose last day passed, and one on a card whose registration changed after it was attached are held by tests and were not tried on the live board.
* An attestation changes no result by itself. Here the result changed because a reviewer accepted it.
* Between 14:22 and 16:17 the assessment's own result on this requirement went from unable to determine to partially met, and the registration was the same. That is not the attestation. No model is given it, which a test of the hub holds (`The_judge_never_reads_an_attestation`), and the finding names the two sentences of the registration it rests on. It is one of 11 results of 36 that differ between the two assessments: the log, entry "The new assessment of card 3 holds the measure against 15 percent".

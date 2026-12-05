# The files of a card are evidence, live (11 November 2026)

Qussai attached a file to work item 6, Tamarack Overdue Notice Assistant, had the card assessed, replaced the file, and tried to approve. He was signed in to Azure DevOps as himself. The hub ran the code of pull requests 159 and 161, pinned to assessment-v11 at `snap-c120d96906c924b8`. The card, its system and the file are invented. The results are logged in `docs/decisions.md`, entries of 11 November: "The files of a card and the measures of the organization, live" and "The read after the deploy of pull request 163".

| When (Ottawa) | What a person did | What Gatehouse did | Evidence here |
|---|---|---|---|
| 15:12 | Attached `tamarack-review-note.txt` (135 bytes) to the card and moved it to Drafting | Assessed the card (run `run-365c91ae1b9a12f6`, at revision 45). It kept a copy of the file under the hash of its content, and its note names the file, the size, who attached it and when, and the start of the hash. The approval hash covers the findings, the registration and the files | `1-the-note-of-the-first-assessment-with-a-file.txt` |
| 15:38 | Replaced the file by a second version, with the same name and the same size, and then moved the card to Approved (revision 49) | Refused the approval, because the files are no longer the ones that were assessed. It wrote the reason on the card and moved the card back to New | `2-card-6-back-in-new-after-the-refused-approval.png`, `3-the-note-of-the-refused-approval.png` |
| About 15:47 | Moved the card to Drafting | Assessed it again (run `run-94bed5ce4cfd8b38`, at revision 51), with the second version of the file | |
| 15:53 | Moved the card to Approved (revision 54) | Recorded the approval | `4-card-6-approved-after-the-new-assessment.png` |

What the files show:

* File 1: the note of the first assessment, as text, copied from the card. Near its end: "1 file(s) were attached to this card when it was assessed. Gatehouse keeps a copy of 1 of them, each under the hash of its content." Then the file by name, with 135 bytes, attached by qussai khader on 11 Nov 2026 at 20:12 UTC (15:12 in Ottawa), and the first twelve signs of its SHA-256, `4229e7ab7694`. The session worked out the whole hash from the bytes before the file existed, and the twelve signs are its start. The last lines say what the approval hash covers, and that the approval does not count if a file is added, replaced or taken away.
* File 2: the card back in New, last updated by gatehouseid, the identity of the hub, with one attachment. The fields under "Gatehouse run" show the newest approval that counted, the one of the morning (`run-7000952048f11373`, 4:05 PM, which is UTC: 11:05 in Ottawa).
* File 3: the note the hub wrote: the approval does not count, revision 45 was assessed and revision 49 was approved, a file was added, replaced or taken away, and the way out is a move to Drafting.
* File 4: the card in Approved, with the note of the approval at revision 54 and, under it, the note of the new assessment.

What the files do not show:

* The records. The pipeline read the record of the second run through the read door after the approval (workflow run 43101304468). It holds the file with its whole SHA-256, `ec43dfa6c8bc85f939c0bbc0219ed5c6dd71143ab5a48a898114c7c2b4f55a52`, who attached it and at which revision, where the copy is in the evidence store, the fingerprint of the files in the approval binding, and the decision.
* The record of the first run, `run-365c91ae1b9a12f6`. It was never approved and is no longer the newest run of the card, so the read door does not give it.
* One thing that was wrong. The note of the approval in file 4 says that the approval binds to the findings and "to the registration as it was assessed". It did bind to the file as well, and the note did not say so. Pull request 163 mended the note the same afternoon: it now names the files the hash covers.
* That the findings read the file. They do not: the note says "The findings above do not read them yet." The file is kept as evidence, with who provided it, and the approval covers it.

# A file that stops its reader, on a card of the board (17 November 2026)

A Word file or a PDF of a card comes from outside. On 16 November the session made two files of about a thousand bytes that end the process that reads them: .NET ends the process, and no code can catch it. So since that day the hub reads each Word file and each PDF in a process of its own, which is given nothing of the hub, may hold 96 megabytes, and is stopped when it takes longer than 20 seconds (pull request 341; `docs/spoke-design.md`, decision 50; `docs/evidence/2026-11-16-the-reader-held-against-files-of-other-programs`). Tests held that with the two files. Card 686 showed the same day that the reader works on the live hub for two good documents, and it did not carry such a file. This folder keeps the card that did.

The card is card 738. The owner made it as a copy of card 13, Tamarack Study Room Booking Suspender, with none of its files, links or child cards, and attached one file: `made-to-stop-the-reader.pdf`, the file of 974 bytes the session had made, with one sentence and two drawings that draw each other. The system, the library and the file are invented.

This page was written on 18 November 2026. The read ran on 17 November and was green, and what came of it was not written in the repository until then: the log had the expectation and not the result.

| When (Ottawa) | What was done | By | Where the proof is |
|---|---|---|---|
| 16 Nov, 13:36 | The hub that reads a document in a process of its own was deployed | The merge of pull request 341 | Workflow run 43929287203. The record of the run names the commit of the hub |
| 17 Nov, 16:50 | One file was attached to card 738, a copy of card 13, and the card was moved to Drafting | Qussai, on the board | File 1: the record names the file, its size, its hash, who attached it and when |
| 16:51 | The hub assessed the card: run-112644db2d1abd80, 62 findings, 59 Finding work items | The hub | File 1 |
| 16:54 | The run was read through the door, with the record whole | Pull request 349 | Workflow run 44184734787, file 1 |

## What was expected, and what came

The expectations were logged before the read (`docs/decisions.md`, the entry of pull request 349).

| Expected | What came |
|---|---|
| The hub kept one file and the judge read none | As expected: 1 attached, 1 kept, 0 read |
| The record says of the file: "Gatehouse could not take the text out of it: its reader stopped on this file. Print it to a new PDF, then attach that." | Those words, to the letter |
| The run waits for its review as DraftPendingApproval, with about 62 findings, as the other copies of card 13 had | As expected: 62 findings, and 59 Finding work items under the card |
| Its record names the commit 7d5212c | As expected. The record is what the published interface says a run record is |
| Another result would mean that the hub does not find itself in the image, or that the hub ended: no assessment at all, or a run left as Drafting | Neither came |

Beside the expectations. The findings: 7 met, 22 partially met, 4 not met, 29 unable to determine. Card 686, a copy of the same card with two documents that were read, had 14 that could not be determined. No quoted passage is named as the words of no source. A fingerprint of the file is on the record, for the approval to be bound to, though the judge did not read the file.

## What it shows, and what it does not

It shows on the live hub what the change of 16 November was made for: a file that ends the process that reads it ends only that process. The hub went on, the card was assessed like any other, and the record says of the file why it was not read, in words its owner can act on.

It is one file of one kind. The session made a second file that ends its reader, a packed table with widths below zero: tests give it to the real reader, and no card carried it.

It does not show a file that needs more memory than its reader has, or a reader that takes too long. Tests hold both, and no card carried such a file.

It does not show an approval, and the session did not read the card itself: not the comment of the hub and not the 59 Finding work items. What stands here is what the record of the hub says, read through the door.

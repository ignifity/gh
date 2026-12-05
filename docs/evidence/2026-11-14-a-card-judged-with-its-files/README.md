# A card of the board judged with its files (14 November 2026)

Until this day the judge read the registration of a system and nothing else. A file on the card was kept under the hash of its content and the approval covered it, and no finding rested on it. Since 13 November the prompt assessment-v15 gives the judge the text files of a card as evidence. It was graded twice before it could go live, and the second grading met its rule (`docs/evidence/2026-11-13-the-second-grading-of-assessment-v15`). This folder keeps the first card of the board that was judged with its files.

The card is card 13, Tamarack Study Room Booking Suspender. It is the system of the second grading, so the live run can be held against the ten graded runs and against the answers. The system, the library and the two files are invented.

| When (Ottawa) | What was done | By | Where the proof is |
|---|---|---|---|
| Between 14:28 and 14:33 | The prompt version was set to assessment-v15 in App Configuration, and the hub was restarted | Qussai, in Cloud Shell | His paste in the session. The record of the run names the prompt |
| 14:32 | Two files were attached to card 13: a review of the suspensions of a quarter and a record of the consultations before launch | Qussai, on the board | File 1: the record names each file, its hash, who attached it and at which revision |
| 14:33 | The card was moved to Drafting, and the hub assessed it: run-34740e69ffc29075, 62 findings | Qussai moved the card. The hub assessed | File 1 |
| 14:38 | The assessment was approved | Qussai, on the board | File 1: the decision, with the hash of the approval and the fingerprint of the files |
| 14:50 | The run was read through the door | Pull request 310 | Workflow run 43634221130, file 1 |
| 15:05 | The record was read whole, through the door of one run | Pull request 311 | Workflow run 43635564349. File 3 keeps what a grade reads |
| 15:10 | The findings were held against the answers | The session | File 2 |

## What was expected, and what came

The expectations were logged before the read (`docs/decisions.md`, the entry of pull request 310).

| Expected | What came |
|---|---|
| The door refuses a call without a key | It did, with 401 |
| The latest record of card 13 is of assessment-v15, made by the hub at commit b654559, and stands as Approved | It is |
| Two files were on the card, the hub kept both, and the judge read both | Half wrong, and the mistake is the session's. Four files were on the card: the two of this day and two results files of 11 November. The hub kept all four. The judge read the two text files. Of each results file the record says: "It is a results file: the measures read it, and the judge does not." |
| Between 25 and 45 findings quote a file, and every source is the registration or one of the two files | 31 of 62 quote a file. By source: the registration 40, the record of consultations 15, the review of suspensions 22 |
| Each of the five rows that only a file can settle, where the print shows it, has a result the answers accept | The print showed one of the five, and it was accepted. The whole record shows all five: four as the answers expect, one not (file 2) |
| The approval is by a named person, bound to the content and to the files | It is |
| The record is what the published interface says | It is |

## The run against the answers

The answers are those of the entry `study-room-booking-suspender-with-files`: the same system with the same two files. The hash the hub recorded for each file of the card is the hash of the file in the repository.

* The four scope decisions are right.
* Of 62 findings 47 are exact, 11 are accepted as the second reading and 4 are wrong: 6.5 percent. None is wrong at high confidence, and the 8 findings at high confidence are all right. The five graded runs with these files had 7.4 percent.
* Four of the five rows that only a file can settle came as the answers expect. The fifth is counsel from the concept stage (6.3.12): the answers expect met, and the run says partially met. It found in the file that counsel was asked before any code was written, and held against it that the file names the counsel of the library and no senior official. Four of the five graded runs had said met.
* The run quotes 140 passages. 129 are in the registration or in a file word for word, 4 differ by a capital letter, and 3 carry the label of a field in front. 4 change a word: a sentence that begins with "The officer" is quoted as "The privacy officer", in four findings.
* The hub lowered one finding from high to medium confidence, because a quoted passage was not the words of the record.

## What it shows, and what it does not

It shows that on the live board a text file of a card reaches the judge, that a finding can rest on it, that the record says which file each quote comes from, and that the approval of the person is bound to the files that were read. It shows that the hub, and not the model, says where a quote comes from: the model changed a word in one sentence, and the record still names the right file.

It does not show much about the error. It is one card and one run, and the answers are a draft that no person approved. No answer was changed after the run: the rows that differ go to the review of the person who approves the answers.

It does not show a file that is not plain text. A PDF or a Word file is kept under its hash, and the judge does not read it.

A quote that is not word for word is seen only at high confidence. The four findings with the changed word are at medium confidence, where the rule does not look.

The grade rests on one thing the read does not show: that the card holds the registration of the entry. The record names the hash of the registration and not its text. What supports it: 58 passages the run quotes are in the registration of the entry word for word.

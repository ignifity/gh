# The review of the expected answers

Kawtar Salik reviews and approves the expected answers by clause (`register/expected/by-clause/`). This folder is what she works from. The session made it on 12 November 2026. Until her approval is merged, every grade says draft.

Read first: `docs/review-guide.md`. It says what each result means, what counts as evidence, how scope works, how to mark a row, and how long the work takes.

## The order of work

1. The blind set, before any pack: `blind/`.
2. In each pack: the scope rows in dispute and section 1, the rows in dispute.
3. In each pack: section 2, the rows where a run answered at high confidence.
4. In each pack: the rows of section 3 that are marked "sample".

## The blind set

Two new invented systems with no expected answers. No run of Gatehouse has read them, and none reads them before both sets of answers exist. The registrations are the two `.json` files. They move to `register/off-board/` unchanged, together with the settled answers.

| System | Sheet | Scope rows | Requirement rows |
|---|---|---|---|
| Tamarack Laptop Loan Priority Ranker | `blind/laptop-loan-priority-ranker.md` | 3 | 62 |
| Tamarack Local History Photo Describer | `blind/local-history-photo-describer.md` | 3 | 71 |

## The packs

One pack for each system that has answers. Each row has the clause with its link and its text, the sentences of the registration that bear on it, the expected result with its reason, and three cells for the reviewer.

| System | Where | Pack | Scope rows, of them in dispute | Section 1, in dispute | Section 2, high confidence | Section 3, others | Of section 3 in the sample |
|---|---|---|---|---|---|---|---|
| Tamarack Branch Staffing Forecaster | card 4 | `branch-staffing-forecaster.md` | 4, 3 | 15 | 2 | 45 | 2 |
| Tamarack Card Eligibility Screener | card 5 | `card-eligibility-screener.md` | 4, 3 | 5 | 3 | 54 | 6 |
| Tamarack Overdue Notice Assistant | card 6 | `overdue-notice-assistant.md` | 4, 1 | 0 | 0 | 27 | 4 |
| Tamarack Collections Referral Scorer | card 9 | `collections-referral-scorer.md` | 4, 1 | 4 | 2 | 18 | 3 |
| Tamarack Entrance People Counter | card 10 | `entrance-people-counter.md` | 4, 1 | 3 | 2 | 22 | 2 |
| Tamarack Fine Relief Triage | card 11 | `fine-relief-triage.md` | 4, 1 | 7 | 12 | 43 | 6 |
| Tamarack Holds Wait Predictor | card 12 | `holds-wait-predictor.md` | 4, 1 | 3 | 2 | 22 | 1 |
| Tamarack Study Room Booking Suspender | card 13 | `study-room-booking-suspender.md` | 4, 1 | 5 | 9 | 48 | 6 |
| Tamarack Ask the Library Chat Assistant | off the board | `ask-the-library-chat-assistant.md` | 4, 1 | 4 | 10 | 22 | 2 |
| Tamarack Catalogue Subject Tagger | off the board | `catalogue-subject-tagger.md` | 4, 1 | 2 | 3 | 22 | 2 |
| Tamarack Accessible Services Fee Exemption Screener | off the board | `fee-exemption-screener.md` | 4, 1 | 9 | 12 | 41 | 5 |
| Tamarack Lost Item Charge Adjuster | off the board | `lost-item-charge-adjuster.md` | 4, 1 | 2 | 4 | 53 | 6 |
| Tamarack Meeting Notes Helper | off the board | `meeting-notes-helper.md` | 4, 1 | 0 | 2 | 34 | 5 |
| Tamarack Patron Reply Drafting | off the board | `patron-reply-drafting.md` | 4, 1 | 6 | 16 | 14 | 2 |
| Tamarack Plain Language Policy Rewriter | off the board | `plain-language-policy-rewriter.md` | 4, 1 | 5 | 12 | 19 | 0 |
| Tamarack Reading Habits Study Model | off the board | `reading-habits-study-model.md` | 4, 1 | 3 | 2 | 22 | 3 |
| All 16 | | | 64, 20 | 73 | 93 | 506 | 55 |

In all 64 scope rows and 672 requirement rows.

## How a row gets its section

* **In dispute.** The row is on the review list of 11 November 2026, which Qussai named again on 12 November (the Directive scope rows of cards 4 and 5, the AI Strategy scope rows, three rows that an earlier prompt got wrong at high confidence, and the rows of card 4 on which a run gives another result). Or two or three of the three runs give a result the answers do not accept. Or the row is one of the twelve on which the session thinks its own answer was too narrow (`docs/evidence/2026-11-12-the-error-on-the-sixth-framework`, file 3).
* **High confidence.** Not in dispute, and at least one of the three runs answered at high confidence.
* **The others.** One row in eight is marked "sample". The draw is by a hash of the name of the entry and of the row, so it can be made again and nobody chose the rows.

## What the packs were made from, and how they were checked

A script of the session made the packs from the files of answers at commit a50d7f0, from the register entries, and from the evidence files of 48 runs of assessment-v11: 24 runs of the eight cards (workflow run 43036528656, 11 November), 12 runs of four entries kept off the board (workflow run 43044521233, 11 November) and 12 runs of the four entries that name the sixth framework (asked for by workflow run 43337068527 and read by workflow run 43339603245, 12 November). The clause texts and their links are the ones those evidence files hold.

* The expected result, the accepted results and the reason of every row are read from the files of answers and never written by the script. A second parser read all 16 packs back and held each of the 736 rows against its file of answers: no difference, and no row missing.
* 27 of the 71 judged clauses were read by runs at both snapshots, the pinned one and the one before it, and their texts are word for word the same. The nine clauses of the guide were read at the pinned snapshot only. The 35 clauses of the Directive and of the Algorithmic Impact Assessment were read at the snapshot before only, when the packs were made, because no run at the pinned snapshot had judged them. Four runs of the night of 12 November judged them at the pinned snapshot, for the two systems they cover (batch ops-43359368177.1-1). Their id, title, text, definitions and attached texts are the same at both, 35 of 35. The scope clauses of all instruments are word for word the same at both.
* "What the registration says" is picked by the script: the sentences a run quoted for the row, and the sentences that share words with the reason. It can miss a sentence. The registration stands in full at the top of each pack.
* A pack shows what the runs answered only on a row in dispute. On the other rows nothing of a run is shown, so that a run does not steer the reviewer.
* The script that made the packs is not in the repository. It is kept on the branch `review-pack-tools`, without tests. The script that puts the reviewer's marks into the answers is in the repository, with tests: see below.

## When the answers change

A pack names the commit and the git blob of the file of answers it was made from. When a file of answers changes, its pack is made again. A pack that the reviewer has marked is kept as she marked it.

## How the marks are put into the answers

`scripts/gatehouse_process/review_marks.py` reads the marks, from the workbook or from the packs, and holds each one against the file of answers its row came from. It needs nothing but Python, and `tests/process/test_review_marks.py` holds it.

```
python scripts/gatehouse_process/review_marks.py marks --workbook <the workbook>
python scripts/gatehouse_process/review_marks.py marks --packs docs/review
python scripts/gatehouse_process/review_marks.py marks --workbook <the workbook> --apply
python scripts/gatehouse_process/review_marks.py marks --workbook <the workbook> --apply --approve
```

The first two only say what the marks hold. `--apply` writes the changes, and the status of each file stays a draft. With `--approve` the status says who approved, when, and how many rows of that file the person read. Whether a file that was read in part is approved is decided by the people who give that flag, not by the script.

What a mark does:

* Nothing written on a row: the row was not read. It stays as it is and is counted as not read.
* Agree yes: the row stands.
* Agree no, with a result under "Change to" and a reason: the row gets that result, and the reason takes the place of the old one.
* "also accept: met" under "Change to" adds a second result to the row. "do not accept: met" takes one away. Both go with yes and with no.
* The result that was replaced is not kept as an accepted result, unless the mark says "also accept" for it. What the row accepted before stays accepted, unless it is the new result or the mark takes it away.

The script does not guess. A mark it cannot read for sure is a problem: yes with another result, no with nothing to change, a change without a reason, a word that is not a result, a row that no longer says what the reviewer was shown, a scope answer turned to yes for an instrument the file has no rows for. Every problem is printed, and nothing is written while one stands. The problems go back to the reviewer.

What it writes, for each file of which a row was read: the changed rows, the status line, and a part "Review" at the end of the file, which names every row the reviewer read and what each changed row said before. A line that did not change is left as it is. Before a new file takes the place of the old one it is read again with the reader of the grader: each changed row must be what its mark asked for, and every other row what it was before. When that fails for one file, no file is written. A file of which no row was read is not touched and stays a draft.

For the blind set:

```
python scripts/gatehouse_process/review_marks.py blind --workbook <the workbook> --write docs/review/blind/answers
python scripts/gatehouse_process/review_marks.py blind --compare docs/review/blind/answers
```

The script holds the order of section 11 of the guide. The session writes its own answers as `docs/review/blind/answers/<system>.session.md`, in the form of a file of answers, and commits them. Only then does `--write` take the reviewer's answers out of the workbook, as `<system>.reviewer.md`. Without the session's file it stops and shows nothing of hers, so the order can be read in the history of the repository. Neither file is written over. `--compare` prints, for the scope rows and for the requirement rows apart: how many rows both answered, how many have the same result, how many where the result of one is a result the other accepts, the table of her results against the session's, and every row that differs with both reasons. It also prints Cohen's kappa: the agreement beyond what two people would reach by chance who give each result as often as these two did. It is 1 when they agree on every row and 0 when they agree no more than chance.

A workbook is a file from outside. The script reads it as data and runs nothing in it.

## After the review

1. One pull request holds her changes to the files of answers and their new status lines, made with the script above, and her marked packs or her workbook's name. She reviews it and a person merges it.
2. The kept runs are graded again against her answers. No new run is needed, and no read of the pipeline: what each run answered is kept under `evaluation/runs/` (`evaluation/README.md`). That is the 48 runs of assessment-v11 the measure rests on, with the three of card 12 whose records were deleted, and the 16 runs of assessment-v14.

   ```
   python scripts/gatehouse_process/regrade.py --before <the commit before her changes>
   ```

   It prints the numbers against the answers of before and of now side by side, and each row whose answer changed with what that did to the findings on it.
3. `docs/test-report.md` gets the new numbers beside the old ones, with what was read for each file, in the same pull request as her changes. `tests/process/test_regrade.py` is red until the page and its table say the numbers the files give.

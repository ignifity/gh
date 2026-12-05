# The first red daily check that was no rehearsal (18 November 2026)

Three checks of the prototype start by themselves once a day. One of them is the watch of the official pages: a dry run of the indexer that holds the pages of the Government of Canada against what is published in the knowledge base, and is red when they differ (`docs/spoke-design.md`, decision 44). Since 17 November a red daily check opens an issue of the repository, assigned to the person the organization names (`docs/data-control-design.md`, decision 20). Until this day that was shown in a rehearsal only (`docs/evidence/2026-11-17-the-alert-reaches-a-person`).

On 18 November the watch was red by itself. One page had one new line. This folder keeps what the watch printed, the issue the alert opened, and the dry run that followed the change of one role file.

| When (Ottawa) | What was done | By | Where the proof is |
|---|---|---|---|
| 04:30 | The timer of the Intake made its record of the day: the official pages give what is published, 381 chunks, the snapshot of the pin | The timer, in Azure | Record `run-6c7fb6aeeb8f9d4a`, read by workflow run 44381976409. Folder `2026-11-18-a-sign-in-at-the-doors`, file 7, has the same record in its last lines |
| 14:04 | The watch of the official pages started, 8 hours and 17 minutes after its time. It was red: the index page of AI ethics gave 23 chunks where 22 are published, and no role file names the new one. The indexer stopped on it | The schedule of the pipeline | Workflow run 44376491646. File 1 |
| 14:04:46 | Issue 352 was opened, three seconds before the run ended, and assigned to the person the repository names | The last step of the same run | File 1, its last line. File 3 |
| 14:05:07 | Two messages of GitHub about issue 352 reached his inbox, 21 seconds after it was opened: the issue that was created, and its assignment to him. Both were still unread at 16:26 | GitHub | Read by the main session in his Gmail, through the connector, at 16:26 (folder `2026-11-18-the-log-of-the-alert-hides-the-person`) |
| 14:25 and 14:35 | The two other daily checks came by the schedule, each green: the live resources, 127 lines as the rules say, and the register, in which every approved system stands as it was approved. Each said that no issue of it is open | The schedule of the pipeline | Workflow runs 44380441998 and 44381976409 |
| 14:47 | The role file of AI ethics gives the new chunk the role drop, as the four lines of the same kind beside it. The merge deployed, and asked for a dry run | Pull request 357 | `standards/roles/ai-ethics.json`. Workflow run 44383932640, the deploy |
| 15:00 | The dry run, on the code just deployed: nothing to add, change or retire, and the snapshot of the live pin | Pull request 357 | Workflow run 44383932528. File 2 |

## What was expected, and what came

The watch was asked for by nobody, so nothing was written before it. The dry run had its expectation in the log before the merge (`docs/decisions.md`, the entry of pull request 357).

| Expected | What came |
|---|---|
| Nothing to add, change or retire in any document | Each of the six documents: written 0, new 0, retire 0, changed 0. A publish would add 0 chunks |
| The Digital Standards retired, with nothing of them published | As written |
| The snapshot of the live pin, `snap-0dc5fea249299ab9` | That snapshot, 381 chunks. The watch had predicted another one, `snap-5af64e69074eb751`, with 382 |

One line of the dry run was not foreseen and changes nothing: the page of AI ethics is the one document that is not skipped. The page differs from the copy that was fetched last, so the indexer cut it again: 22 chunks, 15 of them with the role drop where 14 had it, and nothing to write.

## What it shows

* **A check that started by itself found a change at its source.** Nobody asked, and no pull request was in it. The line that was new is a short link to a guide, under the page of AI ethics and responsibilities. The watch named the document, the chunk and why it stopped.
* **A change that nobody decided on is not taken in silence.** The indexer does not guess a role for a text it has not seen. It stopped, published nothing, and said which chunk has no role.
* **A red check that was no rehearsal opened an issue for a named person**, in the minute of the run, and its email reached his inbox 21 seconds later. The issue names the check, the day, what a red run of it means and the run, and it holds no line of a log.
* **The answer to the change is a pull request.** A person, or a session, reads the new line, gives it a role in a file, and a dry run shows what a publish would do before anything is published. Here it would do nothing: a dropped chunk is not indexed, so the published set, the snapshot and every approval stand as they were.

## What it does not show

* **That the issue closes.** The alert answers only a run of the schedule. The first one that is green closes issue 352 and says so on it. That run is due on 19 November. The dry run of 15:00 was asked for by pull request, so it did not close the issue, as designed.
* **That the person read the message.** GitHub sends an email to the person an issue is assigned to. The two emails of issue 352 reached his inbox at 14:05:07, 21 seconds after the issue was opened: the main session read them in his Gmail, through the connector, at 16:26 on the same day. This page said first that it was not known. Both emails were still unread at 16:26.
* **A requirement that changed.** The new line is a link and is not judged. So no system was named for reassessment, nothing was published, and the chain from a changed requirement to a card that is sent back was not run by a check that started by itself. It was run by pull request, on the days the test report names under outcome 1.
* **When the line came.** The record the timer made at 09:30 UTC says that the pages give what is published. So the line came on the page between that hour and 19:04 UTC, or the timer did not see it. Both run the same code, so the first is likely. To check: the record of the timer of 19 November, which runs with the new role file.
* **A person told at the hour of the change.** The watch waits for a schedule of GitHub, which started it more than eight hours late on this day. The timer starts within a minute of its hour and tells nobody.
* **Whether the guide should be indexed.** The guide the line links is not one of the pages the manifest indexes. Whether it should be is the owner's to decide.

## Checked on 19 November

Two points above were left to the schedule of 19 November: that the issue closes, and when the line came. Both were read at 15:00 Ottawa. File 4 keeps what the three checks of that day printed.

| When (Ottawa) | What happened | Where the proof is |
|---|---|---|
| 04:30:54 | The timer of the Intake made its record of the day, 0 minutes after its hour, with the role file of pull request 357: the official pages give what is published, 381 chunks, the snapshot of the pin, and every approved system stands as it was approved | Record `run-07f2cd7dbed986ed`, read by workflow run 44600331003. File 4, part 3 |
| 14:09 | The watch of the official pages, started by the schedule 8 hours and 23 minutes after its time. Green: 381 chunks, the snapshot of the pin, no requirement changed at its source. Its door asked for a sign in, and answered | Workflow run 44595453455. File 4, part 1 |
| 14:10 | Its last step closed issue 352 and wrote on it that the check is green again, closed by the pipeline | Issue 352. File 4, part 1, its last line |
| 14:31 | The data check: 127 lines as the rules say, 0 that differ, 0 not read, and no issue of it open | Workflow run 44599157486. File 4, part 2 |
| 14:37 | The check of the register: 14 systems, every approved one as it was approved, nothing to send back. The door wrote that the pipeline signed in, by the twelve signs the rules give it | Workflow run 44600331003. File 4, part 3 |

What it shows:

* **The issue closes by itself.** The first green run of the schedule closed issue 352 a minute after it started and said so on the issue. No person and no pull request closed it.
* **When the line came, most likely.** On 18 November at 04:30 the timer was green under the old role file, and a page with the new line stops the indexer, as the watch showed at 14:04. The timer and the watch run the same code. So the line most likely came on the page on 18 November between 04:30 and 14:04 Ottawa.
* **The two checks that call a door signed in.** Each said that its door asks for a sign in. The record of the register names the identity of the pipeline. The watch writes no record, so its log says that the door answered, not who signed in.

What it does not show:

* **That the timer stops on a new line itself.** Nothing new came on 19 November, so the most likely hour above rests on the timer and the watch running the same code.
* **A person told at the hour of a change.** The schedule of GitHub started the three checks between 7 hours and 51 minutes and 8 hours and 23 minutes after their times.

## Not kept

The log of the run of 14:04 shows the name of an account, in the lines where GitHub lists what the last step was given. On that day the workflows took the name from a variable of the repository. Since pull request 356 they take it from a secret, which GitHub hides in a log. File 1 leaves those lines out. The log itself keeps them for as long as GitHub keeps it.

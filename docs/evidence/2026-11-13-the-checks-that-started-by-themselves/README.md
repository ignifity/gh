# The daily checks that started by themselves, and how late (13 to 15 November 2026)

Essential outcome 1 asks that a change of the requirements is seen without a person asking. Outcome 3 asks that access is monitored. Gatehouse has three checks that the pipeline starts once a day by a schedule, with no pull request. This folder keeps what two of them printed on 13 November, and what all three printed on 14 and on 15 November, so that the lines outlive the logs of their workflow runs.

| Check | Its time (UTC) | When it started on 13 November | What it found | Where the proof is |
|---|---|---|---|---|
| The live resources against the data rules | 11:17 | 18:34, 7 hours and 17 minutes late. Its second run by the schedule: the first came on 12 November at 18:58, also late | 99 lines as the rules say, 0 differ, 0 not read | Workflow run 43484004320, file 2 |
| The register against the standards the hub assesses against | 11:47 | 18:45, 6 hours and 58 minutes late. Its first run by the schedule | 11 systems: 1 current, 1 not affected, 9 not approved. "DAILY: every approved system stands as it was approved. No reassessment is required." | Workflow run 43485731740, file 1 |
| The official pages against what is published | 10:47 | Not due on 13 November. Its schedule was merged at 13:29 UTC, after its time of the day. Its first run is due on 14 November | | Pull request 266 |

On 14 November all three came, each green, and the watch of the official pages for the first time.

| Check | Its time (UTC) | When it started on 14 November | What it found | Where the proof is |
|---|---|---|---|---|
| The official pages against what is published | 10:47 | 16:43, 5 hours and 56 minutes late. Its first run by the schedule | Six documents were held against their pages. No chunk was new, changed or to retire. "DAILY: the official pages give what is published: 381 chunks, snapshot snap-0dc5fea249299ab9. No requirement changed at its source." | Workflow run 43617182496, file 3 |
| The live resources against the data rules | 11:17 | 17:12, 5 hours and 55 minutes late. Its third run by the schedule | 110 lines as the rules say, 0 differ, 0 not read. The check has 11 lines more than on 13 November: which identity each app signs in as, and what starts each Function of the door | Workflow run 43619880376, file 4 |
| The register against the standards the hub assesses against | 11:47 | 17:17, 5 hours and 30 minutes late. Its second run by the schedule | 11 systems: 1 current, 1 not affected, 9 not approved. It also read the record that the timer of the Intake had made that morning at 09:30:49 UTC, and the record is what the published interface says a run record is. "DAILY: every approved system stands as it was approved. No reassessment is required." | Workflow run 43620319828, record `run-9cda48c8b9bf67d6`, file 5 |

On 15 November all three came again, each green. What was expected of them was written in the log at 11:53 Ottawa, before the first had started (`docs/decisions.md`, the entry on what the prototype showed on 15 November), and each point came as written.

| Check | Its time (UTC) | When it started on 15 November | What it found | Where the proof is |
|---|---|---|---|---|
| The official pages against what is published | 10:47 | 17:24, 6 hours and 37 minutes late. Its second run by the schedule | Six documents were held against their pages. No chunk was new, changed or to retire. "DAILY: the official pages give what is published: 381 chunks, snapshot snap-0dc5fea249299ab9. No requirement changed at its source." | Workflow run 43740922629, file 6 |
| The live resources against the data rules | 11:17 | 17:48, 6 hours and 31 minutes late. Its fourth run by the schedule | 126 lines as the rules say, 0 differ, 0 not read. The check has 16 lines more than on 14 November: what the owner made that afternoon, the identity of the door with its roles and the judge account in Canada East, and since the morning of 15 November what the door asks of a caller beside a key. It says: no sign in | Workflow run 43743213124, file 7 |
| The register against the standards the hub assesses against | 11:47 | 17:58, 6 hours and 11 minutes late. Its third run by the schedule | 11 systems: 2 current, 1 not affected, 8 not approved. It read the record that the timer of the Intake had made that morning at 09:30:51 UTC, the first one the timer made under the identity of the door itself, and the record is what the published interface says a run record is. "DAILY: every approved system stands as it was approved. No reassessment is required." | Workflow run 43744107102, record `run-1a9fb07208927d1f`, file 8 |

Each of the three runs was the first of its workflow with a last step that tells a person when a daily check is red (`docs/data-control-design.md`, decision 20). The owner has not turned that on, so GitHub lists the step in each run as skipped, and each run ended as it would have without it.

## What this shows

A check starts with no person asking. The check of the register asked the hub for a preview against the pinned snapshot, the hub held each of the eleven cards against it, and the last line says in one sentence whether a reassessment is required. The check of the live resources read 99 settings back from Azure and held each against the rules of the organization. On 14 November the three checks came on one day. The watch asked the door for a dry run of the indexer, which reads the official pages and writes nothing. And the check of the register read the record of the timer: the clock of the pipeline, late as it is, says each day whether the clock in Azure did its work in the morning, and it is red when that record is missing. On 15 November the check of the live resources read, with nobody asking, what the door asks of a caller beside a key, a part of the check that was one morning old.

## What it does not show

A check of the pipeline that starts on time. The schedule of the pipeline started both about seven hours after their time on 13 November, the three between five and a half and six hours after their time on 14 November, and the three between six hours and six hours and forty minutes after their time on 15 November. GitHub says that a scheduled run can be delayed when many workflows run, and that some may be dropped (GitHub Docs, Events that trigger workflows, read 13 November 2026). A late start is what was seen on each of the four days from 12 to 15 November. A check that is seven hours late is still a check of every day. A check that must run at a given hour needs another clock.

That is why a timer inside Azure was decided on 13 November for the watch of the pages and the check of the register (`docs/decisions.md`, the entry on Qussai's answers of the afternoon). It was built and deployed that evening, for the check of the register with the watch of the pages in it. At its first time, on 14 November, it started the check 49 seconds after 09:30 UTC (`docs/evidence/2026-11-13-a-timer-in-azure-starts-the-daily-check`).

No check found a change, so what a red run looks like on a schedule was not seen here, and neither was the alert that such a run would give: it is built and off. A red data check and a check of the register that names a system were each seen by pull request (`docs/test-report.md`, outcomes 1 and 3A).

## A correction

The entry of the decision log on Qussai's answers of the afternoon says that the watch of the official pages "had not started by 19:50 UTC, nine hours after its time". That reads as if it had failed to start. It was not due: the pull request that set its schedule was merged at 13:29 UTC on 13 November, and its time is 10:47 UTC. A later entry of the log says so.

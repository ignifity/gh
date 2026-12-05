# A timer in Azure starts the daily check (13 and 14 November 2026)

Essential outcome 1 asks that a change of the requirements is seen without a person asking. The checks that start by themselves were started by a schedule of GitHub, and on 12 and 13 November they started about seven hours after their time (`docs/evidence/2026-11-13-the-checks-that-started-by-themselves`). This folder keeps the lines of the evening on which a timer inside Azure was built and deployed, and the lines of its first run, the morning after. The design is `docs/spoke-design.md`, decision 47.

Nothing in Azure was changed by hand. The timer is code of the Intake, and the pipeline deployed it.

| When (Ottawa) | What was done | By | Where the proof is |
|---|---|---|---|
| 13 November, 19:19 | Pull request 298 was merged. Its checks were the first build of the timer, of the moved wiring of the indexer and of the app with the package of the timer | Pull request 298 | Commit b654559 |
| 19:19 to 19:25 | The hub and the Intake were deployed. The log of the deploy says "Waiting for sync triggers...", then "Checking the health of the function app", then "Deployment was successful." | The pipeline | Workflow run 43533372529 |
| 19:25 | A dry run of the indexer through its door, which waited for that deploy | Pull request 298 | Workflow run 43533372653, file 1 |
| 19:25 | A preview of the register, which waited for that deploy, and the first look for a record of the timer | Pull request 298 | Workflow run 43533372467, file 2 |
| 14 November, 04:30 (09:30 UTC) | The timer started at its first time, by itself. Its record was made 49 seconds after the half hour. No person was awake and nothing was asked for | The Functions host | The record `run-bd3f1bec244112f3` |
| 05:06 to 05:07 | The record was read through the pipeline, after a preview that the same pull request asked for. The request was written the evening before | Pull request 300 | Workflow run 43583663449, file 3 |

## What was expected, and what came

Each expectation was logged before its run (`docs/decisions.md`, the entry of pull request 298, and for the first run of the timer the entry of 14 November that asks for the read).

| Expected | What came |
|---|---|
| The dry run answers as before the change: 381 chunks, each of the six documents skipped with nothing written, the Digital Standards retired with nothing of them published, no text to add, the snapshot of the live pin | It did, on each point. The snapshot is `snap-0dc5fea249299ab9` |
| The preview finds 11 systems: 1 current, 1 not affected, 9 not approved, and none to send back | It did. The record is `run-12de8e156baa2067`. It ended as Checked 11 seconds after it was asked for, and it names the commit of the hub that made it, b654559 |
| The script says that there is no record of the timer for 13 November, and the run stays green | It did. It looked for `run-c4eca82cc5e72f11`, the record of `timer/2026-11-13` against the pinned snapshot, and said that it is not there. The timer did not exist at 09:30 UTC of that day |
| The first run of the timer, on 14 November at 09:30 UTC, makes the record `run-bd3f1bec244112f3` within five minutes, with a watch that says the pages give what is published | It did. The record was made at 09:30:49 UTC, asked for by the timer of the Intake, and it ended as Checked. Its watch says that the official pages give what is published: 381 chunks, the snapshot of the pin, and no document is named |
| The register in that record is as the preview of the evening: 11 systems, 1 current, 1 not affected, 9 not approved, none to send back | It is, on each number. No card was changed in the night |
| The record of the preview and the record of the timer are each what `interfaces/openapi.json` says a run record is. It is the first time that a live record of a check, and a watch, is held against that file | They are, both |

## What it shows, and what it does not

It shows that the check of the register starts by itself, inside Azure, at a time that is known: the timer was deployed on the evening of 13 November, and at its first time the next morning it held the official pages against what is published, asked the hub for a check of the register, and the hub wrote the record. Nobody asked, and no schedule of GitHub was in it. It shows that a reader can work out the id of the record of a day and read it through a door: the script did so for 13 November, when there was none, and for 14 November, when there was one. It shows that the app of the Intake starts with the timer in it and still answers its doors, and that a live record, with the watch in it, has the shape the published interface says.

It does not show a red run: no page differs and no system must be assessed again. What the timer says when a page differs, and that the daily run is then red, is held by tests (`tests/Gatehouse.Standards.Tests/PagesWatcherTests.cs` and `tests/process/test_ops_reassessment.py`). It was not seen live. It does not show that a person is told. The timer tells nobody: the daily run of the pipeline reads its record and is red when the record is missing or names a difference, and that run came hours after its time on the two days it has run. It is one morning. That the timer starts every day is what the daily run reads from now on. And it does not show that the record of the preview holds no watch, because the script prints no watch of its own check. Tests hold that (`tests/Gatehouse.Hub.Tests/ReassessmentDeskTests.cs`).

# The door signs in as itself (14 November 2026)

The Intake is the one part of the prototype that takes calls from the internet. Until this day it signed in as the identity of the hub, so a fault in the door would have held every role of the hub: it could have written a run record, added to the timeline and taken work from the queues. On 13 November the check learned to read which identity each app signs in as (`docs/evidence/2026-11-13-which-identity-each-app-signs-in-as`). This folder keeps the day the door got an identity of its own. The design is `docs/data-control-design.md`, decision 17. The steps are `infra/deploy.md`, step 18.

The order was: give first, move second, read back third, name in the rules fourth.

| When (Ottawa) | What was done | By | Where the proof is |
|---|---|---|---|
| 14:28 | The identity `gatehouseintakeid` was made, with six roles of Azure, three data roles of Cosmos, one role on the evidence and a role in the database of the standards. Nothing used it | Qussai, in Cloud Shell | His paste in the session: the names of seven roles, three places of Cosmos, four rows of grants. File 3 reads the roles back from Azure |
| 14:52 | The what-if of the move, alone, with every id taken out of what it prints | Qussai | File 1 |
| 14:57 | The app was moved: one deploy of its template with the name of the identity. Then three reads | Qussai | File 2 |
| 15:05 | The check of the live resources, before the rules were changed | Pull request 311 | Workflow run 43635564420, file 3 |
| 15:05 | A run was read through the door of one run | Pull request 311 | Workflow run 43635564349, file 4 |
| 15:05 | A dry run of the indexer | Pull request 311 | Workflow run 43635564453, file 5 |
| 15:05 to 15:07 | One evaluation run, asked for through the door and read back through it | Pull request 311 | Workflow run 43635564363, file 6 |
| 15:31 | The rules named the identity and each of its roles, and the check ran again | Pull request 312 | Workflow run 43637946796, file 7 |

His first try at 14:15 failed at every line and changed nothing: his Cloud Shell keeps no files, so it had no copy of the repository. The session compiled the templates from main at d197710 and he uploaded them. Step 18 now says so.

## What was expected, and what came

Each expectation was logged before its run (`docs/decisions.md`, the entries of pull requests 311 and 312).

| Expected | What came |
|---|---|
| The what-if shows the app with another identity and four settings with another value, and no setting that goes away | It showed the identity of the app, of the storage of its code and of its Key Vault reference. It showed no setting at all: a read of an app gives no setting back, so a what-if has nothing to compare. That part of the expectation was wrong. The 15 names of the live settings, printed beside it, are the 15 of the template |
| After the move: the same 15 names, the one identity, and the reference of the secret resolved, in one row | The same 15 names, `gatehouseintakeid` alone, and the reference resolved, in two rows: the setting, and the same setting under the prefix with which App Service gives it to the app |
| The check is red on 13 lines: the network of the judge account, seven roles, three data roles of Cosmos, and two lines on who the Intake signs in as | 113 lines as the rules say, 13 differ, 0 not read. The 13 are those 13 |
| The door refuses a call without a key and gives the run that was asked for | It did both |
| The dry run answers as before: 381 chunks, each of the six documents skipped, nothing to add, the snapshot of the live pin | It did, on each point. It was the first sign in to the database as the new role |
| The evaluation run ends as Evaluated and is graded | It did: 36 rows graded, 2 wrong, none at high confidence |
| After the rules: 125 lines as the rules say, none that differ, none not read | 125 lines as the rules say, 0 differ, 0 not read |

The what-if also reported things that are no change: the role assignment on the storage account with another principal, the address of the storage of the code, two defaults on the container of the code and two on the app. Microsoft Learn says why: a what-if cannot work out a `reference`, and it reports defaults as deleted (ARM template deployment what-if operation, read 14 November 2026). The role assignment is the one the first step had made: both templates form its name the same way.

Two of the 13 lines are of the judge account in Canada East, which the owner made in the same sitting: its network and the role of the hub on it. They are in file 3 with the eleven of the door. The folder `2026-11-14-the-judge-that-processes-in-canada` has that story.

## What it shows, and what it does not

It shows a door that holds what its code uses and nothing else, read from Azure and not from a template: it reads its settings, publishes an event, is handed its one secret, keeps the keys of its doors and the pages of the indexer, sends its log, notes a delivery, reads a run record and an evidence file, and reads and writes the standards. It cannot write a run record, add to the timeline, take work from a queue, pull an image or call Content Safety or the judge in Canada. Tests hold the rules against the files that made the roles.

It shows that something made by hand is seen: the check was red on what the owner had made, and on nothing else, until the rules named it.

It does not show a delivery of the service hook under the new identity. Only Azure DevOps holds the value of the header, so the pipeline cannot call that door. Since 13 November the door stops when it is handed a Key Vault reference in place of its secret, so a door that answers has its secret. What is left to see is the id of a delivery written as the new identity: the next card that a person moves shows it.

It does not show the timer under the new identity. Its next time is 15 November at 09:30 UTC, and the scheduled check of the register is red without its record.

The identity of the hub still holds what only the door used: four roles of Azure, on the topic, the vault, Application Insights and the storage of the Functions host, and the right to write on the container of deliveries. The rules name each as left. They are the owner's to take away, after the door has run some days as itself. Until then the way back is one line.

The role of the door on the evidence account is in another resource group, which the check does not read. The evaluation run read an evidence file through the door, which that role allows.

No value of a setting was read back, on purpose. That the four settings that follow the identity hold the new one is known from this: the old identity is off the app, so a setting that still named it would get no token, and the doors answer.

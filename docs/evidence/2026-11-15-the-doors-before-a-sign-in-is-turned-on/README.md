# The doors before a sign in is turned on (15 November 2026)

A door of the Intake opens with a key. On 14 and 15 November a sign in with Microsoft Entra ID beside the key was built in steps, each merged off (`docs/data-control-design.md`, decision 19). On 15 November two of those steps reached the live prototype: the daily check reads what the door asks of a caller, and the code of the door has one rule in front of every Function that reads who signed in. Nobody turned a sign in on. This folder keeps what the prototype showed that day: the check says what the door asks, the doors answer as they did, and the timer ran as the door itself for the first time.

Turning the sign in on is the owner's, in Cloud Shell (`infra/deploy.md`, step 19). It is not done.

| When (Ottawa) | What was done | By | Where the proof is |
|---|---|---|---|
| 04:30 | The timer of the Intake started the daily check, under the identity the owner gave the door on 14 November | The timer, in Azure | Record `run-1cac18b5e51e51f7`, read at 10:17. File 3 |
| 09:11 | The check of the live resources, after the rules said what the door asks of a caller | Pull request 323 | Workflow run 43722963917, file 1 |
| 10:10 to 10:16 | The hub and the Intake were deployed with the rule in front of the doors | Pull request 324 | Workflow run 43728433218 |
| 10:17 | The latest assessment of card 13 and one run by its revision were read through the two read doors | Pull request 324 | Workflow run 43728433192, file 2 |
| 10:17 | A preview of the register, through a door that publishes an event | Pull request 324 | Workflow run 43728433169, file 3 |
| 12:24, 12:48 and 12:58 | The three checks of the schedule, with nobody asking: the watch of the official pages, the check of the live resources and the check of the register | The schedule of the pipeline | Workflow runs 43740922629, 43743213124 and 43744107102. Folder `2026-11-13-the-checks-that-started-by-themselves`, files 6 to 8 |

## What was expected, and what came

Each expectation was logged before its run (`docs/decisions.md`, the entries of pull requests 323 and 324, and for the checks of the schedule the entry on what the prototype showed on 15 November).

| Expected | What came |
|---|---|
| The check is green, with 126 lines as the rules say, and one new line says that `gatehousefn` asks for no sign in | Green, 126 lines as the rules say, 0 differ, 0 not read. The line says: no sign in, the built-in authentication of the app is off |
| The deploy is green | Green, in six minutes |
| One line of the read says that the door asks for no sign in, both read doors refuse a call without a key with 401, and the run of card 13 that was started at revision 14 is read as on 14 November | Each came: the line, 401 at both doors, and the run as it was: Approved, the judge read 2 files, and the record is what the published interface says |
| The preview goes through a door that publishes an event, and the hub takes the event: Checked, eleven systems, current 2, not affected 1, not approved 8, and nobody is named as signed in | Each came. The hub that took the event was the one of that deploy |
| The record of the timer of 15 November is there, made within five minutes after 09:30 UTC, Checked, with pages that give what is published, 381 chunks and the snapshot of the pin | Made at 09:30:51 UTC. Checked. The pages give what is published, 381 chunks, the snapshot of the pin, and every approved system stands as it was approved |
| The three checks of the schedule are green. The check of the live resources has 126 lines as the rules say and says that the door asks for no sign in. The check of the register finds the record of the timer as it should be. The step that tells a person when a daily check is red is skipped in each | Each came. The three started between six hours and six hours and forty minutes after their times |

One thing the session did not foresee: the first line of the check of 09:11 gives the reason of the request of 14 November. The pull request changed the rules, which starts the check, and not the request, which holds the reason. Since that day a pull request that changes the rules changes the request too.

## What it shows, and what it does not

It shows that what a Function app asks of a caller beside a key is read from Azure, from the settings of its built-in authentication without their secrets, and held against one sentence of the rules. Today the sentence is: no sign in. An app whose sign in is turned on, a caller that is added to its list, a path that is left outside and a setting that no rule can name each turn the check red until the rules follow. Tests hold that, for each state the template of the door can write.

It shows that the rule in front of the doors changed nothing while the platform does not say that its authentication is on: the doors refuse and answer as before, and the events of a door are what they were.

It shows that the daily check reads it with nobody asking: the check of the schedule said the same sentence at 12:48, the day the part was built.

It shows the timer under the identity of the door. On 14 November the owner moved the Intake to an identity of its own, and the folder of that day said that the timer had not run under it. It has now: that identity can fetch the official pages, read the database of the standards and publish an event.

It does not show a sign in. No call carried a token, no door refused a caller for who it is, and no record names who signed in. The two things a sign in must show are not shown by letting a caller in: that the door holds a caller against its list, and that a list with nobody on it lets nobody in. Step 19 turns the sign in on with nobody on the list first, and a read then expects the door to refuse the pipeline.

It does not show what only the live app can show, which decision 19 lists: that Azure Resource Manager still lists the keys of the doors when the platform refuses a call without a token, that the path of the service hook stays outside, that the plan of the Intake tells the code that its authentication is on, and that a deploy still goes through.

It does not show a delivery of the service hook under the identity of the door. Only Azure DevOps holds the value of its header. The card of step 19 shows it.

# What starts each Function of the door, read from Azure (13 November 2026)

Essential outcome 3 asks that access is restricted, monitored and controlled. The rules of the organization said who may do what inside Azure, and which identity each app signs in as. They did not say through which doors the code of the Intake is reached, and nothing held the live app against the doors the code declares. This folder keeps the lines of the evening on which the daily check learned to read that. The design is `docs/data-control-design.md`, decision 18.

Nothing in Azure was changed. The check reads, asks for no key and calls no door.

| When (Ottawa) | What was done | By | Where the proof is |
|---|---|---|---|
| 19:19 to 19:25 | The Intake was deployed with its first Function that no call starts: the daily timer | Pull request 298 | Workflow run 43533372529. Folder `2026-11-13-a-timer-in-azure-starts-the-daily-check` |
| 20:04 | The rules got a list of the nine Functions of the Intake, each with what starts it and a reason, and the check got the part that reads them from Azure | Pull request 301 | Commit 8a1fbbd |
| 20:04 to 20:06 | The first data check with that part | Pull request 301 | Workflow run 43538353513, file 1 |

## What was expected, and what came

The expectation was logged before the run (`docs/decisions.md`, the entry of pull request 301).

| Expected | What came |
|---|---|
| Every line as the rules say: 110, the 101 of the check of 17:45 and nine more | 110 lines as the rules say, 0 differ, 0 not read |
| Seven doors that a call starts and for which Azure asks for a key | Seven: the door of the indexer, the door for the results of a system, the two read doors, and the doors that ask for a deletion, an evaluation run and a check of the register. Each with its verb and its route as the code writes them |
| The service hook: a call for which Azure asks for no key | It did, with the reason of the rules: the door itself holds every call to the secret value of one header before it reads anything |
| The daily timer: started by a clock, `0 30 9 * * *` | It did. So Azure took the timer up with its schedule, forty minutes after the deploy and more than eight hours before its first time |

Three things were not known before the run. Whether Azure lists the Functions of an app of the Flex Consumption plan with their bindings: it does. In which case it writes a level and a verb: the check reads both whatever their case, and no line differed. Whether it gives a route as the code writes it, with the kind of a part as in `{workItemId:long}`: it does.

## What it shows, and what it does not

It shows that the code, the rules and the live app say the same about the doors: a test holds the rules against the source of the Intake, and the check holds the live app against the rules. A Function that a deploy adds, a door whose level is set to no key, and a timer that is turned off each turn the check of the next day red. Tests hold each of those, and none was made on the live prototype.

It does not show a door refusing a call: the check calls none. That a door refuses a call without a key is shown by each read of the pipeline, which knocks once with no key (`docs/test-report.md`, outcome 3, the first row). It does not show who holds a key of a door: the check reads none. It does not show the timer starting: that is the first run of 14 November at 09:30 UTC.

# The data rules, held against the live prototype ten times in one day (12 November 2026)

Essential outcomes 3 and 3A ask that access is restricted, monitored and controlled, and that an organization controls where its information is, how long it is kept and when it is deleted. The rules of the organization are one file, `rules/data-rules.json`, and the data check reads the live resources back against it. This folder is the proof of one day: ten checks, one of them started by the schedule with nobody asking. Five were red: four on a difference between the rules and what Azure held, one on a question the check asked wrongly. Each was closed the same day. What was expected is in `docs/decisions.md`, written before each check, and so are the results.

| When (Ottawa) | What was done | By | Where the proof is |
|---|---|---|---|
| 08:10 | The check reads whether something else than an identity with a role opens a resource. Red on one line: a key still opened the AI account | Pull request 185 | Workflow run 43224666474, file 2 |
| 08:19 | The key of the AI account was closed | Qussai, in Cloud Shell | The log |
| 08:25 | Green: 70 lines as the rules say | Pull request 188 | Workflow run 43227092750, file 2 |
| 10:25 | The check reads every table of the log workspace. Red on two lines: twelve tables of Application Insights kept a line 90 days where the rule said 30, and a workspace of 30 days may keep a line one day more | Pull request 201 | Workflow run 43247591507, file 2 |
| 10:33 | The rule of the logs went from 30 to 31 days. Red on three lines: the default of the workspace, the 687 tables that follow it, and the twelve tables at 90 days | Pull request 202 | Workflow run 43249163592, file 2 |
| about 11:11 | The days were set with the two commands that a script prints from the rule | Qussai, in Cloud Shell | The log |
| 11:29 | Green: 73 lines, 699 tables at 31 days | Pull request 206 | Workflow run 43259299320, file 2 |
| 13:58 | The check started by itself, for the first time: the schedule of the pipeline, on main as it was at that minute. Green: 73 lines as the rules say | The schedule | Workflow run 43285348839, file 2 |
| 13:59 | The oldest TLS a caller may use is a rule, 1.2, and the check reads it from each resource that says it. Six resources at 1.2. Red on the Function app, and the fault was in the question the check asked | Pull request 215 | Workflow run 43285459867, file 2 |
| about 14:08 | Two counts showed that the log of the Intake arrives: 9 requests and 205 log lines in the last day, where no line had come in 14 days | Qussai, in Cloud Shell | File 3 |
| 14:22 | The check asks Azure Resource Manager itself: the Function app takes 1.2, also on its deployment site, and answers over https only. Red on one line: a role that was given at about 14:10, which the rules did not name | Pull request 216 | Workflow run 43289575912, file 2 |
| 14:34 | The rules name the role. Green: 84 lines as the rules say, 0 differ, 0 not read | Pull request 218 | Workflow run 43291544851, files 1 and 2 |
| 23:33 | The check reads from where each resource takes calls, and the rules name what is accepted for each of the fourteen that take calls from outside. Green: 99 lines as the rules say, 0 differ, 0 not read. The hub takes no call. The PostgreSQL server takes connections from any address of Azure | Pull request 252 | Workflow run 43366302989, file 4 |

What the files show:

* File 1: the last check of the day, whole. The regions of the 20 resources. Where a prompt may be processed. How long each store keeps what it holds. Whether a key opens a resource. The oldest TLS. Who holds which role on what, each with the reason the rules give. What each role the Cosmos account defines itself allows. A person is said as a kind and twelve signs that stand for the account.
* File 2: the first line of each of the first nine checks, each line that differed, and the last line. The tenth was green, and file 4 holds it whole.
* File 3: the two counts, as the owner pasted them.
* File 4: the tenth check, whole, with the part NETWORK: one line for each of the fifteen resources that could take a call, with what was read from Azure and the reason the rules give.

How to read the first line of a check. It gives the reason of the request file as it stood. Three checks of the morning were started by a change of the rules alone, so they print the reason of the request before. The log says what each was for.

What the files do not show, and what is not claimed:

* The evidence account is not read by the pipeline. It is in a resource group of its own, where the pipeline has no role, and the check prints the command with which the operator reads it. The owner read it once, on 12 November.
* For nine resources the check reads no setting for the oldest TLS: Azure has none on a resource of that kind, or the check does not know it. What the service takes there is to check on Microsoft Learn, kind by kind.
* From where a resource takes calls is read since the tenth check. No resource has a private network: fourteen take calls from outside and are protected by sign in. The check says that a resource takes no call only where Microsoft Learn was read for its kind, which is the hub alone today. For six kinds it prints the flag as Azure gives it, and for four it reads no setting: all ten are taken as open. A private endpoint, the restrictions by address of the Function app and the network rules of the namespace are not read.
* The check reads settings. It tries no key, opens no connection with an old TLS and makes no call to a resource.
* Nine of these checks were started by a merge. One was started by the schedule, which is set to 11:17 UTC, 06:17 in Ottawa: it came at 13:58 Ottawa, more than seven hours after its hour. Why it came then is not known. Whether it comes near its hour is to look at on 13 November.
* What the lines of the log of the Intake say, no person has read yet. The counts show that they arrive.

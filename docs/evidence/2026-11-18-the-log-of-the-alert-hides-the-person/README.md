# The log of the alert hides the person (18 November 2026)

Since 17 November a red daily check opens an issue of the repository, assigned to the person the organization names (`docs/data-control-design.md`, decision 20). The first rehearsal showed that the alert reaches him. It also showed what was not foreseen: the name of his account was in a variable of the repository, and the log of each run that could open an alert showed it, because GitHub does not hide the value of a variable in a log (`docs/evidence/2026-11-17-the-alert-reaches-a-person`). Since pull request 356 the workflows take the name from a secret, whose value GitHub hides. This folder keeps the day the owner made the secret, the rehearsal that showed a log without the name, the emails that reached him, and the change that took the variable out of the code.

| When (Ottawa) | What was done | By | Where the proof is |
|---|---|---|---|
| 18 Nov, 14:05 | Two messages of GitHub about issue 352, the first red daily check that was no rehearsal, reached his inbox: the issue that was created, and its assignment to him. Both were still unread at 16:26 | GitHub | Read by the main session in his Gmail, through the connector, at 16:26. Folder `2026-11-18-the-first-red-daily-check` |
| 18 Nov, 15:05 | The four workflows that can open an alert give the script the name from the secret `TELL_A_PERSON_WHO`, and from the variable of that name only while the secret is empty | Pull request 356 | Merge 11bb05e |
| 18 Nov, 15:57 | He said that he saved the secret with the name of his account alone, and deleted the variable | Qussai, in the settings of the repository | His word in the session. A session can read neither |
| 18 Nov, 16:06:56 | The merge of pull request 364 asked for the first half. The step listed `TELL_A_PERSON_WHO: ***` and `TELL_A_PERSON_WHO_VARIABLE:` with nothing after the colon. Issue 365 was opened, and assigned to the person the repository names | The workflow tell | Workflow run 44398046522. Files 1 and 3 |
| 18 Nov, 16:07 | Two messages of GitHub reached his inbox, at 16:07:17 and 16:07:19: the issue that was created, and its assignment to him. Each ends with the words that he receives it because he was assigned | GitHub | His capture of Gmail, sent in the session at 16:21. The main session read the same two messages in his Gmail, through the connector, at 16:26 |
| 18 Nov, 16:28:42 | The merge of pull request 368 asked for the second half. The step listed the same two lines. One line on issue 365 says that the check is green again, and the issue was closed as completed | The workflow tell | Workflow run 44401845211. Files 2 and 3 |
| 18 Nov, 16:29:03 | Two more messages of GitHub reached his inbox: the line on the issue, and that it was closed | GitHub | Read by the main session in his Gmail, through the connector |
| 18 Nov, after 16:30 | The variable is taken out of the code: no workflow gives it to a step, and `ops/tell_a_person.py` reads the secret alone. A variable of that name does nothing now | The pull request that brings this folder | `.github/workflows`, `ops/tell_a_person.py`, `tests/process/test_tell_a_person.py` |

## What was expected, and what came

What was expected is in the entries of pull requests 364 and 368 in `docs/decisions.md`, written before each merge.

| Expected | What came |
|---|---|
| The line `TELL_A_PERSON_WHO:` shows three stars, in both runs | Three stars in both |
| The line `TELL_A_PERSON_WHO_VARIABLE:` shows nothing after the colon, in both runs | Nothing in both |
| No line of the script says that the name comes from a variable | None did |
| The first half opens an issue that says first that it is a rehearsal and that no check is red, assigned to the person the secret names | Issue 365, opened at 16:06:56, with that title and that first line, and one person assigned |
| GitHub emails him within a minute, as on 17 November | Two messages at 16:07, 21 and 23 seconds after the issue was opened |
| The second half adds one line to the issue and closes it | One line at 16:28:41, and closed as completed at 16:28:42 |

## What it shows

* **The name of the person to tell is hidden in the log of a run.** The workflows read it from a secret, and GitHub shows three stars in its place. A session cannot read the secret, and the log still tells it that the secret is there.
* **The alert still reaches him by email within a minute**, now that his name is in a secret. The first real red check of the day reached his inbox the same way, 21 seconds after issue 352 was opened.
* **A variable of that name does nothing now.** No workflow gives it to a step, so its value stands in no log of a new run, and the script reads the secret alone. Tests hold both (`tests/process/test_tell_a_person.py`).

## What it does not show

* **That he read the alert of 14:05.** Both of its messages were still unread at 16:26. The issue tells him. What a person does with it is his.
* **A real red check after the variable was taken out of the code.** The next runs of the schedule are on 19 November.
* **The other ways GitHub can tell a person**, the web and the telephone. Only email was looked at.
* **That the old logs are gone.** Five runs of 17 and 18 November list the name of his account in the lines where GitHub lists what a step is given: workflow runs 44181972774 and 44182981311 (the first rehearsal), 44376491646 (the watch of 14:04), 44380441998 and 44381976409 (the two other daily checks of 18 November). GitHub keeps a log for 90 days, unless the repository says another number. To delete them is the owner's choice (`infra/deploy.md`, step 20).

## Not kept

* His capture of Gmail. It shows the name of his account and his address. What it shows is said above in words.
* Six lines of each log, in which GitHub says where Python is on the runner. They say nothing of the person.

His address and the name of his account are in no file.

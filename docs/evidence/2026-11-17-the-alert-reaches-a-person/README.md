# The alert for a red daily check reaches a person (17 November 2026)

Three checks of the prototype start by themselves once a day: the live resources against the data rules, the register against the standards, and the official pages against what is published. Until 15 November a red one was a line in the list of runs of the pipeline, and whom GitHub told of it was a setting of each person's account. Since 15 November a red daily check opens an issue of the repository, assigned to the person the organization names, and the first green run after it closes the issue (`docs/data-control-design.md`, decision 20; `ops/tell_a_person.py`). It was built off. This folder keeps the day the owner turned it on, and the rehearsal that showed that the alert reaches him.

A check that is red cannot be waited for. So the alert was rehearsed by pull request: a merge that changes `ops/tell.json` makes the script do, for a check named rehearsal, what it does for a real one. The issue of a rehearsal says first, in its title and in its first line, that it is a rehearsal and that no check is red.

| When (Ottawa) | What was done | By | Where the proof is |
|---|---|---|---|
| 17 Nov, 14:24 to 15:00 | The three daily checks of the day ran green, before the alert was on | The schedule | Workflow runs 44158263148 (the official pages), 44163573664 (the data check) and 44164609010 (the register) |
| 17 Nov, 16:33 | The two variables of the repository were set: `TELL_A_PERSON` to the word on, and `TELL_A_PERSON_WHO` to his own account. Issues are ticked in the settings of the repository | Qussai, in the settings of the repository | His word in the session. The session cannot read the variables of the repository: the run below was the first read of them |
| 17 Nov, 16:38 | The merge of pull request 346 asked for the first half. Issue 347 was opened at 16:38:54, titled "A rehearsal of the alert for a red daily check: no check is red", and assigned to the person the repository names | The workflow tell | Workflow run 44181972774 |
| 17 Nov, 16:39 | Two emails of GitHub reached his inbox: the issue that was created, and its assignment to him. Each says that he receives it because he was assigned | GitHub | His paste of both messages in the session, at 16:40 |
| 17 Nov, 16:44 | The merge of pull request 348 asked for the second half. One line on issue 347 says that the check is green again, and the issue was closed as completed at 16:44:49 | The workflow tell | Workflow run 44182981311 |

## What it shows

A red daily check reaches the person the organization names, by email, within a minute of the end of its run. The issue names the check, the day, what a red run of that check means and the address of the run, and it holds no line of a log. A green run after it says so on the issue and closes it.

## What it does not show

* A real red check. The rehearsal stands in its place. A real one goes through the same function of the script, which the tests hold for each of the three checks (`tests/process/test_tell_a_person.py`). What followed: on 18 November the watch of the official pages was red by itself and opened issue 352 (`docs/evidence/2026-11-18-the-first-red-daily-check`). Whether its email arrived is not known.
* A run that never started. A schedule of GitHub can start a check hours late, and a run that never started tells nobody. The check that the Intake starts by itself in Azure at 09:30 UTC is read by the daily check of the register, which is red when its record is not there.
* An alert on what the pipeline cannot see, such as a sign in. That is an alert rule of Azure Monitor, planned for Phase 2 (`docs/guardrails.md`, gap 3).

## Not foreseen

The log of each run of the workflow shows the values of the two variables, the name of his account among them, in the lines where GitHub lists the environment of the step. The name is in no file of the repository, and the log is behind the sign in of GitHub, as the issue is.

What followed, on 18 November. This page said first that reading the variable inside the script, rather than giving it to the step, would keep the name out of the log. GitHub's pages were read, and that way is not there: the token of a run cannot be given the permission that reads a variable. What GitHub gives is a secret: it hides the value of a secret in a log, and it does not hide the value of a variable. So the workflows took the name from a secret of the repository, `TELL_A_PERSON_WHO`, and for some hours from the variable while the secret was empty (`docs/data-control-design.md`, decision 20; `infra/deploy.md`, step 20). The secret was the owner's to make. Until he had made it and deleted the variable, the log of each run that could open an alert still showed the name, and the run said so in one line. The logs of the runs of before keep the name for as long as GitHub keeps them, the two runs of this rehearsal among them. And an issue shows whom it is assigned to: that is how GitHub tells the person. The owner made the secret and deleted the variable on 18 November, the variable was then taken out of the code, and what the log of a rehearsal shows since is kept in `docs/evidence/2026-11-18-the-log-of-the-alert-hides-the-person`.

## To do it again

Change `ops/tell.json` to `{"outcome": "failure", "reason": "<why>"}` by pull request, and wait for the message. Then change the outcome to `success` by a second pull request, which closes the issue. What the log of each run must show of the person is in `docs/runbook.md`, section 9, step 20. To turn the alert off, delete the variable `TELL_A_PERSON` or give it another value than on (`infra/deploy.md`, step 20).

#!/usr/bin/env python3
"""Tells a person when a daily check is red, and says so when it is green again. Standard library only.

Three checks of the prototype start by themselves once a day (essential outcome 1, the word
continuous, and essential outcome 3, the word monitored): the live resources against the data
rules, the register against the standards, and the official pages against what is published.
A red run was a line in the list of runs of the pipeline, and whom GitHub tells of it is a
setting of each person's account. So a check could be red for days with nobody told.

This script makes a red daily check an issue of the repository:

    tell_a_person.py <check> <outcome>
    tell_a_person.py --rehearsal ops/tell.json

The check is data-check, reassessment or watch. The outcome is the status of the job as GitHub
gives it to its last step: success, failure or cancelled.

  failure    opens an issue for the check, or adds one line to the issue that is open. There
             is one issue for one check for as long as it stays red, not one a day.
  success    when an issue of the check is open: says that the check is green again, and
             closes it. When none is open: nothing.
  another    a run that was cancelled found nothing and showed nothing. Nothing is said.

What the issue holds: which check, the day, what a red run of that check means, and the address
of the run. It holds no line of a log, no id and no name of a person. The log is read where it
is, behind the sign in of GitHub.

Who is told. GitHub tells the people who watch the repository of a new issue, and the person
an issue is assigned to, each by the ways that person chose in the account: a message, the
web, the telephone. So the issue is assigned to one person, who is named in a secret of the
repository, TELL_A_PERSON_WHO, and in no file. Whether the message arrives is what a rehearsal
shows, and only that person can say it.

Why a secret, when the name of an account is no key. GitHub hides the value of a secret in the
log of a run. It does not hide the value of a variable: the lines of the log that list what a
step is given show it. From 17 to 18 November 2026 the name was in a variable, and the log of
each run that could open an alert showed it. Since 18 November 2026 the workflows give this
script the secret and nothing else: a variable of that name is given to no step, so its value
stands in no log. The secret alone names the person, and no line of this script says the name.

Turning an alert on is the owner's, as the schedule of each check was. The step that runs this
script runs only for a run the schedule started, and only when the variable TELL_A_PERSON of
the repository is the word on.

An alert that cannot be given is not silent: the script says why in one line and ends with 1,
so the run is red, and a red run is at least where a person looks.

A rehearsal shows that the alert reaches a person, without a check that is red. It is asked for
by pull request, as every operation is: a merge that changes ops/tell.json runs this script
with that file,

    {"outcome": "failure", "reason": "..."}

and the script does for a check named rehearsal what it would do for a real one: with failure
it opens an issue that says, in its title and in its first line, that it is a rehearsal and
that no check is red, and with success it closes it. A rehearsal that is asked for while the
owner has not turned the alert on shows nothing, and is red.

A limit, said plainly. This tells a person of a run that ended red. It does not tell of a run
that never started: a schedule of GitHub can start hours late. The check that the Intake
starts by itself in Azure at 09:30 UTC is read by the daily check of the register, which is
red when its record is not there.
"""
from __future__ import annotations

import json
import os
import re
import sys
import urllib.error
import urllib.request
from datetime import datetime, timezone

# Each daily check: its name in a sentence, and what a red run of it means.
CHECKS = {
    "data-check": (
        "the live resources against the data rules",
        "A resource, a setting, a role or a door of the live prototype is not what rules/data-rules.json says, or something the rules "
        "name could not be read. The log names each such line: it ends with DIFFERS and the reason, or with NOT READ."),
    "reassessment": (
        "the register against the standards",
        "A system must be assessed again, because its standards, its registration, its files or its measures changed, or its approval "
        "is not on record. Or the record of the check that the Intake starts by itself at 09:30 UTC is not there, or says that a person "
        "must look. The log names each system with the reason, and says how to ask for it to be sent back."),
    "watch": (
        "the official pages against what is published",
        "An official page of the Government of Canada gives a text to add, to retire or to change, compared with what is published in "
        "the knowledge base, or a page could not be read. The log names each document with its counts. Nothing was published: a publish "
        "is asked for by pull request."),
}
TITLE = "The daily check is red: {name}"
OPENED = """The daily check of {name} was red on {day} (UTC).

What a red run of this check means. {meaning}

A run is also red when the pipeline itself failed before the check, for example at the sign in to Azure. The log shows which step ended it.

The run, with its log: {run}

This issue was opened by the pipeline (`ops/tell_a_person.py`). It holds no line of the log. While the check stays red, each day adds one line here. On the day the check is green again, the pipeline says so and closes the issue."""
RED_AGAIN = "Red again on {day} (UTC): {run}"
GREEN_AGAIN = "Green again on {day} (UTC): {run}\n\nClosed by the pipeline."
# A rehearsal stands in the place of a check. No check is red then, and the issue says so first.
REHEARSAL = "rehearsal"
REHEARSAL_TITLE = "A rehearsal of the alert for a red daily check: no check is red"
REHEARSAL_OPENED = """This is a rehearsal. No check is red.

It was asked for by pull request (`ops/tell.json`) on {day} (UTC), to show that a red daily check reaches a person. The run of the rehearsal: {run}

A real alert is an issue like this one. It names the check, the day, what a red run of that check means and the address of the run, and it holds no line of a log. The second half of the rehearsal says here that the check is green again, and closes this issue."""
REPOSITORY = re.compile(r"^[A-Za-z0-9][A-Za-z0-9-]*/[A-Za-z0-9._-]+$")
LOGIN = re.compile(r"^[A-Za-z0-9](?:[A-Za-z0-9-]{0,37}[A-Za-z0-9])?$")
# The person to tell, as the step gives it to the script: from the secret of the repository,
# whose value GitHub hides in the log. The script reads the name from nothing else.
WHO = "TELL_A_PERSON_WHO"
NO_ACCOUNT = ("TELL: the secret TELL_A_PERSON_WHO of the repository is not the name of an account of GitHub. "
              "It is the name alone, with no @ before it.")
USAGE = (f"usage: tell_a_person.py {'|'.join(CHECKS)} <the status of the job: success, failure or cancelled>, "
         "or tell_a_person.py --rehearsal ops/tell.json")


class Problem(Exception):
    """Why a person could not be told, in words that hold no token."""


def stop(message):
    raise SystemExit(message)


class GitHub:
    """The four calls this script makes: list the open issues, open one, add a line, close one."""

    def __init__(self, api, repository, token, opener=urllib.request.urlopen):
        self.base, self.token, self.opener = f"{api.rstrip('/')}/repos/{repository}", token, opener

    def ask(self, method, path, body=None):
        request = urllib.request.Request(
            self.base + path, method=method, data=None if body is None else json.dumps(body).encode("utf-8"),
            headers={"Authorization": "Bearer " + self.token, "Accept": "application/vnd.github+json",
                     "X-GitHub-Api-Version": "2022-11-28", "Content-Type": "application/json", "User-Agent": "gatehouse-tell-a-person"})
        try:
            with self.opener(request, timeout=60) as response:
                return json.loads(response.read().decode("utf-8") or "null")
        except urllib.error.HTTPError as error:
            raise Problem(f"GitHub answered HTTP {error.code} to {method} {path.split('?')[0]}") from None
        except (urllib.error.URLError, TimeoutError, ValueError) as error:
            raise Problem(f"GitHub gave no answer that can be read to {method} {path.split('?')[0]} ({type(error).__name__})") from None

    def open_issues(self, title):
        """The open issues with exactly this title, oldest first. A pull request is no issue."""
        found, page = [], 1
        while page <= 10:
            listed = self.ask("GET", f"/issues?state=open&per_page=100&page={page}")
            if not isinstance(listed, list):
                raise Problem("GitHub answered the list of issues with something that is no list")
            found += [one for one in listed if isinstance(one, dict) and one.get("title") == title and "pull_request" not in one]
            if len(listed) < 100:
                break
            page += 1
        return sorted(found, key=lambda one: one.get("number") or 0)

    def open_issue(self, title, body, assignee=None):
        return self.ask("POST", "/issues", {"title": title, "body": body, **({"assignees": [assignee]} if assignee else {})})

    def add_line(self, number, body):
        return self.ask("POST", f"/issues/{number}/comments", {"body": body})

    def close(self, number):
        return self.ask("PATCH", f"/issues/{number}", {"state": "closed", "state_reason": "completed"})


def words_of(check, day, run):
    """For one check, or for a rehearsal: how a line of the log names it, the title of its
    issue, and what the issue says when it is opened."""
    if check == REHEARSAL:
        return "the rehearsal says that a check", REHEARSAL_TITLE, REHEARSAL_OPENED.format(day=day, run=run)
    name, meaning = CHECKS[check]
    return f"the check of {name}", TITLE.format(name=name), OPENED.format(name=name, day=day, meaning=meaning, run=run)


def tell(check, outcome, github, run, day, assignee=None, say=print):
    """Does what the outcome of one daily check asks for. Returns what was done, in one word:
    opened, added, closed or nothing."""
    what, title, opened = words_of(check, day, run)
    if outcome == "failure":
        already = github.open_issues(title)
        if already:
            number = already[0]["number"]
            github.add_line(number, RED_AGAIN.format(day=day, run=run))
            say(f"TELL: {what} is red again. One line was added to issue {number}, which is open since it first was.")
            return "added"
        made = github.open_issue(title, opened, assignee)
        number = made.get("number") if isinstance(made, dict) else None
        if not isinstance(number, int):
            raise Problem("GitHub answered the new issue without its number")
        say(f"TELL: {what} is red. Issue {number} was opened" + (", and assigned to the person the repository names." if assignee else "."))
        return "opened"
    if outcome == "success":
        closed = 0
        for issue in github.open_issues(title):
            github.add_line(issue["number"], GREEN_AGAIN.format(day=day, run=run))
            github.close(issue["number"])
            closed += 1
        if closed:
            say(f"TELL: {what} is green again. {closed} issue(s) closed.")
            return "closed"
        say(f"TELL: {what} is green, and no issue of it is open. Nothing to say.")
        return "nothing"
    say(f"TELL: the run ended as {outcome!r}, which is neither red nor green. Nothing is said.")
    return "nothing"


def who_is_told(environment):
    """The account an issue is assigned to, and None when the repository names nobody. Only
    the secret names the person. The name is said in no line, and a value that is no name of
    an account is refused in words that do not hold it."""
    named = (environment.get(WHO) or "").strip()
    if named and not LOGIN.match(named):
        stop(NO_ACCOUNT)
    return named or None


def load_rehearsal(path):
    """The request of a rehearsal: what the check is said to have ended as, and why it is asked for."""
    try:
        with open(path, encoding="utf-8") as held:
            request = json.loads(held.read())
    except (OSError, ValueError):
        stop(f"{path}: the file must hold one JSON object.")
    if not isinstance(request, dict) or sorted(request) != ["outcome", "reason"]:
        stop(f"{path}: a rehearsal holds outcome and reason, and nothing else.")
    if request["outcome"] not in ("failure", "success"):
        stop(f"{path}: outcome must be failure, which opens the issue of the rehearsal, or success, which closes it.")
    if not isinstance(request["reason"], str) or not request["reason"].strip():
        stop(f"{path}: give a reason: why this rehearsal is asked for.")
    return request


def main(argv=None, environment=None, opener=urllib.request.urlopen, say=print, now=None):
    argv = sys.argv[1:] if argv is None else argv
    environment = os.environ if environment is None else environment
    if len(argv) == 2 and argv[0] == "--rehearsal":
        request = load_rehearsal(argv[1])
        say(f"REHEARSAL of the alert for a red daily check. Why: {request['reason'].strip()}")
        if environment.get("TELL_A_PERSON") != "on":
            say("TELL: the owner has not turned the alert on: the variable TELL_A_PERSON of the repository is not the word on. "
                "Nothing was said to anybody, so this rehearsal shows nothing.")
            return 1
        check, outcome = REHEARSAL, request["outcome"]
    elif len(argv) == 2 and argv[0] in CHECKS:
        check, outcome = argv[0], argv[1].strip().lower()
    else:
        stop(USAGE)
    repository, run_id = environment.get("GITHUB_REPOSITORY", ""), environment.get("GITHUB_RUN_ID", "")
    token = environment.get("GH_TOKEN") or environment.get("GITHUB_TOKEN") or ""
    if not REPOSITORY.match(repository) or not run_id.isdigit() or not token:
        stop("TELL: GITHUB_REPOSITORY, GITHUB_RUN_ID and a token of the run are needed, and one is missing or is not what GitHub gives.")
    assignee = who_is_told(environment)
    run = f"{environment.get('GITHUB_SERVER_URL', 'https://github.com').rstrip('/')}/{repository}/actions/runs/{run_id}"
    day = (now or datetime.now(timezone.utc)).strftime("%Y-%m-%d")
    github = GitHub(environment.get("GITHUB_API_URL", "https://api.github.com"), repository, token, opener)
    try:
        tell(check, outcome, github, run, day, assignee, say)
    except Problem as problem:
        say(f"TELL: a person could not be told: {problem}. If it is 410, the issues of the repository are turned off. "
            "If it is 403, the workflow lacks the permission issues: write.")
        return 1
    return 0


if __name__ == "__main__":
    raise SystemExit(main())

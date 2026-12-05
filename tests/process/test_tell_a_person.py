"""Run with:  python -m unittest discover -s tests/process -v

A red daily check tells a person (ops/tell_a_person.py; essential outcome 3, the word monitored).

Three checks start by themselves once a day. Until this script a red one was a line in the list
of runs. Now it is an issue of the repository: one for one check for as long as it stays red,
closed by the pipeline on the day the check is green again. The issue holds no line of a log,
no id and no name. The step that runs the script is in each of the three workflows, runs only
for a run the schedule started, and only when the owner turned it on in a variable of the
repository.

The person an issue is assigned to is named in a secret of the repository, and in no file.
GitHub hides the value of a secret in the log of a run, and it does not hide the value of a
variable: from 17 to 18 November 2026 the name was in a variable, and the logs showed it. The
variable is still read until the owner has made the secret, so that the alert goes on, and
each run says then that the log shows the name. No line of the script says the name.

A fake stands in for GitHub: it holds the issues of a repository and answers the four calls
the script makes.
"""
import io
import json
import re
import sys
import unittest
import urllib.error
from datetime import datetime, timezone
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "ops"))

import tell_a_person as tell  # noqa: E402

REPOSITORY = "an-organization/a-repository"
TOKEN = "a-token-of-the-run"
RUN = "https://github.com/an-organization/a-repository/actions/runs/777"
NOON = datetime(2026, 11, 16, 12, 0, tzinfo=timezone.utc)
RED = "The daily check is red: the live resources against the data rules"
WORKFLOWS = {"data-check": "data-check.yml", "reassessment": "reassessment.yml", "watch": "ops.yml"}


class Answer(io.BytesIO):
    def __enter__(self):
        return self

    def __exit__(self, *_):
        return False


class FakeGitHub:
    """The issues of one repository, and the calls that read and change them."""

    def __init__(self):
        self.issues = []      # each: number, title, state, body, assignees, comments, and pull_request for a pull request
        self.asked = []       # each call: method, path, body, headers
        self.broken = {}      # (method, start of path) -> HTTP status
        self.next = 41

    def add(self, title, state="open", pull_request=False):
        issue = {"number": self.next, "title": title, "state": state, "body": "", "assignees": [], "comments": []}
        if pull_request:
            issue["pull_request"] = {"url": "x"}
        self.next += 1
        self.issues.append(issue)
        return issue

    def __call__(self, request, timeout=None):
        method, url = request.get_method(), request.full_url
        base = f"https://api.github.com/repos/{REPOSITORY}"
        if not url.startswith(base):
            raise AssertionError(f"a call outside the repository: {url}")
        path = url[len(base):]
        body = json.loads(request.data.decode("utf-8")) if request.data else None
        self.asked.append((method, path, body, dict(request.header_items())))
        for (broken_method, start), status in self.broken.items():
            if method == broken_method and path.startswith(start):
                raise urllib.error.HTTPError(url, status, "refused", {}, io.BytesIO(b"{}"))
        if method == "GET" and path.startswith("/issues?"):
            query = dict(part.split("=") for part in path.split("?", 1)[1].split("&"))
            if query.get("state") != "open" or query.get("per_page") != "100":
                raise AssertionError(f"the list is asked for open issues, a hundred a page: {path}")
            listed = [issue for issue in self.issues if issue["state"] == "open"]
            page = int(query.get("page", "1"))
            return Answer(json.dumps(listed[(page - 1) * 100:page * 100]).encode("utf-8"))
        if method == "POST" and path == "/issues":
            if set(body) - {"title", "body", "assignees"}:
                raise AssertionError(f"a new issue holds a title, a body and maybe one person: {sorted(body)}")
            issue = self.add(body["title"])
            issue["body"], issue["assignees"] = body["body"], body.get("assignees", [])
            return Answer(json.dumps(issue).encode("utf-8"))
        found = re.fullmatch(r"/issues/(\d+)(/comments)?", path)
        if found:
            issue = next(one for one in self.issues if one["number"] == int(found.group(1)))
            if method == "POST" and found.group(2):
                issue["comments"].append(body["body"])
                return Answer(b"{}")
            if method == "PATCH" and not found.group(2):
                if body != {"state": "closed", "state_reason": "completed"}:
                    raise AssertionError(f"an issue is only ever closed as completed: {body}")
                issue["state"] = "closed"
                return Answer(json.dumps(issue).encode("utf-8"))
        raise AssertionError(f"the fake does not know the call: {method} {path}")


def run(check, outcome, github=None, who=None, variable=None, **environment):
    """One run of the script. who is what the step gives from the secret of the repository.
    variable is what a workflow of before 18 November 2026 gave beside it, from the variable of
    the same name, under a name the script no longer reads."""
    github = github or FakeGitHub()
    said = []
    held = {"GITHUB_REPOSITORY": REPOSITORY, "GITHUB_RUN_ID": "777", "GH_TOKEN": TOKEN, "GITHUB_SERVER_URL": "https://github.com",
            "GITHUB_API_URL": "https://api.github.com"}
    if who is not None:
        held["TELL_A_PERSON_WHO"] = who
    if variable is not None:
        held["TELL_A_PERSON_WHO_VARIABLE"] = variable
    held.update(environment)
    held = {name: value for name, value in held.items() if value is not None}
    code = tell.main([check, outcome], held, github, said.append, NOON)
    return code, said, github


class ARedCheck(unittest.TestCase):
    def test_the_first_red_day_opens_one_issue_that_says_which_check_what_red_means_and_where_the_log_is(self):
        code, said, github = run("data-check", "failure")
        self.assertEqual(0, code)
        issue, = github.issues
        self.assertEqual((RED, "open", [], []), (issue["title"], issue["state"], issue["assignees"], issue["comments"]))
        for words in ("The daily check of the live resources against the data rules was red on 2026-11-16 (UTC).",
                      "is not what rules/data-rules.json says", "DIFFERS", "NOT READ", f"The run, with its log: {RUN}",
                      "A run is also red when the pipeline itself failed before the check, for example at the sign in to Azure.",
                      "It holds no line of the log", "the pipeline says so and closes the issue"):
            self.assertIn(words, issue["body"])
        self.assertEqual([f"TELL: the check of the live resources against the data rules is red. Issue {issue['number']} was opened."], said)

    def test_each_check_has_its_own_issue_and_says_what_its_own_red_means(self):
        github = FakeGitHub()
        for check in ("data-check", "reassessment", "watch"):
            self.assertEqual(0, run(check, "failure", github)[0])
        self.assertEqual(
            ["The daily check is red: the live resources against the data rules", "The daily check is red: the register against the standards",
             "The daily check is red: the official pages against what is published"], [issue["title"] for issue in github.issues])
        self.assertIn("A system must be assessed again", github.issues[1]["body"])
        self.assertIn("the record of the check that the Intake starts by itself at 09:30 UTC is not there", github.issues[1]["body"])
        self.assertIn("gives a text to add, to retire or to change", github.issues[2]["body"])
        self.assertIn("Nothing was published", github.issues[2]["body"])
        self.assertEqual(sorted(tell.CHECKS), ["data-check", "reassessment", "watch"])

    def test_a_second_red_day_adds_one_line_and_opens_nothing(self):
        github = FakeGitHub()
        run("data-check", "failure", github)
        code, said, _ = run("data-check", "failure", github, GITHUB_RUN_ID="778")
        self.assertEqual(0, code)
        issue, = github.issues
        self.assertEqual([f"Red again on 2026-11-16 (UTC): {RUN[:-3]}778"], issue["comments"])
        self.assertEqual("open", issue["state"])
        self.assertEqual([f"TELL: the check of the live resources against the data rules is red again. One line was added to issue {issue['number']}, "
                          "which is open since it first was."], said)

    def test_the_issue_is_assigned_to_the_person_the_repository_names_and_to_nobody_when_it_names_none(self):
        _, said, github = run("watch", "failure", who="an-owner")
        self.assertEqual(["an-owner"], github.issues[0]["assignees"])
        self.assertTrue(said[0].endswith("was opened, and assigned to the person the repository names."))
        self.assertNotIn("an-owner", "\n".join(said), "the log of the run does not name the person")
        self.assertNotIn("an-owner", github.issues[0]["body"])
        for nobody in ("", "   ", None):
            _, _, github = run("watch", "failure", who=nobody)
            self.assertEqual([], github.issues[0]["assignees"])
            self.assertNotIn("assignees", github.asked[-1][2])

    def test_an_issue_of_another_check_a_closed_one_and_a_pull_request_with_the_title_are_not_this_issue(self):
        github = FakeGitHub()
        github.add("The daily check is red: the register against the standards")
        github.add(RED, state="closed")
        github.add(RED, pull_request=True)
        github.add(RED + " ")
        run("data-check", "failure", github)
        self.assertEqual(5, len(github.issues))
        self.assertEqual((RED, "open"), (github.issues[-1]["title"], github.issues[-1]["state"]))
        self.assertEqual([[], [], [], []], [issue["comments"] for issue in github.issues[:4]])


    def test_the_issue_is_found_among_more_open_issues_than_one_page_holds(self):
        github = FakeGitHub()
        for number in range(150):
            github.add(f"another issue {number}")
        mine = github.add(RED)
        run("data-check", "failure", github)
        self.assertEqual(151, len(github.issues), "no second issue was opened")
        self.assertEqual(1, len(mine["comments"]))
        self.assertEqual(["/issues?state=open&per_page=100&page=1", "/issues?state=open&per_page=100&page=2"],
                         [call[1] for call in github.asked if call[0] == "GET"])


class AGreenCheck(unittest.TestCase):
    def test_a_green_day_closes_the_issue_that_is_open_and_says_so_on_it(self):
        github = FakeGitHub()
        run("data-check", "failure", github)
        code, said, _ = run("data-check", "success", github, GITHUB_RUN_ID="779")
        self.assertEqual(0, code)
        issue, = github.issues
        self.assertEqual("closed", issue["state"])
        self.assertEqual([f"Green again on 2026-11-16 (UTC): {RUN[:-3]}779\n\nClosed by the pipeline."], issue["comments"])
        self.assertEqual(["TELL: the check of the live resources against the data rules is green again. 1 issue(s) closed."], said)

    def test_a_green_day_with_no_open_issue_says_nothing_to_anybody(self):
        github = FakeGitHub()
        github.add("The daily check is red: the register against the standards")
        code, said, _ = run("data-check", "success", github)
        self.assertEqual(0, code)
        self.assertEqual(["TELL: the check of the live resources against the data rules is green, and no issue of it is open. Nothing to say."], said)
        self.assertEqual([("GET", "/issues?state=open&per_page=100&page=1")], [call[:2] for call in github.asked])
        self.assertEqual("open", github.issues[0]["state"], "the issue of another check stays open")

    def test_a_red_day_after_a_green_one_opens_a_new_issue(self):
        github = FakeGitHub()
        run("data-check", "failure", github)
        run("data-check", "success", github)
        run("data-check", "failure", github)
        self.assertEqual(["closed", "open"], [issue["state"] for issue in github.issues])

    def test_two_open_issues_of_one_check_are_both_closed_and_a_red_day_adds_to_the_older(self):
        github = FakeGitHub()
        first, second = github.add(RED), github.add(RED)
        run("data-check", "failure", github)
        self.assertEqual((1, 0), (len(first["comments"]), len(second["comments"])))
        run("data-check", "success", github)
        self.assertEqual(["closed", "closed"], [first["state"], second["state"]])


class WhereThePersonIsNamed(unittest.TestCase):
    """In a secret of the repository, whose value GitHub hides in the log of a run, and nowhere
    else. Until 18 November 2026 the variable of the same name was read while the secret was
    empty. It is read no more."""

    OLD = "TELL_A_PERSON_WHO_VARIABLE"

    def test_the_secret_names_the_person_and_no_line_says_where_the_name_was_found(self):
        code, said, github = run("data-check", "failure", who=" an-owner\n")
        self.assertEqual(0, code)
        self.assertEqual(["an-owner"], github.issues[0]["assignees"])
        self.assertEqual([f"TELL: the check of the live resources against the data rules is red. Issue {github.issues[0]['number']} was opened, "
                          "and assigned to the person the repository names."], said)

    def test_a_step_that_is_still_given_the_variable_as_an_old_workflow_gave_it_assigns_nobody_from_it(self):
        for secret in (None, "", "  "):
            code, said, github = run("data-check", "failure", who=secret, variable="an-owner")
            self.assertEqual(0, code)
            self.assertEqual([], github.issues[0]["assignees"], "the variable names nobody")
            self.assertEqual([f"TELL: the check of the live resources against the data rules is red. Issue {github.issues[0]['number']} "
                              "was opened."], said)

    def test_the_variable_changes_nothing_of_a_run_that_has_the_secret_and_no_line_speaks_of_it(self):
        for outcome in ("failure", "failure", "success", "success", "cancelled"):
            with_it, without = FakeGitHub(), FakeGitHub()
            for variable in ("another-person", "an-owner", "@no account!", "", "   "):
                code, said, _ = run("data-check", outcome, with_it, who="an-owner", variable=variable)
                self.assertEqual((0, said), run("data-check", outcome, without, who="an-owner")[:2], (outcome, variable))
                self.assertEqual(1, len(said))
                self.assertNotIn("variable", said[0])
            self.assertEqual(without.issues, with_it.issues)
            self.assertEqual(without.asked, with_it.asked)

    def test_a_variable_that_is_no_name_of_an_account_stops_nothing(self):
        for variable in ("@an-owner", "two words", "a" * 40):
            for who in (None, "an-owner"):
                code, _, github = run("data-check", "failure", who=who, variable=variable)
                self.assertEqual((0, [who] if who else []), (code, github.issues[0]["assignees"]))

    def test_the_script_reads_the_name_from_the_secret_and_knows_no_second_name(self):
        code = (ROOT / "ops" / "tell_a_person.py").read_text(encoding="utf-8")
        self.assertEqual("TELL_A_PERSON_WHO", tell.WHO)
        self.assertNotIn(self.OLD, code)
        self.assertEqual(["WHO"], re.findall(r"environment\.get\((WHO\w*)\)", code))
        self.assertEqual([], [name for name in vars(tell) if "VARIABLE" in name])
        # The one line that speaks of where the name is says the secret, and holds no place for a name.
        self.assertEqual(["TELL: the secret TELL_A_PERSON_WHO of the repository is not the name of an account of GitHub. "
                          "It is the name alone, with no @ before it."],
                         [value for value in vars(tell).values() if isinstance(value, str) and "TELL_A_PERSON_WHO of the repository" in value])
        self.assertNotRegex(code, r"the variable TELL_A_PERSON_WHO\b")

    def test_no_line_and_nothing_of_an_issue_says_the_name_in_every_state_and_whatever_the_run_ended_as(self):
        for who, variable in (("an-owner", None), (None, "an-owner"), ("an-owner", "an-owner"), ("an-owner", "another-person"),
                              (None, None), ("", "")):
            for outcome in ("failure", "failure", "success", "success", "cancelled"):
                github = FakeGitHub()
                for _ in range(2):
                    code, said, _ = run("data-check", outcome, github, who=who, variable=variable)
                    self.assertEqual(0, code)
                    for name in ("an-owner", "another-person"):
                        self.assertNotIn(name, "\n".join(said), (who, variable, outcome))
                for issue in github.issues:
                    for name in ("an-owner", "another-person"):
                        self.assertNotIn(name, issue["title"] + issue["body"] + "\n".join(issue["comments"]))
                    self.assertIn(issue["assignees"], ([], ["an-owner"]), "the name stands only where GitHub is told whom to assign")

    def test_a_name_that_is_no_account_is_refused_in_words_that_say_it_is_the_secret_and_do_not_hold_it(self):
        for who, variable in (("@an-owner", "an-owner"), ("not a login!", None), ("an-owner-", None), ("two words", ""), ("a" * 40, None)):
            github = FakeGitHub()
            with self.assertRaises(SystemExit) as stopped:
                run("data-check", "failure", github, who=who, variable=variable)
            words = str(stopped.exception)
            self.assertEqual("TELL: the secret TELL_A_PERSON_WHO of the repository is not the name of an account of GitHub. "
                             "It is the name alone, with no @ before it.", words)
            self.assertNotIn(who, words)
            self.assertEqual([], github.asked, "nothing is asked of GitHub with a name that is no account")
        self.assertEqual(0, run("data-check", "failure", who="a" * 39)[0])
        self.assertEqual(0, run("data-check", "failure", who="a-b-9")[0])

    def test_who_is_told_in_each_state_the_settings_of_the_repository_can_be_in(self):
        for secret, variable, who in ((None, None, None), ("", "", None), ("  ", None, None), ("an-owner", "", "an-owner"),
                                      ("", "an-owner", None), (None, "an-owner", None), ("an-owner", "an-owner", "an-owner"),
                                      ("an-owner", "another-person", "an-owner")):
            given = {name: value for name, value in (("TELL_A_PERSON_WHO", secret), (self.OLD, variable)) if value is not None}
            self.assertEqual(who, tell.who_is_told(given), (secret, variable))


class NeitherRedNorGreen(unittest.TestCase):
    def test_a_run_that_was_cancelled_says_nothing_and_asks_github_nothing(self):
        for outcome in ("cancelled", "skipped", "", "neutral"):
            github = FakeGitHub()
            github.add(RED)
            code, said, _ = run("data-check", outcome, github)
            self.assertEqual(0, code)
            self.assertEqual([], github.asked)
            self.assertEqual("open", github.issues[0]["state"])
            self.assertEqual([f"TELL: the run ended as {outcome!r}, which is neither red nor green. Nothing is said."], said)

    def test_the_outcome_is_read_as_github_writes_it_whatever_its_letters(self):
        github = FakeGitHub()
        run("data-check", " Failure\n", github)
        self.assertEqual(1, len(github.issues))
        run("data-check", "SUCCESS", github)
        self.assertEqual("closed", github.issues[0]["state"])


class WhatIsNeverSaid(unittest.TestCase):
    def test_the_token_goes_in_one_header_and_into_no_line_and_no_issue(self):
        code, said, github = run("data-check", "failure")
        for _method, _path, body, headers in github.asked:
            self.assertEqual("Bearer " + TOKEN, headers["Authorization"])
            self.assertNotIn(TOKEN, json.dumps(body))
        self.assertNotIn(TOKEN, "\n".join(said))
        self.assertNotIn(TOKEN, github.issues[0]["body"])

    def test_the_name_of_the_person_goes_to_github_as_the_person_of_a_new_issue_and_as_nothing_else(self):
        """The secret of the repository holds a name, and the name opens nothing: it is in no header
        and in no address of a call, and in no call but the one that opens an issue. What an old
        workflow gave from the variable of the same name goes into no call at all."""
        for who, variable, calls in (("an-owner", None, [("POST", "/issues")]), ("an-owner", "another-person", [("POST", "/issues")]),
                                     (None, "an-owner", [])):
            github = FakeGitHub()
            for outcome in ("failure", "failure", "success"):
                run("data-check", outcome, github, who=who, variable=variable)
            held = [(method, path) for method, path, body, headers in github.asked
                    if "an-owner" in path or "an-owner" in json.dumps(headers) or "an-owner" in json.dumps(body)]
            self.assertEqual(calls, held)
            self.assertEqual([], [(method, path) for method, path, body, headers in github.asked
                                  if "another-person" in path + json.dumps(headers) + json.dumps(body)])
            opened, = [body for method, path, body, _ in github.asked if (method, path) == ("POST", "/issues")]
            self.assertEqual(["an-owner"] if who else None, opened.get("assignees"))
            self.assertNotIn("an-owner", opened["title"] + opened["body"])

    def test_an_issue_holds_no_id_no_address_and_nothing_the_script_was_not_given(self):
        github = FakeGitHub()
        for check in tell.CHECKS:
            run(check, "failure", github, who="an-owner")
        for issue in github.issues:
            text = issue["body"]
            self.assertNotRegex(text, r"[0-9a-fA-F]{8}-(?:[0-9a-fA-F]{4}-){3}[0-9a-fA-F]{12}")
            self.assertNotRegex(text, r"[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+\.[A-Za-z]{2,}")
            self.assertEqual(1, text.count("https://"), "the one address is the run")

    def test_the_script_reads_no_log_and_runs_nothing(self):
        source = (ROOT / "ops" / "tell_a_person.py").read_text(encoding="utf-8")
        for word in ("subprocess", "os.system", "/logs", "actions/runs/{run_id}/"):
            self.assertNotIn(word, source, word)
        # The one file it opens is the request of a rehearsal.
        self.assertEqual(1, source.replace("urlopen(", "").count("open("))
        self.assertIn('with open(path, encoding="utf-8") as held:', source)


class WhenAPersonCannotBeTold(unittest.TestCase):
    def test_a_refusal_of_github_is_said_in_one_line_and_the_run_is_red(self):
        for call, status in ((("GET", "/issues"), 410), (("POST", "/issues"), 403), (("POST", "/issues"), 422)):
            github = FakeGitHub()
            github.broken[call] = status
            code, said, _ = run("data-check", "failure", github, who="an-owner")
            self.assertEqual(1, code)
            self.assertEqual(1, len(said))
            self.assertTrue(said[0].startswith(f"TELL: a person could not be told: GitHub answered HTTP {status} to {call[0]} /issues."), said)
            self.assertIn("If it is 410, the issues of the repository are turned off.", said[0])
            self.assertIn("If it is 403, the workflow lacks the permission issues: write.", said[0])
            self.assertNotIn(TOKEN, said[0])

    def test_a_close_that_is_refused_is_red_too(self):
        github = FakeGitHub()
        github.add(RED)
        github.broken[("PATCH", "/issues/")] = 403
        self.assertEqual(1, run("data-check", "success", github)[0])

    def test_an_answer_that_is_no_list_or_no_issue_is_not_taken_as_fine(self):
        said = []
        held = {"GITHUB_REPOSITORY": REPOSITORY, "GITHUB_RUN_ID": "777", "GH_TOKEN": TOKEN}
        self.assertEqual(1, tell.main(["data-check", "failure"], held, lambda request, timeout=None: Answer(b'{"message": "x"}'), said.append, NOON))
        self.assertIn("something that is no list", said[0])
        answers = iter([b"[]", b'{"title": "x"}'])
        said = []
        self.assertEqual(1, tell.main(["data-check", "failure"], held, lambda request, timeout=None: Answer(next(answers)), said.append, NOON))
        self.assertIn("answered the new issue without its number", said[0])
        said = []
        self.assertEqual(1, tell.main(["data-check", "failure"], held, lambda request, timeout=None: Answer(b"not json"), said.append, NOON))
        self.assertIn("gave no answer that can be read", said[0])

    def test_what_the_run_must_give_the_script(self):
        for missing in ("GITHUB_REPOSITORY", "GITHUB_RUN_ID", "GH_TOKEN"):
            with self.assertRaises(SystemExit) as stopped:
                run("data-check", "failure", **{missing: None})
            self.assertIn("are needed, and one is missing", str(stopped.exception))
        for name, value in (("GITHUB_REPOSITORY", "no-slash"), ("GITHUB_REPOSITORY", "a/b/c"), ("GITHUB_REPOSITORY", "a/b?x=1"), ("GITHUB_RUN_ID", "77x")):
            with self.assertRaises(SystemExit):
                run("data-check", "failure", **{name: value})
        with self.assertRaises(SystemExit) as stopped:
            run("data-check", "failure", who="not a login!")
        self.assertIn("TELL_A_PERSON_WHO of the repository is not the name of an account of GitHub", str(stopped.exception))
        for arguments in ([], ["data-check"], ["another-check", "failure"], ["data-check", "failure", "more"]):
            with self.assertRaises(SystemExit) as stopped:
                tell.main(arguments, {}, FakeGitHub(), print, NOON)
            self.assertIn("usage: tell_a_person.py data-check|reassessment|watch", str(stopped.exception))
        # A rehearsal is asked for with a file, never as a check of its own.
        with self.assertRaises(SystemExit) as stopped:
            run("rehearsal", "failure")
        self.assertIn("usage: tell_a_person.py data-check|reassessment|watch", str(stopped.exception))
        self.assertIn("or tell_a_person.py --rehearsal ops/tell.json", str(stopped.exception))

    def test_the_token_of_the_run_is_taken_under_either_name(self):
        code, _, github = run("data-check", "failure", GH_TOKEN=None, GITHUB_TOKEN=TOKEN)
        self.assertEqual(0, code)
        self.assertEqual("Bearer " + TOKEN, github.asked[0][3]["Authorization"])


class ARehearsal(unittest.TestCase):
    """The alert shown without a check that is red: asked for by pull request, with a file."""

    def setUp(self):
        import tempfile
        self.folder = tempfile.TemporaryDirectory()
        self.path = str(Path(self.folder.name) / "tell.json")

    def tearDown(self):
        self.folder.cleanup()

    def rehearse(self, request, github=None, on="on", who="an-owner", variable=None):
        Path(self.path).write_text(request if isinstance(request, str) else json.dumps(request), encoding="utf-8")
        github = github or FakeGitHub()
        said = []
        held = {"GITHUB_REPOSITORY": REPOSITORY, "GITHUB_RUN_ID": "777", "GH_TOKEN": TOKEN, "TELL_A_PERSON_WHO": who}
        if variable is not None:
            held["TELL_A_PERSON_WHO_VARIABLE"] = variable
        if on is not None:
            held["TELL_A_PERSON"] = on
        code = tell.main(["--rehearsal", self.path], held, github, said.append, NOON)
        return code, said, github

    def test_the_first_half_opens_an_issue_that_says_first_that_it_is_a_rehearsal_and_the_second_closes_it(self):
        code, said, github = self.rehearse({"outcome": "failure", "reason": "To show that the alert reaches the owner."})
        self.assertEqual(0, code)
        issue, = github.issues
        self.assertEqual("A rehearsal of the alert for a red daily check: no check is red", issue["title"])
        self.assertTrue(issue["body"].startswith("This is a rehearsal. No check is red.\n"))
        self.assertIn(f"The run of the rehearsal: {RUN}", issue["body"])
        self.assertEqual(["an-owner"], issue["assignees"])
        self.assertEqual(["REHEARSAL of the alert for a red daily check. Why: To show that the alert reaches the owner.",
                          f"TELL: the rehearsal says that a check is red. Issue {issue['number']} was opened, and assigned to the person the repository names."], said)

        code, said, _ = self.rehearse({"outcome": "success", "reason": "The second half."}, github)
        self.assertEqual(0, code)
        self.assertEqual("closed", issue["state"])
        self.assertEqual("TELL: the rehearsal says that a check is green again. 1 issue(s) closed.", said[-1])

    def test_a_rehearsal_takes_the_person_from_the_secret_alone_and_says_two_lines(self):
        """A session cannot read a secret of the repository. The log of a rehearsal is how it
        learns that the person is named: the line of the script says that the issue was assigned."""
        request = {"outcome": "failure", "reason": "x"}
        opened = "TELL: the rehearsal says that a check is red. Issue {} was opened{}"
        code, said, github = self.rehearse(request, who="an-owner")
        self.assertEqual((0, ["an-owner"]), (code, github.issues[0]["assignees"]))
        self.assertEqual(["REHEARSAL of the alert for a red daily check. Why: x",
                          opened.format(github.issues[0]["number"], ", and assigned to the person the repository names.")], said)
        # What a workflow of before 18 November 2026 gave beside the secret changes nothing, and no line speaks of it.
        code, again, github = self.rehearse(request, who="an-owner", variable="another-person")
        self.assertEqual((0, ["an-owner"], said), (code, github.issues[0]["assignees"], again))
        code, said, github = self.rehearse(request, who="", variable="an-owner")
        self.assertEqual((0, []), (code, github.issues[0]["assignees"]))
        self.assertEqual(["REHEARSAL of the alert for a red daily check. Why: x", opened.format(github.issues[0]["number"], ".")], said)
        # While the alert is off, nothing is read of who is told.
        code, said, github = self.rehearse(request, on="off", who="@no account")
        self.assertEqual((1, 2, []), (code, len(said), github.asked))

    def test_a_rehearsal_is_no_issue_of_a_check_and_a_check_is_no_issue_of_a_rehearsal(self):
        github = FakeGitHub()
        run("data-check", "failure", github)
        self.rehearse({"outcome": "failure", "reason": "x"}, github)
        self.rehearse({"outcome": "success", "reason": "x"}, github)
        self.assertEqual([(RED, "open"), ("A rehearsal of the alert for a red daily check: no check is red", "closed")],
                         [(issue["title"], issue["state"]) for issue in github.issues])
        self.assertNotIn("rehearsal", tell.CHECKS)

    def test_while_the_owner_has_not_turned_the_alert_on_a_rehearsal_says_nothing_to_anybody_and_is_red(self):
        for on in (None, "", "off", "ON", "true", "on "):
            code, said, github = self.rehearse({"outcome": "failure", "reason": "x"}, on=on)
            self.assertEqual(1, code, on)
            self.assertEqual([], github.asked)
            self.assertIn("the owner has not turned the alert on", said[-1])
            self.assertIn("this rehearsal shows nothing", said[-1])

    def test_the_request_holds_an_outcome_and_a_reason_and_nothing_else(self):
        for request, words in (("not json", "must hold one JSON object"), ([], "holds outcome and reason, and nothing else"),
                               ({"outcome": "failure"}, "holds outcome and reason, and nothing else"),
                               ({"outcome": "failure", "reason": "x", "check": "data-check"}, "holds outcome and reason, and nothing else"),
                               ({"outcome": "cancelled", "reason": "x"}, "outcome must be failure, which opens the issue of the rehearsal, or success"),
                               ({"outcome": "Failure", "reason": "x"}, "outcome must be failure"),
                               ({"outcome": "failure", "reason": " "}, "give a reason"), ({"outcome": "failure", "reason": 7}, "give a reason")):
            with self.assertRaises(SystemExit) as stopped:
                self.rehearse(request)
            self.assertIn(words, str(stopped.exception), request)
        with self.assertRaises(SystemExit) as stopped:
            tell.main(["--rehearsal", str(Path(self.folder.name) / "no-such-file.json")], {"TELL_A_PERSON": "on"}, FakeGitHub(), print, NOON)
        self.assertIn("must hold one JSON object", str(stopped.exception))


class TheWorkflows(unittest.TestCase):
    """The step that runs the script, in each workflow that the schedule starts."""

    STEP = re.compile(r"\n      - name: (Tell a person[^\n]*)\n((?:        [^\n]*\n|\n)+)")
    # How the person reaches the step: from the secret, and from nothing else.
    GIVEN = "          TELL_A_PERSON_WHO: ${{ secrets.TELL_A_PERSON_WHO }}\n"

    def step_of(self, check):
        text = (ROOT / ".github" / "workflows" / WORKFLOWS[check]).read_text(encoding="utf-8")
        found = self.STEP.findall(text + "\n")
        self.assertEqual(1, len(found), WORKFLOWS[check])
        return text, found[0][0], found[0][1]

    def test_each_workflow_the_schedule_starts_has_the_step_as_its_last(self):
        scheduled = sorted(path.name for path in (ROOT / ".github" / "workflows").glob("*.yml")
                           if re.search(r"(?m)^  schedule:", path.read_text(encoding="utf-8")))
        self.assertEqual(sorted(WORKFLOWS.values()), scheduled, "a workflow that the schedule starts and that tells nobody")
        for check in WORKFLOWS:
            text, name, body = self.step_of(check)
            self.assertEqual("Tell a person when the daily check is red, and say so when it is green again", name)
            self.assertTrue(text.rstrip().endswith(body.rstrip()), f"{WORKFLOWS[check]}: the step is the last one of the job")
            self.assertIn(f'run: python3 ops/tell_a_person.py {check} "$OUTCOME"', body)

    def test_the_step_runs_for_a_run_of_the_schedule_only_and_only_when_the_owner_turned_it_on(self):
        for check in WORKFLOWS:
            _, _, body = self.step_of(check)
            self.assertIn("        if: always() && github.event_name == 'schedule' && vars.TELL_A_PERSON == 'on'\n", body)
            self.assertIn("          OUTCOME: ${{ job.status }}\n", body)
            self.assertIn("          GH_TOKEN: ${{ github.token }}\n", body)
            self.assertIn(self.GIVEN, body)
            self.assertNotIn("continue-on-error", body)

    def test_each_of_the_three_and_the_rehearsal_may_write_an_issue_and_no_other_workflow_may(self):
        for path in sorted((ROOT / ".github" / "workflows").glob("*.yml")):
            text = path.read_text(encoding="utf-8")
            may = re.search(r"(?m)^  issues: write\b", text) is not None
            self.assertEqual(path.name in WORKFLOWS.values() or path.name == "tell.yml", may, path.name)
            self.assertNotRegex(text, r"(?m)^  (?:pull-requests|contents): write\b")

    def test_the_rehearsal_is_started_by_its_request_alone_signs_in_to_nothing_and_runs_the_script_with_the_file(self):
        text = (ROOT / ".github" / "workflows" / "tell.yml").read_text(encoding="utf-8")
        on = text[text.index("\non:\n"):text.index("\npermissions:")]
        self.assertEqual(["push"], re.findall(r"(?m)^  (\w+):", on))
        self.assertEqual(["      - 'ops/tell.json'"], [line for line in on.splitlines() if line.startswith("      - ")])
        self.assertEqual(["contents: read", "issues: write"],
                         [line.split("#")[0].strip() for line in text[text.index("\npermissions:"):text.index("\nconcurrency:")].splitlines()[2:]])
        self.assertNotIn("azure/login", text)
        self.assertNotIn("id-token", text)
        self.assertIn("          python3 ops/tell_a_person.py --rehearsal ops/tell.json\n", text)
        for line in ("          GH_TOKEN: ${{ github.token }}", "          TELL_A_PERSON: ${{ vars.TELL_A_PERSON }}"):
            self.assertIn(line + "\n", text)
        self.assertIn("          TELL_A_PERSON: ${{ vars.TELL_A_PERSON }}\n" + self.GIVEN + "        run: |\n", text)

    def test_the_person_reaches_a_step_from_the_secret_alone_and_no_workflow_gives_a_variable_of_that_name(self):
        """GitHub hides the value of a secret in the log and does not hide the value of a variable
        (GitHub Docs, Variables and Secrets, read on 18 November 2026). So the name comes from the
        secret. That line stands once in each of the four workflows that can open an alert, and
        the name of the person reaches a step in no other line and in no other workflow: a
        variable, a condition or a command would show it."""
        for path in sorted((ROOT / ".github" / "workflows").glob("*.yml")):
            text = path.read_text(encoding="utf-8")
            tells = path.name in WORKFLOWS.values() or path.name == "tell.yml"
            code = [line + "\n" for line in text.splitlines() if not line.lstrip().startswith("#")]
            self.assertEqual(self.GIVEN if tells else "", "".join(line for line in code if "TELL_A_PERSON_WHO" in line), path.name)
            self.assertEqual(1 if tells else 0, text.count(self.GIVEN), path.name)
            self.assertNotRegex(text, r"(?i)\bvars\s*(?:\.\s*|\[\s*['\"])TELL_A_PERSON_WHO", path.name)
            self.assertNotIn("TELL_A_PERSON_WHO_VARIABLE", text, path.name)
        self.assertEqual("TELL_A_PERSON_WHO", tell.WHO)

    def test_no_workflow_names_another_stored_secret_than_the_name_of_the_person_to_tell(self):
        """The pipeline holds no key: it signs in to Azure with a token of its own run. The one
        stored secret holds a name, which opens nothing. A second secret in a workflow, under
        whatever form GitHub takes it, turns this test red."""
        named = []
        for path in sorted((ROOT / ".github" / "workflows").glob("*.yml")):
            for line in path.read_text(encoding="utf-8").splitlines():
                if re.search(r"(?i)\bsecrets\b", line.split(" #")[0]) and not line.lstrip().startswith("#"):
                    named.append((path.name, line.strip()))
        self.assertEqual([(name, "TELL_A_PERSON_WHO: ${{ secrets.TELL_A_PERSON_WHO }}") for name in sorted([*WORKFLOWS.values(), "tell.yml"])],
                         named)

    def test_each_workflow_says_where_the_person_is_named_and_why(self):
        for name in [*WORKFLOWS.values(), "tell.yml"]:
            text = " ".join(line.strip().lstrip("# ") for line in (ROOT / ".github" / "workflows" / name).read_text(encoding="utf-8").splitlines())
            self.assertIn("is named in the secret TELL_A_PERSON_WHO of the repository, and in no file: GitHub hides the value of a "
                          "secret in this log, and it does not hide the value of a variable. The name reaches this step from the secret "
                          "alone: a variable of that name is given to no step.", text, name)
            self.assertNotIn("named in the variable TELL_A_PERSON_WHO", text, name)

    def test_no_file_names_the_person(self):
        for path in list((ROOT / ".github" / "workflows").glob("*.yml")) + [ROOT / "ops" / "tell_a_person.py"]:
            text = path.read_text(encoding="utf-8")
            self.assertNotRegex(text, r"(?m)TELL_A_PERSON_WHO(?:_VARIABLE)?:[ \t]*[A-Za-z0-9-]+[ \t]*$")
            self.assertNotRegex(text, r"assignees?\"?\s*[:=]\s*\[?\"[A-Za-z0-9-]+\"")


class WhatTheOwnerSets(unittest.TestCase):
    """Step 20 of infra/deploy.md is what the owner does in the settings of the repository. It makes
    the two things the workflows read, each in the place the workflows read it from: the switch
    in a variable, and the person in a secret."""

    @classmethod
    def setUpClass(cls):
        steps = (ROOT / "infra" / "deploy.md").read_text(encoding="utf-8")
        start = steps.index("\n## 20. ")
        cls.step = steps[start:steps.index("\n## ", start + 1)]
        cls.commands = [line for line in cls.step.splitlines() if line.startswith("gh ")] + re.findall(r"`(gh [^`]+)`", cls.step)

    def test_the_switch_is_a_variable_and_the_person_is_a_secret_as_the_workflows_read_them(self):
        self.assertIn("then the tab Variables, then New repository variable. Name `TELL_A_PERSON`, value `on`.", self.step)
        self.assertIn("the tab Secrets, then New repository secret. Name `TELL_A_PERSON_WHO`.", self.step)
        self.assertIn("the name alone, with no @ before it", self.step)
        self.assertNotRegex(self.step, r"(?i)new repository variable[^\n]*`TELL_A_PERSON_WHO`")
        for name in [*WORKFLOWS.values(), "tell.yml"]:
            text = (ROOT / ".github" / "workflows" / name).read_text(encoding="utf-8")
            self.assertIn("TELL_A_PERSON_WHO: ${{ secrets.TELL_A_PERSON_WHO }}", text, name)
            self.assertRegex(text, r"vars\.TELL_A_PERSON(?: == 'on'| \}\})", name)

    def test_the_commands_set_the_person_as_a_secret_that_is_asked_for_and_never_as_a_variable(self):
        self.assertEqual(["gh variable set TELL_A_PERSON --body on -R cloudagile-inc/gatehouse",
                          "gh secret set TELL_A_PERSON_WHO -R cloudagile-inc/gatehouse",
                          "gh variable list -R cloudagile-inc/gatehouse | grep TELL_A_PERSON",
                          "gh secret list -R cloudagile-inc/gatehouse | grep TELL_A_PERSON",
                          "gh variable delete TELL_A_PERSON_WHO -R cloudagile-inc/gatehouse"], self.commands)
        self.assertIn("The second line asks for the value: paste the name of the account there.", self.step)

    def test_a_repository_that_still_names_the_person_in_a_variable_is_told_that_nothing_reads_it_and_how_to_clean_up(self):
        self.assertIn("**When the name is still in a variable.**", self.step)
        part = self.step[self.step.index("**When the name is still in a variable.**"):]
        part = part[:part.index("\n\n")]
        self.assertIn("No workflow reads a variable of that name any more: the name reaches a step from the secret alone.", part)
        self.assertLess(part.lower().index("do point 2 above"), part.lower().index("delete the variable"))
        self.assertIn("Leave `TELL_A_PERSON` as it is.", part)
        self.assertIn("is assigned to nobody, whatever the variable holds", part)
        # What the step says is what the workflows and the script do.
        for path in (ROOT / ".github" / "workflows").glob("*.yml"):
            self.assertNotIn("vars.TELL_A_PERSON_WHO", path.read_text(encoding="utf-8"), path.name)
        self.assertEqual([], run("data-check", "failure", variable="an-owner")[2].issues[0]["assignees"])
        self.assertNotIn("says so in one line", self.step)

    def test_the_step_says_why_and_what_stays_as_it_is(self):
        for words in ('"By default, variables render unmasked in your build outputs"',
                      '"GitHub Actions automatically redacts the contents of all GitHub secrets that are printed to workflow logs"',
                      "read on 18 November 2026", "Delete all logs", "That is yours to decide",
                      "the issue itself shows whom it is assigned to"):
            self.assertIn(words, self.step)


if __name__ == "__main__":
    unittest.main()

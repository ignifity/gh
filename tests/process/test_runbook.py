"""Run with:  python -m unittest discover -s tests/process -v

The runbook (docs/runbook.md) against the repository.

The runbook says how the work is done here: the loop of one change, what a merge starts, what a
session never does, and what follows a block of the owner. Whoever continues the work acts on
it without the one who wrote it. A page that names a file that is gone, a workflow that starts
on another file or an option a script does not take would send that reader wrong, and nothing
would say so. So these tests hold what the page names against what is there.
"""
import re
import sys
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
RUNBOOK = ROOT / "docs" / "runbook.md"
WORKFLOWS = ROOT / ".github" / "workflows"
AN_ID = re.compile(r"[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}")


def section(text, number):
    """One section of the page, from its heading to the next of the same level."""
    start = text.index(f"\n## {number}. ")
    following = text.find("\n## ", start + 1)
    return text[start:following if following != -1 else len(text)]


def starts_on(workflow):
    """The files a merge to main must change to start a workflow, and whether a schedule starts it too."""
    text = (WORKFLOWS / workflow).read_text(encoding="utf-8")
    head = text[text.index("\non:\n"):text.index("\njobs:\n")]
    push = re.search(r"(?m)^  push:\n(?:    .*\n|\n)*", head)
    paths = re.findall(r"(?m)^      - '([^']+)'$", push.group(0)) if push else []
    return paths, bool(re.search(r"(?m)^  schedule:$", head))


class ThePage(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.text = RUNBOOK.read_text(encoding="utf-8")

    def test_the_notes_for_a_session_say_where_it_is(self):
        notes = (ROOT / "CLAUDE.md").read_text(encoding="utf-8")
        self.assertIn("docs/runbook.md", notes.split("## Rules")[0], "the first lines of CLAUDE.md name the runbook")

    def test_it_has_its_sections_in_order(self):
        self.assertEqual(re.findall(r"(?m)^## (\d+)\. ", self.text), [str(number) for number in range(14)])

    def test_every_file_it_names_is_there(self):
        named = set(re.findall(r"`((?:docs|scripts|tests|tools|ops|infra|rules|interfaces|evaluation|src|\.github)/[^`\s]+|CLAUDE\.md)`", self.text))
        self.assertGreater(len(named), 40)
        # What a name may be that is no file of today: a pattern, a place a step makes, a command with its words.
        not_yet = set()
        for name in sorted(named - not_yet):
            if any(sign in name for sign in "*<>"):
                continue
            path = name.split(",")[0]
            self.assertTrue((ROOT / path).exists(), f"the runbook names {name}, and it is not in the repository")

    def test_a_file_that_is_not_there_yet_is_one_a_step_makes(self):
        """ops/tell.json is made by the first rehearsal of the alert. When it is there, this list is empty again."""
        self.assertFalse((ROOT / "ops" / "tell.json").exists() and "ops/tell.json" not in self.text)
        self.assertIn("A pull request adds `ops/tell.json`", self.text)

    def test_each_script_it_runs_takes_the_words_it_gives_it(self):
        for script, words in (
                ("scripts/merge_when_green.py", ()),
                ("scripts/read_run_log.py", ()),
                ("scripts/wrong_versions.py", ("NOTICED", "MISSED", "NOT TRIED")),
                ("scripts/sign_in_requests.py", ('"--day"', '"--signs"', '"--by-the-code"', '"--because"', '"nobody", "pipeline", "off"')),
                ("scripts/gatehouse_process/review_marks.py", ('"--workbook"', '"--apply"', '"--approve"', '"marks"')),
                ("scripts/gatehouse_process/regrade.py", ('"--before"',))):
            self.assertIn(script, self.text)
            code = (ROOT / script).read_text(encoding="utf-8")
            for word in words:
                self.assertIn(word, code, f"{script} and {word}")
        for command in ('sign_in_requests.py nobody --day "', 'sign_in_requests.py pipeline --day "<the day>" --signs <the twelve signs>',
                        'sign_in_requests.py off --day "<the day>" --because "', "review_marks.py marks --workbook <her file> --apply",
                        "regrade.py --before origin/main", 'merge_when_green.py <number> "<title> (#<number>)"'):
            self.assertIn(command, self.text)

    def test_the_commands_of_the_tests_are_the_ones_of_the_notes_for_a_session(self):
        self.assertIn("python3 -B -m unittest discover -s tests/process", self.text)
        self.assertIn("cd tools/local/tests && dotnet run -c Release", self.text)
        self.assertTrue((ROOT / "tools" / "local" / "tests" / "Runner.cs").is_file())
        self.assertIn("python -m unittest discover -s tests/process", (ROOT / "CLAUDE.md").read_text(encoding="utf-8"))

    def test_the_closing_date_is_the_one_of_the_notes_for_a_session(self):
        notes = (ROOT / "CLAUDE.md").read_text(encoding="utf-8")
        day = re.search(r"closes (\d{1,2} \w+ 2026), 14:00 Eastern", notes).group(1)
        self.assertIn(f"The proposal closes on {day} at 14:00 Eastern.", section(self.text, 12))

    def test_it_holds_no_id_no_address_and_no_dash(self):
        self.assertEqual(AN_ID.findall(self.text), [])
        # The one address of the page is the one a commit of a session is made under, which is nobody's.
        self.assertEqual(set(re.findall(r"[\w.]+@[\w.]+\.\w+", self.text)), {"noreply@anthropic.com"})
        self.assertNotRegex(self.text, "[–—]")

    def test_it_says_what_a_session_never_does_in_the_words_of_the_rules(self):
        never = section(self.text, 4)
        for words in ("It holds no key and no secret", "It deploys nothing by hand", "It does not change App Configuration",
                      "It does not move a card past a gate", "without the owner's yes in the chat", "It does not approve the expected answers",
                      "Nothing from a client enters the repository", "It is never the owner's approval", "merged by a person and not by a session"):
            self.assertIn(words, self.text if words.startswith("merged") else never, words)


class APanelForWords(unittest.TestCase):
    """Section 13: words that people read are judged by readers who did not write them (27 November 2026)."""

    @classmethod
    def setUpClass(cls):
        cls.text = RUNBOOK.read_text(encoding="utf-8")
        cls.part = section(cls.text, 13)

    def test_the_loop_of_one_change_sends_words_to_the_panel(self):
        self.assertIn("For words that people read, the panel of section 13 as well.", section(self.text, 1))

    def test_it_has_its_seven_steps_in_order(self):
        steps = re.findall(r"(?m)^(\d)\. \*\*([^*]+)\*\*", self.part)
        self.assertEqual([number for number, _ in steps], [str(number) for number in range(1, 8)])
        expected = ("Write what must be true first", "Freeze what the judges read", "Make each judge show what it read",
                    "Give each judge a role and the rules", "A point that seems wrong is a clue",
                    "Read the whole result again", "Keep the list of what got through")
        for (_, title), words in zip(steps, expected):
            self.assertIn(words, title)

    def test_a_judge_is_not_the_writer_and_shows_what_it_read(self):
        for words in ("another model than the one that wrote the change", "none sees the reasoning of the writer",
                      "quotes the first sentence of the copy", "a machine reader",
                      "Screenshots are taken of the live page", "A screenshot from an editor says what the editor does not show"):
            self.assertIn(words, self.part, words)

    def test_what_got_through_is_written_where_the_mistakes_are(self):
        mistakes = section(self.text, 11)
        for words in ("see what the reviewer saw", "read the whole page again", "A judge first quotes the first sentence",
                      "Screenshots are of the live page, or say what the editor does not show"):
            self.assertIn(words, mistakes, words)


class WhatAMergeStarts(unittest.TestCase):
    """Section 6: the table of the files whose change starts a workflow, against the workflows."""

    @classmethod
    def setUpClass(cls):
        cls.part = section(RUNBOOK.read_text(encoding="utf-8"), 6)
        rows = re.findall(r"(?m)^\| (`[^|]+) \| ([a-z-]+) \| ", cls.part)
        cls.table = {workflow: re.findall(r"`([^`]+)`", files) for files, workflow in rows}

    def test_each_row_names_the_files_its_workflow_starts_on(self):
        self.assertGreaterEqual(len(self.table), 11)
        for workflow, files in self.table.items():
            paths, _ = starts_on(f"{workflow}.yml")
            self.assertEqual(sorted(files), sorted(paths), workflow)

    def test_every_workflow_that_a_merge_starts_has_a_row(self):
        started = {path.stem for path in WORKFLOWS.glob("*.yml") if starts_on(path.name)[0] and not path.stem.startswith("ci")}
        self.assertEqual(started, set(self.table))

    def test_the_three_checks_of_the_schedule_are_the_ones_it_names(self):
        scheduled = {path.stem for path in WORKFLOWS.glob("*.yml") if starts_on(path.name)[1]}
        self.assertEqual(scheduled, {"ops", "data-check", "reassessment"})
        self.assertIn("Three checks also start by themselves once a day: the watch of the official pages (ops), the data check, "
                      "and the check of the register.", self.part)

    def test_what_it_says_starts_nothing_starts_nothing(self):
        self.assertIn("`infra/09-intake.bicep` and every other file of `infra` but the one of the hub, `ops/*.py`, `scripts/**`, "
                      "`evaluation/**`, `tests/**` and `docs/**` start nothing.", self.part)
        every = [path for workflow in WORKFLOWS.glob("*.yml") if not workflow.stem.startswith("ci") for path in starts_on(workflow.name)[0]]
        for path in every:
            self.assertNotRegex(path, r"^(scripts|evaluation|tests|docs)/", path)
            self.assertFalse(path.startswith("ops/") and path.endswith(".py"), path)
        self.assertEqual([path for path in every if path.startswith("infra/")], ["infra/10-hub.bicep"])

    def test_the_two_expectations_of_a_request_are_ones_the_scripts_know(self):
        sys.path.insert(0, str(ROOT / "ops"))
        import run_read
        import run_reassessment
        self.assertIn('With `"expectNotOnTheList"` it reads nothing', self.part)
        self.assertIn('With `"expectSignedIn"` it is red', self.part)
        run_read.check_request({"reason": "a test", "systems": [{"workItemId": 13}], "expectNotOnTheList": True})
        run_reassessment.check_request({"snapshotId": "snap-0123456789abcdef", "mode": "preview", "reason": "a test",
                                        "expectSignedIn": "0123456789ab"})


class AfterABlockOfTheOwner(unittest.TestCase):
    """Section 9: what follows step 19 and step 20 of infra/deploy.md, against those steps and the scripts."""

    @classmethod
    def setUpClass(cls):
        cls.part = section(RUNBOOK.read_text(encoding="utf-8"), 9)
        cls.steps = (ROOT / "infra" / "deploy.md").read_text(encoding="utf-8")

    def step(self, number):
        start = self.steps.index(f"\n## {number}. ")
        return self.steps[start:self.steps.index("\n## ", start + 1)]

    def test_what_the_read_of_part_b_prints_is_what_the_step_says(self):
        said = ("`on` true, `required` true, `action` `Return401`, `outside` with the one path `/api/servicehook`, `callers` 1, "
                "`nobody` true")
        self.assertIn(said, self.part)
        self.assertIn(said, self.step(19))
        self.assertIn("`keepsTokens` false", self.part)

    def test_each_outcome_it_names_is_one_the_read_can_say(self):
        read = (ROOT / "ops" / "run_read.py").read_text(encoding="utf-8")
        for words in ("the door did not take the token", "is refused (403)", "is refused"):
            self.assertIn(words, read)
        for words in ("The door did not take the token", "The list did not hold the pipeline out", "Azure Resource Manager is itself held to the sign in",
                      "The platform does not hold the path of the service hook outside", "This is the one outcome that must not stay"):
            self.assertIn(words, self.part)

    def test_the_blocks_it_sends_the_owner_to_are_in_the_step(self):
        step = self.step(19)
        for heading in ("**The code of the door refuses, in place of the platform.**", "**The way back.**", "**B. The sign in on, with nobody on the list, and a card.**",
                        "**C. The pipeline on the list.**"):
            self.assertIn(heading, step)
        self.assertIn('the block of "the code of the door refuses"', self.part)
        self.assertIn("The way back of the step", self.part)

    def test_the_preview_says_what_the_script_of_the_register_says(self):
        register = (ROOT / "ops" / "run_reassessment.py").read_text(encoding="utf-8")
        self.assertIn("signed in: as the request expects", register)
        self.assertIn('The preview says "signed in: as the request expects".', self.part)
        self.assertIn("WEBSITE_AUTH_ENABLED", self.part)
        self.assertIn('"WEBSITE_AUTH_ENABLED"', (ROOT / "src" / "Gatehouse.Intake" / "DoorSignIn.cs").read_text(encoding="utf-8"))

    def test_the_documents_that_say_today_that_the_doors_ask_for_no_sign_in_are_there(self):
        named = re.findall(r"`((?:docs|interfaces)/[^`]+\.md)`", self.part.split("**After it is on.**")[1].split("### Step 20")[0])
        self.assertGreaterEqual(len(named), 7)
        for name in named:
            text = (ROOT / name).read_text(encoding="utf-8")
            self.assertRegex(text, r"(?i)sign in", name)

    def test_the_rehearsal_of_the_alert_is_the_one_the_script_takes(self):
        sys.path.insert(0, str(ROOT / "ops"))
        import tell_a_person
        self.assertIn('`{"outcome": "failure", "reason": "<why this rehearsal is asked for>"}`', self.part)
        self.assertIn("changes the outcome to `success`", self.part)
        code = (ROOT / "ops" / "tell_a_person.py").read_text(encoding="utf-8")
        self.assertIn('request["outcome"] not in ("failure", "success")', code)
        self.assertTrue(hasattr(tell_a_person, "load_rehearsal"))
        self.assertIn("a variable and a secret of the repository", self.step(20))
        self.assertIn("When he says that the variable and the secret are set", self.part)

    def test_what_the_log_of_a_rehearsal_shows_of_the_person_is_what_the_workflows_and_the_script_give(self):
        """A session cannot read a secret of the repository. It reads the log of a rehearsal: the
        one line GitHub lists for the step, and the lines of the script."""
        sys.path.insert(0, str(ROOT / "ops"))
        import tell_a_person
        part = self.part[self.part.index("### Step 20"):self.part.index("### Step 21")]
        rehearsal = (WORKFLOWS / "tell.yml").read_text(encoding="utf-8")
        self.assertEqual("TELL_A_PERSON_WHO", tell_a_person.WHO)
        self.assertIn("| `TELL_A_PERSON_WHO:` | Three stars | ", part)
        self.assertEqual(["| `TELL_A_PERSON_WHO:` |"], re.findall(r"\| `TELL_A_PERSON\w*:` \|", part), "the table lists the lines the step is given")
        self.assertEqual(["          TELL_A_PERSON_WHO: ${{ secrets.TELL_A_PERSON_WHO }}"],
                         [line for line in rehearsal.splitlines() if "TELL_A_PERSON_WHO" in line and not line.startswith("#")])
        self.assertIn("a variable of that name is given to no step", part)
        self.assertNotIn("only while the secret is empty", part)
        self.assertIn("assigned to the person the repository names", part)
        self.assertIn('assigned to the person the repository names."', (ROOT / "ops" / "tell_a_person.py").read_text(encoding="utf-8"))
        self.assertIn("the secret is not the name of an account", part)
        self.assertIn("the secret TELL_A_PERSON_WHO of the repository is not the name of an account of GitHub", tell_a_person.NO_ACCOUNT)
        self.assertFalse(hasattr(tell_a_person, "WHO_STILL_A_VARIABLE"), "the script reads no second name")
        self.assertIn("`ops/tell_a_person.py` reads the secret alone", part)
        self.assertIn("`docs/evidence/2026-11-17-the-alert-reaches-a-person`", part)


if __name__ == "__main__":
    unittest.main()

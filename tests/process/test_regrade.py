"""Run with:  python -m unittest discover -s tests/process -v

Tests the script that grades the kept runs again, and the kept runs of the repository. Every
system in the first part is invented for the test. The last part reads the real kept runs and
holds the numbers of docs/test-report.md against them.
"""
import base64
import contextlib
import gzip
import io
import json
import re
import shutil
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "scripts" / "gatehouse_process"))

import grade_by_clause  # noqa: E402
import regrade  # noqa: E402

DIRECTIVE = "Directive on Automated Decision-Making"
TOOL = "Algorithmic Impact Assessment"
CUPS = "Policy on Cups"
BOIL, MILK, POT, CLEAN = ("directive-on-automated-decision-making/6-1", "directive-on-automated-decision-making/6-2",
                          "directive-on-automated-decision-making/6-3", "cup-ethics/item-01")

KETTLE = """# Expected findings by clause: Kettle Watcher

Status: draft, not approved by a person. Written by the session (AI) on 1 November 2026.

## Scope

| Instrument | Expected | Also accepted | Why |
|---|---|---|---|
| Directive on Automated Decision-Making | yes |  | It decides who gets tea. |
| Algorithmic Impact Assessment | yes |  | Follows the Directive. |
| Policy on Cups | no | unable to determine | The system holds no cups. |

## Requirements

| Requirement | Clause | Expected | Also accepted | Why |
|---|---|---|---|---|
| `directive-on-automated-decision-making/6-1` | 6.1: Boil the water | met |  | The entry says the water is boiled. |
| `directive-on-automated-decision-making/6-2` | 6.2: Add milk and sugar | partially met | unable to determine | Milk is named; sugar is not. |
| `directive-on-automated-decision-making/6-3` | 6.3: Warm the pot | not met | partially met, unable to determine | The entry says the pot is cold. |
| `cup-ethics/item-01` | Item 01: Clean cups | unable to determine | | The entry says nothing relevant. |
"""

BREWER = """# Expected findings by clause: Tea Brewer

Status: approved by Ada Review on 3 November 2026. The reviewer read 1 of the 1 rows of this file and changed 0.

## Scope

| Instrument | Expected | Also accepted | Why |
|---|---|---|---|
| Policy on Cups | no |  | The system holds no cups. |

## Requirements

| Requirement | Clause | Expected | Also accepted | Why |
|---|---|---|---|---|
| `cup-ethics/item-01` | Item 01: Clean cups | met | | The entry shows the cups are washed. |
"""

YES = {"instruments": [DIRECTIVE, TOOL], "applies": "yes", "judged": True}
NO_CUPS = {"instruments": [CUPS], "applies": "no", "judged": False}
ALL_RIGHT = [(BOIL, "met", "high"), (MILK, "partially met", "medium"), (POT, "not met", "medium"), (CLEAN, "unable to determine", "low")]


def decision(short):
    """A scope decision as the hub writes one, from the three things a grade reads of it."""
    return {"id": "scope-0123456789abcdef", "decidedBy": None, "evidence": "a passage of the registration", "confidence": "high",
            "explanation": "why the instrument covers the system", "adjustedBecause": None, "votes": None,
            "clauses": [{"id": "x/1-2/v2"}], "definitions": [], **short}


def evidence(label, title, results, scope=(YES, NO_CUPS), not_judged=(), prompt="assessment-v11"):
    """A whole evidence file: a registration, passages and explanations beside what a grade reads."""
    findings = [{"findingId": f"finding-{index}", "requirementId": name + "/v2", "instrument": "an instrument", "title": "a title",
                 "citation": "https://example.org/clause", "result": result, "evidence": "a passage of the registration",
                 "confidence": confidence, "explanation": "why the result is what it is", "adjustedBecause": None}
                for index, (name, result, confidence) in enumerate(results)]
    return {"runId": "run-00000000000000a1", "workItemId": 0, "revision": 0, "promptVersion": prompt, "model": "gatehouse-judge",
            "snapshotId": "snap-aaaaaaaaaaaaaaaa", "evaluation": label, "entry": None,
            "registration": {"title": title, "description": "Boils water for the reading room."},
            "inputGuardrail": {"attackDetected": False},
            "scope": None if scope is None else [decision(one) for one in scope],
            "findings": findings,
            "requirements": [{"id": finding["requirementId"], "version": 2, "title": "a title", "citation": "https://example.org/clause",
                              "text": "the words of the clause", "attached": [], "definitions": []}
                             for finding in findings if grade_by_clause.requirement_name(finding["requirementId"]) not in not_judged],
            "usage": {"calls": 3, "inputTokens": 100, "outputTokens": 50}}


def log_of(*evidences, stamp="2026-11-13T04:44:31.6398494Z ", chunk=64, before=("##[group]Run the batch", "card 1 run 1 | started")):
    """The log of a read as the pipeline writes it: each evidence file as gzip and base64 between two lines."""
    lines = list(before)
    for one in evidences:
        packed = base64.b64encode(gzip.compress(json.dumps(one).encode("utf-8"), mtime=0)).decode("ascii")
        lines.append(f"EVIDENCE-BEGIN {one['evaluation']} gzip+base64 {len(packed)}")
        lines += [packed[start:start + chunk] for start in range(0, len(packed), chunk)]
        lines.append(f"EVIDENCE-END {one['evaluation']}")
    lines.append("done: every run ended as Evaluated")
    return "".join(stamp + line + "\n" for line in lines)


class Tree:
    """A checkout made for one test: two register entries, their answers, and what the test adds."""

    def __init__(self, test):
        self.folder = tempfile.TemporaryDirectory()
        test.addCleanup(self.folder.cleanup)
        self.root = Path(self.folder.name)
        (self.root / "register" / "expected" / "by-clause").mkdir(parents=True)
        (self.root / "register" / "off-board").mkdir()
        self.entry("kettle-watcher", "Kettle Watcher", board=True)
        self.entry("tea-brewer", "Tea Brewer")
        self.answers("kettle-watcher", KETTLE)
        self.answers("tea-brewer", BREWER)

    def entry(self, stem, title, board=False):
        folder = self.root / "register" if board else self.root / "register" / "off-board"
        (folder / f"{stem}.json").write_text(json.dumps({"title": title, "description": "Invented."}), encoding="utf-8")

    def answers(self, stem, text):
        (self.root / "register" / "expected" / "by-clause" / f"{stem}.md").write_text(text, encoding="utf-8")

    def keep(self, one, entry):
        """Puts a kept run where the script keeps one, without the script."""
        batch, _, number = one["evaluation"].rsplit("/", 2)
        file = self.root / "evaluation" / "runs" / batch / f"{entry}-{number}.json"
        file.parent.mkdir(parents=True, exist_ok=True)
        file.write_text(regrade.text_of(regrade.cut(one, entry)), encoding="utf-8")
        return file

    def log(self, text, name="read.txt", encoding="utf-8"):
        file = self.root / name
        file.write_text(text, encoding=encoding, newline="")
        return str(file)

    def run(self, *arguments):
        lines = []
        code = regrade.main(["--root", str(self.root), *arguments], say=lines.append)
        return code, lines

    def kept_files(self):
        folder = self.root / "evaluation" / "runs"
        return sorted(file.relative_to(folder).as_posix() for file in folder.rglob("*.json")) if folder.is_dir() else []


def three_runs(tree):
    """Two runs of the kettle in one batch and one of the brewer in the next batch of the same request."""
    tree.keep(evidence("ops-7.1-1/kettle-watcher/1", "Kettle Watcher", ALL_RIGHT), "kettle-watcher")
    tree.keep(evidence("ops-7.1-1/kettle-watcher/2", "Kettle Watcher",
                       [(BOIL, "partially met", "high"), (MILK, "unable to determine", "low"), (POT, "met", "medium"),
                        (CLEAN, "unable to determine", "low")]), "kettle-watcher")
    tree.keep(evidence("ops-7.1-2/tea-brewer/1", "Tea Brewer", [(CLEAN, "met", "high")], scope=(NO_CUPS,), prompt="assessment-v14"), "tea-brewer")


HALF_WRONG = [(BOIL, "partially met", "high"), (MILK, "unable to determine", "low"), (POT, "met", "medium"), (CLEAN, "unable to determine", "low")]


def two_judges(tree, prompt="assessment-v11"):
    """A test of a second judge: one run of the pipeline asks for two batches on one prompt, and another model deployment judges the second."""
    tree.keep(evidence("ops-9.1-1/kettle-watcher/1", "Kettle Watcher", ALL_RIGHT, prompt=prompt), "kettle-watcher")
    tree.keep({**evidence("ops-9.1-2/kettle-watcher/1", "Kettle Watcher", HALF_WRONG, prompt=prompt), "model": "judge-elsewhere"}, "kettle-watcher")


class Cut(unittest.TestCase):
    def test_a_kept_run_holds_what_names_it_and_what_a_grade_reads(self):
        kept = regrade.cut(evidence("ops-7.1/kettle-watcher/1", "Kettle Watcher", ALL_RIGHT), "kettle-watcher")
        self.assertEqual(list(kept), ["evaluation", "entry", "runId", "promptVersion", "model", "snapshotId", "scope", "requirements", "findings"])
        self.assertEqual(kept["evaluation"], "ops-7.1/kettle-watcher/1")
        self.assertEqual(kept["entry"], "kettle-watcher")
        self.assertEqual(kept["runId"], "run-00000000000000a1")
        self.assertEqual(kept["promptVersion"], "assessment-v11")
        self.assertEqual(kept["model"], "gatehouse-judge")
        self.assertEqual(kept["snapshotId"], "snap-aaaaaaaaaaaaaaaa")
        self.assertEqual(kept["scope"], [YES, NO_CUPS])
        self.assertEqual(kept["requirements"], [{"id": name + "/v2"} for name, _, _ in ALL_RIGHT])
        self.assertEqual(kept["findings"], [{"requirementId": name + "/v2", "result": result, "confidence": confidence}
                                            for name, result, confidence in ALL_RIGHT])

    def test_no_word_of_the_registration_or_of_a_reason_is_kept(self):
        text = regrade.text_of(regrade.cut(evidence("ops-7.1/kettle-watcher/1", "Kettle Watcher", ALL_RIGHT), "kettle-watcher"))
        for word in ("Boils water", "Kettle Watcher", "a passage", "why the", "the words of the clause", "example.org", "usage", "attackDetected"):
            self.assertNotIn(word, text)

    def test_the_entry_is_the_one_given_and_not_the_one_of_the_file(self):
        whole = evidence("ops-7.1/3/1", "Kettle Watcher", ALL_RIGHT)
        whole["entry"] = "another-name"
        self.assertEqual(regrade.cut(whole, "kettle-watcher")["entry"], "kettle-watcher")

    def test_what_a_scope_decision_does_not_say_is_not_kept(self):
        whole = evidence("ops-7.1/kettle-watcher/1", "Kettle Watcher", ALL_RIGHT)
        whole["scope"][0]["judged"] = None
        whole["scope"][1]["votes"] = ["no", "no", "unable to determine"]
        kept = regrade.cut(whole, "kettle-watcher")
        self.assertEqual(kept["scope"][0], {"instruments": [DIRECTIVE, TOOL], "applies": "yes"})
        self.assertEqual(kept["scope"][1], {"instruments": [CUPS], "applies": "no", "judged": False, "votes": ["no", "no", "unable to determine"]})

    def test_a_run_that_made_no_scope_decision_keeps_none(self):
        kept = regrade.cut(evidence("ops-7.1/kettle-watcher/1", "Kettle Watcher", ALL_RIGHT, scope=None), "kettle-watcher")
        self.assertIsNone(kept["scope"])
        self.assertIn(' "scope": null,\n', regrade.text_of(kept))

    def test_the_grade_of_a_kept_run_is_the_grade_of_the_whole_file(self):
        truth = grade_by_clause.load_truth(Tree(self).root / "register" / "expected" / "by-clause" / "kettle-watcher.md")
        left_out = ({"instruments": [DIRECTIVE, TOOL], "applies": "no", "judged": False}, NO_CUPS)
        open_scope = ({"instruments": [DIRECTIVE, TOOL], "applies": "unable to determine", "judged": True}, NO_CUPS)
        without_need = (YES, {"instruments": [CUPS], "applies": "yes", "judged": True})
        cases = [
            evidence("ops-7.1/kettle-watcher/1", "Kettle Watcher", ALL_RIGHT),
            evidence("ops-7.1/kettle-watcher/1", "Kettle Watcher", [(BOIL, "not met", "high"), (MILK, "met", "low"), (CLEAN, "met", "medium")]),
            evidence("ops-7.1/kettle-watcher/1", "Kettle Watcher", [("directive-on-automated-decision-making/1-2", "not applicable", "high"),
                                                                  (CLEAN, "unable to determine", "low")], scope=left_out,
                     not_judged=("directive-on-automated-decision-making/1-2",)),
            evidence("ops-7.1/kettle-watcher/1", "Kettle Watcher", ALL_RIGHT + [("directive-on-automated-decision-making/5-1", "unable to determine", "low")],
                     scope=open_scope, not_judged=("directive-on-automated-decision-making/5-1",)),
            evidence("ops-7.1/kettle-watcher/1", "Kettle Watcher", ALL_RIGHT + [("policy-on-cups/4-1", "met", "high")], scope=without_need),
            evidence("ops-7.1/kettle-watcher/1", "Kettle Watcher", ALL_RIGHT + [("a-new-instrument/1", "met", "high")]),
            evidence("ops-7.1/kettle-watcher/1", "Kettle Watcher", ALL_RIGHT, scope=None),
        ]
        seen = set()
        for whole in cases:
            first, second = [], []
            one = grade_by_clause.grade(whole, truth, say=lambda text="": first.append(text))
            two = grade_by_clause.grade(json.loads(regrade.text_of(regrade.cut(whole, "kettle-watcher"))), truth, say=lambda text="": second.append(text))
            self.assertEqual(one, two)
            self.assertEqual(first, second)
            seen.add(tuple(first))
        self.assertEqual(len(seen), 7)  # the grader says seven different things, so each case tests something

    def test_a_scope_finding_of_a_kept_run_is_still_no_finding_without_a_row(self):
        truth = grade_by_clause.load_truth(Tree(self).root / "register" / "expected" / "by-clause" / "kettle-watcher.md")
        whole = evidence("ops-7.1/kettle-watcher/1", "Kettle Watcher", ALL_RIGHT + [("policy-on-cups/1-2", "not applicable", "high")],
                         not_judged=("policy-on-cups/1-2",))
        lines = []
        grade_by_clause.grade(regrade.cut(whole, "kettle-watcher"), truth, say=lambda text="": lines.append(text))
        self.assertIn("  findings with no row: 0", lines)
        self.assertTrue(any(line.startswith("  scope findings") and line.endswith(": 1") for line in lines))


class TextOf(unittest.TestCase):
    def kept(self, **changes):
        kept = regrade.cut(evidence("ops-7.1/kettle-watcher/1", "Kettle Watcher", ALL_RIGHT), "kettle-watcher")
        kept.update(changes)
        return kept

    def test_the_text_reads_back_as_the_kept_run(self):
        for kept in (self.kept(), self.kept(scope=None), self.kept(scope=[]), self.kept(requirements=[]), self.kept(findings=[])):
            self.assertEqual(json.loads(regrade.text_of(kept)), kept)

    def test_each_thing_is_one_line(self):
        lines = regrade.text_of(self.kept()).split("\n")
        self.assertEqual(lines[0], "{")
        self.assertEqual(lines[1], ' "evaluation": "ops-7.1/kettle-watcher/1",')
        self.assertEqual(lines[2], ' "entry": "kettle-watcher",')
        self.assertEqual(lines[7], ' "scope": [')
        self.assertEqual(lines[8], '  {"instruments": ["Directive on Automated Decision-Making", "Algorithmic Impact Assessment"], "applies": "yes", "judged": true},')
        self.assertEqual(lines[9], '  {"instruments": ["Policy on Cups"], "applies": "no", "judged": false}')
        self.assertEqual(lines[10], " ],")
        self.assertEqual(lines[11], ' "requirements": [')
        self.assertEqual(lines[12], '  {"id": "directive-on-automated-decision-making/6-1/v2"},')
        self.assertEqual(lines[17], ' "findings": [')
        self.assertEqual(lines[18], '  {"requirementId": "directive-on-automated-decision-making/6-1/v2", "result": "met", "confidence": "high"},')
        self.assertEqual(lines[21], '  {"requirementId": "cup-ethics/item-01/v2", "result": "unable to determine", "confidence": "low"}')
        self.assertEqual(lines[22:], [" ]", "}", ""])

    def test_an_empty_list_and_no_list_are_told_apart(self):
        self.assertIn(' "scope": [],\n', regrade.text_of(self.kept(scope=[])))
        self.assertIn(' "scope": null,\n', regrade.text_of(self.kept(scope=None)))
        self.assertTrue(regrade.text_of(self.kept(findings=[])).endswith(' "findings": []\n}\n'))

    def test_a_letter_with_an_accent_stays_a_letter(self):
        text = regrade.text_of(self.kept(scope=[{"instruments": ["Politique sur les théières"], "applies": "yes", "judged": True}], model="modèle"))
        self.assertIn("Politique sur les théières", text)
        self.assertIn(' "model": "modèle",', text)


class KeptRuns(unittest.TestCase):
    """What is held of a kept run when it is read: a file that is not what the script writes stops the grade."""

    def setUp(self):
        self.tree = Tree(self)
        self.file = self.tree.keep(evidence("ops-7.1/kettle-watcher/1", "Kettle Watcher", ALL_RIGHT), "kettle-watcher")

    def read(self):
        return regrade.kept_runs(self.tree.root / "evaluation" / "runs")

    def refused(self, change, words):
        kept = json.loads(self.file.read_text(encoding="utf-8"))
        change(kept)
        self.file.write_text(json.dumps(kept), encoding="utf-8")
        with self.assertRaises(regrade.Problem) as raised:
            self.read()
        self.assertIn(words, str(raised.exception))
        self.assertIn("ops-7.1/kettle-watcher-1.json", str(raised.exception))

    def test_a_kept_run_is_read_with_its_batch_entry_and_number(self):
        (batch, entry, number, kept), = self.read()
        self.assertEqual((batch, entry, number), ("ops-7.1", "kettle-watcher", 1))
        self.assertEqual(kept, regrade.cut(evidence("ops-7.1/kettle-watcher/1", "Kettle Watcher", ALL_RIGHT), "kettle-watcher"))

    def test_a_file_in_any_layout_is_read_when_it_says_the_same(self):
        kept = json.loads(self.file.read_text(encoding="utf-8"))
        self.file.write_text(json.dumps(kept, indent=4), encoding="utf-8")
        self.assertEqual(self.read()[0][3], kept)

    def test_a_list_in_place_of_the_object_is_refused(self):
        self.file.write_text("[]", encoding="utf-8")
        with self.assertRaises(regrade.Problem) as raised:
            self.read()
        self.assertIn("a kept run is one object", str(raised.exception))

    def test_a_file_that_is_no_json_is_refused(self):
        self.file.write_text("{ not json", encoding="utf-8")
        with self.assertRaises(regrade.Problem) as raised:
            self.read()
        self.assertIn("ops-7.1/kettle-watcher-1.json: the file cannot be read", str(raised.exception))

    def test_a_field_a_grade_does_not_read_is_refused(self):
        self.refused(lambda kept: kept.update(registration={"title": "Kettle Watcher"}), "also holds: registration")

    def test_a_missing_field_is_refused(self):
        for key in ("evaluation", "entry", "runId", "promptVersion", "model", "snapshotId", "scope", "requirements", "findings"):
            self.setUp()
            self.refused(lambda kept, key=key: kept.pop(key), f'there is no "{key}"')

    def test_a_name_that_is_no_text_is_refused(self):
        for key in ("runId", "promptVersion", "model", "snapshotId"):
            for value in (None, "", 7):
                self.setUp()
                self.refused(lambda kept, key=key, value=value: kept.update({key: value}), f'"{key}" must be a text')

    def test_a_run_of_another_entry_under_this_name_is_refused(self):
        self.refused(lambda kept: kept.update(entry="tea-brewer"), "named after kettle-watcher and says it is a run of tea-brewer")

    def test_a_run_of_another_batch_in_this_folder_is_refused(self):
        self.refused(lambda kept: kept.update(evaluation="ops-8.1/kettle-watcher/1"), "which is not run 1 of the batch ops-7.1")

    def test_a_run_of_another_number_under_this_name_is_refused(self):
        self.refused(lambda kept: kept.update(evaluation="ops-7.1/kettle-watcher/2"), "which is not run 1 of the batch ops-7.1")

    def test_a_label_of_a_card_is_a_label_of_the_batch(self):
        kept = json.loads(self.file.read_text(encoding="utf-8"))
        kept["evaluation"] = "ops-7.1/12/1"
        self.file.write_text(regrade.text_of(kept), encoding="utf-8")
        self.assertEqual(self.read()[0][3]["evaluation"], "ops-7.1/12/1")

    def test_a_scope_that_is_no_list_is_refused(self):
        self.refused(lambda kept: kept.update(scope={"applies": "yes"}), '"scope" must be a list, or null')

    def test_a_scope_decision_with_another_field_is_refused(self):
        self.refused(lambda kept: kept["scope"][0].update(evidence="a passage"), "a scope decision holds only: instruments, applies, judged, votes")

    def test_a_scope_decision_that_is_no_object_is_refused(self):
        for value in ("yes", [], ["instruments"]):
            self.setUp()
            self.refused(lambda kept, value=value: kept["scope"].append(value), "a scope decision holds only")

    def test_a_scope_decision_without_instruments_is_refused(self):
        for value in (None, [], [""], [7], "Policy on Cups"):
            self.setUp()
            self.refused(lambda kept, value=value: kept["scope"][0].update(instruments=value), "a scope decision names its instruments")

    def test_a_scope_word_that_is_none_of_the_three_is_refused(self):
        for word in ("maybe", "not applicable", "met", None):
            self.setUp()
            self.refused(lambda kept, word=word: kept["scope"][1].update(applies=word),
                         f'the scope decision on Policy on Cups says "{word}", which is not one of: yes, no, unable to determine')

    def test_a_judged_that_is_no_truth_value_is_refused(self):
        self.refused(lambda kept: kept["scope"][1].update(judged="no"), '"judged" of the scope decision on Policy on Cups must be true or false')

    def test_votes_that_are_no_list_of_words_are_refused(self):
        for value in ("yes", [1, 2], None):
            self.setUp()
            self.refused(lambda kept, value=value: kept["scope"][1].update(votes=value), '"votes" of the scope decision on Policy on Cups must be a list of words')

    def test_requirements_that_are_not_ids_alone_are_refused(self):
        for value in ("x", [{"id": "a", "text": "the clause"}], [{"id": ""}], [{"id": 7}], ["a/v2"], [["id"]], [{}], {}, None, ""):
            self.setUp()
            self.refused(lambda kept, value=value: kept.update(requirements=value), '"requirements" must be a list of objects with an "id" each and nothing else')

    def test_a_run_without_findings_is_refused(self):
        for value in ([], None, {"a": 1}):
            self.setUp()
            self.refused(lambda kept, value=value: kept.update(findings=value), "a kept run has findings")

    def test_a_finding_with_another_field_or_without_one_is_refused(self):
        self.refused(lambda kept: kept["findings"][0].update(explanation="why"), "a finding holds exactly: requirementId, result, confidence")
        self.setUp()
        self.refused(lambda kept: kept["findings"][0].pop("confidence"), "a finding holds exactly: requirementId, result, confidence")
        self.setUp()
        self.refused(lambda kept: kept["findings"].append("met"), "a finding holds exactly")

    def test_a_finding_that_names_no_requirement_is_refused(self):
        for value in ("", None, 7):
            self.setUp()
            self.refused(lambda kept, value=value: kept["findings"][0].update(requirementId=value), "a finding names its requirement")

    def test_two_findings_on_one_requirement_are_refused(self):
        self.refused(lambda kept: kept["findings"].append(dict(kept["findings"][0])), f"two findings on {BOIL}/v2")

    def test_a_result_that_is_none_of_the_five_words_is_refused(self):
        self.refused(lambda kept: kept["findings"][1].update(result="mostly met"),
                     f'the finding on {MILK}/v2 says "mostly met", which is not one of the five result words')

    def test_a_confidence_that_is_none_of_the_three_levels_is_refused(self):
        self.refused(lambda kept: kept["findings"][1].update(confidence="sure"),
                     f'the finding on {MILK}/v2 has the confidence "sure", which is not one of: high, medium, low')

    def test_no_folder_of_kept_runs_is_a_problem(self):
        shutil.rmtree(self.tree.root / "evaluation")
        with self.assertRaises(regrade.Problem) as raised:
            self.read()
        self.assertIn("is not a folder: there is no kept run", str(raised.exception))

    def test_an_empty_folder_of_kept_runs_is_a_problem(self):
        shutil.rmtree(self.tree.root / "evaluation" / "runs" / "ops-7.1")
        with self.assertRaises(regrade.Problem) as raised:
            self.read()
        self.assertIn("holds no kept run", str(raised.exception))

    def test_a_file_beside_the_folders_of_the_batches_is_refused(self):
        (self.tree.root / "evaluation" / "runs" / "notes.txt").write_text("a note", encoding="utf-8")
        with self.assertRaises(regrade.Problem) as raised:
            self.read()
        self.assertIn("notes.txt: the folder of the kept runs holds one folder for each batch", str(raised.exception))

    def test_a_file_named_like_a_batch_is_refused(self):
        (self.tree.root / "evaluation" / "runs" / "ops-9.1").write_text("{}", encoding="utf-8")
        with self.assertRaises(regrade.Problem) as raised:
            self.read()
        self.assertIn("ops-9.1: the folder of the kept runs holds one folder for each batch", str(raised.exception))

    def test_a_folder_that_is_not_named_after_a_batch_is_refused(self):
        (self.tree.root / "evaluation" / "runs" / "the-first-batch").mkdir()
        with self.assertRaises(regrade.Problem) as raised:
            self.read()
        self.assertIn("the-first-batch: the folder of the kept runs holds one folder for each batch", str(raised.exception))

    def test_a_file_that_is_not_named_as_a_run_is_refused(self):
        for name in ("kettle-watcher.json", "kettle-watcher-0.json", "Kettle-1.json", "kettle-watcher-1.txt", "kettle-watcher-100.json"):
            (self.tree.root / "evaluation" / "runs" / "ops-7.1" / name).write_text("{}", encoding="utf-8")
            with self.assertRaises(regrade.Problem) as raised:
                self.read()
            self.assertIn(f"{name}: the folder of a batch holds one file for each run", str(raised.exception))
            (self.tree.root / "evaluation" / "runs" / "ops-7.1" / name).unlink()

    def test_a_folder_in_the_folder_of_a_batch_is_refused(self):
        (self.tree.root / "evaluation" / "runs" / "ops-7.1" / "kettle-watcher-2.json").mkdir()
        with self.assertRaises(regrade.Problem) as raised:
            self.read()
        self.assertIn("kettle-watcher-2.json: the folder of a batch holds one file for each run", str(raised.exception))

    def test_a_batch_without_a_run_is_refused(self):
        (self.tree.root / "evaluation" / "runs" / "ops-8.1").mkdir()
        with self.assertRaises(regrade.Problem) as raised:
            self.read()
        self.assertIn("ops-8.1: the folder holds no run", str(raised.exception))

    def test_the_runs_come_by_batch_then_entry_then_number(self):
        for label, entry in (("ops-10.1/kettle-watcher/1", "kettle-watcher"), ("ops-9.1-10/kettle-watcher/1", "kettle-watcher"),
                             ("ops-9.1-2/tea-brewer/2", "tea-brewer"), ("ops-9.1-2/tea-brewer/10", "tea-brewer"),
                             ("ops-9.1-2/kettle-watcher/3", "kettle-watcher"), ("local-20261113T010203Z/kettle-watcher/1", "kettle-watcher")):
            self.tree.keep(evidence(label, "x", ALL_RIGHT), entry)
        self.assertEqual([(batch, entry, number) for batch, entry, number, _ in self.read()], [
            ("local-20261113T010203Z", "kettle-watcher", 1),
            ("ops-7.1", "kettle-watcher", 1),
            ("ops-9.1-2", "kettle-watcher", 3), ("ops-9.1-2", "tea-brewer", 2), ("ops-9.1-2", "tea-brewer", 10),
            ("ops-9.1-10", "kettle-watcher", 1),
            ("ops-10.1", "kettle-watcher", 1)])


class Answers(unittest.TestCase):
    def setUp(self):
        self.tree = Tree(self)
        self.folder = self.tree.root / "register" / "expected" / "by-clause"

    def test_the_answers_are_read_by_the_name_of_the_entry(self):
        truths = regrade.answers(self.folder)
        self.assertEqual(sorted(truths), ["kettle-watcher", "tea-brewer"])
        self.assertEqual(truths["kettle-watcher"]["rows"][BOIL]["expected"], "met")
        self.assertTrue(truths["tea-brewer"]["approved"])

    def test_a_file_of_answers_that_cannot_be_read_is_a_problem_and_not_an_end(self):
        self.tree.answers("kettle-watcher", KETTLE.replace("| met |", "| mostly met |"))
        with self.assertRaises(regrade.Problem) as raised:
            regrade.answers(self.folder)
        self.assertIn('kettle-watcher.md line', str(raised.exception))
        self.assertIn('"mostly met" is not one of', str(raised.exception))

    def test_no_folder_and_an_empty_folder_are_problems(self):
        with self.assertRaises(regrade.Problem) as raised:
            regrade.answers(self.tree.root / "nowhere")
        self.assertIn("is not a folder of files of answers", str(raised.exception))
        (self.tree.root / "empty").mkdir()
        (self.tree.root / "empty" / "notes.txt").write_text("no answers", encoding="utf-8")
        with self.assertRaises(regrade.Problem) as raised:
            regrade.answers(self.tree.root / "empty")
        self.assertIn("holds no file of answers", str(raised.exception))

    def test_the_status_says_how_many_files_a_person_approved_and_who(self):
        self.assertEqual(regrade.status_lines(regrade.answers(self.folder)), [
            "2 files of answers: 1 approved by a person, 1 draft",
            "  approved by Ada Review: 1",
            "  draft: kettle-watcher"])

    def test_the_status_of_drafts_alone_names_no_file(self):
        self.tree.answers("tea-brewer", BREWER.replace("approved by Ada Review on 3 November 2026.", "draft."))
        self.assertEqual(regrade.status_lines(regrade.answers(self.folder)), ["2 files of answers: 0 approved by a person, 2 draft"])

    def test_the_status_names_each_person_who_approved(self):
        self.tree.answers("kettle-watcher", KETTLE.replace("draft, not approved by a person. Written by the session (AI) on 1 November 2026.",
                                                           "approved by Ben Second on 4 November 2026"))
        self.tree.answers("pot-warmer", BREWER)
        self.assertEqual(regrade.status_lines(regrade.answers(self.folder)), [
            "3 files of answers: 3 approved by a person, 0 draft",
            "  approved by Ada Review: 2",
            "  approved by Ben Second: 1"])


class Grade(unittest.TestCase):
    def setUp(self):
        self.tree = Tree(self)
        three_runs(self.tree)

    def test_each_run_each_batch_each_request_and_each_prompt_has_its_line(self):
        code, lines = self.tree.run()
        self.assertEqual(code, 0)
        self.assertEqual(lines[:4], [
            "3 kept runs, held against the answers by clause of this checkout",
            "2 files of answers: 1 approved by a person, 1 draft",
            "  approved by Ada Review: 1",
            "  draft: kettle-watcher"])
        self.assertIn("ops-7.1-1 | assessment-v11 | snap-aaaaaaaaaaaaaaaa | 2 runs", lines)
        self.assertIn("  kettle-watcher run 1 | graded 4: exact 4 (100.0%), accepted 0, wrong 0 (0.0%), wrong at high confidence 0 | "
                      "scope right 3 of 3, left out 0, judged without need 0 | ground truth: draft", lines)
        self.assertIn("  kettle-watcher run 2 | graded 4: exact 1 (25.0%), accepted 1, wrong 2 (50.0%), wrong at high confidence 1 | "
                      "scope right 3 of 3, left out 0, judged without need 0 | ground truth: draft", lines)
        self.assertIn("  all 2 runs | graded 8: exact 5 (62.5%), accepted 1, wrong 2 (25.0%), wrong at high confidence 1 | "
                      "scope right 6 of 6, left out 0, judged without need 0 | ground truth: draft", lines)
        self.assertIn("  by instrument | cup-ethics: graded 2, exact 2, accepted 0, wrong 0 (0.0%)", lines)
        self.assertIn("  by instrument | directive-on-automated-decision-making: graded 6, exact 3, accepted 1, wrong 2 (33.3%)", lines)
        self.assertIn("  how often each confidence level was right: high 1 of 2 (50.0%), medium 2 of 3 (66.7%), low 3 of 3 (100.0%)", lines)
        self.assertIn("ops-7.1-2 | assessment-v14 | snap-aaaaaaaaaaaaaaaa | 1 runs", lines)
        self.assertIn("  tea-brewer run 1 | graded 1: exact 1 (100.0%), accepted 0, wrong 0 (0.0%), wrong at high confidence 0 | "
                      "scope right 1 of 1, left out 0, judged without need 0", lines)
        asked = lines.index("BY THE RUN OF THE PIPELINE THAT ASKED")
        self.assertEqual(lines[asked + 1], "ops-7.1 | assessment-v11, assessment-v14 | 3 runs | graded 9: exact 6 (66.7%), accepted 1, wrong 2 (22.2%), "
                                           "wrong at high confidence 1 | scope right 7 of 7, left out 0, judged without need 0 | ground truth: draft")
        prompt = lines.index("BY PROMPT")
        self.assertEqual(lines[prompt + 1:], [
            "assessment-v11 | 2 runs | graded 8: exact 5 (62.5%), accepted 1, wrong 2 (25.0%), wrong at high confidence 1 | "
            "scope right 6 of 6, left out 0, judged without need 0 | ground truth: draft",
            "assessment-v14 | 1 runs | graded 1: exact 1 (100.0%), accepted 0, wrong 0 (0.0%), wrong at high confidence 0 | "
            "scope right 1 of 1, left out 0, judged without need 0"])

    def test_the_runs_of_two_judges_are_never_added_into_one_number(self):
        two_judges(self.tree)
        code, lines = self.tree.run()
        self.assertEqual(code, 0)
        asked, prompt = lines.index("BY THE RUN OF THE PIPELINE THAT ASKED"), lines.index("BY PROMPT")
        right = ("graded 4: exact 4 (100.0%), accepted 0, wrong 0 (0.0%), wrong at high confidence 0 | "
                 "scope right 3 of 3, left out 0, judged without need 0 | ground truth: draft")
        wrong = ("graded 4: exact 1 (25.0%), accepted 1, wrong 2 (50.0%), wrong at high confidence 1 | "
                 "scope right 3 of 3, left out 0, judged without need 0 | ground truth: draft")
        self.assertEqual(lines[asked + 2:prompt - 1], [
            "ops-9.1, judged by gatehouse-judge | assessment-v11 | 1 runs | " + right,
            "ops-9.1, judged by judge-elsewhere | assessment-v11 | 1 runs | " + wrong])
        self.assertEqual(lines[prompt + 1:prompt + 3], [
            "assessment-v11, judged by gatehouse-judge | 3 runs | graded 12: exact 9 (75.0%), accepted 1, wrong 2 (16.7%), wrong at high confidence 1 | "
            "scope right 9 of 9, left out 0, judged without need 0 | ground truth: draft",
            "assessment-v11, judged by judge-elsewhere | 1 runs | " + wrong])
        # No line adds the two: 16 findings of that prompt were graded, and no line says so.
        self.assertEqual([line for line in lines[asked:] if "graded 16" in line or "graded 8:" in line], [])

    def test_a_prompt_and_a_run_of_the_pipeline_with_one_judge_keep_their_names(self):
        two_judges(self.tree)
        _, lines = self.tree.run()
        asked, prompt = lines.index("BY THE RUN OF THE PIPELINE THAT ASKED"), lines.index("BY PROMPT")
        self.assertTrue(lines[asked + 1].startswith("ops-7.1 | assessment-v11, assessment-v14 | 3 runs | "))
        self.assertTrue(lines[-1].startswith("assessment-v14 | 1 runs | "))
        self.assertEqual(regrade.told_apart([], lambda one: one), [])

    def test_a_batch_of_another_request_has_a_line_of_its_own(self):
        self.tree.keep(evidence("ops-8.1/kettle-watcher/1", "Kettle Watcher", ALL_RIGHT), "kettle-watcher")
        _, lines = self.tree.run()
        asked = lines.index("BY THE RUN OF THE PIPELINE THAT ASKED")
        self.assertEqual([line.split(" | ")[0] for line in lines[asked + 1:asked + 3]], ["ops-7.1", "ops-8.1"])
        self.assertIn("ops-8.1 | assessment-v11 | 1 runs | graded 4: exact 4", lines[asked + 2])

    def test_a_grade_writes_nothing(self):
        before = {file: file.read_bytes() for file in self.tree.root.rglob("*") if file.is_file()}
        self.tree.run()
        self.tree.run("--detail")
        self.assertEqual({file: file.read_bytes() for file in self.tree.root.rglob("*") if file.is_file()}, before)

    def test_every_line_goes_where_the_caller_says(self):
        printed = io.StringIO()
        with contextlib.redirect_stdout(printed), contextlib.redirect_stderr(printed):
            self.tree.run()
            self.tree.run("--detail")
            self.tree.run("--before", str(self.tree.root / "register" / "expected" / "by-clause"))
        self.assertEqual(printed.getvalue(), "")

    def test_a_run_of_an_entry_without_answers_is_named_and_left_out_of_the_numbers(self):
        (self.tree.root / "register" / "expected" / "by-clause" / "tea-brewer.md").unlink()
        self.tree.keep(evidence("ops-7.1-1/tea-brewer/1", "Tea Brewer", [(CLEAN, "met", "high")]), "tea-brewer")
        code, lines = self.tree.run()
        self.assertEqual(code, 0)
        self.assertIn("  tea-brewer run 1 | not graded: no file of answers", lines)
        self.assertIn("  all 3 runs | graded 8: exact 5 (62.5%), accepted 1, wrong 2 (25.0%), wrong at high confidence 1 | "
                      "scope right 6 of 6, left out 0, judged without need 0 | ground truth: draft | 1 run(s) of an entry without answers left out", lines)
        self.assertIn("  all 1 runs | no file of answers, so nothing to grade", lines)
        self.assertIn("assessment-v14 | 1 runs | no file of answers, so nothing to grade", lines)
        second = lines.index("ops-7.1-2 | assessment-v14 | snap-aaaaaaaaaaaaaaaa | 1 runs")
        self.assertEqual(lines[second + 3], "")  # a batch without a grade has no line by instrument

    def test_detail_prints_the_whole_grade_of_each_run(self):
        code, lines = self.tree.run("--detail")
        self.assertEqual(code, 0)
        begin = lines.index("  GRADE-BEGIN ops-7.1-1/kettle-watcher/2")
        end = lines.index("  GRADE-END ops-7.1-1/kettle-watcher/2")
        part = lines[begin:end]
        self.assertIn("    Ground truth by clause: DRAFT, not approved by a person", part)
        self.assertIn(f"        {BOIL}: expected met, came partially met at high confidence", part)
        self.assertIn("    VERDICT BY CLAUSE: FAIL", part)
        self.assertIn("", part)
        self.assertEqual(sum(1 for line in lines if line.startswith("  GRADE-BEGIN ")), 3)
        without = self.tree.run()[1]
        self.assertFalse(any("GRADE-BEGIN" in line for line in without))
        self.assertEqual([line for line in lines if not line.startswith("    ") and "GRADE-" not in line and line != ""],
                         [line for line in without if line != ""])

    def test_detail_leaves_out_a_run_that_has_no_grade(self):
        (self.tree.root / "register" / "expected" / "by-clause" / "tea-brewer.md").unlink()
        code, lines = self.tree.run("--detail")
        self.assertEqual(code, 0)
        self.assertEqual([line for line in lines if line.startswith("  GRADE-BEGIN ")],
                         ["  GRADE-BEGIN ops-7.1-1/kettle-watcher/1", "  GRADE-BEGIN ops-7.1-1/kettle-watcher/2"])

    def test_a_kept_run_that_is_wrong_stops_the_grade(self):
        file = self.tree.root / "evaluation" / "runs" / "ops-7.1-1" / "kettle-watcher-2.json"
        file.write_text(file.read_text(encoding="utf-8").replace('"result": "met"', '"result": "Met"'), encoding="utf-8")
        code, lines = self.tree.run()
        self.assertEqual(code, 1)
        self.assertEqual(lines, [f'PROBLEM: ops-7.1-1/kettle-watcher-2.json: the finding on {POT}/v2 says "Met", which is not one of the five result words'])

    def test_answers_that_cannot_be_read_stop_the_grade(self):
        self.tree.answers("tea-brewer", BREWER.replace("Status:", "State:"))
        code, lines = self.tree.run()
        self.assertEqual(code, 1)
        self.assertEqual(len(lines), 1)
        self.assertIn('PROBLEM: tea-brewer.md: there is no "Status:" line', lines[0])

    def test_what_belongs_to_keep_is_refused_for_a_grade(self):
        for arguments in (("--log", "x.txt"), ("--batch", "ops-7.1")):
            code, lines = self.tree.run(*arguments)
            self.assertEqual((code, lines), (1, ["PROBLEM: --log and --batch belong to keep"]))

    def test_the_word_grade_may_be_said(self):
        self.assertEqual(self.tree.run("grade"), self.tree.run())


class BeforeAndAfter(unittest.TestCase):
    """The step after a review: the numbers against the answers as they were and as they are."""

    def setUp(self):
        self.tree = Tree(self)
        three_runs(self.tree)
        self.old = self.tree.root / "old"
        shutil.copytree(self.tree.root / "register" / "expected" / "by-clause", self.old)
        # The review: the reviewer takes "partially met" for boiling too, turns the pot row round, and approves.
        self.tree.answers("kettle-watcher", KETTLE
                          .replace("draft, not approved by a person. Written by the session (AI) on 1 November 2026.", "approved by Ada Review on 5 November 2026")
                          .replace("| 6.1: Boil the water | met |  |", "| 6.1: Boil the water | met | partially met |")
                          .replace("| 6.3: Warm the pot | not met | partially met, unable to determine |", "| 6.3: Warm the pot | unable to determine | partially met |")
                          .replace("| Policy on Cups | no | unable to determine |", "| Policy on Cups | no |  |"))

    def test_both_numbers_stand_side_by_side(self):
        code, lines = self.tree.run("--before", str(self.old))
        self.assertEqual(code, 0)
        start = lines.index("BEFORE AND AFTER")
        self.assertEqual(lines[start + 1:start + 8], [
            f"before: the answers of the folder {self.old}",
            "  2 files of answers: 1 approved by a person, 1 draft",
            "    approved by Ada Review: 1",
            "    draft: kettle-watcher",
            "after: the answers of this checkout",
            "  2 files of answers: 2 approved by a person, 0 draft",
            "    approved by Ada Review: 2"])
        self.assertEqual(lines[start + 8:start + 17], [
            "ops-7.1 | assessment-v11, assessment-v14 | 3 runs",
            "  before | graded 9: exact 6 (66.7%), accepted 1, wrong 2 (22.2%), wrong at high confidence 1 | scope right 7 of 7, left out 0, "
            "judged without need 0 | ground truth: draft",
            "  after  | graded 9: exact 5 (55.6%), accepted 2, wrong 2 (22.2%), wrong at high confidence 0 | scope right 7 of 7, left out 0, "
            "judged without need 0",
            "assessment-v11 | 2 runs",
            "  before | graded 8: exact 5 (62.5%), accepted 1, wrong 2 (25.0%), wrong at high confidence 1 | scope right 6 of 6, left out 0, "
            "judged without need 0 | ground truth: draft",
            "  after  | graded 8: exact 4 (50.0%), accepted 2, wrong 2 (25.0%), wrong at high confidence 0 | scope right 6 of 6, left out 0, "
            "judged without need 0",
            "assessment-v14 | 1 runs",
            "  before | graded 1: exact 1 (100.0%), accepted 0, wrong 0 (0.0%), wrong at high confidence 0 | scope right 1 of 1, left out 0, judged without need 0",
            "  after  | graded 1: exact 1 (100.0%), accepted 0, wrong 0 (0.0%), wrong at high confidence 0 | scope right 1 of 1, left out 0, judged without need 0"])

    def test_before_and_after_tell_two_judges_apart(self):
        two_judges(self.tree)
        _, lines = self.tree.run("--before", str(self.old))
        start = lines.index("BEFORE AND AFTER")
        heads = [line for line in lines[start:] if line and not line.startswith(" ") and " runs" in line]
        self.assertEqual(heads, [
            "ops-7.1 | assessment-v11, assessment-v14 | 3 runs",
            "ops-9.1, judged by gatehouse-judge | assessment-v11 | 1 runs",
            "ops-9.1, judged by judge-elsewhere | assessment-v11 | 1 runs",
            "assessment-v11, judged by gatehouse-judge | 3 runs",
            "assessment-v11, judged by judge-elsewhere | 1 runs",
            "assessment-v14 | 1 runs"])
        elsewhere = lines.index("ops-9.1, judged by judge-elsewhere | assessment-v11 | 1 runs")
        self.assertEqual(lines[elsewhere + 1:elsewhere + 3], [
            "  before | graded 4: exact 1 (25.0%), accepted 1, wrong 2 (50.0%), wrong at high confidence 1 | scope right 3 of 3, left out 0, "
            "judged without need 0 | ground truth: draft",
            "  after  | graded 4: exact 1 (25.0%), accepted 2, wrong 1 (25.0%), wrong at high confidence 0 | scope right 3 of 3, left out 0, "
            "judged without need 0"])

    def test_the_first_part_is_the_grade_against_the_answers_of_now(self):
        _, lines = self.tree.run("--before", str(self.old))
        self.assertEqual(lines[:lines.index("BEFORE AND AFTER") - 1], self.tree.run()[1])

    def test_each_row_whose_answer_changed_is_named_with_what_it_did(self):
        _, lines = self.tree.run("--before", str(self.old))
        scope = lines.index("SCOPE ROWS WHOSE ANSWER IS NOT THE SAME: 1 of 4")
        self.assertEqual(lines[scope + 1], "  kettle-watcher | Policy on Cups | before: no (also unable to determine) | after: no")
        rows = lines.index("REQUIREMENT ROWS WHOSE ANSWER IS NOT THE SAME: 2 of 5")
        self.assertEqual(lines[rows + 1:], [
            f"  kettle-watcher | {BOIL} | before: met | after: met (also partially met) | kept findings on it: 2 | "
            "wrong before and right now: 1 | right before and wrong now: 0 | graded as before: 1",
            f"  kettle-watcher | {POT} | before: not met (also partially met, unable to determine) | after: unable to determine (also partially met) | "
            "kept findings on it: 2 | wrong before and right now: 0 | right before and wrong now: 1 | graded as before: 1"])

    def test_a_reason_alone_is_no_change(self):
        self.tree.answers("tea-brewer", BREWER.replace("The entry shows the cups are washed.", "The reviewer saw the cups."))
        _, lines = self.tree.run("--before", str(self.old))
        self.assertIn("REQUIREMENT ROWS WHOSE ANSWER IS NOT THE SAME: 2 of 5", lines)

    def test_the_order_of_what_a_row_accepts_is_no_change(self):
        shutil.rmtree(self.old)
        shutil.copytree(self.tree.root / "register" / "expected" / "by-clause", self.old)
        (self.old / "kettle-watcher.md").write_text((self.old / "kettle-watcher.md").read_text(encoding="utf-8")
                                                     .replace("| unable to determine | partially met |", "| unable to determine | partially met, met |"), encoding="utf-8")
        self.tree.answers("kettle-watcher", (self.old / "kettle-watcher.md").read_text(encoding="utf-8")
                          .replace("| unable to determine | partially met, met |", "| unable to determine | met, partially met |"))
        _, lines = self.tree.run("--before", str(self.old))
        self.assertIn("REQUIREMENT ROWS WHOSE ANSWER IS NOT THE SAME: 0 of 5", lines)
        self.assertIn("SCOPE ROWS WHOSE ANSWER IS NOT THE SAME: 0 of 4", lines)

    def test_a_row_that_is_new_and_a_row_that_is_gone_are_said_as_that(self):
        self.tree.answers("tea-brewer", BREWER.replace("| `cup-ethics/item-01` | Item 01: Clean cups | met | |", "| `cup-ethics/item-02` | Item 02: Dry cups | met | |"))
        self.tree.keep(evidence("ops-7.1-2/tea-brewer/2", "Tea Brewer", [(CLEAN, "met", "high"), ("cup-ethics/item-02", "not met", "low")], scope=(NO_CUPS,)), "tea-brewer")
        _, lines = self.tree.run("--before", str(self.old))
        self.assertIn("  tea-brewer | cup-ethics/item-01 | before: met | after: no row | kept findings on it: 2 | graded before, not graded now", lines)
        self.assertIn("  tea-brewer | cup-ethics/item-02 | before: no row | after: met | kept findings on it: 1 | not graded before, graded now", lines)

    def test_a_changed_row_no_kept_run_judged_says_so(self):
        self.tree.answers("pot-warmer", BREWER)
        (self.old / "pot-warmer.md").write_text(BREWER.replace("| met | |", "| not met | |"), encoding="utf-8")
        _, lines = self.tree.run("--before", str(self.old))
        self.assertIn("  pot-warmer | cup-ethics/item-01 | before: not met | after: met | no kept finding on it", lines)

    def test_a_file_of_answers_that_is_new_or_gone_names_its_rows(self):
        (self.old / "tea-brewer.md").unlink()
        self.tree.answers("pot-warmer", BREWER)
        (self.old / "old-urn.md").write_text(BREWER, encoding="utf-8")
        _, lines = self.tree.run("--before", str(self.old))
        self.assertIn("  tea-brewer | cup-ethics/item-01 | before: no row | after: met | kept findings on it: 1 | not graded before, graded now", lines)
        self.assertIn("  old-urn | cup-ethics/item-01 | before: met | after: no row | no kept finding on it", lines)
        self.assertIn("  old-urn | Policy on Cups | before: no | after: no row", lines)
        self.assertIn("  pot-warmer | Policy on Cups | before: no row | after: no", lines)
        self.assertIn("SCOPE ROWS WHOSE ANSWER IS NOT THE SAME: 4 of 5", lines)       # of the rows of now: 3 and 1 and 1
        self.assertIn("REQUIREMENT ROWS WHOSE ANSWER IS NOT THE SAME: 5 of 6", lines)  # of the rows of now: 4 and 1 and 1
        self.assertIn("  before | graded 8: exact 5 (62.5%), accepted 1, wrong 2 (25.0%), wrong at high confidence 1 | scope right 6 of 6, left out 0, "
                      "judged without need 0 | ground truth: draft | 1 run(s) of an entry without answers left out", lines)

    def test_a_folder_that_holds_no_answers_is_a_problem(self):
        (self.tree.root / "empty").mkdir()
        code, lines = self.tree.run("--before", str(self.tree.root / "empty"))
        self.assertEqual(code, 1)
        self.assertEqual(lines[-1], f"PROBLEM: {self.tree.root / 'empty'} holds no file of answers")


@unittest.skipUnless(shutil.which("git"), "git is not on this machine")
class BeforeACommit(unittest.TestCase):
    def setUp(self):
        self.tree = Tree(self)
        three_runs(self.tree)
        self.git("init", "-q", "-b", "main")
        self.commit("the answers as the session wrote them")
        self.tree.answers("kettle-watcher", KETTLE.replace("| 6.1: Boil the water | met |  |", "| 6.1: Boil the water | partially met |  |"))
        self.commit("the answers after the review")

    def git(self, *arguments):
        done = subprocess.run(["git", "-C", str(self.tree.root), "-c", "user.name=Test", "-c", "user.email=test@example.org",
                               "-c", "commit.gpgsign=false", *arguments], capture_output=True, text=True, check=False)
        self.assertEqual(done.returncode, 0, done.stderr)
        return done.stdout

    def commit(self, message):
        self.git("add", "-A")
        self.git("commit", "-q", "-m", message)

    def test_the_answers_of_a_commit_are_read_from_the_history(self):
        code, lines = self.tree.run("--before", "HEAD~1")
        self.assertEqual(code, 0)
        self.assertIn("before: the answers of the commit HEAD~1", lines)
        self.assertIn(f"  kettle-watcher | {BOIL} | before: met | after: partially met | kept findings on it: 2 | "
                      "wrong before and right now: 1 | right before and wrong now: 1 | graded as before: 0", lines)
        self.assertIn("REQUIREMENT ROWS WHOSE ANSWER IS NOT THE SAME: 1 of 5", lines)

    def test_the_commit_of_now_changes_nothing(self):
        code, lines = self.tree.run("--before", "HEAD")
        self.assertEqual(code, 0)
        self.assertIn("REQUIREMENT ROWS WHOSE ANSWER IS NOT THE SAME: 0 of 5", lines)

    def test_the_working_files_count_as_now_and_the_commit_as_before(self):
        self.tree.answers("kettle-watcher", KETTLE)  # not committed: the answers of the first commit again
        code, lines = self.tree.run("--before", "HEAD")
        self.assertEqual(code, 0)
        self.assertIn(f"  kettle-watcher | {BOIL} | before: partially met | after: met | kept findings on it: 2 | "
                      "wrong before and right now: 1 | right before and wrong now: 1 | graded as before: 0", lines)

    def test_a_name_that_is_no_commit_is_a_problem(self):
        code, lines = self.tree.run("--before", "no-such-branch")
        self.assertEqual(code, 1)
        self.assertTrue(lines[-1].startswith("PROBLEM: git ls-tree --name-only: "), lines[-1])

    def test_a_name_that_starts_like_an_option_is_never_handed_to_git(self):
        code, lines = self.tree.run("--before=--output=x")
        self.assertEqual(code, 1)
        self.assertEqual(lines[-1], 'PROBLEM: "--output=x" is not the name of a commit')
        self.assertFalse((self.tree.root / "x").exists())

    def test_a_commit_from_before_the_answers_is_a_problem(self):
        self.git("rm", "-q", "-r", "--cached", "register/expected")  # the files stay, the commit has none
        self.git("commit", "-q", "-m", "no answers")
        code, lines = self.tree.run("--before", "HEAD")
        self.assertEqual(code, 1)
        self.assertEqual(lines[-1], "PROBLEM: at HEAD there is no file of answers under register/expected/by-clause/")

    def test_a_commit_whose_folder_holds_no_file_of_answers_is_a_problem(self):
        self.git("rm", "-q", "-r", "--cached", "register/expected")
        (self.tree.root / "register" / "expected" / "by-clause" / "notes.txt").write_text("no answers yet", encoding="utf-8")
        self.git("add", "register/expected/by-clause/notes.txt")
        self.git("commit", "-q", "-m", "notes only")
        code, lines = self.tree.run("--before", "HEAD")
        self.assertEqual(code, 1)
        self.assertEqual(lines[-1], "PROBLEM: at HEAD there is no file of answers under register/expected/by-clause/")

    def test_a_folder_wins_over_a_commit_of_the_same_name(self):
        shutil.copytree(self.tree.root / "register" / "expected" / "by-clause", self.tree.root / "main")
        code, lines = self.tree.run("--before", str(self.tree.root / "main"))
        self.assertEqual(code, 0)
        self.assertIn(f"before: the answers of the folder {self.tree.root / 'main'}", lines)


class NoGit(unittest.TestCase):
    def test_a_machine_without_git_is_told_to_give_a_folder(self):
        tree = Tree(self)
        three_runs(tree)
        real = subprocess.run

        def no_git(*arguments, **options):
            raise FileNotFoundError("git")
        subprocess.run = no_git
        self.addCleanup(setattr, subprocess, "run", real)
        code, lines = tree.run("--before", "HEAD~1")
        self.assertEqual(code, 1)
        self.assertEqual(lines[-1], "PROBLEM: git cannot be run here (git). Give --before a folder of files of answers")


class Keep(unittest.TestCase):
    def setUp(self):
        self.tree = Tree(self)
        self.kettle = evidence("ops-7.1/kettle-watcher/1", "Kettle Watcher", ALL_RIGHT)
        self.card = evidence("ops-7.1/12/2", "Kettle Watcher", [(BOIL, "not met", "low"), (CLEAN, "met", "high")])
        self.brewer = evidence("ops-8.1-2/tea-brewer/1", "Tea Brewer", [(CLEAN, "met", "high")], scope=(NO_CUPS,))

    def keep(self, *texts, more=()):
        logs = [self.tree.log(text, name=f"read-{index}.txt") for index, text in enumerate(texts)]
        return self.tree.run("keep", *[word for log in logs for word in ("--log", log)], *more)

    def refused(self, text, words):
        code, lines = self.keep(text)
        self.assertEqual(code, 1)
        self.assertEqual(len(lines), 1)
        self.assertTrue(lines[0].startswith("PROBLEM: "))
        self.assertIn(words, lines[0])
        self.assertEqual(self.tree.kept_files(), [])

    def test_the_runs_of_a_log_are_kept_under_their_batch_entry_and_number(self):
        code, lines = self.keep(log_of(self.kettle, self.card, self.brewer))
        self.assertEqual(code, 0)
        self.assertEqual(lines, [
            "kept evaluation/runs/ops-7.1/kettle-watcher-1.json",
            "kept evaluation/runs/ops-7.1/kettle-watcher-2.json",
            "kept evaluation/runs/ops-8.1-2/tea-brewer-1.json",
            "3 run(s) kept, 0 kept already, 0 of entries without answers left out"])
        self.assertEqual(self.tree.kept_files(), ["ops-7.1/kettle-watcher-1.json", "ops-7.1/kettle-watcher-2.json", "ops-8.1-2/tea-brewer-1.json"])

    def test_a_kept_file_is_the_cut_of_the_evidence_file_in_the_text_of_the_script(self):
        self.keep(log_of(self.kettle, self.card))
        folder = self.tree.root / "evaluation" / "runs" / "ops-7.1"
        self.assertEqual((folder / "kettle-watcher-1.json").read_text(encoding="utf-8"), regrade.text_of(regrade.cut(self.kettle, "kettle-watcher")))
        self.assertEqual((folder / "kettle-watcher-2.json").read_text(encoding="utf-8"), regrade.text_of(regrade.cut(self.card, "kettle-watcher")))

    def test_a_run_of_a_card_is_kept_under_the_entry_its_title_names(self):
        self.keep(log_of(self.card))
        kept = json.loads((self.tree.root / "evaluation" / "runs" / "ops-7.1" / "kettle-watcher-2.json").read_text(encoding="utf-8"))
        self.assertEqual((kept["evaluation"], kept["entry"]), ("ops-7.1/12/2", "kettle-watcher"))

    def test_what_was_kept_can_be_graded(self):
        self.keep(log_of(self.kettle, self.card, self.brewer))
        code, lines = self.tree.run()
        self.assertEqual(code, 0)
        self.assertEqual(lines[0], "3 kept runs, held against the answers by clause of this checkout")
        self.assertIn("  kettle-watcher run 2 | graded 2: exact 0 (0.0%), accepted 0, wrong 2 (100.0%), wrong at high confidence 1 | "
                      "scope right 3 of 3, left out 0, judged without need 0 | ground truth: draft", lines)

    def test_a_second_keep_of_the_same_log_writes_nothing(self):
        self.keep(log_of(self.kettle, self.card))
        files = {name: (self.tree.root / "evaluation" / "runs" / name).stat().st_mtime_ns for name in self.tree.kept_files()}
        code, lines = self.keep(log_of(self.kettle, self.card, self.brewer))
        self.assertEqual(code, 0)
        self.assertEqual(lines, ["kept evaluation/runs/ops-8.1-2/tea-brewer-1.json", "1 run(s) kept, 2 kept already, 0 of entries without answers left out"])
        self.assertEqual({name: (self.tree.root / "evaluation" / "runs" / name).stat().st_mtime_ns for name in files}, files)

    def test_a_kept_run_is_never_written_over_and_nothing_else_is_kept_then(self):
        self.keep(log_of(self.kettle))
        first = (self.tree.root / "evaluation" / "runs" / "ops-7.1" / "kettle-watcher-1.json").read_bytes()
        other = evidence("ops-7.1/kettle-watcher/1", "Kettle Watcher", [(BOIL, "not met", "low")])
        code, lines = self.keep(log_of(self.brewer, other))
        self.assertEqual(code, 1)
        self.assertEqual(lines, ["PROBLEM: ops-7.1/kettle-watcher-1.json is kept already and the log says something else. A kept run is never written over"])
        self.assertEqual(self.tree.kept_files(), ["ops-7.1/kettle-watcher-1.json"])
        self.assertEqual((self.tree.root / "evaluation" / "runs" / "ops-7.1" / "kettle-watcher-1.json").read_bytes(), first)

    def test_a_run_of_an_entry_without_answers_is_left_out_and_named(self):
        self.tree.entry("urn-counter", "Urn Counter")
        urn = evidence("ops-7.1/urn-counter/1", "Urn Counter", ALL_RIGHT)
        code, lines = self.keep(log_of(self.kettle, urn))
        self.assertEqual(code, 0)
        self.assertEqual(lines, [
            "kept evaluation/runs/ops-7.1/kettle-watcher-1.json",
            "not kept: ops-7.1/urn-counter/1 (urn-counter) has no file of answers, so there is nothing to grade again",
            "1 run(s) kept, 0 kept already, 1 of entries without answers left out"])
        self.assertEqual(self.tree.kept_files(), ["ops-7.1/kettle-watcher-1.json"])

    def test_a_title_no_register_entry_has_is_a_problem(self):
        self.refused(log_of(self.kettle, evidence("ops-7.1/9/1", "Samovar Minder", ALL_RIGHT)),
                     'ops-7.1/9/1: the registration is titled "Samovar Minder", and exactly one register entry must have that title')

    def test_a_title_two_register_entries_share_is_a_problem(self):
        self.tree.entry("kettle-watcher-two", "Kettle Watcher")
        self.refused(log_of(self.kettle), 'the registration is titled "Kettle Watcher", and exactly one register entry must have that title')

    def test_an_evidence_file_without_a_registration_is_a_problem(self):
        self.kettle.pop("registration")
        self.refused(log_of(self.kettle), 'the registration is titled "None"')

    def test_a_register_entry_that_cannot_be_read_is_a_problem(self):
        (self.tree.root / "register" / "broken.json").write_text("{ not json", encoding="utf-8")
        self.refused(log_of(self.kettle), "broken.json: the register entry cannot be read")
        (self.tree.root / "register" / "broken.json").write_text("[]", encoding="utf-8")
        self.refused(log_of(self.kettle), "broken.json: the register entry cannot be read")

    def test_a_label_that_is_no_label_of_a_run_is_a_problem(self):
        for label in ("kettle-watcher/1", "ops-7.1/1", "ops-7.1", "ops-7.1/kettle-watcher/0", "ops-7.1/kettle-watcher/first",
                      "batch-seven/kettle-watcher/1", "ops-7.1/kettle-watcher/100", "ops-7/kettle-watcher/1"):
            self.kettle["evaluation"] = label
            self.refused(log_of(self.kettle), f'"{label}" is not the label of a run: <batch>/<card or entry>/<number>')

    def test_an_evidence_file_under_the_label_of_another_run_is_a_problem(self):
        text = log_of(self.kettle).replace("ops-7.1/kettle-watcher/1", "ops-7.1/kettle-watcher/2")
        self.refused(text, "ops-7.1/kettle-watcher/2: the evidence file says it is the run ops-7.1/kettle-watcher/1")

    def test_a_kept_run_must_be_one_the_script_reads_back(self):
        self.kettle["findings"][0]["result"] = "mostly met"
        self.refused(log_of(self.kettle), f'ops-7.1/kettle-watcher-1.json: the finding on {BOIL}/v2 says "mostly met", which is not one of the five result words')

    def test_a_file_cut_in_the_log_is_a_problem(self):
        lines = log_of(self.kettle).splitlines(keepends=True)
        begin = next(index for index, line in enumerate(lines) if "EVIDENCE-BEGIN" in line)
        self.refused("".join(lines[:begin + 2] + lines[begin + 3:]), "and the log says")
        self.refused("".join(lines[:begin + 2] + lines[begin + 3:]), "the log is cut or mixed")

    def test_a_file_that_does_not_end_is_a_problem(self):
        lines = log_of(self.kettle).splitlines(keepends=True)
        end = next(index for index, line in enumerate(lines) if "EVIDENCE-END" in line)
        self.refused("".join(lines[:end]), "the evidence file ops-7.1/kettle-watcher/1 begins and does not end: the log is cut")

    def test_a_file_that_begins_inside_another_is_a_problem(self):
        lines = log_of(self.kettle, self.card).splitlines(keepends=True)
        end = next(index for index, line in enumerate(lines) if "EVIDENCE-END" in line)
        self.refused("".join(lines[:end] + lines[end + 1:]), "the evidence file ops-7.1/kettle-watcher/1 begins and does not end")

    def test_the_end_of_another_file_does_not_end_this_one(self):
        text = log_of(self.kettle).replace("EVIDENCE-END ops-7.1/kettle-watcher/1", "EVIDENCE-END ops-7.1/kettle-watcher/2")
        self.refused(text, "begins and does not end")

    def test_what_is_no_base64_no_gzip_or_no_json_is_a_problem(self):
        def block(payload):
            return f"EVIDENCE-BEGIN ops-7.1/kettle-watcher/1 gzip+base64 {len(payload)}\n{payload}\nEVIDENCE-END ops-7.1/kettle-watcher/1\n"
        packed = lambda data: base64.b64encode(data).decode("ascii")  # noqa: E731
        self.refused(block("not base64 !!"), "ops-7.1/kettle-watcher/1: the evidence file of the log cannot be read")
        self.refused(block(packed(b"not gzip")), "ops-7.1/kettle-watcher/1: the evidence file of the log cannot be read")
        self.refused(block(packed(gzip.compress(b"{ not json"))), "ops-7.1/kettle-watcher/1: the evidence file of the log cannot be read")
        self.refused(block(packed(gzip.compress(b"\xff\xfe"))), "ops-7.1/kettle-watcher/1: the evidence file of the log cannot be read")
        self.refused(block(packed(gzip.compress(b"[1, 2]"))), "ops-7.1/kettle-watcher/1: the evidence file of the log is not one object")

    def test_a_file_larger_than_any_evidence_file_is_refused_before_it_is_whole(self):
        real = regrade.MAX_FILE
        regrade.MAX_FILE = 200
        self.addCleanup(setattr, regrade, "MAX_FILE", real)
        self.refused(log_of(self.kettle), "ops-7.1/kettle-watcher/1: the evidence file is larger than 200 characters")
        regrade.MAX_FILE = real
        self.assertEqual(self.keep(log_of(self.kettle))[0], 0)

    def test_a_log_without_an_evidence_file_is_a_problem(self):
        self.refused("card 1 run 1 | started\ndone\n", "the log holds no evidence file. A read prints them when its request says evidenceInLog")

    def test_a_log_that_is_not_there_is_a_problem(self):
        code, lines = self.tree.run("keep", "--log", str(self.tree.root / "nowhere.txt"))
        self.assertEqual(code, 1)
        self.assertIn("nowhere.txt: the log cannot be read", lines[0])

    def test_a_log_without_times_with_a_mark_at_its_start_and_other_line_ends_is_read(self):
        text = log_of(self.kettle, self.card, stamp="", before=()).replace("\n", "\r\n")
        code, lines = self.tree.run("keep", "--log", self.tree.log(text, encoding="utf-8-sig"))
        self.assertEqual(code, 0)
        self.assertEqual(self.tree.kept_files(), ["ops-7.1/kettle-watcher-1.json", "ops-7.1/kettle-watcher-2.json"])

    def test_a_byte_that_is_no_letter_outside_the_files_does_not_stop_the_read(self):
        file = self.tree.root / "read.txt"
        file.write_bytes(b"a line with a broken byte \xff\xfe in it\n" + log_of(self.kettle).encode("utf-8"))
        code, lines = self.tree.run("keep", "--log", str(file))
        self.assertEqual(code, 0)
        self.assertEqual(self.tree.kept_files(), ["ops-7.1/kettle-watcher-1.json"])

    def test_a_line_that_only_looks_like_a_begin_starts_nothing(self):
        text = log_of(self.kettle, before=("EVIDENCE-BEGIN ops-7.1/kettle-watcher/9 gzip+base64", "say EVIDENCE-BEGIN ops-7.1/x/1 gzip+base64 12",
                                           "EVIDENCE-BEGIN ops-7.1/kettle-watcher/9 zip 12"))
        self.assertEqual(self.keep(text)[0], 0)
        self.assertEqual(self.tree.kept_files(), ["ops-7.1/kettle-watcher-1.json"])

    def test_several_logs_are_kept_together_or_not_at_all(self):
        code, _ = self.keep(log_of(self.kettle), log_of(self.brewer))
        self.assertEqual(code, 0)
        self.assertEqual(self.tree.kept_files(), ["ops-7.1/kettle-watcher-1.json", "ops-8.1-2/tea-brewer-1.json"])
        shutil.rmtree(self.tree.root / "evaluation")
        code, lines = self.keep(log_of(self.kettle), log_of(evidence("ops-8.1/9/1", "Samovar Minder", ALL_RIGHT)))
        self.assertEqual(code, 1)
        self.assertEqual(self.tree.kept_files(), [])

    def test_the_same_run_in_two_logs_is_one_run(self):
        code, lines = self.keep(log_of(self.kettle), log_of(self.kettle, self.card))
        self.assertEqual(code, 0)
        self.assertEqual(lines[-1], "2 run(s) kept, 0 kept already, 0 of entries without answers left out")

    def test_the_same_run_with_other_answers_in_a_second_log_is_a_problem(self):
        other = evidence("ops-7.1/kettle-watcher/1", "Kettle Watcher", [(BOIL, "not met", "low")])
        code, lines = self.keep(log_of(self.kettle), log_of(other))
        self.assertEqual(code, 1)
        self.assertEqual(lines, ["PROBLEM: ops-7.1/kettle-watcher/1: the logs hold this run twice, and not with the same answers"])
        self.assertEqual(self.tree.kept_files(), [])

    def test_a_run_left_out_is_named_once(self):
        self.tree.entry("urn-counter", "Urn Counter")
        urn = evidence("ops-7.1/urn-counter/1", "Urn Counter", ALL_RIGHT)
        code, lines = self.keep(log_of(urn), log_of(urn, self.kettle))
        self.assertEqual(code, 0)
        self.assertEqual(lines[-2:], ["not kept: ops-7.1/urn-counter/1 (urn-counter) has no file of answers, so there is nothing to grade again",
                                      "1 run(s) kept, 0 kept already, 1 of entries without answers left out"])

    def test_only_the_named_batches_are_kept(self):
        code, lines = self.keep(log_of(self.kettle, self.card, self.brewer), more=("--batch", "ops-8.1-2"))
        self.assertEqual(code, 0)
        self.assertEqual(self.tree.kept_files(), ["ops-8.1-2/tea-brewer-1.json"])
        code, lines = self.keep(log_of(self.kettle, self.card, self.brewer), more=("--batch", "ops-8.1-2", "--batch", "ops-7.1"))
        self.assertEqual(lines[-1], "2 run(s) kept, 1 kept already, 0 of entries without answers left out")

    def test_a_batch_no_log_holds_keeps_nothing_and_says_so(self):
        code, lines = self.keep(log_of(self.kettle), more=("--batch", "ops-9.1"))
        self.assertEqual((code, lines), (0, ["0 run(s) kept, 0 kept already, 0 of entries without answers left out"]))

    def test_a_word_that_is_no_batch_is_refused(self):
        code, lines = self.keep(log_of(self.kettle), more=("--batch", "../../etc"))
        self.assertEqual((code, lines), (1, ['PROBLEM: "../../etc" is not the name of a batch']))
        self.assertEqual(self.tree.kept_files(), [])

    def test_keep_needs_a_log_and_takes_nothing_of_a_grade(self):
        self.assertEqual(self.tree.run("keep"), (1, ["PROBLEM: keep needs --log <the log of a read>"]))
        log = self.tree.log(log_of(self.kettle))
        for more in (("--before", "HEAD"), ("--detail",)):
            self.assertEqual(self.tree.run("keep", "--log", log, *more), (1, ["PROBLEM: --before and --detail belong to a grade, not to keep"]))
        self.assertEqual(self.tree.kept_files(), [])

    def test_a_name_that_would_leave_the_folder_is_never_a_path(self):
        self.kettle["evaluation"] = "ops-7.1/../../../x/1"
        self.refused(log_of(self.kettle), "is not the label of a run")
        self.assertFalse((self.tree.root / "x").exists())


REPORTED = {
    # the run of the pipeline that asked: runs, findings graded, wrong, wrong at high confidence
    "ops-43036528656.1": (24, 1059, 86, 5),
    "ops-43044521233.1": (12, 525, 37, 4),
    "ops-43337068527.1": (12, 432, 48, 7),
    "ops-43359368177.1": (16, 638, 67, 2),
    "ops-43500221945.1": (6, 284, 20, 0),
    "ops-43508741175.1": (10, 620, 46, 4),
    # The test of both judges of 14 November 2026: one run of the pipeline, two batches, two model deployments.
    "ops-43639498913.1, judged by gatehouse-judge-canada": (18, 759, 116, 16),
    "ops-43639498913.1, judged by gatehouse-judge": (18, 762, 69, 7),
    # The test of 16 November 2026: one run of the pipeline, three batches, three model deployments. The judge on
    # reserved capacity is no test: its deployment was deleted for its cost, and four of its 18 runs had ended.
    "ops-43908137313.1, judged by gatehouse-judge-canada-reserved": (4, 126, 15, 3),
    "ops-43908137313.1, judged by gatehouse-judge-canada-4-1-mini": (18, 753, 123, 58),
    "ops-43908137313.1, judged by gatehouse-judge": (18, 762, 64, 10),
    # The fresh measure of Gatehouse of 24 November 2026: one run of the pipeline, two batches of the same inputs, the judge
    # that serves. Asked for before the review of the expected findings and graded after it.
    "ops-45440504412.1": (32, 1274, 94, 8),
}
# The ones docs/test-report.md states in a row of its own, in the words of that page.
IN_THE_REPORT = ("ops-43036528656.1", "ops-43044521233.1", "ops-43337068527.1", "ops-43359368177.1", "ops-43500221945.1",
                 "ops-43508741175.1", "ops-43639498913.1, judged by gatehouse-judge-canada", "ops-43639498913.1, judged by gatehouse-judge",
                 "ops-43908137313.1, judged by gatehouse-judge-canada-reserved", "ops-43908137313.1, judged by gatehouse-judge-canada-4-1-mini",
                 "ops-43908137313.1, judged by gatehouse-judge", "ops-45440504412.1")
# The instruments that cover a system and were left out, by the run of the pipeline that asked.
# None until 13 November 2026. In the first grading of assessment-v15 two runs of one
# registration left out two instruments each: its scope is not settled by what it says
# (docs/evidence/2026-11-13-the-first-grading-of-assessment-v15).
# On 14 November 2026 one run of the judge that processes in Canada left out the AI Strategy for a
# system it covers. The judge that serves left out nothing on the same inputs
# (docs/evidence/2026-11-14-the-judge-that-processes-in-canada).
# On 16 November 2026 three runs of a second judge that processes in Canada, gpt-4.1-mini, left out the AI Strategy
# for a system it covers, and the judge that serves left out nothing again
# (docs/evidence/2026-11-16-two-more-judges-that-process-in-canada).
# On 24 November 2026 one run of the fresh measure of Gatehouse left out the Directive on Automated Decision-Making and
# the Algorithmic Impact Assessment, on the registration of 13 November whose scope is not settled by what it says
# (docs/evidence/2026-11-24-a-fresh-measure-of-gatehouse).
LEFT_OUT = {"ops-43500221945.1": 4, "ops-43639498913.1, judged by gatehouse-judge-canada": 1,
            "ops-43908137313.1, judged by gatehouse-judge-canada-4-1-mini": 3, "ops-45440504412.1": 2}


class TheKeptRunsOfTheRepository(unittest.TestCase):
    """The numbers of the test report follow from files of the repository: the kept runs and the answers.
    When the answers change, these numbers change, and this class is red until the report says the new ones."""

    @classmethod
    def setUpClass(cls):
        cls.runs = regrade.kept_runs(ROOT / "evaluation" / "runs")
        cls.truths = regrade.answers(ROOT / "register" / "expected" / "by-clause")
        cls.graded = regrade.grade_all(cls.runs, cls.truths)

    def test_every_kept_file_is_written_the_way_the_script_writes_one(self):
        for batch, entry, number, kept in self.runs:
            file = ROOT / "evaluation" / "runs" / batch / f"{entry}-{number}.json"
            self.assertEqual(file.read_text(encoding="utf-8"), regrade.text_of(kept), file.name)

    def test_every_kept_run_is_of_a_register_entry_that_has_answers(self):
        entries = set(regrade.entries_by_title(ROOT).values())
        for _, entry, _, _ in self.runs:
            self.assertIn(entry, entries)
            self.assertIn(entry, self.truths)

    def test_every_kept_run_has_a_grade(self):
        self.assertEqual([one["entry"] for one in self.graded if one["numbers"] is None], [])

    def test_the_numbers_are_the_ones_that_were_reported(self):
        found = {}
        for asked, members in regrade.by_asked(self.graded):
            whole, without = regrade.numbers_of(members)
            self.assertEqual(without, 0)
            found[asked] = (len(members), whole["graded"], whole["wrong"], whole["wrongHigh"])
        self.assertEqual(found, REPORTED, "The kept runs, held against the answers of this checkout, do not give the numbers that were reported. "
                                          "When the answers changed on purpose: run scripts/gatehouse_process/regrade.py --before <the commit before>, "
                                          "put the new numbers into docs/test-report.md and into this table, in the same pull request.")

    def test_an_instrument_that_covers_its_system_was_left_out_only_where_the_report_says_so(self):
        found = {}
        for asked, members in regrade.by_asked(self.graded):
            left_out = sum(one["numbers"]["leftOut"] for one in members)
            if left_out:
                found[asked] = left_out
        self.assertEqual(found, LEFT_OUT)
        report = (ROOT / "docs" / "test-report.md").read_text(encoding="utf-8")
        self.assertIn("In two of the six runs the Directive on Automated Decision-Making and the Algorithmic Impact Assessment were left out", report)

    def test_the_test_report_says_these_numbers(self):
        report = (ROOT / "docs" / "test-report.md").read_text(encoding="utf-8")
        for asked in IN_THE_REPORT:
            runs, graded, wrong, high = REPORTED[asked]
            said = rf"{graded:,} findings graded, {wrong} wrong \({100.0 * wrong / graded:.1f} percent\), {high} (of them )?at high confidence"
            self.assertRegex(report, said, f"docs/test-report.md does not say the numbers of {asked} as the kept runs give them")

    def test_the_kept_runs_are_the_runs_the_report_names(self):
        self.assertEqual(len(self.runs), sum(runs for runs, _, _, _ in REPORTED.values()))
        prompts = {}
        for one in self.graded:
            prompts.setdefault(regrade.asked_together(one["batch"]), set()).add(one["run"]["promptVersion"])
        self.assertEqual(prompts, {"ops-43036528656.1": {"assessment-v11"}, "ops-43044521233.1": {"assessment-v11"},
                                   "ops-43337068527.1": {"assessment-v11"}, "ops-43359368177.1": {"assessment-v14"},
                                   "ops-43500221945.1": {"assessment-v15"}, "ops-43508741175.1": {"assessment-v15"},
                                   "ops-43639498913.1": {"assessment-v15"}, "ops-43908137313.1": {"assessment-v15"},
                                   "ops-45440504412.1": {"assessment-v15"}})

    def test_the_judge_that_does_not_serve_is_in_no_number_of_the_prompt_that_serves(self):
        """Four judges ran assessment-v15. The error of the prompt is the error with the judge that serves."""
        names = [name for name, _ in regrade.by_prompt(self.graded)]
        self.assertEqual(names, ["assessment-v11", "assessment-v14", "assessment-v15, judged by gatehouse-judge",
                                 "assessment-v15, judged by gatehouse-judge-canada", "assessment-v15, judged by gatehouse-judge-canada-reserved",
                                 "assessment-v15, judged by gatehouse-judge-canada-4-1-mini"])
        judges = {}
        for one in self.graded:
            judges.setdefault(one["batch"], set()).add(regrade.judge_of(one))
        self.assertEqual({batch: found for batch, found in judges.items() if found != {"gatehouse-judge"}},
                         {"ops-43639498913.1-1": {"gatehouse-judge-canada"},
                          "ops-43908137313.1-1": {"gatehouse-judge-canada-reserved"},
                          "ops-43908137313.1-2": {"gatehouse-judge-canada-4-1-mini"}})
        # Over every kept run of the prompt that serves with the judge that serves, as the report says: until 16 November,
        # and with the fresh measure of 24 November.
        (serves,) = [members for name, members in regrade.by_prompt(self.graded) if name == "assessment-v15, judged by gatehouse-judge"]
        until = [one for one in serves if regrade.asked_together(one["batch"]) != "ops-45440504412.1"]
        report = (ROOT / "docs" / "test-report.md").read_text(encoding="utf-8")
        for members, numbers, said in (
                (until, (52, 2428, 199), "Until then, over every kept run of this prompt with this judge, 52 runs, 2,428 findings are graded and 199 are wrong, 8.2 percent"),
                (serves, (84, 3702, 293), "Over every kept run of this prompt with this judge, 84 runs, 3,702 findings are graded and 293 are wrong, 7.9 percent")):
            whole, _ = regrade.numbers_of(members)
            self.assertEqual((len(members), whole["graded"], whole["wrong"]), numbers)
            self.assertIn(said, report)

    def test_the_judge_on_reserved_capacity_is_set_against_the_judge_that_serves_on_its_two_systems_only(self):
        """Four runs are no test. The report sets them against the same two systems of the control, and says so."""
        reserved = [one for one in self.graded if one["batch"] == "ops-43908137313.1-1"]
        entries = {one["entry"] for one in reserved}
        self.assertEqual(entries, {"ask-the-library-chat-assistant", "catalogue-subject-tagger"})
        control = [one for one in self.graded if one["batch"] == "ops-43908137313.1-3" and one["entry"] in entries]
        whole, _ = regrade.numbers_of(control)
        self.assertEqual((len(control), whole["graded"], whole["wrong"]), (4, 126, 11))
        report = (ROOT / "docs" / "test-report.md").read_text(encoding="utf-8")
        self.assertIn("On the same two systems the judge that serves had 11 wrong of 126", report)

    def test_the_prompt_that_serves_has_its_number_on_the_eight_entries_without_a_file(self):
        """The control of the test of both judges is the first grade of assessment-v15 on entries it was not written on."""
        members = [one for one in self.graded if one["batch"] == "ops-43639498913.1-2" and one["entry"] != "study-room-booking-suspender-with-files"]
        whole, without = regrade.numbers_of(members)
        self.assertEqual((len(members), without, whole["graded"], whole["wrong"], whole["wrongHigh"], whole["leftOut"]), (16, 0, 638, 60, 6, 0))
        report = (ROOT / "docs" / "test-report.md").read_text(encoding="utf-8")
        self.assertIn("638 findings graded, 60 wrong (9.4 percent), 6 of them at high confidence, and no covering instrument left out", report)
        # The whole batch, with the entry that carries two files, in the words of the same row and of the row of 16 November.
        for batch, said in (("ops-43639498913.1-2", "With the entry that carries two files the batch has 762 findings graded and 69 wrong."),
                            ("ops-43908137313.1-3", "With the entry that carries two files the batch has 762 findings graded and 64 wrong.")):
            whole, _ = regrade.numbers_of([one for one in self.graded if one["batch"] == batch])
            self.assertEqual(said, f"With the entry that carries two files the batch has {whole['graded']} findings graded and {whole['wrong']} wrong.")
            self.assertIn(said, report)
        # The same eight entries with the two prompts before it, as the row says.
        for batches, numbers, said in (
                (("ops-43044521233.1", "ops-43337068527.1"), (957, 85), "assessment-v11 had 85 wrong of 957 with three runs each, 8.9 percent"),
                (("ops-43359368177.1-1",), (638, 67), "assessment-v14 had 67 of 638, 10.5 percent")):
            whole, _ = regrade.numbers_of([one for one in self.graded if one["batch"] in batches])
            self.assertEqual((whole["graded"], whole["wrong"]), numbers)
            self.assertIn(said, report)
        entries = {batch: {one["entry"] for one in self.graded if one["batch"] == batch}
                   for batch in ("ops-43044521233.1", "ops-43337068527.1", "ops-43359368177.1-1")}
        eight = {one["entry"] for one in members}
        self.assertEqual(entries["ops-43044521233.1"] | entries["ops-43337068527.1"], eight)
        self.assertEqual(entries["ops-43359368177.1-1"], eight)
        # The same eight entries two days later: the control of the test of 16 November.
        again = [one for one in self.graded if one["batch"] == "ops-43908137313.1-3" and one["entry"] != "study-room-booking-suspender-with-files"]
        whole, without = regrade.numbers_of(again)
        self.assertEqual({one["entry"] for one in again}, eight)
        self.assertEqual((len(again), without, whole["graded"], whole["wrong"], whole["wrongHigh"], whole["leftOut"]), (16, 0, 638, 56, 8, 0))
        self.assertIn("638 findings graded, 56 wrong (8.8 percent), 8 of them at high confidence, and no covering instrument left out", report)

    def test_the_measures_sent_to_the_card_of_gatehouse_on_24_november_follow_from_the_kept_runs(self):
        """The read of 24 November wrote the results file of card 3 from these 32 runs. The kept runs give it again:
        the share of wrong findings, the runs that left out an instrument that covers their system, and the gap
        between the two batches, worked out as ops/run_evaluation.py works them out."""
        batches = [[one for one in self.graded if one["batch"] == name] for name in ("ops-45440504412.1-1", "ops-45440504412.1-2")]
        self.assertEqual([len(members) for members in batches], [16, 16])
        numbers = [regrade.numbers_of(members)[0] for members in batches]
        self.assertEqual([(whole["graded"], whole["wrong"], whole["wrongHigh"]) for whole in numbers], [(637, 40, 1), (637, 54, 7)])
        graded = sum(whole["graded"] for whole in numbers)
        shares = [100.0 * whole["wrong"] / whole["graded"] for whole in numbers]
        left_out = [one for members in batches for one in members if one["numbers"]["leftOut"]]
        self.assertEqual(round(100.0 * sum(whole["wrong"] for whole in numbers) / graded, 1), 7.4)
        self.assertEqual(graded, 1274)
        self.assertEqual([(one["batch"], one["entry"], one["numbers"]["leftOut"]) for one in left_out],
                         [("ops-45440504412.1-1", "lost-item-charge-adjuster", 2)])
        self.assertEqual(round(max(shares) - min(shares), 1), 2.2)
        report = (ROOT / "docs" / "test-report.md").read_text(encoding="utf-8")
        self.assertIn("40 and 54 wrong of 637, 6.3 and 8.5 percent, 2.2 points apart", report)
        self.assertIn("One of the 32 runs left out two instruments that cover its system", report)

    def test_a_kept_run_holds_no_text_of_a_registration(self):
        for file in (ROOT / "evaluation" / "runs").rglob("*.json"):
            text = file.read_text(encoding="utf-8")
            for word in ('"registration"', '"explanation"', '"evidence"', '"text"', '"title"', "Tamarack"):
                self.assertNotIn(word, text, file.name)


if __name__ == "__main__":
    unittest.main()

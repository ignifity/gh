"""Run with:  python -m unittest discover -s tests/process -v

Tests the grader by clause on small invented evidence files.
"""
import contextlib
import io
import json
import sys
import tempfile
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "scripts" / "gatehouse_process"))

import grade_by_clause  # noqa: E402

TEA = "Directive on Tea"
TOOL = "Tea Tool"
POLICY = "Policy on Cups"
ETHICS = "Cup ethics"

TRUTH = """# Expected findings by clause: test card

Status: draft, written by the session on 10 November 2026

## Scope

| Instrument | Expected | Also accepted | Why |
|---|---|---|---|
| Directive on Tea | yes | | It decides who gets tea. |
| Tea Tool | yes | | Follows the directive. |
| Policy on Cups | no | unable to determine | The system holds no cups. |

## Requirements

| Requirement | Clause | Expected | Also accepted | Why |
|---|---|---|---|---|
| `directive-on-tea/6-1` | 6.1 | met | | The entry says the water is boiled. |
| `directive-on-tea/6-2` | 6.2 | partially met | unable to determine | Milk is named; sugar is not. |
| `directive-on-tea/6-3` | 6.3 | unable to determine | | The entry says nothing. |
| `tea-tool/2-1` | 2.1 | not met | | The entry says the tool was never run. |
| `cup-ethics/item-01` | Item 1 | unable to determine | | The entry says nothing. |
"""


def finding(requirement, instrument, result, confidence="medium"):
    return {"requirementId": requirement, "instrument": instrument, "result": result, "confidence": confidence,
            "evidence": "", "explanation": ""}


def decision(instruments, applies, votes=None):
    return {"id": "scope-" + grade_by_clause.slug(instruments[0]), "instruments": instruments, "applies": applies,
            "votes": votes or [applies] * 3}


def right_run():
    """A run that agrees with every row: the directive and its tool judged, the policy left out."""
    return {
        "scope": [decision([TEA, TOOL], "yes"), decision([POLICY], "no")],
        "findings": [
            finding("directive-on-tea/6-1/v1", TEA, "met", "high"),
            finding("directive-on-tea/6-2/v1", TEA, "partially met"),
            finding("directive-on-tea/6-3/v1", TEA, "unable to determine", "low"),
            finding("tea-tool/2-1/v2", TOOL, "not met", "high"),
            finding("cup-ethics/item-01/v1", ETHICS, "unable to determine", "low"),
            finding("policy-on-cups/1-1/v1", POLICY, "not applicable", "high"),  # the scope finding
        ],
    }


def graded(evidence, truth_text=TRUTH, **options):
    with tempfile.TemporaryDirectory() as folder:
        path = Path(folder) / "card.clauses.md"
        path.write_text(truth_text, encoding="utf-8")
        truth = grade_by_clause.load_truth(path)
    lines = []
    numbers = grade_by_clause.grade(evidence, truth, say=lines.append, **options)
    return numbers, "\n".join(lines)


class LoadTruthTests(unittest.TestCase):
    def load(self, text):
        with tempfile.TemporaryDirectory() as folder:
            path = Path(folder) / "card.clauses.md"
            path.write_text(text, encoding="utf-8")
            return grade_by_clause.load_truth(path)

    def test_it_reads_the_scope_rows_and_the_requirement_rows(self):
        truth = self.load(TRUTH)

        self.assertEqual({"expected": "no", "accept": ["unable to determine"], "why": "The system holds no cups."},
                         truth["scope"][POLICY])
        self.assertEqual(5, len(truth["rows"]))
        self.assertEqual("partially met", truth["rows"]["directive-on-tea/6-2"]["expected"])
        self.assertEqual(["unable to determine"], truth["rows"]["directive-on-tea/6-2"]["accept"])
        self.assertEqual("6.2", truth["rows"]["directive-on-tea/6-2"]["clause"])

    def test_a_draft_is_not_approved_and_an_approval_names_the_person(self):
        self.assertFalse(self.load(TRUTH)["approved"])

        approved = self.load(TRUTH.replace("Status: draft, written by the session on 10 November 2026",
                                           "Status: approved by Q. Operator on 12 November 2026"))
        self.assertTrue(approved["approved"])
        self.assertEqual("Q. Operator", approved["approvedBy"])

    def test_a_file_without_a_status_is_refused(self):
        with self.assertRaises(SystemExit) as stop:
            self.load(TRUTH.replace("Status: draft, written by the session on 10 November 2026\n", ""))
        self.assertIn("Status", str(stop.exception))

    def test_a_status_that_is_neither_draft_nor_an_approval_is_refused(self):
        with self.assertRaises(SystemExit):
            self.load(TRUTH.replace("Status: draft, written by the session on 10 November 2026", "Status: fine"))

    def test_a_result_that_is_not_one_of_the_five_words_is_refused(self):
        with self.assertRaises(SystemExit) as stop:
            self.load(TRUTH.replace("| 6.1 | met |", "| 6.1 | mostly met |"))
        self.assertIn("mostly met", str(stop.exception))

    def test_a_scope_answer_that_is_not_a_scope_word_is_refused(self):
        with self.assertRaises(SystemExit):
            self.load(TRUTH.replace("| Directive on Tea | yes |", "| Directive on Tea | met |"))

    def test_a_requirement_with_two_rows_is_refused(self):
        with self.assertRaises(SystemExit) as stop:
            self.load(TRUTH + "| `directive-on-tea/6-1` | 6.1 | not met | | Twice. |\n")
        self.assertIn("two rows", str(stop.exception))

    def test_a_file_without_requirement_rows_is_refused(self):
        with self.assertRaises(SystemExit):
            self.load("# Nothing\n\nStatus: draft\n\n## Requirements\n")


class GradeTests(unittest.TestCase):
    def test_a_run_that_agrees_with_every_row_passes(self):
        numbers, report = graded(right_run())

        self.assertTrue(numbers["passed"])
        self.assertEqual((5, 5, 0, 0), (numbers["graded"], numbers["exact"], numbers["accepted"], numbers["wrong"]))
        self.assertEqual((3, 3, 0, 0), (numbers["scopeRows"], numbers["scopeRight"], numbers["leftOut"], numbers["withoutNeed"]))
        self.assertIn("VERDICT BY CLAUSE: PASS", report)

    def test_the_report_says_when_the_ground_truth_is_a_draft(self):
        numbers, report = graded(right_run())

        self.assertFalse(numbers["approved"])
        self.assertIn("DRAFT, not approved by a person", report.splitlines()[0])

    def test_the_report_names_the_person_who_approved(self):
        numbers, report = graded(right_run(), TRUTH.replace(
            "Status: draft, written by the session on 10 November 2026", "Status: approved by Q. Operator on 12 November 2026"))

        self.assertTrue(numbers["approved"])
        self.assertIn("approved by Q. Operator", report.splitlines()[0])

    def test_the_second_reading_of_a_row_is_accepted_and_counted_apart(self):
        run = right_run()
        run["findings"][1]["result"] = "unable to determine"

        numbers, _ = graded(run)

        self.assertTrue(numbers["passed"])
        self.assertEqual((4, 1, 0), (numbers["exact"], numbers["accepted"], numbers["wrong"]))

    def test_a_wrong_result_is_listed_with_what_was_expected(self):
        run = right_run()
        run["findings"][2]["result"] = "partially met"   # 6-3, the entry says nothing

        numbers, report = graded(run, max_wrong=50)

        self.assertEqual(1, numbers["wrong"])
        self.assertIn("unable to determine -> partially met: 1", report)
        self.assertIn("directive-on-tea/6-3: expected unable to determine, came partially met at low confidence", report)
        self.assertTrue(numbers["passed"])  # one of five, under the limit asked for, and not at high confidence

    def test_more_wrong_than_the_limit_fails(self):
        run = right_run()
        run["findings"][2]["result"] = "partially met"
        run["findings"][4]["result"] = "met"

        numbers, report = graded(run)   # two of five is 40 percent, the limit is 20

        self.assertFalse(numbers["passed"])
        self.assertIn("FAIL 2 of 5 graded findings are wrong (40.0%), above the limit of 20 percent", report)

    def test_a_wrong_result_at_high_confidence_fails_whatever_the_share(self):
        run = right_run()
        run["findings"][0]["result"] = "not met"   # 6-1 at high confidence

        numbers, report = graded(run, max_wrong=90)

        self.assertFalse(numbers["passed"])
        self.assertEqual(1, numbers["wrongHigh"])
        self.assertIn("FAIL wrong result at high confidence: directive-on-tea/6-1 expected met, came not met", report)

    def test_an_instrument_left_out_fails_and_its_rows_are_not_counted_as_wrong(self):
        run = {
            "scope": [decision([TEA, TOOL], "no"), decision([POLICY], "no")],
            "findings": [
                finding("directive-on-tea/5-1/v1", TEA, "not applicable", "high"),
                finding("tea-tool/1-intro/v1", TOOL, "not applicable", "high"),
                finding("cup-ethics/item-01/v1", ETHICS, "unable to determine", "low"),
                finding("policy-on-cups/1-1/v1", POLICY, "not applicable", "high"),
            ],
        }

        numbers, report = graded(run)

        self.assertFalse(numbers["passed"])
        self.assertEqual(2, numbers["leftOut"])
        self.assertEqual(4, numbers["hidden"])          # the four rows of the directive and its tool
        self.assertEqual((1, 0), (numbers["graded"], numbers["wrong"]))
        self.assertEqual(0, numbers["missing"])
        self.assertIn("FAIL an instrument that covers this system was left out: Directive on Tea (decided no)", report)

    def test_unable_to_determine_also_leaves_an_instrument_out(self):
        run = right_run()
        run["scope"][0] = decision([TEA, TOOL], "unable to determine")
        run["findings"] = [f for f in run["findings"] if f["instrument"] not in (TEA, TOOL)]

        numbers, _ = graded(run)

        self.assertFalse(numbers["passed"])
        self.assertEqual(2, numbers["leftOut"])

    # ---- A scope decision made clause by clause says whether the requirements were judged ----

    def open_run(self):
        """The directive's scope is left open, and its requirements are judged all the same."""
        run = right_run()
        run["scope"][0] = {**decision([TEA, TOOL], "unable to determine"), "votes": None, "judged": True,
                           "clauses": [{"id": "directive-on-tea/1-2/v1"}]}
        run["requirements"] = [{"id": f["requirementId"]} for f in run["findings"] if not f["requirementId"].startswith("policy-on-cups")]
        run["findings"] += [finding("directive-on-tea/1-2/v1", TEA, "unable to determine", "low"),
                            finding("tea-tool/introduction/v1", TOOL, "unable to determine", "low")]
        return run

    def test_a_scope_left_open_whose_requirements_were_judged_hides_nothing_and_does_not_fail(self):
        numbers, report = graded(self.open_run())
        self.assertTrue(numbers["passed"], report)
        self.assertEqual(0, numbers["leftOut"])
        self.assertEqual(2, numbers["openJudged"])
        self.assertEqual(0, numbers["hidden"])
        self.assertEqual(5, numbers["graded"])
        self.assertIn("LEFT OPEN, JUDGED  Directive on Tea: decided unable to determine; it covers this system. "
                      "Its requirements were judged all the same, so nothing is hidden", report)
        self.assertNotIn("LEFT OUT", report)

    def test_the_scope_answer_is_still_not_counted_as_right(self):
        numbers, _ = graded(self.open_run())
        self.assertEqual(3, numbers["scopeRows"])
        self.assertEqual(1, numbers["scopeRight"])       # the policy only

    def test_the_findings_on_the_open_condition_are_scope_findings_and_not_findings_without_a_row(self):
        numbers, report = graded(self.open_run())
        self.assertIn("scope findings (one for each instrument left out, or judged on a scope left open): 3", report)
        self.assertIn("findings with no row: 0", report)

    def test_a_decision_by_clause_that_is_no_leaves_the_instrument_out(self):
        run = right_run()
        run["scope"][0] = {**decision([TEA, TOOL], "no"), "votes": None, "judged": False}
        run["findings"] = [f for f in run["findings"] if f["instrument"] not in (TEA, TOOL)]
        numbers, report = graded(run)
        self.assertFalse(numbers["passed"])
        self.assertEqual(2, numbers["leftOut"])
        self.assertEqual(0, numbers["openJudged"])
        self.assertIn("FAIL an instrument that covers this system was left out: Directive on Tea (decided no)", report)

    def test_an_instrument_that_does_not_cover_the_system_and_was_judged_on_an_open_scope_was_judged_without_need(self):
        run = right_run()
        run["scope"][1] = {**decision([POLICY], "unable to determine"), "votes": None, "judged": True}
        truth = TRUTH.replace("| Policy on Cups | no | unable to determine |", "| Policy on Cups | no | |")
        numbers, report = graded(run, truth)
        self.assertTrue(numbers["passed"], report)
        self.assertEqual(1, numbers["withoutNeed"])
        self.assertIn("JUDGED WITHOUT NEED Policy on Cups: decided unable to determine; expected no.", report)

    def test_a_decision_without_the_word_judged_is_read_as_before(self):
        self.assertTrue(grade_by_clause.was_judged({"applies": "yes"}))
        self.assertFalse(grade_by_clause.was_judged({"applies": "unable to determine"}))
        self.assertFalse(grade_by_clause.was_judged({"applies": "no"}))
        self.assertTrue(grade_by_clause.was_judged({"applies": "unable to determine", "judged": True}))
        self.assertFalse(grade_by_clause.was_judged({"applies": "no", "judged": False}))
        self.assertFalse(grade_by_clause.was_judged({"applies": "unable to determine", "judged": None}))
        # Only true or false says it. Any other value is no word at all, and the answer decides.
        self.assertFalse(grade_by_clause.was_judged({"applies": "no", "judged": "yes"}))
        self.assertFalse(grade_by_clause.was_judged({"applies": "unable to determine", "judged": 1}))
        self.assertTrue(grade_by_clause.was_judged({"applies": "yes", "judged": 0}))

    def test_a_row_of_an_instrument_judged_on_an_open_scope_that_has_no_finding_is_missing_and_not_hidden(self):
        # The scope hides nothing here, so a requirement without a finding has no excuse.
        run = self.open_run()
        run["findings"] = [f for f in run["findings"] if f["requirementId"] != "directive-on-tea/6-3/v1"]
        numbers, report = graded(run)
        self.assertFalse(numbers["passed"])
        self.assertEqual(1, numbers["missing"])
        self.assertEqual(0, numbers["hidden"])
        self.assertIn("FAIL 1 row(s) of the ground truth found no finding, and no scope decision explains it", report)

    def test_the_line_of_a_batch_names_the_open_scopes_only_when_there_are_some(self):
        numbers, _ = graded(self.open_run())
        self.assertIn("judged without need 0, left open and judged 2", grade_by_clause.one_line(numbers))
        before, _ = graded(right_run())
        self.assertNotIn("left open", grade_by_clause.one_line(before))
        self.assertEqual(2, grade_by_clause.total([numbers, before])["openJudged"])

    def test_an_instrument_judged_without_need_is_counted_and_does_not_fail(self):
        run = right_run()
        run["scope"][1] = decision([POLICY], "yes", ["no", "yes", "no"])
        run["findings"][5] = finding("policy-on-cups/4-1/v1", POLICY, "unable to determine", "low")
        run["findings"].append(finding("policy-on-cups/4-2/v1", POLICY, "not met", "medium"))

        numbers, report = graded(run)

        self.assertTrue(numbers["passed"])
        self.assertEqual(1, numbers["withoutNeed"])
        self.assertEqual(2, numbers["extra"])
        self.assertEqual(0, numbers["wrong"])
        self.assertIn("JUDGED WITHOUT NEED Policy on Cups: decided yes (votes: no, yes, no)", report)

    def test_the_accepted_scope_answer_counts_as_right(self):
        run = right_run()
        run["scope"][1] = decision([POLICY], "unable to determine")

        numbers, report = graded(run)

        self.assertTrue(numbers["passed"])
        self.assertEqual(3, numbers["scopeRight"])
        self.assertIn("ACCEPTED", report)

    def test_a_row_with_no_finding_that_no_scope_decision_explains_fails(self):
        run = right_run()
        del run["findings"][3]   # tea-tool/2-1 is gone, and the tool was in scope

        numbers, report = graded(run)

        self.assertFalse(numbers["passed"])
        self.assertEqual(1, numbers["missing"])
        self.assertIn("tea-tool/2-1", report)

    def test_a_finding_the_ground_truth_has_no_row_for_is_listed_and_does_not_fail(self):
        run = right_run()
        run["findings"].append(finding("directive-on-tea/6-9/v1", TEA, "met"))

        numbers, report = graded(run)

        self.assertTrue(numbers["passed"])
        self.assertIn("findings with no row: 1: directive-on-tea/6-9/v1", report)

    def test_a_run_without_scope_decisions_is_graded_on_its_findings_only(self):
        run = right_run()
        del run["scope"]
        run["findings"] = run["findings"][:5]

        numbers, report = graded(run)

        self.assertTrue(numbers["passed"])
        self.assertEqual(0, numbers["scopeRows"])
        self.assertIn("made no scope decision", report)

    def test_how_often_each_confidence_level_was_right(self):
        run = right_run()
        run["findings"][2]["result"] = "met"   # low confidence, wrong

        numbers, report = graded(run, max_wrong=50)

        self.assertEqual({"high": (2, 2), "medium": (1, 1), "low": (1, 2)}, numbers["byConfidence"])
        self.assertIn("low: 1 of 2 (50.0%)", report)

    def test_a_run_with_nothing_to_grade_fails(self):
        numbers, _ = graded({"scope": [], "findings": []})

        self.assertFalse(numbers["passed"])

    def test_the_numbers_are_said_for_each_instrument_apart(self):
        # The error on one instrument is a number of its own: a framework added beside the five
        # is graded on its own rows, not hidden in the sum (essential outcome 4B).
        run = right_run()
        run["findings"][1]["result"] = "unable to determine"   # directive-on-tea/6-2: the second reading
        run["findings"][2]["result"] = "met"                   # directive-on-tea/6-3: wrong
        run["findings"][3]["result"] = "met"                   # tea-tool/2-1: wrong

        numbers, report = graded(run, max_wrong=100)

        # graded, exact, accepted, wrong
        self.assertEqual({"directive-on-tea": (3, 1, 1, 1), "tea-tool": (1, 0, 0, 1), "cup-ethics": (1, 1, 0, 0)},
                         numbers["byInstrument"])
        self.assertIn("By instrument:", report)
        self.assertIn("  directive-on-tea: graded 3, exact 1, accepted 1, wrong 1 (33.3%)", report)
        self.assertIn("  tea-tool: graded 1, exact 0, accepted 0, wrong 1 (100.0%)", report)
        self.assertIn("  cup-ethics: graded 1, exact 1, accepted 0, wrong 0 (0.0%)", report)

    def test_a_finding_without_a_row_is_counted_for_no_instrument(self):
        # The one finding of a scope decision, and a finding nobody wrote an answer for, are not
        # graded, so they are in no instrument's numbers.
        run = right_run()
        run["findings"].append(finding("cup-ethics/item-99/v1", ETHICS, "met"))

        numbers, _ = graded(run)

        self.assertEqual({"directive-on-tea": (3, 3, 0, 0), "tea-tool": (1, 1, 0, 0), "cup-ethics": (1, 1, 0, 0)},
                         numbers["byInstrument"])
        self.assertNotIn("policy-on-cups", numbers["byInstrument"])
        self.assertEqual(sum(counts[0] for counts in numbers["byInstrument"].values()), numbers["graded"])


class TotalTests(unittest.TestCase):
    def test_the_numbers_of_several_runs_add_up(self):
        first, _ = graded(right_run())
        wrong = right_run()
        wrong["findings"][0]["result"] = "not met"
        second, _ = graded(wrong)

        summed = grade_by_clause.total([first, second])

        self.assertEqual(2, summed["runs"])
        self.assertEqual((10, 9, 1, 1), (summed["graded"], summed["exact"], summed["wrong"], summed["wrongHigh"]))
        self.assertEqual((3, 4), summed["byConfidence"]["high"])
        self.assertFalse(summed["approved"])
        line = grade_by_clause.one_line(summed)
        self.assertIn("graded 10: exact 9 (90.0%), accepted 0, wrong 1 (10.0%), wrong at high confidence 1", line)
        self.assertIn("scope right 6 of 6", line)
        self.assertIn("ground truth: draft", line)

    def test_the_numbers_of_each_instrument_add_up_over_the_runs(self):
        first, _ = graded(right_run())
        wrong = right_run()
        wrong["findings"][0]["result"] = "not met"                   # directive-on-tea/6-1: wrong
        wrong["findings"] = [one for one in wrong["findings"] if not one["requirementId"].startswith("cup-ethics/")]
        second, _ = graded(wrong, max_wrong=100)

        summed = grade_by_clause.total([first, second])

        # An instrument that one run has no graded finding of is still summed from the other.
        self.assertEqual({"directive-on-tea": (6, 5, 0, 1), "tea-tool": (2, 2, 0, 0), "cup-ethics": (1, 1, 0, 0)},
                         summed["byInstrument"])
        self.assertEqual(["cup-ethics: graded 1, exact 1, accepted 0, wrong 0 (0.0%)",
                          "directive-on-tea: graded 6, exact 5, accepted 0, wrong 1 (16.7%)",
                          "tea-tool: graded 2, exact 2, accepted 0, wrong 0 (0.0%)"],
                         grade_by_clause.instrument_lines(summed))

    def test_numbers_from_before_the_instruments_were_told_apart_still_add_up(self):
        first, _ = graded(right_run())
        old = dict(first)
        del old["byInstrument"]

        summed = grade_by_clause.total([first, old])

        self.assertEqual(10, summed["graded"])
        self.assertEqual({"directive-on-tea": (3, 3, 0, 0), "tea-tool": (1, 1, 0, 0), "cup-ethics": (1, 1, 0, 0)},
                         summed["byInstrument"])


class NameTests(unittest.TestCase):
    def test_the_name_of_a_requirement_is_its_id_without_the_version(self):
        self.assertEqual("directive-on-tea/6-1", grade_by_clause.requirement_name("directive-on-tea/6-1/v12"))
        self.assertEqual("directive-on-tea/6-1", grade_by_clause.requirement_name("directive-on-tea/6-1"))

    def test_an_instrument_name_gives_the_first_part_of_its_requirement_ids(self):
        self.assertEqual("directive-on-automated-decision-making", grade_by_clause.slug("Directive on Automated Decision-Making"))
        self.assertEqual("ai-ethics", grade_by_clause.slug("AI ethics"))


INSTRUMENTS = ("Policy on Service and Digital", "Directive on Automated Decision-Making",
               "Algorithmic Impact Assessment", "AI Strategy", "AI ethics")
# What the organization indexes: the five of the minimum set and what the manifest lists beside
# them (essential outcome 4B). A system is judged against one of the others when its entry
# names it.
MANIFEST = tuple(document["name"] for document in json.loads(
    (ROOT / "standards" / "manifest.json").read_text(encoding="utf-8"))["documents"])
BESIDE_THE_FIVE = tuple(name for name in MANIFEST if name not in INSTRUMENTS)


def judged_by_role(instrument):
    """The requirements people marked to be judged in the role file of an instrument, each named
    as a row names it: the slug of the instrument, a slash, the name of the chunk."""
    slug = grade_by_clause.slug(instrument)
    path = ROOT / "standards" / "roles" / f"{slug}.json"
    if instrument in BESIDE_THE_FIVE and not path.is_file():
        # A document beside the five may be in the manifest before its role file
        # (docs/standards.md): its first dry run lists its chunks, and people then give each a
        # role. Until they have, nothing of it is judged, so no row can name it.
        return set()
    roles = json.loads(path.read_text(encoding="utf-8"))
    return {f"{slug}/{chunk['name']}" for chunk in roles["chunks"] if chunk["role"] == "judge"}


def entry_of(path):
    """The register entry a file of answers belongs to."""
    for folder in (ROOT / "register", ROOT / "register" / "off-board"):
        if (folder / f"{path.stem}.json").is_file():
            return json.loads((folder / f"{path.stem}.json").read_text(encoding="utf-8"))
    raise AssertionError(f"{path.name} belongs to no register entry")


class RealFilesTests(unittest.TestCase):
    """The ground truth files of the register, as they are in the repository."""

    def files(self):
        found = sorted((ROOT / "register" / "expected" / "by-clause").glob("*.md"))
        self.assertTrue(found, "register/expected/by-clause holds no file")
        return found

    def test_every_file_parses_and_belongs_to_a_register_entry(self):
        for path in self.files():
            with self.subTest(path.name):
                truth = grade_by_clause.load_truth(path)
                # An entry of the board's list, or one kept off the board for tests.
                self.assertTrue((ROOT / "register" / f"{path.stem}.json").is_file()
                                or (ROOT / "register" / "off-board" / f"{path.stem}.json").is_file())
                self.assertGreaterEqual(len(truth["rows"]), 20)

    def test_every_row_names_a_requirement_of_a_known_instrument(self):
        self.assertTrue(set(INSTRUMENTS) <= set(MANIFEST))
        slugs = {grade_by_clause.slug(name) for name in MANIFEST}
        for path in self.files():
            truth = grade_by_clause.load_truth(path)
            for name in truth["rows"]:
                with self.subTest(path.name, row=name):
                    self.assertIn(name.split("/")[0], slugs)
                    self.assertNotRegex(name, r"/v\d+$")   # a row names the requirement, not one version of it
            for instrument in truth["scope"]:
                with self.subTest(path.name, scope=instrument):
                    self.assertIn(instrument, INSTRUMENTS)

    def test_every_row_is_a_requirement_people_marked_to_be_judged(self):
        # A row for a chunk that no assessment judges could never be graded: it would show as a
        # row that found no finding, and fail every run.
        judged = set()
        for instrument in MANIFEST:
            judged |= judged_by_role(instrument)
        for path in self.files():
            for name in grade_by_clause.load_truth(path)["rows"]:
                with self.subTest(path.name, row=name):
                    self.assertIn(name, judged)

    def test_an_entry_that_names_an_instrument_beside_the_five_has_a_row_for_each_requirement_of_it(self):
        # Such an instrument has no scope clause of its own to leave it out: it is judged when
        # the entry names it, so every one of its requirements gets a finding, and each needs
        # its answer. Without the rows the error on that instrument would not be measured.
        seen = 0
        for path in self.files():
            named = [value.strip() for value in entry_of(path)["frameworks"].split(";")]
            rows = set(grade_by_clause.load_truth(path)["rows"])
            for instrument in BESIDE_THE_FIVE:
                slug = grade_by_clause.slug(instrument)
                with self.subTest(path.name, instrument=instrument):
                    if instrument in named:
                        seen += 1
                        self.assertEqual(set(), judged_by_role(instrument) - rows)
                    else:
                        # And the other way round: no row for an instrument the entry does not
                        # name, because no run of the entry judges it.
                        self.assertEqual([], sorted(name for name in rows if name.split("/")[0] == slug))
        self.assertGreaterEqual(seen, 4, "no entry with answers names an instrument beside the five")

    def test_an_instrument_expected_out_of_scope_has_no_requirement_row(self):
        # Its requirements are not to be judged, so a row for one could never be graded. An
        # instrument whose scope is expected open (unable to determine) is judged all the same, as
        # the docstring of grade_by_clause says, so its rows stay. Since 24 November 2026 the
        # reviewer leaves the Directive and the Algorithmic Impact Assessment open on cards 4 and 5.
        for path in self.files():
            truth = grade_by_clause.load_truth(path)
            out = {grade_by_clause.slug(name) for name, row in truth["scope"].items() if row["expected"] == "no"}
            for name in truth["rows"]:
                with self.subTest(path.name, row=name):
                    self.assertNotIn(name.split("/")[0], out)

    def test_a_row_never_accepts_its_own_expected_result_as_a_second_reading(self):
        for path in self.files():
            truth = grade_by_clause.load_truth(path)
            for name, row in list(truth["rows"].items()) + list(truth["scope"].items()):
                with self.subTest(path.name, row=name):
                    self.assertNotIn(row["expected"], row["accept"])


class CommandLineTests(unittest.TestCase):
    def test_the_exit_code_says_pass_or_fail(self):
        with tempfile.TemporaryDirectory() as folder:
            truth = Path(folder) / "card.clauses.md"
            truth.write_text(TRUTH, encoding="utf-8")
            good = Path(folder) / "good.json"
            good.write_text(json.dumps(right_run()), encoding="utf-8")
            bad_run = right_run()
            bad_run["findings"][0]["result"] = "not met"
            bad = Path(folder) / "bad.json"
            bad.write_text(json.dumps(bad_run), encoding="utf-8")

            with contextlib.redirect_stdout(io.StringIO()):
                self.assertEqual(0, grade_by_clause.main(["--evidence", str(good), "--expected", str(truth)]))
                self.assertEqual(1, grade_by_clause.main(["--evidence", str(bad), "--expected", str(truth)]))


if __name__ == "__main__":
    unittest.main()

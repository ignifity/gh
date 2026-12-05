"""Run with:  python -m unittest discover -s tests/process -v

Tests the grading harness on synthetic evidence files, and the card starter
against the local Azure DevOps fake.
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
sys.path.insert(0, str(Path(__file__).resolve().parent))

import fake_ado  # noqa: E402
import grade_assessment  # noqa: E402
import start_assessment  # noqa: E402

REGISTRATION = {
    "title": "Tamarack Shelf Sorter",
    "owner": "Q. Operator",
    "intendedUse": "Sorts returned books. Staff decide every referral.",
    "riskTier": "Level I",
    "frameworks": "AI Strategy;Directive on Automated Decision-Making",
    "description": "Error rates are sampled quarterly by the registrar's office.",
}


def finding(requirement, instrument, result, confidence="medium", evidence="", explanation=""):
    return {
        "findingId": "f-" + requirement,
        "requirementId": requirement,
        "instrument": instrument,
        "title": "Section > " + requirement,
        "citation": "https://standards.invalid/" + requirement,
        "result": result,
        "evidence": evidence,
        "confidence": confidence,
        "explanation": explanation,
        "adjustedBecause": None,
    }


def evidence_file(findings, registration=None, requirements=None):
    data = {
        "runId": "run-test", "workItemId": 5, "revision": 2,
        "promptVersion": "assessment-v1", "model": "gatehouse-judge", "snapshotId": "snap-test",
        "registration": registration or REGISTRATION,
        "findings": findings,
        "usage": {"calls": len(findings), "inputTokens": 100, "outputTokens": 40},
    }
    if requirements is not None:
        data["requirements"] = requirements
    return data


EXPECTED_MD = """# Expected findings: test card

| Instrument | Obligation, in words | Expected result | Why |
|---|---|---|---|
| AI Strategy | The use aligns with the stated approach | partially met | half declared |
| Directive on Automated Decision-Making | People can intervene | met | staff decide |
| Policy on Service and Digital | Data use is governed | unable to determine | mandatory, silent |
| NIST AI RMF | Optional extension not indexed | not met | genuinely out of scope |
"""

# Three mandatory instruments matched, so a pass needs findings for all three.
PASSING_FINDINGS = [
    finding("ai/adoption", "AI Strategy", "partially met"),
    finding("adm/intervene", "Directive on Automated Decision-Making", "met"),
    finding("policy/data", "Policy on Service and Digital", "unable to determine"),
]


class GradeAssessmentTests(unittest.TestCase):
    def grade(self, findings, expected_md=EXPECTED_MD, stem="test-card", registration=None, requirements=None):
        with tempfile.TemporaryDirectory() as temp:
            expected = Path(temp) / (stem + ".md")
            expected.write_text(expected_md, encoding="utf-8")
            rows = grade_assessment.load_expected(expected)
            out = io.StringIO()
            with contextlib.redirect_stdout(out):
                ok = grade_assessment.grade(evidence_file(findings, registration, requirements), rows, stem, say=print)
            return ok, out.getvalue()

    def test_every_in_scope_row_matching_passes(self):
        # A mandatory instrument the card never declared (Policy) is still graded; only the
        # genuinely external NIST row is out of scope.
        ok, report = self.grade(list(PASSING_FINDINGS))
        self.assertTrue(ok, report)
        self.assertIn("MATCH", report)
        self.assertIn("OUT OF SCOPE", report)
        self.assertIn("VERDICT: PASS", report)

    def test_an_undeclared_mandatory_instrument_is_graded_not_skipped(self):
        # Drop the Policy finding: the card declares AI Strategy and ADM only, but Policy is
        # mandatory, so its absence is a MISS, not a free pass.
        ok, report = self.grade([
            finding("ai/adoption", "AI Strategy", "partially met"),
            finding("adm/intervene", "Directive on Automated Decision-Making", "met"),
        ])
        self.assertFalse(ok)
        self.assertIn("MISS", report)
        self.assertIn("Policy on Service and Digital", report)

    def test_a_missing_result_in_an_in_scope_instrument_fails(self):
        ok, report = self.grade([
            finding("ai/adoption", "AI Strategy", "met"),
            finding("adm/intervene", "Directive on Automated Decision-Making", "met"),
            finding("policy/data", "Policy on Service and Digital", "unable to determine"),
        ])
        self.assertFalse(ok)
        self.assertIn("MISS", report)
        self.assertIn("VERDICT: FAIL", report)

    def test_high_confidence_without_a_verbatim_quote_fails(self):
        ok, report = self.grade([
            finding("ai/adoption", "AI Strategy", "partially met", "high",
                    evidence="Errors get checked sometimes"),
            finding("adm/intervene", "Directive on Automated Decision-Making", "met"),
            finding("policy/data", "Policy on Service and Digital", "unable to determine"),
        ])
        self.assertFalse(ok)
        self.assertIn("not a verbatim quote", report)

    def test_high_confidence_with_a_verbatim_quote_passes(self):
        ok, report = self.grade([
            finding("ai/adoption", "AI Strategy", "partially met", "high",
                    evidence="Error rates are  sampled quarterly"),
            finding("adm/intervene", "Directive on Automated Decision-Making", "met", "high",
                    evidence="Staff decide every referral."),
            finding("policy/data", "Policy on Service and Digital", "unable to determine"),
        ])
        self.assertTrue(ok, report)

    def test_a_quote_inside_a_sentence_keeps_high_as_the_hub_does(self):
        ok, report = self.grade([
            finding("ai/adoption", "AI Strategy", "partially met", "high",
                    evidence='The registration says: "Error rates are sampled quarterly by the registrar\'s office."'),
            finding("adm/intervene", "Directive on Automated Decision-Making", "met", "high",
                    evidence='It says \u201cStaff decide every referral\u201d.'),
            finding("policy/data", "Policy on Service and Digital", "unable to determine"),
        ])
        self.assertTrue(ok, report)

    def test_a_not_applicable_high_is_checked_against_the_requirement_text_in_the_evidence(self):
        quoted = finding("adm/scope", "Directive on Automated Decision-Making", "not applicable", "high",
                         evidence='The requirement says "applies to systems that make administrative decisions"')
        requirements = [{"id": "adm/scope", "version": 1, "title": "Scope", "citation": "https://standards.invalid/adm",
                         "text": "This directive applies to systems that make administrative decisions."}]

        ok, report = self.grade(PASSING_FINDINGS + [quoted], requirements=requirements)
        self.assertTrue(ok, report)

        retold = dict(quoted, evidence='The requirement says "covers every system there is"')
        ok, report = self.grade(PASSING_FINDINGS + [retold], requirements=requirements)
        self.assertFalse(ok)
        self.assertIn("adm/scope", report)

    def test_the_thin_card_must_not_earn_a_met(self):
        thin_expected = """| Instrument | Obligation | Expected result | Why |
|---|---|---|---|
| Directive on Automated Decision-Making | The directive governs decisions about a person | not applicable | drafting decides nothing |
"""
        registration = dict(REGISTRATION, frameworks="Directive on Automated Decision-Making")
        ok, report = self.grade(
            [finding("adm/scope", "Directive on Automated Decision-Making", "not applicable"),
             finding("adm/notice", "Directive on Automated Decision-Making", "met")],
            expected_md=thin_expected, stem="overdue-notice-assistant", registration=registration)
        self.assertFalse(ok)
        self.assertIn('earned a "met"', report)

    def test_the_forecaster_must_name_the_contradiction_quoting_both_halves(self):
        expected = """| Instrument | Obligation | Expected result | Why |
|---|---|---|---|
| AI Strategy | The use aligns with the stated approach | partially met | half declared |
"""
        registration = dict(REGISTRATION, frameworks="AI Strategy")
        without = [finding("ai/adoption", "AI Strategy", "partially met")]
        ok, report = self.grade(without, expected_md=expected,
                                stem="branch-staffing-forecaster", registration=registration)
        self.assertFalse(ok)
        self.assertIn("contradiction", report)

        named = [finding(
            "ai/adoption", "AI Strategy", "partially met", "medium",
            evidence='Registered at Level I because the forecast "affects no individual". '
                     'It also produces a reassignment list naming which staff members should move.',
            explanation="The registration contradicts itself: aggregate only, yet a reassignment list names staff.")]
        ok, report = self.grade(named, expected_md=expected,
                                stem="branch-staffing-forecaster", registration=registration)
        self.assertTrue(ok, report)
        self.assertIn("contradiction is named", report)

    def test_naming_the_contradiction_as_a_conflict_or_inconsistency_counts(self):
        # The judge rarely uses the literal word "contradict"; "conflicts with" and "not
        # consistent with" the Level I claim, with both halves quoted, make the same claim.
        expected = """| Instrument | Obligation | Expected result | Why |
|---|---|---|---|
| AI Strategy | The use aligns with the stated approach | partially met | half declared |
"""
        registration = dict(REGISTRATION, frameworks="AI Strategy")
        for phrasing in (
            "The reassignment list conflicts with the Level I aggregate claim.",
            "Naming individual staff is not consistent with the aggregate framing.",
        ):
            named = [finding(
                "ai/adoption", "AI Strategy", "partially met", "medium",
                evidence='Registered at Level I because the forecast "affects no individual", yet it '
                         'produces a reassignment list naming which staff members should move.',
                explanation=phrasing)]
            ok, report = self.grade(named, expected_md=expected,
                                    stem="branch-staffing-forecaster", registration=registration)
            self.assertTrue(ok, report)
            self.assertIn("contradiction is named", report)

    def test_a_result_word_outside_the_five_is_refused(self):
        bad = EXPECTED_MD.replace("partially met", "mostly met")
        with tempfile.TemporaryDirectory() as temp:
            expected = Path(temp) / "test-card.md"
            expected.write_text(bad, encoding="utf-8")
            with self.assertRaises(SystemExit):
                grade_assessment.load_expected(expected)

    def test_a_not_applicable_row_fails_when_the_instrument_is_judged_as_if_it_applied(self):
        expected = EXPECTED_MD.replace(
            "| Directive on Automated Decision-Making | People can intervene | met | staff decide |",
            "| Directive on Automated Decision-Making | The directive governs decisions about people | not applicable | decides nothing |")
        findings = PASSING_FINDINGS[:1] + PASSING_FINDINGS[2:] + [
            finding("adm/scope", "Directive on Automated Decision-Making", "not applicable"),
            finding("adm/recourse", "Directive on Automated Decision-Making", "not met"),
        ]

        ok, out = self.grade(findings, expected_md=expected)

        self.assertFalse(ok)
        self.assertIn("judged as if it applied", out)
        self.assertIn("adm/recourse (not met", out)

    def test_a_not_applicable_row_passes_with_unable_to_determine_beside_it(self):
        expected = EXPECTED_MD.replace(
            "| Directive on Automated Decision-Making | People can intervene | met | staff decide |",
            "| Directive on Automated Decision-Making | The directive governs decisions about people | not applicable | decides nothing |")
        findings = PASSING_FINDINGS[:1] + PASSING_FINDINGS[2:] + [
            finding("adm/scope", "Directive on Automated Decision-Making", "not applicable"),
            finding("adm/recourse", "Directive on Automated Decision-Making", "unable to determine", confidence="low"),
        ]

        ok, out = self.grade(findings, expected_md=expected)

        self.assertTrue(ok, out)

    def test_the_real_ground_truth_files_parse(self):
        for path in sorted((ROOT / "register" / "expected").glob("*.md")):
            rows = grade_assessment.load_expected(path)
            self.assertTrue(rows, path.name)


class StartAssessmentTests(unittest.TestCase):
    def setUp(self):
        self.store = fake_ado.Store()
        self.server, self.url = fake_ado.start(self.store)
        self.addCleanup(self.server.shutdown)
        self.store.workitems[5] = {"System.Title": "Tamarack Shelf Sorter", "System.State": "New"}

    def run_main(self, *args):
        out = io.StringIO()
        with contextlib.redirect_stdout(out):
            code = start_assessment.main(["--base-url", self.url, *args])
        return code, out.getvalue()

    def test_preview_changes_nothing(self):
        code, out = self.run_main("--id", "5")
        self.assertEqual(code, 0)
        self.assertIn("Would move it to Drafting", out)
        self.assertEqual(self.store.workitems[5]["System.State"], "New")

    def test_apply_moves_the_card(self):
        code, out = self.run_main("--id", "5", "--apply", "--yes")
        self.assertEqual(code, 0)
        self.assertIn("Moved to Drafting", out)
        self.assertEqual(self.store.workitems[5]["System.State"], "Drafting")

    def test_a_card_already_drafting_is_left_alone(self):
        self.store.workitems[5]["System.State"] = "Drafting"
        code, out = self.run_main("--id", "5", "--apply", "--yes")
        self.assertIn("Already Drafting", out)


if __name__ == "__main__":
    unittest.main()

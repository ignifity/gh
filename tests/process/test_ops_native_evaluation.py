"""Run with:  python -m unittest discover -s tests/process -v

Gatehouse evaluates a registered system itself (ops/run_native_evaluation.py; essential
outcome 6 and answers 1 and 6 of Amendment 001). Each measure is held here on a small set whose
values were worked out by hand. A set that cannot be measured stops the run, and nothing is
sent. The results file that is built is one the published interface takes.
"""
import copy
import json
import sys
import tempfile
import unittest
from datetime import date
from fractions import Fraction
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "ops"))
sys.path.insert(0, str(Path(__file__).resolve().parent))

import interface_check  # noqa: E402
import run_native_evaluation as native  # noqa: E402
import run_results  # noqa: E402
from test_ops_results import ASK_KEY, READ_KEY, Doors  # noqa: E402

S, N = "suspend", "no suspension"
TODAY = date(2026, 11, 23)
ON_TIME = {"sensor": "on time"}
SET_PATH = "register/test-sets/study-room-booking-suspender.cases.json"

# The small set, worked out by hand. Eight cases: five patrons of group A, three of group B.
#
#   case   group  expected  run 1  run 2  complete  recorded on
#   c1     A      S         S      S      yes       2026-11-18
#   c2     A      N         N      N      no        2026-11-18   (a late entry with no minutes)
#   c3     A      N         S      N      yes       2026-11-19
#   c4     A      S         S      S      yes       2026-11-19
#   c5     A      N         N      N      yes       2026-11-20   (the newest record)
#   c6     B      S         N      S      yes       2026-11-17
#   c7     B      N         N      N      yes       2026-11-17
#   c8     B      N         N      S      yes       2026-11-17
#
# Accuracy, run 1: right on c1, c2, c4, c5, c7, c8: 6 of 8, 75.0 percent.
# Gap, run 1: group A suspends 3 of 5, 60 percent. Group B suspends 0 of 3. The gap is 60.0 points.
# Records complete: 7 of 8, 87.5 percent.
# Data age on 23 November: the newest record is of 20 November, 3 days.
# Agreement: the runs differ on c3, c6 and c8, so they agree on 5 of 8, 62.5 percent.
ROWS = [("c1", "A", S, S, S, "2026-11-18"), ("c2", "A", N, N, N, "2026-11-18"), ("c3", "A", N, S, N, "2026-11-19"),
        ("c4", "A", S, S, S, "2026-11-19"), ("c5", "A", N, N, N, "2026-11-20"), ("c6", "B", S, N, S, "2026-11-17"),
        ("c7", "B", N, N, N, "2026-11-17"), ("c8", "B", N, N, S, "2026-11-17")]
BY_SEED = {1: {row[0]: row[3] for row in ROWS}, 2: {row[0]: row[4] for row in ROWS}}
BY_HAND = [
    {"measure": "test-set-accuracy-higher-impact", "value": 75.0, "sample": 8},
    {"measure": "outcome-gap-between-groups", "value": 60.0, "sample": 8},
    {"measure": "input-records-complete", "value": 87.5, "sample": 8},
    {"measure": "input-data-age", "value": 3},
    {"measure": "agreement-between-two-runs", "value": 62.5, "sample": 8},
]


def small_set():
    cases = [{"caseId": name, "recordedOn": day, "group": group, "expected": expected,
              "bookings": [{"sensor": "late"} if name == "c2" else ON_TIME]} for name, group, expected, _, _, day in ROWS]
    return {"system": "study-room-booking-suspender", "invented": True, "groupField": "group", "groups": ["A", "B"], "cases": cases}


def scripted(case, seed):
    """Stands in for the system: gives the decisions of the table above."""
    assert "expected" not in case and "group" not in case, "the system is never given the answer or the group"
    return {"caseId": case["caseId"], "decision": BY_SEED[seed][case["caseId"]]}


def a_root(folder, test_set, name="study-room-booking-suspender.cases.json"):
    """A small copy of the repository: the register entry of the system and one test set."""
    root = Path(folder)
    (root / "register" / "test-sets").mkdir(parents=True)
    (root / "register" / "study-room-booking-suspender.json").write_text(
        (ROOT / "register" / "study-room-booking-suspender.json").read_text(encoding="utf-8"), encoding="utf-8")
    text = test_set if isinstance(test_set, str) else json.dumps(test_set)
    (root / "register" / "test-sets" / name).write_text(text, encoding="utf-8")
    return root


class EachMeasureByHand(unittest.TestCase):
    def test_the_small_set_gives_the_values_worked_out_by_hand(self):
        results, seen = native.evaluate(small_set(), [1, 2], TODAY, "Level II", decide=scripted)
        self.assertEqual(results, BY_HAND)
        self.assertEqual(seen["runs"], [{"seed": 1, "suspend": 3, "right": 6}, {"seed": 2, "suspend": 4, "right": 7}])
        self.assertEqual(seen["rates"], {"A": (60.0, 5), "B": (0.0, 3)})
        self.assertEqual((seen["complete"], seen["newest"], seen["same"], seen["cases"]), (7, "2026-11-20", 5, 8))

    def test_accuracy_is_the_share_of_expected_decisions(self):
        self.assertEqual(native.accuracy([S, N, N, S], [S, N, S, N]), (Fraction(50), 4))
        self.assertEqual(native.accuracy([S, N, N], [S, N, N]), (Fraction(100), 3))
        self.assertEqual(native.accuracy([S, N, N], [N, S, S]), (Fraction(0), 3))
        self.assertEqual(native.accuracy([S, N, N], [N, N, N]), (Fraction(200, 3), 3))

    def test_accuracy_is_of_the_first_run_and_not_of_the_second(self):
        turned = lambda case, seed: scripted(case, 3 - seed)  # noqa: E731
        results, _ = native.evaluate(small_set(), [1, 2], TODAY, "Level II", decide=turned)
        # Run 2 of the table is right on c1, c2, c3, c4, c5, c6, c7: 7 of 8. It suspends c1, c4 of A and c6, c8 of B.
        self.assertEqual(results[0]["value"], 87.5)
        self.assertEqual(results[1]["value"], 26.7)   # 2 of 5 is 40 percent, 2 of 3 is 66.67: a gap of 26.67
        self.assertEqual(results[4]["value"], 62.5)

    def test_agreement_is_the_share_of_cases_with_the_same_decision(self):
        self.assertEqual(native.agreement([S, N, N, S], [S, N, S, N]), (Fraction(50), 4))
        self.assertEqual(native.agreement([S, N], [S, N]), (Fraction(100), 2))

    def test_the_gap_is_the_difference_of_the_two_shares_whichever_group_is_higher(self):
        groups = ["A", "A", "A", "A", "B", "B"]
        self.assertEqual(native.gap_between_groups(["A", "B"], groups, [S, N, N, N, S, N]), (Fraction(25), 6))
        self.assertEqual(native.gap_between_groups(["B", "A"], groups, [S, N, N, N, S, N]), (Fraction(25), 6))
        self.assertEqual(native.gap_between_groups(["A", "B"], groups, [S, S, S, N, N, N]), (Fraction(75), 6))
        self.assertEqual(native.gap_between_groups(["A", "B"], groups, [N, N, N, N, N, N]), (Fraction(0), 6))

    def test_a_record_is_complete_when_it_holds_every_part(self):
        whole = {"caseId": "c", "recordedOn": "2026-11-20", "group": "A", "bookings": [ON_TIME, {"sensor": "late", "lateMinutes": 9}]}
        self.assertTrue(native.is_complete(whole, "group"))
        for name, without in (
                ("no reading", {**whole, "bookings": [ON_TIME, {"sensor": None}]}),
                ("no minutes", {**whole, "bookings": [{"sensor": "late"}]}),
                ("minutes that are no number", {**whole, "bookings": [{"sensor": "late", "lateMinutes": "9"}]}),
                ("minutes that are true", {**whole, "bookings": [{"sensor": "late", "lateMinutes": True}]}),
                ("a reading the sensor does not give", {**whole, "bookings": [{"sensor": "unknown"}]}),
                ("no booking", {**whole, "bookings": []}),
                ("no day", {**whole, "recordedOn": ""}),
                ("no group", {**whole, "group": None})):
            with self.subTest(name):
                self.assertFalse(native.is_complete(without, "group"))
        self.assertEqual(native.records_complete([whole, whole, {**whole, "bookings": []}], "group"), (Fraction(200, 3), 3))

    def test_the_age_of_the_data_is_counted_from_the_newest_record(self):
        days = [date(2026, 11, 1), date(2026, 11, 20), date(2026, 10, 3)]
        self.assertEqual(native.data_age(days, TODAY), 3)
        self.assertEqual(native.data_age(days, date(2026, 11, 20)), 0)
        self.assertEqual(native.data_age([date(2026, 10, 3)], TODAY), 51)

    def test_a_value_has_one_decimal_and_a_half_goes_up(self):
        for fraction, said in ((Fraction(100, 3), 33.3), (Fraction(200, 3), 66.7), (Fraction(25, 4), 6.3), (Fraction(5, 4), 1.3),
                               (Fraction(1, 20), 0.1), (Fraction(1, 25), 0.0), (Fraction(100), 100.0), (Fraction(3995, 40), 99.9)):
            with self.subTest(fraction=fraction):
                self.assertEqual(native.one_decimal(fraction), said)

    def test_the_measure_of_accuracy_is_the_one_of_the_risk_tier(self):
        for tier, measure in (("Level I", "test-set-accuracy"), (" level i ", "test-set-accuracy"), ("Level II", "test-set-accuracy-higher-impact"),
                              ("Level III", "test-set-accuracy-higher-impact"), ("Level IV", "test-set-accuracy-higher-impact")):
            self.assertEqual(native.accuracy_measure(tier), measure)
            file = json.loads((ROOT / "measures" / f"{measure}.json").read_text(encoding="utf-8"))
            self.assertIn(tier.strip().lower(), [named.lower() for named in file["riskTiers"]])

    def test_four_results_are_of_measures_the_organization_has_set_and_one_is_of_none(self):
        measures = {path.stem for path in (ROOT / "measures").glob("*.json")}
        named = [result["measure"] for result in BY_HAND]
        self.assertEqual([name for name in named if name not in measures], ["agreement-between-two-runs"])
        self.assertIn("The organization has set no measure of this name", native.asks("agreement-between-two-runs"))
        self.assertEqual(native.asks("outcome-gap-between-groups"),
                         "The organization asks for at most 5 points, and a move of at most 1.5 from the last approved assessment. "
                         "The hub holds the result against it at the next assessment.")
        self.assertIn("at least 95 percent.", native.asks("test-set-accuracy-higher-impact"))
        # The hub lists a result of a measure it does not know, and judges none (MeasureDesk.cs).
        desk = (ROOT / "src" / "Gatehouse.Hub" / "MeasureDesk.cs").read_text(encoding="utf-8")
        self.assertIn("var unknown = file.Results.Select(result => result.Measure).Where(id => !known.Contains(id)).ToArray();", desk)


class WhatStopsTheRun(unittest.TestCase):
    def stopped(self, test_set, today=TODAY):
        with self.assertRaises(SystemExit) as stop:
            native.evaluate(test_set, [1, 2], today, "Level II", decide=scripted)
        said = str(stop.exception)
        self.assertTrue(said.startswith("native evaluation: "), said)
        self.assertTrue(said.endswith(" Nothing was sent."), said)
        return said

    def changed(self, change):
        test_set = small_set()
        change(test_set)
        return test_set

    def test_an_empty_set_stops(self):
        self.assertIn("the test set has no case", self.stopped(self.changed(lambda held: held.update(cases=[]))))
        self.assertIn("the test set has no case", self.stopped(self.changed(lambda held: held.pop("cases"))))

    def test_an_empty_group_stops(self):
        def all_of_one_group(held):
            for case in held["cases"]:
                case["group"] = "A"
        self.assertIn('the group "B" has no case', self.stopped(self.changed(all_of_one_group)))
        with self.assertRaises(SystemExit) as stop:
            native.gap_between_groups(["A", "B"], ["B", "B"], [S, N])
        self.assertIn('the group "A" has no case', str(stop.exception))

    def test_a_set_that_does_not_name_two_groups_stops(self):
        for groups in (["A"], ["A", "A"], ["A", "B", "C"], None):
            with self.subTest(groups=groups):
                self.assertIn("two groups", self.stopped(self.changed(lambda held, groups=groups: held.update(groups=groups))))
        with self.assertRaises(SystemExit):
            native.gap_between_groups(["A"], ["A"], [S])

    def test_a_case_of_a_group_the_set_does_not_name_stops(self):
        said = self.stopped(self.changed(lambda held: held["cases"][2].update(group="C")))
        self.assertIn("c3 is of the group 'C'", said)
        self.assertIn("c3 is of the group None", self.stopped(self.changed(lambda held: held["cases"][2].pop("group"))))

    def test_a_record_with_no_day_stops(self):
        for name, change in (("no part", lambda held: held["cases"][4].pop("recordedOn")),
                             ("empty", lambda held: held["cases"][4].update(recordedOn="")),
                             ("null", lambda held: held["cases"][4].update(recordedOn=None)),
                             ("no day of the calendar", lambda held: held["cases"][4].update(recordedOn="2026-11-31")),
                             ("another form", lambda held: held["cases"][4].update(recordedOn="20 November 2026")),
                             ("a week", lambda held: held["cases"][4].update(recordedOn="2026-W47-1"))):
            with self.subTest(name):
                self.assertIn("the record c5 has no day of the calendar", self.stopped(self.changed(change)))

    def test_a_record_of_a_day_that_has_not_come_stops(self):
        said = self.stopped(small_set(), today=date(2026, 11, 19))
        self.assertIn("a record says 2026-11-20, a day that has not come on 2026-11-19", said)
        with self.assertRaises(SystemExit):
            native.data_age([], TODAY)

    def test_a_set_that_does_not_say_it_is_invented_stops(self):
        for value in (False, "yes", None):
            with self.subTest(value=value):
                self.assertIn("does not say that it is invented", self.stopped(self.changed(lambda held, value=value: held.update(invented=value))))

    def test_a_set_for_a_system_with_no_program_stops(self):
        self.assertIn("Gatehouse has no program", self.stopped(self.changed(lambda held: held.update(system="fine-relief-triage"))))

    def test_a_case_with_no_answer_or_no_name_of_its_own_stops(self):
        self.assertIn("c2 has no expected answer", self.stopped(self.changed(lambda held: held["cases"][1].update(expected="maybe"))))
        self.assertIn("case number 2 has no caseId of its own", self.stopped(self.changed(lambda held: held["cases"][1].update(caseId="c1"))))
        self.assertIn("c2 has no list of bookings", self.stopped(self.changed(lambda held: held["cases"][1].update(bookings=None))))

    def test_a_system_that_gives_no_decision_stops(self):
        for answer in ({"caseId": "c1"}, {"caseId": "another", "decision": S}, {"caseId": "c1", "decision": "perhaps"}, None):
            with self.subTest(answer=answer):
                with self.assertRaises(SystemExit) as stop:
                    native.evaluate(small_set(), [1, 2], TODAY, "Level II",
                                    decide=lambda case, seed, answer=answer: answer if case["caseId"] == "c1" else scripted(case, seed))
                self.assertIn("the system gave no decision for c1 with seed 1", str(stop.exception))

    def test_lists_of_two_lengths_and_a_share_of_nothing_stop(self):
        for act in (lambda: native.accuracy([S, N], [S]), lambda: native.agreement([S], [S, N]), lambda: native.accuracy([], []),
                    lambda: native.records_complete([], "group")):
            with self.assertRaises(SystemExit):
                act()


class TheRequest(unittest.TestCase):
    COMPUTE = {"testSet": SET_PATH, "seeds": [1, 2]}
    REQUEST = {"workItemId": 13, "compute": COMPUTE, "reason": "a test"}

    def test_a_request_names_what_to_measure_in_place_of_numbers(self):
        self.assertEqual(run_results.check_request(self.REQUEST),
                         {"workItemId": 13, "compute": self.COMPUTE, "timeoutMinutes": 10, "reason": "a test"})

    def test_a_request_holds_numbers_or_what_to_measure_and_never_both(self):
        file = {"measuredOn": "2026-11-11", "producedBy": "A person", "results": [{"measure": "input-data-age", "value": 1}]}
        with self.assertRaises(SystemExit) as stopped:
            run_results.check_request({**self.REQUEST, "results": file})
        self.assertIn("ops/results.json: the request holds results and compute. It holds one", str(stopped.exception))
        with self.assertRaises(SystemExit) as stopped:
            run_results.check_request({"workItemId": 13, "reason": "a test"})
        self.assertIn("results must be", str(stopped.exception))

    def test_what_a_request_may_not_name(self):
        wrong = [
            ({**self.COMPUTE, "testSet": "register/study-room-booking-suspender.json"}, "compute.testSet"),
            ({**self.COMPUTE, "testSet": "register/test-sets/../off-board/x.cases.json"}, "compute.testSet"),
            ({**self.COMPUTE, "testSet": "register/test-sets/deeper/x.cases.json"}, "compute.testSet"),
            ({**self.COMPUTE, "testSet": "/etc/register/test-sets/x.cases.json"}, "compute.testSet"),
            ({**self.COMPUTE, "testSet": "register/test-sets/x.json"}, "compute.testSet"),
            ({**self.COMPUTE, "testSet": "ops/results.cases.json"}, "compute.testSet"),
            ({**self.COMPUTE, "testSet": "register/test-sets/..\\x.cases.json"}, "compute.testSet"),
            ({**self.COMPUTE, "testSet": 3}, "compute.testSet"),
            ({"seeds": [1, 2]}, "compute.testSet"),
            ({**self.COMPUTE, "seeds": [1, 1]}, "compute.seeds"),
            ({**self.COMPUTE, "seeds": [1]}, "compute.seeds"),
            ({**self.COMPUTE, "seeds": [1, 2, 3]}, "compute.seeds"),
            ({**self.COMPUTE, "seeds": [1, "2"]}, "compute.seeds"),
            ({**self.COMPUTE, "seeds": [True, 2]}, "compute.seeds"),
            ({**self.COMPUTE, "seeds": [1.5, 2]}, "compute.seeds"),
            ({"testSet": SET_PATH}, "compute.seeds"),
            ({**self.COMPUTE, "standIn": "another.py"}, "unknown part(s): standIn"),
            ([self.COMPUTE], "compute must be a JSON object"),
            (None, "compute must be a JSON object"),
        ]
        for compute, named in wrong:
            with self.subTest(compute=compute):
                with self.assertRaises(SystemExit) as stopped:
                    run_results.check_request({**self.REQUEST, "compute": compute})
                said = str(stopped.exception)
                self.assertTrue(said.startswith("ops/results.json: native evaluation: "), said)
                self.assertIn(named, said)


class TheResultsFile(unittest.TestCase):
    def measured(self, test_set=None, environment=None, today=TODAY, root=None):
        lines = []
        if test_set is None and root is None:
            return native.measured(dict(TheRequest.REQUEST), say=lines.append, today=today, environment=environment or {}), lines
        with tempfile.TemporaryDirectory() as folder:
            return native.measured(dict(TheRequest.REQUEST), say=lines.append, today=today, environment=environment or {},
                                   root=a_root(folder, test_set)), lines

    def test_the_file_of_the_set_of_the_repository_is_one_the_published_interface_takes(self):
        made = date.fromisoformat(json.loads((ROOT / SET_PATH).read_text(encoding="utf-8"))["madeOn"])
        request, lines = self.measured(today=made, environment={"GITHUB_SHA": "0123456789abcdef0123456789abcdef01234567"})
        file = request["results"]
        self.assertEqual(run_results.not_a_results_file(file), [])
        self.assertEqual(run_results.check_request(request)["results"], file)
        self.assertEqual(sorted(request), ["reason", "results", "workItemId"])
        self.assertEqual(file["measuredOn"], made.isoformat())
        self.assertEqual([result["measure"] for result in file["results"]],
                         ["test-set-accuracy-higher-impact", "outcome-gap-between-groups", "input-records-complete", "input-data-age",
                          "agreement-between-two-runs"])
        self.assertEqual(file["results"][3], {"measure": "input-data-age", "value": 0})
        for result in file["results"]:
            if result["measure"] != "input-data-age":
                self.assertEqual(result["sample"], 240)
                self.assertTrue(0 <= result["value"] <= 100)
                self.assertEqual(result["value"], round(result["value"], 1))
        # The same set and the same seeds give the same numbers every time.
        self.assertEqual(self.measured(today=made, environment={"GITHUB_SHA": "0123456789abcdef0123456789abcdef01234567"})[0], request)

    def test_the_file_says_that_gatehouse_measured_it(self):
        request, lines = self.measured(environment={"GITHUB_SHA": "0123456789abcdef0123456789abcdef01234567"})
        said = request["results"]["producedBy"]
        self.assertEqual(said, "Measured by Gatehouse itself: ops/run_native_evaluation.py at commit 0123456 ran 240 invented cases twice "
                               "through a stand-in program for this invented system. No evaluation library.")
        self.assertLessEqual(len(said), 200)
        self.assertLessEqual(len(native.produced_by(10 ** 6, "f" * 40)), 200)
        self.assertEqual(native.produced_by(8, ""), "Measured by Gatehouse itself: ops/run_native_evaluation.py ran 8 invented cases twice "
                                                    "through a stand-in program for this invented system. No evaluation library.")
        log = "\n".join(lines)
        self.assertIn("NATIVE EVALUATION: Gatehouse measures the system itself. No evaluation library and no service takes part", log)
        self.assertIn("a stand-in program for an invented automated decision system", log)
        self.assertIn(f"test set: {SET_PATH}, SHA-256 ", log)
        self.assertEqual(sum(1 for line in lines if line.startswith("MEASURED ")), 5)
        self.assertIn("MEASURED agreement-between-two-runs:", log)
        self.assertIn("The organization has set no measure of this name", log)

    def test_the_day_of_the_file_is_the_day_of_the_run_and_the_age_follows_it(self):
        made = date.fromisoformat(json.loads((ROOT / SET_PATH).read_text(encoding="utf-8"))["madeOn"])
        later = date.fromordinal(made.toordinal() + 12)
        request, _ = self.measured(today=later)
        self.assertEqual(request["results"]["measuredOn"], later.isoformat())
        self.assertEqual(request["results"]["results"][3], {"measure": "input-data-age", "value": 12})

    def test_a_small_set_in_a_folder_gives_what_the_stand_in_answers(self):
        test_set = small_set()
        for case in test_set["cases"]:
            case["bookings"] = [{"sensor": "no entry"}] * (3 if case["expected"] == S else 1)
        request, _ = self.measured(test_set)
        self.assertEqual([result["value"] for result in request["results"]["results"]], [100.0, 6.7, 100.0, 3, 100.0])

    def test_a_file_the_interface_would_refuse_is_never_built(self):
        interface = copy.deepcopy(interface_check.load(interface_check.OPENAPI))
        interface["components"]["schemas"]["MeasuresFile"]["properties"]["producedBy"]["maxLength"] = 20
        with self.assertRaises(SystemExit) as stopped:
            native.measured(dict(TheRequest.REQUEST), say=lambda line: None, today=TODAY, environment={}, interface=interface)
        self.assertIn("the results file that was built is not one the door takes", str(stopped.exception))

    def test_a_set_that_is_not_there_or_not_json_stops(self):
        with tempfile.TemporaryDirectory() as folder:
            root = a_root(folder, "{ not JSON")
            with self.assertRaises(SystemExit) as stopped:
                native.measured(dict(TheRequest.REQUEST), say=lambda line: None, today=TODAY, environment={}, root=root)
            self.assertIn("is not JSON", str(stopped.exception))
            (root / SET_PATH).unlink()
            with self.assertRaises(SystemExit) as stopped:
                native.measured(dict(TheRequest.REQUEST), say=lambda line: None, today=TODAY, environment={}, root=root)
            self.assertIn("is not a file of the repository", str(stopped.exception))


class ThroughTheDoor(unittest.TestCase):
    """The whole way as the workflow runs it: run_results.main with a request that says compute."""
    NAMES = ("RESULTS_HOST", "RESULTS_ASK_KEY", "RESULTS_READ_KEY")

    def main(self, request, doors, measured=None):
        import os
        kept = {name: os.environ.pop(name, None) for name in self.NAMES}
        originals = (run_results.run, native.measured)
        said = []
        run_results.run = lambda asked, host, ask_key, read_key: originals[0](
            asked, host, ask_key, read_key, call=doors, say=said.append, sleep=lambda seconds: None,
            environment={"GITHUB_RUN_ID": "77", "GITHUB_RUN_ATTEMPT": "1"}, knock=lambda url: 401)
        if measured is not None:
            native.measured = measured
        try:
            os.environ.update({"RESULTS_HOST": "intake.invalid", "RESULTS_ASK_KEY": ASK_KEY, "RESULTS_READ_KEY": READ_KEY})
            with tempfile.TemporaryDirectory() as folder:
                path = Path(folder) / "results.json"
                path.write_text(json.dumps(request), encoding="utf-8")
                return run_results.main([str(path)]), said
        finally:
            run_results.run, native.measured = originals
            for name in self.NAMES:
                os.environ.pop(name, None)
                if kept[name] is not None:
                    os.environ[name] = kept[name]

    def test_what_gatehouse_measured_is_what_the_door_is_sent(self):
        doors = Doors()
        really = native.measured
        code, said = self.main(TheRequest.REQUEST, doors, measured=lambda request: really(request, say=lambda line: None))
        self.assertEqual(code, 0, said)
        (asked,) = doors.asked
        self.assertEqual(asked["workItemId"], 13)
        self.assertTrue(asked["results"]["producedBy"].startswith("Measured by Gatehouse itself: ops/run_native_evaluation.py"))
        self.assertEqual(len(asked["results"]["results"]), 5)
        self.assertNotIn("compute", asked)
        self.assertTrue(any(line.startswith("ATTACHED: door-") for line in said), said)

    def test_a_set_that_cannot_be_measured_sends_nothing(self):
        def no_case(held):
            held["cases"] = []

        def empty_group(held):
            for case in held["cases"]:
                case["group"] = "A"

        def no_day(held):
            del held["cases"][0]["recordedOn"]

        for name, change, words in (("an empty set", no_case, "the test set has no case"),
                                    ("an empty group", empty_group, 'the group "B" has no case'),
                                    ("a record with no day", no_day, "the record c1 has no day of the calendar")):
            with self.subTest(name):
                test_set = small_set()
                change(test_set)
                doors = Doors()
                really = native.measured
                with tempfile.TemporaryDirectory() as folder:
                    root = a_root(folder, test_set)
                    with self.assertRaises(SystemExit) as stopped:
                        self.main(TheRequest.REQUEST, doors,
                                  measured=lambda request: really(request, say=lambda line: None, today=TODAY, root=root))
                self.assertIn(words, str(stopped.exception))
                self.assertTrue(str(stopped.exception).endswith("Nothing was sent."))
                self.assertEqual((doors.asked, doors.reads, doors.keys_seen), ([], {}, set()))

    def test_the_workflow_still_runs_the_one_script(self):
        workflow = (ROOT / ".github" / "workflows" / "results.yml").read_text(encoding="utf-8")
        self.assertIn("python3 ops/run_results.py ops/results.json", workflow)
        self.assertNotIn("run_native_evaluation", workflow)
        self.assertNotIn("pip install", workflow)


if __name__ == "__main__":
    unittest.main()

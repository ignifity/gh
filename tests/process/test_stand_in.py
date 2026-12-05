"""Run with:  python -m unittest discover -s tests/process -v

The stand-in program for the invented Tamarack Study Room Booking Suspender
(ops/stand_in_booking_suspender.py), and the invented test set it is given
(register/test-sets/). The stand-in follows the register entry: a booking nobody entered is
missed, a seeded part decides a late entry near the limit, and three missed bookings suspend.
The same seed gives the same answers every time.
"""
import ast
import hashlib
import json
import sys
import unittest
from datetime import date
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "ops"))

import make_booking_test_set  # noqa: E402
import run_native_evaluation  # noqa: E402
import stand_in_booking_suspender as stand_in  # noqa: E402

SET = ROOT / "register" / "test-sets" / "study-room-booking-suspender.cases.json"
ON_TIME, NO_ENTRY = {"sensor": "on time"}, {"sensor": "no entry"}


def late(minutes):
    return {"sensor": "late", "lateMinutes": minutes}


def case(*bookings, name="case-a"):
    return {"caseId": name, "recordedOn": "2026-11-20", "bookings": list(bookings)}


def the_set():
    return json.loads(SET.read_text(encoding="utf-8"))


class TheStandIn(unittest.TestCase):
    def test_one_seed_gives_the_same_answers_every_time(self):
        cases = the_set()["cases"]
        first = [stand_in.decide(one, 7) for one in cases]
        self.assertEqual(first, [stand_in.decide(one, 7) for one in cases])
        self.assertEqual(first, [stand_in.decide(json.loads(json.dumps(one)), 7) for one in cases])

    def test_another_seed_gives_other_answers_near_the_limit_and_only_there(self):
        near = [case(NO_ENTRY, NO_ENTRY, late(15), name=f"case-{number}") for number in range(60)]
        decisions = {seed: [stand_in.decide(one, seed)["decision"] for one in near] for seed in (1, 2)}
        self.assertNotEqual(decisions[1], decisions[2])
        self.assertEqual({stand_in.SUSPEND, stand_in.NO_SUSPENSION}, set(decisions[1]))
        far = [case(NO_ENTRY, NO_ENTRY, late(30), ON_TIME, late(3), name=f"case-{number}") for number in range(60)]
        self.assertEqual([stand_in.decide(one, 1) for one in far], [stand_in.decide(one, 2) for one in far])

    def test_the_seeded_part_moves_the_minutes_by_at_most_four(self):
        moves = {stand_in.move(seed, f"case-{number}", booking) for seed in (1, 2) for number in range(100) for booking in range(5)}
        self.assertEqual(moves, set(range(-4, 5)))
        # The move is a hash, the same on every machine: these three were worked out once.
        digest = hashlib.sha256(b"1|case-001|0").hexdigest()
        self.assertEqual(stand_in.move(1, "case-001", 0), int(digest[:8], 16) % 9 - 4)

    def test_three_missed_bookings_suspend_and_two_do_not(self):
        for seed in range(20):
            with self.subTest(seed=seed):
                self.assertEqual(stand_in.decide(case(NO_ENTRY, ON_TIME, NO_ENTRY, NO_ENTRY), seed),
                                 {"caseId": "case-a", "decision": "suspend", "missedCounted": 3})
                self.assertEqual(stand_in.decide(case(NO_ENTRY, ON_TIME, NO_ENTRY), seed),
                                 {"caseId": "case-a", "decision": "no suspension", "missedCounted": 2})

    def test_a_late_entry_far_from_the_limit_is_decided_the_same_by_every_seed(self):
        for seed in range(40):
            with self.subTest(seed=seed):
                # 20 minutes late less 4 is still over 15. 11 minutes late plus 4 is not over 15.
                self.assertEqual(stand_in.decide(case(late(20), late(20), late(20)), seed)["missedCounted"], 3)
                self.assertEqual(stand_in.decide(case(late(11), late(11), late(11)), seed)["missedCounted"], 0)

    def test_a_booking_with_no_reading_is_not_counted_as_missed(self):
        without = case(NO_ENTRY, NO_ENTRY, {"sensor": None}, {"sensor": "late", "lateMinutes": None}, {"sensor": "late"}, {})
        self.assertEqual(stand_in.decide(without, 1)["missedCounted"], 2)

    def test_it_reads_neither_the_expected_answer_nor_the_group(self):
        for one in the_set()["cases"][:40]:
            seen = run_native_evaluation.as_the_system_sees(one, "ageBand")
            self.assertEqual(sorted(seen), ["bookings", "caseId", "recordedOn"])
            turned = {**one, "expected": "suspend" if one["expected"] != "suspend" else "no suspension", "ageBand": "another"}
            self.assertEqual(stand_in.decide(one, 3), stand_in.decide(turned, 3))
            self.assertEqual(stand_in.decide(one, 3), stand_in.decide(seen, 3))

    def test_it_uses_the_standard_library_alone_and_says_what_it_is(self):
        for name in ("stand_in_booking_suspender.py", "run_native_evaluation.py", "make_booking_test_set.py"):
            text = (ROOT / "ops" / name).read_text(encoding="utf-8")
            imported = set()
            for node in ast.walk(ast.parse(text)):
                if isinstance(node, ast.Import):
                    imported.update(alias.name.split(".")[0] for alias in node.names)
                elif isinstance(node, ast.ImportFrom):
                    imported.add(node.module.split(".")[0])
            self.assertLessEqual(imported, {"argparse", "hashlib", "json", "os", "random", "re", "sys", "datetime", "decimal", "fractions",
                                            "pathlib", "interface_check", "stand_in_booking_suspender"}, name)
        said = stand_in.__doc__
        self.assertIn("A stand-in program for an invented automated decision system", said)
        self.assertIn("It is no model and no product, and it was not made to pass a measure", said)


class TheTestSet(unittest.TestCase):
    def test_the_file_is_what_the_generator_writes_for_its_day(self):
        held = the_set()
        self.assertEqual(SET.read_text(encoding="utf-8"), make_booking_test_set.text(held["madeOn"]))
        self.assertEqual((held["seed"], len(held["cases"])), (make_booking_test_set.SEED, make_booking_test_set.CASES))

    def test_it_says_that_it_is_invented_and_is_one_the_evaluation_takes(self):
        held = the_set()
        self.assertIs(held["invented"], True)
        self.assertEqual(held["system"], "study-room-booking-suspender")
        self.assertTrue((ROOT / "register" / f"{held['system']}.json").is_file())
        made = date.fromisoformat(held["madeOn"])
        days = run_native_evaluation.check_test_set(held, made)
        self.assertEqual(set(days), {made})
        for one in held["cases"]:
            self.assertEqual(sorted(one), ["ageBand", "bookings", "caseId", "expected", "recordedOn"])
            self.assertTrue(4 <= len(one["bookings"]) <= 12, one["caseId"])

    def test_the_expected_answer_is_the_rule_of_the_library_on_every_complete_record(self):
        for one in the_set()["cases"]:
            if not run_native_evaluation.is_complete(one, "ageBand"):
                continue
            missed = sum(1 for reading in one["bookings"]
                         if reading["sensor"] == "no entry" or (reading["sensor"] == "late" and reading["lateMinutes"] > 15))
            self.assertEqual(one["expected"], "suspend" if missed >= 3 else "no suspension", one["caseId"])

    def test_the_folder_says_what_it_holds(self):
        readme = (ROOT / "register" / "test-sets" / "README.md").read_text(encoding="utf-8")
        for words in ("Every case here is invented", "ops/make_booking_test_set.py", "recordedOn", "A merge that changes this folder does not deploy"):
            self.assertIn(words, readme)

    def test_a_merge_that_changes_the_folder_does_not_deploy_and_the_hub_does_not_ship_it(self):
        deploy = (ROOT / ".github" / "workflows" / "deploy.yml").read_text(encoding="utf-8")
        paths = deploy[deploy.index("paths:"):deploy.index("permissions:")]
        self.assertIn("- 'register/*.json'", paths)
        self.assertIn("- 'register/off-board/**'", paths)
        self.assertNotIn("register/**", paths)
        self.assertNotIn("test-sets", paths)
        self.assertNotIn("ops/", paths)
        project = (ROOT / "src" / "Gatehouse.Hub" / "Gatehouse.Hub.csproj").read_text(encoding="utf-8")
        self.assertNotIn("test-sets", project)
        self.assertNotIn("register/**", project)


if __name__ == "__main__":
    unittest.main()

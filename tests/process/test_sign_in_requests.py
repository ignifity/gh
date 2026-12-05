"""Run with:  python -m unittest discover -s tests/process -v

What the pull request holds that follows a deploy of the operator in step 19 of infra/deploy.md
(scripts/sign_in_requests.py; docs/data-control-design.md, decision 19).

The operator turns the sign in at the doors on in parts. After each deploy the session merges
one pull request: the rules say what the door now asks of a caller, the data check reads the
live settings back against that sentence, and a read shows that the door does what it says.
The script writes the rule and the requests of that pull request. These tests hold what it
writes: the sentence of each state is, to the sign, the one the data check forms from what the
template writes for the deploy of the block that leaves that state; the rules it writes are
rules the check takes, with a reason that fits; each request is one its script takes; nothing
else of the rules changes; and an argument that is refused writes nothing.

The compiler is `az bicep` in CI, where a missing one is a failure. On a machine without it the
tests that compile are skipped; set BICEP to the path of a Bicep CLI to run them.
"""
import json
import re
import shutil
import sys
import tempfile
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "scripts"))
sys.path.insert(0, str(ROOT / "ops"))
sys.path.insert(0, str(Path(__file__).resolve().parent))

import door_sign_in  # noqa: E402
import run_data_check  # noqa: E402
import run_read  # noqa: E402
import run_reassessment  # noqa: E402
import sign_in_requests  # noqa: E402
import test_doors_sign_in_template as template_tests  # noqa: E402
import test_ops_data_check as check_tests  # noqa: E402

DAY = "16 November 2026"
SIGNS = "0bfc761d32b9"
BECAUSE = "Azure DevOps was refused at the door of the service hook"
FILES = ("rules/data-rules.json", "ops/data-check.json", "ops/read.json", "ops/reassessment.json", "infra/05-appconfig.bicep")
AN_ID = re.compile(r"[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}")
# The five deploys of the block of the operator, in its order, as the arguments that follow each.
AFTER_EACH_DEPLOY = (
    ["nobody", "--day", DAY],
    ["pipeline", "--day", DAY, "--signs", SIGNS],
    ["nobody", "--day", DAY, "--by-the-code", "--because", BECAUSE],
    ["pipeline", "--day", DAY, "--signs", SIGNS, "--by-the-code", "--because", BECAUSE],
    ["off", "--day", DAY, "--because", BECAUSE],
)


class InACopy(unittest.TestCase):
    """Each test works in a folder of its own that holds the five files the script reads."""

    def setUp(self):
        self.folder = tempfile.TemporaryDirectory()
        self.addCleanup(self.folder.cleanup)
        self.root = Path(self.folder.name)
        for name in FILES:
            (self.root / name).parent.mkdir(parents=True, exist_ok=True)
            shutil.copyfile(ROOT / name, self.root / name)

    def run_it(self, *argv):
        said = []
        code = sign_in_requests.main(list(argv), say=said.append, root=self.root)
        return code, said

    def text(self, name):
        return (self.root / name).read_text(encoding="utf-8")

    def rule(self):
        (entry,) = [one for one in json.loads(self.text("rules/data-rules.json"))["access"]["signIn"] if one["app"] == "gatehousefn"]
        return entry

    def unchanged(self):
        return all(self.text(name) == (ROOT / name).read_text(encoding="utf-8") for name in FILES)


class WhatItWrites(InACopy):
    def test_after_part_b_the_rules_say_that_nobody_may_call_and_a_read_expects_the_refusal(self):
        code, said = self.run_it("nobody", "--day", DAY)
        self.assertEqual(code, 0)
        self.assertEqual(self.rule()["asks"], check_tests.NOBODY_MAY)
        read = run_read.check_request(json.loads(self.text("ops/read.json")))
        self.assertEqual((read["systems"], read["expectNotOnTheList"]), ([{"workItemId": 13}], True))
        self.assertEqual(self.text("ops/reassessment.json"), (ROOT / "ops" / "reassessment.json").read_text(encoding="utf-8"))
        self.assertIn("WROTE: rules/data-rules.json, ops/data-check.json, ops/read.json", said)
        self.assertIn("THE MERGE STARTS: data-check, read", said)

    def test_after_part_c_the_rules_name_the_pipeline_by_its_signs_and_a_preview_expects_them(self):
        code, said = self.run_it("pipeline", "--day", DAY, "--signs", SIGNS)
        self.assertEqual(code, 0)
        self.assertEqual(self.rule()["asks"], check_tests.START + check_tests.BY_THE_PLATFORM + f"Callers: gatehouse-deploy ({SIGNS}).")
        read = run_read.check_request(json.loads(self.text("ops/read.json")))
        self.assertEqual(read["systems"], [{"workItemId": 13}])
        self.assertNotIn("expectNotOnTheList", read)
        preview = run_reassessment.check_request(json.loads(self.text("ops/reassessment.json")))
        self.assertEqual((preview["mode"], preview["expectSignedIn"], preview["expectFlagged"]), ("preview", SIGNS, []))
        self.assertEqual(preview["snapshotId"], run_reassessment.seeded_snapshot(ROOT / "infra" / "05-appconfig.bicep"))
        self.assertIn("THE MERGE STARTS: data-check, read, reassessment", said)

    def test_after_the_way_back_the_rules_say_again_that_the_door_asks_for_no_sign_in(self):
        self.run_it("pipeline", "--day", DAY, "--signs", SIGNS)
        code, _ = self.run_it("off", "--day", "17 November 2026", "--because", BECAUSE)
        self.assertEqual(code, 0)
        self.assertEqual(self.rule()["asks"], check_tests.OFF)
        self.assertIn(f"took the way back on 17 November 2026, because {BECAUSE} (", self.rule()["why"])
        self.assertNotIn("expectNotOnTheList", json.loads(self.text("ops/read.json")))

    def test_a_reason_is_taken_with_or_without_its_full_stop_and_with_any_spaces(self):
        self.run_it("off", "--day", DAY, "--because", f"  {BECAUSE.replace(' ', '  ')}. ")
        self.assertIn(f"because {BECAUSE} (infra/deploy.md, step 19; infra/09-intake.bicep;", self.rule()["why"])

    def test_each_state_is_rules_the_check_takes_with_a_reason_that_fits(self):
        turned_on = check_tests.SignInRules.TURNED_ON
        for argv in AFTER_EACH_DEPLOY:
            with self.subTest(argv=argv):
                self.assertEqual(self.run_it(*argv)[0], 0)
                rules = run_data_check.load_rules(self.root / "rules" / "data-rules.json")
                entry = self.rule()
                self.assertEqual(rules["access"]["signIn"], [entry])
                # The same things the test of the rules of the repository holds, on what the script wrote.
                for words in ("docs/data-control-design.md, decision 19", "or the check is red"):
                    self.assertIn(words, entry["why"])
                if argv[0] == "off":
                    self.assertEqual(entry["asks"], check_tests.OFF)
                    for words in ("is built and is not turned on", "infra/09-intake.bicep"):
                        self.assertIn(words, entry["why"])
                else:
                    self.assertIsNotNone(turned_on.fullmatch(entry["asks"]), entry["asks"])
                    self.assertIsNotNone(run_data_check.SIGN_IN_ASKS.fullmatch(entry["asks"]), entry["asks"])
                    self.assertIn("infra/deploy.md, step 19", entry["why"])
                    self.assertIn(f"on {DAY}", entry["why"])
                    self.assertNotIn("is not turned on", entry["why"])
                if argv[0] == "nobody":
                    self.assertIn("part B", entry["why"])
                if "--by-the-code" in argv or argv[0] == "off":
                    self.assertIn(f"because {BECAUSE} (", entry["why"])
                self.assertEqual(AN_ID.findall(entry["why"] + entry["asks"]), [])

    def test_nothing_else_of_the_rules_changes(self):
        before = json.loads((ROOT / "rules" / "data-rules.json").read_text(encoding="utf-8"))
        for argv in AFTER_EACH_DEPLOY:
            self.run_it(*argv)
            after = json.loads(self.text("rules/data-rules.json"))
            for rules in (before, after):
                for entry in rules["access"]["signIn"]:
                    if entry["app"] == "gatehousefn":
                        entry["asks"] = entry["why"] = "the two values the script writes"
            self.assertEqual(before, after, argv)
        # And the file is written the way it was: a change of two values is a change of at most two
        # lines. At most, because the rules of the repository follow the owner: after part B of 18
        # November they hold the state nobody already, and then only the day of the reason differs.
        self.run_it("nobody", "--day", DAY)
        was = (ROOT / "rules" / "data-rules.json").read_text(encoding="utf-8").splitlines()
        now = self.text("rules/data-rules.json").splitlines()
        self.assertEqual(len(was), len(now))
        self.assertLessEqual(sum(1 for one, other in zip(was, now) if one != other), 2)

    def test_each_request_is_one_its_script_takes_and_says_where_the_expectation_is(self):
        for argv in AFTER_EACH_DEPLOY:
            with self.subTest(argv=argv):
                self.run_it(*argv)
                run_read.load_request(self.root / "ops" / "read.json")
                run_reassessment.load_request(self.root / "ops" / "reassessment.json")
                check = json.loads(self.text("ops/data-check.json"))
                self.assertEqual(list(check), ["reason"])
                written = ["ops/data-check.json", "ops/read.json"] + (["ops/reassessment.json"] if argv[0] == "pipeline" else [])
                for name in written:
                    reason = json.loads(self.text(name))["reason"]
                    self.assertIn("docs/data-control-design.md, decision 19", reason, name)
                    self.assertIn("infra/deploy.md, step 19, ", reason, name)
                    self.assertTrue(reason.endswith("What the session expects is in docs/decisions.md, in the entry of this pull request, "
                                                    "written before the run."), name)
                    self.assertEqual(AN_ID.findall(reason), [], name)
                    self.assertNotIn("  ", reason, name)
                self.assertIn(self.rule()["asks"].rstrip("."), check["reason"])

    def test_the_request_of_the_check_is_one_the_check_takes(self):
        self.run_it("nobody", "--day", DAY)
        request = run_data_check.load_request(self.root / "ops" / "data-check.json")
        self.assertTrue(request["reason"].startswith("The check of the live resources after the operator turned the sign in at the doors on "
                                                     "with nobody on the list on 16 November 2026 (infra/deploy.md, step 19, part B;"))

    def test_the_part_of_the_step_is_said_for_each_state(self):
        for argv, part in zip(AFTER_EACH_DEPLOY, ("part B", "part C", "the step back", "the step back", "the way back"), strict=True):
            self.run_it(*argv)
            self.assertIn(f"(infra/deploy.md, step 19, {part}; docs/data-control-design.md, decision 19)",
                          json.loads(self.text("ops/data-check.json"))["reason"], argv)

    def test_another_card_can_be_named(self):
        self.run_it("pipeline", "--day", DAY, "--signs", SIGNS, "--card", "6")
        read = json.loads(self.text("ops/read.json"))
        self.assertEqual(read["systems"], [{"workItemId": 6}])
        self.assertIn("the latest assessment of card 6 is read", read["reason"])

    def test_running_it_twice_writes_the_same(self):
        self.run_it("pipeline", "--day", DAY, "--signs", SIGNS)
        first = {name: self.text(name) for name in FILES}
        self.run_it("pipeline", "--day", DAY, "--signs", SIGNS)
        self.assertEqual(first, {name: self.text(name) for name in FILES})


class WhatItPrints(InACopy):
    def test_the_lines_of_a_read_that_must_be_refused_are_the_words_of_the_script_of_the_read(self):
        _, said = self.run_it("nobody", "--day", DAY)
        printed = [line.strip() for line in said]
        self.assertIn(door_sign_in.ON, printed)
        for line in ("DOOR: a call without a key is refused (401).",
                     "DOOR: a call with the key and without a sign in is refused (401).",
                     "DOOR: a call with the key and the token of this caller is refused (403), and the same call without the token is refused "
                     "another way (401). So the door took the token and refused who it names: this caller is not on the list.",
                     "READ: nothing was read, as the request expects. The door refuses this caller."):
            self.assertIn(line, printed)
        order = [printed.index(line) for line in (door_sign_in.ON, "DOOR: a call without a key is refused (401).",
                                                  "READ: nothing was read, as the request expects. The door refuses this caller.")]
        self.assertEqual(order, sorted(order))

    def test_the_lines_of_a_read_through_a_door_that_lets_the_pipeline_in(self):
        _, said = self.run_it("pipeline", "--day", DAY, "--signs", SIGNS)
        printed = [line.strip() for line in said]
        self.assertIn(door_sign_in.ON, printed)
        self.assertIn("DOOR: a call with the key and without a sign in is refused (401).", printed)
        self.assertNotIn("READ: nothing was read, as the request expects. The door refuses this caller.", printed)
        self.assertIn("then the latest assessment of card 13, and as the last line: READ: 1 system(s), 0 not as expected.", printed)
        self.assertIn(f"asked by: reassessment workflow, run <the number of the run> (signed in as principal {SIGNS})", printed)
        self.assertIn(f"signed in: as the request expects, principal {SIGNS}", printed)

    def test_the_two_lines_of_the_preview_are_the_words_of_the_script_of_the_register(self):
        said = []
        record = {"requestedBy": {"id": f"principal {SIGNS}", "name": "reassessment workflow, run 77"}}
        self.assertTrue(run_reassessment.signed_as_expected(record, SIGNS, said.append))
        self.assertEqual(said, [f"  signed in: as the request expects, principal {SIGNS}"])
        self.assertEqual(run_read.asked_by(record["requestedBy"]), f"reassessment workflow, run 77 (signed in as principal {SIGNS})")

    def test_after_the_way_back_one_knock_and_no_second(self):
        _, said = self.run_it("off", "--day", DAY, "--because", BECAUSE)
        printed = [line.strip() for line in said]
        self.assertIn(door_sign_in.OFF, printed)
        self.assertEqual([line for line in printed if line.startswith("DOOR: ")], ["DOOR: a call without a key is refused (401)."])

    def test_it_says_that_the_log_entry_is_not_written(self):
        _, said = self.run_it("nobody", "--day", DAY)
        self.assertEqual(said[-1], "NOT WRITTEN: the entry of docs/decisions.md. It also says what the operator pasted, without an id.")
        self.assertFalse((self.root / "docs").exists())


class WhatItRefuses(InACopy):
    def refused(self, *argv):
        code, said = self.run_it(*argv)
        self.assertEqual(code, 1, argv)
        self.assertEqual(len(said), 1, said)
        self.assertTrue(said[0].startswith("NOT WRITTEN: "), said)
        self.assertTrue(self.unchanged(), f"something was written for {argv}")
        return said[0]

    def test_the_pipeline_is_named_by_twelve_signs_and_never_by_an_id(self):
        for signs in (None, "0bfc761d32b", "0BFC761D32B9", "principal 0bfc761d32b9", "22222222-aaaa-4bbb-8ccc-000000000002", "gatehouse-deploy"):
            argv = ["pipeline", "--day", DAY] + ([] if signs is None else ["--signs", signs])
            said = self.refused(*argv)
            self.assertIn("--signs gives the twelve signs the operator pasted", said)
            self.assertIn("An id is never given here.", said)
            self.assertNotIn("22222222-aaaa", said)

    def test_signs_go_with_no_other_state(self):
        self.assertIn("--signs belongs to the state pipeline", self.refused("nobody", "--day", DAY, "--signs", SIGNS))
        self.assertIn("--signs belongs to the state pipeline", self.refused("off", "--day", DAY, "--because", BECAUSE, "--signs", SIGNS))

    def test_the_day_is_written_as_the_log_writes_a_day(self):
        for day in ("2026-11-16", "16 Nov 2026", "November 16, 2026", "32 November 2026", "0 November 2026", "16 november 2026", "today", ""):
            self.assertIn("--day is the day the operator ran his block, written as 16 November 2026.", self.refused("nobody", "--day", day))

    def test_the_step_back_and_the_way_back_say_why(self):
        for argv in (["nobody", "--day", DAY, "--by-the-code"], ["pipeline", "--day", DAY, "--signs", SIGNS, "--by-the-code"],
                     ["off", "--day", DAY], ["off", "--day", DAY, "--because", "it broke"], ["off", "--day", DAY, "--because", " . "]):
            self.assertIn("--because says in a few words why the step back or the way back was taken.", self.refused(*argv))

    def test_a_reason_holds_no_id_and_no_address(self):
        for because in ("the object 22222222-aaaa-4bbb-8ccc-000000000002 was refused", "somebody@example.invalid said so in a message",
                        "it broke " * 60):
            said = self.refused("off", "--day", DAY, "--because", because)
            self.assertIn("--because is one short sentence without an id and without an address.", said)
            self.assertNotIn("22222222-aaaa", said)

    def test_a_reason_goes_with_no_state_that_needs_none(self):
        self.assertIn("--because belongs to the step back and to the way back.", self.refused("nobody", "--day", DAY, "--because", BECAUSE))
        self.assertIn("--because belongs to the step back and to the way back.",
                      self.refused("pipeline", "--day", DAY, "--signs", SIGNS, "--because", BECAUSE))

    def test_who_refuses_is_said_only_while_the_sign_in_is_on(self):
        self.assertIn("It does not go with the state off.", self.refused("off", "--day", DAY, "--because", BECAUSE, "--by-the-code"))

    def test_a_card_is_a_work_item_above_0(self):
        self.assertIn("--card is the work item id", self.refused("nobody", "--day", DAY, "--card", "0"))

    def test_rules_that_do_not_name_the_app_once_are_left_alone(self):
        path = self.root / "rules" / "data-rules.json"
        kept = json.loads(path.read_text(encoding="utf-8"))
        (entry,) = kept["access"]["signIn"]
        for entries, times in (([], 0), ([entry, dict(entry)], 2)):
            rules = json.loads(json.dumps(kept))
            rules["access"]["signIn"] = entries
            path.write_text(json.dumps(rules, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
            before = path.read_text(encoding="utf-8")
            code, said = self.run_it("nobody", "--day", DAY)
            self.assertEqual((code, said), (1, [f"NOT WRITTEN: rules/data-rules.json names gatehousefn {times} time(s) under access, signIn. "
                                                "It must name it once."]))
            self.assertEqual(path.read_text(encoding="utf-8"), before)

    def test_rules_written_another_way_are_not_written_again_whole(self):
        path = self.root / "rules" / "data-rules.json"
        path.write_text(json.dumps(json.loads(path.read_text(encoding="utf-8")), indent=4) + "\n", encoding="utf-8")
        before = path.read_text(encoding="utf-8")
        code, said = self.run_it("nobody", "--day", DAY)
        self.assertEqual(code, 1)
        self.assertIn("is not written the way this script writes it", said[0])
        self.assertEqual(path.read_text(encoding="utf-8"), before)

    def test_without_the_seed_of_the_pin_nothing_is_written(self):
        (self.root / "infra" / "05-appconfig.bicep").write_text("// no pin here\n", encoding="utf-8")
        code, said = self.run_it("pipeline", "--day", DAY, "--signs", SIGNS)
        self.assertEqual(code, 1)
        self.assertIn("NOT WRITTEN: the snapshot the repository seeds as the pin could not be read", said[0])
        self.assertEqual(self.text("rules/data-rules.json"), (ROOT / "rules" / "data-rules.json").read_text(encoding="utf-8"))


class AgainstTheTemplateAndTheBlock(unittest.TestCase):
    """The sentence the script writes for a state is the one the data check forms from what the
    template writes for the deploy of the block that leaves that state."""

    @classmethod
    def setUpClass(cls):
        template_tests.WhatTheDataCheckSaysOfIt.setUpClass.__func__(cls)
        cls.deploys = [template_tests.given_by(line) for line in template_tests.lines_of_the_blocks(template_tests.step())
                       if line.startswith("az deployment group create ")]

    said = template_tests.WhatTheDataCheckSaysOfIt.said

    def test_the_five_states_are_the_five_deploys_of_the_block_in_its_order(self):
        signs = run_data_check.fingerprint(template_tests.PIPELINE)
        states = [("nobody", False), ("pipeline", False), ("nobody", True), ("pipeline", True), ("off", False)]
        self.assertEqual([argv[0] for argv in AFTER_EACH_DEPLOY], [state for state, _ in states])
        self.assertEqual(["--by-the-code" in argv for argv in AFTER_EACH_DEPLOY], [by_the_code for _, by_the_code in states])
        for given, (state, by_the_code) in zip(self.deploys, states, strict=True):
            written = sign_in_requests.sentence(state, by_the_code, signs if state == "pipeline" else None)
            self.assertEqual(written, self.said(**given), given)

    def test_the_name_of_the_pipeline_is_the_one_the_block_takes_the_id_of(self):
        self.assertIn(f"-n {sign_in_requests.PIPELINE} --query principalId", template_tests.step())
        self.assertEqual(sign_in_requests.APP, "gatehousefn")


class TheSentencesWithoutACompiler(unittest.TestCase):
    """The same sentences, held against the words the tests of the data check use, on a machine without a compiler too."""

    def test_they_are_the_sentences_the_check_forms(self):
        self.assertEqual(sign_in_requests.sentence("off"), check_tests.OFF)
        self.assertEqual(sign_in_requests.sentence("nobody"), check_tests.NOBODY_MAY)
        signs = check_tests.mark(check_tests.DEPLOY)
        self.assertEqual(sign_in_requests.sentence("pipeline", signs=signs), check_tests.ON)
        self.assertEqual(sign_in_requests.sentence("pipeline", True, signs), check_tests.BY_THE_CODE)
        self.assertEqual(sign_in_requests.sentence("nobody", True), check_tests.START + "is let through to the code of the door. Nobody may call.")
        for state, by_the_code in (("nobody", False), ("pipeline", False), ("nobody", True), ("pipeline", True)):
            self.assertIsNotNone(run_data_check.SIGN_IN_ASKS.fullmatch(sign_in_requests.sentence(state, by_the_code, signs)))

    def test_the_script_says_what_it_writes_and_what_it_does_not(self):
        head = (ROOT / "scripts" / "sign_in_requests.py").read_text(encoding="utf-8").split('"""')[1]
        for words in ("infra/deploy.md, step", "docs/data-control-design.md, decision 19", "It writes no entry of docs/decisions.md.",
                      "When an argument is refused,\nnothing is written.", "and are never an id"):
            self.assertIn(words, head)


if __name__ == "__main__":
    unittest.main()

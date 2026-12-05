"""Run with:  python -m unittest discover -s tests/process -v

Who signed in at a door, where the code of the door meets the rest (docs/data-control-design.md,
decision 19, step 4).

The door is C# (src/Gatehouse.Intake/DoorSignIn.cs) and has tests of its own
(tests/Gatehouse.Intake.Tests/DoorSignInTests.cs). These tests hold what crosses a border:

* the twelve signs. The door writes who signed in as the word principal and twelve signs. The
  data check says a caller of a door with twelve signs, and the rules name callers that way.
  Both must make the signs the same way, or an entry of the timeline leads to no name;
* the door outside. The door of the service hook is outside the sign in in three places: the
  code of the door, the template that turns the sign in on, and the rules;
* what says that the sign in is on. The platform says it, in a variable it injects. Nothing of
  the repository sets that variable;
* what the scripts of the pipeline print: who signed in, and no other id.
"""
import re
import sys
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "ops"))

import run_data_check as check  # noqa: E402
import run_deletion  # noqa: E402
import run_events  # noqa: E402
import run_read  # noqa: E402
import run_reassessment  # noqa: E402
import run_results  # noqa: E402

INTAKE = ROOT / "src" / "Gatehouse.Intake"
DOOR = (INTAKE / "DoorSignIn.cs").read_text(encoding="utf-8")
DOOR_TESTS = (ROOT / "tests" / "Gatehouse.Intake.Tests" / "DoorSignInTests.cs").read_text(encoding="utf-8")
SIGNS = "principal 0bfc761d32b9"


def constant(source, name):
    found = re.findall(rf'\bconst string {name} =\s*"([^"]*)";', source)
    if len(found) != 1:
        raise AssertionError(f"{len(found)} constant(s) named {name}")
    return found[0]


class TheTwelveSigns(unittest.TestCase):
    def test_the_door_and_the_data_check_make_the_same_signs_of_one_object_id(self):
        """The C# tests hold the door to two pairs of an id and its signs. The data check gives the same signs for the same ids."""
        for id_name, signs_name in (("Pipeline", "PipelineSigns"), ("Other", "OtherSigns")):
            object_id, signs = constant(DOOR_TESTS, id_name), constant(DOOR_TESTS, signs_name)
            self.assertRegex(object_id, r"^[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12}$")
            self.assertEqual("principal " + check.fingerprint(object_id), signs)
            self.assertEqual(check.caller_of(object_id.upper(), {}), signs)
            self.assertEqual(check.caller_of(object_id, {object_id: "a-name"}), f"a-name ({signs.split()[1]})")
            self.assertEqual(run_read.signed_in({"id": signs, "name": None}), signs)
        self.assertIn("Assert.Equal(PipelineSigns, DoorSignIn.Fingerprint(Pipeline));", DOOR_TESTS)
        self.assertIn("Assert.Equal(OtherSigns, DoorSignIn.Fingerprint(Other));", DOOR_TESTS)
        self.assertEqual(constant(DOOR_TESTS, "PipelineSigns"), SIGNS)

    def test_a_caller_the_rules_can_name_ends_with_signs_the_door_can_write(self):
        for caller in ("gatehouse-deploy (0bfc761d32b9)", "identity of gatehouseai (0bfc761d32b9)", SIGNS):
            sentence = ("a sign in with Microsoft Entra ID, in this tenant, for one application: a call without a token "
                        f"is let through to the code of the door. Callers: {caller}.")
            self.assertTrue(check.SIGN_IN_ASKS.fullmatch(sentence), caller)
            self.assertTrue(run_read.SIGNED_IN.fullmatch("principal " + re.search(r"[0-9a-f]{12}", caller).group(0)))


class TheDoorOutside(unittest.TestCase):
    def test_the_door_of_the_service_hook_is_outside_in_the_code_in_the_template_and_in_the_rules(self):
        outside = constant(DOOR, "Outside")
        self.assertEqual(outside, "ServiceHook")
        hook = (INTAKE / "ServiceHookFunction.cs").read_text(encoding="utf-8")
        self.assertIn(f'[Function("{outside}")]', hook)
        self.assertIn('Route = "servicehook"', hook)
        template = (ROOT / "infra" / "09-intake.bicep").read_text(encoding="utf-8")
        self.assertIn("excludedPaths: platformRefuses ? [ '/api/servicehook' ] : []", template)
        rules = check.load_rules(ROOT / "rules" / "data-rules.json")["access"]["functions"]
        named = [entry for entry in rules if entry["function"] == outside]
        self.assertEqual(1, len(named))
        self.assertEqual("a call: POST servicehook, and Azure asks for no key", named[0]["startedBy"])
        # Every other door of the rules asks for a key, and none of them is outside the sign in.
        for entry in rules:
            if entry["function"] != outside and entry["startedBy"].startswith("a call: "):
                self.assertTrue(entry["startedBy"].endswith("and Azure asks for a key"), entry["function"])


class WhatSaysThatTheSignInIsOn(unittest.TestCase):
    def test_the_platform_says_it_and_nothing_of_the_repository_sets_it(self):
        self.assertEqual(constant(DOOR, "PlatformSaysOn"), "WEBSITE_AUTH_ENABLED")
        held = []
        for folder, pattern in (("infra", "*.bicep"), ("infra", "*.md"), (".github/workflows", "*.yml"), ("ops", "*.py"), ("ops", "*.json"),
                                ("scripts", "*.py"), ("src", "*.cs"), ("src", "*.json"), ("src", "*.csproj")):
            for path in sorted((ROOT / folder).rglob(pattern)):
                if any(part in ("bin", "obj") for part in path.parts):
                    continue
                if "WEBSITE_AUTH_ENABLED" in path.read_text(encoding="utf-8", errors="replace"):
                    held.append(str(path.relative_to(ROOT)).replace("\\", "/"))
        # The door reads the variable. Nothing sets it: not a template, not a workflow, not a script.
        self.assertEqual(held, ["src/Gatehouse.Intake/DoorSignIn.cs"])

    def test_the_settings_of_the_app_itself_are_not_what_turns_the_door(self):
        template = (ROOT / "infra" / "09-intake.bicep").read_text(encoding="utf-8")
        self.assertNotIn("WEBSITE_AUTH", template)
        program = (INTAKE / "Program.cs").read_text(encoding="utf-8")
        settings = (INTAKE / "IntakeSettings.cs").read_text(encoding="utf-8")
        for source in (program, settings):
            self.assertNotIn("SignIn\"]", source)
            self.assertNotIn("DOORS_", source)


class WhatTheScriptsPrint(unittest.TestCase):
    def test_who_signed_in_is_read_from_the_place_of_the_id_only_in_the_form_the_door_writes(self):
        self.assertEqual(run_read.signed_in({"id": SIGNS, "name": "a workflow"}), SIGNS)
        for other in ("principal 0BFC761D32B9", "principal 0bfc761d32b", "principal 0bfc761d32b9 ", " principal 0bfc761d32b9", "user 0bfc761d32b9",
                      "0bfc761d32b9", "22222222-aaaa-4bbb-8ccc-000000000002", "id-of-a-person", "", None, 7, ["principal 0bfc761d32b9"]):
            self.assertIsNone(run_read.signed_in({"id": other, "name": "a workflow"}), other)
        for other in (None, "principal 0bfc761d32b9", [], {}):
            self.assertIsNone(run_read.signed_in(other))

    def test_a_line_says_who_asked_and_who_signed_in(self):
        self.assertEqual(run_read.asked_by({"id": SIGNS, "name": "a workflow, run 7"}), f"a workflow, run 7 (signed in as {SIGNS})")
        self.assertEqual(run_read.asked_by({"id": SIGNS, "name": None}), f"a caller that gave no note of itself (signed in as {SIGNS})")
        # At a door that asks for no sign in, and for a card that a person moved, the line is what it was.
        self.assertEqual(run_read.asked_by({"id": None, "name": "a workflow, run 7"}), "a workflow, run 7")
        self.assertEqual(run_read.asked_by({"id": "id-of-a-person", "name": "O. Owner"}), "O. Owner")
        self.assertEqual(run_read.asked_by({"id": "id-of-a-person", "name": None}), "somebody the record names by an id only")
        self.assertEqual(run_read.asked_by(None), "nobody named")

    def test_a_record_printed_whole_keeps_who_signed_in_and_leaves_every_other_id_out(self):
        record = {"requestedBy": {"id": SIGNS, "name": "a workflow"}, "decision": {"by": {"id": "id-of-a-person", "name": "O. Owner"}},
                  "artefacts": [{"attachedBy": {"id": SIGNS, "name": None}}]}
        left_out = [0, 0]
        printed = run_read.without_ids(record, left_out)
        self.assertEqual(printed, {"requestedBy": {"name": "a workflow", "signedIn": SIGNS}, "decision": {"by": {"name": "O. Owner"}},
                                   "artefacts": [{"attachedBy": {"name": "a caller that gave no note of itself", "signedIn": SIGNS}}]})
        self.assertEqual(left_out, [1, 0], "the id of the person is counted as left out, and the twelve signs are not")
        self.assertEqual(record["requestedBy"], {"id": SIGNS, "name": "a workflow"}, "the record itself is not changed")

    def test_the_read_of_a_run_says_who_signed_in_only_when_somebody_did(self):
        record = {"id": "run-0123456789abcdef", "state": "Evaluated", "findings": [], "requestedBy": {"id": SIGNS, "name": "ops workflow, a batch"}}
        self.assertIn(f"  asked by: ops workflow, a batch (signed in as {SIGNS})", run_read.summary(record))
        for asked in ({"id": None, "name": "ops workflow, a batch"}, {"id": "id-of-a-person", "name": "O. Owner"}, None):
            self.assertEqual([line for line in run_read.summary(dict(record, requestedBy=asked)) if "asked by" in line], [], asked)

    def test_the_check_of_the_register_says_who_signed_in_only_when_somebody_did(self):
        record = {"id": "run-0123456789abcdef", "state": "Checked", "snapshotId": "snap-0dc5fea249299ab9",
                  "reassessment": {"mode": "preview", "pinnedSnapshotId": "snap-0dc5fea249299ab9", "systems": []},
                  "requestedBy": {"id": SIGNS, "name": "reassessment workflow, run 7"}}
        said = []
        run_reassessment.report(record, said.append)
        self.assertIn(f"  asked by: reassessment workflow, run 7 (signed in as {SIGNS})", said)
        said = []
        run_reassessment.report(dict(record, requestedBy={"id": None, "name": "reassessment workflow, run 7"}), said.append)
        self.assertEqual([line for line in said if "asked by" in line], [])

    def test_an_event_says_who_signed_in_beside_the_note(self):
        event = {"type": "gatehouse.record.read", "subject": "workitems/4/revisions/0", "time": "2026-11-15T12:00:00Z", "id": "read-0123456789abcdef",
                 "data": {"workItemId": 4, "revision": 0, "requested_by": {"id": SIGNS, "name": "read workflow, run 7"}}}
        self.assertIn(f" | by read workflow, run 7 (signed in as {SIGNS}) | at ", run_events.said_of(1, event))
        # An event of a card names the person who moved it, and the id the board gave is not printed.
        event["data"]["requested_by"] = {"id": "id-of-a-person", "name": "O. Owner"}
        self.assertIn(" | by O. Owner | at ", run_events.said_of(1, event))
        self.assertNotIn("id-of-a-person", run_events.said_of(1, event))

    def test_the_scripts_that_name_who_asked_all_say_it_the_same_way(self):
        for name, words in (("run_deletion.py", "say(f\"  asked by: {asked_by(record.get('requestedBy'))}\")"),
                            ("run_results.py", "sent by {asked_by(record.get('requestedBy'))}; "),
                            ("run_reassessment.py", "say(f\"  asked by: {asked_by(record.get('requestedBy'))}\")"),
                            ("run_read.py", "lines.append(f\"  asked by: {asked_by(record.get('requestedBy'))}\")")):
            self.assertIn(words, (ROOT / "ops" / name).read_text(encoding="utf-8"), name)
        for module in (run_deletion, run_results, run_reassessment, run_events):
            self.assertIs(module.asked_by, run_read.asked_by)


if __name__ == "__main__":
    unittest.main()

"""The rules about fields of a work item type, held against what the service does.

ensure_aisystem.py makes the rule "a reviewed result needs a reason" on the Finding type, and
check_field_rules.py asks the service three things about a new work item, each validated and
never saved. Both run here against the local fake of Azure DevOps, which holds a rule the way
the script expects the real service to. The fake proves the logic of the script, not
Microsoft's rule engine: the first real run is an apply and then this check, for that reason.
"""
import contextlib
import copy
import io
import json
import sys
import tempfile
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "scripts" / "gatehouse_process"))
sys.path.insert(0, str(Path(__file__).resolve().parent))

import check_field_rules  # noqa: E402
import ensure_aisystem  # noqa: E402
import fake_ado  # noqa: E402
from ado import AdoError  # noqa: E402

FINDING = ROOT / "process" / "finding.definition.json"
DEFINITION = json.loads(FINDING.read_text(encoding="utf-8"))
RULE = "a reviewed result needs a reason"
REVIEWED, REASON = "Custom.GatehouseReviewedResult", "Custom.GatehouseOverrideReason"


def changed(change):
    """A copy of the definition with one change, as a file the scripts can read."""
    defn = copy.deepcopy(DEFINITION)
    change(defn)
    handle = tempfile.NamedTemporaryFile("w", suffix=".json", delete=False, encoding="utf-8")
    json.dump(defn, handle)
    handle.close()
    WRITTEN.append(handle.name)
    return Path(handle.name)


WRITTEN = []


def tearDownModule():
    """The files the tests wrote are taken away again, so that a run of the suite leaves nothing behind."""
    while WRITTEN:
        Path(WRITTEN.pop()).unlink(missing_ok=True)


class Fixture:
    def __init__(self):
        self.store = fake_ado.Store()
        self.server, self.url = fake_ado.start(self.store)

    def run(self, script, *args, definition=FINDING):
        out = io.StringIO()
        with contextlib.redirect_stdout(out):
            try:
                code = script.main(["--base-url", self.url, "--definition", str(definition), *args])
            except SystemExit as stop:
                code = stop.code
        return code, out.getvalue()

    def ensure(self, *args, definition=FINDING):
        return self.run(ensure_aisystem, *args, definition=definition)

    def check(self, definition=FINDING):
        return self.run(check_field_rules, definition=definition)

    def rules(self):
        return self.store.wits["Gatehouse.Finding"]["rules"]

    def findings(self, count):
        for number in range(count):
            self.store.workitems[40 + number] = {"System.Title": f"finding {number}", "System.State": "New", "System.WorkItemType": "Finding"}

    def close(self):
        self.server.shutdown()
        self.server.server_close()


class TheTriesOfARule(unittest.TestCase):
    def cases(self, rule=None, defn=DEFINITION):
        return check_field_rules.cases(rule or defn["rules"][0], defn)

    def test_the_rule_of_the_finding_type_is_tried_three_ways(self):
        tries, why_not = self.cases()
        self.assertEqual(why_not, "")
        self.assertEqual([(values, wanted) for _, values, wanted in tries], [
            ({}, True),
            ({REVIEWED: "met"}, False),
            ({REVIEWED: "met", REASON: check_field_rules.SOME_TEXT}, True),
        ])
        self.assertEqual([what for what, _, _ in tries], [
            "Gatehouse Reviewed Result has a value: no. Gatehouse Override Reason: empty.",
            "Gatehouse Reviewed Result has a value: yes. Gatehouse Override Reason: empty.",
            "Gatehouse Reviewed Result has a value: yes. Gatehouse Override Reason: given.",
        ])

    def test_a_field_with_a_pick_list_is_given_the_first_item_of_the_list(self):
        self.assertEqual(self.cases()[0][1][1][REVIEWED], DEFINITION["picklists"][0]["items"][0])

    def test_a_rule_that_only_asks_for_an_empty_field_is_left_by_giving_that_field_a_value(self):
        rule = {"name": "no result yet", "when": [{"field": "Gatehouse Reviewed Result", "is": "not defined"}],
                "then": [{"require": "Gatehouse Override Reason"}]}
        tries, _ = self.cases(rule)
        self.assertEqual([(values, wanted) for _, values, wanted in tries], [
            ({REVIEWED: "met"}, True),
            ({}, False),
            ({REASON: check_field_rules.SOME_TEXT}, True),
        ])

    def test_two_conditions_hold_together(self):
        rule = {"name": "two", "when": [{"field": "Gatehouse Reviewed Result", "is": "defined"},
                                        {"field": "Gatehouse Instrument", "is": "not defined"}],
                "then": [{"require": "Gatehouse Override Reason"}]}
        tries, _ = self.cases(rule)
        self.assertEqual([values for _, values, _ in tries],
                         [{}, {REVIEWED: "met"}, {REVIEWED: "met", REASON: check_field_rules.SOME_TEXT}])
        self.assertTrue(tries[1][0].startswith("Gatehouse Reviewed Result has a value and Gatehouse Instrument has no value: yes."))

    def test_a_rule_this_way_cannot_try_is_named_with_the_reason(self):
        for rule, words in (
            ({"name": "r", "when": [{"field": "Gatehouse Reviewed Result", "is": "defined"}],
              "then": [{"readOnly": "Gatehouse Override Reason"}]}, 'an action that is not "require"'),
            ({"name": "r", "when": [{"field": "Gatehouse Reviewed Result", "is": "changed"}],
              "then": [{"require": "Gatehouse Override Reason"}]}, "a condition this script does not know"),
            ({"name": "r", "when": [{"field": "Gatehouse Override Reason", "is": "defined"}],
              "then": [{"require": "Gatehouse Override Reason"}]}, "a field stands on both sides"),
            ({"name": "r", "when": [], "then": [{"require": "Gatehouse Override Reason"}]}, "no condition or no action"),
            ({"name": "r", "when": [{"field": "Gatehouse Reviewed Result", "is": "defined"}], "then": []}, "no condition or no action"),
        ):
            tries, why_not = self.cases(rule)
            self.assertIsNone(tries)
            self.assertIn(words, why_not)

    def test_a_field_the_definition_does_not_have_stops_the_check(self):
        rule = {"name": "r", "when": [{"field": "Gatehouse Verdict", "is": "defined"}], "then": [{"require": "Gatehouse Override Reason"}]}
        with self.assertRaises(SystemExit) as stop:
            self.cases(rule)
        self.assertIn("names the field Gatehouse Verdict, which is not a field of the definition", str(stop.exception))

    def test_a_field_that_is_no_text_and_no_pick_list_stops_the_check(self):
        defn = copy.deepcopy(DEFINITION)
        next(field for field in defn["fields"] if field["name"] == "Gatehouse Override Reason")["type"] = "dateTime"
        with self.assertRaises(SystemExit) as stop:
            check_field_rules.cases(defn["rules"][0], defn)
        self.assertIn("is of type dateTime", str(stop.exception))


class CheckOnTheBoard(unittest.TestCase):
    def setUp(self):
        self.fx = Fixture()
        self.addCleanup(self.fx.close)
        code, out = self.fx.ensure("--apply", "--yes")
        self.assertEqual(code, 0, out)
        self.fx.findings(3)

    def test_with_the_rule_every_try_is_as_the_rule_says(self):
        code, out = self.fx.check()
        self.assertEqual(code, 0, out)
        self.assertIn("3 work item(s) of type Finding. Nothing is saved: each new work item is only validated.", out)
        self.assertIn(f'Rule "{RULE}":', out)
        self.assertIn("  1. Gatehouse Reviewed Result has a value: no. Gatehouse Override Reason: empty.  taken  as the rule says", out)
        self.assertIn("  2. Gatehouse Reviewed Result has a value: yes. Gatehouse Override Reason: empty.  refused  as the rule says", out)
        self.assertIn("  3. Gatehouse Reviewed Result has a value: yes. Gatehouse Override Reason: given.  taken  as the rule says", out)
        self.assertIn("     the service said: POST /Gatehouse/_apis/wit/workitems/$Finding failed with 400:", out)
        # The words of the real service of 11 November 2026, as far as its answer was seen.
        self.assertIn(
            '     the service said: POST /Gatehouse/_apis/wit/workitems/$Finding failed with 400: {"$id":"1","customProperties":'
            '{"FieldReferenceName":null,"FieldStatusFlags":"none","ErrorMessage":"TF401320: Rule Error for field Gatehouse Override Reason. '
            'Error code: Required, InvalidEmpty.","FieldStatusCode":0,"RuleValidationErrors":[', out)
        self.assertIn("No work item was saved: the project holds 3 of type Finding, as before.", out)
        self.assertTrue(out.rstrip().endswith("RESULT: HELD. 3 tries, 3 as the rules say."), out)

    def test_each_try_is_a_validation_of_a_new_finding_and_nothing_else(self):
        self.fx.check()
        self.assertEqual(self.fx.store.validations, [
            ("Finding", []),
            ("Finding", [REVIEWED]),
            ("Finding", [REASON, REVIEWED]),
        ])
        self.assertEqual(sorted(self.fx.store.workitems), [40, 41, 42])

    def test_the_rule_holds_whichever_way_the_service_spells_a_type_back(self):
        for spelling in ("plain", "dollar"):
            self.fx.store.rule_spelling = spelling
            code, out = self.fx.check()
            self.assertEqual(code, 0, spelling)

    def test_without_the_rule_the_check_says_it_does_not_hold_and_that_nothing_is_broken(self):
        self.fx.rules().clear()
        code, out = self.fx.check()
        self.assertEqual(code, 1)
        self.assertIn("  2. Gatehouse Reviewed Result has a value: yes. Gatehouse Override Reason: empty.  taken  NOT as the rule says", out)
        self.assertIn(f'RESULT: NOT HELD. 3 tries, 2 as the rules say. Taken though the rule refuses it: "{RULE}", try 2.', out)
        self.assertIn("Nothing is broken by that: the hub checks a reviewed result and its reason itself.", out)
        self.assertNotIn("HARM", out)

    def test_a_rule_that_is_switched_off_does_not_hold(self):
        self.fx.rules()[0]["isDisabled"] = True
        code, out = self.fx.check()
        self.assertEqual(code, 1)
        self.assertIn("RESULT: NOT HELD.", out)

    def test_a_rule_that_asks_for_the_reason_always_is_harm_and_the_report_says_how_to_take_it_away(self):
        # What the session feared of "not equal to nothing": that the service reads it as always true.
        self.fx.rules()[0]["conditions"] = [{"conditionType": "whenNot", "field": REVIEWED, "value": "never this value"}]
        code, out = self.fx.check()
        self.assertEqual(code, 2)
        self.assertIn("  1. Gatehouse Reviewed Result has a value: no. Gatehouse Override Reason: empty.  refused  NOT as the rule says", out)
        self.assertIn(f'RESULT: HARM. 1 work item(s) that must be taken are refused: "{RULE}", try 1.', out)
        self.assertIn("A work item the hub or a person must be able to save is stopped. Take the rules about fields away now:", out)
        self.assertIn(f"  python scripts/gatehouse_process/ensure_aisystem.py --definition {FINDING.as_posix()} --without-field-rules --apply", out)

    def test_a_refusal_for_another_cause_shows_in_the_third_try(self):
        # A second rule nobody planned: the reason is refused whenever it is given. The second
        # try is refused as the rule says, and the third shows that something else refuses too.
        self.fx.rules().append({"id": "theirs", "name": "Another", "customizationType": "custom", "isDisabled": False,
                                "conditions": [{"conditionType": "whenNot", "field": REASON, "value": ""}],
                                "actions": [{"actionType": "makeRequired", "targetField": "Custom.GatehouseConfidence", "value": ""}]})
        code, out = self.fx.check()
        self.assertEqual(code, 2)
        self.assertIn(f'RESULT: HARM. 1 work item(s) that must be taken are refused: "{RULE}", try 3.', out)

    def test_a_validation_that_saved_is_found_at_the_end(self):
        self.fx.store.validate_saves = True
        code, out = self.fx.check()
        # Its own exit code: 2 means the rule does harm and is to be taken away, and this is not that.
        self.assertEqual(code, 3)
        self.assertIn("SAVED: the project held 3 work item(s) of type Finding before and holds 5 now. A validation must not save.", out)
        self.assertNotIn("RESULT:", out)

    def test_only_work_items_of_the_type_are_counted(self):
        self.fx.store.workitems[7] = {"System.Title": "a card", "System.State": "New", "System.WorkItemType": "AISystem"}
        code, out = self.fx.check()
        self.assertEqual(code, 0)
        self.assertIn("3 work item(s) of type Finding.", out)

    def test_only_a_refusal_counts_as_refused(self):
        # A failure of the service is no answer of a rule: the check stops and says what came.
        self.fx.rules()[0]["conditions"] = [{"conditionType": "whenChanged", "field": REVIEWED, "value": None}]
        out = io.StringIO()
        with contextlib.redirect_stdout(out), self.assertRaises(AdoError) as stop:
            check_field_rules.main(["--base-url", self.fx.url, "--definition", str(FINDING)])
        self.assertEqual(stop.exception.status, 501)
        self.assertNotIn("RESULT:", out.getvalue())

    def test_a_definition_without_a_rule_has_nothing_to_check(self):
        for change in (lambda defn: defn.pop("rules"), lambda defn: defn.update(rules=[])):
            code, out = self.fx.check(definition=changed(change))
            self.assertIn('has no rule under "rules": there is nothing to check', str(code))

    def test_a_rule_that_cannot_be_tried_is_named_and_the_others_are_tried(self):
        def more(defn):
            defn["rules"].append({"name": "the result is kept", "when": [{"field": "Gatehouse Reviewed Result", "is": "defined"}],
                                  "then": [{"readOnly": "Gatehouse Result"}]})
        code, out = self.fx.check(definition=changed(more))
        self.assertEqual(code, 0, out)
        self.assertIn('Rule "the result is kept": not tried, because it has an action that is not "require"', out)
        self.assertTrue(out.rstrip().endswith("RESULT: HELD. 3 tries, 3 as the rules say. 1 rule(s) not tried: the result is kept."), out)

    def test_when_no_rule_can_be_tried_the_check_does_not_say_held(self):
        def only(defn):
            defn["rules"] = [{"name": "the result is kept", "when": [{"field": "Gatehouse Reviewed Result", "is": "defined"}],
                              "then": [{"readOnly": "Gatehouse Result"}]}]
        code, out = self.fx.check(definition=changed(only))
        self.assertEqual(code, 1)
        self.assertIn("RESULT: NOTHING TRIED. 1 rule(s) not tried: the result is kept.", out)


class TheRulesCanBeTakenAway(unittest.TestCase):
    def setUp(self):
        self.fx = Fixture()
        self.addCleanup(self.fx.close)
        self.fx.ensure("--apply", "--yes")

    def test_apply_then_check_then_take_away_then_check(self):
        self.assertEqual(self.fx.check()[0], 0)
        code, out = self.fx.ensure("--without-field-rules", "--apply", "--yes")
        self.assertEqual(code, 0, out)
        self.assertIn(f'delete rule "{ensure_aisystem.FIELD_RULE_PREFIX}{RULE}": the definition no longer asks for it', out)
        self.assertIn("APPLIED 1 change(s). Check pass: 0 difference(s) left", out)
        self.assertEqual(self.fx.rules(), [])
        code, out = self.fx.check()
        self.assertEqual(code, 1)
        self.assertIn("RESULT: NOT HELD.", out)
        # And a run without the flag puts the rule back.
        code, out = self.fx.ensure("--apply", "--yes")
        self.assertIn("APPLIED 1 change(s)", out)
        self.assertEqual(self.fx.check()[0], 0)

    def test_taking_the_rules_away_leaves_everything_else_of_the_type(self):
        wit = self.fx.store.wits["Gatehouse.Finding"]
        before = (copy.deepcopy(wit["fields"]), copy.deepcopy(wit["states"]), copy.deepcopy(wit["layout"]))
        self.fx.rules().append({"id": "theirs", "name": "Of a person", "customizationType": "custom", "isDisabled": False,
                                "conditions": [{"conditionType": "when", "field": "System.State", "value": "Closed"}],
                                "actions": [{"actionType": "makeRequired", "targetField": "Custom.GatehouseConfidence", "value": ""}]})
        code, out = self.fx.ensure("--without-field-rules", "--apply", "--yes")
        self.assertEqual(code, 0, out)
        self.assertEqual([rule["name"] for rule in self.fx.rules()], ["Of a person"])
        self.assertEqual((wit["fields"], wit["states"], wit["layout"]), before)

    def test_the_flag_does_not_go_with_the_state_order_alone_or_with_a_definition_without_rules(self):
        code, _ = self.fx.ensure("--without-field-rules", "--state-order-only")
        self.assertIn("--without-field-rules cannot go with --state-order-only", str(code))
        aisystem = ROOT / "process" / "aisystem.definition.json"
        code, _ = self.fx.ensure("--without-field-rules", definition=aisystem)
        self.assertIn('has no "rules": this script made no rule about fields for it', str(code))


class TheFakeAndANewWorkItem(unittest.TestCase):
    """What the fake does with a new work item, so the tests above rest on something said."""

    def setUp(self):
        self.fx = Fixture()
        self.addCleanup(self.fx.close)
        self.fx.ensure("--apply", "--yes")
        self.ado = check_field_rules.Ado(base_url=self.fx.url, authenticate=False)

    def new(self, type_name, fields, **params):
        body = [{"op": "add", "path": f"/fields/{name}", "value": value} for name, value in fields.items()]
        return self.ado.call("POST", f"/Gatehouse/_apis/wit/workitems/${type_name}", body,
                             content_type="application/json-patch+json", **params)

    def test_a_new_work_item_is_saved_unless_it_is_only_validated(self):
        made = self.new("Finding", {"System.Title": "one"})
        self.assertEqual(self.fx.store.workitems[made["id"]]["System.WorkItemType"], "Finding")
        count = len(self.fx.store.workitems)
        self.new("Finding", {"System.Title": "two"}, validateOnly="true")
        self.assertEqual(len(self.fx.store.workitems), count)

    def test_a_saved_work_item_is_held_by_the_rule_as_a_validated_one_is(self):
        with self.assertRaises(AdoError) as stop:
            self.new("Finding", {"System.Title": "one", REVIEWED: "met"})
        self.assertEqual(stop.exception.status, 400)
        # It names the field by its display name, as the real service did.
        self.assertIn('"ErrorMessage":"TF401320: Rule Error for field Gatehouse Override Reason. Error code: Required, InvalidEmpty."',
                      str(stop.exception))

    def test_a_type_or_a_field_the_board_does_not_have_is_refused(self):
        with self.assertRaises(AdoError) as stop:
            self.new("Verdict", {"System.Title": "one"})
        self.assertEqual(stop.exception.status, 404)
        with self.assertRaises(AdoError) as stop:
            self.new("Finding", {"System.Title": "one", "Custom.Verdict": "x"})
        self.assertEqual(stop.exception.status, 400)

    def test_equal_and_not_equal_to_nothing_are_read_as_no_value_and_a_value(self):
        wit = self.fx.store.wits["Gatehouse.Finding"]
        rule = lambda kind, value: {"name": "r", "isDisabled": False,  # noqa: E731
                                    "conditions": [{"conditionType": kind, "field": REVIEWED, "value": value}],
                                    "actions": [{"actionType": "makeRequired", "targetField": REASON, "value": ""}]}
        for kind, value, fields, refused in (
            ("whenNot", "", {}, False), ("whenNot", "", {REVIEWED: "met"}, True), ("$whenNot", None, {REVIEWED: "met"}, True),
            ("when", "", {}, True), ("when", "", {REVIEWED: "met"}, False),
            ("when", "met", {REVIEWED: "met"}, True), ("when", "met", {REVIEWED: "not met"}, False),
            ("whenNot", "", {REVIEWED: "met", REASON: "why"}, False),
        ):
            wit["rules"] = [rule(kind, value)]
            self.assertEqual(self.fx.store.required_and_empty(wit, fields) is not None, refused, (kind, value, fields))


if __name__ == "__main__":
    unittest.main()

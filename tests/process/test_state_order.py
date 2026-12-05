"""The order of the states of an AISystem card, held by rules of the process.

The definition says where each state may move to. ensure_aisystem.py makes the rules from it, and
check_state_order.py tries every move and holds the answers against the definition. Both run here
against the local fake of Azure DevOps, which refuses a move the way the scripts expect the real
service to. The fake proves the logic of the scripts, not Microsoft's rule engine: the first real
run is a check before, an apply and a check after, for that reason.
"""
import contextlib
import copy
import io
import json
import sys
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "scripts" / "gatehouse_process"))
sys.path.insert(0, str(Path(__file__).resolve().parent))

import check_state_order  # noqa: E402
import ensure_aisystem  # noqa: E402
import fake_ado  # noqa: E402
from ado import AdoError  # noqa: E402

DEFINITION = json.loads((ROOT / "process" / "aisystem.definition.json").read_text(encoding="utf-8"))
STATES = [state["name"] for state in DEFINITION["states"]]
REFUSED = {
    "New": ["Awaiting approval", "Approved", "Rejected"],
    "Drafting": ["Approved", "Rejected"],
    "Approved": ["Rejected"],
    "Rejected": ["Awaiting approval", "Approved"],
}


def rules_of(definition=DEFINITION):
    return ensure_aisystem.state_order_rules(definition)


class TheRulesFromTheDefinition(unittest.TestCase):
    def test_each_state_that_refuses_a_move_has_one_rule_and_the_others_have_none(self):
        self.assertEqual([ensure_aisystem.RULE_PREFIX + state for state in REFUSED], [rule["name"] for rule in rules_of()])

    def test_each_rule_refuses_exactly_the_moves_the_definition_does_not_allow(self):
        for rule in rules_of():
            state = rule["name"].removeprefix(ensure_aisystem.RULE_PREFIX)
            self.assertEqual(REFUSED[state], [action["value"] for action in rule["actions"]], state)

    def test_eight_moves_are_refused_and_twelve_are_open(self):
        refused = sum(len(rule["actions"]) for rule in rules_of())
        self.assertEqual(8, refused)
        self.assertEqual(12, sum(len(moves) for moves in DEFINITION["transitions"].values()))
        self.assertEqual(len(STATES) * (len(STATES) - 1), refused + 12)

    def test_a_rule_is_one_condition_on_the_state_a_card_was_in_and_one_action_for_each_refused_state(self):
        for rule in rules_of():
            state = rule["name"].removeprefix(ensure_aisystem.RULE_PREFIX)
            self.assertEqual([{"conditionType": "whenWas", "field": "System.State", "value": state}], rule["conditions"])
            for action in rule["actions"]:
                self.assertEqual({"actionType", "targetField", "value"}, set(action))
                self.assertEqual(("disallowValue", "System.State"), (action["actionType"], action["targetField"]))
            self.assertFalse(rule["isDisabled"])
            self.assertLessEqual(len(rule["actions"]), ensure_aisystem.MAX_ACTIONS)

    def test_a_card_reaches_approved_or_rejected_only_from_awaiting_approval(self):
        for decision in ("Approved", "Rejected"):
            sources = [state for state, moves in DEFINITION["transitions"].items() if decision in moves]
            self.assertEqual(["Awaiting approval"], sources, decision)

    def test_a_card_reaches_awaiting_approval_only_from_drafting_or_from_an_approval_taken_back(self):
        sources = [state for state, moves in DEFINITION["transitions"].items() if "Awaiting approval" in moves]
        self.assertEqual(["Drafting", "Approved"], sources)

    def test_no_state_is_a_dead_end(self):
        # Microsoft Learn, Apply rules to workflow states: "account for cases where a user might
        # move a state in error. Ensure users can recover gracefully."
        for state, moves in DEFINITION["transitions"].items():
            self.assertTrue(moves, state)
        for state in STATES:
            self.assertIn("New", DEFINITION["transitions"][state] + [state], f"{state} cannot go back to the beginning")

    def test_every_move_the_hub_makes_is_open(self):
        self.assertEqual([["Drafting", "Awaiting approval"], ["Approved", "Awaiting approval"], ["Approved", "New"]],
                         DEFINITION["hubMoves"])
        for start, to in DEFINITION["hubMoves"]:
            self.assertIn(to, DEFINITION["transitions"][start])

    def test_the_hub_makes_these_moves_and_no_other(self):
        # The three places where the hub writes a state on a card. A new one must be added to
        # "hubMoves" and stay open in "transitions", or a rule would stop the live system.
        gate = (ROOT / "src" / "Gatehouse.Hub" / "WorkItemGate.cs").read_text(encoding="utf-8")
        desk = (ROOT / "src" / "Gatehouse.Hub" / "DecisionDesk.cs").read_text(encoding="utf-8")
        check = (ROOT / "src" / "Gatehouse.Hub" / "ReassessmentDesk.cs").read_text(encoding="utf-8")
        self.assertEqual(3, gate.count('path = "/fields/System.State"'))
        self.assertRegex(gate, r'path = "/fields/System\.State", value = (\(object\))?AwaitingApproval \}')
        self.assertIn('path = "/fields/System.State", value = (object)to }', gate)
        # The third write of a state is not on a card: the hub closes a Finding work item that a
        # newer assessment replaced. That type has no order of states, so no rule can stop it.
        self.assertIn('path = "/fields/System.State", value = (object)FindingClosed }', gate)
        self.assertIn('public const string FindingClosed = "Closed";', gate)
        finding = json.loads((ROOT / "process" / "finding.definition.json").read_text(encoding="utf-8"))
        self.assertNotIn("transitions", finding)
        self.assertIn("Closed", [state["name"] for state in finding["states"]])
        self.assertIn("var backTo = fits ? AzureDevOpsWorkItemGate.AwaitingApproval : StateNew;", desk)
        self.assertIn("move.WorkItemId, move.Revision, StateApproved, backTo,", desk)
        self.assertEqual(1, desk.count("gate.TakeBackAsync("))
        self.assertIn("system.workItemId, system.revision, DecisionDesk.StateApproved, DecisionDesk.StateNew,", check)
        self.assertEqual(1, check.count("gate.TakeBackAsync("))

    def test_a_definition_that_says_nothing_about_the_order_makes_no_rule(self):
        without = {key: value for key, value in DEFINITION.items() if key != "transitions"}
        self.assertIsNone(rules_of(without))

    def test_a_definition_that_opens_every_move_makes_no_rule(self):
        open_all = {**DEFINITION, "transitions": {s: [o for o in STATES if o != s] for s in STATES}}
        self.assertEqual([], rules_of(open_all))

    def refused_definition(self, transitions):
        with self.assertRaises(SystemExit) as stop:
            rules_of({**DEFINITION, "transitions": transitions})
        return str(stop.exception)

    def test_a_state_the_definition_does_not_have_is_refused(self):
        self.assertIn("Signed off", self.refused_definition({**DEFINITION["transitions"], "New": ["Signed off"]}))
        self.assertIn("Signed off", self.refused_definition({**DEFINITION["transitions"], "Signed off": ["New"]}))

    def test_a_state_without_a_line_is_refused(self):
        without = {state: moves for state, moves in DEFINITION["transitions"].items() if state != "Rejected"}
        self.assertIn("says nothing for Rejected", self.refused_definition(without))

    def test_a_move_from_a_state_to_itself_is_refused(self):
        self.assertIn("itself", self.refused_definition({**DEFINITION["transitions"], "New": ["New", "Drafting"]}))

    def test_a_rule_holds_ten_refused_moves_and_not_eleven(self):
        # Microsoft Learn, Apply rules to workflow states: up to 10 actions with this condition.
        def definition(count):
            names = [f"S{number}" for number in range(count)]
            return {"states": [{"name": name} for name in names],
                    "transitions": {name: ([] if name == "S0" else ["S0"]) for name in names}}

        self.assertEqual(10, len(rules_of(definition(11))[0]["actions"]))
        with self.assertRaises(SystemExit) as stop:
            rules_of(definition(12))
        self.assertIn("S0 refuses 11 moves and one rule holds at most 10", str(stop.exception))


class Fixture:
    def __init__(self):
        self.store = fake_ado.Store()
        self.server, self.url = fake_ado.start(self.store)

    def ensure(self, *args):
        out = io.StringIO()
        with contextlib.redirect_stdout(out):
            code = ensure_aisystem.main(["--base-url", self.url, *args])
        return code, out.getvalue()

    def check(self, *args):
        out = io.StringIO()
        with contextlib.redirect_stdout(out):
            code = check_state_order.main(["--base-url", self.url, *args])
        return code, out.getvalue()

    def cards(self, states=STATES, first_id=3):
        """One card for each state named, in order, starting at the id given."""
        for offset, state in enumerate(states):
            self.store.workitems[first_id + offset] = {
                "System.Title": f"Tamarack system in {state}", "System.State": state, "System.WorkItemType": "AISystem"}

    def rules(self):
        return self.store.wits["Gatehouse.AISystem"]["rules"]

    def close(self):
        self.server.shutdown()
        self.server.server_close()


class TheRulesInTheProcess(unittest.TestCase):
    def setUp(self):
        self.fx = Fixture()
        self.addCleanup(self.fx.close)

    def applied(self):
        code, out = self.fx.ensure("--apply", "--yes")
        self.assertEqual(0, code, out)
        return out

    def test_a_preview_names_the_four_rules_and_writes_nothing(self):
        code, out = self.fx.ensure()
        self.assertEqual(0, code)
        self.assertEqual([], self.fx.store.writes)
        for state, refused in REFUSED.items():
            self.assertIn(f'would add rule "Gatehouse state order: from {state}": no move to {", ".join(refused)}', out)

    def test_apply_adds_the_four_rules_as_the_definition_gives_them(self):
        self.applied()
        self.assertEqual(rules_of(), [{key: rule[key] for key in ("name", "conditions", "actions", "isDisabled")}
                                      for rule in self.fx.rules()])

    def test_a_second_apply_changes_nothing(self):
        self.applied()
        self.fx.store.writes.clear()
        code, out = self.fx.ensure("--apply", "--yes")
        self.assertEqual(0, code)
        self.assertIn("Nothing to do.", out)
        self.assertEqual([], self.fx.store.writes)

    def test_a_rule_the_service_gives_back_in_another_spelling_is_the_same_rule(self):
        self.applied()
        for rule in self.fx.rules():
            rule["conditions"] = [{**c, "conditionType": c["conditionType"].lstrip("$")} for c in rule["conditions"]]
            rule["actions"] = list(reversed([{**a, "actionType": a["actionType"].lstrip("$")} for a in rule["actions"]]))
        code, out = self.fx.ensure()
        self.assertIn("0 change(s) planned", out)

    def test_a_rule_that_lost_a_refused_move_is_corrected(self):
        self.applied()
        rule = next(r for r in self.fx.rules() if r["name"].endswith("from New"))
        rule["actions"] = rule["actions"][:1]
        code, out = self.fx.ensure("--apply", "--yes")
        self.assertEqual(0, code, out)
        self.assertIn('correct rule "Gatehouse state order: from New": no move to Awaiting approval, Approved, Rejected', out)
        self.assertEqual(REFUSED["New"], [a["value"] for a in rule["actions"]])
        self.assertEqual(4, len(self.fx.rules()))

    def test_the_rules_hold_and_a_second_run_changes_nothing_whichever_way_the_service_spells_a_type_back(self):
        # The service takes a type as the enumerations of the REST reference have it. The sample
        # answer of the reference gives one back with a dollar sign. Both must read as the same rule.
        for spelling in ("plain", "dollar"):
            fx = Fixture()
            self.addCleanup(fx.close)
            fx.store.rule_spelling = spelling
            fx.cards()
            code, out = fx.ensure("--apply", "--yes")
            self.assertEqual(0, code, out)
            self.assertIn("Check pass: 0 difference(s) left", out)
            self.assertEqual(4, len(fx.rules()))
            self.assertEqual({"whenWas"}, {c["conditionType"] for rule in fx.rules() for c in rule["conditions"]})
            self.assertEqual({"disallowValue"}, {a["actionType"] for rule in fx.rules() for a in rule["actions"]})
            code, out = fx.ensure()
            self.assertIn("0 change(s) planned, 0 warning(s)", out, spelling)
            code, out = fx.check()
            self.assertEqual(0, code, out)
            self.assertIn("RESULT: HELD", out, spelling)

    def test_a_rule_the_service_refuses_stops_the_run_in_plain_words(self):
        # As on 11 November 2026, when the first rule was refused: no trace of the program, the
        # words of the service, and how many changes were made before.
        code, out = self.fx.ensure("--without-state-order", "--apply", "--yes")
        self.assertEqual(0, code, out)
        self.assertEqual([], self.fx.rules())
        self.fx.store.refuse_rules = "Error converting value. The service did not take the rule."
        code, out = self.fx.ensure("--state-order-only", "--apply", "--yes")
        self.assertEqual(1, code)
        self.assertNotIn("Traceback", out)
        self.assertIn("STOPPED. The service refused the last step above, after 0 change(s) were made:", out)
        self.assertIn("Error converting value. The service did not take the rule.", out)
        self.assertEqual([], self.fx.rules())

    def test_a_rule_that_was_switched_off_is_switched_on_again(self):
        self.applied()
        rule = next(r for r in self.fx.rules() if r["name"].endswith("from Drafting"))
        rule["isDisabled"] = True
        code, out = self.fx.ensure("--apply", "--yes")
        self.assertEqual(0, code, out)
        self.assertFalse(rule["isDisabled"])

    def test_a_rule_about_another_state_under_this_script_s_name_is_removed(self):
        self.applied()
        self.fx.rules().append({"id": "old", "name": "Gatehouse state order: from Awaiting approval", "customizationType": "custom",
                                "conditions": [{"conditionType": "$whenWas", "field": "System.State", "value": "Awaiting approval"}],
                                "actions": [{"actionType": "$disallowValue", "targetField": "System.State", "value": "New"}],
                                "isDisabled": False})
        code, out = self.fx.ensure("--apply", "--yes")
        self.assertEqual(0, code, out)
        self.assertIn('delete rule "Gatehouse state order: from Awaiting approval"', out)
        self.assertEqual(4, len(self.fx.rules()))

    def test_another_rule_that_restricts_the_state_is_named_and_left(self):
        self.applied()
        self.fx.rules().append({"id": "theirs", "name": "No reopening", "customizationType": "custom",
                                "conditions": [{"conditionType": "$whenWas", "field": "System.State", "value": "Approved"}],
                                "actions": [{"actionType": "$disallowValue", "targetField": "System.State", "value": "Drafting"}],
                                "isDisabled": False})
        code, out = self.fx.ensure()
        self.assertIn('WARN rule "No reopening" also restricts the state and is not in the definition; left as it is', out)
        self.assertIn("0 change(s) planned, 1 warning(s)", out)
        self.assertEqual(5, len(self.fx.rules()))

    def test_another_rule_that_restricts_the_state_is_named_whichever_way_the_service_spells_it(self):
        for spelling in ("plain", "dollar"):
            fx = Fixture()
            self.addCleanup(fx.close)
            fx.store.rule_spelling = spelling
            code, out = fx.ensure("--apply", "--yes")
            self.assertEqual(0, code, out)
            fx.rules().append({"id": "theirs", "name": "No reopening", "customizationType": "custom",
                               "conditions": [{"conditionType": "whenWas", "field": "System.State", "value": "Approved"}],
                               "actions": [{"actionType": "disallowValue", "targetField": "System.State", "value": "Drafting"}],
                               "isDisabled": False})
            code, out = fx.ensure()
            self.assertIn('WARN rule "No reopening" also restricts the state and is not in the definition; left as it is', out, spelling)
            self.assertIn("0 change(s) planned, 1 warning(s)", out, spelling)

    def test_a_rule_about_something_else_is_left_without_a_word(self):
        self.applied()
        self.fx.rules().append({"id": "theirs", "name": "Owner is required", "customizationType": "custom",
                                "conditions": [{"conditionType": "$when", "field": "System.State", "value": "Approved"}],
                                "actions": [{"actionType": "$makeRequired", "targetField": "Custom.GatehouseSystemOwner", "value": ""}],
                                "isDisabled": False})
        code, out = self.fx.ensure()
        self.assertIn("0 change(s) planned, 0 warning(s)", out)

    def test_a_rule_of_the_system_is_never_read_as_one_of_ours(self):
        self.applied()
        system = {"id": "sys", "name": "Gatehouse state order: from Awaiting approval", "customizationType": "system",
                  "conditions": [{"conditionType": "$whenWas", "field": "System.State", "value": "Awaiting approval"}],
                  "actions": [{"actionType": "$disallowValue", "targetField": "System.State", "value": "New"}],
                  "isDisabled": False}
        self.fx.rules().append(system)
        code, out = self.fx.ensure()
        self.assertIn("0 change(s) planned, 0 warning(s)", out)
        self.assertIn(system, self.fx.rules())

    def test_with_the_flag_for_the_state_order_only_nothing_else_of_the_type_is_touched(self):
        self.applied()
        self.fx.ensure("--without-state-order", "--apply", "--yes")
        wit = self.fx.store.wits["Gatehouse.AISystem"]
        # Drift a person made by hand: a state hidden, and a state of their own.
        wit["states"]["Rejected"]["hidden"] = True
        self.fx.store.add_state(wit, {"name": "On hold", "color": "b2b2b2", "stateCategory": "InProgress", "order": 3})
        self.fx.store.writes.clear()

        code, out = self.fx.ensure("--state-order-only", "--apply", "--yes")

        self.assertEqual(0, code, out)
        self.assertEqual(4, len(self.fx.rules()))
        self.assertEqual({"POST"}, {method for method, _ in self.fx.store.writes})
        self.assertTrue(all(path.endswith("/workItemTypes/Gatehouse.AISystem/rules") for _, path in self.fx.store.writes))
        self.assertTrue(wit["states"]["Rejected"]["hidden"])
        self.assertIn("On hold", wit["states"])
        self.assertNotIn("state", out.replace("Gatehouse state order", ""))

    def test_the_flag_for_the_state_order_only_needs_the_type_to_exist(self):
        with self.assertRaises(SystemExit) as stop:
            self.fx.ensure("--state-order-only")
        self.assertIn("does not exist yet", str(stop.exception))
        self.assertEqual([], self.fx.store.writes)

    def test_the_rules_can_be_taken_away_with_the_same_flag(self):
        self.applied()
        code, out = self.fx.ensure("--state-order-only", "--without-state-order", "--apply", "--yes")
        self.assertEqual(0, code, out)
        self.assertEqual([], self.fx.rules())

    def test_the_rules_can_be_taken_away_again_and_nothing_else_goes(self):
        self.applied()
        fields = dict(self.fx.store.wits["Gatehouse.AISystem"]["fields"])
        states = set(self.fx.store.wits["Gatehouse.AISystem"]["states"])
        self.fx.rules().append({"id": "theirs", "name": "Owner is required", "customizationType": "custom",
                                "conditions": [], "actions": [], "isDisabled": False})
        code, out = self.fx.ensure("--without-state-order", "--apply", "--yes")
        self.assertEqual(0, code, out)
        self.assertEqual(["Owner is required"], [rule["name"] for rule in self.fx.rules()])
        self.assertEqual(fields, self.fx.store.wits["Gatehouse.AISystem"]["fields"])
        self.assertEqual(states, set(self.fx.store.wits["Gatehouse.AISystem"]["states"]))

    def test_a_correction_names_the_rule_by_its_id(self):
        self.applied()
        rule = next(r for r in self.fx.rules() if r["name"].endswith("from Rejected"))
        rule["actions"] = []
        self.fx.store.writes.clear()
        self.fx.ensure("--apply", "--yes")
        self.assertEqual([("PUT", f'{fake_ado.WP}/workItemTypes/Gatehouse.AISystem/rules/{rule["id"]}')], self.fx.store.writes)


class TheCheckOfTheMoves(unittest.TestCase):
    def setUp(self):
        self.fx = Fixture()
        self.addCleanup(self.fx.close)

    def with_rules(self, apply_rules=True):
        code, out = self.fx.ensure("--apply", "--yes", *([] if apply_rules else ["--without-state-order"]))
        self.assertEqual(0, code, out)

    def snapshot(self):
        return copy.deepcopy(self.fx.store.workitems), dict(self.fx.store.revs)

    def test_before_any_rule_every_move_is_open_and_the_report_says_which_ones_will_close(self):
        self.with_rules(False)
        self.fx.cards()
        code, out = self.fx.check("--before")
        self.assertEqual(0, code, out)
        self.assertIn("RESULT before the rules: 20 moves tried, every one is open. 8 of them are moves the definition refuses. "
                      "This is the starting point.", out)
        self.assertNotIn("refused", out.replace("the definition refuses", ""))

    def test_with_the_rules_every_move_is_as_the_definition_says(self):
        self.with_rules()
        self.fx.cards()
        code, out = self.fx.check()
        self.assertEqual(0, code, out)
        self.assertIn("RESULT: HELD. 20 moves tried, 20 as the definition says.", out)
        self.assertEqual(8, out.count("  refused  as the definition says"))
        self.assertEqual(12, out.count("  allowed  as the definition says"))
        self.assertIn("The hub's own moves: Drafting to Awaiting approval allowed, Approved to Awaiting approval allowed, "
                      "Approved to New allowed.", out)

    def test_each_refused_move_of_the_definition_is_reported_refused(self):
        self.with_rules()
        self.fx.cards()
        _, out = self.fx.check()
        for state, refused in REFUSED.items():
            block = out.split(f"From {state} ")[1].split("\nFrom ")[0]
            for to in STATES:
                if to == state:
                    continue
                word = "refused" if to in refused else "allowed"
                self.assertRegex(block, rf"to {to} +{word}  as the definition says", f"{state} to {to}")

    def test_nothing_is_saved_and_the_report_says_so(self):
        self.with_rules()
        self.fx.cards()
        before = self.snapshot()
        code, out = self.fx.check()
        self.assertEqual(before, self.snapshot())
        self.assertIn("No card was changed: each has the revision it had.", out)
        # Every try was a validation: twelve were let through, and none of them was a write.
        self.assertEqual(12, len(self.fx.store.validations))

    def test_a_state_no_card_is_in_is_reported_as_not_tried(self):
        self.with_rules()
        self.fx.cards(["New", "Drafting", "Awaiting approval", "Approved"])
        code, out = self.fx.check()
        self.assertEqual(0, code, out)
        self.assertIn("From Rejected: no card is in this state, so its 4 moves were not tried.", out)
        self.assertIn("RESULT: HELD. 16 moves tried, 16 as the definition says. 4 not tried (no card in Rejected).", out)

    def test_the_card_with_the_lowest_number_stands_for_its_state(self):
        self.with_rules()
        self.fx.cards(["New", "New", "Drafting"], first_id=7)
        _, out = self.fx.check()
        self.assertIn('From New (work item 7, "Tamarack system in New"):', out)
        self.assertNotIn("work item 8", out)

    def test_without_the_rules_the_check_says_they_do_not_hold_and_that_nothing_is_broken(self):
        self.with_rules(False)
        self.fx.cards()
        code, out = self.fx.check()
        self.assertEqual(1, code, out)
        self.assertIn("RESULT: NOT HELD. 20 moves tried, 12 as the definition says.", out)
        self.assertIn("New to Awaiting approval; New to Approved; New to Rejected; Drafting to Approved; Drafting to Rejected; "
                      "Approved to Rejected; Rejected to Awaiting approval; Rejected to Approved", out)
        self.assertIn("every move the hub makes is open", out)

    def test_a_rule_that_refuses_a_move_of_the_hub_is_harm_and_the_report_says_how_to_take_the_rules_away(self):
        self.with_rules()
        self.fx.cards()
        self.fx.rules().append({"id": "rogue", "name": "rogue", "customizationType": "custom",
                                "conditions": [{"conditionType": "$whenWas", "field": "System.State", "value": "Drafting"}],
                                "actions": [{"actionType": "$disallowValue", "targetField": "System.State", "value": "Awaiting approval"}],
                                "isDisabled": False})
        code, out = self.fx.check()
        self.assertEqual(2, code, out)
        self.assertIn("RESULT: HARM. 1 move(s) that must stay open are refused: Drafting to Awaiting approval.", out)
        self.assertIn("python scripts/gatehouse_process/ensure_aisystem.py --state-order-only --without-state-order --apply", out)
        self.assertIn("Drafting to Awaiting approval refused", out)
        self.assertIn("the service said:", out)

    def test_a_refusal_that_is_there_before_any_rule_is_reported_as_such(self):
        self.with_rules()
        self.fx.cards()
        code, out = self.fx.check("--before")
        self.assertEqual(1, code, out)
        self.assertIn("RESULT before the rules: 20 moves tried, 8 already refused.", out)
        self.assertNotIn("HARM", out)

    def test_a_validation_that_saved_is_found_at_the_end(self):
        self.with_rules(False)
        self.fx.cards(["New"])
        self.fx.store.validate_saves = True
        code, out = self.fx.check("--before")
        # Its own exit code: 2 means the rules do harm and are to be taken away, and this is not that.
        self.assertEqual(3, code, out)
        self.assertIn("CHANGED: work item(s) 3 no longer have the revision they had.", out)

    def test_a_card_without_a_revision_stops_the_check_before_any_try(self):
        class NoRevision:
            def __init__(self):
                self.calls = []

            def post(self, path, body):
                return {"workItems": [{"id": 7}]}

            def get(self, path, **params):
                return {"value": [{"id": 7, "fields": {"System.Title": "T", "System.State": "New"}}]}

            def call(self, *args, **kwargs):
                self.calls.append(args)

        ado = NoRevision()
        with self.assertRaises(SystemExit) as stop:
            check_state_order.check(ado, DEFINITION, say=lambda text: None)
        self.assertIn("no revision for work item(s) 7", str(stop.exception))
        self.assertEqual([], ado.calls)

    def test_a_definition_that_refuses_a_move_of_the_hub_stops_the_check(self):
        broken = {**DEFINITION, "transitions": {**DEFINITION["transitions"], "Drafting": ["New"]}}
        with self.assertRaises(SystemExit) as stop:
            check_state_order.check(None, broken)
        self.assertIn("Drafting to Awaiting approval, which is a move the hub makes", str(stop.exception))

    def test_only_a_refusal_counts_as_refused(self):
        class Broken:
            def __init__(self, status):
                self.status = status

            def call(self, method, path, body=None, content_type=None, **params):
                raise AdoError(method, path, self.status, "TF401320: Rule Error for field State.")

        self.assertEqual((False, "PATCH /Gatehouse/_apis/wit/workitems/7 failed with 400: TF401320: Rule Error for field State."),
                         check_state_order.try_move(Broken(400), 7, "Approved"))
        for status in (401, 403, 404, 500):
            with self.assertRaises(AdoError):
                check_state_order.try_move(Broken(status), 7, "Approved")

    def test_a_try_is_a_validation_of_the_state_alone(self):
        calls = []

        class Recorder:
            def call(self, method, path, body=None, content_type=None, **params):
                calls.append((method, path, body, content_type, params))

        self.assertEqual((True, ""), check_state_order.try_move(Recorder(), 7, "Approved"))
        self.assertEqual([("PATCH", "/Gatehouse/_apis/wit/workitems/7",
                           [{"op": "add", "path": "/fields/System.State", "value": "Approved"}],
                           "application/json-patch+json", {"validateOnly": "true"})], calls)

    # Who may decide. The rule of the reviewers is made by a person in the portal, one rule for
    # each state a reviewer decides (process/README.md). The fake refuses a move the way the
    # check expects the real service to. The real service names the group in a rule by the id
    # of the group (the export of 27 November 2026, on the Requirement type): the fake takes
    # any word for it. The real service also takes no second rule with the same condition and
    # the same kind of action, so on the live board the two states are in one rule.
    GROUP = "the-group-as-the-service-names-it"

    def reviewers_rules(self, group=GROUP, states=("Approved", "Rejected")):
        for state in states:
            self.fx.rules().append({
                "id": f"reviewers-{state}", "name": f"Gatehouse reviewers: {state}", "customizationType": "custom",
                "conditions": [{"conditionType": "$whenCurrentUserIsNotMemberOfGroup", "field": None, "value": group}],
                "actions": [{"actionType": "$disallowValue", "targetField": "System.State", "value": state}],
                "isDisabled": False})

    def definition_file(self, change):
        import tempfile
        defn = copy.deepcopy(DEFINITION)
        change(defn)
        folder = tempfile.TemporaryDirectory()
        self.addCleanup(folder.cleanup)
        path = Path(folder.name) / "definition.json"
        path.write_text(json.dumps(defn), encoding="utf-8")
        return str(path)

    def test_the_definition_names_the_group_of_reviewers_and_the_states_they_decide(self):
        self.assertEqual({"group": "Gatehouse Reviewers", "decide": ["Approved", "Rejected"]}, DEFINITION["reviewers"])
        # The hub is in no group of reviewers, and it never moves a card to a state a reviewer decides.
        self.assertEqual([], [move for move in DEFINITION["hubMoves"] if move[1] in DEFINITION["reviewers"]["decide"]])
        # A reviewer decides only on a card that is in front of a reviewer.
        for state in DEFINITION["reviewers"]["decide"]:
            self.assertEqual(["Awaiting approval"], [start for start, to in DEFINITION["transitions"].items() if state in to])

    def test_a_reviewer_may_decide_and_the_report_says_who_ran_it(self):
        self.with_rules()
        self.reviewers_rules()
        self.fx.store.member_of = {self.GROUP}
        self.fx.cards()
        code, out = self.fx.check()
        self.assertEqual(0, code, out)
        self.assertIn('Reviewers: only a member of the group "Gatehouse Reviewers" may move a card to Approved or Rejected. '
                      "This run is taken as one by a member of the group: the check does not look who is in the group.", out)
        self.assertIn("RESULT: HELD. 20 moves tried, 20 as the definition says.", out)
        self.assertEqual(12, out.count("  allowed  as the definition says"))
        self.assertNotIn("outside the group", out)

    def test_a_person_outside_the_group_cannot_decide_and_everything_else_is_as_before(self):
        self.with_rules()
        self.reviewers_rules()
        self.fx.cards()
        before = self.snapshot()
        code, out = self.fx.check("--not-a-reviewer")
        self.assertEqual(0, code, out)
        self.assertIn("This run is taken as one by a person outside the group (--not-a-reviewer): the check does not look who is in the group.", out)
        block = out.split("From Awaiting approval ")[1].split("\nFrom ")[0]
        self.assertRegex(block, r"to Approved +refused  as the definition says for a person outside the group")
        self.assertRegex(block, r"to Rejected +refused  as the definition says for a person outside the group")
        self.assertRegex(block, r"to Drafting +allowed  as the definition says\n")
        self.assertRegex(block, r"to New +allowed  as the definition says\n")
        self.assertEqual(2, out.count("for a person outside the group"))
        # What the service said is printed for the two moves the rule of the reviewers refuses.
        self.assertEqual(2, block.count("the service said:"))
        self.assertIn("RESULT: HELD. 20 moves tried, 20 as the definition says. A person outside the group of reviewers cannot decide: "
                      "Awaiting approval to Approved; Awaiting approval to Rejected are refused.", out)
        # The hub is outside the group too, and every move it makes is open.
        self.assertIn("The hub's own moves: Drafting to Awaiting approval allowed, Approved to Awaiting approval allowed, "
                      "Approved to New allowed.", out)
        self.assertEqual(before, self.snapshot())

    def test_without_the_rule_of_the_reviewers_a_person_outside_the_group_can_decide_and_the_check_says_so(self):
        self.with_rules()
        self.fx.cards()
        code, out = self.fx.check("--not-a-reviewer")
        self.assertEqual(1, code, out)
        self.assertIn("RESULT: NOT HELD. 20 moves tried, 18 as the definition says.", out)
        self.assertIn("Still open though the definition refuses them: Awaiting approval to Approved; Awaiting approval to Rejected.", out)
        self.assertIn("every move the hub makes is open", out)

    def test_one_rule_of_the_two_is_not_enough(self):
        self.with_rules()
        self.reviewers_rules(states=("Approved",))
        self.fx.cards()
        code, out = self.fx.check("--not-a-reviewer")
        self.assertEqual(1, code, out)
        self.assertIn("Still open though the definition refuses them: Awaiting approval to Rejected.", out)

    def test_a_person_who_is_refused_and_ran_the_check_as_a_reviewer_is_told_what_to_look_at(self):
        self.with_rules()
        self.reviewers_rules()
        self.fx.cards()
        code, out = self.fx.check()
        self.assertEqual(2, code, out)
        self.assertIn("RESULT: HARM. 2 move(s) that must stay open are refused: Awaiting approval to Approved; Awaiting approval to Rejected.", out)
        self.assertIn('Only a reviewer may make these moves. If you are not in the group "Gatehouse Reviewers", this is the rule doing its work: '
                      "run the check again with --not-a-reviewer.", out)
        # The rules of the state order are not the cause, so the report does not say to take them away.
        self.assertNotIn("--without-state-order", out)

    def test_harm_of_another_kind_is_still_told_as_before_when_reviewers_are_named(self):
        self.with_rules()
        self.reviewers_rules()
        self.fx.store.member_of = {self.GROUP}
        self.fx.cards()
        self.fx.rules().append({"id": "rogue", "name": "rogue", "customizationType": "custom",
                                "conditions": [{"conditionType": "$whenWas", "field": "System.State", "value": "Drafting"}],
                                "actions": [{"actionType": "$disallowValue", "targetField": "System.State", "value": "Awaiting approval"}],
                                "isDisabled": False})
        code, out = self.fx.check()
        self.assertEqual(2, code, out)
        self.assertIn("RESULT: HARM. 1 move(s) that must stay open are refused: Drafting to Awaiting approval.", out)
        self.assertIn("--without-state-order --apply", out)
        self.assertNotIn("--not-a-reviewer", out.split("RESULT:")[1])

    def test_when_no_card_is_in_front_of_a_reviewer_the_check_says_that_the_rule_was_not_tried(self):
        self.with_rules()
        self.reviewers_rules()
        self.fx.cards(["New", "Drafting", "Approved", "Rejected"])
        code, out = self.fx.check("--not-a-reviewer")
        self.assertEqual(0, code, out)
        self.assertIn("The rule of the reviewers was not tried: no card is in Awaiting approval.", out)
        self.assertNotIn("cannot decide", out)

    def test_the_flag_needs_a_definition_that_names_reviewers(self):
        path = self.definition_file(lambda defn: defn.pop("reviewers"))
        self.with_rules()
        self.fx.cards()
        with self.assertRaises(SystemExit) as stopped:
            self.fx.check("--definition", path, "--not-a-reviewer")
        self.assertIn('has no "reviewers"', str(stopped.exception))
        # Without the flag such a definition is checked as before, and says nothing of reviewers.
        code, out = self.fx.check("--definition", path)
        self.assertEqual(0, code, out)
        self.assertNotIn("Reviewers:", out)

    def test_a_definition_that_lets_the_hub_move_a_card_to_a_state_a_reviewer_decides_stops_the_check(self):
        def change(defn):
            defn["transitions"]["Drafting"].append("Approved")
            defn["hubMoves"].append(["Drafting", "Approved"])
        self.fx.cards()
        with self.assertRaises(SystemExit) as stopped:
            self.fx.check("--definition", self.definition_file(change))
        self.assertIn("Drafting to Approved", str(stopped.exception))
        self.assertIn("the hub is in no group of reviewers", str(stopped.exception))

    def test_a_state_the_reviewers_decide_must_be_a_state_of_the_definition_and_the_group_must_have_a_name(self):
        self.fx.cards()
        for change, word in ((lambda defn: defn["reviewers"]["decide"].append("Closed"), "Closed"),
                             (lambda defn: defn["reviewers"].update(group=" "), "group"),
                             (lambda defn: defn["reviewers"].update(decide=[]), "decide")):
            with self.subTest(word=word), self.assertRaises(SystemExit) as stopped:
                self.fx.check("--definition", self.definition_file(change))
            self.assertIn(word, str(stopped.exception))

    def test_before_the_rules_the_flag_changes_nothing(self):
        self.with_rules(False)
        self.fx.cards()
        code, out = self.fx.check("--before", "--not-a-reviewer")
        self.assertEqual(0, code, out)
        self.assertIn("RESULT before the rules: 20 moves tried, every one is open.", out)
        self.assertNotIn("Reviewers:", out)
        self.assertNotIn("outside the group", out)

    def test_a_move_of_the_hub_that_is_refused_is_told_first_also_when_a_reviewer_is_refused_too(self):
        self.with_rules()
        self.reviewers_rules()
        self.fx.cards()
        self.fx.rules().append({"id": "rogue", "name": "rogue", "customizationType": "custom",
                                "conditions": [{"conditionType": "$whenWas", "field": "System.State", "value": "Drafting"}],
                                "actions": [{"actionType": "$disallowValue", "targetField": "System.State", "value": "Awaiting approval"}],
                                "isDisabled": False})
        code, out = self.fx.check()
        self.assertEqual(2, code, out)
        self.assertIn("RESULT: HARM. 3 move(s) that must stay open are refused: Drafting to Awaiting approval; "
                      "Awaiting approval to Approved; Awaiting approval to Rejected.", out)
        self.assertIn("--without-state-order --apply", out)

    def test_apply_then_check_then_take_away_then_check(self):
        self.fx.cards()
        self.with_rules()
        self.assertEqual(0, self.fx.check()[0])
        self.with_rules(False)
        code, out = self.fx.check("--before")
        self.assertEqual(0, code, out)
        self.assertEqual([], self.fx.rules())


if __name__ == "__main__":
    unittest.main()

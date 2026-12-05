"""Run with:  python -m unittest discover -s tests/process -v

The order of the states of a Requirement card of Forebay, held by rules of the process.

Slice 2 of archive/forebay/gate-1-build.md, and test 1 of section 6 of archive/forebay/plan.md.
process/requirement.definition.json says where each state may move to. The scripts that hold
the order for AISystem are run with it: ensure_aisystem.py makes the rules, and
check_state_order.py tries every move and holds the answers against the definition.

A person made the Requirement type by hand in the portal on 31 October 2026, so the
definition holds its order of states and nothing else, and the script refuses to do anything
else with it. Here the type is put on the local fake of Azure DevOps as the export of the
process shows it. The fake proves the logic of the scripts, not Microsoft's rule engine: the
first real run is a check before, an apply and a check after (process/README.md).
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

FILE = ROOT / "process" / "requirement.definition.json"
DEFINITION = json.loads(FILE.read_text(encoding="utf-8"))
AISYSTEM = json.loads((ROOT / "process" / "aisystem.definition.json").read_text(encoding="utf-8"))
EXPORTED = json.loads((ROOT / "process" / "gatehouse-process.export.json").read_text(encoding="utf-8"))[
    "workItemTypes"]["Gatehouse.Requirement"]
STATES = [state["name"] for state in DEFINITION["states"]]
REFUSED = {
    "New": ["Rejected", "Awaiting approval", "Approved"],
    "Rejected": ["Awaiting approval", "Approved"],
    "Drafting": ["Rejected", "Approved"],
    "Approved": ["Rejected"],
}
ONLY = ["--definition", str(FILE), "--state-order-only"]


class TheDefinition(unittest.TestCase):
    def test_its_states_are_the_states_of_the_type_on_the_board(self):
        on_the_board = [(state["name"], state["stateCategory"], state["color"])
                        for state in sorted(EXPORTED["states"], key=lambda state: state["order"])]
        self.assertEqual(on_the_board, [(state["name"], state["category"], state["color"]) for state in DEFINITION["states"]])
        self.assertEqual(5, len(STATES))

    def test_its_engine_fields_are_the_fields_of_the_type_on_the_board(self):
        on_the_board = sorted(field["referenceName"] for field in EXPORTED["fields"]
                              if field["referenceName"].startswith("Custom.Gatehouse"))
        self.assertEqual(on_the_board, sorted("Custom." + name.replace(" ", "") for name in DEFINITION["engineFields"]))
        self.assertEqual(AISYSTEM["engineFields"], DEFINITION["engineFields"], "one engine, the same five fields")

    def test_a_card_moves_as_an_aisystem_card_does(self):
        # Section 6 of the plan: the order of the states of Requirement, as for AISystem.
        self.assertEqual({state: sorted(moves) for state, moves in AISYSTEM["transitions"].items()},
                         {state: sorted(moves) for state, moves in DEFINITION["transitions"].items()})

    def test_the_rules_refuse_exactly_the_moves_the_definition_does_not_allow(self):
        rules = ensure_aisystem.state_order_rules(DEFINITION)
        self.assertEqual({ensure_aisystem.RULE_PREFIX + state: refused for state, refused in REFUSED.items()},
                         {rule["name"]: [action["value"] for action in rule["actions"]] for rule in rules})
        for state in STATES:
            refused = REFUSED.get(state, [])
            self.assertEqual(sorted(STATES), sorted([state] + refused + DEFINITION["transitions"][state]), state)
        self.assertEqual(8, sum(len(refused) for refused in REFUSED.values()))

    def test_a_person_can_ask_for_the_next_phase_and_ask_again_after_a_rejection(self):
        # A person asks for a phase by moving the card to Drafting (section 2 of the plan).
        for start in ("New", "Approved", "Rejected"):
            self.assertIn("Drafting", DEFINITION["transitions"][start], start)

    def test_the_hub_makes_two_moves_and_neither_decides_anything(self):
        moves = [tuple(move) for move in DEFINITION["hubMoves"]]
        self.assertEqual([("Drafting", "Awaiting approval"), ("Approved", "Awaiting approval")], moves)
        for start, to in moves:
            self.assertIn(to, DEFINITION["transitions"][start])
            self.assertNotIn(to, DEFINITION["reviewers"]["decide"])
            self.assertIn([start, to], AISYSTEM["hubMoves"], "no move the engine does not make already")

    def test_the_hub_does_not_move_a_card_that_is_not_enough_back(self):
        # Question 5 of the build plan, answered on 26 November 2026: the card stays in Drafting
        # with the list of what is missing, and a person moves it back.
        self.assertFalse([move for move in DEFINITION["hubMoves"] if move[1] == "New"])
        self.assertIn("New", DEFINITION["transitions"]["Drafting"])

    def test_one_group_of_reviewers_decides(self):
        self.assertEqual(AISYSTEM["reviewers"], DEFINITION["reviewers"])
        self.assertEqual(["Approved", "Rejected"], DEFINITION["reviewers"]["decide"])

    def test_it_holds_the_order_of_the_states_and_nothing_of_the_type_itself(self):
        self.assertIs(True, DEFINITION["stateOrderOnly"])
        for part in ("fields", "picklists", "layout", "rules"):
            self.assertNotIn(part, DEFINITION, "the type was made by hand: the definition does not describe it")


class Fixture:
    def __init__(self):
        self.store = fake_ado.Store()
        self.server, self.url = fake_ado.start(self.store)
        self.by_hand()

    def by_hand(self):
        """The Requirement type as the export shows it: five states of its own and no rule."""
        self.store.wits["Gatehouse.Requirement"] = {
            "name": "Requirement", "referenceName": "Gatehouse.Requirement", "customization": "custom",
            "color": EXPORTED["summary"]["color"], "icon": EXPORTED["summary"]["icon"], "fields": {}, "rules": [],
            "states": {state["name"]: {"id": state["id"], "name": state["name"], "stateCategory": state["stateCategory"],
                                       "color": state["color"], "customizationType": "custom", "hidden": False,
                                       "order": state["order"]} for state in EXPORTED["states"]}}

    def ensure(self, *args):
        out = io.StringIO()
        with contextlib.redirect_stdout(out):
            code = ensure_aisystem.main(["--base-url", self.url, *args])
        return code, out.getvalue()

    def check(self, *args):
        out = io.StringIO()
        with contextlib.redirect_stdout(out):
            code = check_state_order.main(["--base-url", self.url, "--definition", str(FILE), *args])
        return code, out.getvalue()

    def cards(self, type_name="Requirement", first_id=3):
        for offset, state in enumerate(STATES):
            self.store.workitems[first_id + offset] = {
                "System.Title": f"Tamarack requirement in {state}", "System.State": state, "System.WorkItemType": type_name}

    def requirement(self):
        return self.store.wits["Gatehouse.Requirement"]

    def close(self):
        self.server.shutdown()
        self.server.server_close()


class OnTheBoard(unittest.TestCase):
    def setUp(self):
        self.fx = Fixture()
        self.addCleanup(self.fx.close)

    def applied(self):
        code, out = self.fx.ensure(*ONLY, "--apply", "--yes")
        self.assertEqual(0, code, out)
        return out

    def names(self):
        return [rule["name"] for rule in self.fx.requirement()["rules"]]


class TheRules(OnTheBoard):
    # The rules are on the live board since 27 November 2026: Qussai applied the four of the
    # order with the script, the rule of the reviewers was made in the portal, and he exported
    # the process. Until then the export showed no rule on the type, and a test held that.

    def test_the_export_shows_the_four_rules_of_the_order_as_the_definition_makes_them(self):
        made = {rule["name"]: rule for rule in ensure_aisystem.state_order_rules(DEFINITION)}
        shown = {rule["name"]: rule for rule in EXPORTED["rules"] if rule["name"].startswith(ensure_aisystem.RULE_PREFIX)}
        self.assertEqual(4, len(made))
        self.assertEqual(sorted(made), sorted(shown))
        for name, rule in made.items():
            live = shown[name]
            self.assertFalse(live["isDisabled"], name)
            self.assertEqual(
                [(part["conditionType"], part["field"], part["value"]) for part in rule["conditions"]],
                [(part["conditionType"], part["field"], part["value"]) for part in live["conditions"]], name)
            # The service keeps the actions in an order of its own.
            self.assertEqual(
                sorted((part["actionType"], part["targetField"], part["value"]) for part in rule["actions"]),
                sorted((part["actionType"], part["targetField"], part["value"]) for part in live["actions"]), name)

    def test_the_export_shows_one_rule_of_the_reviewers_for_the_states_a_reviewer_decides(self):
        # One rule with an action for each state. The service refuses a second rule with the
        # same condition and the same kind of action (VS1640113, seen on 27 November 2026).
        rule, = [rule for rule in EXPORTED["rules"] if rule["name"].startswith("Gatehouse reviewers")]
        self.assertFalse(rule["isDisabled"])
        condition, = rule["conditions"]
        self.assertEqual("whenCurrentUserIsNotMemberOfGroup", condition["conditionType"])
        # The service names the group by its id, not by its name.
        self.assertRegex(condition["value"], r"^[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}$")
        self.assertEqual(
            sorted(("disallowValue", "System.State", state) for state in DEFINITION["reviewers"]["decide"]),
            sorted((part["actionType"], part["targetField"], part["value"]) for part in rule["actions"]))

    def test_the_export_shows_no_other_rule_on_the_type(self):
        self.assertEqual(5, len(EXPORTED["rules"]))
        self.assertEqual(5, len({rule["id"] for rule in EXPORTED["rules"]}))

    def test_the_script_would_change_nothing_on_a_board_that_holds_the_exported_rules(self):
        # The board as the export shows it today: a preview of the script plans no change, and
        # the rule of the reviewers, which a person made, is not one of its own.
        self.fx.requirement()["rules"] = copy.deepcopy(EXPORTED["rules"])
        code, out = self.fx.ensure(*ONLY)
        self.assertEqual(0, code, out)
        self.assertIn("Preview only: 0 change(s) planned, 1 warning(s).", out)
        self.assertIn('WARN rule "Gatehouse reviewers: Approved and Rejected" also restricts the state', out)
        self.assertIn("left as it is", out)
        self.assertEqual([], self.fx.store.writes)

    def test_a_run_that_could_change_the_type_itself_is_refused_before_any_call(self):
        before = copy.deepcopy(self.fx.requirement())
        for args in ([], ["--apply", "--yes"], ["--without-state-order", "--apply", "--yes"]):
            with self.assertRaises(SystemExit) as stopped:
                self.fx.ensure("--definition", str(FILE), *args)
            self.assertIn("holds only the order of the states of Requirement", str(stopped.exception))
            self.assertIn("Run with --state-order-only.", str(stopped.exception))
        self.assertEqual([], self.fx.store.writes)
        self.assertEqual(before, self.fx.requirement())

    def test_a_preview_names_the_four_rules_and_writes_nothing(self):
        code, out = self.fx.ensure(*ONLY)
        self.assertEqual(0, code, out)
        self.assertEqual([], self.fx.store.writes)
        for state, refused in REFUSED.items():
            self.assertIn(f'would add rule "Gatehouse state order: from {state}": no move to {", ".join(refused)}', out)
        self.assertIn("Preview only: 4 change(s) planned", out)

    def test_apply_adds_the_four_rules_and_changes_nothing_else_of_the_type(self):
        before = copy.deepcopy(self.fx.requirement())
        self.applied()
        self.assertEqual([ensure_aisystem.RULE_PREFIX + state for state in REFUSED], self.names())
        self.assertEqual(ensure_aisystem.state_order_rules(DEFINITION),
                         [{key: rule[key] for key in ("name", "conditions", "actions", "isDisabled")}
                          for rule in self.fx.requirement()["rules"]])
        after = copy.deepcopy(self.fx.requirement())
        after["rules"] = []
        self.assertEqual(before, after)
        self.assertEqual(["POST"] * 4, [method for method, _ in self.fx.store.writes])
        for _, path in self.fx.store.writes:
            self.assertEqual(f"{fake_ado.WP}/workItemTypes/Gatehouse.Requirement/rules", path)

    def test_a_second_apply_changes_nothing(self):
        self.applied()
        self.fx.store.writes.clear()
        self.assertIn("Nothing to do.", self.applied())
        self.assertEqual([], self.fx.store.writes)

    def test_the_rules_of_an_aisystem_card_are_not_touched(self):
        code, out = self.fx.ensure("--apply", "--yes")
        self.assertEqual(0, code, out)
        before = copy.deepcopy(self.fx.store.wits["Gatehouse.AISystem"])
        self.applied()
        self.assertEqual(before, self.fx.store.wits["Gatehouse.AISystem"])

    def test_the_rules_can_be_taken_away_again(self):
        self.applied()
        code, out = self.fx.ensure(*ONLY, "--without-state-order", "--apply", "--yes")
        self.assertEqual(0, code, out)
        self.assertEqual([], self.names())

    def test_a_rule_a_person_made_is_left_where_it_is(self):
        mine = {"id": "reviewers-Approved", "name": "Gatehouse reviewers: Approved", "customizationType": "custom",
                "conditions": [{"conditionType": "$whenCurrentUserIsNotMemberOfGroup", "field": None, "value": "a-group"}],
                "actions": [{"actionType": "$disallowValue", "targetField": "System.State", "value": "Approved"}],
                "isDisabled": False}
        self.fx.requirement()["rules"].append(copy.deepcopy(mine))
        self.applied()
        self.assertIn(mine["name"], self.names())
        self.fx.ensure(*ONLY, "--without-state-order", "--apply", "--yes")
        self.assertEqual([mine["name"]], self.names())

    def test_without_the_type_on_the_board_nothing_is_made(self):
        del self.fx.store.wits["Gatehouse.Requirement"]
        with self.assertRaises(SystemExit) as stopped:
            self.fx.ensure(*ONLY, "--apply", "--yes")
        self.assertIn("work item type Requirement does not exist yet", str(stopped.exception))
        self.assertEqual([], self.fx.store.writes)
        self.assertNotIn("Gatehouse.Requirement", self.fx.store.wits)


class TheCheckOfTheMoves(OnTheBoard):
    GROUP = "the-group-as-the-service-names-it"

    def reviewers_rules(self):
        # One rule for both states, as the live board holds it: the service takes no second
        # rule with the same condition and the same kind of action.
        self.fx.requirement()["rules"].append({
            "id": "reviewers", "name": "Gatehouse reviewers: Approved and Rejected", "customizationType": "custom",
            "conditions": [{"conditionType": "$whenCurrentUserIsNotMemberOfGroup", "field": None, "value": self.GROUP}],
            "actions": [{"actionType": "$disallowValue", "targetField": "System.State", "value": state}
                        for state in DEFINITION["reviewers"]["decide"]],
            "isDisabled": False})

    def snapshot(self):
        return copy.deepcopy(self.fx.store.workitems), dict(self.fx.store.revs)

    def test_before_any_rule_every_move_is_open_and_the_report_says_how_many_will_close(self):
        self.fx.cards()
        code, out = self.fx.check("--before")
        self.assertEqual(0, code, out)
        self.assertIn("5 card(s) of type Requirement.", out)
        self.assertIn("RESULT before the rules: 20 moves tried, every one is open. 8 of them are moves the definition refuses. "
                      "This is the starting point.", out)

    def test_with_the_rules_every_move_is_as_the_definition_says_and_nothing_is_saved(self):
        self.applied()
        self.fx.cards()
        before = self.snapshot()
        code, out = self.fx.check()
        self.assertEqual(0, code, out)
        self.assertIn("RESULT: HELD. 20 moves tried, 20 as the definition says.", out)
        self.assertEqual(8, out.count("  refused  as the definition says"))
        self.assertEqual(12, out.count("  allowed  as the definition says"))
        self.assertIn("The hub's own moves: Drafting to Awaiting approval allowed, Approved to Awaiting approval allowed.", out)
        self.assertEqual(before, self.snapshot())

    def test_each_refused_move_is_refused_from_its_own_state(self):
        self.applied()
        self.fx.cards()
        _, out = self.fx.check()
        for state, refused in REFUSED.items():
            block = out.split(f"From {state} ")[1].split("\nFrom ")[0]
            for to in refused:
                self.assertRegex(block, rf"to {to} +refused  as the definition says", f"{state} to {to}")

    def test_without_the_rules_the_check_says_which_moves_are_still_open(self):
        self.fx.cards()
        code, out = self.fx.check()
        self.assertEqual(1, code, out)
        self.assertNotIn("RESULT: HELD", out)

    def test_a_rule_that_closes_a_move_a_person_needs_is_reported_as_harm(self):
        self.applied()
        self.fx.requirement()["rules"].append({
            "id": "too-much", "name": "Too much", "customizationType": "custom",
            "conditions": [{"conditionType": "$whenWas", "field": "System.State", "value": "Approved"}],
            "actions": [{"actionType": "$disallowValue", "targetField": "System.State", "value": "Drafting"}],
            "isDisabled": False})
        self.fx.cards()
        code, out = self.fx.check()
        self.assertEqual(2, code, out)
        self.assertIn("RESULT: HARM. 1 move(s) that must stay open are refused: Approved to Drafting.", out)
        # The command to take the rules away names this definition. Without it the script
        # reads the definition of AISystem, and would take the rules of that type away.
        self.assertIn(f"  python scripts/gatehouse_process/ensure_aisystem.py --definition {FILE.as_posix()} "
                      "--state-order-only --without-state-order --apply", out)

    def test_the_command_the_check_prints_takes_away_the_rules_of_requirement_and_of_no_other_type(self):
        code, out = self.fx.ensure("--apply", "--yes")
        self.assertEqual(0, code, out)
        aisystem = copy.deepcopy(self.fx.store.wits["Gatehouse.AISystem"])
        self.applied()
        self.fx.requirement()["rules"].append({
            "id": "too-much", "name": "Gatehouse state order: from Awaiting approval", "customizationType": "custom",
            "conditions": [{"conditionType": "$whenWas", "field": "System.State", "value": "Awaiting approval"}],
            "actions": [{"actionType": "$disallowValue", "targetField": "System.State", "value": "New"}],
            "isDisabled": False})
        self.fx.cards()
        _, out = self.fx.check()
        printed = next(line for line in out.splitlines() if "--without-state-order" in line).split()
        self.assertEqual(["python", "scripts/gatehouse_process/ensure_aisystem.py"], printed[:2])
        code, said = self.fx.ensure(*printed[2:], "--yes")
        self.assertEqual(0, code, said)
        self.assertEqual([], self.names())
        self.assertEqual(aisystem, self.fx.store.wits["Gatehouse.AISystem"])

    def test_cards_of_another_type_are_not_tried(self):
        self.applied()
        self.fx.cards(type_name="AISystem")
        code, out = self.fx.check()
        self.assertIn("0 card(s) of type Requirement.", out)
        self.assertEqual(4, code, out)
        self.assertIn("RESULT: NOTHING TRIED. No card of type Requirement is in any of the states", out)
        self.assertNotIn("HELD", out)

    def test_a_check_before_the_rules_that_tried_nothing_does_not_say_that_every_move_is_open(self):
        code, out = self.fx.check("--before")
        self.assertEqual(4, code, out)
        self.assertIn("RESULT: NOTHING TRIED.", out)
        self.assertNotIn("every one is open", out)

    def test_a_state_with_no_card_is_said_and_not_counted_as_held(self):
        self.applied()
        self.fx.cards()
        del self.fx.store.workitems[3 + STATES.index("Rejected")]
        _, out = self.fx.check()
        self.assertIn("From Rejected: no card is in this state, so its 4 moves were not tried.", out)
        self.assertIn("16 moves tried", out)

    def test_a_reviewer_may_decide(self):
        self.applied()
        self.reviewers_rules()
        self.fx.store.member_of = {self.GROUP}
        self.fx.cards()
        code, out = self.fx.check()
        self.assertEqual(0, code, out)
        self.assertIn('Reviewers: only a member of the group "Gatehouse Reviewers" may move a card to Approved or Rejected. '
                      "This run is taken as one by a member of the group: the check does not look who is in the group.", out)
        self.assertIn("RESULT: HELD. 20 moves tried, 20 as the definition says.", out)

    def test_a_person_outside_the_group_cannot_decide_and_the_hub_still_makes_its_moves(self):
        self.applied()
        self.reviewers_rules()
        self.fx.cards()
        code, out = self.fx.check("--not-a-reviewer")
        self.assertEqual(0, code, out)
        block = out.split("From Awaiting approval ")[1].split("\nFrom ")[0]
        self.assertRegex(block, r"to Approved +refused  as the definition says for a person outside the group")
        self.assertRegex(block, r"to Rejected +refused  as the definition says for a person outside the group")
        self.assertEqual(2, out.count("for a person outside the group"))
        self.assertIn("RESULT: HELD. 20 moves tried, 20 as the definition says.", out)
        # The hub is in no group of reviewers: its two moves must stay open for such a caller.
        self.assertIn("The hub's own moves: Drafting to Awaiting approval allowed, Approved to Awaiting approval allowed.", out)


if __name__ == "__main__":
    unittest.main()

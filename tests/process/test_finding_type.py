"""The Finding work item type: process/finding.definition.json, made by the same script as the
AISystem type, with one rule about fields (a reviewed result needs a reason).

Run with:  python -m unittest discover -s tests/process -v
"""
import contextlib
import copy
import io
import json
import re
import sys
import tempfile
import unittest
import urllib.error
import urllib.request
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "scripts" / "gatehouse_process"))
sys.path.insert(0, str(Path(__file__).resolve().parent))

import ensure_aisystem  # noqa: E402
import fake_ado  # noqa: E402

FINDING = ROOT / "process" / "finding.definition.json"
DEFINITION = json.loads(FINDING.read_text(encoding="utf-8"))
AISYSTEM = json.loads((ROOT / "process" / "aisystem.definition.json").read_text(encoding="utf-8"))
RULE = "Gatehouse field rule: a reviewed result needs a reason"


class Fixture:
    def __init__(self, definition=FINDING):
        self.store = fake_ado.Store()
        self.server, self.url = fake_ado.start(self.store)
        self.definition = definition

    def run(self, *args, definition=None):
        out = io.StringIO()
        with contextlib.redirect_stdout(out):
            try:
                code = ensure_aisystem.main(
                    ["--base-url", self.url, "--definition", str(definition or self.definition), *args])
            except SystemExit as stop:
                code = stop.code
        return code, out.getvalue()

    def close(self):
        self.server.shutdown()
        self.server.server_close()


def changed(change):
    """A copy of the definition with one change, as a file the script can read."""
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


class TheDefinition(unittest.TestCase):
    def test_the_results_are_the_five_words_of_the_engine(self):
        core = (ROOT / "src" / "Gatehouse.Core" / "Finding.cs").read_text(encoding="utf-8")
        block = core[core.index("public static class FindingResults"):]
        block = block[:block.index("}")]
        words = re.findall(r'public const string \w+ = "([^"]+)";', block)
        self.assertEqual(len(words), 5)
        picklist = next(p for p in DEFINITION["picklists"] if p["name"] == "Gatehouse Result")
        self.assertEqual(picklist["items"], words)

    def test_the_result_and_the_reviewed_result_take_the_same_values(self):
        by_name = {f["name"]: f for f in DEFINITION["fields"]}
        self.assertEqual(by_name["Gatehouse Result"]["picklist"], "Gatehouse Result")
        self.assertEqual(by_name["Gatehouse Reviewed Result"]["picklist"], "Gatehouse Result")

    def test_no_field_is_required_so_the_hub_can_create_a_finding_and_a_person_need_not_review_it(self):
        self.assertEqual([f["name"] for f in DEFINITION["fields"] if f["required"]], [])

    def test_its_fields_are_its_own_and_only_the_run_id_is_shared_with_the_system_card(self):
        own = {f["referenceName"] for f in DEFINITION["fields"]}
        self.assertTrue(all(ref.startswith("Custom.Gatehouse") for ref in own))
        self.assertEqual(len(own), len(DEFINITION["fields"]))
        self.assertEqual(own & {f["referenceName"] for f in AISYSTEM["fields"]}, set())
        self.assertEqual(DEFINITION["engineFields"], ["Gatehouse Run ID"])

    def test_every_field_is_on_the_form_once(self):
        placed = [name for group in DEFINITION["layout"]["groups"] for name in group["fields"]]
        wanted = [f["name"] for f in DEFINITION["fields"]] + DEFINITION["engineFields"]
        self.assertEqual(sorted(placed), sorted(wanted))

    def test_it_has_one_state_for_each_category_and_no_order_of_states(self):
        self.assertEqual([(s["name"], s["category"]) for s in DEFINITION["states"]],
                         [("New", "Proposed"), ("In remediation", "InProgress"),
                          ("Resolved", "Resolved"), ("Closed", "Completed")])
        self.assertNotIn("transitions", DEFINITION)
        self.assertIsNone(ensure_aisystem.state_order_rules(DEFINITION))

    def test_the_rule_as_the_rest_api_takes_it(self):
        self.assertEqual(ensure_aisystem.field_rules(DEFINITION), [{
            "name": RULE,
            "conditions": [{"conditionType": "whenNot", "field": "Custom.GatehouseReviewedResult", "value": ""}],
            "actions": [{"actionType": "makeRequired", "targetField": "Custom.GatehouseOverrideReason", "value": ""}],
            "isDisabled": False,
        }])


class TheFirstRealApply(unittest.TestCase):
    """On 11 November 2026 the first apply against the real organization stopped at its rule.
    The service answered 400, "Error converting value", to each type of the rule: the script
    spelled them with the dollar sign of the sample request in the REST reference, and the
    service takes them as the two enumerations of the same page have them. The fake had taken
    whatever the script sent, so every test was green. A second apply the same morning spelled
    the types right and stopped at the same rule: the service does not know the condition
    "whenValueIsDefined", which the enumeration lists. These tests hold what was learned."""

    def setUp(self):
        self.fx = Fixture()
        self.addCleanup(self.fx.close)

    def finding(self):
        return self.fx.store.wits["Gatehouse.Finding"]

    def send_rule(self, method, body=None, rule_id=""):
        request = urllib.request.Request(
            f"{self.fx.url}{fake_ado.WP}/workItemTypes/Gatehouse.Finding/rules{'/' + rule_id if rule_id else ''}?api-version=7.1",
            data=None if body is None else json.dumps(body).encode(), method=method,
            headers={"Content-Type": "application/json"})
        try:
            with urllib.request.urlopen(request) as answer:
                return answer.status, answer.read().decode()
        except urllib.error.HTTPError as error:
            return error.code, error.read().decode()

    def post_rule(self, body):
        return self.send_rule("POST", body)

    def test_the_fake_refuses_a_type_with_a_dollar_sign_in_the_words_of_the_service(self):
        self.fx.run("--apply", "--yes")
        status, text = self.post_rule({
            "name": "with the sign", "isDisabled": False,
            "conditions": [{"conditionType": "$whenValueIsDefined", "field": "Custom.GatehouseReviewedResult", "value": ""}],
            "actions": [{"actionType": "$makeRequired", "targetField": "Custom.GatehouseOverrideReason", "value": ""}]})
        self.assertEqual(status, 400)
        message = json.loads(text)["value"]["Message"]
        models = "Microsoft.TeamFoundation.WorkItemTracking.Process.WebApi.Models"
        self.assertIn(f"Error converting value \"$whenValueIsDefined\" to type '{models}.RuleConditionType'. "
                      "Path 'conditions[0].conditionType'", message)
        self.assertIn(f"Error converting value \"$makeRequired\" to type '{models}.RuleActionType'. "
                      "Path 'actions[0].actionType'", message)
        self.assertEqual(len(self.finding()["rules"]), 1)  # only the one the script made

    def test_the_fake_refuses_a_condition_the_service_does_not_know_in_the_words_of_the_service(self):
        # The second apply of 11 November 2026: the type was spelled right, and the service did
        # not know the condition. The enumeration of the reference lists it all the same.
        self.fx.run("--apply", "--yes")
        status, text = self.post_rule({
            "name": "a value is defined", "isDisabled": False,
            "conditions": [{"conditionType": "whenValueIsDefined", "field": "Custom.GatehouseReviewedResult", "value": ""}],
            "actions": [{"actionType": "makeRequired", "targetField": "Custom.GatehouseOverrideReason", "value": ""}]})
        self.assertEqual(status, 400)
        answer = json.loads(text)
        self.assertEqual(answer["message"], "VS1640105: Unrecognized value '$whenValueIsDefined' for property condition.conditionType.")
        self.assertEqual(answer["typeKey"], "FieldRuleModelValidationException")
        self.assertIn("whenValueIsDefined", fake_ado.CONDITION_TYPES)
        self.assertNotIn("whenValueIsDefined", fake_ado.RECOGNIZED_CONDITIONS)
        self.assertEqual(len(self.finding()["rules"]), 1)  # only the one the script made

    def test_the_fake_takes_has_a_value_as_not_equal_to_nothing(self):
        self.fx.run("--apply", "--yes")
        status, _ = self.post_rule({
            "name": "not equal to nothing", "isDisabled": False,
            "conditions": [{"conditionType": "whenNot", "field": "Custom.GatehouseConfidence", "value": ""}],
            "actions": [{"actionType": "makeRequired", "targetField": "Custom.GatehouseInstrument", "value": ""}]})
        self.assertEqual(status, 200)

    def test_the_fake_holds_a_rule_that_is_changed_as_it_holds_a_new_one(self):
        self.fx.run("--apply", "--yes")
        before = copy.deepcopy(self.finding()["rules"][0])
        for kind, words in (("$whenNot", "Error converting value"), ("whenValueIsDefined", "VS1640105: Unrecognized value")):
            body = copy.deepcopy(before)
            body["conditions"][0]["conditionType"] = kind
            status, text = self.send_rule("PUT", body, rule_id=before["id"])
            self.assertEqual(status, 400, kind)
            self.assertIn(words, text)
            self.assertEqual(self.finding()["rules"], [before], kind)
        # The same rule with another target is taken.
        body = copy.deepcopy(before)
        body["actions"][0]["targetField"] = "Custom.GatehouseConfidence"
        status, _ = self.send_rule("PUT", body, rule_id=before["id"])
        self.assertEqual(status, 200)
        self.assertEqual(self.finding()["rules"][0]["actions"][0]["targetField"], "Custom.GatehouseConfidence")

    def test_the_fake_gives_a_rule_back_as_the_service_did_unless_a_test_asks_for_the_spelling_of_the_reference(self):
        # The real service gave its rules back without the dollar sign on 11 November 2026 (the
        # export of that day). So that is how the fake starts. Every sample answer of the REST
        # reference spells a type with the sign, so a test can ask for that spelling.
        self.fx.run("--apply", "--yes")
        self.assertEqual(self.fx.store.rule_spelling, "plain")
        for spelling, mark in (("dollar", "$"), ("plain", "")):
            self.fx.store.rule_spelling = spelling
            status, text = self.send_rule("GET")
            self.assertEqual(status, 200)
            rule = json.loads(text)["value"][0]
            self.assertEqual([c["conditionType"] for c in rule["conditions"]], [mark + "whenNot"], spelling)
            self.assertEqual([a["actionType"] for a in rule["actions"]], [mark + "makeRequired"], spelling)
            # As in the export: the condition with its empty value, the action with the value
            # null, and the rule saying that it is not disabled.
            self.assertEqual(rule["conditions"][0], {"conditionType": mark + "whenNot", "field": "Custom.GatehouseReviewedResult", "value": ""})
            self.assertEqual(rule["actions"][0], {"actionType": mark + "makeRequired", "targetField": "Custom.GatehouseOverrideReason", "value": None})
            self.assertEqual((rule["isDisabled"], rule["customizationType"]), (False, "custom"))
        # What the fake keeps is what was sent, whichever way it gives it back.
        self.assertEqual(self.finding()["rules"][0]["conditions"][0]["conditionType"], "whenNot")

    def test_the_fake_refuses_a_refusal_of_a_value_that_is_not_about_the_state(self):
        # From the page of the Azure DevOps provider for Terraform, not from a real answer.
        self.fx.run("--apply", "--yes")
        for body in (
            {"name": "not on the state", "isDisabled": False,
             "conditions": [{"conditionType": "whenWas", "field": "System.State", "value": "New"}],
             "actions": [{"actionType": "disallowValue", "targetField": "Custom.GatehouseResult", "value": "met"}]},
            {"name": "no state before", "isDisabled": False,
             "conditions": [{"conditionType": "when", "field": "System.State", "value": "New"}],
             "actions": [{"actionType": "disallowValue", "targetField": "System.State", "value": "Closed"}]},
        ):
            status, text = self.post_rule(body)
            self.assertEqual(status, 400, body["name"])
            self.assertIn("(fake of the service)", text)

    def test_every_type_the_script_sends_is_a_value_of_the_two_enumerations(self):
        rules = ensure_aisystem.field_rules(DEFINITION) + ensure_aisystem.state_order_rules(AISYSTEM)
        self.assertEqual(len(rules), 5)
        for rule in rules:
            self.assertEqual(fake_ado.rule_type_errors(rule), [], rule["name"])
            for condition in rule["conditions"]:
                self.assertIn(condition["conditionType"], fake_ado.CONDITION_TYPES)
            for action in rule["actions"]:
                self.assertIn(action["actionType"], fake_ado.ACTION_TYPES)
            self.assertIsNone(fake_ado.unrecognized_condition(rule), rule["name"])
            self.assertIsNone(fake_ado.misplaced_refusal(rule), rule["name"])
        # And the two the Finding definition does not use today.
        self.assertEqual(ensure_aisystem.FIELD_CONDITIONS, {"defined": ("whenNot", ""), "not defined": ("when", "")})
        self.assertEqual(sorted(ensure_aisystem.FIELD_ACTIONS.values()), ["makeReadOnly", "makeRequired"])
        for kind in [kind for kind, _ in ensure_aisystem.FIELD_CONDITIONS.values()] + [ensure_aisystem.STATE_WAS]:
            self.assertIn(kind, fake_ado.RECOGNIZED_CONDITIONS)
        for kind in list(ensure_aisystem.FIELD_ACTIONS.values()) + [ensure_aisystem.REFUSE_VALUE]:
            self.assertIn(kind, fake_ado.ACTION_TYPES)

    def test_a_second_run_finds_nothing_to_do_whichever_way_the_service_spells_a_type_back(self):
        # The sample answer of the REST reference spells a type with the dollar sign. How the
        # real service gives a rule back is not known yet, so both ways must read as the same rule.
        for spelling in ("plain", "dollar"):
            fx = Fixture()
            self.addCleanup(fx.close)
            fx.store.rule_spelling = spelling
            code, out = fx.run("--apply", "--yes")
            self.assertEqual(code, 0, out)
            self.assertIn("Check pass: 0 difference(s) left", out)
            code, out = fx.run()
            self.assertIn("0 change(s) planned", out, spelling)

    def test_a_rule_the_service_refuses_stops_the_run_in_plain_words_with_the_form_already_placed(self):
        self.fx.store.refuse_rules = "Error converting value. The service did not take the rule."
        code, out = self.fx.run("--apply", "--yes")
        self.assertEqual(code, 1)
        self.assertNotIn("Traceback", out)
        steps = [line for line in out.split("\nApplying\n")[1].split("\n\nSTOPPED")[0].splitlines() if line.startswith("  ")]
        self.assertTrue(steps[-1].startswith(f'  add rule "{RULE}"'), steps[-1])
        self.assertIn(f"STOPPED. The service refused the last step above, after {len(steps) - 1} change(s) were made:", out)
        self.assertIn("Error converting value. The service did not take the rule.", out)
        self.assertIn("it can be run again", out)
        # Everything before the rule is made, and the fields are on the form: on 11 November
        # the form came after the rule and was left undone.
        self.assertEqual(self.finding()["rules"], [])
        groups = self.finding()["layout"]["pages"][0]["sections"][0]["groups"]
        self.assertEqual(sum(len(group["controls"]) for group in groups), 8)

        # Once the service takes the rule, a second run adds the rule and nothing else.
        self.fx.store.refuse_rules = None
        code, out = self.fx.run("--apply", "--yes")
        self.assertEqual(code, 0, out)
        self.assertIn("APPLIED 1 change(s). Check pass: 0 difference(s) left", out)
        self.assertEqual(len(self.finding()["rules"]), 1)

    def test_the_board_as_the_first_real_apply_left_it_is_finished_by_one_more_run(self):
        # The type, its fields and its states are there. The rule is not, and no field is on the form.
        self.fx.run("--apply", "--yes")
        self.finding()["rules"].clear()
        for section in self.finding()["layout"]["pages"][0]["sections"]:
            section["groups"] = []
        writes = len(self.fx.store.writes)

        code, out = self.fx.run()
        self.assertEqual(code, 0)
        self.assertIn("type Finding exists", out)
        self.assertIn(f'would add rule "{RULE}"', out)
        self.assertNotIn("would create", out)
        self.assertNotIn("would add field", out)
        self.assertEqual(len(self.fx.store.writes), writes)

        code, out = self.fx.run("--apply", "--yes")
        self.assertEqual(code, 0, out)
        self.assertIn("Check pass: 0 difference(s) left", out)
        self.assertEqual(len(self.finding()["rules"]), 1)
        groups = self.finding()["layout"]["pages"][0]["sections"][0]["groups"]
        self.assertEqual([group["label"] for group in groups], ["Finding", "Review", "Gatehouse run"])
        self.assertEqual(sum(len(group["controls"]) for group in groups), 8)


class EnsureFinding(unittest.TestCase):
    def setUp(self):
        self.fx = Fixture()
        self.addCleanup(self.fx.close)

    def finding(self):
        return self.fx.store.wits["Gatehouse.Finding"]

    def test_a_preview_writes_nothing(self):
        code, out = self.fx.run()
        self.assertEqual(code, 0)
        self.assertEqual(self.fx.store.writes, [])
        self.assertIn("would create work item type Finding", out)

    def test_apply_builds_the_type_with_its_fields_and_the_pick_list(self):
        code, out = self.fx.run("--apply", "--yes")
        self.assertEqual(code, 0, out)
        wit = self.finding()
        self.assertEqual(set(wit["fields"]), {f["referenceName"] for f in DEFINITION["fields"]} | {"Custom.GatehouseRunID"})
        self.assertFalse(any(field["required"] for field in wit["fields"].values()))
        (list_id, results), = [(key, item) for key, item in self.fx.store.lists.items() if item["name"] == "Gatehouse Result"]
        self.assertEqual(results["items"], ["met", "partially met", "not met", "not applicable", "unable to determine"])
        for name in ("Custom.GatehouseResult", "Custom.GatehouseReviewedResult"):
            self.assertEqual(self.fx.store.fields[name]["picklistId"], list_id)
        self.assertNotIn("picklistId", self.fx.store.fields["Custom.GatehouseOverrideReason"])

    def test_the_states_are_the_four_and_the_one_it_does_not_use_is_taken_away(self):
        # As on the real service on 11 November 2026: the state Active a new type starts with
        # is the type's own, so the script deletes it. The line of that day read the same.
        code, out = self.fx.run("--apply", "--yes")
        self.assertEqual(code, 0, out)
        states = self.finding()["states"]
        self.assertEqual(sorted(states), ["Closed", "In remediation", "New", "Resolved"])
        self.assertFalse(any(state["hidden"] for state in states.values()))
        self.assertIn("  delete state Active\n", out)
        self.assertNotIn("hide state", out)
        ranks = [fake_ado.RANK[s["stateCategory"]] for s in sorted(states.values(), key=lambda s: s["order"])]
        self.assertEqual(ranks, sorted(ranks))

    def test_apply_adds_the_rule_and_says_what_it_does(self):
        code, out = self.fx.run("--apply", "--yes")
        self.assertEqual(code, 0, out)
        rule = self.finding()["rules"]
        self.assertEqual(len(rule), 1)
        self.assertEqual(ensure_aisystem.rule_parts(rule[0]), ensure_aisystem.rule_parts(ensure_aisystem.field_rules(DEFINITION)[0]))
        self.assertIn(f'add rule "{RULE}": Custom.GatehouseReviewedResult has a value: makeRequired Custom.GatehouseOverrideReason', out)

    def test_every_field_is_placed_on_the_form(self):
        self.fx.run("--apply", "--yes")
        groups = self.finding()["layout"]["pages"][0]["sections"][0]["groups"]
        self.assertEqual([g["label"] for g in groups], ["Finding", "Review", "Gatehouse run"])
        self.assertEqual(sum(len(g["controls"]) for g in groups), 8)

    def test_a_second_apply_changes_nothing(self):
        self.fx.run("--apply", "--yes")
        writes = len(self.fx.store.writes)
        code, out = self.fx.run("--apply", "--yes")
        self.assertEqual(code, 0)
        self.assertIn("Nothing to do", out)
        self.assertEqual(len(self.fx.store.writes), writes)

    def test_a_rule_read_back_without_a_value_is_the_same_rule(self):
        # The service may answer null where the request held an empty text.
        self.fx.run("--apply", "--yes")
        rule = self.finding()["rules"][0]
        rule["conditions"][0]["value"] = None
        rule["actions"][0].pop("value")
        code, out = self.fx.run("--apply", "--yes")
        self.assertEqual(code, 0)
        self.assertIn("Nothing to do", out)

    def test_a_rule_that_was_changed_by_hand_is_corrected(self):
        self.fx.run("--apply", "--yes")
        rule = self.finding()["rules"][0]
        rule["actions"][0]["targetField"] = "Custom.GatehouseConfidence"
        code, out = self.fx.run("--apply", "--yes")
        self.assertEqual(code, 0, out)
        self.assertIn(f'correct rule "{RULE}"', out)
        self.assertEqual(self.finding()["rules"][0]["actions"][0]["targetField"], "Custom.GatehouseOverrideReason")
        self.assertEqual(self.finding()["rules"][0]["id"], rule["id"])

    def test_a_rule_that_was_switched_off_is_switched_on_again(self):
        self.fx.run("--apply", "--yes")
        self.finding()["rules"][0]["isDisabled"] = True
        code, out = self.fx.run("--apply", "--yes")
        self.assertEqual(code, 0, out)
        self.assertFalse(self.finding()["rules"][0]["isDisabled"])

    def test_a_rule_the_definition_no_longer_asks_for_is_removed_and_a_rule_of_a_person_is_left(self):
        self.fx.run("--apply", "--yes")
        mine = {"name": "Gatehouse field rule: an old one", "conditions": [], "actions": []}
        theirs = {"name": "Severity needs an owner", "conditions": [], "actions": []}
        for rule in (mine, theirs):
            self.finding()["rules"].append({"id": self.fx.store.new_id(), "customizationType": "custom", **rule})
        code, out = self.fx.run("--apply", "--yes")
        self.assertEqual(code, 0, out)
        self.assertIn('delete rule "Gatehouse field rule: an old one"', out)
        self.assertEqual(sorted(rule["name"] for rule in self.finding()["rules"]), [RULE, "Severity needs an owner"])

    def test_a_rule_of_a_state_order_is_left_on_a_type_whose_definition_has_no_order(self):
        # The definition says nothing about the order of the states, so the script does not
        # touch rules of that kind, even one with its own name.
        self.fx.run("--apply", "--yes")
        self.finding()["rules"].append({
            "id": self.fx.store.new_id(), "customizationType": "custom", "name": "Gatehouse state order: from New",
            "conditions": [{"conditionType": "$whenWas", "field": "System.State", "value": "New"}],
            "actions": [{"actionType": "$disallowValue", "targetField": "System.State", "value": "Closed"}]})
        code, out = self.fx.run("--apply", "--yes")
        self.assertEqual(code, 0, out)
        self.assertIn("Nothing to do", out)
        self.assertEqual(len(self.finding()["rules"]), 2)

    def test_an_empty_list_of_rules_takes_the_rule_away(self):
        self.fx.run("--apply", "--yes")
        code, out = self.fx.run("--apply", "--yes", definition=changed(lambda defn: defn.update(rules=[])))
        self.assertEqual(code, 0, out)
        self.assertEqual(self.finding()["rules"], [])

    def test_a_definition_that_says_nothing_about_rules_leaves_them_alone(self):
        self.fx.run("--apply", "--yes")
        code, out = self.fx.run("--apply", "--yes", definition=changed(lambda defn: defn.pop("rules")))
        self.assertEqual(code, 0, out)
        self.assertIn("Nothing to do", out)
        self.assertEqual([rule["name"] for rule in self.finding()["rules"]], [RULE])

    def test_the_state_order_alone_cannot_be_asked_of_a_type_without_one(self):
        self.fx.run("--apply", "--yes")
        writes = len(self.fx.store.writes)
        code, out = self.fx.run("--state-order-only", "--apply", "--yes")
        self.assertIn("there is no state order to apply", str(code))
        self.assertEqual(len(self.fx.store.writes), writes)


class TheSystemCardIsNotTouched(unittest.TestCase):
    """The block of the state order went to the operator before this change. It must do what
    it did: the rules about fields are no part of it."""

    def setUp(self):
        self.fx = Fixture(definition=ROOT / "process" / "aisystem.definition.json")
        self.addCleanup(self.fx.close)

    def test_a_field_rule_on_the_system_card_is_left_by_a_full_run_and_by_the_state_order_alone(self):
        self.fx.run("--apply", "--yes")
        wit = self.fx.store.wits["Gatehouse.AISystem"]
        wit["rules"].append({"id": self.fx.store.new_id(), "customizationType": "custom",
                             "name": "Gatehouse field rule: made by hand", "conditions": [], "actions": []})
        for args in (("--apply", "--yes"), ("--state-order-only", "--apply", "--yes")):
            code, out = self.fx.run(*args)
            self.assertEqual(code, 0, out)
            self.assertIn("Nothing to do", out)
        self.assertEqual(len(wit["rules"]), 5)  # the four of the state order and the one made by hand

    def test_the_state_order_alone_does_not_add_a_field_rule_even_when_the_definition_has_one(self):
        self.fx.run("--apply", "--yes", "--without-state-order")

        def with_rule(defn):
            defn.clear()
            defn.update(copy.deepcopy(AISYSTEM))
            defn["rules"] = [{"name": "an owner needs a use",
                              "when": [{"field": "Gatehouse Frameworks", "is": "defined"}],
                              "then": [{"require": "Gatehouse Intended Use"}]}]
        code, out = self.fx.run("--state-order-only", "--apply", "--yes", definition=changed(with_rule))
        self.assertEqual(code, 0, out)
        names = [rule["name"] for rule in self.fx.store.wits["Gatehouse.AISystem"]["rules"]]
        self.assertEqual(len(names), 4)
        self.assertTrue(all(name.startswith("Gatehouse state order: from ") for name in names))


class RulesThatCannotBeMade(unittest.TestCase):
    def refused(self, change, words):
        defn = copy.deepcopy(DEFINITION)
        change(defn)
        with self.assertRaises(SystemExit) as stop:
            ensure_aisystem.field_rules(defn)
        self.assertIn(words, str(stop.exception))

    def rule(self, defn):
        return defn["rules"][0]

    def test_a_rule_without_a_name(self):
        self.refused(lambda d: self.rule(d).update(name=" "), "needs a name")

    def test_two_rules_with_one_name(self):
        self.refused(lambda d: d["rules"].append(copy.deepcopy(d["rules"][0])), "two rules")

    def test_a_field_the_definition_does_not_have(self):
        self.refused(lambda d: self.rule(d)["when"][0].update(field="Severity"), "not a field of the definition")
        self.refused(lambda d: self.rule(d).update(then=[{"require": "Severity"}]), "not a field of the definition")

    def test_no_condition_and_more_than_two(self):
        self.refused(lambda d: self.rule(d).update(when=[]), "one or two conditions")
        self.refused(lambda d: self.rule(d).update(when=self.rule(d)["when"] * 3), "one or two conditions")

    def test_no_action_and_more_than_ten(self):
        self.refused(lambda d: self.rule(d).update(then=[]), "between one and 10 actions")
        self.refused(lambda d: self.rule(d).update(then=self.rule(d)["then"] * 11), "between one and 10 actions")

    def test_a_condition_the_script_does_not_know(self):
        self.refused(lambda d: self.rule(d)["when"][0].update({"is": "changed"}), 'a condition says "is"')

    def test_an_action_the_script_does_not_know_or_two_in_one(self):
        self.refused(lambda d: self.rule(d).update(then=[{"hide": "Gatehouse Override Reason"}]), "an action is one of")
        self.refused(lambda d: self.rule(d).update(
            then=[{"require": "Gatehouse Override Reason", "readOnly": "Gatehouse Result"}]), "an action is one of")

    def test_two_conditions_and_a_read_only_action_are_taken(self):
        defn = copy.deepcopy(DEFINITION)
        defn["rules"] = [{"name": "once reviewed, the result stays",
                          "when": [{"field": "Gatehouse Reviewed Result", "is": "defined"},
                                   {"field": "Gatehouse Override Reason", "is": "not defined"}],
                          "then": [{"readOnly": "Gatehouse Result"}]}]
        rule = ensure_aisystem.field_rules(defn)[0]
        # "Has a value" is "not equal to nothing", and "has no value" is "equal to nothing".
        self.assertEqual([(c["conditionType"], c["value"]) for c in rule["conditions"]], [("whenNot", ""), ("when", "")])
        self.assertEqual(ensure_aisystem.what_it_does(rule).split(": ")[0],
                         f'{rule["conditions"][0]["field"]} has a value and {rule["conditions"][1]["field"]} has no value')
        self.assertEqual(rule["actions"], [{"actionType": "makeReadOnly", "targetField": "Custom.GatehouseResult", "value": ""}])


if __name__ == "__main__":
    unittest.main()

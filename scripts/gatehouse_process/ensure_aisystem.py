#!/usr/bin/env python3
"""Add the AISystem work item type to the Gatehouse inherited process.

Reads process/aisystem.definition.json, compares it with the live process and
makes up the difference. Safe to run again: a second run changes nothing.

  python scripts/gatehouse_process/ensure_aisystem.py            preview only
  python scripts/gatehouse_process/ensure_aisystem.py --apply    asks for a typed yes

The same script makes any work item type a definition describes. The Finding type:

  python scripts/gatehouse_process/ensure_aisystem.py --definition process/finding.definition.json

A definition that says "stateOrderOnly" is of a type a person made by hand, and holds only the
order of its states. It is run with --state-order-only and refused without. The Requirement type
of Forebay:

  python scripts/gatehouse_process/ensure_aisystem.py --definition process/requirement.definition.json --state-order-only

Needs az login on the tenant that owns the organization, and the permission
to edit the process (an organization owner has it).
"""
from __future__ import annotations

import argparse
import json
from pathlib import Path

from ado import Ado, AdoError, find_process

DEFINITION = Path(__file__).resolve().parents[2] / "process" / "aisystem.definition.json"


class Run:
    """Counts changes. In preview it only prints; when applying it calls."""

    def __init__(self, apply, quiet=False):
        self.apply, self.quiet = apply, quiet
        self.changes, self.warnings = 0, []

    def say(self, text):
        if not self.quiet:
            print(text)

    def act(self, text, fn, planned=None):
        self.changes += 1
        if not self.apply:
            self.say(f"  would {text}")
            return planned
        self.say(f"  {text}")
        return fn()

    def warn(self, text):
        self.warnings.append(text)
        self.say(f"  WARN {text}")


def ensure(ado, defn, run, state_order_only=False):
    process = find_process(ado, defn["process"])
    base = f"/_apis/work/processes/{process['typeId']}"
    if state_order_only:
        # Only the rules of the state order: the type, its fields, states and form are not read
        # for differences and cannot be changed by this run.
        name = defn["workItemType"]["name"]
        wit = next((w for w in ado.get(f"{base}/workItemTypes")["value"] if w["name"].lower() == name.lower()), None)
        if wit is None:
            raise SystemExit(f"work item type {name} does not exist yet; run without --state-order-only first")
        if state_order_rules(defn) is None:
            raise SystemExit('the definition has no "transitions": there is no state order to apply')
        ensure_rules(ado, base, wit["referenceName"], False, defn, run, state_order_only=True)
        return
    wit = ensure_type(ado, base, defn["workItemType"], run)
    wref = wit["referenceName"]
    new_type = bool(wit.get("_planned"))
    picklists = ensure_picklists(ado, defn.get("picklists", []), run)
    wanted = ensure_fields(ado, defn, picklists, run)
    ensure_type_fields(ado, base, wref, new_type, wanted, run)
    ensure_states(ado, base, wref, new_type, defn["states"], run)
    # The form before the rules: a rule the service refuses must not leave the fields off the
    # form, where people work. That happened on 11 November 2026.
    ensure_layout(ado, base, wref, new_type, defn["layout"], wanted, run)
    ensure_rules(ado, base, wref, new_type, defn, run)


def ensure_type(ado, base, spec, run):
    for wit in ado.get(f"{base}/workItemTypes")["value"]:
        if wit["name"].lower() == spec["name"].lower():
            run.say(f'  type {spec["name"]} exists ({wit["referenceName"]})')
            return wit
    body = {k: spec[k] for k in ("name", "description", "color", "icon") if k in spec}
    body["isDisabled"] = False
    return run.act(
        f'create work item type {spec["name"]}',
        lambda: ado.post(f"{base}/workItemTypes", body),
        planned={"referenceName": f'(new).{spec["name"]}', "_planned": True})


def ensure_picklists(ado, specs, run):
    """Returns pick list name -> id (None while the list is only planned)."""
    live = {item["name"].lower(): item for item in ado.get("/_apis/work/processes/lists")["value"]}
    ids = {}
    for spec in specs:
        body = {"name": spec["name"], "type": spec.get("type", "string"),
                "items": spec["items"], "isSuggested": False}
        found = live.get(spec["name"].lower())
        if found is None:
            made = run.act(f'create pick list {spec["name"]}',
                           lambda body=body: ado.post("/_apis/work/processes/lists", body),
                           planned={"id": None})
            ids[spec["name"]] = made["id"]
            continue
        ids[spec["name"]] = found["id"]
        items = ado.get(f"/_apis/work/processes/lists/{found['id']}").get("items", [])
        if sorted(items) != sorted(spec["items"]):
            run.act(f'update the values of pick list {spec["name"]}',
                    lambda body=body, found=found: ado.put(f"/_apis/work/processes/lists/{found['id']}", body))
    return ids


def ensure_fields(ado, defn, picklists, run):
    """Makes sure every field exists in the organization. Returns the list to put on the type."""
    live = {f["referenceName"]: f for f in ado.get("/_apis/wit/fields")["value"]}
    by_name = {f["name"].lower(): f for f in live.values()}
    wanted = []
    for spec in defn["fields"]:
        ref = spec["referenceName"]
        clash = by_name.get(spec["name"].lower())
        if ref not in live and clash is not None:
            run.warn(f'a field named "{spec["name"]}" already exists as {clash["referenceName"]}; using it')
            ref = clash["referenceName"]
        elif ref not in live:
            body = {"name": spec["name"], "referenceName": ref, "type": spec["type"],
                    "description": spec.get("description", ""), "usage": "workItem"}
            if spec["type"] == "identity":
                body["isIdentity"] = True
            if spec.get("picklist"):
                body.update({"isPicklist": True, "picklistId": picklists[spec["picklist"]]})
            run.act(f'create field {spec["name"]} ({ref})',
                    lambda body=body: ado.post("/_apis/wit/fields", body))
        wanted.append({"name": spec["name"], "ref": ref, "required": bool(spec.get("required"))})
    for name in defn.get("engineFields", []):
        found = by_name.get(name.lower())
        if found is None:
            run.warn(f'engine field "{name}" not found in the organization; not attached')
        else:
            wanted.append({"name": name, "ref": found["referenceName"], "required": False})
    return wanted


def ensure_type_fields(ado, base, wref, new_type, wanted, run):
    path = f"{base}/workItemTypes/{wref}/fields"
    have = {}
    if not new_type:
        have = {f["referenceName"]: f for f in ado.get(path)["value"]}
    for item in wanted:
        current = have.get(item["ref"])
        if current is None:
            body = {"referenceName": item["ref"], "required": item["required"], "allowGroups": False}
            run.act(f'add field {item["name"]} to the type',
                    lambda body=body: ado.post(path, body))
        elif bool(current.get("required")) != item["required"]:
            run.act(f'set required={item["required"]} on {item["name"]}',
                    lambda item=item: ado.patch(f'{path}/{item["ref"]}', {"required": item["required"]}))


CATEGORY_RANK = {"Proposed": 0, "InProgress": 1, "Resolved": 2, "Completed": 3, "Removed": 4}


def fetch_states(ado, path):
    return {s["name"].lower(): s for s in ado.get(path)["value"]}


def next_order(live, category):
    """Azure DevOps keeps the states in category order: Proposed, In progress, Resolved, Completed.
    A new state goes just after the last state whose category is not later than its own."""
    rank = CATEGORY_RANK[category]
    before = [s.get("order", 0) for s in live.values()
              if CATEGORY_RANK.get(s.get("stateCategory"), 0) <= rank]
    return max(before, default=0) + 1


def ensure_states(ado, base, wref, new_type, desired, run):
    path = f"{base}/workItemTypes/{wref}/states"
    if new_type:
        run.say("  states: the default states of the new type are reconciled once it exists")
    live = {} if new_type else fetch_states(ado, path)
    for spec in desired:
        current = live.get(spec["name"].lower())
        if current is None:
            body = {"name": spec["name"], "color": spec["color"], "stateCategory": spec["category"],
                    "order": next_order(live, spec["category"])}
            run.act(f'create state {spec["name"]} ({spec["category"]})',
                    lambda body=body: ado.post(path, body))
            if run.apply:
                live = fetch_states(ado, path)  # the service renumbers, so read the real order back
            else:
                live[spec["name"].lower()] = {"name": spec["name"], "stateCategory": spec["category"],
                                              "order": body["order"]}
            continue
        if current.get("stateCategory") != spec["category"]:
            run.warn(f'state {spec["name"]} is in category {current.get("stateCategory")}, '
                     f'wanted {spec["category"]}; a category cannot be changed, fix it in the process editor')
        if current.get("hidden"):
            run.act(f'show state {spec["name"]}',
                    lambda current=current: ado.put(f'{path}/{current["id"]}', {"hidden": False}))
        if current.get("color", "").lstrip("#").lower() != spec["color"].lower():
            run.act(f'set the colour of state {spec["name"]}',
                    lambda current=current, spec=spec: ado.patch(
                        f'{path}/{current["id"]}', {"color": spec["color"]}))
    names = {s["name"].lower() for s in desired}
    for name, current in live.items():
        if name in names:
            continue
        if current.get("customizationType") == "custom":
            run.act(f'delete state {current["name"]}',
                    lambda current=current: ado.delete(f'{path}/{current["id"]}'))
        elif not current.get("hidden"):
            run.act(f'hide state {current["name"]}',
                    lambda current=current: ado.put(f'{path}/{current["id"]}', {"hidden": True}))


RULE_PREFIX = "Gatehouse state order: from "
FIELD_RULE_PREFIX = "Gatehouse field rule: "
STATE_FIELD = "System.State"
MAX_ACTIONS = 10  # Microsoft Learn, Apply rules to workflow states: up to 10 actions for this condition
MAX_CONDITIONS = 2  # Microsoft Learn, Rules and rule evaluation: at most two conditions and 10 actions for most rules

# What a field rule of a definition may say, and how the service takes it. Two things were
# learned from the real service on 11 November 2026, each by an apply that stopped.
#
# The spelling. A type is sent as the two enumerations of the reference have it (Microsoft
# Learn, Processes, Rules, Add, api-version 7.1), without a dollar sign. The sample request on
# the same page has the sign, and the service answered 400, "Error converting value", to
# "$whenWas", "$disallowValue", "$whenValueIsDefined" and "$makeRequired".
#
# The conditions. The enumeration lists "whenValueIsDefined", and the service does not know it
# when a rule is added: 400, "VS1640105: Unrecognized value '$whenValueIsDefined' for property
# condition.conditionType". The service writes "has no value" as the condition "when" with an
# empty value: the sample answer of Rules, List in the reference has it twice, among 59 rules
# that use only when, whenChanged, whenNotChanged and whenWas. So "has a value" is sent as
# "whenNot" with an empty value. "whenNot" is one of the seven conditions that Microsoft's
# Terraform provider for Azure DevOps takes for this door. Its source names the five others,
# "whenValueIsDefined" among them, as "not supported by the API", with the same error, and
# its tests add a rule with "whenNot" and a value on the real service
# (github.com/microsoft/terraform-provider-azuredevops, resource_rule.go and its acceptance
# test, read at commit cb06bdf of 29 October 2026). Seen nowhere: "whenNot" with an empty
# value. To check at the next apply: that the service takes it. And then that it does what it
# should, which check_field_rules.py asks of the service itself.
#
# A rule that is read back is compared without the sign and without case (rule_parts),
# whichever way the service spells it.
FIELD_CONDITIONS = {"defined": ("whenNot", ""), "not defined": ("when", "")}
FIELD_ACTIONS = {"require": "makeRequired", "readOnly": "makeReadOnly"}
STATE_WAS = "whenWas"
REFUSE_VALUE = "disallowValue"


def field_rules(defn):
    """The rules about fields that the definition asks for under "rules", in the form the
    REST API takes. Each one says when (a field has a value, or has none) and then what (another
    field is required, or read only). A field is named as the definition names it."""
    refs = {field["name"]: field["referenceName"] for field in defn.get("fields", [])}

    def ref(name, rule):
        if name not in refs:
            raise SystemExit(f'rule "{rule}" names the field {name}, which is not a field of the definition')
        return refs[name]

    rules, seen = [], set()
    for spec in defn.get("rules", []):
        name = str(spec.get("name", "")).strip()
        if not name:
            raise SystemExit('every rule under "rules" needs a name')
        if name.lower() in seen:
            raise SystemExit(f'two rules under "rules" are named "{name}"')
        seen.add(name.lower())
        when, then = spec.get("when") or [], spec.get("then") or []
        if not 1 <= len(when) <= MAX_CONDITIONS:
            raise SystemExit(f'rule "{name}" needs one or two conditions under "when"')
        if not 1 <= len(then) <= MAX_ACTIONS:
            raise SystemExit(f'rule "{name}" needs between one and {MAX_ACTIONS} actions under "then"')
        conditions = []
        for condition in when:
            if condition.get("is") not in FIELD_CONDITIONS:
                raise SystemExit(f'rule "{name}": a condition says "is" {", ".join(FIELD_CONDITIONS)}; got {condition.get("is")!r}')
            kind, value = FIELD_CONDITIONS[condition["is"]]
            conditions.append({"conditionType": kind, "field": ref(condition.get("field"), name), "value": value})
        actions = []
        for action in then:
            kinds = [kind for kind in FIELD_ACTIONS if kind in action]
            if len(action) != 1 or len(kinds) != 1:
                raise SystemExit(f'rule "{name}": an action is one of {", ".join(FIELD_ACTIONS)} with the name of a field')
            actions.append({"actionType": FIELD_ACTIONS[kinds[0]], "targetField": ref(action[kinds[0]], name), "value": ""})
        rules.append({"name": FIELD_RULE_PREFIX + name, "conditions": conditions, "actions": actions, "isDisabled": False})
    return rules


def state_order_rules(defn):
    """The rules that hold the order of the states, worked out from "transitions" in the
    definition: for each state, the states a work item may move to from it. Every other move
    is refused, by one rule for each state that refuses any: "a work item state moved from"
    that state, and one action "restrict the transition to state" for each refused one.
    None when the definition says nothing about the order."""
    transitions = defn.get("transitions")
    if transitions is None:
        return None
    states = [state["name"] for state in defn["states"]]
    named = set(transitions) | {to for moves in transitions.values() for to in moves}
    unknown = sorted(named - set(states))
    if unknown:
        raise SystemExit(f'"transitions" names {", ".join(unknown)}, which is not a state of the definition')
    missing = [state for state in states if state not in transitions]
    if missing:
        raise SystemExit(f'"transitions" must say where each state may move to; it says nothing for {", ".join(missing)}')
    rules = []
    for state in states:
        if state in transitions[state]:
            raise SystemExit(f'"transitions" lets {state} move to itself, which is no move')
        refused = [to for to in states if to != state and to not in transitions[state]]
        if len(refused) > MAX_ACTIONS:
            raise SystemExit(f"{state} refuses {len(refused)} moves and one rule holds at most {MAX_ACTIONS}")
        if refused:
            rules.append({
                "name": RULE_PREFIX + state,
                "conditions": [{"conditionType": STATE_WAS, "field": STATE_FIELD, "value": state}],
                "actions": [{"actionType": REFUSE_VALUE, "targetField": STATE_FIELD, "value": to}
                            for to in refused],
                "isDisabled": False,
            })
    return rules


def rule_parts(rule):
    """A rule as what it does, so a rule read back can be held against a wanted one: the
    service may give the types with or without the dollar sign and in any order."""
    conditions = sorted((str(c.get("conditionType", "")).lstrip("$").lower(), c.get("field"), c.get("value") or "")
                        for c in rule.get("conditions") or [])
    actions = sorted((str(a.get("actionType", "")).lstrip("$").lower(), a.get("targetField"), a.get("value") or "")
                     for a in rule.get("actions") or [])
    return conditions, actions, bool(rule.get("isDisabled"))


def restricts_the_state(rule):
    return any(str(a.get("actionType", "")).lstrip("$").lower() == "disallowvalue" and a.get("targetField") == STATE_FIELD
               for a in rule.get("actions") or [])


def what_it_does(rule):
    """One rule in a few words, for the plan a person reads before typing yes."""
    if rule["name"].startswith(RULE_PREFIX):
        return "no move to " + ", ".join(action["value"] for action in rule["actions"])
    when = " and ".join(f'{c["field"]} {said_of(c)}' for c in rule["conditions"])
    then = ", ".join(f'{a["actionType"].lstrip("$")} {a["targetField"]}' for a in rule["actions"])
    return f"{when}: {then}"


def said_of(condition):
    """A condition in words a person reads: "has a value", "has no value", or the type the
    service has for it with its value."""
    kind, value = str(condition["conditionType"]).lstrip("$"), condition.get("value") or ""
    for words, wanted in (("has a value", FIELD_CONDITIONS["defined"]), ("has no value", FIELD_CONDITIONS["not defined"])):
        if (kind.lower(), value) == (wanted[0].lower(), wanted[1]):
            return words
    return f"{kind} {value}".strip()


def ensure_rules(ado, base, wref, new_type, defn, run, state_order_only=False):
    """Adds, corrects and removes the rules of the definition: the rules of the state order and
    the rules about fields. Only rules with this script's own names are changed or removed.
    Another rule that restricts the state is named and left. With state_order_only the rules
    about fields are not read for differences and cannot be changed."""
    order = state_order_rules(defn)
    # A definition that says nothing under "rules" leaves the rules about fields alone. One
    # that holds an empty list asks for none, so this script's own are removed.
    with_fields = not state_order_only and "rules" in defn
    if order is None and not with_fields:
        return
    wanted = (order or []) + (field_rules(defn) if with_fields else [])
    own = ([RULE_PREFIX] if order is not None else []) + ([FIELD_RULE_PREFIX] if with_fields else [])
    path = f"{base}/workItemTypes/{wref}/rules"
    live = [] if new_type else [rule for rule in ado.get(path)["value"] if rule.get("customizationType") == "custom"]
    by_name = {rule["name"].lower(): rule for rule in live}
    for rule in wanted:
        current = by_name.get(rule["name"].lower())
        if current is None:
            run.act(f'add rule "{rule["name"]}": {what_it_does(rule)}',
                    lambda rule=rule: ado.post(path, rule))
        elif rule_parts(current) != rule_parts(rule):
            run.act(f'correct rule "{rule["name"]}": {what_it_does(rule)}',
                    lambda rule=rule, current=current: ado.put(f'{path}/{current["id"]}', {"id": current["id"], **rule}))
    names = {rule["name"].lower() for rule in wanted}
    for rule in live:
        if rule["name"].lower() in names:
            continue
        if any(rule["name"].lower().startswith(prefix.lower()) for prefix in own):
            run.act(f'delete rule "{rule["name"]}": the definition no longer asks for it',
                    lambda rule=rule: ado.delete(f'{path}/{rule["id"]}'))
        elif restricts_the_state(rule) and not rule.get("isDisabled"):
            run.warn(f'rule "{rule["name"]}" also restricts the state and is not in the definition; left as it is')


def ensure_layout(ado, base, wref, new_type, spec, wanted, run):
    if new_type:
        run.say("  form: fields are placed once the type exists")
        return
    path = f"{base}/workItemTypes/{wref}/layout"
    try:
        place_controls(ado, path, ado.get(path), spec, wanted, run)
    except AdoError as error:
        run.warn(f"form not updated ({error}). Place the fields in the process editor, then run the export.")


def place_controls(ado, path, layout, spec, wanted, run):
    page = next((p for p in layout.get("pages", []) if p["label"].lower() == spec["page"].lower()), None)
    if page is None:
        page = run.act(f'add form page {spec["page"]}',
                       lambda: ado.post(f"{path}/pages", {"label": spec["page"]}),
                       planned={"_planned": True})
    if page.get("_planned"):
        run.say("  form: fields are placed once the page exists")
        return
    sections = page.get("sections") or []
    if not sections:
        run.warn(f'form page {spec["page"]} has no sections; run again after opening it in the process editor')
        return
    section = sections[0]
    for group_spec in spec["groups"]:
        controls = [{"id": w["ref"], "label": w["name"], "controlType": "FieldControl", "visible": True}
                    for w in wanted if w["name"] in group_spec["fields"]]
        group = next((g for g in section.get("groups", [])
                      if g["label"].lower() == group_spec["label"].lower()), None)
        if group is None:
            if controls:
                run.act(f'add form group {group_spec["label"]} with {len(controls)} field(s)',
                        lambda label=group_spec["label"], controls=controls: ado.post(
                            f'{path}/pages/{page["id"]}/sections/{section["id"]}/groups',
                            {"label": label, "controls": controls, "visible": True}))
            continue
        if group.get("visible") is not True:
            # A group made through the API is hidden unless visible is set, so the form shows no fields.
            run.act(f'show form group {group_spec["label"]}',
                    lambda group=group: ado.patch(
                        f'{path}/pages/{page["id"]}/sections/{section["id"]}/groups/{group["id"]}',
                        {"id": group["id"], "label": group["label"], "visible": True}))
        wanted_controls = {c["id"]: c for c in controls}
        for existing in group.get("controls", []):
            expected = wanted_controls.get(existing.get("id"))
            if expected and (existing.get("visible") is not True or existing.get("label") != expected["label"]):
                # A control made through the API is hidden unless visible is set. An edit also replaces the
                # whole control, so the label must be sent again or the field shows without its name.
                run.act(f'show {expected["label"]} on the form',
                        lambda existing=existing, expected=expected, group=group: ado.patch(
                            f'{path}/groups/{group["id"]}/controls/{existing["id"]}',
                            {"id": existing["id"], "label": expected["label"], "visible": True,
                             "readOnly": False}))
        placed = {c.get("id") for c in group.get("controls", [])}
        for control in controls:
            if control["id"] not in placed:
                run.act(f'place {control["label"]} on the form',
                        lambda control=control, group=group: ado.post(
                            f'{path}/groups/{group["id"]}/controls', control))


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--org", default="cloudagile-inc")
    parser.add_argument("--definition", type=Path, default=DEFINITION)
    parser.add_argument("--apply", action="store_true", help="make the changes (asks for a typed yes)")
    parser.add_argument("--yes", action="store_true", help="skip the typed yes, for a pipeline")
    parser.add_argument("--without-state-order", action="store_true",
                        help="take the rules of the state order away again: every move between states is open")
    parser.add_argument("--state-order-only", action="store_true",
                        help="add, correct or remove only the rules of the state order; nothing else of the type can change")
    parser.add_argument("--without-field-rules", action="store_true",
                        help="take the rules about fields away again: the definition is read as asking for none")
    parser.add_argument("--base-url", help=argparse.SUPPRESS)  # local tests only
    args = parser.parse_args(argv)

    defn = json.loads(args.definition.read_text(encoding="utf-8"))
    if defn.get("stateOrderOnly") and not args.state_order_only:
        # A type a person made by hand in the portal. Its definition holds the order of its
        # states and nothing of its fields or its form, so a full run could only do harm.
        raise SystemExit(f'{args.definition} holds only the order of the states of {defn["workItemType"]["name"]}: '
                         "the type itself was made by hand and this script changes nothing else of it. "
                         "Run with --state-order-only.")
    if args.without_field_rules:
        if args.state_order_only:
            raise SystemExit("--without-field-rules cannot go with --state-order-only, which leaves the rules about fields alone")
        if "rules" not in defn:
            raise SystemExit(f'{args.definition} has no "rules": this script made no rule about fields for it')
        # An empty list asks for none, so the rules this script made are removed (ensure_rules).
        defn["rules"] = []
    if args.without_state_order and "transitions" in defn:
        names = [state["name"] for state in defn["states"]]
        defn["transitions"] = {name: [other for other in names if other != name] for name in names}
    ado = Ado(org=args.org, base_url=args.base_url, authenticate=not args.base_url)
    print(f'Organization {args.org}, process {defn["process"]}')

    preview = Run(apply=False)
    ensure(ado, defn, preview, args.state_order_only)
    if not args.apply:
        print(f"\nPreview only: {preview.changes} change(s) planned, {len(preview.warnings)} warning(s). "
              "Add --apply to make them.")
        return 0
    if preview.changes == 0:
        print("\nNothing to do.")
        return 0
    if not args.yes:
        answer = input(f"\nType yes to make {preview.changes} change(s) in {args.org}: ")
        if answer.strip() != "yes":
            print("Cancelled.")
            return 1

    print("\nApplying")
    applied = Run(apply=True)
    try:
        ensure(ado, defn, applied, args.state_order_only)
    except AdoError as error:
        # The step that failed is the last line printed above. Every step before it is made.
        print(f"\nSTOPPED. The service refused the last step above, after {applied.changes - 1} change(s) were made:\n  {error}\n"
              "Nothing after that step was done. This script adds only what is missing, so it can be run again "
              "once the cause is mended.")
        return 1
    check = Run(apply=False, quiet=True)
    ensure(ado, defn, check, args.state_order_only)
    print(f"\nAPPLIED {applied.changes} change(s). Check pass: {check.changes} difference(s) left, "
          f"{len(applied.warnings)} warning(s).")
    return 0 if check.changes == 0 else 1


if __name__ == "__main__":
    raise SystemExit(main())

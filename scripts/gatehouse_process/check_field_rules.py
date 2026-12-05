#!/usr/bin/env python3
"""Hold the rules about fields of a work item type against what the service does. Nothing is
saved: each try asks Azure DevOps to validate a new work item only.

  python scripts/gatehouse_process/check_field_rules.py --definition process/finding.definition.json

A rule under "rules" in the definition says when (a field has a value, or has none) and then
what (another field is required). ensure_aisystem.py makes the rule on the type. This script
shows what the service then does with it. For each rule it asks three things about a new work
item of the type, each with validateOnly (Microsoft Learn, Work Items - Create, api-version
7.1: "Indicate if you only want to validate the changes without saving the work item"):

  1. the condition does not hold and the field is empty. It must be taken. A work item the
     hub makes is of this kind, so a refusal here would stop the live system.
  2. the condition holds and the field is empty. It must be refused. This is what the rule
     is for.
  3. the condition holds and the field has a value. It must be taken.

The three together also tell a rule apart from another cause: a value the service does not
take for another reason is refused in the third try as well.

At the end it counts the work items of the type again: there must be as many as before.

Ends with 0 when every try is as the rule says, with 1 when a second try is taken (the rule is
not there, or it does not do what this script expects), and with 2 when a first or a third try
is refused. In that last case the rule does harm: take the rules about fields away with
  python scripts/gatehouse_process/ensure_aisystem.py --definition <the definition> --without-field-rules --apply
Ends with 3 when a work item was saved, which a validation must never do. That is no fault of
a rule, so 2 alone means: take the rules away.

What the service answers to a work item that breaks a rule is not in the REST reference, so
this script reads only the status: 200 is taken, 400 is refused, and the words of the service
are printed for a person to read.

Needs az login on the tenant that owns the organization.
"""
from __future__ import annotations

import argparse
import json
from pathlib import Path

from ado import Ado, AdoError

PROJECT = "Gatehouse"
PATCH = "application/json-patch+json"
TITLE = "Check of a rule about fields. Validated only, never saved."
SOME_TEXT = "Check of a rule about fields. Validated only, never saved."


def count_of(ado, type_name):
    """How many work items of the type the project holds."""
    wiql = {"query": "SELECT [System.Id] FROM WorkItems "
                     f"WHERE [System.TeamProject] = @project AND [System.WorkItemType] = '{type_name}'"}
    return len(ado.post(f"/{PROJECT}/_apis/wit/wiql", wiql).get("workItems", []))


def a_value_for(field, defn):
    """A value the field takes: the first item of its pick list, or a short text."""
    if field.get("picklist"):
        lists = {picklist["name"]: picklist["items"] for picklist in defn.get("picklists", [])}
        if not lists.get(field["picklist"]):
            raise SystemExit(f'the field {field["name"]} names the pick list {field["picklist"]}, which the definition does not have')
        return lists[field["picklist"]][0]
    if field.get("type") in ("string", "plainText", "html"):
        return SOME_TEXT
    raise SystemExit(f'the field {field["name"]} is of type {field.get("type")}: this script gives a value to a text or to a pick list only')


def cases(rule, defn):
    """The three tries for one rule, or why the rule cannot be tried this way."""
    fields = {field["name"]: field for field in defn.get("fields", [])}
    when, then = rule.get("when") or [], rule.get("then") or []
    required = [action["require"] for action in then if list(action) == ["require"]]
    if not when or not then:
        return None, "it has no condition or no action"
    if len(required) != len(then):
        return None, 'it has an action that is not "require": a new work item cannot show a field that is read only'
    for name in [condition.get("field") for condition in when] + required:
        if name not in fields:
            raise SystemExit(f'rule "{rule.get("name")}" names the field {name}, which is not a field of the definition')
    if any(condition.get("is") not in ("defined", "not defined") for condition in when):
        return None, "it has a condition this script does not know"
    with_value = [condition["field"] for condition in when if condition["is"] == "defined"]
    without_value = [condition["field"] for condition in when if condition["is"] == "not defined"]
    if set(with_value) & set(without_value) or set(required) & set(with_value + without_value):
        return None, "a field stands on both sides of it"

    def given(names):
        return {fields[name]["referenceName"]: a_value_for(fields[name], defn) for name in names}

    # The condition holds when every field that must have a value has one and the others are
    # left empty. It does not hold for a work item with nothing set when a field must have a
    # value; when the rule only asks for empty fields, the first of them is given a value.
    holds = given(with_value)
    outside = {} if with_value else given(without_value[:1])
    said = " and ".join([f"{name} has a value" for name in with_value] + [f"{name} has no value" for name in without_value])
    needs = ", ".join(required)
    return [
        (f"{said}: no. {needs}: empty.", outside, True),
        (f"{said}: yes. {needs}: empty.", holds, False),
        (f"{said}: yes. {needs}: given.", {**holds, **given(required)}, True),
    ], ""


def try_new(ado, type_name, values):
    """Asks whether a new work item with these fields would be taken, without saving. True, or
    the reason of the service."""
    body = [{"op": "add", "path": "/fields/System.Title", "value": TITLE}]
    body += [{"op": "add", "path": f"/fields/{ref}", "value": value} for ref, value in values.items()]
    try:
        ado.call("POST", f"/{PROJECT}/_apis/wit/workitems/${type_name}", body, content_type=PATCH, validateOnly="true")
        return True, ""
    except AdoError as error:
        if error.status != 400:
            raise
        return False, " ".join(str(error).split())[:300]


def check(ado, defn, definition="<the definition>", say=print):
    """Tries each rule and prints the report. Returns the exit code."""
    type_name = defn["workItemType"]["name"]
    rules = defn.get("rules") or []
    if not rules:
        raise SystemExit('the definition has no rule under "rules": there is nothing to check')
    before = count_of(ado, type_name)
    say(f"{before} work item(s) of type {type_name}. Nothing is saved: each new work item is only validated.")

    tried = right = 0
    harm, not_held, not_tried = [], [], []
    for rule in rules:
        name = rule.get("name", "")
        tries, why_not = cases(rule, defn)
        if tries is None:
            not_tried.append(name)
            say(f'\nRule "{name}": not tried, because {why_not}.')
            continue
        say(f'\nRule "{name}":')
        for number, (what, values, wanted) in enumerate(tries, start=1):
            taken, reason = try_new(ado, type_name, values)
            tried += 1
            right += taken == wanted
            verdict = "as the rule says" if taken == wanted else "NOT as the rule says"
            say(f'  {number}. {what}  {"taken" if taken else "refused"}  {verdict}')
            if reason:
                say(f"     the service said: {reason}")
            if taken != wanted:
                (not_held if wanted is False else harm).append(f'"{name}", try {number}')

    after = count_of(ado, type_name)
    if after != before:
        say(f"\nSAVED: the project held {before} work item(s) of type {type_name} before and holds {after} now. "
            "A validation must not save. Look at the newest work items of the type before anything else.")
        return 3
    say(f"No work item was saved: the project holds {after} of type {type_name}, as before.")

    untried = f' {len(not_tried)} rule(s) not tried: {"; ".join(not_tried)}.' if not_tried else ""
    if harm:
        say(f'\nRESULT: HARM. {len(harm)} work item(s) that must be taken are refused: {"; ".join(harm)}. '
            "A work item the hub or a person must be able to save is stopped. Take the rules about fields away now:\n"
            f"  python scripts/gatehouse_process/ensure_aisystem.py --definition {definition} --without-field-rules --apply")
        return 2
    if not_held:
        say(f'\nRESULT: NOT HELD. {tried} tries, {right} as the rules say.{untried} Taken though the rule refuses it: {"; ".join(not_held)}. '
            "Either the rule is not applied, or it does not do what this script expects. "
            "Nothing is broken by that: the hub checks a reviewed result and its reason itself.")
        return 1
    if not tried:
        say(f"\nRESULT: NOTHING TRIED.{untried}")
        return 1
    say(f"\nRESULT: HELD. {tried} tries, {right} as the rules say.{untried}")
    return 0


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--org", default="cloudagile-inc")
    parser.add_argument("--definition", type=Path, required=True)
    parser.add_argument("--base-url", help=argparse.SUPPRESS)  # local tests only
    args = parser.parse_args(argv)

    defn = json.loads(args.definition.read_text(encoding="utf-8"))
    ado = Ado(org=args.org, base_url=args.base_url, authenticate=not args.base_url)
    print(f'Organization {args.org}, project {PROJECT}, process {defn["process"]}')
    return check(ado, defn, definition=args.definition.as_posix())


if __name__ == "__main__":
    raise SystemExit(main())

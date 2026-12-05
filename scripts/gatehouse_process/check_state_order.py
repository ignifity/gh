#!/usr/bin/env python3
"""Try every move between the states of a work item type and hold the answers against the
definition. Nothing is saved: each try asks Azure DevOps to validate the move only.

  python scripts/gatehouse_process/check_state_order.py                    after the rules are applied
  python scripts/gatehouse_process/check_state_order.py --before           before: every move is still open
  python scripts/gatehouse_process/check_state_order.py --not-a-reviewer   run by a person outside the group of reviewers

"transitions" in process/aisystem.definition.json says where each state may move to. The rules
that ensure_aisystem.py makes from it must refuse every other move, for a person and for the
hub alike, and must leave the moves the hub makes itself open ("hubMoves").

"reviewers" in the definition names the group whose members alone may move a card to a state a
reviewer decides, Approved or Rejected. A person makes that rule in the portal, one rule for
each of the states (process/README.md). The check is run by one person and so shows one side:
run by a member of the group, the two moves must be allowed, and run with --not-a-reviewer by
a person outside the group, they must be refused. Every other move is the same for both.

For each state the script takes one card that is in it and tries each other state with
validateOnly (Microsoft Learn, Work Items - Update: "validate the changes without saving the
work item"). A state no card is in cannot be tried, and the report says so. At the end it reads
every card again: each must have the revision it had.

Ends with 0 when every move tried is as the definition says, with 1 when a move the definition
refuses is still open, and with 2 when a move that must stay open is refused. In that last case
the rules do harm: take them away with
  python scripts/gatehouse_process/ensure_aisystem.py --state-order-only --without-state-order --apply
Ends with 3 when a card no longer has the revision it had, which a validation must never
cause. That is no fault of a rule, so 2 alone means: take the rules away.
Ends with 4 when no move could be tried, because no card of the type is in any state: a check
that tried nothing has shown nothing, before the rules or after.

The same check holds any type a definition describes. The Requirement type of Forebay:
  python scripts/gatehouse_process/check_state_order.py --definition process/requirement.definition.json

Needs az login on the tenant that owns the organization.
"""
from __future__ import annotations

import argparse
import json
from pathlib import Path

from ado import Ado, AdoError

DEFINITION = Path(__file__).resolve().parents[2] / "process" / "aisystem.definition.json"
PROJECT = "Gatehouse"
PATCH = "application/json-patch+json"
STATE = "System.State"


def cards_by_state(ado, type_name):
    """Every card of the type: id, title, state and revision, lowest id first."""
    wiql = {"query": "SELECT [System.Id] FROM WorkItems "
                     f"WHERE [System.TeamProject] = @project AND [System.WorkItemType] = '{type_name}' "
                     "ORDER BY [System.Id]"}
    found = ado.post(f"/{PROJECT}/_apis/wit/wiql", wiql).get("workItems", [])
    if not found:
        return []
    ids = ",".join(str(item["id"]) for item in found)
    items = ado.get("/_apis/wit/workitems", ids=ids, fields=f"System.Title,{STATE}")["value"]
    without = [str(item["id"]) for item in items if not isinstance(item.get("rev"), int)]
    if without:
        # The revision is how the check proves at the end that nothing was saved.
        raise SystemExit(f'the service gave no revision for work item(s) {", ".join(without)}; nothing was tried')
    return sorted(({"id": item["id"], "rev": item.get("rev"), "title": item["fields"].get("System.Title", ""),
                    "state": item["fields"].get(STATE)} for item in items), key=lambda card: card["id"])


def try_move(ado, work_item, to):
    """Asks whether the card may move to a state, without saving. True, or the service's reason."""
    try:
        ado.call("PATCH", f"/{PROJECT}/_apis/wit/workitems/{work_item}",
                 [{"op": "add", "path": f"/fields/{STATE}", "value": to}],
                 content_type=PATCH, validateOnly="true")
        return True, ""
    except AdoError as error:
        if error.status != 400:
            raise
        return False, " ".join(str(error).split())[:240]


def reviewers_of(defn, states, hub_moves):
    """The group of reviewers and the states its members alone decide, or None and no state
    when the definition names no reviewers."""
    reviewers = defn.get("reviewers")
    if reviewers is None:
        return None, []
    group, decide = reviewers.get("group"), reviewers.get("decide")
    if not isinstance(group, str) or not group.strip():
        raise SystemExit('"reviewers" needs the name of a group under "group"')
    if not isinstance(decide, list) or not decide:
        raise SystemExit('"reviewers" needs the states a reviewer decides under "decide"')
    unknown = [state for state in decide if state not in states]
    if unknown:
        raise SystemExit(f'"reviewers" lets a reviewer decide {", ".join(unknown)}, which is not a state of the definition')
    for start, to in hub_moves:
        if to in decide:
            raise SystemExit(f'the definition lets the hub make the move {start} to {to}, and only a reviewer may decide {to}: '
                             "the hub is in no group of reviewers")
    return group, decide


def check(ado, defn, before=False, outside=False, say=print, definition=None):
    """Tries the moves and prints the report. Returns the exit code. outside: the person who
    runs the check is not in the group of reviewers. definition: the file the definition was
    read from, when it is not the one the scripts read by themselves. The command that takes
    the rules away must name it, or it would take away the rules of another type."""
    states = [state["name"] for state in defn["states"]]
    transitions = defn["transitions"]
    hub_moves = [tuple(move) for move in defn.get("hubMoves", [])]
    for start, to in hub_moves:
        if to not in transitions.get(start, []):
            raise SystemExit(f'the definition refuses {start} to {to}, which is a move the hub makes ("hubMoves")')
    group, decide = reviewers_of(defn, states, hub_moves)
    if outside and group is None:
        raise SystemExit('the definition has no "reviewers", so nobody is outside a group of reviewers: run the check without --not-a-reviewer')
    outside = outside and not before

    cards = cards_by_state(ado, defn["workItemType"]["name"])
    say(f'{len(cards)} card(s) of type {defn["workItemType"]["name"]}. Nothing is saved: each move is only validated.')
    if group is not None and not before:
        # The check does not look who is in the group, or whether the group exists: it takes
        # the word of the one who runs it. On 27 November 2026 a session read the old line,
        # "This run is by a member of the group", as a fact of the board, and it was not one.
        say(f'Reviewers: only a member of the group "{group}" may move a card to {" or ".join(decide)}. '
            f'This run is taken as one by {"a person outside the group (--not-a-reviewer)" if outside else "a member of the group"}: '
            "the check does not look who is in the group.")
    first_in = {}
    for card in cards:
        first_in.setdefault(card["state"], card)

    tried = right = 0
    open_but_refused_by_definition, refused_but_open_in_definition, not_tried = [], [], []
    refused_for_the_group = []
    width = max(len(name) for name in states)
    for start in states:
        card = first_in.get(start)
        others = [name for name in states if name != start]
        if card is None:
            not_tried.append(start)
            say(f"\nFrom {start}: no card is in this state, so its {len(others)} moves were not tried.")
            continue
        say(f'\nFrom {start} (work item {card["id"]}, "{card["title"]}"):')
        for to in others:
            allowed, reason = try_move(ado, card["id"], to)
            # A move the order of the states allows is still refused to a person outside the
            # group of reviewers when it ends in a state a reviewer decides.
            for_the_group = outside and to in decide and to in transitions[start]
            wanted = True if before else to in transitions[start] and not for_the_group
            tried += 1
            verdict = "as the definition says" if allowed == wanted else "NOT as the definition says"
            if for_the_group and allowed == wanted:
                verdict += " for a person outside the group"
                refused_for_the_group.append(f"{start} to {to}")
            if before:
                verdict = "open, as before any rule" if allowed else "ALREADY REFUSED"
            right += allowed == wanted
            say(f'  to {to.ljust(width)}  {"allowed" if allowed else "refused"}  {verdict}')
            if not allowed and reason and (before or wanted or for_the_group):
                say(f"     the service said: {reason}")
            if before:
                # Before any rule the two lists say what the rules of the order will change.
                if allowed and to not in transitions[start]:
                    open_but_refused_by_definition.append(f"{start} to {to}")
                if not allowed and to in transitions[start]:
                    refused_but_open_in_definition.append(f"{start} to {to}")
            elif allowed and not wanted:
                open_but_refused_by_definition.append(f"{start} to {to}")
            elif not allowed and wanted:
                refused_but_open_in_definition.append(f"{start} to {to}")

    # The moves the hub makes itself: a rule that refused one would stop the live system.
    if hub_moves:
        parts = []
        for start, to in hub_moves:
            if start in not_tried:
                parts.append(f"{start} to {to} not tried")
            else:
                parts.append(f'{start} to {to} {"refused" if f"{start} to {to}" in refused_but_open_in_definition else "allowed"}')
        say("\nThe hub's own moves: " + ", ".join(parts) + ".")

    # Nothing was saved: every card is where it was, at the revision it had.
    after = {card["id"]: card for card in cards_by_state(ado, defn["workItemType"]["name"])}
    changed = [card["id"] for card in cards if after.get(card["id"], {}).get("rev") != card["rev"]]
    if changed:
        say(f'\nCHANGED: work item(s) {", ".join(str(i) for i in changed)} no longer have the revision they had. '
            "A validation must not save, and every save is a new revision. Look at their history before anything else.")
        return 3
    say("No card was changed: each has the revision it had.")

    if tried == 0:
        say(f'\nRESULT: NOTHING TRIED. No card of type {defn["workItemType"]["name"]} is in any of the states, so no move '
            "could be tried and nothing is shown. Make a card of the type, and run the check again.")
        return 4

    untried = f' {len(not_tried) * (len(states) - 1)} not tried (no card in {", ".join(not_tried)}).' if not_tried else ""
    if before:
        if right != tried:
            say(f"\nRESULT before the rules: {tried} moves tried, {tried - right} already refused.{untried} "
                "Read the reasons above before any rule is applied: a refusal that is there now is not the work of a rule, "
                "and the check after the rules could not tell the two apart.")
            return 1
        say(f"\nRESULT before the rules: {tried} moves tried, every one is open.{untried} "
            f"{len(open_but_refused_by_definition)} of them are moves the definition refuses. This is the starting point.")
        return 0
    if refused_but_open_in_definition:
        harm = (f"\nRESULT: HARM. {len(refused_but_open_in_definition)} move(s) that must stay open are refused: "
                f'{"; ".join(refused_but_open_in_definition)}.')
        if decide and all(move.split(" to ", 1)[1] in decide for move in refused_but_open_in_definition):
            # Not the work of the rules of the order: each of these ends in a state a reviewer decides.
            say(harm + f' Only a reviewer may make these moves. If you are not in the group "{group}", this is the rule doing its work: '
                "run the check again with --not-a-reviewer. If you are in the group, the rule refuses a reviewer: "
                "switch the rules of the reviewers off in the portal (process/README.md) and look at how they name the group.")
        else:
            which = f" --definition {Path(definition).as_posix()}" if definition is not None else ""
            say(harm + " Take the rules away now:\n"
                f"  python scripts/gatehouse_process/ensure_aisystem.py{which} --state-order-only --without-state-order --apply")
        return 2
    if open_but_refused_by_definition:
        say(f"\nRESULT: NOT HELD. {tried} moves tried, {right} as the definition says.{untried} "
            f'Still open though the definition refuses them: {"; ".join(open_but_refused_by_definition)}. '
            "Either the rules are not applied, or they do not do what this script expects. "
            "Nothing is broken by that: every move the hub makes is open.")
        return 1
    held = f"\nRESULT: HELD. {tried} moves tried, {right} as the definition says.{untried}"
    if outside and refused_for_the_group:
        held += f' A person outside the group of reviewers cannot decide: {"; ".join(refused_for_the_group)} are refused.'
    elif outside:
        starts = sorted({start for start in states if any(to in decide for to in transitions[start])})
        held += f' The rule of the reviewers was not tried: no card is in {", ".join(starts)}.'
    say(held)
    return 0


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--org", default="cloudagile-inc")
    parser.add_argument("--definition", type=Path, default=DEFINITION)
    parser.add_argument("--before", action="store_true", help="the run before the rules are applied: every move must be open")
    parser.add_argument("--not-a-reviewer", action="store_true",
                        help="the person who runs the check is not in the group of reviewers: a move to a state a reviewer decides must be refused")
    parser.add_argument("--base-url", help=argparse.SUPPRESS)  # local tests only
    args = parser.parse_args(argv)

    defn = json.loads(args.definition.read_text(encoding="utf-8"))
    if "transitions" not in defn:
        raise SystemExit(f'{args.definition} has no "transitions": there is no order of states to check')
    ado = Ado(org=args.org, base_url=args.base_url, authenticate=not args.base_url)
    print(f'Organization {args.org}, project {PROJECT}, process {defn["process"]}')
    named = args.definition if args.definition.resolve() != DEFINITION.resolve() else None
    return check(ado, defn, before=args.before, outside=args.not_a_reviewer, definition=named)


if __name__ == "__main__":
    raise SystemExit(main())

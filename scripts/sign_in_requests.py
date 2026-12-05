#!/usr/bin/env python3
"""Writes what the pull request holds that follows a deploy of the operator in step 19 of
infra/deploy.md: the rule and the requests. Standard library only.

    python3 scripts/sign_in_requests.py nobody   --day "16 November 2026"
    python3 scripts/sign_in_requests.py pipeline --day "16 November 2026" --signs 0bfc761d32b9
    python3 scripts/sign_in_requests.py off      --day "16 November 2026" --because "Azure DevOps was refused at the door of the service hook"

The operator turns the sign in at the doors on in Cloud Shell, in parts (infra/deploy.md, step
19; docs/data-control-design.md, decision 19). After each deploy the session merges one pull
request: the rules say what the door now asks of a caller, the data check reads the live
settings back against that sentence, and a read shows that the door does what the sentence
says. The sentence of the rules must be, to the sign, the one the check forms from the live
settings. Written by hand with one sign wrong, the check is red, and the operator waits in his
sitting for a second pull request. So this script writes it, and tests hold what it writes
against the template, the check and the block of the operator.

The three states. Each is the state a deploy of the block leaves:

  nobody     the sign in is on and no caller is on the list (part B)
  pipeline   the sign in is on and the pipeline is the one caller (part C). --signs gives the
             twelve signs the operator pasted. They stand for the object id of the pipeline
             and are never an id
  off        the operator took the way back

With --by-the-code the state is the one of the step back, in which the platform lets a call
without a token through and the code of the door refuses it. --because says why the step back
or the way back was taken. It goes into the reason of the rule, so both need it.

What it writes, and what a merge of each file starts:

  rules/data-rules.json   the sentence and its reason, with the day    starts the data check
  ops/data-check.json     the request of that check, with its reason
  ops/read.json           nobody: a read that expects that the door refuses the pipeline
                          pipeline and off: a read of the latest assessment of the card
  ops/reassessment.json   pipeline: a preview of the register that expects the twelve signs
                          of the pipeline as who signed in at the door, against the snapshot
                          the repository seeds as the pin (infra/05-appconfig.bicep)

It writes no entry of docs/decisions.md. It prints what each run should say, so that the entry
says what is expected before the merge. It changes nothing but those four files, and of the
rules nothing but the sentence and the reason of the one app. When an argument is refused,
nothing is written.
"""
from __future__ import annotations

import argparse
import json
import re
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / "ops"))

import door_sign_in  # noqa: E402
import run_read  # noqa: E402
import run_reassessment  # noqa: E402

APP = "gatehousefn"
PIPELINE = "gatehouse-deploy"
STATES = ("nobody", "pipeline", "off")
# The sentences, as the data check forms them from the settings of the built-in authentication
# (ops/run_data_check.py, asked_of_a_caller). A test gives the check what the template writes
# for each deploy of the block and holds these against what it then says.
OFF = "no sign in: the built-in authentication of the app is off"
START = "a sign in with Microsoft Entra ID, in this tenant, for one application: a call without a token "
BY_THE_PLATFORM = "is refused by the platform with 401, except to /api/servicehook."
BY_THE_CODE = "is let through to the code of the door."
DAY = re.compile(r"^(?:[1-9]|[12]\d|3[01]) (?:January|February|March|April|May|June|July|August|September|October|November|December) 20\d\d$")
SIGNS = re.compile(r"^[0-9a-f]{12}$")
AN_ID = re.compile(r"[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}")
THE_CODE_REFUSES = "in the setting in which the platform lets a call without a token through and the code of the door refuses it"
WHERE_EXPECTED = "What the session expects is in docs/decisions.md, in the entry of this pull request, written before the run."
DESIGN = "docs/data-control-design.md, decision 19"


class Refused(Exception):
    """Why an argument is not taken, in one sentence."""


def sentence(state: str, by_the_code: bool = False, signs: str | None = None) -> str:
    """What the door asks of a caller in a state, in the words of the data check."""
    if state == "off":
        return OFF
    who = "Nobody may call." if state == "nobody" else f"Callers: {PIPELINE} ({signs})."
    return START + (BY_THE_CODE if by_the_code else BY_THE_PLATFORM) + " " + who


def why(state: str, day: str, by_the_code: bool, because: str | None) -> str:
    """The reason of the rule: who turned the sign in on, when, by which step, and what the sentence says next."""
    if state == "off":
        return ("A door of the Intake opens with a key, and the door of the service hook with the secret value of one header. A sign in with "
                f"Microsoft Entra ID beside the key is built and is not turned on: the operator turned it on and took the way back on {day}, "
                f"because {because} (infra/deploy.md, step 19; infra/09-intake.bicep; {DESIGN}). The day an operator turns it on again, this "
                "sentence says for which tenant and application, what happens to a call without a token, which path is outside and who may "
                "call, or the check is red.")
    if state == "nobody":
        if by_the_code:
            return (f"The operator turned the sign in on on {day} with no caller on the list, {THE_CODE_REFUSES}, because {because} "
                    f"(infra/deploy.md, step 19, part B and the step back; {DESIGN}). It shows whether the platform holds a token against "
                    "the list in this setting too. The pipeline is put on the list next, and this sentence then names it, or the check is red.")
        return (f"The operator turned the sign in on on {day} with no caller on the list, to show that the list is held and that a deploy that "
                f"names no caller lets nobody in (infra/deploy.md, step 19, part B; {DESIGN}). The pipeline is put on the list in part C of "
                "the same sitting, and this sentence then names it, or the check is red.")
    the_caller = ("The one caller is the identity of the pipeline, which stands for another system at the doors. A caller that is added, or a "
                  "change of who refuses a call without a token, is named here with its reason, or the check is red.")
    if by_the_code:
        return (f"The operator turned the sign in on on {day}, {THE_CODE_REFUSES} with 401, because {because} (infra/deploy.md, step 19, the "
                f"step back; {DESIGN}). A call to a door needs the key of that door and a token of an identity on the list, and the platform "
                f"holds every token against the list. {the_caller}")
    return (f"The operator turned the sign in on on {day} (infra/deploy.md, step 19; {DESIGN}). A call to a door needs the key of that door "
            "and a token of an identity on the list. The door of the service hook is outside: Azure DevOps sends no token, and that door "
            f"holds every call to the secret value of one header. {the_caller}")


def what_was_done(state: str, by_the_code: bool) -> tuple[str, str]:
    """What the operator did, and the part of step 19 it is, for the reason of a request."""
    setting = f", {THE_CODE_REFUSES}" if by_the_code else ""
    if state == "off":
        return "the operator turned the sign in at the doors off again", "the way back"
    if state == "nobody":
        return f"the operator turned the sign in at the doors on with nobody on the list{setting}", "the step back" if by_the_code else "part B"
    return f"the operator put the pipeline on the list of callers of the doors{setting}", "the step back" if by_the_code else "part C"


def check_reason(state: str, day: str, by_the_code: bool, said: str) -> str:
    done, part = what_was_done(state, by_the_code)
    full = said if said.endswith(".") else said + "."
    return (f"The check of the live resources after {done} on {day} (infra/deploy.md, step 19, {part}; {DESIGN}). The pull request of this "
            f"request puts into rules/data-rules.json what the door of the Intake now asks of a caller: {full} Expected: green, with as many "
            "lines as the rules say as the last green check had, none that differs and none that was not read. If lines of the door are not "
            "read, Azure Resource Manager is itself held to the sign in, and the step names the step back. The check asks for no key and "
            f"calls no door. {WHERE_EXPECTED}")


def read_request(state: str, day: str, by_the_code: bool, card: int) -> dict:
    done, part = what_was_done(state, by_the_code)
    where = f"(infra/deploy.md, step 19, {part}; {DESIGN})"
    if state == "nobody":
        return {"systems": [{"workItemId": card}], "expectNotOnTheList": True, "reason": (
            f"A read that the door must refuse {where}. On {day} {done}. The pipeline is then a caller that is not on the list, with a real "
            "token of the tenant. The read asks the door three ways: without a key, with the key and without a token, and with the key and "
            "the token of the pipeline. Expected: 401, 401 and 403. Only 401 without a token and 403 with one show that the door took the "
            "token and refused its caller. Nothing is read. The job is red when the door answers one of the three calls another way, or "
            f"asks for no sign in. {WHERE_EXPECTED}")}
    if state == "pipeline":
        return {"systems": [{"workItemId": card}], "reason": (
            f"The first read through a door that asks for a sign in, with the pipeline on its list {where}. On {day} {done}. Expected: one "
            "line says that the door asks for a sign in and that a call carries a token beside its key, a call without a key is refused, a "
            f"call with the key and without a token is refused, and the latest assessment of card {card} is read and is what the published "
            "interface says. The job is red when the door answers a call it must refuse, or refuses the pipeline. Nothing is written. "
            f"{WHERE_EXPECTED}")}
    return {"systems": [{"workItemId": card}], "reason": (
        f"A read after the sign in at the doors was turned off again {where}. On {day} {done}. Expected: one line says that the door asks for "
        f"no sign in, a call without a key is refused, and the latest assessment of card {card} is read and is what the published interface "
        f"says. Nothing is written. {WHERE_EXPECTED}")}


def preview_request(snapshot: str, signs: str, by_the_code: bool) -> dict:
    part = "the step back" if by_the_code else "part C"
    return {"snapshotId": snapshot, "mode": "preview", "timeoutMinutes": 15, "expectSignedIn": signs, "reason": (
        f"A preview of the register through a door that asks for a sign in (infra/deploy.md, step 19, {part}; {DESIGN}, step 4). The door "
        "reads who signed in from the platform and writes twelve signs for that identity into the event it publishes. The hub carries them "
        "to the record. This request expects the signs of the pipeline, the same that rules/data-rules.json names as the one caller of the "
        "door. The job is red when the record names another identity or none. A preview writes nothing on a card. "
        f"{WHERE_EXPECTED}")}


def lines_of_the_read(state: str, card: int) -> list[str]:
    """The lines a read of the state should print before any record, made by the script of the
    read itself with a door that answers as expected. So they are its words to the sign."""
    said: list[str] = []
    asks = state != "off"
    request = run_read.check_request({"reason": "the lines of a read", "systems": [{"workItemId": card}],
                                      **({"expectNotOnTheList": True} if state == "nobody" else {})})
    run_read.run(request, "the-door", "no-key", call=lambda *_, **__: (403 if state == "nobody" else 404, ""), say=said.append,
                 sleep=lambda seconds: None, knock=lambda url: 401, asks_for_a_sign_in=lambda: asks,
                 knock_with_the_key=lambda url, key: 401, interface={})
    kept = [line for line in said if line.startswith("DOOR: ") or (state == "nobody" and line.startswith("READ: "))]
    return [door_sign_in.ON if asks else door_sign_in.OFF, *kept]


def as_written(value) -> str:
    return json.dumps(value, indent=2, ensure_ascii=False) + "\n"


def prepare(root: Path, state: str, day: str, signs: str | None, by_the_code: bool, because: str | None, card: int):
    """Holds the arguments and works out what is to be written. Returns the files with their
    new text, the sentence, and the lines for the log entry. Writes nothing."""
    if state not in STATES:
        raise Refused(f"the state is one of: {', '.join(STATES)}.")
    if not isinstance(day, str) or not DAY.match(day):
        raise Refused("--day is the day the operator ran his block, written as 16 November 2026.")
    if state == "pipeline":
        if not isinstance(signs, str) or not SIGNS.match(signs):
            raise Refused("with the pipeline on the list, --signs gives the twelve signs the operator pasted: twelve of the signs 0 to 9 "
                          "and a to f. They stand for the object id of the pipeline. An id is never given here.")
    elif signs is not None:
        raise Refused("--signs belongs to the state pipeline: in the other states no caller is named.")
    if state == "off" and by_the_code:
        raise Refused("--by-the-code says who refuses a call without a token while the sign in is on. It does not go with the state off.")
    if state == "off" or by_the_code:
        because = " ".join(str(because or "").split()).rstrip(".")
        if len(because.split()) < 3:
            raise Refused("--because says in a few words why the step back or the way back was taken. It goes into the reason of the rule.")
        if AN_ID.search(because) or "@" in because or len(because) > 300:
            raise Refused("--because is one short sentence without an id and without an address.")
    elif because is not None:
        raise Refused("--because belongs to the step back and to the way back.")
    if isinstance(card, bool) or not isinstance(card, int) or card <= 0:
        raise Refused("--card is the work item id of the card the read asks for, a whole number above 0.")

    rules_path = root / "rules" / "data-rules.json"
    text = rules_path.read_text(encoding="utf-8")
    rules = json.loads(text)
    if as_written(rules) != text:
        raise Refused("rules/data-rules.json is not written the way this script writes it, so a change would rewrite the whole file. "
                      "Change the sentence and the reason by hand.")
    entries = [entry for entry in rules.get("access", {}).get("signIn", []) if entry.get("app") == APP]
    if len(entries) != 1:
        raise Refused(f"rules/data-rules.json names {APP} {len(entries)} time(s) under access, signIn. It must name it once.")
    said = sentence(state, by_the_code, signs)
    entries[0]["asks"], entries[0]["why"] = said, why(state, day, by_the_code, because)
    files = {
        "rules/data-rules.json": as_written(rules),
        "ops/data-check.json": as_written({"reason": check_reason(state, day, by_the_code, said)}),
        "ops/read.json": as_written(read_request(state, day, by_the_code, card)),
    }
    expected = [f"  data-check: green. The line of {APP} on what it asks of a caller says: {said}",
                "  read: these lines, in this order, before anything else it prints:",
                *("      " + line for line in lines_of_the_read(state, card))]
    if state == "nobody":
        expected.append("    and the job is green. Nothing is read.")
    else:
        expected.append(f"    then the latest assessment of card {card}, and as the last line: READ: 1 system(s), 0 not as expected.")
    if state == "pipeline":
        # The snapshot the repository seeds as the pin: the one the daily check of the register runs against.
        try:
            snapshot = run_reassessment.seeded_snapshot(root / "infra" / "05-appconfig.bicep")
        except (OSError, SystemExit) as problem:
            raise Refused(f"the snapshot the repository seeds as the pin could not be read: {problem}") from None
        files["ops/reassessment.json"] = as_written(preview_request(snapshot, signs, by_the_code))
        expected += [f"  reassessment: a preview against {snapshot}, the snapshot the repository seeds as the pin.",
                     "    The record ends as Checked, and these two lines stand under it:",
                     f"        asked by: reassessment workflow, run <the number of the run> (signed in as principal {signs})",
                     f"        signed in: as the request expects, principal {signs}"]
    return files, said, expected


def main(argv=None, say=print, root: Path | None = None) -> int:
    parser = argparse.ArgumentParser(description="Writes the rule and the requests of the pull request that follows a deploy of step 19.")
    parser.add_argument("state", choices=STATES)
    parser.add_argument("--day", required=True)
    parser.add_argument("--signs")
    parser.add_argument("--by-the-code", action="store_true")
    parser.add_argument("--because")
    parser.add_argument("--card", type=int, default=13)
    given = parser.parse_args(argv)
    root = ROOT if root is None else root
    try:
        files, said, expected = prepare(root, given.state, given.day, given.signs, given.by_the_code, given.because, given.card)
    except Refused as refused:
        say(f"NOT WRITTEN: {refused}")
        return 1
    for name, text in files.items():
        (root / name).write_text(text, encoding="utf-8")
    starts = ["data-check", "read"] + (["reassessment"] if "ops/reassessment.json" in files else [])
    say(f"STATE: {said}")
    say("WROTE: " + ", ".join(files))
    say("THE MERGE STARTS: " + ", ".join(starts))
    say("EXPECTED, for the entry of docs/decisions.md, which is written before the merge:")
    for line in expected:
        say(line)
    say("NOT WRITTEN: the entry of docs/decisions.md. It also says what the operator pasted, without an id.")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())

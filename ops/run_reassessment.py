"""Asks the hub to hold the register against a snapshot of the standards, for the reassessment
workflow (.github/workflows/reassessment.yml).

The request is the file ops/reassessment.json, changed by pull request:

    {
      "snapshotId": "snap-9f210ede3e89db07",
      "mode": "preview",
      "timeoutMinutes": 15,
      "reason": "..."
    }

A preview writes nothing on a card. The hub asks the board for every AISystem work item, holds
each approved one against the approval it has on record, and names the systems whose
assessment would read something else in that snapshot, with each change (docs/spoke-design.md,
decision 22). This script prints the record, with the revision of each card as the check read
it: two previews that show the same revisions show that nothing was written in between.

    {
      "snapshotId": "snap-9f210ede3e89db07",
      "mode": "flag",
      "expectFlagged": [4, 5],
      "timeoutMinutes": 15,
      "reason": "..."
    }

A flag sends each of those systems back to New, with a comment that names the changes. It is
locked to a preview, the way a publish of the standards is locked to its dry run: the script
runs a preview first, and asks for the flag only when the systems the preview would send back
are exactly the work items in "expectFlagged". Otherwise it stops and nothing is written on a
card. The hub refuses a flag against a snapshot it does not assess against.

A request can say who is expected to sign in at the door for its check, with
"expectSignedIn" and the twelve signs that stand for that identity, as rules/data-rules.json
names a caller of the door. At a door that asks for a sign in with Microsoft Entra ID, the
door writes those signs into the event it publishes and the hub carries them to the record
(docs/data-control-design.md, decision 19). The job is red when the record names another
identity or none, and a flag is then not asked for.

The job is red when a check does not end as Checked, when the preview and "expectFlagged"
differ, when a system that should have gone back to New did not, or when a system could not be
compared: a person must look at that one.

The pipeline also runs the check once a day by itself, with --daily and the Bicep file that
seeds the pin in place of the request file (essential outcome 1, the word continuous). Then it
is a preview against the snapshot that file names, and its reason says that the schedule
started it. A daily check writes nothing on a card. It is red when a system must be assessed
again, so that a person sees it, and it says how to ask for the flag. It is also red when the
hub assesses against another snapshot than the repository seeds.

The Intake starts a check by itself too, once a day at 09:30 UTC, by a timer of its host
(src/Gatehouse.Intake/DailyWatch.cs; docs/spoke-design.md, decision 47). The schedule of the
pipeline can start hours late, and that timer does not. The id of its record can be worked out
by anybody: the snapshot the hub is pinned to, the mode preview, and the label timer/ and the
day. Every run of this script reads that record after its own preview and prints it: when it
was made, what the timer saw of the official pages, and what the hub found in the register.
The daily check is red when the record is not there, when it is not the timer's, when the
pages differ or could not be held against what is published, when they give another snapshot
than the hub is pinned to, or when the record names a system to assess again. A check asked
for by pull request prints the record and is not red for it.

Each record this script reads is also held against the published interface
(interfaces/openapi.json, the schema RunRecord), the way a read of a card is (ops/run_read.py).
So every check also says whether its record is the document another system would build on
(essential outcome 2C). A record of this run that differs makes the job red, and a flag is
not asked for when the record of its preview differs: nothing is written on a card on a
record that may have been read wrong. The record of the timer that differs makes the daily
check red.

The two Function keys come from the workflow step as environment variables and are never
printed. The record holds titles, states and the names of clauses, never registration text.
"""
import hashlib
import json
import os
import re
import sys
import time
from datetime import datetime, timedelta, timezone
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))

import interface_check  # noqa: E402
from run_evaluation import batch_name, call, patient  # noqa: E402
from run_read import asked_by, signed_in  # noqa: E402

SNAPSHOT = re.compile(r"^snap-[0-9a-f]{16}$")
# The twelve signs that stand for the object id of an identity (ops/run_data_check.py, fingerprint).
SIGNS = re.compile(r"^[0-9a-f]{12}$")
MODES = ("preview", "flag")
ENDED = ("Checked", "Failed")
SENT_BACK = ("affected", "registration changed", "files changed", "measures changed", "attestation ended", "no approval on record")
CANNOT = "cannot compare"
REGISTER = 0
MAX_DIFFERENCES = 10
# The check the Intake starts by itself once a day, by a timer of its host (src/Gatehouse.Intake/
# DailyWatch.cs): who asks, when, and how the label of a day begins. A test holds these against
# that file. The record of a day is read from half an hour after the time of the timer: the
# timer first holds the official pages against what is published, and then asks for the check.
TIMER = "the timer of the Intake"
TIMER_AT = (9, 30)
TIMER_LABEL = "timer/"
TIMER_READ_AFTER_MINUTES = 30
DAILY = ("The daily check of the register, started by the schedule of the pipeline. Nobody asked for it by pull request: "
         "it holds every approved system against the standards the hub assesses against today.")
# The line of infra/05-appconfig.bicep that seeds the pin: the snapshot every assessment judges against.
SEEDED = re.compile(r"key: 'Gatehouse:Assessment:SnapshotId', value: '([^']*)'")


def load_request(path):
    return check_request(json.loads(Path(path).read_text(encoding="utf-8")))


def seeded_snapshot(path):
    """The snapshot the repository seeds as the pin, read from the Bicep file that holds it. The
    pipeline may not read App Configuration, and the seed moves with every pin. A file that
    does not name exactly one published snapshot stops the check."""
    found = SEEDED.findall(Path(path).read_text(encoding="utf-8"))
    named = [value for value in found if SNAPSHOT.match(value)]
    if len(named) != 1 or len(found) != 1:
        raise SystemExit(
            f"{path} names the pinned snapshot {len(named)} times" if len(named) > 1
            else f"{path} names no pinned snapshot: a line with the key Gatehouse:Assessment:SnapshotId and a published snapshot id")
    return named[0]


def request_of(argument, seed="infra/05-appconfig.bicep"):
    """The request of a run: the file a pull request changed, or the daily check of the schedule,
    which is a preview against the snapshot the repository seeds as the pin."""
    if argument == "--daily":
        return {"snapshotId": seeded_snapshot(seed), "mode": "preview", "expectFlagged": [], "timeoutMinutes": 15,
                "reason": DAILY, "daily": True}
    return load_request(argument)


def check_request(request):
    def stop(message):
        raise SystemExit(f"ops/reassessment.json: {message}")

    if not isinstance(request, dict):
        stop("the file must hold one JSON object")
    known = {"snapshotId", "mode", "expectFlagged", "timeoutMinutes", "reason", "expectSignedIn"}
    extra = sorted(set(request) - known)
    if extra:
        stop(f"unknown field(s): {', '.join(extra)}")
    snapshot = request.get("snapshotId")
    if not isinstance(snapshot, str) or not SNAPSHOT.match(snapshot):
        stop("snapshotId must be a published snapshot id: snap- and 16 hexadecimal characters")
    mode = request.get("mode")
    if mode not in MODES:
        stop("mode must be preview or flag")
    reason = request.get("reason")
    if not isinstance(reason, str) or not reason.strip():
        stop("reason cannot be empty: say why this check is asked for")
    timeout = request.get("timeoutMinutes", 15)
    if isinstance(timeout, bool) or not isinstance(timeout, int) or not 1 <= timeout <= 60:
        stop("timeoutMinutes must be a whole number from 1 to 60")
    expect = request.get("expectFlagged")
    if mode == "flag":
        if (not isinstance(expect, list)
                or any(isinstance(item, bool) or not isinstance(item, int) or item <= 0 for item in expect)
                or len(set(expect)) != len(expect)):
            stop("a flag needs expectFlagged: the work item ids a preview said it would send back to New, each once. "
                 "Run a preview first and copy them. An empty list means no system is expected to go back")
    elif expect is not None:
        stop("expectFlagged belongs to a flag. A preview sends nothing back")
    checked = {"snapshotId": snapshot, "mode": mode, "expectFlagged": sorted(expect or []),
               "timeoutMinutes": timeout, "reason": reason.strip()}
    if "expectSignedIn" in request:
        signs = request["expectSignedIn"]
        if not isinstance(signs, str) or not SIGNS.match(signs):
            stop("expectSignedIn must be the twelve signs of the identity that is expected to sign in at the door for this check, "
                 "as rules/data-rules.json names a caller of the door: twelve of the signs 0 to 9 and a to f. It is never an id")
        checked["expectSignedIn"] = signs
    return checked


def ask(snapshot, mode, label, host, ask_key, call, say, requested_by, sleep=time.sleep):
    """Asks for one check. Returns the id of its record, or None when the door refused."""
    status, body = patient(call, "POST", f"https://{host}/api/reassessments", ask_key, {
        "snapshotId": snapshot, "mode": mode, "label": label, "requestedBy": requested_by}, sleep=sleep)
    if status != 202:
        say(f"STOP: the request for the {mode} was answered HTTP {status}: {body[:500]}")
        return None
    run_id = json.loads(body)["runId"]
    say(f"asked: {mode} of the register against {snapshot} is {run_id} ({label})")
    return run_id


def wait(run_id, host, read_key, call, say, timeout_seconds, poll_seconds=10, sleep=time.sleep, clock=time.monotonic):
    """Polls the record until the check has ended or the time is up. Returns the record, or None."""
    started = clock()
    last = None
    while True:
        status, body = call("GET", f"https://{host}/api/runs/{REGISTER}/{run_id}", read_key)
        record = json.loads(body) if status == 200 else None
        now = (f"{record.get('state', '?')}, {len((record.get('reassessment') or {}).get('systems') or [])} system(s)"
               if record else ("not started" if status == 404 else f"read answered HTTP {status}"))
        if now != last:
            say(f"[{int(clock() - started)}s] {now}")
            last = now
        if record and record.get("state") in ENDED:
            return record
        if clock() - started >= timeout_seconds:
            return None
        sleep(poll_seconds)


def signed_as_expected(record, signs, say):
    """For a request that expects who signed in at the door for its check: whether the record
    names that identity. The door reads who signed in from the platform and writes twelve signs
    for it into the event it publishes, and the hub carries them to the record
    (src/Gatehouse.Intake/DoorSignIn.cs). So a record that names the expected signs shows the
    whole way: the platform told the code who called, the door wrote it, and the hub kept it.
    A request that expects nobody is not held to anything."""
    if not signs:
        return True
    found = signed_in(record.get("requestedBy"))
    if found == f"principal {signs}":
        say(f"  signed in: as the request expects, principal {signs}")
        return True
    say(f"  NOT AS EXPECTED: the request expects that the identity with the signs {signs} signed in at the door for this check, "
        + (f"and the record names {found}." if found else "and the record names nobody who signed in."))
    return False


def report(record, say):
    """Prints what the check found, one block for each system."""
    check = record.get("reassessment") or {}
    systems = check.get("systems") or []
    say("")
    say(f"CHECK {record.get('id')}: {check.get('mode')} against {record.get('snapshotId')}; "
        f"the hub assesses against {check.get('pinnedSnapshotId')}; {record.get('state')}")
    # The commit of the repository the hub was built from when it made this check: which
    # image answered. The same words as the read of a record (ops/run_read.py).
    say(f"  code: the hub at commit {record['hubCommit']}" if record.get("hubCommit") else "  code: no commit on this record")
    # A check that was asked for at a door that asks for a sign in says who signed in.
    if signed_in(record.get("requestedBy")):
        say(f"  asked by: {asked_by(record.get('requestedBy'))}")
    if check.get("stopped"):
        say(f"  stopped: {check['stopped']}")
    for system in systems:
        sent = " | sent back to New" if system.get("flagged") else ""
        say(f"  work item {system.get('workItemId')} | {system.get('title')} | {system.get('state')} at revision {system.get('revision')} "
            f"| {system.get('outcome')}{sent}")
        say(f"      {system.get('why')}")
        for instrument in system.get("changes") or []:
            say(f"      {instrument.get('document')}: {instrument.get('added')} new, {instrument.get('changed')} changed, "
                f"{instrument.get('retired')} retired")
            items = instrument.get("items") or []
            for item in items:
                say(f"        {item.get('kind')} {item.get('part')}: {item.get('name')} ({item.get('what')})")
            total = (instrument.get("added") or 0) + (instrument.get("changed") or 0) + (instrument.get("retired") or 0)
            if total > len(items):
                say(f"        ...and {total - len(items)} more")
    counts = {}
    for system in systems:
        counts[system.get("outcome")] = counts.get(system.get("outcome"), 0) + 1
    say(f"  {len(systems)} system(s): " + (", ".join(f"{outcome} {count}" for outcome, count in sorted(counts.items())) or "none"))
    return systems


def against_the_interface(record, interface, say):
    """Says whether a record is what the published interface says a run record is. Returns True
    when it is. The words are the ones of a read of a card (ops/run_read.py)."""
    differs = interface_check.record_problems(record, interface)
    if not differs:
        say("  interface: the record is what interfaces/openapi.json says a run record is")
        return True
    say(f"  STOP: the record differs from the published interface (interfaces/openapi.json, RunRecord) in {len(differs)} place(s):")
    for line in differs[:MAX_DIFFERENCES]:
        say(f"    {line}")
    if len(differs) > MAX_DIFFERENCES:
        say(f"    and {len(differs) - MAX_DIFFERENCES} more")
    return False


def fingerprint(*parts):
    """RunIdentity.Fingerprint of the hub: each part with its length in front, so no two lists of
    parts make the same text."""
    return hashlib.sha256("".join(f"{len(part)}:{part}\n" for part in parts).encode("utf-8")).hexdigest()


def check_id(snapshot, mode, label):
    """The id of the record of a check, as the hub and the door work it out
    (RunIdentity.ComputeReassessmentRunId): the snapshot, the mode and the label."""
    return "run-" + hashlib.sha256(("reassessment|" + fingerprint(snapshot, mode, label)).encode("utf-8")).hexdigest()[:16]


def timer_day(now):
    """The day whose check the timer has asked for by now: today from half an hour after its
    time, and the day before until then. The time of the timer is UTC."""
    hour, minute = TIMER_AT
    return (now.astimezone(timezone.utc) - timedelta(hours=hour, minutes=minute + TIMER_READ_AFTER_MINUTES)).date()


def timer_label(day):
    return f"{TIMER_LABEL}{day.isoformat()}"


def minutes_after(made, day):
    """How many whole minutes after its time the record of the timer was made, or None when the
    record does not say when."""
    try:
        at = datetime.fromisoformat(str(made).replace("Z", "+00:00"))
        if at.tzinfo is None:
            return None
    except ValueError:
        return None
    hour, minute = TIMER_AT
    due = datetime(day.year, day.month, day.day, hour, minute, tzinfo=timezone.utc)
    return int((at.astimezone(timezone.utc) - due).total_seconds() // 60)


def read_timer(pinned, host, read_key, call, say, now, interface=None):
    """Reads the record of the check the timer of the Intake asked for, and says what it holds:
    when it was made, what the timer saw of the official pages, and what the hub found in the
    register. Returns 1 when a person must look: no record, a check that did not end, a record
    under the label of the timer that the timer did not ask for, a record that differs from the
    published interface, pages that differ, a watch that was not done, pages that give another
    snapshot than the hub assesses against, or a system that must be assessed again. Nothing is
    asked for and nothing is written: this is a read."""
    interface = interface_check.load(interface_check.OPENAPI) if interface is None else interface
    day = timer_day(now)
    label = timer_label(day)
    at = f"{TIMER_AT[0]:02d}:{TIMER_AT[1]:02d} UTC"
    say("")
    if not isinstance(pinned, str) or not SNAPSHOT.match(pinned):
        say(f"TIMER: the hub names no pinned snapshot ({pinned!r}), so the record of the timer of {day} cannot be found.")
        return 1
    run_id = check_id(pinned, "preview", label)
    status, body = call("GET", f"https://{host}/api/runs/{REGISTER}/{run_id}", read_key)
    if status == 404:
        say(f"TIMER: no record of the timer of the Intake for {day} ({run_id}: {label} against {pinned}). "
            f"The timer asks for its check every day at {at}. Did it start? The log of the Intake says. "
            "The Intake reads the pin when an instance starts: a pin that was moved since then gives a record under the older snapshot.")
        return 1
    if status != 200:
        say(f"TIMER: the read of the record of the timer of {day} ({run_id}) was answered HTTP {status}: {body[:300]}")
        return 1
    record = json.loads(body)
    check = record.get("reassessment") or {}
    watch = check.get("watch")
    asked_by = (record.get("requestedBy") or {}).get("name")
    late = minutes_after(record.get("createdAt"), day)
    say(f"TIMER {run_id}: the check of {day} ({check.get('label')}) against {record.get('snapshotId')}; {record.get('state')}")
    say(f"  made at {record.get('createdAt')}, " + ("at a time that cannot be read" if late is None else f"{late} minute(s) after {at}")
        + f"; asked by {asked_by}")
    red = 0 if against_the_interface(record, interface, say) else 1
    if asked_by != TIMER or check.get("label") != label or check.get("mode") != "preview":
        say(f"  STOP: this is not the record of the timer: it is a {check.get('mode')} labelled {check.get('label')!r}, asked for by {asked_by!r}. "
            f"The timer asks for a preview labelled {label!r} as {TIMER!r}.")
        red = 1
    if not isinstance(watch, dict):
        say("  pages: NOT SAID: the record holds no watch of the official pages.")
        red = 1
    elif watch.get("notDone"):
        say(f"  pages: NOT DONE: the official pages could not be held against what is published: {watch['notDone']}")
        red = 1
    elif watch.get("asPublished") is True and not watch.get("documents"):
        say(f"  pages: the official pages give what is published: {watch.get('chunks')} chunks, snapshot {watch.get('predictedSnapshotId')}")
        if watch.get("predictedSnapshotId") != pinned:
            # A publish was made and the pin did not follow, or the pin was moved back: the
            # pages are as published, and the hub judges against something else.
            say(f"  STOP: the pages give {watch.get('predictedSnapshotId')}, and the hub assesses against {pinned}. "
                "What is published is not what the hub is pinned to.")
            red = 1
    else:
        for document in watch.get("documents") or []:
            say(f"  pages: DIFFER: {document.get('name')}: {document.get('added')} to add, {document.get('retire')} to retire, "
                f"{document.get('changed')} of them changed")
        say(f"  pages: the official pages no longer give what is published. A publish would make {watch.get('predictedSnapshotId')}. "
            "Nothing was published. To read the new texts and to publish, ask for a dry run and then a publish by pull request (ops/indexer.json).")
        red = 1
    if record.get("state") != "Checked":
        say(f"  register: the check of the timer is {record.get('state')}, not Checked"
            + (f": {check['stopped']}" if check.get("stopped") else "."))
        red = 1
    else:
        systems = check.get("systems") or []
        counts = {}
        for system in systems:
            counts[system.get("outcome")] = counts.get(system.get("outcome"), 0) + 1
        would = would_send_back(systems)
        cannot = sorted(system["workItemId"] for system in systems if system.get("outcome") == CANNOT)
        say(f"  register: {len(systems)} system(s): " + (", ".join(f"{outcome} {count}" for outcome, count in sorted(counts.items())) or "none")
            + f"; would send back to New: {would or 'no system'}; could not be compared: {cannot or 'no system'}")
        if would or cannot:
            red = 1
    say("TIMER: the pages give what is published, and every approved system stands as it was approved." if red == 0
        else "TIMER: something in the record of the timer is for a person to look at. It is said above.")
    return red


def would_send_back(systems):
    return sorted(system["workItemId"] for system in systems if system.get("outcome") in SENT_BACK)


def run(request, host, ask_key, read_key, call=call, say=print, sleep=time.sleep, clock=time.monotonic, environment=None, now=None,
        interface=None):
    environment = os.environ if environment is None else environment
    now = now or (lambda: datetime.now(timezone.utc))
    interface = interface_check.load(interface_check.OPENAPI) if interface is None else interface
    name = batch_name(environment)
    requested_by = (f"reassessment workflow, run {environment['GITHUB_RUN_ID']}" if environment.get("GITHUB_RUN_ID")
                    else "run_reassessment.py, by hand")
    timeout_seconds = request["timeoutMinutes"] * 60
    seen = {}
    differ = []
    unsigned = []

    def one(mode):
        run_id = ask(request["snapshotId"], mode, f"{name}/{mode}", host, ask_key, call, say, requested_by, sleep=sleep)
        if run_id is None:
            return None
        record = wait(run_id, host, read_key, call, say, timeout_seconds, sleep=sleep, clock=clock)
        if record is None:
            say(f"STOP: the {mode} {run_id} did not end in {request['timeoutMinutes']} minute(s). "
                "Is the hub running? The message is on the queue gatehouse-work, or dead lettered with its reason.")
            return None
        systems = report(record, say)
        if not signed_as_expected(record, request.get("expectSignedIn"), say):
            unsigned.append(mode)
        if not against_the_interface(record, interface, say):
            differ.append(mode)
        seen[mode] = record
        if record.get("state") != "Checked":
            say(f"STOP: the {mode} ended as {record.get('state')}, not Checked.")
            return None
        return systems

    say(f"reason: {request['reason']}")
    systems = one("preview")
    if systems is None:
        return 1
    would = would_send_back(systems)
    cannot = sorted(system["workItemId"] for system in systems if system.get("outcome") == CANNOT)
    say("")
    say(f"PREVIEW: would send back to New: {would or 'no system'}; could not be compared: {cannot or 'no system'}")

    red = 0
    pinned = (seen["preview"].get("reassessment") or {}).get("pinnedSnapshotId")
    # The check the Intake asked for by itself today is read with every preview: it is under
    # the snapshot the hub is pinned to. Only the daily check is red for it. A check a person
    # asked for by pull request says it and stays what it is.
    timer = read_timer(pinned, host, read_key, call, say, now(), interface)
    if request.get("daily"):
        red = timer
        # The daily check is a preview and stays one. A red run is how a person learns that a
        # system must be assessed again: sending it back is a flag, and a person asks for it.
        if pinned != request["snapshotId"]:
            say(f"STOP: the hub assesses against {pinned}, and the repository seeds {request['snapshotId']} as the pin. "
                "The check was made against the seed. Was the pin moved without the seed, or the seed without the pin?")
            red = 1
        if would:
            say(f"DAILY: a reassessment is required for {would}. Each one is named above with the reason. "
                f"To send them back to New, ask for a flag by pull request, with \"expectFlagged\": {would}.")
            red = 1
        elif not cannot:
            say("DAILY: every approved system stands as it was approved. No reassessment is required.")
    if request["mode"] == "flag":
        if differ:
            # A flag writes on cards, and it rests on what this script read in the preview. A
            # record that is not what the interface says may have been read wrong.
            say("STOP: the record of the preview differs from the published interface, so what it says may have been read wrong. "
                "The places are said above. No flag was asked for and nothing was written on a card.")
            return 1
        if would != request["expectFlagged"]:
            say(f"STOP: the preview would send back {would or 'no system'}, and the request expects {request['expectFlagged'] or 'no system'}. "
                "No flag was asked for and nothing was written on a card.")
            return 1
        if unsigned:
            # A flag writes on cards. When the door did not write who the request expects, something
            # about who may call is not as the request took it to be, and a person looks first.
            say("STOP: the record of the preview does not name the identity the request expects as signed in at the door. "
                "No flag was asked for and nothing was written on a card.")
            return 1
        flagged = one("flag")
        if flagged is None:
            return 1
        sent = sorted(system["workItemId"] for system in flagged if system.get("flagged"))
        left = sorted(set(would) - set(sent))
        say("")
        say(f"FLAG: sent back to New: {sent or 'no system'}")
        if left:
            say(f"STOP: not sent back: {left}. The card had changed since the check read it. Look at each one, and run a preview again.")
            red = 1
        cannot = sorted(system["workItemId"] for system in flagged if system.get("outcome") == CANNOT)

    if cannot:
        say(f"STOP: could not be compared: {cannot}. Nothing is flagged on a guess. The reason is beside each one above.")
        red = 1
    if differ:
        say(f"STOP: the record of the {' and of the '.join(differ)} differs from the published interface. The places are said above. "
            "The interface file or the hub is wrong: a system that reads the record builds on that file.")
        red = 1
    if unsigned:
        say(f"STOP: the record of the {' and of the '.join(unsigned)} does not name the identity the request expects as signed in at the door. "
            "The door asks for no sign in, or the platform did not tell the code of the door who called, or another identity called. "
            "The line of the data check on what the door asks of a caller says which identities may call.")
        red = 1
    say("done" if red == 0 else "done, with something a person must look at")
    return red


def main(argv=None):
    argv = argv or sys.argv[1:]
    if argv[:1] == ["--daily"]:
        if len(argv) != 2:
            raise SystemExit("usage: run_reassessment.py ops/reassessment.json | --daily infra/05-appconfig.bicep")
        request = request_of("--daily", argv[1])
    else:
        request = load_request(argv[0] if argv else "ops/reassessment.json")
    host = os.environ.get("REASSESSMENT_HOST", "")
    ask_key = os.environ.get("REASSESSMENT_ASK_KEY", "")
    read_key = os.environ.get("REASSESSMENT_READ_KEY", "")
    if not host or not ask_key or not read_key:
        raise SystemExit("REASSESSMENT_HOST, REASSESSMENT_ASK_KEY and REASSESSMENT_READ_KEY must be set by the workflow step")
    return run(request, host, ask_key, read_key)


if __name__ == "__main__":
    sys.exit(main())

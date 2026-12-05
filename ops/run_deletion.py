"""Asks the hub to name the run records of one system, or to delete them, for the deletion
workflow (.github/workflows/deletion.yml).

The request is the file ops/deletion.json, changed by pull request:

    {
      "workItemId": 14,
      "mode": "preview",
      "timeoutMinutes": 10,
      "reason": "..."
    }

A preview deletes nothing. The hub lists the run records it holds on the system (the
assessments of its card, and the evaluation runs of that card) and gives the list a fingerprint,
del- and 16 hexadecimal characters: the ids, the states and the moment each record was last
written. This script prints the list, the fingerprint, and the evidence files that stay
(docs/data-control-design.md, section 7).

    {
      "workItemId": 14,
      "mode": "delete",
      "expect": "del-0123456789abcdef",
      "timeoutMinutes": 10,
      "reason": "..."
    }

A delete is locked to a preview, the way a flag is locked to a preview of the register. The
script runs a preview first and asks for the delete only when that preview gives the
fingerprint in "expect", so the list is in the log before anything goes. The hub then reads
the records once more and deletes them only when they still give that fingerprint, and each
record only while it is still as the list read it. After the delete the script reads back:
each record must be gone at the read door, and the door must have no assessment of the system.

The job is red when the door answers a request that carries no key, when a request does not
end as Checked, when the preview and "expect" differ, when a record was not deleted, when a
read back finds something or gets no answer, or when a record differs from the published
interface.

The three Function keys come from the workflow step as environment variables and are never
printed. The record of a deletion holds ids, states, dates and locations: no title, no
finding and no name of a file.
"""
import json
import os
import re
import sys
import time
import urllib.error
import urllib.request
from datetime import datetime, timezone
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))

import interface_check  # noqa: E402
from run_evaluation import batch_name, call, patient  # noqa: E402
from run_read import REFUSED, against_the_interface, asked_by  # noqa: E402

FINGERPRINT = re.compile(r"del-[0-9a-f]{16}")
MODES = ("preview", "delete")
ENDED = ("Checked", "Failed")
REGISTER = 0
DECISIONS = {"approved": "a person approved it", "rejected": "a person rejected it"}


def load_request(path):
    return check_request(json.loads(Path(path).read_text(encoding="utf-8")))


def check_request(request):
    def stop(message):
        raise SystemExit(f"ops/deletion.json: {message}")

    if not isinstance(request, dict):
        stop("the file must hold one JSON object")
    known = {"workItemId", "mode", "expect", "timeoutMinutes", "reason"}
    extra = sorted(set(request) - known)
    if extra:
        stop(f"unknown field(s): {', '.join(extra)}")
    work_item = request.get("workItemId")
    if isinstance(work_item, bool) or not isinstance(work_item, int) or work_item <= 0:
        stop("workItemId must be the id of the work item of one system: a whole number above 0")
    mode = request.get("mode")
    if mode not in MODES:
        stop("mode must be preview or delete")
    reason = request.get("reason")
    if not isinstance(reason, str) or not reason.strip():
        stop("reason cannot be empty: say why the records of this system are deleted, or why they are looked at")
    timeout = request.get("timeoutMinutes", 10)
    if isinstance(timeout, bool) or not isinstance(timeout, int) or not 1 <= timeout <= 60:
        stop("timeoutMinutes must be a whole number from 1 to 60")
    expect = request.get("expect")
    if mode == "delete":
        if not isinstance(expect, str) or not FINGERPRINT.fullmatch(expect):
            stop("a delete needs expect: the fingerprint a preview printed, del- and 16 hexadecimal characters. "
                 "Run a preview first, read the list, and copy its fingerprint")
    elif expect is not None:
        stop("expect belongs to a delete. A preview deletes nothing")
    return {"workItemId": work_item, "mode": mode, "expect": expect, "timeoutMinutes": timeout, "reason": reason.strip()}


def knock_without_a_key(url, timeout=60):
    """One POST with no key at all, and a body that asks for nothing. Returns the status the
    door answered, or 0 when it did not answer."""
    request = urllib.request.Request(url, data=b"{}", method="POST", headers={"Content-Type": "application/json"})
    try:
        with urllib.request.urlopen(request, timeout=timeout) as response:
            return response.status
    except urllib.error.HTTPError as error:
        return error.code
    except (urllib.error.URLError, TimeoutError):
        return 0


def refuses_without_a_key(host, knock, say):
    """Asks the door once without a key and says what it answered. False only when the door
    answered such a request: then it is open, and nothing must be asked through it."""
    status = knock(f"https://{host}/api/deletions")
    if status in REFUSED:
        say(f"DOOR: a request without a key is refused ({status}).")
        return True
    if status == 0 or status >= 500:
        say(f"DOOR: the request without a key got no answer from the door ({status}), so this run does not show that it is refused.")
        return True
    say(f"FAILED: the door answered {status} to a request without a key. It must refuse it. Nothing was asked for.")
    return False


def ask(work_item, mode, label, expect, host, ask_key, call, say, requested_by, sleep=time.sleep):
    """Asks for one request. Returns the id of its record, or None when the door refused."""
    body = {"workItemId": work_item, "mode": mode, "label": label, "requestedBy": requested_by}
    if expect is not None:
        body["expect"] = expect
    status, text = patient(call, "POST", f"https://{host}/api/deletions", ask_key, body, sleep=sleep)
    if status != 202:
        say(f"STOP: the request for the {mode} was answered HTTP {status}: {text[:500]}")
        return None
    run_id = json.loads(text)["runId"]
    say(f"asked: {mode} for the run records of work item {work_item} is {run_id} ({label})"
        + (f", expecting {expect}" if expect else ""))
    return run_id


def wait(run_id, host, read_key, call, say, timeout_seconds, poll_seconds=10, sleep=time.sleep, clock=time.monotonic):
    """Polls the record until the request has ended or the time is up. Returns the record, or None."""
    started = clock()
    last = None
    while True:
        status, body = call("GET", f"https://{host}/api/runs/{REGISTER}/{run_id}", read_key)
        record = json.loads(body) if status == 200 else None
        now = (f"{record.get('state', '?')}, {len((record.get('deletion') or {}).get('records') or [])} record(s)"
               if record else ("not started" if status == 404 else f"read answered HTTP {status}"))
        if now != last:
            say(f"[{int(clock() - started)}s] {now}")
            last = now
        if record and record.get("state") in ENDED:
            return record
        if clock() - started >= timeout_seconds:
            return None
        sleep(poll_seconds)


def moment(text):
    """A moment of a record as a person reads it: the day and the minute, in UTC. A text that
    is not a moment is shown as it is."""
    try:
        return datetime.fromisoformat(str(text)).astimezone(timezone.utc).strftime("%Y-%m-%d %H:%M UTC")
    except ValueError:
        return str(text)


def report(record, say, interface):
    """Prints what the request found, one line for each run record. Returns the part of the
    record that is about the deletion, and whether the record is what the interface says."""
    doc = record.get("deletion") or {}
    listed = doc.get("records") or []
    say("")
    say(f"DELETION {record.get('id')}: {doc.get('mode')} for work item {doc.get('workItemId')}; {record.get('state')}")
    say(f"  asked by: {asked_by(record.get('requestedBy'))}")
    say(f"  code: the hub at commit {record['hubCommit']}" if record.get("hubCommit") else "  code: no commit on this record")
    say(f"  fingerprint: {doc.get('fingerprint')}" + (f" (the request expects {doc['expected']})" if doc.get("expected") else ""))
    if doc.get("stopped"):
        say(f"  stopped: {doc['stopped']}")
    for one in listed:
        kind = f"an evaluation run ({one['evaluation']})" if one.get("evaluation") else "an assessment of the card"
        say(f"  {one.get('id')} | made {moment(one.get('createdAt'))} | last written {moment(one.get('updatedAt'))} | {one.get('state')} "
            f"| {kind} | {DECISIONS.get(one.get('decision'), 'no decision')}" + (" | deleted" if one.get("deleted") else ""))
    say(f"  {len(listed)} record(s)")
    kept = doc.get("kept") or []
    if kept:
        say(f"  stays: {len(kept)} evidence file(s), written once. The hub does not delete them:")
        for location in kept:
            say(f"      {location}")
    else:
        say("  stays: no evidence file")
    lines, as_published = against_the_interface(record, interface)
    for line in lines:
        say(line)
    return doc, as_published


def read_back(work_item, listed, host, read_key, latest_key, call, say, sleep):
    """After a delete: each record of the list must be gone at the read door, and the door must
    have no assessment of the system. Returns how many of these reads do not show that."""
    red = 0
    for one in listed:
        status, _ = patient(call, "GET", f"https://{host}/api/runs/{work_item}/{one['id']}", read_key, sleep=sleep)
        if status == 404:
            say(f"READ BACK: {one['id']} is not on record (404).")
        elif status == 200:
            say(f"READ BACK: {one['id']} is still on record (200).")
            red += 1
        else:
            say(f"NOT READ: the read door answered {status} for {one['id']}, so this run does not show that it is gone.")
            red += 1
    status, _ = patient(call, "GET", f"https://{host}/api/systems/{work_item}/assessment", latest_key, sleep=sleep)
    if status == 404:
        say(f"READ BACK: the read door has no assessment of work item {work_item} on record (404).")
    elif status == 200:
        say(f"READ BACK: the read door still answers an assessment of work item {work_item} (200). "
            "A run that was made after the preview is not on the list: look at it, and run a preview again.")
        red += 1
    else:
        say(f"NOT READ: the read door answered {status} for the latest assessment of work item {work_item}. "
            "This run does not show that there is none.")
        red += 1
    return red


def run(request, host, ask_key, read_key, latest_key, call=call, say=print, sleep=time.sleep, clock=time.monotonic,
        environment=None, knock=knock_without_a_key, interface=None):
    environment = os.environ if environment is None else environment
    interface = interface_check.load(interface_check.OPENAPI) if interface is None else interface
    name = batch_name(environment)
    requested_by = (f"deletion workflow, run {environment['GITHUB_RUN_ID']}" if environment.get("GITHUB_RUN_ID")
                    else "run_deletion.py, by hand")
    timeout_seconds = request["timeoutMinutes"] * 60
    work_item = request["workItemId"]
    ending = "done, with something a person must look at"

    def one(mode, expect=None):
        """One request from the door to its end. Returns the deletion part of its record, or
        None when it did not end as Checked or the record is not what the interface says."""
        run_id = ask(work_item, mode, f"{name}/{mode}", expect, host, ask_key, call, say, requested_by, sleep=sleep)
        if run_id is None:
            return None
        record = wait(run_id, host, read_key, call, say, timeout_seconds, sleep=sleep, clock=clock)
        if record is None:
            say(f"STOP: the {mode} {run_id} did not end in {request['timeoutMinutes']} minute(s). Is the hub running, and does the "
                "subscription worker-sub of the topic let the type RecordsDeletionRequested through (infra/07-messaging.bicep)? "
                "The message is on the queue gatehouse-work, or dead lettered with its reason.")
            return None
        doc, as_published = report(record, say, interface)
        if record.get("state") != "Checked":
            say(f"STOP: the {mode} ended as {record.get('state')}, not Checked.")
            return None
        return doc if as_published else None

    say(f"reason: {request['reason']}")
    if not refuses_without_a_key(host, knock, say):
        say(ending)
        return 1

    preview = one("preview")
    if preview is None:
        say(ending)
        return 1
    listed = preview.get("records") or []
    say("")
    say(f"PREVIEW: {len(listed)} record(s) of work item {work_item}, fingerprint {preview.get('fingerprint')}. Nothing was deleted.")
    if request["mode"] != "delete":
        say("done")
        return 0

    if preview.get("fingerprint") != request["expect"]:
        say(f"STOP: the preview gives {preview.get('fingerprint')}, and the request expects {request['expect']}. "
            "No delete was asked for and nothing was deleted. Read the list above, and ask again with its fingerprint.")
        say(ending)
        return 1

    deleted = one("delete", request["expect"])
    if deleted is None:
        say(ending)
        return 1
    gone = deleted.get("records") or []
    left = [record["id"] for record in gone if not record.get("deleted")]
    say("")
    red = 0
    if sorted(record["id"] for record in gone) != sorted(record["id"] for record in listed):
        say("STOP: the list of the delete is not the list of the preview. Look at both lists above.")
        red = 1
    elif left:
        say(f"STOP: not marked as deleted: {', '.join(left)}.")
        red = 1
    else:
        say(f"DELETED: {len(gone)} record(s) of work item {work_item}.")
    red += read_back(work_item, listed, host, read_key, latest_key, call, say, sleep)
    say(f"STAYS: {len(deleted.get('kept') or [])} evidence file(s) under the write once rule of the evidence store, "
        "the timeline of the system, and the card with its Finding work items on the board.")
    say("done" if red == 0 else ending)
    return 1 if red else 0


def main(argv=None):
    argv = argv or sys.argv[1:]
    request = load_request(argv[0] if argv else "ops/deletion.json")
    host = os.environ.get("DELETION_HOST", "")
    keys = [os.environ.get(name, "") for name in ("DELETION_ASK_KEY", "DELETION_READ_KEY", "DELETION_LATEST_KEY")]
    if not host or not all(keys):
        raise SystemExit("DELETION_HOST, DELETION_ASK_KEY, DELETION_READ_KEY and DELETION_LATEST_KEY must be set by the workflow step")
    return run(request, host, *keys)


if __name__ == "__main__":
    sys.exit(main())

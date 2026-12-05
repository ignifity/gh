"""Sends the measured results of one system through the results door, for the results workflow
(.github/workflows/results.yml).

The request is the file ops/results.json, changed by pull request:

    {
      "workItemId": 3,
      "results": {
        "measuredOn": "2026-11-11",
        "producedBy": "The evaluation batches of 11 November",
        "results": [{"measure": "gatehouse-wrong-findings", "value": 10.1, "sample": 525}]
      },
      "timeoutMinutes": 10,
      "reason": "..."
    }

"results" is a results file, the same file a person can attach to the card of a system with a
name that ends with .measures.json (measures/README.md).

A request has a second form. In place of "results" it holds "compute", which names a test set
of the repository and two seeds. Gatehouse then measures the system itself, with the code of
ops/run_native_evaluation.py and no evaluation library, and the results file it builds is sent
as any other. When the measuring stops, nothing is sent. The script sends it to the door
POST /api/results the way the pipeline of any system would (essential outcomes 2A and 6C;
docs/evidence-and-measures-design.md, section 4.10). The door answers with the name the file
gets on the card and the hash of what it took. The hub then attaches the file to the card of
the system, and the script waits for the record of that delivery and prints it.

Every delivery has a label no earlier delivery had: the workflow run and its attempt. So a
second run that sends the same file is a delivery of its own, and its record says that the
file was on the card already. Nothing is attached twice.

The script holds three hashes against each other: of what it sent, of what the door took, and
of what the record of the hub names. The next assessment of the card holds the file against
the measures of the organization. An approval of the card made before no longer covers it.

Before anything else the file is held against the published interface (MeasuresFile in
interfaces/openapi.json), which is held against the reader of the hub. A file the interface
refuses would be refused by the door, so the request is refused here, where the tests of a pull
request read it, and not after the merge that sends it.

Before it sends, it knocks once with no key at all and says what the door answered. The door
must refuse that call: the job is red when the door answers it, and nothing is sent.

The job is red when the door refuses the file, when the delivery does not end, when the hub
refused it, when a hash differs, or when the record differs from the published interface. The
same file sent a second time is attached once: the script says so, and that is not red.

The two Function keys come from the workflow step as environment variables and are never
printed. The record of a delivery holds the name of the file, its hash and its size, and no
number of the file.
"""
import hashlib
import json
import os
import sys
import time
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))

import interface_check  # noqa: E402
from run_deletion import knock_without_a_key  # noqa: E402
from run_evaluation import batch_name, call, patient  # noqa: E402
from run_read import REFUSED, against_the_interface, asked_by  # noqa: E402

ENDED = ("Checked", "Failed")
REGISTER = 0


def load_request(path):
    return check_request(json.loads(Path(path).read_text(encoding="utf-8")))


def not_a_results_file(results, interface=None):
    """What in the file differs from a results file as the published interface says it
    (MeasuresFile). The door reads the file with the reader of the hub, and that schema is held
    against the reader, so what is named here the door would refuse."""
    schema, document = interface_check.component("MeasuresFile", interface)
    return interface_check.problems(results, schema, document, "results")


def check_request(request, interface=None):
    def stop(message):
        raise SystemExit(f"ops/results.json: {message}")

    if not isinstance(request, dict):
        stop("the file must hold one JSON object")
    known = {"workItemId", "results", "compute", "timeoutMinutes", "reason"}
    extra = sorted(set(request) - known)
    if extra:
        stop(f"unknown field(s): {', '.join(extra)}")
    work_item = request.get("workItemId")
    if isinstance(work_item, bool) or not isinstance(work_item, int) or work_item <= 0:
        stop("workItemId must be the id of the work item of one system: a whole number above 0")
    if "compute" in request and "results" in request:
        stop("the request holds results and compute. It holds one: numbers that were measured elsewhere, or what Gatehouse is to measure itself")
    if "compute" in request:
        # The second form: Gatehouse measures the system itself (ops/run_native_evaluation.py).
        import run_native_evaluation
        try:
            measure = {"compute": run_native_evaluation.check_compute(request["compute"])}
        except run_native_evaluation.Stop as stopped:
            stop(str(stopped))
    else:
        results = request.get("results")
        if not isinstance(results, dict) or not results:
            stop("results must be the results file of the system, as a JSON object: measuredOn, producedBy and results")
        wrong = not_a_results_file(results, interface)
        if wrong:
            stop("results is not a results file as interfaces/openapi.json says, and the door would refuse it: " + "; ".join(wrong[:5]))
        measure = {"results": results}
    reason = request.get("reason")
    if not isinstance(reason, str) or not reason.strip():
        stop("reason cannot be empty: say why these results are sent")
    timeout = request.get("timeoutMinutes", 10)
    if isinstance(timeout, bool) or not isinstance(timeout, int) or not 1 <= timeout <= 20:
        stop("timeoutMinutes must be a whole number from 1 to 20")
    return {"workItemId": work_item, **measure, "timeoutMinutes": timeout, "reason": reason.strip()}


def sha256_of(results):
    """The hash of the file as this script sends it: the text json.dumps writes, in UTF-8. The
    door hashes the text of the part "results" as it arrived, which is that text."""
    return hashlib.sha256(json.dumps(results).encode("utf-8")).hexdigest()


def refuses_without_a_key(host, knock, say):
    """Asks the door once without a key and says what it answered. False only when the door
    answered such a request: then it is open, and nothing must be sent through it."""
    status = knock(f"https://{host}/api/results")
    if status in REFUSED:
        say(f"DOOR: a request without a key is refused ({status}).")
        return True
    if status == 0 or status >= 500:
        say(f"DOOR: the request without a key got no answer from the door ({status}), so this run does not show that it is refused.")
        return True
    say(f"FAILED: the door answered {status} to a request without a key. It must refuse it. Nothing was sent.")
    return False


def send(work_item, results, label, host, ask_key, call, say, requested_by, sleep=time.sleep):
    """Sends the file. Returns what the door answered, or None when it refused."""
    status, text = patient(call, "POST", f"https://{host}/api/results", ask_key,
                           {"workItemId": work_item, "label": label, "results": results, "requestedBy": requested_by}, sleep=sleep)
    if status != 202:
        say(f"STOP: the door answered HTTP {status}: {text[:500]}")
        return None
    taken = json.loads(text)
    say(f"sent: results for work item {work_item} are delivery {taken.get('runId')} ({label}); the door named the file {taken.get('name')}, "
        f"SHA-256 {taken.get('sha256')}")
    return taken


def wait(run_id, host, read_key, call, say, timeout_seconds, poll_seconds=10, sleep=time.sleep, clock=time.monotonic):
    """Polls the record until the delivery has ended or the time is up. Returns the record, or None."""
    started = clock()
    last = None
    while True:
        status, body = call("GET", f"https://{host}/api/runs/{REGISTER}/{run_id}", read_key)
        record = json.loads(body) if status == 200 else None
        now = record.get("state", "?") if record else ("not started" if status == 404 else f"read answered HTTP {status}")
        if now != last:
            say(f"[{int(clock() - started)}s] {now}")
            last = now
        if record and record.get("state") in ENDED:
            return record
        if clock() - started >= timeout_seconds:
            return None
        sleep(poll_seconds)


def run(request, host, ask_key, read_key, call=call, say=print, sleep=time.sleep, clock=time.monotonic,
        environment=None, knock=knock_without_a_key, interface=None):
    environment = os.environ if environment is None else environment
    interface = interface_check.load(interface_check.OPENAPI) if interface is None else interface
    requested_by = (f"results workflow, run {environment['GITHUB_RUN_ID']}" if environment.get("GITHUB_RUN_ID")
                    else "run_results.py, by hand")
    work_item = request["workItemId"]
    label = batch_name(environment)
    ending = "done, with something a person must look at"

    say(f"reason: {request['reason']}")
    if not refuses_without_a_key(host, knock, say):
        say(ending)
        return 1

    sent = sha256_of(request["results"])
    taken = send(work_item, request["results"], label, host, ask_key, call, say, requested_by, sleep=sleep)
    if taken is None:
        say(ending)
        return 1
    if taken.get("sha256") != sent:
        say(f"STOP: this script sent a file with SHA-256 {sent}, and the door took one with {taken.get('sha256')}. "
            "The file was changed on its way, or the script and the door do not hash the same text. "
            f"The hub attaches what the door took: look at the record of the delivery {taken.get('runId')} before anything else.")
        say(ending)
        return 1

    record = wait(taken["runId"], host, read_key, call, say, request["timeoutMinutes"] * 60, sleep=sleep, clock=clock)
    if record is None:
        say(f"STOP: the delivery {taken['runId']} did not end in {request['timeoutMinutes']} minute(s). Is the hub running, and does the "
            "subscription worker-sub of the topic let the type ResultsProvided through (infra/07-messaging.bicep)? "
            "The message is on the queue gatehouse-work, or dead lettered with its reason.")
        say(ending)
        return 1

    doc = record.get("provided") or {}
    say("")
    say(f"DELIVERY {record.get('id')}: {record.get('state')}; sent by {asked_by(record.get('requestedBy'))}; "
        f"the hub at commit {record.get('hubCommit') or 'not said'}")
    lines, as_published = against_the_interface(record, interface)
    for line in lines:
        say(line)
    red = 0 if as_published else 1
    if record.get("state") != "Checked":
        say(f"REFUSED: {doc.get('refused') or 'the record does not say why'}")
        red = 1
    elif doc.get("sha256") != sent or doc.get("workItemId") != work_item or doc.get("label") != label:
        say(f"STOP: the record is about work item {doc.get('workItemId')}, the delivery {doc.get('label')} and a file with SHA-256 {doc.get('sha256')}. "
            f"This script sent a file with {sent} for work item {work_item}, as the delivery {label}.")
        red = 1
    elif doc.get("onCardAlready"):
        say(f"ALREADY: {doc.get('name')} was on the card of work item {work_item} before this delivery. The same file is attached once.")
    elif doc.get("attachmentId"):
        say(f"ATTACHED: {doc.get('name')} to the card of work item {work_item}, {doc.get('bytes')} bytes, SHA-256 {doc.get('sha256')}.")
        say("NEXT: the next assessment of the card holds the file against the measures of the organization. "
            "An approval of the card made before no longer covers it: a check of the register names the card.")
    else:
        say("STOP: the delivery ended as Checked, and the record names no attachment and does not say that the file was on the card.")
        red = 1
    say("done" if red == 0 else ending)
    return 1 if red else 0


def main(argv=None):
    argv = argv or sys.argv[1:]
    request = load_request(argv[0] if argv else "ops/results.json")
    host = os.environ.get("RESULTS_HOST", "")
    keys = [os.environ.get(name, "") for name in ("RESULTS_ASK_KEY", "RESULTS_READ_KEY")]
    if not host or not all(keys):
        raise SystemExit("RESULTS_HOST, RESULTS_ASK_KEY and RESULTS_READ_KEY must be set by the workflow step")
    if "compute" in request:
        # Gatehouse measures first. When the measuring stops, the script stops here and the door
        # is never called.
        import run_native_evaluation
        request = check_request(run_native_evaluation.measured(request))
    return run(request, host, *keys)


if __name__ == "__main__":
    sys.exit(main())

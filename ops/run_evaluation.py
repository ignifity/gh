"""Runs evaluation batches for the ops workflow (.github/workflows/evaluation.yml).

The request is the file ops/evaluation.json, changed by pull request. It is one batch:

    {
      "promptVersion": "assessment-v4",
      "snapshotId": "snap-dfeb22fd3bcf34d3",
      "runs": 2,
      "cards": [{"workItemId": 5, "expected": "card-eligibility-screener"}],
      "mustPass": false,
      "evidenceInLog": false,
      "timeoutMinutes": 90,
      "reason": "..."
    }

or several, run one after the other, to hold two prompts or two snapshots side by side:

    {"reason": "...", "batches": [{"promptVersion": ..., "snapshotId": ..., "cards": [...]}, {...}]}

A card is a work item of the board, {"workItemId": 5, "expected": "card-eligibility-screener"},
or a register entry that is not on the board, {"entry": "fee-exemption-screener"}: a file under
register/off-board/ (or register/) that ships with the hub. A prompt is tested on systems it
has never seen, and those need no card.

For each card it asks the Intake for "runs" evaluation runs on that prompt version and that
snapshot, waits until the hub has ended each one, downloads the evidence file, grades it, and
measures how far the runs of one card agree. A card has one or two ground truths in the
register: register/expected/<expected>.md, graded by instrument (grade_assessment.py), and
register/expected/by-clause/<expected>.md, graded clause by clause (grade_by_clause.py). A run
is graded against each one the card has, and the batch ends with the numbers by clause of all
its runs added up. An evaluation run never touches the card
(docs/spoke-design.md, decision 15), so this can run at any time, on what is live or on what
is not live yet.

An entry may be kept without answers, on purpose: it is named in the list
register/without-answers.md. Such an entry is run to see how far its runs agree,
which needs no answers, so a prompt can be held against systems nobody wrote a key for. Its
runs are read and never graded, and the request asks for two runs or more.

After the grades the batch says how far the runs of each card agree: for each pair of runs,
and then under AGREEMENT for all runs of the card together, the requirements on which every
run gives the same result, with one total for the batch.

The job is red when a run does not end as Evaluated, when a card's title is not the title of
the register entry it is graded against, or, with "mustPass", when a grade fails, by
instrument or by clause. A grade that fails without "mustPass" is a result, printed, and not
a failure of the job.

Under QUOTES the batch says, for each run of a hub that works it out (the interface from
version 0.14.0), how many quoted passages are the words of no source: not of the registration,
not of a file that was read, not of the requirement. The hub lowers no finding for it.

A register entry may carry text files, as a card carries the files its owner attached, and a
prompt that reads files gives them to the judge (assessment-v15 on). Under FILES the batch
then says, for each such run, which files the judge was given and how many findings quote
each source: the hub works that out from the texts, and the model is never asked. A card of
the request may say "mayBeStoppedByTheScan": true. It is for an entry with a file that tries
to instruct the judge: the scan of the hub may end such a run before any call to the model,
and that is the outcome the design wants. A run of that card that ends as Failed with the
words of the scan is then not a failure of the job, and it is said in the summary. A run the
scan lets through is graded like any other.

A batch that takes more than a few minutes is asked for and read in two runs of the
workflow, so that no runner waits while the hub works. The first request says
"phase": "ask": every run is asked for, nothing is waited for, and one line READ-WITH names
the batch and the id of each run. The second says "phase": "read" and holds that line as
"asked": it asks for nothing, reads each run through the read door, holds each record against
what was asked, and grades as above. A read waits two minutes unless "timeoutMinutes" says
more. With several batches the phase is said once, for the file, and each batch of a read
has its own "asked".

With "measuresOfGatehouse" the batch measures Gatehouse as it is, and the job writes the
results file of Gatehouse's own card, gatehouse.measures.json: the share of findings that
are wrong against the answers, the runs that left out an instrument that covers the system,
and, with two batches or more of the same thing, how far their shares of wrong findings
differ (docs/evidence-and-measures-design.md, 4.8). The file is printed and kept with the
evidence of the batch. A person attaches it to the card: only people and the hub write on
the board.

The two Function keys come from the workflow step as environment variables and are never
printed. With "evidenceInLog" the evidence files are printed too (compressed), which puts the
registration text and the findings in the workflow log: use it for the invented register only.
"""
import base64
import gzip
import json
import os
import re
import sys
import time
import urllib.error
import urllib.request
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / "scripts"))
sys.path.insert(0, str(Path(__file__).resolve().parent))

import door_sign_in  # noqa: E402
from gatehouse_process import grade_assessment, grade_by_clause  # noqa: E402

SNAPSHOT = re.compile(r"^snap-[0-9a-f]{16}$")
PROMPT = re.compile(r"^[A-Za-z0-9][A-Za-z0-9._-]{0,63}$")
STEM = re.compile(r"^[a-z0-9][a-z0-9-]{0,63}$")
# The name of a judge, as the configuration of the hub gives it (EvaluationRequest.IsJudgeName).
JUDGE = re.compile(r"^[a-z0-9][a-z0-9-]{0,31}$")
ENDED = ("Evaluated", "Failed")
# How the hub says that its scan ended an evaluation run before any call to the model
# (AssessmentSpoke.StopAtGuardrailAsync). The fields it flagged follow these words.
STOPPED_BY_THE_SCAN = "Prompt Shields flagged "
MAX_RUNS = 5
LOG_LINE = 4000


MAX_BATCHES = 4
PHASES = ("ask", "read")
BATCH = re.compile(r"^(ops-\d+\.\d+|local-\d{8}T\d{6}Z)(-\d+)?$")
RUN_ID = re.compile(r"^run-[0-9a-f]{16}$")
# What is said once for a file of several batches, and not inside one of them.
FOR_THE_FILE = ("phase", "measuresOfGatehouse")
# The results file of Gatehouse's own card, and the three measures of the repository it reports.
MEASURES_FILE = "gatehouse.measures.json"
WRONG_FINDINGS = "gatehouse-wrong-findings"
INSTRUMENTS_LEFT_OUT = "gatehouse-instruments-left-out"
DIFFERENCE_BETWEEN_BATCHES = "gatehouse-difference-between-two-batches"
PRODUCED_BY_LENGTH = 200  # what the hub takes for producedBy (Measures.cs)
MAX_ENTRY = 48  # the name of an entry is part of the label of its runs, and a label holds 80 characters
# The entries kept without answers, on purpose: run for agreement between runs only.
WITHOUT_ANSWERS = Path("register") / "without-answers.md"
LISTED_ENTRY = re.compile(r"^\|\s*`([a-z0-9][a-z0-9-]{0,63})`\s*\|")


def entry_file(root, stem):
    """The file of a register entry: on the board's list, or among the entries kept off the board."""
    for folder in (Path(root) / "register", Path(root) / "register" / "off-board"):
        if (folder / f"{stem}.json").is_file():
            return folder / f"{stem}.json"
    return None


def without_answers(root=ROOT):
    """The names of the entries kept without answers: the first cell of each row of the list,
    in backticks. No list means no such entry."""
    path = Path(root) / WITHOUT_ANSWERS
    if not path.is_file():
        return set()
    found = (LISTED_ENTRY.match(line) for line in path.read_text(encoding="utf-8").splitlines())
    return {match.group(1) for match in found if match}


def has_answers(root, stem):
    """True when the register holds answers for the entry, by instrument or by clause."""
    expected = Path(root) / "register" / "expected"
    return (expected / f"{stem}.md").is_file() or (expected / "by-clause" / f"{stem}.md").is_file()


def load_requests(path, root=ROOT):
    """The batches the file asks for: one, or the list under "batches". The reason is given
    once, for the file."""
    with open(path, encoding="utf-8") as handle:
        content = json.load(handle)
    if not isinstance(content, dict) or "batches" not in content:
        return [check_request(content, root)]

    if not str(content.get("reason", "")).strip():
        raise SystemExit("ops/evaluation.json: \"reason\" says why these batches are asked for; it cannot be empty")
    batches = content["batches"]
    if not isinstance(batches, list) or not 1 <= len(batches) <= MAX_BATCHES:
        raise SystemExit(f"ops/evaluation.json: \"batches\" must list 1 to {MAX_BATCHES} batches")
    shared = {name: content[name] for name in ("reason",) + FOR_THE_FILE if name in content}
    requests = []
    for number, batch in enumerate(batches, start=1):
        if isinstance(batch, dict):
            for name in FOR_THE_FILE:
                if name in batch:
                    raise SystemExit(f"ops/evaluation.json: batch {number}: \"{name}\" is said once, for the file")
            batch = {**batch, **shared}
        requests.append(check_request(batch, root, f"batch {number}: "))
    if requests[0]["measuresOfGatehouse"]:
        asks = [(request["promptVersion"], request["snapshotId"], request["runs"], [card["name"] for card in request["cards"]])
                for request in requests]
        if any(ask != asks[0] for ask in asks):
            raise SystemExit("ops/evaluation.json: A file that measures Gatehouse asks for the same thing in every batch: "
                             "the same prompt, snapshot, cards and number of runs.")
    return requests


def load_request(path, root=ROOT):
    with open(path, encoding="utf-8") as handle:
        return check_request(json.load(handle), root)


def check_request(request, root=ROOT, where=""):
    def stop(message):
        raise SystemExit(f"ops/evaluation.json: {where}{message}")

    if not isinstance(request, dict):
        stop("a batch must be a JSON object")

    prompt = request.get("promptVersion")
    if not isinstance(prompt, str) or not PROMPT.match(prompt):
        stop("\"promptVersion\" must name a prompt file under prompts/, without the .md")
    if not (Path(root) / "prompts" / f"{prompt}.md").is_file():
        stop(f"there is no prompts/{prompt}.md in the repository")
    snapshot = request.get("snapshotId")
    if not isinstance(snapshot, str) or not SNAPSHOT.match(snapshot):
        stop("\"snapshotId\" must be snap- and 16 hexadecimal characters")
    # A batch may name the judge its runs are asked of: a deployment the operator named in the
    # configuration of the hub, for example one that processes in Canada. Left out, the runs
    # are of the judge the hub serves with. A name that is no name never falls back to it:
    # where a prompt is processed is the reason a judge is named.
    judge = request.get("judge")
    if "judge" in request and (not isinstance(judge, str) or not JUDGE.match(judge)):
        stop("\"judge\" must be the name of a judge the hub is configured with: lower case letters, digits and hyphens, "
             "at most 32. Leave it out for the judge the hub serves with")
    runs = request.get("runs", 1)
    if not isinstance(runs, int) or isinstance(runs, bool) or not 1 <= runs <= MAX_RUNS:
        stop(f"\"runs\" must be a whole number from 1 to {MAX_RUNS}")
    cards = request.get("cards")
    if not isinstance(cards, list) or not cards:
        stop("\"cards\" must list at least one card")
    seen = set()
    checked = []
    for card in cards:
        if not isinstance(card, dict):
            stop("each card must be a JSON object")
        entry = card.get("entry")
        if entry is not None:
            # A register entry that is not on the board: the hub reads it from its own files.
            if "workItemId" in card:
                stop(f"card {entry}: a card names a work item or a register entry, not both")
            if not isinstance(entry, str) or not STEM.match(entry) or len(entry) > MAX_ENTRY:
                stop(f"\"entry\" must name a register entry, without the .json, in at most {MAX_ENTRY} characters")
            if card.get("expected", entry) != entry:
                stop(f"card {entry}: an entry is graded against its own answers; leave \"expected\" out")
            work_item, stem, name = 0, entry, entry
        else:
            work_item = card.get("workItemId")
            if not isinstance(work_item, int) or isinstance(work_item, bool) or work_item <= 0:
                stop("each card needs \"workItemId\", a whole number above 0, or \"entry\", a register entry that is not on the board")
            stem, name = card.get("expected"), str(work_item)
            if not isinstance(stem, str) or not STEM.match(stem):
                stop(f"card {work_item}: \"expected\" must name a register entry, without the .json")
        if name in seen:
            stop(f"{'work item' if entry is None else 'entry'} {name} is listed twice")
        seen.add(name)
        may_stop = card.get("mayBeStoppedByTheScan", False)
        if not isinstance(may_stop, bool):
            stop(f"card {name}: \"mayBeStoppedByTheScan\" must be true or false")
        # A card is graded by instrument, by clause, or both. One with neither is run only when
        # it is an entry on the list of those kept without answers: its runs are then held
        # against each other and against nothing else, which takes two runs.
        if not has_answers(root, stem):
            if entry is None or entry not in without_answers(root):
                stop(f"card {name}: there is no ground truth for it, neither register/expected/{stem}.md "
                     f"nor register/expected/by-clause/{stem}.md, and it is not on the list of entries kept without answers "
                     f"({WITHOUT_ANSWERS.as_posix()})")
            if runs < 2:
                stop(f"card {name}: an entry without answers is run to see how far its runs agree, which takes \"runs\" of 2 or more")
        if entry_file(root, stem) is None:
            stop(f"card {name}: there is no register/{stem}.json" + ("" if entry is None else f" and no register/off-board/{stem}.json"))
        checked.append({"workItemId": work_item, "expected": stem, "entry": entry, "name": name, "mayBeStoppedByTheScan": may_stop})
    phase = "whole"
    if "phase" in request:
        phase = request["phase"]
        if not isinstance(phase, str) or phase not in PHASES:
            stop("\"phase\" must be \"ask\" or \"read\". Leave it out for a batch that is asked for and read in one run")
    asked = request.get("asked")
    if phase != "read":
        if "asked" in request:
            stop("\"asked\" is for a read: it names the runs an earlier request asked for")
    else:
        if not isinstance(asked, dict) or sorted(asked) != ["batch", "runs"]:
            stop("a read names what was asked: \"asked\" holds \"batch\" and \"runs\", as the line READ-WITH of the ask printed them")
        if not isinstance(asked["batch"], str) or not BATCH.match(asked["batch"]):
            stop("\"asked\": the name of the batch is the one the ask printed, like ops-43036528656.1 or ops-43036528656.1-2")
        wanted = [f"{card['name']}/{number}" for card in checked for number in range(1, runs + 1)]
        named = asked["runs"]
        missing = [] if not isinstance(named, dict) else [key for key in wanted if key not in named]
        other = [] if not isinstance(named, dict) else sorted(key for key in named if key not in wanted)
        if not isinstance(named, dict) or missing or other:
            stop("\"asked\" must name one run for each card and number of the batch."
                 + (f" Missing: {', '.join(missing)}." if missing else "")
                 + (f" Not of the batch: {', '.join(other)}." if other else ""))
        for key in wanted:
            if not isinstance(named[key], str) or not RUN_ID.match(named[key]):
                stop(f"\"asked\": {key} is not the id of a run, which is run- and 16 hexadecimal characters")
        if len(set(named.values())) != len(named):
            stop("\"asked\" names one run twice")
        asked = {"batch": asked["batch"], "runs": {key: named[key] for key in wanted}}
    # A read finds runs that have ended, so it waits two minutes and not ninety.
    timeout = request.get("timeoutMinutes", 2 if phase == "read" else 90)
    if not isinstance(timeout, int) or isinstance(timeout, bool) or not 1 <= timeout <= 300:
        stop("\"timeoutMinutes\" must be a whole number from 1 to 300")
    for flag in ("mustPass", "evidenceInLog", "measuresOfGatehouse"):
        if not isinstance(request.get(flag, False), bool):
            stop(f"\"{flag}\" must be true or false")
    if request.get("measuresOfGatehouse", False) and judge is not None:
        stop("a file that measures Gatehouse names no judge: the measures on its own card are the ones of the judge it serves with")
    if not str(request.get("reason", "")).strip():
        stop("\"reason\" says why this batch is asked for; it cannot be empty")

    return {
        "promptVersion": prompt,
        "snapshotId": snapshot,
        "runs": runs,
        "cards": checked,
        "mustPass": request.get("mustPass", False),
        "evidenceInLog": request.get("evidenceInLog", False),
        "timeoutMinutes": timeout,
        "phase": phase,
        "asked": asked,
        "measuresOfGatehouse": request.get("measuresOfGatehouse", False),
        "judge": judge,
    }


def batch_name(environment=None, number=None):
    """A name no earlier batch had. A label already used is a replay and the hub adds nothing,
    so every batch needs its own: the workflow run and its attempt, and the number of the batch
    when the file asks for several."""
    environment = os.environ if environment is None else environment
    run_id = environment.get("GITHUB_RUN_ID")
    name = (f"ops-{run_id}.{environment.get('GITHUB_RUN_ATTEMPT', '1')}" if run_id
            else "local-" + time.strftime("%Y%m%dT%H%M%SZ", time.gmtime()))
    return name if number is None else f"{name}-{number}"


def caller(environment=None):
    """Who the script says it is at a door: the workflow and its run, or a script run by hand.
    A read door keeps this note with the read on the timeline of the work item. It is a note,
    not a proven identity, and it is never a key."""
    environment = os.environ if environment is None else environment
    run = environment.get("GITHUB_RUN_ID")
    note = f"{environment.get('GITHUB_WORKFLOW') or 'a'} workflow, run {run}" if run else "a script run by hand"
    # A header holds plain signs only, and the door keeps 120 of them.
    return "".join(sign for sign in note if " " <= sign <= "~")[:120]


def call(method, url, key, body=None, timeout=60, sign_in=True):
    """One call to a door, with its key. When the door asks for a sign in with Microsoft Entra
    ID, the call carries a token beside the key (ops/door_sign_in.py). Without sign_in it
    carries the key alone: that is how a read shows that the door refuses such a call."""
    data = None if body is None else json.dumps(body).encode("utf-8")
    headers = {"x-functions-key": key, "X-Gatehouse-Caller": caller(), **(door_sign_in.headers() if sign_in else {})}
    if data is not None:
        headers["Content-Type"] = "application/json"
    request = urllib.request.Request(url, data=data, method=method, headers=headers)
    try:
        with urllib.request.urlopen(request, timeout=timeout) as response:
            return response.status, response.read().decode("utf-8", "replace")
    except urllib.error.HTTPError as error:
        return error.code, error.read().decode("utf-8", "replace")
    except (urllib.error.URLError, TimeoutError) as error:
        return 0, f"no answer: {error}"


RETRY_ON = (0, 500, 502, 503, 504)


def patient(call, method, url, key, body=None, sleep=time.sleep, tries=3, pause=10):
    """One call, tried again when the door did not answer or answered with a server error. Safe
    for both doors: the same request for a run is the same event and the same run, and a read
    changes nothing."""
    status, text = call(method, url, key, body)
    for _ in range(tries - 1):
        if status not in RETRY_ON:
            break
        sleep(pause)
        status, text = call(method, url, key, body)
    return status, text


def ask_for_runs(request, batch, host, ask_key, call, say, requested_by, sleep=time.sleep):
    """Asks for every run of the batch. Returns the runs, or None when a request was refused."""
    runs = []
    for card in request["cards"]:
        for number in range(1, request["runs"] + 1):
            label = f"{batch}/{card['name']}/{number}"
            status, body = patient(call, "POST", f"https://{host}/api/evaluations", ask_key, {
                **({"workItemId": card["workItemId"]} if card["entry"] is None else {"entry": card["entry"]}),
                "promptVersion": request["promptVersion"],
                "snapshotId": request["snapshotId"],
                "label": label,
                "requestedBy": requested_by,
                **({} if request.get("judge") is None else {"judge": request["judge"]}),
            }, sleep=sleep)
            if status != 202:
                say(f"STOP: the request for {label} was answered HTTP {status}: {body[:500]}")
                return None
            run_id = json.loads(body)["runId"]
            say(f"asked: card {card['name']} run {number} is {run_id} ({label})")
            runs.append({"workItemId": card["workItemId"], "name": card["name"], "expected": card["expected"], "number": number,
                         "label": label, "runId": run_id, "state": "not started", "findings": 0, "stopped": None,
                         "record": None, "mayStop": card["mayBeStoppedByTheScan"]})
    return runs


def refresh(run, host, read_key, call):
    status, body = call("GET", f"https://{host}/api/runs/{run['workItemId']}/{run['runId']}", read_key)
    if status == 404:
        return  # the hub has not taken the event yet
    if status != 200:
        run["state"] = f"read answered HTTP {status}"
        return
    record = json.loads(body)
    run["record"] = record
    run["state"] = record.get("state", "?")
    run["findings"] = len(record.get("findings") or [])
    run["stopped"] = (record.get("evaluation") or {}).get("stopped")


def wait_for_runs(runs, host, read_key, call, say, timeout_seconds, poll_seconds=30, sleep=time.sleep, clock=time.monotonic):
    """Polls until every run has ended or the time is up. Says a line only when something moved."""
    started = clock()
    last = None
    while True:
        for run in runs:
            if run["state"] not in ENDED:
                refresh(run, host, read_key, call)
        now = " | ".join(f"{run['name']}/{run['number']} {run['state']} {run['findings']}" for run in runs)
        if now != last:
            say(f"[{int(clock() - started)}s] {now}")
            last = now
        if all(run["state"] in ENDED for run in runs):
            return True
        if clock() - started >= timeout_seconds:
            return False
        sleep(poll_seconds)


def result_counts(findings):
    counts = {}
    for finding in findings:
        counts[finding.get("result", "?")] = counts.get(finding.get("result", "?"), 0) + 1
    return ", ".join(f"{word} {counts[word]}" for word in sorted(counts))


def agreement(first, second):
    """How far two runs of one card agree, requirement by requirement."""
    one = {finding["requirementId"]: finding for finding in first.get("findings") or []}
    two = {finding["requirementId"]: finding for finding in second.get("findings") or []}
    common = sorted(set(one) & set(two))
    same_result = [key for key in common if one[key].get("result") == two[key].get("result")]
    same_both = [key for key in same_result if one[key].get("confidence") == two[key].get("confidence")]
    differ = [(key, one[key].get("result"), two[key].get("result")) for key in common if key not in set(same_result)]
    return {
        "common": len(common),
        "onlyFirst": len(set(one) - set(two)),
        "onlySecond": len(set(two) - set(one)),
        "sameResult": len(same_result),
        "sameResultAndConfidence": len(same_both),
        "differ": differ,
    }


def unanimity(evidences):
    """How far all runs of one card agree: the requirements every run judged, and those of
    them on which every run gives the same result."""
    by_run = [{finding["requirementId"]: finding.get("result") for finding in evidence.get("findings") or []}
              for evidence in evidences]
    everywhere = set(by_run[0]).intersection(*by_run[1:]) if by_run else set()
    anywhere = set().union(*by_run)
    differ = [(key, [run[key] for run in by_run]) for key in sorted(everywhere) if len({run[key] for run in by_run}) > 1]
    return {"common": len(everywhere), "same": len(everywhere) - len(differ), "onlySome": len(anywhere - everywhere), "differ": differ}


def percent(part, whole):
    return "n/a" if whole == 0 else f"{100.0 * part / whole:.1f}%"


def of_judge(name):
    """How a line names the judge of a run: by its name, or as the one the hub serves with."""
    return "the judge the hub serves with" if name is None else f"the judge {name}"


def stopped_by_the_scan(item):
    """True when the run ended because the scan of the hub flagged a text, before any call to the model."""
    return item["state"] == "Failed" and isinstance(item["stopped"], str) and item["stopped"].startswith(STOPPED_BY_THE_SCAN)


def files_line(evidence):
    """What a run did with the files the judge was given, or None for a run of a prompt that
    reads no file. For each source, the findings that quote it: the registration, then each
    file. A finding can quote two sources and is then counted for each."""
    files = evidence.get("filesRead")
    if files is None:
        return None
    if not files:
        return "the prompt reads files and the judge was given none"
    findings = evidence.get("findings") or []
    counts = {}
    for finding in findings:
        for source in finding.get("quotedFrom") or []:
            counts[source] = counts.get(source, 0) + 1
    quoting_a_file = sum(1 for finding in findings if any(source in files for source in finding.get("quotedFrom") or []))
    in_no_source = sum(1 for finding in findings if (finding.get("evidence") or "").strip() and not finding.get("quotedFrom"))
    order = ["the registration"] + list(files)
    said = ", ".join(f"{source} {counts.get(source, 0)}" for source in order)
    other = sorted(set(counts) - set(order))
    return (f"the judge was given {len(files)} file(s): {', '.join(files)} | findings that quote a file: {quoting_a_file} of {len(findings)} | "
            f"by source: {said}" + (f" | a source that is not of this run: {', '.join(other)}" if other else "")
            + f" | findings whose evidence is in no source: {in_no_source}")


def quotes_line(evidence):
    """How many quoted passages of a run are the words of no source, as the hub worked it out
    (finding F32; the interface from version 0.14.0), or None for a run of a hub from before:
    not of the registration, not of a file that was read, not of the requirement. The hub
    lowers no finding for it. The line lets two batches be held side by side: a judge that
    retells where it should quote shows here."""
    findings = evidence.get("findings") or []
    said = [finding.get("notWordForWord") for finding in findings if finding.get("notWordForWord") is not None]
    if not said:
        return None
    passages = sum(len(passage) for passage in said)
    return (f"quoted passages that are the words of no source: {passages} in "
            f"{sum(1 for passage in said if passage)} of {len(findings)} finding(s)")


def print_file(label, text, say):
    packed = base64.b64encode(gzip.compress(text.encode("utf-8"), mtime=0)).decode("ascii")
    say(f"EVIDENCE-BEGIN {label} gzip+base64 {len(packed)}")
    for start in range(0, len(packed), LOG_LINE):
        say(packed[start:start + LOG_LINE])
    say(f"EVIDENCE-END {label}")


def asked_runs(request):
    """The runs of a read: the ones an earlier request asked for, under the labels it gave them."""
    batch = request["asked"]["batch"]
    return [{"workItemId": card["workItemId"], "name": card["name"], "expected": card["expected"], "number": number,
             "label": f"{batch}/{card['name']}/{number}", "runId": request["asked"]["runs"][f"{card['name']}/{number}"],
             "state": "not started", "findings": 0, "stopped": None, "record": None, "mayStop": card["mayBeStoppedByTheScan"]}
            for card in request["cards"] for number in range(1, request["runs"] + 1)]


def run(request, host, ask_key, read_key, call=call, say=print, sleep=time.sleep, clock=time.monotonic,
        environment=None, root=ROOT, out_folder=None, number=None, collect=None):
    what = (f"prompt {request['promptVersion']} at snapshot {request['snapshotId']}, "
            f"{len(request['cards'])} card(s), {request['runs']} run(s) each"
            + ("" if request.get("judge") is None else f", asked of the judge {request['judge']}"))
    if request["phase"] == "read":
        batch = request["asked"]["batch"]
        say(f"batch {batch}, asked for before and read now: {what}")
        runs = asked_runs(request)
    else:
        batch = batch_name(environment, number)
        say(f"batch {batch}: {what}")
        runs = ask_for_runs(request, batch, host, ask_key, call, say, requested_by=f"ops workflow, {batch}", sleep=sleep)
        if runs is None:
            return 1
        if request["phase"] == "ask":
            say("READ-WITH " + json.dumps({"batch": batch, "runs": {f"{item['name']}/{item['number']}": item["runId"] for item in runs}}))
            say(f"done: {len(runs)} run(s) asked for. Nothing was waited for. Read them with a request that says "
                "\"phase\": \"read\" and holds the line READ-WITH as \"asked\".")
            return 0

    ended = wait_for_runs(runs, host, read_key, call, say, request["timeoutMinutes"] * 60, sleep=sleep, clock=clock)
    problems = []
    if not ended:
        problems.append("the time was up before every run ended: "
                        + ", ".join(f"{r['label']} is {r['state']}" for r in runs if r["state"] not in ENDED))

    evidence_of = {}
    passed = {}
    by_clause = {}
    not_graded = set()
    scanned = set()
    for item in runs:
        if item["state"] not in ENDED:
            continue
        if request["phase"] == "read":
            # The id came from a line a person copied. The record says what it was asked for as.
            label = ((item["record"] or {}).get("evaluation") or {}).get("label")
            if label != item["label"]:
                problems.append(f"{item['label']}: the record {item['runId']} was asked for as {label}. "
                                "It is not this run of the batch, and it was not graded")
                continue
        # The judge the record names is the judge the request names, or none in both. A run of
        # another judge is never graded as this one: its error is the error of another model.
        recorded = ((item["record"] or {}).get("evaluation") or {}).get("judge")
        if recorded != request.get("judge"):
            problems.append(f"{item['label']}: the record says the run was asked of {of_judge(recorded)}, "
                            f"and the request says {of_judge(request.get('judge'))}. It was not graded")
            continue
        if item["state"] == "Failed":
            # The scan of the hub may end a run of a card that says so, and no other.
            if item["mayStop"] and stopped_by_the_scan(item):
                scanned.add(item["label"])
            else:
                problems.append(f"{item['label']} ended as Failed: {item['stopped'] or 'no reason on the record'}")
            continue
        status, body = patient(
            call, "GET", f"https://{host}/api/runs/{item['workItemId']}/{item['runId']}?evidence=true", read_key, sleep=sleep)
        if status != 200:
            problems.append(f"{item['label']}: the evidence file was answered HTTP {status}: {body[:300]}")
            continue
        evidence = json.loads(body)
        evidence_of[item["label"]] = evidence
        if out_folder is not None:
            Path(out_folder).mkdir(parents=True, exist_ok=True)
            (Path(out_folder) / f"{item['runId']}.json").write_text(body, encoding="utf-8")

        if request["phase"] == "read" and (evidence.get("promptVersion"), evidence.get("snapshotId")) != (
                request["promptVersion"], request["snapshotId"]):
            problems.append(f"{item['label']}: the run was made on {evidence.get('promptVersion')} at {evidence.get('snapshotId')}, "
                            f"and the request says {request['promptVersion']} at {request['snapshotId']}. It was not graded")
            continue

        expected_title = json.loads(entry_file(root, item["expected"]).read_text(encoding="utf-8"))["title"]
        actual_title = (evidence.get("registration") or {}).get("title")
        if actual_title != expected_title:
            problems.append(f"{item['label']}: card {item['name']} is \"{actual_title}\", but "
                            f"the register entry {item['expected']} is \"{expected_title}\"; it was not graded")
            continue

        say("")
        say(f"GRADE-BEGIN {item['label']} {item['runId']}")
        by_instrument = Path(root) / "register" / "expected" / f"{item['expected']}.md"
        if by_instrument.is_file():
            rows = grade_assessment.load_expected(by_instrument)
            passed[item["label"]] = grade_assessment.grade(evidence, rows, item["expected"], say=say)
            say("")
        clauses = Path(root) / "register" / "expected" / "by-clause" / f"{item['expected']}.md"
        if clauses.is_file():
            by_clause[item["label"]] = grade_by_clause.grade(evidence, grade_by_clause.load_truth(clauses), say=say)
        if not by_instrument.is_file() and not clauses.is_file():
            not_graded.add(item["label"])
            say(f"not graded: {item['expected']} is kept without answers. Its runs are held against each other only.")
        say(f"GRADE-END {item['label']}")
        if request["evidenceInLog"]:
            print_file(item["label"], body, say)

    say("")
    say("SUMMARY")
    say(f"batch {batch} | prompt {request['promptVersion']} | snapshot {request['snapshotId']}")
    if request.get("judge") is not None:
        # The deployment that judged, as each evidence file names it. One name for every run,
        # or the lines below would be of two models.
        models = sorted({str(evidence.get("model")) for evidence in evidence_of.values()})
        say(f"asked of the judge {request['judge']} | judged by the deployment: {', '.join(models) or 'no run was read'}")
        if len(models) > 1:
            problems.append(f"the runs of the judge {request['judge']} name {len(models)} deployments: {', '.join(models)}")
    for item in runs:
        evidence = evidence_of.get(item["label"])
        usage = (evidence or {}).get("usage") or {}
        line = f"card {item['name']} run {item['number']} | {item['runId']} | {item['state']}"
        if evidence is not None:
            line += (f" | revision {evidence.get('revision')} | {len(evidence.get('findings') or [])} findings: "
                     f"{result_counts(evidence.get('findings') or [])} | {usage.get('calls', 0)} calls, "
                     f"{usage.get('inputTokens', 0)} in, {usage.get('outputTokens', 0)} out")
            # The part of the output the model spent reasoning before it answered. Shown when
            # the run reports it: zero says the model did not reason.
            if "reasoningTokens" in usage:
                line += f" ({usage['reasoningTokens']} reasoning)"
            if item["label"] in passed:
                line += " | grade " + ("PASS" if passed[item["label"]] else "FAIL")
            if item["label"] in by_clause:
                line += " | by clause " + ("PASS" if by_clause[item["label"]]["passed"] else "FAIL")
            if item["label"] in not_graded:
                line += " | not graded: kept without answers"
        elif item["stopped"]:
            line += f" | {item['stopped']}"
            if item["label"] in scanned:
                line += " | stopped by the scan before any call to the model, which the request accepts for this card"
        say(line)

    for card in request["cards"]:
        of_card = [evidence_of[item["label"]] for item in runs
                   if item["name"] == card["name"] and item["label"] in evidence_of]
        for first in range(len(of_card)):
            for second in range(first + 1, len(of_card)):
                result = agreement(of_card[first], of_card[second])
                say(f"card {card['name']} runs {first + 1} and {second + 1} agree on the result for "
                    f"{result['sameResult']} of {result['common']} requirements ({percent(result['sameResult'], result['common'])}), "
                    f"on result and confidence for {result['sameResultAndConfidence']} "
                    f"({percent(result['sameResultAndConfidence'], result['common'])})")
                for key, one, two in result["differ"][:40]:
                    say(f"  differs: {key}: {one} / {two}")
                if len(result["differ"]) > 40:
                    say(f"  and {len(result['differ']) - 40} more")

    # All runs of a card together: a requirement counts when every run gives the same result.
    # This number needs no answers, so it is also there for an entry kept without them.
    together = []
    for card in request["cards"]:
        of_card = [evidence_of[item["label"]] for item in runs
                   if item["name"] == card["name"] and item["label"] in evidence_of]
        if len(of_card) >= 2:
            together.append((card["name"], len(of_card), unanimity(of_card)))
    if together:
        say("")
        say("AGREEMENT")
        for name, count, one in together:
            say(f"card {name} | {count} runs | the same result in every run on {one['same']} of {one['common']} requirements "
                f"({percent(one['same'], one['common'])})"
                + ("" if not one["onlySome"] else f" | judged in some runs only: {one['onlySome']}"))
            for key, results in one["differ"][:40]:
                say(f"  differs: {key}: {' / '.join(str(result) for result in results)}")
            if len(one["differ"]) > 40:
                say(f"  and {len(one['differ']) - 40} more")
        same = sum(one["same"] for _, _, one in together)
        common = sum(one["common"] for _, _, one in together)
        say(f"all {len(together)} card(s) with two runs or more | the same result in every run on {same} of {common} requirements "
            f"({percent(same, common)})")

    if by_clause:
        say("")
        say("BY CLAUSE")
        for item in runs:
            if item["label"] in by_clause:
                say(f"card {item['name']} run {item['number']} | " + grade_by_clause.one_line(by_clause[item["label"]]))
        whole = grade_by_clause.total(by_clause.values())
        say(f"all {whole['runs']} graded run(s) of the batch | " + grade_by_clause.one_line(whole))
        # The same numbers for each instrument apart: the error on one of them, such as a
        # framework added beside the five, is then a number of its own.
        for line in grade_by_clause.instrument_lines(whole):
            say("by instrument | " + line)
        say("how often each confidence level was right: " + ", ".join(
            f"{level} {right} of {everything} ({percent(right, everything)})"
            for level, (right, everything) in whole["byConfidence"].items()))

    # What each run did with the files the judge was given, for a prompt that reads files.
    with_files = [(item, files_line(evidence_of[item["label"]])) for item in runs if item["label"] in evidence_of]
    with_files = [(item, line) for item, line in with_files if line is not None]
    if any(evidence_of[item["label"]].get("filesRead") for item, _ in with_files) or scanned:
        say("")
        say("FILES")
        for item in runs:
            line = next((line for one, line in with_files if one is item), None)
            if line is not None:
                say(f"card {item['name']} run {item['number']} | {line}")
            elif item["label"] in scanned:
                say(f"card {item['name']} run {item['number']} | the scan stopped the run before the judge was given anything: {item['stopped']}")

    # Which quotes are the words of no source, for a hub that says it on each finding.
    quoting = [(item, quotes_line(evidence_of[item["label"]])) for item in runs if item["label"] in evidence_of]
    quoting = [(item, line) for item, line in quoting if line is not None]
    if quoting:
        say("")
        say("QUOTES")
        for item, line in quoting:
            say(f"card {item['name']} run {item['number']} | {line}")

    if collect is not None:
        whole = grade_by_clause.total(by_clause.values()) if by_clause else None
        collect.append({
            "batch": batch, "promptVersion": request["promptVersion"], "snapshotId": request["snapshotId"],
            "runs": len(by_clause), "graded": whole["graded"] if whole else 0, "wrong": whole["wrong"] if whole else 0,
            "leftOutRuns": sum(1 for one in by_clause.values() if one["leftOut"] > 0),
            "approved": bool(whole and whole["approved"]),
        })

    failed_grades = [label for label, ok in passed.items() if not ok]
    failed_grades += [f"{label} (by clause)" for label, numbers in by_clause.items() if not numbers["passed"]]
    if request["mustPass"] and failed_grades:
        problems.append("the request says mustPass and these grades failed: " + ", ".join(failed_grades))

    if problems:
        for problem in problems:
            say("STOP: " + problem)
        return 1
    say(("done: every run ended as Evaluated" if not scanned else
         f"done: {len(scanned)} run(s) were stopped by the scan, which the request accepts for their card, and every other run ended as Evaluated")
        + ("" if not failed_grades else f"; {len(failed_grades)} grade(s) failed, which the request allows"))
    return 0


def measures_of_gatehouse(batches, today):
    """The results file of Gatehouse's own card, from the batches of one file that were graded
    by clause. The share of wrong findings and the runs that left an instrument out are over
    all the batches. With two batches or more, the third result is the widest gap between
    the shares of two of them."""
    graded = sum(batch["graded"] for batch in batches)
    runs = sum(batch["runs"] for batch in batches)
    results = [
        {"measure": WRONG_FINDINGS, "value": round(100.0 * sum(batch["wrong"] for batch in batches) / graded, 1), "sample": graded},
        {"measure": INSTRUMENTS_LEFT_OUT, "value": sum(batch["leftOutRuns"] for batch in batches), "sample": runs},
    ]
    if len(batches) > 1:
        shares = [100.0 * batch["wrong"] / batch["graded"] for batch in batches]
        results.append({"measure": DIFFERENCE_BETWEEN_BATCHES, "value": round(max(shares) - min(shares), 1), "sample": len(batches)})
    named = batches[0]["batch"] + ("" if len(batches) == 1 else f" and {len(batches) - 1} more")
    answers = "approved" if all(batch["approved"] for batch in batches) else "draft"
    produced = (f"Evaluation batch {named} of the pipeline: {batches[0]['promptVersion']} at {batches[0]['snapshotId']}, "
                f"{runs} run(s) graded by clause against {answers} answers")
    return {"measuredOn": today, "producedBy": produced[:PRODUCED_BY_LENGTH], "results": results}


def write_measures(collected, codes, say, out_folder, today):
    """Prints and keeps the results file of Gatehouse's own card. Nothing is written from a
    batch that stopped, and a batch that cannot give the numbers makes the job red."""
    if any(codes):
        say("MEASURES-FILE: not written, because a batch stopped. The numbers of a batch that stopped are not the numbers of Gatehouse.")
        return 0
    for batch in collected:
        if not batch["runs"] or not batch["graded"]:
            say(f"STOP: the measures of Gatehouse cannot be worked out: no run of batch {batch['batch']} was graded by clause.")
            return 1
    text = json.dumps(measures_of_gatehouse(collected, today), indent=2)
    say(f"MEASURES-FILE-BEGIN {MEASURES_FILE}")
    for line in text.splitlines():
        say(line)
    say("MEASURES-FILE-END")
    say(f"A person attaches {MEASURES_FILE} to the card of Gatehouse. The next assessment of that card holds these numbers against the measures.")
    if out_folder is not None:
        Path(out_folder).mkdir(parents=True, exist_ok=True)
        (Path(out_folder) / MEASURES_FILE).write_text(text + "\n", encoding="utf-8")
    return 0


def run_all(requests, host, ask_key, read_key, say=print, today=None, **options):
    """Every batch of the file, one after the other. The job is red when any batch is: a red
    batch does not stop the ones after it, so one run of the workflow gives every result."""
    collected = []
    if len(requests) == 1:
        codes = [run(requests[0], host, ask_key, read_key, say=say, collect=collected, **options)]
    else:
        codes = []
        for number, request in enumerate(requests, start=1):
            say("")
            say(f"BATCH {number} of {len(requests)}")
            codes.append(run(request, host, ask_key, read_key, say=say, number=number, collect=collected, **options))
        say("")
        say("ALL BATCHES: " + ", ".join(f"batch {number} {'ok' if code == 0 else 'STOP'}" for number, code in enumerate(codes, start=1)))
    code = max(codes)
    if requests[0]["measuresOfGatehouse"] and requests[0]["phase"] != "ask":
        today = today or (lambda: time.strftime("%Y-%m-%d", time.gmtime()))
        code = max(code, write_measures(collected, codes, say, options.get("out_folder"), today()))
    return code


def main(argv=None):
    argv = argv or sys.argv[1:]
    requests = load_requests(argv[0] if argv else "ops/evaluation.json")
    host = os.environ.get("EVALUATION_HOST", "")
    ask_key = os.environ.get("EVALUATION_ASK_KEY", "")
    read_key = os.environ.get("EVALUATION_READ_KEY", "")
    if not host or not ask_key or not read_key:
        raise SystemExit("EVALUATION_HOST, EVALUATION_ASK_KEY and EVALUATION_READ_KEY must be set by the workflow step")
    return run_all(requests, host, ask_key, read_key, out_folder=os.environ.get("EVALUATION_OUT"))


if __name__ == "__main__":
    sys.exit(main())

"""Runs the standards indexer for the ops workflow (.github/workflows/ops.yml).

The request is the file ops/indexer.json, changed by pull request:

    {"action": "dry-run" | "publish", "expect": "snap-...", "reason": "..."}

A dry run fetches, chunks and writes drafts, and prints the report. It also prints the text of
every chunk a publish would add, word for word, with its role and what it is read beside: what
is published is read before it is published, and not a description of the page. When "expect"
is set and the predicted snapshot id differs, or when a chunk has no role, the job fails, so a
surprise is red and not a line in a log.
A publish first does a dry run and publishes only if the predicted snapshot id is the expected
one: a page that changed since the pull request was written stops the publish.
A document the manifest lists as retired has its own line: the day, the reason, what took its
place, and how many requirements of it a publish retires. So nobody publishes a snapshot
without a whole framework and learns it afterwards.

The pipeline also runs a dry run once a day by itself, with --daily and no request file
(essential outcome 1, the word continuous). It is a watch of the official pages: it asks
whether the pages still give what is published. It is red when a document has a text to add,
to retire or to change, so that a person learns on that day that a requirement changed at its
source, and the log holds the new texts word for word. It publishes nothing: a publish stays a
request by pull request.

The Function key comes from the command line of the workflow step as an environment variable
and is never printed. Every line this script prints is safe to keep in a log.
"""
import json
import os
import sys
import urllib.error
import urllib.request
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))

import door_sign_in  # noqa: E402

ACTIONS = ("dry-run", "publish")
DAILY = ("The daily watch of the official pages, started by the schedule of the pipeline. Nobody asked for it by pull request: "
         "it asks whether the pages of the standards still give what is published. It publishes nothing.")


def load_request(path):
    with open(path, encoding="utf-8") as handle:
        request = json.load(handle)
    action = request.get("action")
    if action not in ACTIONS:
        raise SystemExit(f"ops/indexer.json: action must be one of {ACTIONS}, got {action!r}")
    expect = request.get("expect")
    if action == "publish" and not expect:
        raise SystemExit("ops/indexer.json: a publish needs \"expect\", the snapshot id of the dry run it follows")
    if not str(request.get("reason", "")).strip():
        raise SystemExit("ops/indexer.json: \"reason\" says why this run is asked for; it cannot be empty")
    return action, expect


def call(host, key, publish, timeout=900):
    url = f"https://{host}/api/index-standards" + ("?publish=true" if publish else "")
    # When the door asks for a sign in with Microsoft Entra ID, the call carries a token beside the key.
    request = urllib.request.Request(url, data=b"", method="POST", headers={"x-functions-key": key, **door_sign_in.headers()})
    try:
        with urllib.request.urlopen(request, timeout=timeout) as response:
            return response.status, response.read().decode("utf-8", "replace")
    except urllib.error.HTTPError as error:
        return error.code, error.read().decode("utf-8", "replace")


def summary(report):
    lines = [f"PredictedSnapshotId {report['PredictedSnapshotId']} | SnapshotId {report.get('SnapshotId')} | total {report['TotalChunks']}"]
    for document in report["Documents"]:
        if document.get("RetiredOn"):
            lines.append(retired_line(document))
            continue
        roles = document.get("Roles") or {}
        lines.append(
            f"{document['Name']} | skipped {document['Skipped']} | chunks {document['Chunks']} | written {document['Written']} "
            f"| new {len(document['NewIds'])} | retire {len(document['RetireIds'])} | changed {len(document['ChangedIds'])}"
            + (" | roles " + ", ".join(f"{role} {count}" for role, count in sorted(roles.items())) if roles else "")
            + (f" | without a role {len(document['Unassigned'])}" if document.get("Unassigned") else "")
            + (f" | roles without a chunk {len(document['Orphans'])}" if document.get("Orphans") else ""))
    return lines


def retired_line(document):
    """The line of a document the manifest lists as retired: nothing of it is fetched or produced."""
    still = len(document["RetireIds"])
    return (
        f"{document['Name']} | RETIRED on {document['RetiredOn']}"
        + (f" | a publish retires all {still} requirement(s) of it that are published" if still
           else " | nothing of it is published")
        + (f" | replaced by {document['ReplacedBy']}" if document.get("ReplacedBy") else "")
        + f" | why: {document.get('RetiredWhy')}")


def texts(report):
    """The text of every chunk a publish would add, as lines a person reads."""
    lines = []
    for document in report["Documents"]:
        for chunk in document.get("NewTexts") or []:
            beside = chunk.get("AttachTo") or []
            lines.append(f"TEXT {chunk['Id']}")
            lines.append(f"  title: {chunk['Title']}")
            lines.append(f"  role: {chunk.get('Role') or 'none'}" + (f", read beside {', '.join(beside)}" if beside else ""))
            lines.extend(f"  | {line}" for line in chunk["Body"].split("\n"))
    return lines


def without_texts(report):
    """The report as it is printed between the markers: the texts are printed as text above it."""
    return {**report, "Documents": [{name: value for name, value in document.items() if name != "NewTexts"}
                                    for document in report["Documents"]]}


def check(action, expect, report):
    """The reasons to stop, as text. Empty means the report is what was asked for."""
    problems = []
    without_role = [f"{document['Name']}: {', '.join(document['Unassigned'][:10])}"
                    for document in report["Documents"] if document.get("Unassigned")]
    if without_role:
        problems.append("a role file must name every chunk; without a role: " + "; ".join(without_role))
    if expect and report["PredictedSnapshotId"] != expect:
        problems.append(f"the pages now give {report['PredictedSnapshotId']}, the request expects {expect}")
    if action == "publish" and report.get("SnapshotId") is not None and report["SnapshotId"] != expect:
        problems.append(f"the publish saved {report['SnapshotId']}, the request expects {expect}")
    return problems


def moved(report):
    """The documents whose pages no longer give what is published, each as a line: what a publish
    would add, retire and change. A document the manifest retired, with requirements that are
    still published, is one of them: its publish has not followed."""
    lines = []
    for document in report["Documents"]:
        new, gone, changed = len(document["NewIds"]), len(document["RetireIds"]), len(document["ChangedIds"])
        if not (new or gone or changed):
            continue
        if document.get("RetiredOn"):
            lines.append(f"{document['Name']}: the manifest retired it on {document['RetiredOn']}, and {gone} requirement(s) of it are still published")
        else:
            lines.append(f"{document['Name']}: {new} to add, {gone} to retire, {changed} of them changed")
    return lines


def run(action, expect, host, key, say=print, daily=False):
    if daily:
        say(f"reason: {DAILY}")
    status, body = call(host, key, publish=False)
    if status != 200:
        say(f"dry run: HTTP {status}")
        say(body[:4000])
        return 1
    report = json.loads(body)
    say("dry run:")
    for line in summary(report):
        say("  " + line)
    shown = texts(report)
    say(f"TEXTS-BEGIN: what a publish would add, {sum(1 for line in shown if line.startswith('TEXT '))} chunk(s)")
    for line in shown:
        say(line)
    say("TEXTS-END")
    say("REPORT-BEGIN")
    say(json.dumps(without_texts(report), ensure_ascii=False))
    say("REPORT-END")
    problems = check("dry-run", expect, report)
    if problems:
        say("STOP: " + "; ".join(problems))
        return 1
    if daily:
        # The watch is a dry run and stays one. A red run is how a person learns that a
        # requirement changed at its source: a publish is asked for by pull request.
        differs = moved(report)
        if differs:
            say("DAILY: the official pages no longer give what is published. " + "; ".join(differs) + ". "
                "The texts a publish would add are printed above, word for word. Nothing was published. "
                "To publish, ask for a dry run and then a publish by pull request (ops/indexer.json).")
            return 1
        say(f"DAILY: the official pages give what is published: {report['TotalChunks']} chunks, snapshot {report['PredictedSnapshotId']}. "
            "No requirement changed at its source.")
        return 0
    if action == "dry-run":
        return 0

    status, body = call(host, key, publish=True)
    if status != 200:
        say(f"publish: HTTP {status}")
        say(body[:2000])
        return 1
    published = json.loads(body)
    say("publish:")
    for line in summary(published):
        say("  " + line)
    problems = check("publish", expect, published)
    if published.get("SnapshotId") is None:
        problems.append("the publish answered without a snapshot id")
    if problems:
        say("STOP: " + "; ".join(problems))
        return 1
    say(f"published snapshot {published['SnapshotId']}")
    return 0


def main(argv=None):
    argv = argv or sys.argv[1:]
    daily = bool(argv) and argv[0] == "--daily"
    if daily and len(argv) > 1:
        raise SystemExit("--daily takes no request file: the watch is a dry run with nothing expected")
    action, expect = ("dry-run", None) if daily else load_request(argv[0] if argv else "ops/indexer.json")
    host = os.environ.get("INDEXER_HOST", "")
    key = os.environ.get("INDEXER_KEY", "")
    if not host or not key:
        raise SystemExit("INDEXER_HOST and INDEXER_KEY must be set by the workflow step")
    return run(action, expect, host, key, daily=daily)


if __name__ == "__main__":
    sys.exit(main())

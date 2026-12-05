"""Reads the latest assessment of systems through the read door, for the read workflow
(.github/workflows/read.yml).

The request is the file ops/read.json, changed by pull request:

    {
      "systems": [
        {"workItemId": 4},
        {"workItemId": 5, "approved": true, "expectState": "Approved"},
        {"workItemId": 3, "revision": 23, "promptVersion": "assessment-v11", "expectState": "Superseded"},
        {"workItemId": 6, "expectFilesRead": 1},
        {"workItemId": 7, "expectWordsOf": {"review.pdf": "study-room-booking-suspender-with-files/review-of-suspensions-2026-third-quarter.md"}}
      ],
      "full": false,
      "reason": "..."
    }

For each system it asks the door GET /api/systems/{workItemId}/assessment: the newest run of
that work item that is not an evaluation run, as the hub stored it (docs/Gatehouse_architecture.md,
section 10). With
"approved" it asks for the newest one a person approved. It prints what the record holds: the
run, its state, the prompt and the snapshot, the findings by result, the scope decisions, the
files a person attached to the card (each with its hash, who attached it and where the hub
keeps its copy, and from assessment-v15 on whether the judge read it as evidence or why not),
the findings that quote a file, the quotes that are the words of no source (from version
0.14.0 of the interface), the attestations among them (each with who attests and whether
it counts),
the measures of the organization as the run held them against the results
files of the card, the Finding work items, the decision of the reviewer with each finding the
reviewer gave another result, and where the evidence file is. With "full" it prints the record
whole, each person by name alone: an id of a person or of an identity is never printed.

Each record is also held against the published interface (interfaces/openapi.json, the schema
RunRecord), and the read says whether the record is what the interface says it is. So every
read of the live prototype is a check of the document another system would build on
(essential outcome 2C).

A system entry that gives "revision" and "promptVersion" asks for another run than the latest:
the assessment of that card that was started at that revision with that prompt version. The
hub makes the id of a run from the work item, the revision, the phase and the prompt version,
so a reader that knows them asks the door of one run, GET /api/runs/{workItemId}/{runId},
with the key of that door. That is how a run is read that was replaced or that ended in front
of nobody: on 12 November 2026 a card was sent twice within four minutes, and the older of its
two runs was not the latest assessment and could not be read.

This is how the pipeline reads what the live prototype holds, the way another system would
(essential outcome 2A). It changes nothing: the doors only read.

Before it reads, it knocks once with no key at all, the way a caller the organization gave no
key would, and says what the door answered. The door must refuse that call (essential outcome
3): the job is red when the door answers it. When the door asks for a sign in with Microsoft
Entra ID (ops/door_sign_in.py), the read knocks a second time, with the key and without a
token, the way a caller would who holds a key that leaked. The door must refuse that call
too. Then it reads, with the key and a token.

A request can say that the caller is not on the list of callers of the door, with
"expectNotOnTheList": true beside one system that is named by its work item id alone. That is
how it is shown that a door with a sign in holds a caller against its list, and that a list
with nobody on it lets nobody in (docs/data-control-design.md, decision 19, step 5). The read
then asks the door twice, with the same key: without a token, and with the token of the
caller. The job is green only when the door answers 401 to the first and 403 to the second,
and nothing is read. It is red when the door asks for no sign in.

A system without such an assessment is said and is not a failure, unless the request gives
"expectState" for it: then the job is red when nothing is on record or the state is another
one. With "expectFilesRead" the job is red when the judge of that run read another number of
the files of the card as evidence than the request says, or when the run is of a prompt that
reads no file. The job is also red when the door answers anything but 200 or 404, and when a
record differs from the published interface.

With "expectWordsOf" the read also asks the same door for the evidence file of the run
(?evidence=true). From version 0.16.0 of the interface the evidence file keeps the text of
each file the judge was given, and for a Word file or a PDF that is the text the hub took
out of it. For each file of the card that the request names, the read holds the words of that
text against the words of a file of a register entry, named as "<entry>/<file>". That is how
it is shown on the live prototype that what the judge was given of a document is the
document: the job is red when the evidence file keeps no text of the file, when the length
or the hash it gives is not the one of the text it keeps, or when a word differs. Of a
difference it prints the place and the two words, and nothing else of the text.

The Function keys come from the workflow step as environment variables and are never
printed. The systems of this board are invented, so their records may be in a log. A record
holds the name of the person who decided, never an email.
"""
import hashlib
import json
import os
import re
import sys
import urllib.error
import urllib.request
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))

import door_sign_in  # noqa: E402
import interface_check  # noqa: E402
from run_evaluation import call, patient  # noqa: E402

RESULTS = ("met", "partially met", "not met", "not applicable", "unable to determine")
MAX_SYSTEMS = 20
# The phase of the assessment of a system: the trigger rule of the Intake gives it, and the id
# of a run is made from it.
ASSESSMENT_PHASE = 1
PROMPT_VERSION = re.compile(r"^[a-z][a-z0-9-]{0,63}$")
MAX_DIFFERENCES = 12
REFUSED = (401, 403)
REGISTER = Path(__file__).resolve().parents[1] / "register"
# A file of a register entry, as a request names it: the entry, a slash, the name of the file.
ENTRY_FILE = re.compile(r"^([a-z0-9][a-z0-9-]{0,99})/([^/\\]{1,200})$")
MAX_FILES_HELD = 10
# How the hub names a file the judge was given: its name and the start of the hash of its bytes.
FILE_READ = re.compile(r"^file (.+) \(SHA-256 [0-9a-f]{1,64}\)$")


def load_request(path):
    return check_request(json.loads(Path(path).read_text(encoding="utf-8")))


def check_request(request):
    def stop(message):
        raise SystemExit(f"ops/read.json: {message}")

    if not isinstance(request, dict):
        stop("the request must be an object.")
    unknown = sorted(set(request) - {"systems", "full", "reason", "expectNotOnTheList"})
    if unknown:
        stop(f"unknown name(s): {', '.join(unknown)}.")
    if "expectNotOnTheList" in request and not isinstance(request["expectNotOnTheList"], bool):
        stop("\"expectNotOnTheList\" must be true or false: whether the door is expected to refuse this caller "
             "because its identity is not on the list of callers of the door.")
    if not isinstance(request.get("reason"), str) or not request["reason"].strip():
        stop("give a reason: why this read is asked for.")
    if "full" in request and not isinstance(request["full"], bool):
        stop("\"full\" must be true or false.")
    systems = request.get("systems")
    if not isinstance(systems, list) or not systems:
        stop("name at least one system under \"systems\".")
    if len(systems) > MAX_SYSTEMS:
        stop(f"at most {MAX_SYSTEMS} systems in one request.")
    seen = set()
    for system in systems:
        if not isinstance(system, dict):
            stop("each system must be an object with a workItemId.")
        unknown = sorted(set(system) - {"workItemId", "approved", "expectState", "revision", "promptVersion", "expectFilesRead",
                                        "expectWordsOf"})
        if unknown:
            stop(f"unknown name(s) in a system: {', '.join(unknown)}.")
        number = system.get("workItemId")
        if isinstance(number, bool) or not isinstance(number, int) or number <= 0:
            stop("a workItemId must be a whole number above 0.")
        if "approved" in system and not isinstance(system["approved"], bool):
            stop("\"approved\" must be true or false.")
        if "expectState" in system and (not isinstance(system["expectState"], str) or not system["expectState"].strip()):
            stop("\"expectState\" must be the name of a state.")
        if "expectFilesRead" in system and (
                isinstance(system["expectFilesRead"], bool) or not isinstance(system["expectFilesRead"], int) or system["expectFilesRead"] < 0):
            stop("\"expectFilesRead\" must be a whole number from 0 up: how many files of the card the judge read as evidence.")
        if "expectWordsOf" in system:
            words_of = system["expectWordsOf"]
            if not isinstance(words_of, dict) or not 1 <= len(words_of) <= MAX_FILES_HELD or not all(
                    isinstance(name, str) and name.strip() and isinstance(named, str) for name, named in words_of.items()):
                stop(f"\"expectWordsOf\" must name 1 to {MAX_FILES_HELD} files of the card, each with the file of a register entry "
                     "whose words it should hold, as \"<entry>/<file>\".")
            for name, named in words_of.items():
                if register_text(named) is None:
                    stop(f"\"expectWordsOf\" holds {name} against {named}, and the register has no such file of an entry: "
                         "it is named as \"<entry>/<file>\", an entry of register/off-board or of register and a file it carries.")
        if ("revision" in system) != ("promptVersion" in system):
            stop("\"revision\" and \"promptVersion\" come together: the two name the run of a card that was started at that revision.")
        if "revision" in system:
            revision, prompt = system["revision"], system["promptVersion"]
            if isinstance(revision, bool) or not isinstance(revision, int) or revision <= 0:
                stop("a \"revision\" must be a whole number above 0: the revision of the card the run was started at.")
            if not isinstance(prompt, str) or not PROMPT_VERSION.match(prompt):
                stop("a \"promptVersion\" must be the name of a prompt file without its ending, as assessment-v11.")
            if "approved" in system:
                stop("\"approved\" does not go with a revision: a run that is asked for by its revision is that run, approved or not.")
            key = (number, revision, prompt)
        else:
            key = (number, bool(system.get("approved")))
        if key in seen:
            stop(f"work item {number} is asked for twice the same way.")
        seen.add(key)
    if request.get("expectNotOnTheList") and (len(systems) != 1 or set(systems[0]) != {"workItemId"} or "full" in request):
        stop("with \"expectNotOnTheList\" the request names one system by its workItemId alone, and no \"full\": the door is expected "
             "to refuse the caller, so nothing is read and nothing can be expected of a record.")
    return request


def register_text(named, register=None):
    """The text of a file of a register entry, named as "<entry>/<file>". None when the name
    is not of that form, the register has no such entry, or the entry carries no such file."""
    match = ENTRY_FILE.match(named) if isinstance(named, str) else None
    if not match:
        return None
    register = REGISTER if register is None else register
    for folder in (register / "off-board", register):
        path = folder / f"{match.group(1)}.json"
        if path.is_file():
            try:
                files = json.loads(path.read_text(encoding="utf-8")).get("files")
            except (ValueError, AttributeError):
                return None
            for file in files if isinstance(files, list) else []:
                if isinstance(file, dict) and file.get("name") == match.group(2) and isinstance(file.get("text"), str):
                    return file["text"]
            return None
    return None


def words_of(text, of_the_register=False):
    """The words of a text, in their order. A text file writes the sign of a heading, and a
    document shows a heading and does not write the sign: a line of the register loses it."""
    if of_the_register:
        text = "\n".join(re.sub(r"^#{1,6} ", "", line) for line in text.split("\n"))
    return text.split()


def words_as_expected(evidence, expected, say):
    """Holds the text the evidence file keeps of each named file against the file of the
    register it should be the words of. Says one line for each, and returns whether all hold."""
    texts = evidence.get("fileTexts")
    if not isinstance(texts, list):
        say("  FAILED: the evidence file keeps no text of a file. The run is of a prompt that reads no file, or of a hub "
            "from before version 0.16.0 of the interface.")
        return False
    kept = {}
    for one in texts:
        named = FILE_READ.match(one.get("file", "")) if isinstance(one, dict) else None
        if named:
            kept[named.group(1)] = one
    held = True
    for name, register_file in expected.items():
        one = kept.get(name)
        if one is None:
            say(f"  FAILED: the evidence file keeps no text of {name}. It keeps the text of: {', '.join(sorted(kept)) or 'no file'}.")
            held = False
            continue
        text = one.get("text")
        if not isinstance(text, str) or one.get("characters") != len(text) \
                or one.get("sha256") != hashlib.sha256(text.encode("utf-8")).hexdigest():
            say(f"  FAILED: the evidence file gives of {name} another length or another hash than the text it keeps has.")
            held = False
            continue
        got, wanted = words_of(text), words_of(register_text(register_file), of_the_register=True)
        if got == wanted:
            say(f"  the text the judge was given of {name}: {len(text)} characters, {len(got)} words, SHA-256 {one['sha256'][:12]}. "
                f"Word for word the words of {register_file} of the register.")
            continue
        held = False
        same = next((at for at, (left, right) in enumerate(zip(got, wanted)) if left != right), min(len(got), len(wanted)))
        if same < min(len(got), len(wanted)):
            say(f"  FAILED: the text the judge was given of {name} is not the words of {register_file}: word {same + 1} is "
                f"\"{got[same][:40]}\" in the evidence file and \"{wanted[same][:40]}\" in the register.")
        else:
            say(f"  FAILED: the text the judge was given of {name} is not the words of {register_file}: it has {len(got)} words "
                f"and the register has {len(wanted)}. They are the same up to word {same}.")
    return held


def run_id_of(work_item, revision, prompt_version, phase=ASSESSMENT_PHASE):
    """The id of the run of a card that was started at a revision, as the hub makes it
    (src/Gatehouse.Core/RunIdentity.cs, ComputeRunId): run- and the first 16 signs of the
    SHA-256 of the work item, the revision, the phase and the prompt version, joined by bars."""
    text = f"{work_item}|{revision}|{phase}|{prompt_version}"
    return "run-" + hashlib.sha256(text.encode("utf-8")).hexdigest()[:16]


# Who signed in at a door that asks for a sign in, as the door writes it in the place of an id:
# the word principal and twelve signs. The signs stand for the object id of the identity and
# cannot be turned back into it (src/Gatehouse.Intake/DoorSignIn.cs), and the data check says
# a caller with the same signs (ops/run_data_check.py). It is the one id of a record that is
# made to be printed.
SIGNED_IN = re.compile(r"principal [0-9a-f]{12}")


def signed_in(person):
    """Who signed in at the door for what a record or an event holds, or None: at a door that
    asks for no sign in, for a card that a person moved, and for anything else an id can be."""
    signed = person.get("id") if isinstance(person, dict) else None
    return signed if isinstance(signed, str) and SIGNED_IN.fullmatch(signed) else None


def name_of(person):
    """The name of a person or of an identity as a record holds it, without what may stand in
    angle brackets after it. The hub cuts that off since 12 November 2026. A record from before
    can hold the name of the hub's own identity with an id in brackets, and an id has no place
    in a log."""
    if not isinstance(person, dict):
        return "nobody named"
    name = person.get("name")
    if isinstance(name, str) and "<" in name:
        name = name[:name.index("<")].strip()
    if name:
        return name
    if signed_in(person):
        return "a caller that gave no note of itself"
    # The id the board gave does not stand for a missing name: it is an id of a person too.
    return "somebody the record names by an id only" if person.get("id") else "nobody named"


def asked_by(person):
    """Who asked, for a line of a log: the name or the note, and who signed in at the door
    when the door asked for a sign in."""
    signed = signed_in(person)
    return name_of(person) + (f" (signed in as {signed})" if signed else "")


# What can stand in angle brackets after a name in a text of a record: the id the board gives
# for an identity that is no person, or an address.
IN_BRACKETS = re.compile(
    r"\s*<(?:[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}|[^<>\s@]+@[^<>\s@]+)>")


def is_person(value):
    """A person of a record holds a name and an id and nothing else (interfaces/openapi.json, Person)."""
    return isinstance(value, dict) and "name" in value and set(value) <= {"id", "name"}


def without_ids(value, left_out=None):
    """A copy of what a record holds, for a print: each person by name alone, and no id or
    address in angle brackets in any text. left_out counts what is not printed: the ids of
    persons, and the words in angle brackets. The record itself is not changed."""
    left_out = [0, 0] if left_out is None else left_out
    if is_person(value):
        # Who signed in at a door is twelve signs that are made to be printed. Every other id is left out.
        signed = signed_in(value)
        left_out[0] += 1 if value.get("id") and not signed else 0
        return {"name": name_of(value), **({"signedIn": signed} if signed else {})}
    if isinstance(value, dict):
        return {key: without_ids(one, left_out) for key, one in value.items()}
    if isinstance(value, list):
        return [without_ids(one, left_out) for one in value]
    if isinstance(value, str):
        cut, count = IN_BRACKETS.subn("", value)
        left_out[1] += count
        return cut
    return value


def short(text, length=12):
    return text[:length] if isinstance(text, str) else "none"


def files_of(record):
    """The files a person attached to the card, as the assessment found them (essential outcome
    4D): each with its size, the whole hash of its content, who attached it and when, and where
    the hub keeps its copy, or why it keeps none. What a person wrote beside a file is on the
    record and is not printed."""
    files = record.get("artefacts")
    if files is None:
        return ["  files: none on this record"]
    if not files:
        return ["  files: none was attached to the card when it was assessed"]
    kept = [file for file in files if not file.get("notCollected")]
    fingerprint = (record.get("binding") or {}).get("artefactsSha256")
    bound = (f"the approval is bound to them (fingerprint {short(fingerprint)})" if fingerprint
             else "no approval is bound to them on this record")
    # From assessment-v15 on a record says of each file whether the judge read it as evidence.
    # A record of a prompt that reads no file says neither, and its lines are as they were.
    said = files_read(record) is not None
    as_evidence = f"; the judge read {files_read(record)} of them as evidence" if said else ""
    lines = [f"  files: {len(files)} attached to the card when it was assessed, {len(kept)} kept by the hub{as_evidence}; {bound}"]
    for file in files:
        what = (f"no copy: {file.get('notCollected')}" if file.get("notCollected") else f"SHA-256 {file.get('sha256')}")
        where = "" if file.get("notCollected") else f" | copy {file.get('copy')}"
        read = ("" if file.get("read") is None else " | read as evidence" if file.get("read")
                else f" | not read as evidence: {file.get('notRead')}")
        lines.append(
            f"    file: {file.get('name')} | {file.get('size')} bytes | {what} | "
            f"attached by {name_of(file.get('attachedBy'))} at {file.get('attachedAt')}, revision {file.get('attachedAtRevision')}{where}{read}")
    return lines


def files_read(record):
    """How many files of the card the judge read as evidence, or None when the record does not
    say: a run of a prompt that reads no file, or a record from before files were collected."""
    files = record.get("artefacts") or []
    if not any(file.get("read") is not None for file in files):
        return None
    return sum(1 for file in files if file.get("read"))


QUOTING_SHOWN = 12


def quotes_of(record):
    """The findings that quote a file, for a run that was judged with files (essential outcome
    4D): how many findings quote each source, and each finding that rests on a file with its
    result. The hub works out where a quote comes from; the model is never asked. A run that
    was judged without a file has no line."""
    findings = record.get("findings") or []
    if not any(finding.get("quotedFrom") is not None for finding in findings):
        return []
    counts = {}
    for finding in findings:
        for source in finding.get("quotedFrom") or []:
            counts[source] = counts.get(source, 0) + 1
    on_a_file = [finding for finding in findings
                 if any(source != "the registration" for source in finding.get("quotedFrom") or [])]
    order = sorted(counts, key=lambda source: (source != "the registration", source))
    lines = [f"  quotes: {len(on_a_file)} of {len(findings)} finding(s) quote a file"
             + ("" if not counts else " | by source: " + ", ".join(f"{source} {counts[source]}" for source in order))]
    for finding in on_a_file[:QUOTING_SHOWN]:
        lines.append(
            f"    finding {finding.get('title')}: {finding.get('result')}, {finding.get('confidence')} confidence | quoted from "
            + ", ".join(finding.get("quotedFrom")))
    if len(on_a_file) > QUOTING_SHOWN:
        lines.append(f"    and {len(on_a_file) - QUOTING_SHOWN} more")
    return lines


PASSAGE_SHOWN = 140


def not_word_for_word_of(record):
    """The quotes of a run that are the words of no source (finding F32; the interface from
    version 0.14.0): not of the registration, not of a file that was read, not of the
    requirement. The hub works it out, at every confidence, and lowers no finding for it. A
    record of a hub from before says nothing of it and has no line."""
    findings = record.get("findings") or []
    if not any(finding.get("notWordForWord") is not None for finding in findings):
        return []
    named = [finding for finding in findings if finding.get("notWordForWord")]
    if not named:
        return ["  quotes not word for word: none. Every quoted passage is the words of the registration, of a file that was read or of the requirement"]
    passages = sum(len(finding["notWordForWord"]) for finding in named)
    lines = [f"  quotes not word for word: {passages} passage(s) in {len(named)} of {len(findings)} finding(s) are the words of no source. "
             "The hub lowered no finding for it"]
    for finding in named[:QUOTING_SHOWN]:
        lines.append(
            f"    finding {finding.get('title')}: {finding.get('result')}, {finding.get('confidence')} confidence | "
            + "; ".join('"' + (passage if len(passage) <= PASSAGE_SHOWN else passage[:PASSAGE_SHOWN] + " ...") + '"'
                        for passage in finding["notWordForWord"]))
    if len(named) > QUOTING_SHOWN:
        lines.append(f"    and {len(named) - QUOTING_SHOWN} more")
    return lines


def attestations_of(record):
    """The attestations among the files of the card (essential outcome 4D): the word of a person
    about one requirement. For each one that counts: the requirement, who attests and when, the
    last day it holds, the finding it stands beside and the statement. For each one that does
    not count: why."""
    attestations = record.get("attestations")
    if attestations is None:
        return ["  attestations: none on this record"]
    if not attestations:
        return ["  attestations: none was on the card when it was assessed"]
    counted = [one for one in attestations if not one.get("notCounted")]
    lines = [f"  attestations: {len(attestations)} on the card when it was assessed, {len(counted)} counted"]
    for one in attestations:
        if one.get("notCounted"):
            lines.append(f"    attestation {one.get('name')}: does not count. {one.get('notCounted')}")
        else:
            lines.append(
                f"    attestation {one.get('name')}: counts | {one.get('requirement')} | "
                f"attested by {name_of(one.get('by'))} at {one.get('at')}, revision {one.get('atRevision')} | "
                f"holds until {one.get('validUntil')} | finding {short(one.get('findingId'))} | \"{one.get('statement')}\"")
    return lines


def measures_of(record):
    """The measures of the organization as the assessment held them against the results files of
    the card (essential outcome 6): the catalog, how many are for the system and what they came
    to, then each measure with its reason and the file its value came from, each results file,
    and the files of measures/ that are not a measure."""
    measures = record.get("measures")
    if measures is None:
        return ["  measures: none on this record"]
    outcomes = measures.get("outcomes") or []
    if not outcomes:
        lines = [f"  measures: catalog {measures.get('catalogId')}; the organization has defined no measure"]
    else:
        counts = {result: sum(1 for outcome in outcomes if outcome.get("result") == result)
                  for result in ("met", "not met", "unable to determine", "not applicable")}
        lines = [
            f"  measures: catalog {measures.get('catalogId')}; {len(outcomes) - counts['not applicable']} of {len(outcomes)} are for this system: "
            f"{counts['met']} met, {counts['not met']} not met, {counts['unable to determine']} unable to determine"]
    for outcome in outcomes:
        source = ""
        if outcome.get("fileName"):
            source = (f" | from {outcome.get('fileName')} (SHA-256 {short(outcome.get('fileSha256'))}), "
                      f"attached by {name_of(outcome.get('providedBy'))} at {outcome.get('providedAt')}")
        lines.append(f"    measure {outcome.get('measureId')}: {outcome.get('result')} | {outcome.get('why')}{source}")
    for file in measures.get("files") or []:
        if file.get("notRead"):
            lines.append(f"    results file {file.get('name')}: not read. {file.get('notRead')}")
        else:
            unknown = file.get("unknown") or []
            lines.append(
                f"    results file {file.get('name')}: read, {len(file.get('results') or [])} result(s), measured on {file.get('measuredOn')}"
                + (f"; not defined by the organization: {', '.join(unknown)}" if unknown else ""))
    for line in measures.get("unreadable") or []:
        lines.append(f"    not a measure: {line}")
    return lines


def summary(record):
    """What one run record holds, as lines a person reads."""
    lines = [
        f"  run {record.get('id')} | state {record.get('state')} | prompt {record.get('promptVersion')} | "
        f"snapshot {record.get('snapshotId')} | revision {record.get('revision')} | made {record.get('createdAt')}",
    ]
    # Why the run stopped short of a decision, right under its state, when its record says so:
    # it waits for a person, or it ended and is in front of nobody.
    if record.get("stopped"):
        lines.append(f"  stopped: {record['stopped']}")
    # The commit of the repository the hub was built from when it started the run.
    lines.append(f"  code: the hub at commit {record['hubCommit']}" if record.get("hubCommit") else "  code: no commit on this record")
    # A run that was asked for at a door that asks for a sign in says who signed in.
    if signed_in(record.get("requestedBy")):
        lines.append(f"  asked by: {asked_by(record.get('requestedBy'))}")
    findings = record.get("findings") or []
    counts = {result: sum(1 for finding in findings if finding.get("result") == result) for result in RESULTS}
    other = len(findings) - sum(counts.values())
    lines.append(
        f"  findings {len(findings)}: " + ", ".join(f"{result} {counts[result]}" for result in RESULTS)
        + (f", another word {other}" if other else ""))
    for decision in record.get("scope") or []:
        judged = decision.get("judged")
        lines.append(
            f"  scope: {', '.join(decision.get('instruments') or []) or 'no instrument named'}: applies {decision.get('applies')}"
            + ("" if judged is None else f", requirements judged {'yes' if judged else 'no'}"))
    lines += files_of(record)
    lines += quotes_of(record)
    lines += not_word_for_word_of(record)
    lines += attestations_of(record)
    lines += measures_of(record)
    items = record.get("findingItems")
    if items is None:
        lines.append("  finding work items: none on this record")
    elif not items.get("onBoard"):
        lines.append("  finding work items: the board had no Finding type")
    else:
        made = [item.get("workItemId") for item in items.get("items") or []]
        closed = items.get("closed") or []
        lines.append(
            f"  finding work items: {len(made)}" + (f" ({', '.join(str(number) for number in made)})" if made else "")
            + (f"; closed of earlier assessments: {', '.join(str(number) for number in closed)}" if closed else ""))
    decision = record.get("decision")
    if decision is None:
        lines.append("  decision: none on this record")
    else:
        overrides = decision.get("overrides") or []
        lines.append(
            f"  decision: {decision.get('kind')} by {name_of(decision.get('by'))} at {decision.get('at')}, "
            f"revision {decision.get('revision')}, approval hash {short(decision.get('approvalHash'))}, "
            f"written on the card {'yes' if decision.get('onCard') else 'no'}, overrides {len(overrides)}")
        for reviewed in overrides:
            lines.append(
                f"    override: {reviewed.get('title')}: {reviewed.get('from')} became {reviewed.get('to')}, "
                f"by {name_of(reviewed.get('by'))} at {reviewed.get('at')} "
                f"(work item {reviewed.get('workItemId')} revision {reviewed.get('itemRevision')}), "
                f"reason fingerprint {short(reviewed.get('reasonSha256'))}")
    lines.append(f"  evidence: {record.get('evidenceBlob') or 'none saved'}")
    return lines


def knock(url, timeout=60):
    """One GET with no key at all. Returns the status the door answered, or 0 when it did not answer."""
    request = urllib.request.Request(url, method="GET")
    try:
        with urllib.request.urlopen(request, timeout=timeout) as response:
            return response.status
    except urllib.error.HTTPError as error:
        return error.code
    except (urllib.error.URLError, TimeoutError):
        return 0


def refuses_without_a_key(host, number, knock, say, run_id=None):
    """Asks the door once without a key and says what it answered. False only when the door
    answered such a call: then it is open, and the job must be red. With the id of a run it is
    the door of one run that is asked."""
    if run_id is None:
        url, door, too = f"https://{host}/api/systems/{number}/assessment", "the door", ""
    else:
        url, door, too = f"https://{host}/api/runs/{number}/{run_id}", "the door of one run", " at the door of one run too"
    status = knock(url)
    if status in REFUSED:
        say(f"DOOR: a call without a key is refused{too} ({status}).")
        return True
    if status == 0 or status >= 500:
        say(f"DOOR: the call without a key got no answer from {door} ({status}), so this read does not show that it is refused.")
        return True
    say(f"FAILED: {door} answered {status} to a call without a key. It must refuse it.")
    return False


def with_the_key_alone(url, key):
    """One GET with the key of the door and without a token. Returns the status."""
    status, _ = call("GET", url, key, sign_in=False)
    return status


def refuses_without_a_sign_in(host, number, key, knock, say, run_id=None):
    """For a door that asks for a sign in: asks it once with its key and without a token, and
    says what it answered. False only when the door answered such a call: then the key alone
    still opens it, and the job must be red. With the id of a run it is the door of one run
    that is asked, with its own key."""
    if run_id is None:
        url, door, too = f"https://{host}/api/systems/{number}/assessment", "the door", ""
    else:
        url, door, too = f"https://{host}/api/runs/{number}/{run_id}", "the door of one run", " at the door of one run too"
    status = knock(url, key)
    if status in REFUSED:
        say(f"DOOR: a call with the key and without a sign in is refused{too} ({status}).")
        return True
    if status == 0 or status >= 500:
        say(f"DOOR: the call with the key and without a sign in got no answer from {door} ({status}), so this read does not show that it is refused.")
        return True
    say(f"FAILED: {door} answered {status} to a call with its key and without a sign in. It asks for a sign in, so it must refuse it.")
    return False


def refuses_who_is_not_on_the_list(host, number, key, call, knock_with_the_key, say, signed, options):
    """For a request that says that this caller is not on the list of callers of the door.

    The platform holds every token against the list of the door and answers a caller that is
    not on it with 403 (Microsoft Learn, Configure your App Service or Azure Functions app to
    use Microsoft Entra sign-in: "Requests that fail these built-in checks get an HTTP 403
    Forbidden response"). A 403 alone does not show that: a door can answer 403 to every call
    for another reason. So the door is asked twice, the same way and with the same key: once
    without a token and once with the token of this caller. Only 401 to the first and 403 to
    the second show that the door took the token and refused who it names. The token is the
    one thing that differs between the two calls.

    True only for that pair. Nothing is read: a record that the door gives is not printed."""
    if not signed:
        say("FAILED: the request expects a door that refuses a caller that is not on its list, and this read found no sign in at the door. "
            "A door without a sign in has no list.")
        return False
    url = f"https://{host}/api/systems/{number}/assessment"
    alone = knock_with_the_key(url, key)
    status, _ = patient(call, "GET", url, key, **options)
    if status == 403 and alone == 401:
        say("DOOR: a call with the key and the token of this caller is refused (403), and the same call without the token is refused "
            "another way (401). So the door took the token and refused who it names: this caller is not on the list.")
        return True
    if status == 403:
        say(f"FAILED: the door answered 403 to a call with the key and a token, and {alone} to the same call without the token. "
            "Only 401 without a token and 403 with one show that the door took the token and refused its caller.")
    elif status == 401:
        say("FAILED: the door answered 401 to a call with its key and a token. A caller that is not on the list gets 403. A 401 says that "
            "the door did not take the token: no token could be had, which a line above that begins with SIGN IN then says, or the "
            "application, the issuer or the version of the token is not what the door holds a token against.")
    elif status == 0 or status >= 500:
        say(f"FAILED: the call with the key and a token got no answer from the door ({status}), so this read does not show that the list is held.")
    else:
        reached = " The call reached the code of the door, so the list did not hold this caller out." if status in (200, 404) else ""
        say(f"FAILED: the door answered {status} to a caller that the request says is not on its list. It must refuse it with 403.{reached}")
    return False


def against_the_interface(record, interface):
    """Whether the record is what the published interface says a run record is, as lines a
    person reads, and whether it is."""
    differs = interface_check.record_problems(record, interface)
    if not differs:
        return ["  interface: the record is what interfaces/openapi.json says a run record is"], True
    lines = [
        f"  FAILED: the record differs from the published interface (interfaces/openapi.json, RunRecord) "
        f"in {len(differs)} place(s):"]
    lines += [f"    {line}" for line in differs[:MAX_DIFFERENCES]]
    if len(differs) > MAX_DIFFERENCES:
        lines.append(f"    and {len(differs) - MAX_DIFFERENCES} more")
    return lines, False


def run(request, host, key, call=call, say=print, sleep=None, interface=None, knock=knock, run_key=None,
        asks_for_a_sign_in=door_sign_in.asks, knock_with_the_key=with_the_key_alone):
    """Reads each system the request names. Returns 0 when every read ended as expected and
    each door that was used refused a call without a key, and, when the door asks for a sign
    in, a call with the key and without a token."""
    signed = asks_for_a_sign_in()  # read once, and said, before anything else
    options = {} if sleep is None else {"sleep": sleep}
    interface = interface_check.load(interface_check.OPENAPI) if interface is None else interface
    latest = [system for system in request["systems"] if "revision" not in system]
    by_revision = [system for system in request["systems"] if "revision" in system]
    # Each door that the request uses is knocked at once, without a key, before anything is read.
    guarded = True
    if latest:
        guarded = refuses_without_a_key(host, latest[0]["workItemId"], knock, say)
        if signed:
            guarded = refuses_without_a_sign_in(host, latest[0]["workItemId"], key, knock_with_the_key, say) and guarded
    if by_revision and run_key:
        first = by_revision[0]
        named = run_id_of(first["workItemId"], first["revision"], first["promptVersion"])
        guarded = refuses_without_a_key(host, first["workItemId"], knock, say, named) and guarded
        if signed:
            guarded = refuses_without_a_sign_in(host, first["workItemId"], run_key, knock_with_the_key, say, named) and guarded
    if request.get("expectNotOnTheList"):
        # The request says that this caller is not on the list of the door. The door must say so, and nothing is read.
        refused = refuses_who_is_not_on_the_list(host, latest[0]["workItemId"], key, call, knock_with_the_key, say, signed, options)
        as_expected = refused and guarded
        say("READ: nothing was read, as the request expects. The door refuses this caller." if as_expected
            else "READ: nothing was read, and not as expected. A line above that begins with FAILED says why.")
        return 0 if as_expected else 1
    failed = 0
    for system in request["systems"]:
        number = system["workItemId"]
        approved = bool(system.get("approved"))
        expect = system.get("expectState")
        asked_for = None
        if "revision" in system:
            # Another run than the latest: the one that was started at this revision.
            asked_for = run_id_of(number, system["revision"], system["promptVersion"])
            say(f"SYSTEM {number}: the assessment that was started at revision {system['revision']} with {system['promptVersion']} (run {asked_for})")
            if not run_key:
                say("  FAILED: a run is asked for by its revision, and the workflow gave no key for the door of one run.")
                failed += 1
                continue
            url, door_key = f"https://{host}/api/runs/{number}/{asked_for}", run_key
        else:
            what = "latest approved assessment" if approved else "latest assessment"
            say(f"SYSTEM {number}: {what}")
            url, door_key = f"https://{host}/api/systems/{number}/assessment" + ("?approved=true" if approved else ""), key
        status, body = patient(call, "GET", url, door_key, **options)
        if status == 404:
            say(f"  nothing on record: {body.strip()}")
            if expect:
                say(f"  FAILED: the request expects a run in state {expect}.")
                failed += 1
            continue
        if status != 200:
            say(f"  FAILED: the door answered {status}: {body.strip()[:300]}")
            failed += 1
            continue
        try:
            record = json.loads(body)
        except ValueError:
            say("  FAILED: the door answered 200 and the body is not JSON.")
            failed += 1
            continue
        if not isinstance(record, dict) or record.get("workItemId") != number or record.get("evaluation") is not None:
            say("  FAILED: the answer is not the record of an assessment of this system."
                if asked_for is None else "  FAILED: the answer is not the record of the run that was asked for.")
            failed += 1
            continue
        if asked_for is not None and (record.get("id") != asked_for or record.get("revision") != system["revision"]):
            say("  FAILED: the answer is not the record of the run that was asked for.")
            failed += 1
            continue
        for line in summary(record):
            say(line)
        lines, as_published = against_the_interface(record, interface)
        for line in lines:
            say(line)
        if request.get("full"):
            left_out = [0, 0]
            printed = without_ids(record, left_out)
            say(f"  the record whole, each person by name alone: {left_out[0]} id(s) of a person and "
                f"{left_out[1]} word(s) in angle brackets are not printed")
            say("RECORD-BEGIN")
            say(json.dumps(printed, indent=1, ensure_ascii=False))
            say("RECORD-END")
        as_expected = not expect or record.get("state") == expect
        if not as_expected:
            say(f"  FAILED: the request expects state {expect}, and the run is {record.get('state')}.")
        if "expectFilesRead" in system and files_read(record) != system["expectFilesRead"]:
            as_expected = False
            say(f"  FAILED: the request expects {system['expectFilesRead']} file(s) read as evidence, and "
                + ("the record does not say that the judge read files: the run is of a prompt that reads none, or the card had no file."
                   if files_read(record) is None else f"the judge read {files_read(record)}."))
        if "expectWordsOf" in system:
            # The evidence file of the same run, through the same door and with the same key.
            status, body = patient(call, "GET", url + ("&" if "?" in url else "?") + "evidence=true", door_key, **options)
            try:
                evidence = json.loads(body) if status == 200 else None
            except ValueError:
                evidence = None
            if status != 200:
                as_expected = False
                say(f"  FAILED: the door answered {status} for the evidence file: {body.strip()[:300]}")
            elif not isinstance(evidence, dict) or evidence.get("runId") != record.get("id"):
                as_expected = False
                say("  FAILED: the answer is not the evidence file of this run.")
            elif not words_as_expected(evidence, system["expectWordsOf"], say):
                as_expected = False
        if not (as_published and as_expected):
            failed += 1
    say(f"READ: {len(request['systems'])} system(s), {failed} not as expected.")
    return 1 if failed or not guarded else 0


def main(argv=None):
    argv = sys.argv[1:] if argv is None else argv
    request = load_request(argv[0] if argv else Path(__file__).resolve().parent / "read.json")
    host = os.environ.get("READ_HOST", "")
    key = os.environ.get("READ_KEY", "")
    if not host or not key:
        raise SystemExit("READ_HOST and READ_KEY must be set by the workflow step.")
    # The key of the door of one run: used only for a run that is asked for by its revision.
    run_key = os.environ.get("READ_RUN_KEY", "") or None
    print(f"Reason: {request['reason']}")
    return run(request, host, key, run_key=run_key)


if __name__ == "__main__":
    sys.exit(main())

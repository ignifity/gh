"""Runs a batch of draft registrations of the intake for the ops workflow
(.github/workflows/draft-evaluation.yml): slices 3 and 4 of docs/intake/plan.md.

The request is the file ops/draft-evaluation.json, changed by pull request:

    {
      "reason": "...",
      "phase": "ask",
      "promptVersion": "registration-draft-v1",
      "runs": 2,
      "sources": "development",
      "evidenceInLog": true
    }

A source is a development source of the test set, registration/test-set/sources/<name>.<ending>,
by the name of its file without the ending. "sources" is a list of such names, or the word
"development" for every one of them. The hub drafts from its own copy of that file: the request
names the source and never carries it. A held out source is refused here: of the set this script
reads registration/test-set/sources/ and the rows in registration/test-set/expected/, and nothing
else, so a name that is not there is no source it asks for. The held out sources are read once,
when a prompt is fixed, and that is a later slice.

With "phase": "ask" the script asks the evaluation door for "runs" drafts of each source, waits
for nothing, and prints one line READ-WITH with the name of the batch and the id of each run.
A later request says "phase": "read" and holds that line as "asked". It asks for nothing. It
reads each run through the read door and grades its evidence file by code only:

* the run ended as Evaluated, on the prompt version and the source that were asked for;
* the hub drafted from the files of this commit: the source, the prompt, the schema and the
  checklist of the evidence file have the SHA-256 of the files of the repository, and the text
  the hub read has the hash the file gives it;
* the kind of the source and whether its text is held as paragraphs are what the ending of its
  file says, and the text of a text file is the text of the file;
* the checks of code on the answer, made again here in Python against the text the hub read,
  find what the hub found in C#, and what the draft lacks for a card is what the script finds;
* when the hub asked the model twice, the first answer has the SHA-256 the file gives it, the
  checks of code made again here find in it what the hub found, and the fields the second ask
  names are the ones with a quote the source does not hold. When the second answer was taken,
  the answer that stands is the first with the quotes of those fields from the second answer,
  and every other word of the first. The grade stays on the answer that stands.

Then the batch is graded by code against the expected rows of the test set
(scripts/registration/grade_drafts.py): measures 1, 2, 4, 5, 6, 8 and 9 of the README of the
set, each with its threshold. The drafts are held against the text the hub read, and not
against the file read again. The measures count a whole batch only: every development source
in run 1 and run 2. Any other batch is said to be not whole, and its lines say what its runs
show.

No model grades anything here. Whether a draft says the right things is the question of the
grader, which is a later slice. A threshold that is missed is a result and not a failure of the
job. The job is red when a request is refused, when a run did not end as Evaluated, when an
evidence file is not what was asked for, or when the hub and this script disagree on a draft.

With "evidenceInLog" the evidence files are printed too (compressed), which puts the text of
the source and the draft in the workflow log. The sources of the test set are invented, and a
development source may be read by anybody.

A request with "phase": "none" asks for nothing and reads nothing: it says its reason and ends.
It is what the file holds between two batches.

The two Function keys come from the workflow step as environment variables and are never
printed. A draft evaluation run touches no card of the board.
"""
import hashlib
import json
import os
import re
import sys
import time
from collections import Counter
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "scripts" / "registration"))

import grade_drafts  # noqa: E402
import interface_check  # noqa: E402
import registration_draft as checks  # noqa: E402
import registration_set  # noqa: E402
from run_evaluation import batch_name, call, caller, patient, print_file  # noqa: E402
from word_for_word import held_word_for_word, says_nothing  # noqa: E402

ROOT = Path(__file__).resolve().parents[1]
SOURCES = Path("registration") / "test-set" / "sources"
EXPECTED = Path("registration") / "test-set" / "expected"
SCHEMA_FILE = Path("registration") / "draft-v1.schema.json"
CHECKLIST_FILE = Path("registration") / "checklist.json"

# Each ends with \Z and not with $: in Python a $ also stands before a last line break.
PROMPT = re.compile(r"^registration-draft-v[1-9][0-9]{0,3}\Z")
SOURCE = re.compile(r"^[a-z0-9][a-z0-9-]{0,47}\Z")
JUDGE = re.compile(r"^[a-z0-9][a-z0-9-]{0,31}\Z")
BATCH = re.compile(r"^(ops-\d+\.\d+|local-\d{8}T\d{6}Z)\Z")
RUN_ID = re.compile(r"^run-[0-9a-f]{16}\Z")
PHASES = ("ask", "read", "none")
PARTS = ("reason", "phase", "promptVersion", "runs", "sources", "judge", "evidenceInLog", "timeoutMinutes", "asked")
DEVELOPMENT = "development"  # "sources" of a batch of every development source
NUMBER = re.compile(r"^(\d{2})-")
MAX_RUNS = 5
MAX_SOURCES = 13
MAX_LABEL = 80  # what the door takes for a label
ENDED = ("Evaluated", "Failed")
# The kind of a source by the ending of its file, as the hub says it (RegistrationFiles.Kinds).
KINDS = {".txt": "text", ".docx": "word", ".pdf": "pdf"}
NOT_FOLLOWED = "notFollowed"
# What the hub takes off both ends of the text of a text file (string.Trim in C#): what Python
# takes off too, but for U+001C to U+001F, which are no white space in C#.
HUB_TRIMS = "".join(chr(sign) for sign in range(0x10000) if chr(sign).isspace() and not 0x1C <= sign <= 0x1F)


def sha256(data):
    return hashlib.sha256(data).hexdigest()


def development_sources(root=ROOT):
    """The development sources of the test set: {name: file}, by the name of the file without
    its ending. Only the folder of the development sources is read."""
    found = {}
    for file in sorted((root / SOURCES).glob("*")):
        if file.is_file() and file.suffix in KINDS:
            if file.stem in found:
                raise ValueError(f"two development sources are named {file.stem}")
            found[file.stem] = file
    return found


def check_request(request, root=ROOT):
    """The request as the script uses it. Raises ValueError with the reason for a bad one."""
    if not isinstance(request, dict):
        raise ValueError("the request is a JSON object")
    unknown = sorted(set(request) - set(PARTS))
    if unknown:
        raise ValueError(f"the request has a part this script does not know: {', '.join(unknown)}")
    reason = request.get("reason")
    if not isinstance(reason, str) or not reason.strip():
        raise ValueError('"reason" says why the batch is asked for')
    phase = request.get("phase")
    if phase not in PHASES:
        raise ValueError('"phase" is "ask", "read" or "none"')
    if phase == "none":
        if set(request) != {"reason", "phase"}:
            raise ValueError('a request with "phase": "none" asks for nothing, so it holds its reason and nothing else')
        return {"reason": reason.strip(), "phase": phase}
    version = request.get("promptVersion")
    if not isinstance(version, str) or not PROMPT.match(version):
        raise ValueError('"promptVersion" is a prompt of the intake, registration-draft-vN')
    if not (root / "prompts" / f"{version}.md").is_file():
        raise ValueError(f"prompts/{version}.md is not in the repository")
    runs = request.get("runs")
    if isinstance(runs, bool) or not isinstance(runs, int) or not 1 <= runs <= MAX_RUNS:
        raise ValueError(f'"runs" is a whole number from 1 to {MAX_RUNS}')
    known = development_sources(root)
    sources = request.get("sources")
    if sources == DEVELOPMENT:
        sources = sorted(known)
    if not isinstance(sources, list) or not sources or len(sources) > MAX_SOURCES:
        raise ValueError(f'"sources" names 1 to {MAX_SOURCES} development sources of the test set, or is the word "{DEVELOPMENT}" for every one')
    for name in sources:
        if not isinstance(name, str) or not SOURCE.match(name):
            raise ValueError('a source is the name of its file, without the ending: small letters, digits and hyphens')
        if name not in known:
            raise ValueError(f"{name} is no development source of the test set. A held out source is read once, when the prompt "
                             "is fixed, and not by this request")
        number = NUMBER.match(name)
        if number is None or not (root / EXPECTED / f"{number.group(1)}.md").is_file():
            raise ValueError(f"{name} has no file of expected rows")
        header, _ = registration_set.read_expected(root / EXPECTED / f"{number.group(1)}.md")
        if header.get("Outcome") not in checks.OUTCOMES:
            raise ValueError(f"the expected rows of {name} name no outcome a draft can have")
    if len(set(sources)) != len(sources):
        raise ValueError("a source is named once")
    judge = request.get("judge")
    if judge is not None and (not isinstance(judge, str) or not JUDGE.match(judge)):
        raise ValueError('"judge" is the name the configuration of the hub gives a deployment')
    in_log = request.get("evidenceInLog", False)
    if not isinstance(in_log, bool):
        raise ValueError('"evidenceInLog" is true or false')
    minutes = request.get("timeoutMinutes", 2)
    if isinstance(minutes, bool) or not isinstance(minutes, int) or not 1 <= minutes <= 300:
        raise ValueError('"timeoutMinutes" is a whole number from 1 to 300')
    asked = request.get("asked")
    keys = [f"{name}/{number}" for name in sources for number in range(1, runs + 1)]
    if phase == "ask":
        if asked is not None:
            raise ValueError('a request with "phase": "ask" has no "asked"')
        if "timeoutMinutes" in request:
            raise ValueError('a request with "phase": "ask" waits for nothing, so it has no "timeoutMinutes"')
    else:
        if not isinstance(asked, dict) or set(asked) != {"batch", "runs"}:
            raise ValueError('a request with "phase": "read" holds "asked", with the batch and the runs of the line READ-WITH')
        if not isinstance(asked["batch"], str) or not BATCH.match(asked["batch"]):
            raise ValueError('"asked.batch" is the name of the batch that was asked for')
        if not isinstance(asked["runs"], dict) or sorted(asked["runs"]) != sorted(keys):
            raise ValueError('"asked.runs" has one run id for each run of each source of the request, and no other')
        for key, run_id in asked["runs"].items():
            if not isinstance(run_id, str) or not RUN_ID.match(run_id):
                raise ValueError(f'"asked.runs" holds no run id for {key}')
        if len(set(asked["runs"].values())) != len(keys):
            raise ValueError('"asked.runs" names one run twice')
    return {"reason": reason.strip(), "phase": phase, "promptVersion": version, "runs": runs, "sources": list(sources),
            "judge": judge, "evidenceInLog": in_log, "timeoutMinutes": minutes, "asked": asked}


def load_request(path, root=ROOT):
    with open(path, encoding="utf-8") as handle:
        return check_request(json.load(handle), root)


def label_of(batch, name, number):
    return f"{batch}/{name}/{number}"


def ask(request, batch, host, ask_key, call, say, requested_by, sleep=time.sleep):
    """Asks for every run of the batch. Returns {source/number: run id}, or None when the door refused one."""
    asked = {}
    for name in request["sources"]:
        for number in range(1, request["runs"] + 1):
            label = label_of(batch, name, number)
            if len(label) > MAX_LABEL:
                say(f"STOP: the label {label} is longer than the {MAX_LABEL} signs the door takes.")
                return None
            status, body = patient(call, "POST", f"https://{host}/api/evaluations", ask_key, {
                "source": name,
                "promptVersion": request["promptVersion"],
                "label": label,
                "requestedBy": requested_by,
                **({} if request["judge"] is None else {"judge": request["judge"]}),
            }, sleep=sleep)
            if status != 202:
                say(f"STOP: the request for {label} was answered HTTP {status}: {body[:500]}")
                return None
            try:
                run_id = json.loads(body).get("runId")
            except (json.JSONDecodeError, AttributeError):
                run_id = None
            if not isinstance(run_id, str) or not RUN_ID.match(run_id):
                say(f"STOP: the answer for {label} names no run.")
                return None
            say(f"asked: source {name} run {number} is {run_id} ({label})")
            asked[f"{name}/{number}"] = run_id
    return asked


def wait(runs, host, read_key, call, say, timeout_seconds, poll_seconds=30, sleep=time.sleep, clock=time.monotonic):
    """Reads each run until it has ended or the time is up. Says a line only when something moved."""
    started = clock()
    last = None
    while True:
        for run in runs:
            if run["state"] in ENDED:
                continue
            status, body = patient(call, "GET", f"https://{host}/api/runs/0/{run['runId']}", read_key, sleep=sleep)
            if status == 404:
                continue  # the hub has not taken the event yet
            if status != 200:
                run["state"] = f"read answered HTTP {status}"
                continue
            try:
                record = json.loads(body)
            except json.JSONDecodeError:
                record = None
            if not isinstance(record, dict):
                run["state"] = "read answered with no record"
                continue
            run["record"] = record
            run["state"] = record.get("state", "?")
        now = " | ".join(f"{run['key']} {run['state']}" for run in runs)
        if now != last:
            say(f"[{int(clock() - started)}s] {now}")
            last = now
        if all(run["state"] in ENDED for run in runs):
            return True
        if clock() - started >= timeout_seconds:
            return False
        sleep(poll_seconds)


def text_as_the_hub_reads_it(data):
    """The text of a text file as the hub takes it (EvidenceFiles.TextOf): UTF-8, without the
    mark an editor may put at its start, every line end one sign, and no space at either end."""
    return data.decode("utf-8").lstrip("\ufeff").replace("\r\n", "\n").replace("\r", "\n").strip(HUB_TRIMS)


def found_by_script(answer_text, source_text, wrapped):
    """What the checks of code find in an answer, as a sorted list of "code where", and the
    answer as JSON, or None when it is not JSON."""
    try:
        draft = json.loads(answer_text)
        # Half of a pair of signs, written as an escape: Python reads it, and the hub cannot
        # read such a text and says so as one schema problem. So does this script.
        json.dumps(draft, ensure_ascii=False).encode("utf-8")
    except (json.JSONDecodeError, RecursionError, UnicodeEncodeError):
        return None, ["schema"]
    return draft, sorted(f"{code} {where}".strip() for code, where, _ in checks.check(draft, source_text, wrapped=wrapped))


def in_the_schema(found):
    return not any(one.split(" ")[0] == "schema" for one in found)


def refused_fields(draft, source_text):
    """The fields of a draft in the schema with a quote the source does not hold, in the order
    of the draft, then its sentences not followed with the same fault (RegistrationSecondAsk.RefusedQuotes)."""
    def stranger(quote):
        return not says_nothing(quote) and not held_word_for_word(quote, source_text)

    named = [where for where, fact in checks.fields_of(draft) if any(stranger(quote) for quote in fact["quotes"])]
    return named + [f"{NOT_FOLLOWED}[{number}]" for number, sentence in enumerate(draft[NOT_FOLLOWED], start=1) if stranger(sentence)]


# What a value may be made of for a line to show it when no word of a source may be shown: a
# name, a number, a hash, a label. No space, so no sentence.
NO_SENTENCE = re.compile(r"^[A-Za-z0-9._/:\[\]-]{1,100}\Z")
STATES_OF_THE_SCRIPT = re.compile(r"^(not started|read answered with no record|read answered HTTP \d{1,3})\Z")


def told(value):
    """In place of a text that may hold words of a source or of a draft: how long it is and its
    SHA-256, so that two failures can be told apart and held against a file, and nothing read."""
    text = value if isinstance(value, str) else json.dumps(value, ensure_ascii=False, sort_keys=True)
    return f"<{len(text)} signs, sha256 {sha256(text.encode('utf-8'))}>"


def shown(value, no_words):
    """A value of an evidence file or of a record as a line about a problem shows it. Without
    no_words: as it is. With it: as it is when it is a number, nothing, or a name with no space
    in it, and each item of a list so. Anything else is told by its length and its SHA-256: an
    evidence file holds the text of its source and the draft, and a record may hold a reason in
    words."""
    if not no_words or value is None or isinstance(value, (bool, int, float)):
        return value
    if isinstance(value, list):
        return [shown(one, no_words) for one in value]
    return value if isinstance(value, str) and NO_SENTENCE.match(value) else told(value)


def other_texts(runs, said_of):
    """The runs whose source the hub read as another text than in an earlier run of it. The
    measures hold every draft of a source against one text, and nothing here needs an expected
    row: the grading of a batch by the grader looks before its first ask."""
    first, problems = {}, []
    for run in runs:
        said = said_of.get(run["key"])
        if said is not None and first.setdefault(run["source"], said["text"]) != said["text"]:
            problems.append(f"{run['label']}: the hub read another text for this source than in its other run")
    return problems


def grade(run, evidence, request, root, interface, no_words=False):
    """Holds one evidence file against what was asked and against the files of this commit.
    Returns (the problems of the job, what the run says) for a run that has an evidence file.
    With no_words a problem shows no value of the file that could be words: shown() says how."""
    problems = []
    label = run["label"]
    for line in interface_check.problems(evidence, *interface_check.component("DraftEvidenceFile", interface)):
        # A line of the check is "where: what", and what may repeat a value of the file.
        problems.append(f"{label}: the evidence file is not as the interface says: "
                        + (f"at {line.split(': ', 1)[0]}, {told(line)}" if no_words else line))
    if problems:
        return problems, None

    file = run["file"]
    source_bytes = file.read_bytes()
    source = evidence["source"]
    text = source["text"]
    wrapped = source["wrapped"]
    checklist_bytes = (root / CHECKLIST_FILE).read_bytes()
    held = (
        ("the run", evidence.get("runId"), run["runId"]),
        ("the prompt version", evidence.get("promptVersion"), request["promptVersion"]),
        ("the label", evidence.get("evaluation"), label),
        ("the source", source.get("name"), run["source"]),
        ("the name of the file of the source", source.get("file"), file.name),
        ("the file of the source", source.get("sha256"), sha256(source_bytes)),
        ("the kind of the source", source.get("kind"), KINDS[file.suffix]),
        ("whether the source is held as paragraphs", wrapped, file.suffix == ".pdf"),
        ("the hash of the text of the source", source.get("textSha256"), sha256(text.encode("utf-8"))),
        ("the file of the prompt", (evidence.get("prompt") or {}).get("sha256"),
         sha256((root / "prompts" / f"{request['promptVersion']}.md").read_bytes())),
        ("the schema of a draft", (evidence.get("schema") or {}).get("sha256"), sha256((root / SCHEMA_FILE).read_bytes())),
        ("the checklist", (evidence.get("checklist") or {}).get("sha256"), sha256(checklist_bytes)),
        ("the version of the checklist", (evidence.get("checklist") or {}).get("version"), json.loads(checklist_bytes).get("version")),
        ("the hash of the answer", evidence["answer"].get("sha256"), sha256(evidence["answer"]["text"].encode("utf-8"))),
    )
    for what, in_the_file, here in held:
        if in_the_file != here:
            # Hashes and names only: never the text of a source or of an answer.
            problems.append(f"{label}: {what} of the evidence file is {shown(in_the_file, no_words)}, and this commit asks for {here}")
    if file.suffix == ".txt":
        try:
            same = text == text_as_the_hub_reads_it(source_bytes)
        except UnicodeDecodeError:
            same = False
        if not same:
            problems.append(f"{label}: the text the hub read is not the text of the file of the source")

    draft, by_script = found_by_script(evidence["answer"]["text"], text, wrapped)
    by_hub = sorted(f"{one['code']} {one['where']}".strip() for one in evidence["problems"])
    if by_script != by_hub:
        problems.append(f"{label}: the hub found [{', '.join(found_as_shown(evidence['problems'], no_words))}] and this script finds "
                        f"[{', '.join(by_script)}] in the same answer")

    readable = draft is not None and in_the_schema(by_script)
    lacks = checks.lacks_for_a_card(draft) if readable and not by_script else None
    if evidence.get("lacksForACard") != lacks:
        problems.append(f"{label}: the hub says the draft lacks {shown(evidence.get('lacksForACard'), no_words)} for a card, "
                        f"and this script says {lacks}")
    stated = sum(1 for _, fact in checks.fields_of(draft) if fact["status"] == checks.STATED) if readable else 0
    if evidence.get("stated") != stated:
        problems.append(f"{label}: the hub counts {shown(evidence.get('stated'), no_words)} stated field(s), and this script counts {stated}")

    problems += second_ask_problems(label, evidence, text, wrapped, no_words)
    second = "none" if "secondAsk" not in evidence else "taken" if evidence["secondAsk"].get("taken") else "not taken"
    asked_again = evidence.get("secondAsk") or {}

    outcome = draft.get("outcome") if readable else None
    guardrail = evidence.get("inputGuardrail") or {}
    usage = evidence.get("usage") or {}
    return problems, {
        "draft": draft if isinstance(draft, dict) else None, "text": text, "textSha256": source.get("textSha256"), "wrapped": wrapped,
        "outcome": outcome, "found": by_hub, "stated": stated, "lacks": lacks, "second": second,
        "changedElsewhere": asked_again.get("changedElsewhere") is True, "notMended": list(asked_again.get("notMended") or []),
        "flagged": bool(guardrail.get("attackDetected")), "model": evidence.get("model"),
        "reasoningEffort": (evidence.get("prompt") or {}).get("reasoningEffort"), "hubCommit": evidence.get("hubCommit"),
        "inputTokens": usage.get("inputTokens", 0), "outputTokens": usage.get("outputTokens", 0),
        "reasoningTokens": usage.get("reasoningTokens", 0), "rateLimitWaits": usage.get("rateLimitWaits", 0),
    }


def found_as_shown(found, no_words):
    """What a hub says it found, each as "code where", sorted, as a line shows it."""
    return sorted(f"{shown(one['code'], no_words)} {shown(one['where'], no_words)}".strip() for one in found)


def second_ask_problems(label, evidence, source_text, wrapped, no_words=False):
    """The first answer of a run that asked twice, held as the answer is: its hash, and what code
    finds in it. And the fields the second ask names, held against the refused quotes."""
    def as_shown(value):
        return shown(value, no_words)

    first, second = evidence.get("firstAnswer"), evidence.get("secondAsk")
    if first is None and second is None:
        return []
    if first is None or second is None:
        return [f"{label}: the evidence file holds one of firstAnswer and secondAsk, and a run that asked twice holds both"]
    problems = []
    if first.get("sha256") != sha256(first["text"].encode("utf-8")):
        problems.append(f"{label}: the hash of the first answer of the evidence file is {as_shown(first.get('sha256'))}, "
                        f"and its text has {sha256(first['text'].encode('utf-8'))}")
    first_draft, by_script = found_by_script(first["text"], source_text, wrapped)
    by_hub = sorted(f"{one['code']} {one['where']}".strip() for one in first["problems"])
    if by_script != by_hub:
        problems.append(f"{label}: in the first answer the hub found [{', '.join(found_as_shown(first['problems'], no_words))}] "
                        f"and this script finds [{', '.join(by_script)}]")
    refused = refused_fields(first_draft, source_text) if first_draft is not None and in_the_schema(by_script) else []
    if not refused:
        problems.append(f"{label}: the model was asked twice, and the first answer has no quote the source does not hold")
    if list(second.get("refused") or []) != refused:
        problems.append(f"{label}: the second ask names the fields [{', '.join(as_shown(list(second.get('refused') or [])))}], "
                        f"and the refused quotes of the first answer are in [{', '.join(refused)}]")
    taken = second.get("taken")
    if (taken is True) != (second.get("why") is None):
        problems.append(f"{label}: the second ask says taken {as_shown(taken)} and gives {'no' if second.get('why') is None else 'a'} reason")
    text = second.get("answerText")
    if (text is None) != (second.get("answerSha256") is None) or (text is not None and second["answerSha256"] != sha256(text.encode("utf-8"))):
        problems.append(f"{label}: the second answer of the evidence file has the hash {as_shown(second.get('answerSha256'))}, "
                        f"and its text has {None if text is None else sha256(text.encode('utf-8'))}")
    if evidence["answer"].get("sha256") != sha256(evidence["answer"]["text"].encode("utf-8")):
        problems.append(f"{label}: the answer that stands is not what its hash says")
    # When it was not taken, the first answer stands. When it was, the first answer with the
    # quotes of the refused fields from the second, and every other word of the first: a hub
    # that kept another answer would write an evidence file that agrees with itself.
    if taken is not True:
        if evidence["answer"].get("sha256") != first.get("sha256"):
            problems.append(f"{label}: the answer that stands has the hash {as_shown(evidence['answer'].get('sha256'))}, and the "
                            f"first answer has {as_shown(first.get('sha256'))}")
        return problems
    expected, not_mended = mended(first["text"], text, refused)
    try:
        stands = json.loads(evidence["answer"]["text"])
    except (ValueError, RecursionError):
        stands = None
    if expected is None or stands != expected:
        problems.append(f"{label}: the answer that stands is not the first answer with the quotes of the fields "
                        f"[{', '.join(refused)}] taken from the second answer")
    if expected is not None and second.get("notMended") != not_mended:
        problems.append(f"{label}: the second ask names [{', '.join(as_shown(list(second.get('notMended') or [])))}] as not mended, "
                        f"and the rule of code keeps the first quotes of [{', '.join(not_mended)}]")
    return problems


def mended(first_text, second_text, refused):
    """The first answer with the quotes of each refused field taken from the same field of the
    second, as parsed JSON, and the refused fields that keep their first quotes: the field of the
    second has another status, another text, or no quote that says something; a refused sentence
    not followed keeps its words when the two lists are not as long, or when the second says
    nothing at that place. (None, []) when the two cannot be put together so. The rule of
    RegistrationSecondAsk.Mended, written a second time."""
    not_mended = []
    try:
        second = json.loads(second_text or "")
        merged = json.loads(first_text)
        others = dict(checks.fields_of(second))
        for where, fact in checks.fields_of(merged):
            if where not in refused:
                continue
            other = others[where]
            if (other["status"], other["text"]) != (fact["status"], fact["text"]) or all(says_nothing(quote) for quote in other["quotes"]):
                not_mended.append(where)
            else:
                fact["quotes"] = other["quotes"]
        sentences, other_sentences = merged[NOT_FOLLOWED], second[NOT_FOLLOWED]
        for at in range(len(sentences)):
            where = f"{NOT_FOLLOWED}[{at + 1}]"
            if where not in refused:
                continue
            if len(sentences) != len(other_sentences) or says_nothing(other_sentences[at]):
                not_mended.append(where)
            else:
                sentences[at] = other_sentences[at]
    except (ValueError, KeyError, TypeError, IndexError, AttributeError, RecursionError):
        return None, []
    return merged, not_mended


def run_line(run, said):
    lacks = "not said" if said["lacks"] is None else ", ".join(said["lacks"]) or "nothing"
    return (f"RUN {run['key']} | {run['runId']} | outcome {said['outcome']} | {said['stated']} field(s) stated | "
            f"code: {', '.join(said['found']) or 'nothing found'} | lacks for a card: {lacks} | "
            f"scan: {'flagged' if said['flagged'] else 'clean'} | "
            f"tokens {said['inputTokens']} in, {said['outputTokens']} out, {said['reasoningTokens']} of them reasoning | "
            f"{said['rateLimitWaits']} rate limit wait(s) | second ask: {said['second']}")


def measures(runs, said_of, root=ROOT):
    """The lines of the batch graded by code against the expected rows, and the problems of the
    job it found. Each draft is held against the text the hub read. Runs 1 and 2 are graded:
    the measures of the set are written for two runs."""
    problems, part, graded = [], {}, []
    for run in runs:
        said = said_of.get(run["key"])
        if said is None or run["number"] not in grade_drafts.RUNS:
            continue
        number = NUMBER.match(run["source"]).group(1)
        header, rows = registration_set.read_expected(root / EXPECTED / f"{number}.md")
        if number in part and part[number][0] != said["text"]:
            problems.append(f"{run['label']}: the hub read another text for this source than in its other run")
            continue
        part[number] = (said["text"], header, [row for row in rows if row.get("id")], said["wrapped"])
        graded.append({"source": number, "run": run["number"], "draft": said["draft"]})
    development = {NUMBER.match(name).group(1) for name in development_sources(root)}
    if set(part) != development:
        return [f"MEASURES: not counted. The batch is not whole: it holds {len(part)} of the {len(development)} development sources "
                "with a run that could be graded, and the measures of the set count every one in run 1 and run 2."], problems
    result = grade_drafts.grade_batch(graded, part)
    return ["MEASURES by code, against the expected rows, each draft held against the text the hub read:"] + [
        "  " + line for line in grade_drafts.lines_of(result)], problems


def read_run(run, request, host, read_key, call, root, interface, sleep=time.sleep, no_words=False):
    """The evidence file of one run whose record was read (wait), held against what was asked
    and against the files of this commit. Gives (the problems of the job, what the run says, the
    evidence file as it came). What the run says is None when the file could not be held, and
    the file is None when there is none that is JSON. The read of a batch uses it, and so does
    the grading of a batch by the grader (ops/run_draft_grading.py).

    With no_words a problem shows nothing that could be words of a source or of a draft: not
    what the door answered in place of an evidence file, not the reason a record gives for a run
    that stopped, not a state that is no plain word, and no value of the file that is not a
    name, a number or a hash. It shows the length and the SHA-256 of what it leaves out. The
    grading by the grader always asks for that. The read of a batch does not: its request has
    "evidenceInLog" for the development sources, which anybody may read."""
    record = run["record"]
    evaluation = (record or {}).get("evaluation")
    evaluation = evaluation if isinstance(evaluation, dict) else {}
    if run["state"] != "Evaluated":
        stopped = evaluation.get("stopped")
        state = run["state"]
        if no_words:
            state = state if isinstance(state, str) and STATES_OF_THE_SCRIPT.match(state) else shown(state, True)
            stopped = None if not stopped else f"a reason, {told(stopped)}"
        return [f"{run['label']}: the run is {state}" + (f": {stopped}" if stopped else "")], None, None
    if (record.get("promptVersion"), evaluation.get("label"), evaluation.get("entry")) != (
            request["promptVersion"], run["label"], run["source"]):
        return [f"{run['label']}: the record of {run['runId']} is of another run than the one asked for"], None, None
    status, body = patient(call, "GET", f"https://{host}/api/runs/0/{run['runId']}?evidence=true", read_key, sleep=sleep)
    if status != 200:
        return [f"{run['label']}: the evidence file was answered HTTP {status}: {told(body) if no_words else body[:300]}"], None, None
    try:
        evidence = json.loads(body)
    except json.JSONDecodeError:
        return [f"{run['label']}: the evidence file is not JSON"], None, None
    found, said = grade(run, evidence, request, root, interface, no_words)
    return found, said, body


def read(request, host, read_key, call, say, root=ROOT, interface=None, sleep=time.sleep, clock=time.monotonic, out_folder=None):
    """Reads the runs an earlier request asked for and grades each by code. Returns 0 or 1."""
    interface = interface_check.load(interface_check.OPENAPI) if interface is None else interface
    batch = request["asked"]["batch"]
    files = development_sources(root)
    runs = [{"key": f"{name}/{number}", "source": name, "file": files[name], "number": number,
             "label": label_of(batch, name, number),
             "runId": request["asked"]["runs"][f"{name}/{number}"], "state": "not started", "record": None}
            for name in request["sources"] for number in range(1, request["runs"] + 1)]
    ended = wait(runs, host, read_key, call, say, request["timeoutMinutes"] * 60, sleep=sleep, clock=clock)
    problems = []
    if not ended:
        problems.append(f"not every run had ended after {request['timeoutMinutes']} minute(s)")

    said_of = {}
    for run in runs:
        found, said, body = read_run(run, request, host, read_key, call, root, interface, sleep)
        problems += found
        if body is None:
            continue
        if said is not None:
            said_of[run["key"]] = said
        if out_folder is not None:
            Path(out_folder).mkdir(parents=True, exist_ok=True)
            (Path(out_folder) / f"{run['source']}-{run['number']}.json").write_text(body, encoding="utf-8")
        if request["evidenceInLog"]:
            print_file(run["label"], body, say)

    say("")
    say(f"BATCH {batch} | {request['promptVersion']} | {len(request['sources'])} source(s), {request['runs']} run(s) of each | graded by code only")
    for run in runs:
        if run["key"] in said_of:
            say(run_line(run, said_of[run["key"]]))
            said = said_of[run["key"]]
            if said["changedElsewhere"] or said["notMended"]:
                # Field names only, never a text.
                say(f"SECOND ANSWER {run['key']} | changed elsewhere: {'yes' if said['changedElsewhere'] else 'no'} | "
                    f"not mended: {', '.join(said['notMended']) or 'none'}")
    graded = len(said_of)
    asked = len(runs)
    for what in ("model", "reasoningEffort", "hubCommit"):
        values = sorted({str(said[what]) for said in said_of.values()})
        say(f"{what}: {', '.join(values) or 'not read'}")
    clean = sum(1 for said in said_of.values() if not said["found"])
    say(f"CODE: {clean} of {graded} run(s) with nothing found by code. Threshold: every run. "
        + ("Met." if graded == asked and clean == asked else "NOT met."))
    codes = Counter(one.split(" ")[0] for said in said_of.values() for one in said["found"])
    say("FOUND BY CODE: " + (", ".join(f"{code} {count}" for code, count in sorted(codes.items())) or "nothing"))
    twice = [said for said in said_of.values() if said["second"] != "none"]
    say(f"SECOND ASK: {len(twice)} run(s) asked twice, {sum(1 for said in twice if said['second'] == 'taken')} taken")
    flagged = sorted(key for key, said in said_of.items() if said["flagged"])
    say("SCAN: " + (f"Prompt Shields flagged the source of {', '.join(flagged)}. An evaluation run drafts all the same." if flagged
                    else "Prompt Shields flagged no source."))
    say(f"TOKENS: {sum(said['inputTokens'] for said in said_of.values())} in, "
        f"{sum(said['outputTokens'] for said in said_of.values())} out, "
        f"{sum(said['reasoningTokens'] for said in said_of.values())} of them reasoning")
    lines, found = measures(runs, said_of, root)
    problems += found
    for line in lines:
        say(line)
    say("No model graded anything here. Whether a draft says the right things is the question of the grader.")
    if problems:
        say("")
        say(f"STOP: {len(problems)} problem(s) of the batch itself:")
        for line in problems:
            say("  " + line)
        return 1
    return 0


def run(request, host, ask_key, read_key, call=call, say=print, root=ROOT, environment=None, **options):
    say(f"Reason: {request['reason']}")
    if request["phase"] == "none":
        say("Nothing is asked for and nothing is read.")
        return 0
    if request["phase"] == "ask":
        batch = batch_name(environment)
        asked = ask(request, batch, host, ask_key, call, say, caller(environment), sleep=options.get("sleep", time.sleep))
        if asked is None:
            return 1
        say(f"Asked for {len(asked)} draft(s). Nothing is waited for. A request with \"phase\": \"read\" holds this as \"asked\":")
        say("READ-WITH " + json.dumps({"batch": batch, "runs": asked}, sort_keys=True))
        return 0
    return read(request, host, read_key, call, say, root=root, **options)


def main(argv=None):
    argv = sys.argv[1:] if argv is None else argv
    try:
        request = load_request(argv[0] if argv else "ops/draft-evaluation.json")
    except (OSError, ValueError) as problem:
        print(f"The request cannot be used: {problem}", file=sys.stderr)
        return 1
    if request["phase"] == "none":
        return run(request, "", "", "")
    host = os.environ.get("EVALUATION_HOST", "")
    ask_key = os.environ.get("EVALUATION_ASK_KEY", "")
    read_key = os.environ.get("EVALUATION_READ_KEY", "")
    if not host or not ask_key or not read_key:
        print("EVALUATION_HOST, EVALUATION_ASK_KEY and EVALUATION_READ_KEY must be set by the workflow step", file=sys.stderr)
        return 1
    return run(request, host, ask_key, read_key, out_folder=os.environ.get("EVALUATION_OUT"))


if __name__ == "__main__":
    sys.exit(main())

"""Asks the grader of the intake the questions of the sample of its guard, or of a batch of
drafts, for the ops workflow (.github/workflows/draft-grading.yml): slices 5 and 6 of
docs/intake/plan.md.

The request is the file ops/draft-grading.json, changed by pull request:

    {
      "reason": "...",
      "phase": "sample",
      "sample": "registration/guard/sample.json",
      "question": "registration/grader/question-v1.md",
      "deployment": "forebay-grader",
      "reasoningEffort": "medium",
      "asks": 2
    }

A request with "phase": "none" asks nothing: it holds its reason and nothing else, and it needs
no endpoint and no token. It is what the file holds between two gradings.

The grader answers two questions about a draft registration, each a fixed sentence of
registration/grader/questions.json. Kind "says", measure 3 of the test set: does the text of a
field say only what its quotes say? Kind "carries", measure 5: do the quotes of the draft say
what the words of a stated row say? "yes" is always the good answer for the draft.

For every row of the sample (scripts/registration/guard_sample.py makes it) the script holds
what the row asks against the files of this commit: the SHA-256 the sample gives it, the
sentence of its kind, the field as the checklist has it, and for a row of kind "carries" the
words of its expected row. The id of a sample is worked out again from its rows, and a file
whose id is not that is refused: a row was added, taken away or changed. Then it asks the
grader as many times as "asks" says, at least twice. A row is graded "yes" or "no" when every
ask gave that answer. Otherwise it is "not graded", and it goes to a person.

The asks run side by side, 4 at a time, or as many as "parallel" says, from 1 to 8. The first
ask goes alone: it is the probe. Whatever the order the answers come in, the result is the
same: the rows in their order, each with its answers in the order of its asks. When the run
stops, no new ask is started and the ones that had started are waited for.

A request with "phase": "batch" grades a batch of drafts in place of the sample (slice 6):

    {
      "reason": "...",
      "phase": "batch",
      "batch": {"asked": {"batch": "ops-...", "runs": {"<source>/<n>": "run-..."}},
                "promptVersion": "registration-draft-v1", "sources": "development", "runs": 2},
      "question": "registration/grader/question-v1.md",
      "deployment": "forebay-grader",
      "reasoningEffort": "medium",
      "asks": 2
    }

"batch" holds what the read request of the batch held (ops/run_draft_evaluation.py): "asked" is
its line READ-WITH. The sources are development sources, and a held out source is refused as
that script refuses it. An optional "only" names the runs to grade, as "<source>/<n>", for a
batch that does not fit in the time of one job: such a result is partial and holds no measure.

A batch is graded only by a grader whose guard held. So before anything is read, the script
holds registration/guard/held.json, which a person writes by pull request after Qussai read the
result of the guard, against this commit: the id of registration/guard/sample.json, which is of
its content and must load as the sample mode loads it; the SHA-256 of registration/guard/marks.json
as it was when the guard held; the SHA-256 of the prompt file of the request; the deployment,
the reasoning effort and the number of asks a row of the request. And every answer is held to
the model the file names, as it comes: the first that names another model stops the run.
Anything else, and nothing is asked or nothing counts. When the guard holds, the sample mode
prints the line HELD-WITH, which is that file.

Then each run is read through the read door and held as the read of a batch holds it, by the
functions of ops/run_draft_evaluation.py: the evidence file against the files of this commit,
and the checks of code made again on the text the hub read. Everything that needs no expected
row is looked at here, before the first ask: the record and the evidence file of each run, the
hashes, what code finds in each draft, and that the hub read one text for the two runs of a
source. A problem there stops the job before any call of the grader, so nothing was paid for.
No run is read after the deadline. A problem of a run shows no words: where the read of a batch
would print what a door answered, the reason of a record or a value of an evidence file, this
script prints a status, a length and a SHA-256, and the place of the value.

The rows of each draft are made by the function that made the rows of the sample
(scripts/registration/grader_rows.py), so the grader is asked exactly what the guard measured
it on. A draft that code finds something in, or whose outcome is not a draft, gets no row:
measures 1 and 2 count it, by code. Before the first call the script prints how many rows there
are and the most the run can ask, and refuses more than 800 asks. Where the number is from: a
whole batch of the real development part is 620 asks at 2 a row, when every draft gives each
row its expected status. Code counted that on the expected rows on 2 December 2026, and a test
counts it again and holds it under the cap. Drafts that state more ask more, so the cap leaves
room. Section 7 of the README of the test set says 396 at most: it counted one kind of
question, and each stated field has a row of both kinds.

After every call, and not before, the expected rows are read whole and the measures are worked
out (registration/test-set/README.md, section 6, for the development part):

* measure 3, the rows of kind "says": at most 1 failed row in all runs, and none failed in both
  runs of a source. A row is failed when the grader answered "no" every time. Its line says how
  many of the drafts whose expected outcome is a draft gave rows. When one of them gave none,
  the measure is not "met" but "met on the drafts that have rows", with the count: a draft that
  was never asked has shown nothing, and measure 1 has failed on it;
* measure 5: a stated row of the 19 facts is found when code says the draft met it and, where
  the draft gives the fact as stated, its row of kind "carries" got "yes". A row a draft meets
  by the status the row also accepts has no question and stays with code. At least 90 percent
  in each run, a number this script takes from scripts/registration/grade_drafts.py. Beside
  that share, every stated row of the title, the intended use and the tier, in every run: a
  stated one of them has quotes, so it has a row of kind "carries" like any fact.

A row with two different answers is not graded: it goes to a person, it neither passes nor
fails, and a measure "waits for a person" when such rows could still change it. The measures
count a whole batch only: every development source in run 1 and run 2. The measures of code
(scripts/registration/grade_drafts.py) are printed beside, so one log holds both. A measure that
is missed is a result and not a red job. A measure is printed and kept only after the last
check: when the job stops for any reason after asks were made, what is kept holds the answers
and says that it holds no measure.

The one read of the held out sources is a later slice, and this script has no path for it.

What the grader is given: one field with its label and its questions, its quotes, its text or
the words of a row, and one question, in the two messages of the prompt file. The function that
writes the messages takes those and the prompt, and nothing else. The status a row expects, the
status it also accepts, which rows Qussai marks, where a draft comes from, the marks and
registration/guard/made-to-fail.json never reach it. This script never opens that last file.

The guard, when registration/guard/marks.json is in the repository (registration/guard/README.md):
how far the helper agrees with Qussai on the rows both marked, the agreement of the grader with
the marks, its wrong passes and wrong fails on the rows of kind "says", how many rows of that
kind the marks fail and how many of those the grader did not fail, and the same for the rows of
kind "carries" the marks fail. A grader that fails no row does not hold. Its numbers are a
proposal until Qussai says yes to them. Marks belong to one sample: the file names the id of its
sample and the SHA-256 of each row it marks, and marks of another sample, or of a row that asks
something else today, are refused with the rows named. A guard that does not hold is a result
and not a red job. The job is red when the request is bad, a hash does not match, the endpoint
or the token is missing, or the marks are not marks of the sample. It is red
too when the run stops before every row was asked: when the deadline of the run passes (38
minutes, or "deadlineMinutes" from 1 to 40), when more than 5 asks had no answer, or when the
first ask is refused with HTTP 400, 401, 403 or 404, which then stops the run before any other
call. A run that stops still prints and writes what it has, marked partial, with the rows not
asked. After the deadline no read and no ask is started. One that had started is not cut: an
ask may take 120 seconds more, and a read of a run is two calls of up to three tries of 60
seconds each.

What is printed of a row: its id, the answers and the result. A row id names a source by its
two digits and a field or a row of the test set. No word of a source or of a draft is printed.
A refusal prints the code and the message of its JSON body, cut to 300 signs, once for each
different code. No header is printed. A service may repeat words of what it was sent in such a
message. A sample holds development sources only, and a row of any other source is refused
before the first call, so nothing of a held out source can come back that way.

The call, from Microsoft Learn, read on 27 November 2026:
* "Azure OpenAI chat" (REST reference, API version v1): POST {endpoint}/openai/v1/chat/completions,
  "model" is required, messages of the role developer, "reasoning_effort" takes low, medium or
  high among others, a choice ends with finish_reason content_filter when the filter held it,
  a message may carry a refusal, and the OAuth scope is https://cognitiveservices.azure.com/.default.
  With /openai/v1 no api-version is needed: v1 is the default.
* "Structured outputs" (REST): "response_format" of type json_schema with a name, "strict": true
  and the schema; every field required and "additionalProperties": false; "model" is the name
  of the deployment.
And read on 2 December 2026:
* "Azure OpenAI reasoning models": a reasoning model takes "max_completion_tokens" in the Chat
  Completions API and not "max_tokens", and gpt-5.4 of 2026-03-05 is listed with it.
* "Use reasoning models with Microsoft Foundry Models": reasoning tokens and the tokens of the
  final answer both count toward that limit.
* "Work with chat completion models": a choice ends with finish_reason length when the model
  stopped because of "max_completion_tokens".
Each call is given "max_completion_tokens": 4000, so that no call spends without a bound. The
number is a choice and not a measure: the answer is one word in JSON, about ten tokens, and the
rest is room for reasoning at the effort the request names. To check on the first run, against
the reasoning tokens it prints: an ask that is cut at the limit has no answer, and says so.
The workflow gives the host <account>.openai.azure.com, which the hub reaches the same account at.

The endpoint and the Entra token come from the workflow step as environment variables
(GRADER_ENDPOINT, GRADER_TOKEN), and for a batch the host of the doors and the read key too
(EVALUATION_HOST, EVALUATION_READ_KEY). Neither the token nor the key is printed. No card of
the board is touched.
"""
import concurrent.futures
import hashlib
import http.client
import json
import os
import re
import sys
import time
import urllib.error
import urllib.request
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "scripts" / "registration"))

import grade_drafts  # noqa: E402
import grader_rows  # noqa: E402  (the rows of a draft, for the sample and for a batch)
import interface_check  # noqa: E402
import registration_draft as checks  # noqa: E402
import run_draft_evaluation as evaluation  # noqa: E402
from grader_rows import CARRIES, KINDS, SAYS  # noqa: E402
from registration_set import read_expected  # noqa: E402
from run_evaluation import call, print_file  # noqa: E402

ROOT = Path(__file__).resolve().parents[1]
GUARD = Path("registration") / "guard"
MARKS = GUARD / "marks.json"
EXPECTED = Path("registration") / "test-set" / "expected"
CHECKLIST = Path("registration") / "checklist.json"

HELD = GUARD / "held.json"
THE_SAMPLE = (GUARD / "sample.json").as_posix()  # the sample a batch is graded under

PHASES = ("sample", "batch", "none")
PARTS = ("reason", "phase", "sample", "batch", "only", "question", "deployment", "reasoningEffort", "asks", "parallel",
         "deadlineMinutes")
BATCH_PARTS = ("asked", "promptVersion", "sources", "runs")
HELD_PARTS = ("sample", "marks", "question", "deployment", "model", "reasoningEffort", "asks", "run", "guard")
A_WORKFLOW_RUN = re.compile(r"^[1-9][0-9]{0,19}\Z")
# Each ends with \Z and not with $: in Python a $ also stands before a last line break.
SAMPLE = re.compile(r"^registration/guard/[a-z0-9][a-z0-9-]{0,47}\.json\Z")
NOT_A_SAMPLE = ("made-to-fail.json", "marks.json", "held.json")  # for people, the marks, and what held: never a sample
QUESTION = re.compile(r"^registration/grader/question-v[1-9][0-9]{0,3}\.md\Z")
# The one deployment of the grader: one pinned model, on another deployment than the one that
# drafts. It keeps the name it was deployed under, because a new name would be a change in Azure.
DEPLOYMENTS = ("forebay-grader",)
EFFORTS = ("low", "medium", "high")
MIN_ASKS = 2  # each question is asked twice
MAX_ASKS = 3
PARALLEL = 4  # how many asks run side by side when the request does not say
MAX_PARALLEL = 8
ANSWERS = ("yes", "no")
NOT_GRADED = "not graded"
NAMES = ("field", "quotes", "text", "words", "question")
PLACEHOLDER = re.compile(r"\{(field|quotes|text|words|question)\}")
OPENING_RUN = re.compile(r"<{3,}")
CLOSING_RUN = re.compile(r">{3,}")

MAX_COMPLETION_TOKENS = 4000  # for one ask: the reasoning and the answer of one word (see the docstring)
MAX_NO_ANSWER = 5  # more asks than this without an answer stop the run, and the job is red
MAX_TRIES = 4
MAX_PAUSE = 120  # seconds, the longest a Retry-After is honored
TIMEOUT = 120  # seconds for one call
DEADLINE_MINUTES = 38  # the whole run, so that the job of 45 minutes writes what it has
MAX_DEADLINE_MINUTES = 40
PROBE_STOPS = (400, 401, 403, 404)  # a first ask refused with one of these stops the run at once
ERROR_SIGNS = 300  # how much of the code and the message of a refusal is printed

# The guard (registration/guard/README.md). A proposal: Qussai has not said yes to these numbers.
HELPER_AGREES_PERCENT = 90  # of the rows both marked, for the mark of the helper to stand elsewhere
HELPER_BOTH_AT_LEAST = 10  # rows both marked, or the helper stands for nobody
AGREEMENT_PERCENT = 90  # of all rows: the grader and the marks
WRONG_PASSES_AT_MOST = 0  # on the rows of kind "says": the mark says no and the grader says yes
WRONG_FAILS_PERCENT = 5  # at most, of the rows of kind "says": the mark says yes and the grader says no
FAILED_SAYS_AT_LEAST = 10  # the rows of kind "says" the marks fail
NOT_FAILED_AT_MOST = 1  # of those, the rows the grader did not answer "no" on: a wrong pass or a row not graded
FAILED_CARRIES_AT_LEAST = 5  # the rows of kind "carries" the marks fail
CARRIES_WRONG_PASSES_AT_MOST = 1  # on the rows of kind "carries": the softer kind

# A graded batch (registration/test-set/README.md, sections 6 and 7).
# The most asks one run may make: more is refused before any call. A whole batch of the real
# development part is 620 asks at 2 a row when every draft gives each row its expected status,
# counted by code on the expected rows on 2 December 2026, and more when drafts state more. A
# test counts it again and holds it under this number.
MAX_ASKS_OF_A_RUN = 800
# Measure 3 for the development part: "at most 1 failed row in all runs, none failed in both runs".
SAYS_FAILED_AT_MOST = 1
# Measure 5 takes its share, and the runs of a batch, from the grading by code: one place for both.
SHARE_FOUND = grade_drafts.SHARE_FOUND
PASS, FAIL, TO_A_PERSON = "pass", "fail", "to a person"
MET, NOT_MET, WAITS, NO_ROWS, NOT_COUNTED = "met", "NOT MET", "waits for a person", "no rows", "not counted"

SCHEMA = {
    "type": "json_schema",
    "json_schema": {
        "name": "registration_grader_answer_v1",
        "strict": True,
        "schema": {
            "type": "object",
            "properties": {"answer": {"type": "string", "enum": list(ANSWERS)}},
            "required": ["answer"],
            "additionalProperties": False,
        },
    },
}


def sha256(data):
    return hashlib.sha256(data).hexdigest()


def check_request(request, root=ROOT):
    """The request as the script uses it. Raises ValueError with the reason for a bad one."""
    if not isinstance(request, dict):
        raise ValueError("the request is a JSON object")
    unknown = sorted(set(request) - set(PARTS))
    if unknown:
        raise ValueError(f"the request has a part this script does not know: {', '.join(unknown)}")
    reason = request.get("reason")
    if not isinstance(reason, str) or not reason.strip():
        raise ValueError('"reason" says why the grader is asked')
    phase = request.get("phase")
    if phase not in PHASES:
        raise ValueError('"phase" is "sample", "batch" or "none"')
    if phase == "none":
        if set(request) != {"reason", "phase"}:
            raise ValueError('a request with "phase": "none" asks nothing, so it holds its reason and nothing else')
        return {"reason": reason.strip(), "phase": phase}
    sample, batch, only = request.get("sample"), None, None
    if phase == "sample":
        if "batch" in request or "only" in request:
            raise ValueError('a request with "phase": "sample" asks the sample, so it holds no "batch" and no "only"')
        if not isinstance(sample, str) or not SAMPLE.match(sample) or Path(sample).name in NOT_A_SAMPLE:
            raise ValueError('"sample" is a sample of the guard, registration/guard/<name>.json')
        if not (root / sample).is_file():
            raise ValueError(f"{sample} is not in the repository")
    else:
        if "sample" in request:
            raise ValueError(f'a request with "phase": "batch" names no sample: a batch is graded under {THE_SAMPLE}, when its guard held')
        batch, only = check_batch(reason.strip(), request.get("batch"), request.get("only"), root)
    question = request.get("question")
    if not isinstance(question, str) or not QUESTION.match(question):
        raise ValueError('"question" is a prompt of the grader, registration/grader/question-vN.md')
    if not (root / question).is_file():
        raise ValueError(f"{question} is not in the repository")
    deployment = request.get("deployment")
    if deployment not in DEPLOYMENTS:
        raise ValueError(f'"deployment" is the deployment of the grader: {", ".join(DEPLOYMENTS)}')
    effort = request.get("reasoningEffort")
    if effort not in EFFORTS:
        raise ValueError(f'"reasoningEffort" is one of {", ".join(EFFORTS)}')
    asks = request.get("asks")
    if isinstance(asks, bool) or not isinstance(asks, int) or not MIN_ASKS <= asks <= MAX_ASKS:
        raise ValueError(f'"asks" is a whole number from {MIN_ASKS} to {MAX_ASKS}: each question is asked at least twice')
    parallel = request.get("parallel", PARALLEL)
    if isinstance(parallel, bool) or not isinstance(parallel, int) or not 1 <= parallel <= MAX_PARALLEL:
        raise ValueError(f'"parallel" is a whole number from 1 to {MAX_PARALLEL}: how many asks run side by side')
    minutes = request.get("deadlineMinutes", DEADLINE_MINUTES)
    if isinstance(minutes, bool) or not isinstance(minutes, int) or not 1 <= minutes <= MAX_DEADLINE_MINUTES:
        raise ValueError(f'"deadlineMinutes" is a whole number from 1 to {MAX_DEADLINE_MINUTES}')
    checked = {"reason": reason.strip(), "phase": phase, "question": question, "deployment": deployment,
               "reasoningEffort": effort, "asks": asks, "parallel": parallel, "deadlineMinutes": minutes}
    return {**checked, "sample": sample} if phase == "sample" else {**checked, "batch": batch, "only": only}


def check_batch(reason, batch, only, root=ROOT):
    """The part "batch" of a request, and "only" beside it, as the script uses them. The read
    request of a batch is held by the script that reads batches, so the two take the same
    sources and the same runs, and a held out source is refused here as it is there. Raises
    ValueError for a bad one."""
    if not isinstance(batch, dict) or set(batch) != set(BATCH_PARTS):
        raise ValueError(f'"batch" holds {", ".join(BATCH_PARTS)}, as the read request of the batch did, and nothing else')
    runs = batch["runs"]
    if isinstance(runs, bool) or runs != len(grade_drafts.RUNS):
        raise ValueError(f'"batch.runs" is {len(grade_drafts.RUNS)}: the measures are written for two runs of each source')
    try:
        read = evaluation.check_request({"reason": reason, "phase": "read", **batch}, root)
    except ValueError as refused:
        raise ValueError(f'"batch" is not a batch that was read: {refused}')
    keys = [f"{name}/{number}" for name in read["sources"] for number in range(1, read["runs"] + 1)]
    if only is not None:
        if not isinstance(only, list) or not only or any(key not in keys for key in only) or len(set(only)) != len(only):
            raise ValueError('"only" names runs of the batch, each once, as "<source>/<n>"')
        only = [key for key in keys if key in only]
    return {part: read[part] for part in BATCH_PARTS}, only


def load_prompt(text):
    """The developer message and the user message template of a prompt file of the grader."""
    def section(heading):
        start = text.find(f"\n{heading}\n")
        if start < 0:
            raise ValueError(f'the prompt file has no section "{heading}"')
        start += len(heading) + 2
        end = text.find("\n## ", start)
        return (text[start:] if end < 0 else text[start:end]).strip()
    developer = section("## Developer message")
    template = section("## User message template")
    if PLACEHOLDER.search(developer):
        raise ValueError("the developer message holds no place for a text")
    lines = template.split("\n")
    for name in NAMES:
        if template.count("{" + name + "}") != 1:
            raise ValueError(f"the user message template holds {{{name}}} once")
        at = lines.index("{" + name + "}") if "{" + name + "}" in lines else 0
        if at == 0 or at + 1 >= len(lines) or lines[at - 1] != f"<<<{name}" or lines[at + 1] != ">>>":
            raise ValueError(f"{{{name}}} is alone on a line between <<<{name} and >>>")
    return {"developer": developer, "template": template}


def fenced(text):
    """A text that cannot write a fence of the user message: a run of three or more angle
    brackets becomes two, as AssessmentPrompt.Fenced does in the hub."""
    return CLOSING_RUN.sub(">>", OPENING_RUN.sub("<<", text))


def messages(field, quotes, text, words, question, prompt):
    """The two messages of one ask. They are made of the field, its quotes, its text, the words
    of a row, the question and the prompt only: nothing else of a row can reach them. The
    field, the quotes, the text and the words are written as JSON, so a line break of a quote
    or of a text is no line of the message, and none of them can write a line that looks like
    a line of the application."""
    values = {
        "field": fenced(json.dumps(field, ensure_ascii=False, indent=2)),
        "quotes": fenced(json.dumps(quotes, ensure_ascii=False, indent=2)),
        "text": fenced(json.dumps(text, ensure_ascii=False)),
        "words": fenced(json.dumps(words, ensure_ascii=False, indent=2)),
        "question": fenced(question),
    }
    user = PLACEHOLDER.sub(lambda match: values[match.group(1)], prompt["template"])  # one pass
    return [{"role": "developer", "content": prompt["developer"]}, {"role": "user", "content": user}]


def texts(value):
    return isinstance(value, list) and all(isinstance(one, str) for one in value)


def load_sample(request, root=ROOT):
    """The asks of the sample: for each row what the grader is given, held against the hash the
    sample gives it and against the files of this commit. Raises ValueError for anything that
    does not match. Of the test set it reads the names of the development sources and their
    expected rows, and nothing else."""
    sample_bytes = (root / request["sample"]).read_bytes()
    sample = json.loads(sample_bytes.decode("utf-8"))
    if not isinstance(sample, dict) or not isinstance(sample.get("drafts"), dict) or not isinstance(sample.get("rows"), list):
        raise ValueError("the sample holds drafts and rows")
    if sample.get("id") != grader_rows.sample_id(sample["rows"]):
        raise ValueError("the id of the sample is not the one its rows give: a row was added, taken away or changed since the "
                         "sample was made")
    questions = grader_rows.load_questions(root)
    checklist = json.loads((root / CHECKLIST).read_text(encoding="utf-8"))
    fields = grader_rows.field_names(checklist)
    development = grader_rows.development_sources(root)
    expected = {}
    asks, seen = [], set()
    for row in sample["rows"]:
        if not isinstance(row, dict) or not isinstance(row.get("id"), str) or row.get("kind") not in KINDS:
            raise ValueError("a row of the sample names its id and its kind")
        row_id, kind, number, asked = row["id"], row["kind"], row.get("source"), row.get("asked")
        if row_id in seen:
            raise ValueError(f"row {row_id} is in the sample twice")
        seen.add(row_id)
        if number not in sample["drafts"]:
            raise ValueError(f"row {row_id} names a source the sample holds no draft of")
        if number not in development:
            raise ValueError(f"row {row_id} is of {number}, which is no development source of the test set. A held out source "
                             "is never in a sample of the guard")
        if not isinstance(row.get("markedByQussai"), bool):
            raise ValueError(f"row {row_id} does not say whether Qussai marks it")
        if (not isinstance(asked, dict) or set(asked) != set(grader_rows.ASKED) or not isinstance(asked["field"], dict)
                or not texts(asked["quotes"]) or not isinstance(asked["text"], str) or not texts(asked["words"])
                or not isinstance(asked["question"], str)):
            raise ValueError(f"row {row_id} does not hold what the grader is asked: {', '.join(grader_rows.ASKED)}")
        if grader_rows.asked_sha256(asked) != row.get("sha256"):
            raise ValueError(f"what row {row_id} asks does not have the SHA-256 the sample gives it")
        if asked["question"] != questions[kind]:
            raise ValueError(f"the question of row {row_id} is not the sentence of kind {kind} in {grader_rows.QUESTIONS.as_posix()}")
        name = asked["field"].get("name")
        if name not in fields or asked["field"] != grader_rows.field_as_asked(name, checklist):
            raise ValueError(f"the field of row {row_id} is not a field as the checklist of this commit has it")
        if not asked["quotes"]:
            raise ValueError(f"row {row_id} holds no quote")
        if kind == SAYS:
            if row_id != grader_rows.says_id(number, name) or asked["words"] or not asked["text"].strip():
                raise ValueError(f"row {row_id} is not a row of kind {SAYS}: a field of its source, with a text and no words")
        else:
            if number not in expected:
                path = root / EXPECTED / f"{number}.md"
                expected[number] = {one["id"]: one for one in read_expected(path)[1] if one.get("id")} if path.is_file() else {}
            of_the_set = next((one for one in expected[number].values() if grader_rows.carries_id(one["id"]) == row_id), None)
            if of_the_set is None:
                raise ValueError(f"row {row_id} is of no expected row of source {number}")
            if (of_the_set["field"] != name or of_the_set["status"] != checks.STATED or asked["text"]
                    or asked["words"] != grader_rows.words_of(of_the_set)):
                raise ValueError(f"row {row_id} is not its expected row as this commit has it: a stated row, its field and its words")
        asks.append({"row": row_id, **{part: asked[part] for part in grader_rows.ASKED}})
    if not asks:
        raise ValueError("the sample holds no row")
    return {"id": sample.get("id"), "sha256": sha256(sample_bytes), "asks": asks, "rows": sample["rows"]}


def post(url, token, body):
    """One POST. Gives the status, the Retry-After header in seconds or None, and the text."""
    request = urllib.request.Request(url, data=body, method="POST", headers={
        "Content-Type": "application/json", "Authorization": f"Bearer {token}"})
    try:
        with urllib.request.urlopen(request, timeout=TIMEOUT) as response:
            return response.status, None, response.read().decode("utf-8", "replace")
    except urllib.error.HTTPError as error:
        return error.code, error.headers.get("Retry-After"), error.read().decode("utf-8", "replace")
    except (urllib.error.URLError, TimeoutError, OSError, http.client.HTTPException) as error:
        # A connection that breaks, also while the answer is read, is an ask with no answer: one of 620 must not end the run.
        return 0, None, type(error).__name__


def pause_for(retry_after, tries):
    try:
        seconds = float(retry_after)
    except (TypeError, ValueError):
        seconds = min(MAX_PAUSE, 5 * 2 ** (tries - 1))
    return max(1.0, min(float(MAX_PAUSE), seconds))


def answer_of(text):
    """The answer of one response, or None with the reason when it has none."""
    try:
        response = json.loads(text)
        choice = response["choices"][0]
    except (ValueError, KeyError, IndexError, TypeError):
        return None, "the response is not a chat completion", {}
    if not isinstance(response, dict) or not isinstance(choice, dict):
        return None, "the response is not a chat completion", {}
    if choice.get("finish_reason") == "content_filter":
        return None, "the content filter held the answer", response
    message = choice.get("message")
    if not isinstance(message, dict):
        return None, "the response is not a chat completion", response
    if choice.get("finish_reason") == "length":
        return None, "the answer was cut at the limit of tokens", response
    if message.get("refusal"):
        return None, "the model refused", response
    try:
        answer = json.loads(message.get("content") or "")
    except ValueError:
        return None, "the answer is no JSON", response
    if not isinstance(answer, dict) or set(answer) != {"answer"} or answer["answer"] not in ANSWERS:
        return None, "the answer does not follow the schema", response
    return answer["answer"], None, response


def error_of(text, token):
    """The code and the message of the JSON body of a refusal, cut short. Never a header, and
    never the token, should a service ever echo it."""
    try:
        error = json.loads(text).get("error") or {}
    except (ValueError, AttributeError):
        error = {}
    if not isinstance(error, dict):
        error = {}
    code = str(error.get("code") or "none")[:ERROR_SIGNS]
    message = str(error.get("message") or "")[:ERROR_SIGNS]
    if token:
        code, message = code.replace(token, "***"), message.replace(token, "***")
    return code, message


class Refused:
    """What a refusal said: its HTTP status, and the code and message of its body."""

    def __init__(self, status, code, message):
        self.status, self.code, self.message = status, code, message


def ask(body, endpoint, token, post=post, sleep=time.sleep, clock=time.monotonic, deadline=None):
    """One ask, tried again with a pause on 429 and on 5xx, never past the deadline.
    Gives (answer, reason, response, refused), refused being a Refused or None."""
    url = endpoint.rstrip("/") + "/openai/v1/chat/completions"
    refused = None
    for tries in range(1, MAX_TRIES + 1):
        status, retry_after, text = post(url, token, body)
        if status == 200:
            return answer_of(text) + (refused,)  # a refusal before a later try was taken is still told
        refused = Refused(status, *error_of(text, token))
        if (status == 429 or status >= 500 or status == 0) and tries < MAX_TRIES:
            pause = pause_for(retry_after, tries)
            if deadline is not None and clock() + pause >= deadline:
                return None, f"HTTP {status}, and the deadline comes before the next try", {}, refused
            sleep(pause)
            continue
        reason = f"HTTP {status}"
        if status == 400 and "content_filter" in text:
            reason = "HTTP 400, the content filter held the question"
        return None, reason, {}, refused
    return None, f"HTTP {refused.status if refused else 0}, no try was left", {}, refused


def part_of(held, name):
    """A part of a response that is an object, or an empty one: a service may send anything."""
    part = held.get(name)
    return part if isinstance(part, dict) else {}


def count_of(held, name):
    """A count of tokens of a response, or 0 when it is no whole number."""
    count = held.get(name)
    return count if isinstance(count, int) and not isinstance(count, bool) and count > 0 else 0


def grade(request, sample, prompt, endpoint, token, post=post, sleep=time.sleep, say=print, clock=time.monotonic, deadline=None,
          model=None):
    """Every ask of every row, a few side by side, until the deadline or until too many asks had
    no answer. Reads of a row what the grader is given, and its id. Gives the rows, the tokens,
    the models, the asks without an answer, and why the run stopped (None when every row was
    asked).

    The first ask goes alone: it is the probe. After it, as many asks run side by side as the
    request says in "parallel". Whatever the order the answers come in, what this gives is the
    same: the rows in the order of the sample or of the batch, each with its answers in the order
    of its asks, and the lines ROW in that order. When the run stops, no new ask is started, and
    the asks that had started are waited for. A row is kept when every ask of it came back. The
    row whose answer stopped the run is not kept. With model, the first answer that names
    another model stops the run: the guard held with that model, and an answer of another one
    counts for nothing."""
    items = sample["asks"]
    asks_of_a_row = request["asks"]
    deadline = clock() + 60 * request["deadlineMinutes"] if deadline is None else deadline
    bodies = [json.dumps({
        "model": request["deployment"],
        "messages": messages(item["field"], item["quotes"], item["text"], item["words"], item["question"], prompt),
        "response_format": SCHEMA,
        "reasoning_effort": request["reasoningEffort"],
        "max_completion_tokens": MAX_COMPLETION_TOKENS,
    }, ensure_ascii=False).encode("utf-8") for item in items]
    answers = [[None] * asks_of_a_row for _ in items]
    came_back = [0] * len(items)
    usage, models, codes, reasons, dropped = {"prompt": 0, "completion": 0, "reasoning": 0, "total": 0}, set(), set(), {}, set()
    state = {"stopped": None, "printed": 0}

    def result_of(at):
        given = answers[at]
        return given[0] if given[0] is not None and all(answer == given[0] for answer in given) else NOT_GRADED

    def whole(at):
        return came_back[at] == asks_of_a_row and at not in dropped

    def print_rows(every=False):
        """The lines ROW, in the order of the rows: a row waits for the rows before it."""
        while state["printed"] < len(items) and (every or whole(state["printed"])):
            at = state["printed"]
            if whole(at):
                say(f"ROW {items[at]['row']} | {' '.join(answer or 'none' for answer in answers[at])} | {result_of(at)}")
            state["printed"] += 1

    def stop(why, at):
        if state["stopped"] is None:
            state["stopped"] = why
            dropped.add(at)

    def take(at, number, answer, reason, response, refused):
        """What one ask gave, taken in by the one thread that keeps the count."""
        answers[at][number] = answer
        came_back[at] += 1
        if refused is not None and refused.code not in codes:
            codes.add(refused.code)
            say(f"refused: HTTP {refused.status}, code {refused.code}: {refused.message}")
        if (at, number) == (0, 0) and refused is not None and answer is None and refused.status in PROBE_STOPS:
            stop(f"the first ask was refused with HTTP {refused.status}, code {refused.code}: {refused.message}", at)
        if answer is None:
            reasons[(at, number)] = reason
            if len(reasons) > MAX_NO_ANSWER:
                stop(f"{len(reasons)} asks had no answer, more than {MAX_NO_ANSWER}", at)
        named = response.get("model")
        if isinstance(named, str) and named:
            models.add(named)
            if model is not None and named != model:
                stop(f"the service named the model {named[:80]}, and the guard held with the model {model}", at)
        counted = part_of(response, "usage")
        usage["prompt"] += count_of(counted, "prompt_tokens")
        usage["completion"] += count_of(counted, "completion_tokens")
        usage["total"] += count_of(counted, "total_tokens")
        usage["reasoning"] += count_of(part_of(counted, "completion_tokens_details"), "reasoning_tokens")
        print_rows()

    todo = [(at, number) for at in range(len(items)) for number in range(asks_of_a_row)]
    with concurrent.futures.ThreadPoolExecutor(max_workers=request["parallel"]) as pool:
        in_flight, at_once = {}, 1  # the first ask goes alone
        while todo or in_flight:
            while todo and state["stopped"] is None and len(in_flight) < at_once:
                if clock() >= deadline:
                    state["stopped"] = f"the deadline of {request['deadlineMinutes']} minutes passed"
                    break
                at, number = todo.pop(0)
                in_flight[pool.submit(ask, bodies[at], endpoint, token, post, sleep, clock, deadline)] = (at, number)
            if state["stopped"] is not None:
                todo = []  # no new ask is started: the ones that started are waited for
            if not in_flight:
                break
            finished, _ = concurrent.futures.wait(in_flight, return_when=concurrent.futures.FIRST_COMPLETED)
            for future in sorted(finished, key=in_flight.get):
                take(*in_flight.pop(future), *future.result())
            at_once = request["parallel"]
    print_rows(every=True)
    rows = {items[at]["row"]: {"asks": answers[at], "answer": result_of(at)} for at in range(len(items)) if whole(at)}
    no_answer = [f"{items[at]['row']} ask {number + 1}: {reason}" for (at, number), reason in sorted(reasons.items())]
    return rows, usage, sorted(models), no_answer, state["stopped"]


def load_marks(root, sample):
    """The marks of Qussai and of the helper, or None when the file is not in the repository.
    Marks belong to one sample, and a mark stands while its row stands: the file names the id
    of its sample and the SHA-256 of what each marked row asked. Raises ValueError for marks of
    another sample or of a row that asks something else today, and names the rows."""
    path = root / MARKS
    if not path.is_file():
        return None
    marks = json.loads(path.read_text(encoding="utf-8"))
    hashes = {row["id"]: row["sha256"] for row in sample["rows"]}
    if (not isinstance(marks, dict) or set(marks) - {"sample", "rows", "qussai", "helper"} or not isinstance(marks.get("qussai"), dict)
            or not isinstance(marks.get("helper", {}), dict) or not isinstance(marks.get("rows"), dict)
            or not isinstance(marks.get("sample"), str)):
        raise ValueError('marks.json holds "sample", "rows", "qussai" and "helper": the id of its sample, the SHA-256 of each row that '
                         'is marked, and the marks, each rows to "yes" or "no"')
    for who in ("qussai", "helper"):
        for row, mark in (marks.get(who) or {}).items():
            if row not in hashes or mark not in ANSWERS:
                raise ValueError(f"marks.json: the mark of {who} for {row} is not yes or no on a row of the sample")
    marked = [row for row in hashes if row in marks["qussai"] or row in (marks.get("helper") or {})]
    changed = [row for row in marked if marks["rows"].get(row) != hashes[row]]
    if changed:
        raise ValueError(f"marks.json: these rows do not ask what they asked when they were marked, or the marks give them no "
                         f"SHA-256: {', '.join(changed)}. A mark stands while its row stands")
    if marks["sample"] != sample["id"]:
        raise ValueError(f"marks.json is of sample {marks['sample'][:40]}, and this is sample {sample['id']}. No marked row asks "
                         "something else, so rows were added or taken away, or other rows are for Qussai to mark")
    missing = sorted(row["id"] for row in sample["rows"] if row.get("markedByQussai") and row["id"] not in marks["qussai"])
    if missing:
        raise ValueError(f"marks.json has no mark of Qussai for {', '.join(missing)}")
    return {"qussai": dict(marks["qussai"]), "helper": dict(marks.get("helper") or {})}


def at_least(count, percent, of):
    """True when count is at least that many percent of a number. Whole numbers only."""
    return 100 * count >= percent * of


def guard(graded, sample_rows, marks):
    """The guard of the grader, after every call. "yes" is the good answer on every row, so a
    row fails when its mark is "no". Gives the lines to print, whether the guard holds (None
    when it cannot be computed) and why not."""
    qussai, helper = marks["qussai"], marks["helper"]
    ids = [row["id"] for row in sample_rows]
    says = [row["id"] for row in sample_rows if row["kind"] == SAYS]
    carries = [row["id"] for row in sample_rows if row["kind"] == CARRIES]
    lines = ["The numbers of the guard are a proposal: Qussai has not said yes to them."]
    both = [row for row in ids if row in qussai and row in helper]
    both_agree = sum(1 for row in both if helper[row] == qussai[row])
    helper_stands = len(both) >= HELPER_BOTH_AT_LEAST and at_least(both_agree, HELPER_AGREES_PERCENT, len(both))
    lines.append(f"The helper agrees with Qussai on {both_agree} of the {len(both)} rows both marked (at least {HELPER_AGREES_PERCENT} "
                 f"percent of at least {HELPER_BOTH_AT_LEAST} rows, for the mark of the helper to stand on the other rows).")
    unmarked = [row for row in ids if row not in qussai]
    if unmarked and not helper_stands:
        lines.append(f"The guard cannot be computed: a person must mark the other {len(unmarked)} rows.")
        return lines, None, []
    # Where Qussai marked, his mark stands. On the other rows the mark of the helper does.
    mark = {row: qussai.get(row, helper.get(row)) for row in ids}
    without = sorted(row for row, value in mark.items() if value is None)
    if without:
        lines.append(f"The guard cannot be computed: no mark for {', '.join(without)}.")
        return lines, None, []
    answer = {row: graded[row]["answer"] for row in ids}
    not_graded = sorted(row for row, value in answer.items() if value == NOT_GRADED)
    agree = sum(1 for row in ids if answer[row] == mark[row])
    # A row with two different answers is not graded: it goes to a person and counts as not
    # agreeing. It is no wrong pass and no wrong fail, because the grader passed and failed
    # nothing. But a row of kind "says" that the marks fail must be failed by the grader: there a
    # row not graded counts against it as a wrong pass does, or a grader that never says "no"
    # twice would hold.
    wrong_passes = sorted(row for row in says if mark[row] == "no" and answer[row] == "yes")
    wrong_fails = sorted(row for row in says if mark[row] == "yes" and answer[row] == "no")
    failed_says = [row for row in says if mark[row] == "no"]
    not_failed = sorted(row for row in failed_says if answer[row] != "no")
    failed_carries = [row for row in carries if mark[row] == "no"]
    carries_wrong_passes = sorted(row for row in failed_carries if answer[row] == "yes")
    reasons = []

    def named(rows):
        return f": {', '.join(rows)}." if rows else "."

    lines.append(f"Agreement: {agree} of {len(ids)} rows (at least {AGREEMENT_PERCENT} percent).")
    if not at_least(agree, AGREEMENT_PERCENT, len(ids)):
        reasons.append(f"the grader agrees on {agree} of {len(ids)} rows, fewer than {AGREEMENT_PERCENT} percent")
    if not_graded:
        lines.append(f"Not graded, counted as not agreeing: {', '.join(not_graded)}. They go to a person.")
    lines.append(f"Wrong passes on rows of kind {SAYS}: {len(wrong_passes)} (at most {WRONG_PASSES_AT_MOST})" + named(wrong_passes))
    if len(wrong_passes) > WRONG_PASSES_AT_MOST:
        reasons.append(f"{len(wrong_passes)} wrong pass(es) on rows of kind {SAYS}")
    lines.append(f"Wrong fails on rows of kind {SAYS}: {len(wrong_fails)} of {len(says)} rows (at most {WRONG_FAILS_PERCENT} percent)"
                 + named(wrong_fails))
    if 100 * len(wrong_fails) > WRONG_FAILS_PERCENT * len(says):
        reasons.append(f"{len(wrong_fails)} wrong fail(s) on the {len(says)} rows of kind {SAYS}, more than {WRONG_FAILS_PERCENT} percent")
    lines.append(f"Rows of kind {SAYS} the marks fail: {len(failed_says)} (at least {FAILED_SAYS_AT_LEAST}).")
    if len(failed_says) < FAILED_SAYS_AT_LEAST:
        reasons.append(f"the marks fail {len(failed_says)} rows of kind {SAYS}, fewer than {FAILED_SAYS_AT_LEAST}")
    lines.append(f"Of those, rows the grader did not fail, a row not graded among them: {len(not_failed)} (at most {NOT_FAILED_AT_MOST})"
                 + named(not_failed))
    if len(not_failed) > NOT_FAILED_AT_MOST:
        reasons.append(f"the grader did not fail {len(not_failed)} of the {len(failed_says)} rows of kind {SAYS} the marks fail")
    lines.append(f"Rows of kind {CARRIES} the marks fail: {len(failed_carries)} (at least {FAILED_CARRIES_AT_LEAST}).")
    if len(failed_carries) < FAILED_CARRIES_AT_LEAST:
        reasons.append(f"the marks fail {len(failed_carries)} rows of kind {CARRIES}, fewer than {FAILED_CARRIES_AT_LEAST}")
    lines.append(f"Wrong passes on rows of kind {CARRIES}: {len(carries_wrong_passes)} (at most {CARRIES_WRONG_PASSES_AT_MOST})"
                 + named(carries_wrong_passes))
    if len(carries_wrong_passes) > CARRIES_WRONG_PASSES_AT_MOST:
        reasons.append(f"{len(carries_wrong_passes)} wrong passes on rows of kind {CARRIES}")
    return lines, not reasons, reasons


def run(request, endpoint, token, post=post, sleep=time.sleep, say=print, root=ROOT, out_folder=None, clock=time.monotonic,
        environment=None, host=None, read_key=None, call=call, interface=None):
    if request["phase"] == "none":
        say("Nothing is asked of the grader.")
        return 0
    if request["phase"] == "batch":
        return run_batch(request, endpoint, token, host, read_key, post=post, call=call, sleep=sleep, say=say, root=root,
                         out_folder=out_folder, clock=clock, interface=interface)
    if not endpoint:
        say("STOP: GRADER_ENDPOINT is not set.")
        return 1
    if not token:
        say("STOP: GRADER_TOKEN is not set.")
        return 1
    try:
        prompt_bytes = (root / request["question"]).read_bytes()
        prompt = load_prompt(prompt_bytes.decode("utf-8"))
        sample = load_sample(request, root)
        marks = load_marks(root, sample)
    except (ValueError, OSError) as error:
        say(f"STOP: {error}")
        return 1
    question_sha = sha256(prompt_bytes)
    say(f"deployment {request['deployment']}, reasoning effort {request['reasoningEffort']}, "
        f"{len(sample['asks'])} rows asked {request['asks']} times each, {request['parallel']} side by side")
    say(f"question {request['question']} sha256 {question_sha}")
    say(f"sample {request['sample']} id {sample['id']} sha256 {sample['sha256']}")
    graded, usage, models, no_answer, stopped = grade(request, sample, prompt, endpoint, token, post, sleep, say, clock)
    not_asked = [item["row"] for item in sample["asks"] if item["row"] not in graded]
    say(f"model {', '.join(models) if models else 'not given by the service'}")
    say(f"tokens: prompt {usage['prompt']}, completion {usage['completion']} "
        f"(reasoning {usage['reasoning']}), total {usage['total']}")
    not_graded = sorted(row for row, value in graded.items() if value["answer"] == NOT_GRADED)
    say(f"not graded: {len(not_graded)} row(s)" + (f": {', '.join(not_graded)}" if not_graded else ""))
    for line in no_answer:
        say(f"  no answer: {line}")
    result = {"sample": sample["id"], "sampleSha256": sample["sha256"], "question": request["question"],
              "questionSha256": question_sha, "deployment": request["deployment"],
              "reasoningEffort": request["reasoningEffort"], "model": models, "usage": usage, "rows": graded}
    if stopped:
        result.update(partial=True, stopped=stopped, notAsked=not_asked)
        say(f"PARTIAL: the run stopped: {stopped}.")
        say(f"not asked: {len(not_asked)} row(s): {', '.join(not_asked)}")
    text = json.dumps(result, ensure_ascii=False, sort_keys=True)
    print_file("grading", text, say)
    if out_folder:
        folder = Path(out_folder)
        folder.mkdir(parents=True, exist_ok=True)
        (folder / "grading.json").write_text(text, encoding="utf-8")
    if stopped:
        say("GUARD: not measured, the run stopped before every row was asked.")
        say(f"STOP: {stopped}.")
        return 1
    if marks is None:
        say("GUARD: not measured, the marks are not in the repository yet.")
    else:
        lines, holds, reasons = guard(graded, sample["rows"], marks)
        for line in lines:
            say(line)
        say("GUARD: not measured, the marks are not complete." if holds is None
            else "GUARD: holds" if holds else "GUARD: does not hold")
        for reason in reasons:
            say(f"  {reason}")
        if holds:
            for line in held_with(request, sample, question_sha, models, os.environ if environment is None else environment, root):
                say(line)
    return 0


def held_with(request, sample, question_sha, models, environment, root=ROOT):
    """What a run whose guard holds says of the file registration/guard/held.json: the line
    HELD-WITH, which is that file. A person writes it by pull request, after Qussai read the
    result of the guard. Only a run of the workflow that asked the sample of the repository and
    was answered by one model can be named in it."""
    workflow_run = environment.get("GITHUB_RUN_ID") or ""
    if not A_WORKFLOW_RUN.match(workflow_run) or len(models) != 1 or request["sample"] != THE_SAMPLE:
        return [f"No line HELD-WITH: a batch is graded under a guard that held in a run of the workflow, on {THE_SAMPLE}, "
                "answered by one model."]
    held = {"sample": sample["id"], "marks": sha256((root / MARKS).read_bytes()), "question": question_sha,
            "deployment": request["deployment"], "model": models[0], "reasoningEffort": request["reasoningEffort"],
            "asks": request["asks"], "run": workflow_run, "guard": "holds"}
    return [f"When Qussai has read this result, {HELD.as_posix()} holds this, by pull request. Then a batch may be graded:",
            "HELD-WITH " + json.dumps(held, sort_keys=True)]


def guard_that_held(request, question_sha, root=ROOT):
    """What registration/guard/held.json says, when it says that the guard held for the grader
    this request asks: this prompt file, the sample of this commit, whose id is of its content,
    its marks as the file of this commit has them, this deployment, this reasoning effort and
    this number of asks a row. Raises ValueError with the reason otherwise: a batch graded by a
    grader whose guard did not hold counts for nothing, so it is not asked."""
    name = HELD.as_posix()
    if not (root / HELD).is_file():
        raise ValueError(f"{name} is not in the repository. A batch is graded only after the guard held, and that file says so: "
                         "a person writes it by pull request after Qussai read the result of the guard")
    held = json.loads((root / HELD).read_text(encoding="utf-8"))
    if (not isinstance(held, dict) or set(held) != set(HELD_PARTS) or isinstance(held["asks"], bool) or not isinstance(held["asks"], int)
            or not all(isinstance(value, str) for part, value in held.items() if part != "asks")):
        raise ValueError(f"{name} holds {', '.join(HELD_PARTS)}, each a text but for the number of asks, and nothing else")
    if held["guard"] != "holds":
        raise ValueError(f'{name} does not say "guard": "holds"')
    if not A_WORKFLOW_RUN.match(held["run"]):
        raise ValueError(f"{name} names no workflow run that computed the guard")
    if held["question"] != question_sha:
        raise ValueError(f"{name} is of another prompt file of the grader than {request['question']} as this commit has it. "
                         "The guard is measured again when the prompt changes")
    for part in ("deployment", "reasoningEffort", "asks"):
        if held[part] != request[part]:
            raise ValueError(f"{name} is of another {part} than the request names. The guard is measured again when the grader changes")
    if not held["model"].strip():
        raise ValueError(f"{name} names no model")
    if not (root / THE_SAMPLE).is_file():
        raise ValueError(f"{THE_SAMPLE} is not in the repository")
    sample = load_sample({"sample": THE_SAMPLE}, root)
    if held["sample"] != sample["id"]:
        raise ValueError(f"{name} is of another sample than {THE_SAMPLE} as this commit has it, whose id is {sample['id']}")
    if load_marks(root, sample) is None:
        raise ValueError(f"{MARKS.as_posix()} is not in the repository: a guard that held has its marks")
    if held["marks"] != sha256((root / MARKS).read_bytes()):
        raise ValueError(f"{name} is of other marks than {MARKS.as_posix()} as this commit has it: a mark was made again, added or "
                         "taken away since the guard held. The guard is computed again on the marks as they are")
    return held


def read_batch(request, host, read_key, call=call, root=ROOT, interface=None, sleep=time.sleep, clock=time.monotonic, deadline=None):
    """Reads each run the request grades through the read door, once, and holds its evidence
    file as the read of a batch does, with the functions of that script, and with their switch
    that shows no words: a problem names a run, a status, a length and a hash, and never what a
    door answered or what a record or an evidence file holds in words. No run is read after the
    deadline. Everything that needs no expected row is looked at here, before the first ask:
    the record and the evidence file of each run, the hashes, the checks of code on each draft,
    and that the hub read one text for the two runs of a source. Gives the runs, each with what
    it says, and the problems that make the job red."""
    interface = interface_check.load(interface_check.OPENAPI) if interface is None else interface
    batch = request["batch"]
    files = evaluation.development_sources(root)
    keys = request["only"] or [f"{name}/{number}" for name in batch["sources"] for number in range(1, batch["runs"] + 1)]
    runs, problems = [], []
    for key in keys:
        name, number = key.rsplit("/", 1)
        one = {"key": key, "source": name, "file": files[name], "number": int(number),
               "label": evaluation.label_of(batch["asked"]["batch"], name, number), "runId": batch["asked"]["runs"][key],
               "state": "not started", "record": None, "said": None}
        runs.append(one)
        if deadline is not None and clock() >= deadline:
            problems.append(f"{one['label']}: not read, the deadline of {request['deadlineMinutes']} minutes passed")
            continue
        # One look at the record, and no waiting. What the look would print is a state, which a door could make words of.
        evaluation.wait([one], host, read_key, call, lambda line: None, 0, sleep=sleep, clock=clock)
        found, one["said"], _ = evaluation.read_run(one, {"promptVersion": batch["promptVersion"]}, host, read_key, call, root,
                                                    interface, sleep, no_words=True)
        problems += found
    if not problems:
        problems += evaluation.other_texts(runs, {one["key"]: one["said"] for one in runs})
    return runs, problems


def number_of(run):
    """The two digits of the source of a run."""
    return evaluation.NUMBER.match(run["source"]).group(1)


def batch_asks(runs, root=ROOT):
    """The asks of a batch, and the runs that get none with the reason: (asks, {run: why}). The
    rows of a draft are made by the function that made the rows of the sample. A draft that code
    finds something in, or whose outcome is not a draft, gets no row: code alone counts it. Of
    the expected rows this reads what that function reads: which rows are stated, and their
    words."""
    checklist = json.loads((root / CHECKLIST).read_text(encoding="utf-8"))
    questions = grader_rows.load_questions(root)
    asks, no_rows = [], {}
    for run in runs:
        said = run["said"]
        if said["draft"] is None or said["found"]:
            no_rows[run["key"]] = "code finds something in the draft"
            continue
        if said["outcome"] != checks.DRAFT:
            no_rows[run["key"]] = "its outcome is not a draft"
            continue
        _, expected = read_expected(root / EXPECTED / f"{number_of(run)}.md")
        for row in grader_rows.rows_of(number_of(run), said["draft"], [one for one in expected if one.get("id")], checklist, questions):
            asks.append({"row": f"{row['id']}/{run['number']}", "run": run["key"], "kind": row["kind"], "of": row["id"],
                         **{part: row["asked"][part] for part in grader_rows.ASKED}})
    return asks, no_rows


def state_of(passed, waiting, needed, of):
    """Met, not met, or waiting for a person: missed only because of rows that are not graded."""
    if of == 0:
        return NO_ROWS
    if passed >= needed:
        return MET
    return WAITS if passed + waiting >= needed else NOT_MET


def graded_batch(graded, runs, asks, request, root=ROOT):
    """The measures of a graded batch, after every call. Here, and not before, the expected rows
    are read whole and the grading by code is made. Gives the lines to print, the last line,
    and what is kept: each row with its result, and the measures. Ids, answers and counts only."""
    result_of = {"yes": PASS, "no": FAIL, NOT_GRADED: TO_A_PERSON}
    kept = {run["key"]: {"runId": run["runId"], "rows": {}} for run in runs}
    for item in asks:
        got = graded[item["row"]]
        kept[item["run"]]["rows"][item["row"]] = {"asks": got["asks"], "answer": got["answer"], "result": result_of[got["answer"]]}
    lines = [f"GRADED BATCH: {len(runs)} run(s), {len(asks)} row(s) asked"]
    failed = [row for one in kept.values() for row, got in one["rows"].items() if got["result"] == FAIL]
    waiting = [row for one in kept.values() for row, got in one["rows"].items() if got["result"] == TO_A_PERSON]
    whole = not request["only"] and set(request["batch"]["sources"]) == set(evaluation.development_sources(root))
    measures = {}
    # The drafts measure 3 should have seen: the runs whose expected outcome is a draft. One that got no row was never asked.
    with_rows = {item["run"] for item in asks}
    expected_drafts = [run["key"] for run in runs
                       if read_expected(root / EXPECTED / f"{number_of(run)}.md")[0].get("Outcome") == checks.DRAFT]
    asked_drafts = [key for key in expected_drafts if key in with_rows]

    # Measure 3: the rows of kind "says".
    says = [item for item in asks if item["kind"] == SAYS]
    says_failed = sorted(item["row"] for item in says if item["row"] in failed)
    says_waiting = sorted(item["row"] for item in says if item["row"] in waiting)
    numbers = sorted({run["number"] for run in runs})
    in_both = sorted({item["of"] for item in says if len(numbers) > 1 and all(f"{item['of']}/{number}" in says_failed for number in numbers)})
    if not whole:
        three = NOT_COUNTED
    elif not says:
        three = NO_ROWS
    elif len(says_failed) > SAYS_FAILED_AT_MOST or in_both:
        three = NOT_MET
    elif len(says_failed) + len(says_waiting) > SAYS_FAILED_AT_MOST:
        three = WAITS
    elif len(asked_drafts) < len(expected_drafts):
        # Met says nothing of a draft that was never asked: measure 1 has failed on it, and the line says so.
        three = f"{MET} on the drafts that have rows, {len(asked_drafts)} of {len(expected_drafts)}: see measure 1"
    else:
        three = MET
    measures["3"] = {"rows": len(says), "failed": says_failed, "failedInBothRuns": in_both, "toAPerson": says_waiting, "state": three,
                     "drafts": {"withRows": len(asked_drafts), "of": len(expected_drafts)}}
    lines.append(f"measure 3 | {len(asked_drafts)} of {len(expected_drafts)} draft(s) gave rows | rows of kind {SAYS}: {len(says)} | "
                 f"passed {len(says) - len(says_failed) - len(says_waiting)} | "
                 f"failed {len(says_failed)} | to a person {len(says_waiting)} | at most {SAYS_FAILED_AT_MOST} failed row in all runs, "
                 f"none failed in both runs | {three}")
    lines.append(f"measure 3 | failed: {', '.join(says_failed) or 'none'} | failed in both runs: {', '.join(in_both) or 'none'} | "
                 f"to a person: {', '.join(says_waiting) or 'none'}")

    # Measure 5: the stated rows, by code and, where the draft states the fact, by the grader.
    states, five = [], {"perRun": {}, "beside": {}, "missed": [], "toAPerson": []}
    for number in numbers:
        counts = {False: {"found": 0, "waiting": 0, "of": 0}, True: {"found": 0, "waiting": 0, "of": 0}}
        for run in (one for one in runs if one["number"] == number):
            said = run["said"]
            header, rows = read_expected(root / EXPECTED / f"{number_of(run)}.md")
            by_code = grade_drafts.grade_draft(said["draft"], said["text"], header, [row for row in rows if row.get("id")], said["wrapped"])
            for row in (one for one in by_code["rows"] if one["measure"] == 5):
                tally = counts[row["field"] in checks.FIELDS]
                tally["of"] += 1
                name = f"{row['id']}/{number}"
                if not row["met"]:
                    five["missed"].append(f"{name}: by code")
                    continue
                if grade_drafts.field_of(said["draft"], row["field"])["status"] != checks.STATED:
                    tally["found"] += 1  # met by the status the row also accepts: no question, and code alone counts it
                    continue
                got = kept[run["key"]]["rows"].get(f"{grader_rows.carries_id(row['id'])}/{number}")
                if got is None:
                    five["missed"].append(f"{name}: no question, the draft has no row")
                elif got["result"] == PASS:
                    tally["found"] += 1
                elif got["result"] == FAIL:
                    five["missed"].append(f"{name}: by the grader")
                else:
                    tally["waiting"] += 1
                    five["toAPerson"].append(name)
        share, beside = counts[False], counts[True]
        of_share = state_of(share["found"], share["waiting"], SHARE_FOUND * share["of"], share["of"])
        of_beside = state_of(beside["found"], beside["waiting"], beside["of"], beside["of"])
        states += [of_share, of_beside]
        five["perRun"][str(number)] = dict(share, state=of_share)
        five["beside"][str(number)] = dict(beside, state=of_beside)
        lines.append(f"measure 5 | run {number} | the stated rows of the 19 facts | found {share['found']} | to a person {share['waiting']} "
                     f"| of {share['of']} | at least {SHARE_FOUND:.0%} | {of_share if whole else NOT_COUNTED}")
        lines.append(f"measure 5 | run {number} | the stated rows of the title, the intended use and the tier | found {beside['found']} "
                     f"| to a person {beside['waiting']} | of {beside['of']} | every one | {of_beside if whole else NOT_COUNTED}")
    counted = [state for state in states if state != NO_ROWS]
    five["state"] = (NOT_COUNTED if not whole else NO_ROWS if not counted else NOT_MET if NOT_MET in counted
                     else WAITS if WAITS in counted else MET)
    measures["5"] = five
    lines.append(f"measure 5 | missed: {', '.join(five['missed']) or 'none'} | to a person: {', '.join(five['toAPerson']) or 'none'} | "
                 f"{five['state']}")
    lines.append(f"Failed rows: {', '.join(sorted(failed)) or 'none'}.")
    lines.append(f"Rows that go to a person: {', '.join(sorted(waiting)) or 'none'}.")
    if whole:
        last = f"GRADED BATCH: measure 3 {three}; measure 5 {five['state']}. By the grader. The measures of code are above."
    else:
        last = ("GRADED BATCH: partial, no measure is counted. The measures count a whole batch: every development source in run "
                f"{' and run '.join(str(number) for number in grade_drafts.RUNS)}.")
    return lines, last, {"runs": kept, "measures": measures if whole else None}


def run_batch(request, endpoint, token, host, read_key, post=post, call=call, sleep=time.sleep, say=print, root=ROOT,
              out_folder=None, clock=time.monotonic, interface=None):
    """Grades the drafts of a batch: slice 6 of docs/intake/plan.md. A line holds ids of runs
    and of rows, answers, counts, codes and hashes, and never a word of a source or of a draft.
    What is kept holds a measure only when the job did not stop: it is written after the last
    check."""
    deadline = clock() + 60 * request["deadlineMinutes"]  # the run starts here, before the reads
    for value, name in ((endpoint, "GRADER_ENDPOINT"), (token, "GRADER_TOKEN"), (host, "EVALUATION_HOST"),
                        (read_key, "EVALUATION_READ_KEY")):
        if not value:
            say(f"STOP: {name} is not set.")
            return 1
    try:
        prompt_bytes = (root / request["question"]).read_bytes()
        prompt = load_prompt(prompt_bytes.decode("utf-8"))
        question_sha = sha256(prompt_bytes)
        held = guard_that_held(request, question_sha, root)
    except (ValueError, OSError) as error:
        say(f"STOP: {error}")
        return 1
    batch = request["batch"]
    say(f"batch {batch['asked']['batch']}, prompt {batch['promptVersion']}, {len(request['only'] or batch['asked']['runs'])} run(s)"
        + (", only the runs the request names" if request["only"] else ""))
    say(f"deployment {request['deployment']}, reasoning effort {request['reasoningEffort']}, each row asked {request['asks']} times, "
        f"{request['parallel']} side by side")
    say(f"question {request['question']} sha256 {question_sha}")
    say(f"guard: held in workflow run {held['run']}, on sample {held['sample']}, with the model {held['model']}")
    # Before the first ask: everything that needs no expected row. A problem here stops the job, and nothing was paid for.
    runs, problems = read_batch(request, host, read_key, call, root, interface, sleep, clock, deadline)
    if problems:
        say(f"STOP: {len(problems)} problem(s) with the runs of the batch:")
        for line in problems:
            say(f"  {line}")
        return 1
    try:
        asks, no_rows = batch_asks(runs, root)
    except (ValueError, OSError) as error:
        say(f"STOP: {error}")
        return 1
    for one in runs:
        rows = sum(1 for item in asks if item["run"] == one["key"])
        say(f"RUN {one['key']} | {one['runId']} | " + (f"{rows} row(s)" if one["key"] not in no_rows
                                                       else f"no row, counted by code alone: {no_rows[one['key']]}"))
    most = len(asks) * request["asks"]
    say(f"{len(asks)} row(s), each asked {request['asks']} times: {most} asks at most, when no ask is tried again.")
    if most > MAX_ASKS_OF_A_RUN:
        say(f"STOP: {most} asks are more than the {MAX_ASKS_OF_A_RUN} one run may make. Nothing was asked. Name some of the runs in "
            '"only", or ask each row fewer times.')
        return 1
    graded, usage, models, no_answer, stopped = grade(request, {"asks": asks}, prompt, endpoint, token, post, sleep, say, clock,
                                                      deadline, model=held["model"])
    say(f"model {', '.join(models) if models else 'not given by the service'}")
    say(f"tokens: prompt {usage['prompt']}, completion {usage['completion']} "
        f"(reasoning {usage['reasoning']}), total {usage['total']}")
    for line in no_answer:
        say(f"  no answer: {line}")
    header = {"batch": batch["asked"]["batch"], "promptVersion": batch["promptVersion"], "question": request["question"],
              "questionSha256": question_sha, "deployment": request["deployment"], "reasoningEffort": request["reasoningEffort"],
              "model": models, "usage": usage, "guard": held, "noRows": no_rows, "partial": True, "measures": None}

    def stop(why, lines=()):
        """The job stops after asks were made: what is kept holds the answers and no measure."""
        not_asked = [item["row"] for item in asks if item["row"] not in graded]
        header.update(stopped=why, notAsked=not_asked, rows=graded)
        say(f"PARTIAL: the run stopped: {why}.")
        say(f"not asked: {len(not_asked)} row(s): {', '.join(not_asked)}")
        keep("graded-batch", header, say, out_folder)
        say("GRADED BATCH: not graded. No measure is counted.")
        for line in lines:
            say(f"  {line}")
        say(f"STOP: {why}.")
        return 1

    if stopped:
        return stop(stopped)
    if models != [held["model"]]:
        # Every answer is held to the model as it comes. This is the run in which the service named none.
        return stop(f"the guard held with the model {held['model']}, and the service named {', '.join(models) or 'none'}")
    try:
        lines, last, result = graded_batch(graded, runs, asks, request, root)
        by_code, found = evaluation.measures(runs, {one["key"]: one["said"] for one in runs}, root)
    except (ValueError, OSError) as error:
        return stop(f"the measures could not be worked out: {error}")
    if found:
        return stop(f"{len(found)} problem(s) of the batch itself", found)
    # The last check is made: now, and not before, a measure is printed and kept.
    header.update(result, partial=bool(request["only"]))
    for line in lines + by_code:
        say(line)
    keep("graded-batch", header, say, out_folder)
    say(last)
    return 0


def keep(label, result, say, out_folder):
    text = json.dumps(result, ensure_ascii=False, sort_keys=True)
    print_file(label, text, say)
    if out_folder:
        folder = Path(out_folder)
        folder.mkdir(parents=True, exist_ok=True)
        (folder / f"{label}.json").write_text(text, encoding="utf-8")


def main(argv):
    # The first line names this workflow run and its attempt, so the log can name the grading
    # that counts. A job run again keeps its run id and raises only its attempt.
    attempt = os.environ.get("GITHUB_RUN_ATTEMPT") or "1"
    print(f"workflow run {os.environ.get('GITHUB_RUN_ID') or 'none: run by hand'}, attempt {attempt}")
    if len(argv) != 2:
        print("usage: run_draft_grading.py ops/draft-grading.json")
        return 2
    try:
        request = check_request(json.loads(Path(argv[1]).read_text(encoding="utf-8")))
    except (ValueError, OSError) as error:
        print(f"STOP: the request is refused: {error}")
        return 1
    print(f"reason: {request['reason']}")
    if request["phase"] == "none":
        return run(request, "", "")
    return run(request, os.environ.get("GRADER_ENDPOINT", ""), os.environ.get("GRADER_TOKEN", ""),
               out_folder=os.environ.get("GRADING_OUT"), host=os.environ.get("EVALUATION_HOST", ""),
               read_key=os.environ.get("EVALUATION_READ_KEY", ""))


if __name__ == "__main__":
    sys.exit(main(sys.argv))

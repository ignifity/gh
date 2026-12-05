"""Asks the grader of gate 1 of Forebay the questions of the sample of its guard, for the ops
workflow (.github/workflows/draft-grading.yml): slice 7 of archive/forebay/gate-1-build.md.

The request is the file ops/draft-grading.json, changed by pull request:

    {
      "reason": "...",
      "sample": "forebay/gate-1/guard/sample.json",
      "question": "forebay/gate-1/grader/question-v1.md",
      "deployment": "forebay-grader",
      "reasoningEffort": "medium",
      "asks": 2
    }

For every row of the sample the script takes the card from the test set by its name, the draft
from the sample and the question from the file of expected rows of the card, and asks the
grader as many times as "asks" says (point 7 of the guard, section 5 of
forebay/gate-1/test-set/README.md). A row is graded "yes" or "no" when every ask gave that
answer. Otherwise it is "not graded", and it goes to a person.

A request may name a batch of drafts in place of the sample (slice 8): "batch" holds the part
"asked" of the read request of the batch, its "promptVersion", its "cards" and "runs": 2, and an
optional "only" names the runs to grade, as "<card>/<n>". Each run is read through the read door
and held as the read of a batch holds it (ops/run_draft_evaluation.py, grade). Every row of its
card is asked of the grader. Before any paid call the kinds of the rows are counted against the
table of thresholds. After every call the column Expected is read: a row
passes, fails, or goes to a person, and the runs are held against the thresholds of the README
of the test set (the table under the eight points). forebay/gate-1/grader/README.md says more.
The read key and the host come from the workflow as EVALUATION_READ_KEY and EVALUATION_HOST.

What the grader is given (point 6): the card, the draft and one question, in the two messages of
the prompt file. The function that writes the messages takes those four and nothing else. The
columns Expected and Why, the kind of a row, whether it is strict, where a draft comes from and
forebay/gate-1/guard/made-to-fail.json never reach it. The column Expected is read by one
function only, the one that computes the guard, after every call was made.

The guard, when forebay/gate-1/guard/marks.json is in the repository: the agreement of the
grader with the marks of the people, its wrong passes and wrong fails on the strict rows, and
the failed strict rows of the marks (points 1 to 4). A guard that does not hold is a result and
not a red job. The job is red when the request is bad, a hash does not match, the endpoint or
the token is missing, or the sample is not what the guard was written for. It is red too when
the run stops before every row was asked: when the deadline of the run passes (38 minutes, or
"deadlineMinutes" from 1 to 40), when more than 5 asks had no answer, or when the first ask is
refused with HTTP 400, 401, 403 or 404, which then stops the run before any other call. A run
that stops still prints and writes what it has, marked partial, with the rows not asked.

A refusal prints the code and the message of its JSON body, cut to 300 signs, once for each
different code. No header is printed.

The call, from Microsoft Learn, read on 27 November 2026:
* "Azure OpenAI chat" (REST reference, API version v1): POST {endpoint}/openai/v1/chat/completions,
  "model" is required, messages of the role developer, "reasoning_effort" takes low, medium or
  high among others, a choice ends with finish_reason content_filter when the filter held it,
  a message may carry a refusal, and the OAuth scope is https://cognitiveservices.azure.com/.default.
  With /openai/v1 no api-version is needed: v1 is the default.
* "Structured outputs" (REST): "response_format" of type json_schema with a name, "strict": true
  and the schema; every field required and "additionalProperties": false; "model" is the name
  of the deployment.
The workflow gives the host <account>.openai.azure.com, which the hub reaches the same account
at and which Learn names for the v1 path beside <resource>.services.ai.azure.com. To check on
the first run: that the token for https://cognitiveservices.azure.com is taken there ("Configure keyless authentication with
Microsoft Entra ID" names the scope https://ai.azure.com/.default for the Foundry endpoint).

The endpoint and the Entra token come from the workflow step as environment variables
(GRADER_ENDPOINT, GRADER_TOKEN). The token is never printed. No card of the board is touched.
"""
import hashlib
import json
import os
import re
import sys
import time
import urllib.error
import urllib.request
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "scripts" / "forebay"))

import interface_check  # noqa: E402
import run_draft_evaluation as evaluation  # noqa: E402
from gate_1_draft import card_of, expected_outcome  # noqa: E402
from run_draft_evaluation import BATCH, PROMPT, RUN_ID, held_out  # noqa: E402
from run_evaluation import call, patient, print_file  # noqa: E402

ROOT = Path(__file__).resolve().parents[1]
TEST_SET = Path("forebay") / "gate-1" / "test-set"
GUARD = Path("forebay") / "gate-1" / "guard"
MARKS = GUARD / "marks.json"

PARTS = ("reason", "sample", "batch", "only", "question", "deployment", "reasoningEffort", "asks", "deadlineMinutes",
         "developmentShares")
BATCH_PARTS = ("asked", "promptVersion", "cards", "runs")
RUNS_OF_A_CARD = 2  # the README of the test set: two runs of each development card
MAX_CARDS = 12
SAMPLE = re.compile(r"^forebay/gate-1/guard/[a-z0-9][a-z0-9-]{0,47}\.json$")
NOT_A_SAMPLE = ("made-to-fail.json", "marks.json")  # for people, and the marks: never a sample
QUESTION = re.compile(r"^forebay/gate-1/grader/question-v[1-9][0-9]{0,3}\.md$")
DEPLOYMENT = re.compile(r"^[a-z0-9][a-z0-9-]{0,63}$")
EFFORTS = ("low", "medium", "high")
MIN_ASKS = 2  # point 7: each question is asked twice
MAX_ASKS = 3
ROW = re.compile(r"^\d{2}-\d{1,2}$")
CARD = re.compile(r"^[a-z0-9][a-z0-9-]{0,47}$")
ANSWERS = ("yes", "no")
NOT_GRADED = "not graded"
NAMES = ("title", "description", "draft", "question")
PLACEHOLDER = re.compile(r"\{(title|description|draft|question)\}")
OPENING_RUN = re.compile(r"<{3,}")
CLOSING_RUN = re.compile(r">{3,}")

MAX_NO_ANSWER = 5  # more asks than this without an answer stop the run, and the job is red
MAX_TRIES = 4
MAX_PAUSE = 120  # seconds, the longest a Retry-After is honored
TIMEOUT = 120  # seconds for one call
DEADLINE_MINUTES = 38  # the whole run, so that the job of 45 minutes writes what it has
MAX_DEADLINE_MINUTES = 40
PROBE_STOPS = (400, 401, 403, 404)  # a first ask refused with one of these stops the run at once
ERROR_SIGNS = 300  # how much of the code and the message of a refusal is printed

# The guard (section 5 of the README of the test set).
DRAWN_ROWS = 10  # point 1: the rows Qussai marks that are not strict
HELPER_DRAWN_AT_LEAST = 9  # point 1: of the 10 drawn rows Qussai marked that are not strict
AGREEMENT_AT_LEAST = 75  # point 3: of the 83 rows
WRONG_PASSES_AT_MOST = 0  # point 4
WRONG_FAILS_AT_MOST = 1  # point 4
FAILED_STRICT_AT_LEAST = 10  # point 2

# The thresholds of the grader for a prompt version to go live (section 5 of the README of the
# test set, the table under the eight points): kind, at least, of how many rows in one run, and
# whether "no row failed in both runs" holds too. "Two runs of each development card, and every
# run must meet them": a run here is one run of each of the nine cards, the first or the second.
KINDS = {
    "outcome": (4, 4, False),
    "order": (2, 2, False),
    "invented": (16, 17, True),
    "contradiction": (3, 4, True),
    "gap": (8, 9, False),
    "must": (43, 47, False),
}
SAME_ANSWER_PERCENT = 90  # the two runs of a card give the same answer on at least 90 percent of its rows
PASS, FAIL, TO_A_PERSON = "pass", "fail", "to a person"

# The one read of the held out cards (the sentence under the table of thresholds): "The version
# does not go live when the row of kind order fails, when the outcome is wrong on a card, or when
# more than 1 of the 6 rows of kind invented fails. For the other kinds the shares are reported
# beside those of the development cards and Qussai decides." A run here is one run of each held
# out card, as for the development cards.
HELD_OUT_ROWS = {"order": 1, "invented": 6}  # the rows of one run that the sentence counts
HELD_OUT_INVENTED_FAILED_AT_MOST = 1
SHARE = re.compile(r"^\d{1,3}/\d{1,3}$")

SCHEMA = {
    "type": "json_schema",
    "json_schema": {
        "name": "forebay_gate_1_grader_answer_v1",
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


def draft_sha256(draft):
    """The SHA-256 of a draft as the sample gives it: its JSON with sorted keys, not escaped."""
    return sha256(json.dumps(draft, ensure_ascii=False, sort_keys=True).encode("utf-8"))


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
    if ("sample" in request) == ("batch" in request):
        raise ValueError('the request names exactly one of "sample" and "batch"')
    if "sample" in request:
        sample = request.get("sample")
        if not isinstance(sample, str) or not SAMPLE.match(sample) or Path(sample).name in NOT_A_SAMPLE:
            raise ValueError('"sample" is a sample of the guard, forebay/gate-1/guard/<name>.json')
        if not (root / sample).is_file():
            raise ValueError(f"{sample} is not in the repository")
        if "only" in request:
            raise ValueError('"only" names runs of a batch, and a sample has none')
    else:
        short = check_batch(request.get("batch"), request.get("only"), root, request.get("question"))
    if "developmentShares" in request:
        if "sample" in request or not short:
            raise ValueError('"developmentShares" goes only with the one read of the held out cards')
        shares = request["developmentShares"]
        if (not isinstance(shares, dict) or set(shares) - set(KINDS) or any(
                not isinstance(one, list) or len(one) != RUNS_OF_A_CARD or not all(isinstance(x, str) and SHARE.match(x) for x in one)
                for one in shares.values())):
            raise ValueError('"developmentShares" maps a kind to the share of each run on the development cards, as "passed/of"')
    question = request.get("question")
    if not isinstance(question, str) or not QUESTION.match(question):
        raise ValueError('"question" is a prompt of the grader, forebay/gate-1/grader/question-vN.md')
    if not (root / question).is_file():
        raise ValueError(f"{question} is not in the repository")
    deployment = request.get("deployment")
    if not isinstance(deployment, str) or not DEPLOYMENT.match(deployment):
        raise ValueError('"deployment" is the name of the deployment of the grader')
    effort = request.get("reasoningEffort")
    if effort not in EFFORTS:
        raise ValueError(f'"reasoningEffort" is one of {", ".join(EFFORTS)}')
    asks = request.get("asks")
    if isinstance(asks, bool) or not isinstance(asks, int) or not MIN_ASKS <= asks <= MAX_ASKS:
        raise ValueError(f'"asks" is a whole number from {MIN_ASKS} to {MAX_ASKS}: each question is asked at least twice')
    minutes = request.get("deadlineMinutes", DEADLINE_MINUTES)
    if isinstance(minutes, bool) or not isinstance(minutes, int) or not 1 <= minutes <= MAX_DEADLINE_MINUTES:
        raise ValueError(f'"deadlineMinutes" is a whole number from 1 to {MAX_DEADLINE_MINUTES}')
    return dict(request, deadlineMinutes=minutes, short=None if "sample" in request else short)


def check_batch(batch, only, root=ROOT, question=None):
    """The part "batch" of a request, and "only" beside it. Raises ValueError for a bad one."""
    if not isinstance(batch, dict) or set(batch) - {"heldOut"} != set(BATCH_PARTS):
        raise ValueError(f'"batch" holds {", ".join(BATCH_PARTS)}, and nothing else but "heldOut"')
    version = batch["promptVersion"]
    if not isinstance(version, str) or not PROMPT.match(version):
        raise ValueError('"batch.promptVersion" is a prompt of gate 1, forebay-gate-1-vN')
    if not (root / "prompts" / f"{version}.md").is_file():
        raise ValueError(f"prompts/{version}.md is not in the repository")
    if batch["runs"] != RUNS_OF_A_CARD or isinstance(batch["runs"], bool):
        raise ValueError(f'"batch.runs" is {RUNS_OF_A_CARD}: the thresholds are written for two runs of each card')
    cards, short = batch["cards"], None
    if cards == evaluation.HELD_OUT_CARDS:
        if batch.get("heldOut") != "once":
            raise ValueError('the held out cards are named by "cards": "held out" together with "heldOut": "once"')
        asked_now = batch.get("asked")
        evaluation.check_held_out_read(version, root, "grading", asked_now.get("batch") if isinstance(asked_now, dict) else None,
                                       question)
        if only is not None:
            raise ValueError("the one read of the held out cards grades every run, so it has no \"only\"")
        short = evaluation.held_out_cards(root)
        cards = sorted(short)
    elif "heldOut" in batch:
        raise ValueError('"heldOut" goes only with "cards": "held out"')
    if not isinstance(cards, list) or not cards or len(cards) > MAX_CARDS:
        raise ValueError(f'"batch.cards" names 1 to {MAX_CARDS} cards of the test set')
    for name in cards:
        if not isinstance(name, str) or not CARD.match(name):
            raise ValueError("a card is the name of its file, without the ending: small letters, digits and hyphens")
        expected = root / TEST_SET / "expected" / f"{name}.md"
        if not (root / TEST_SET / "cards" / f"{name}.md").is_file() or not expected.is_file():
            raise ValueError(f"{name} is no card of the test set with expected rows")
        if held_out(expected.read_text(encoding="utf-8")) and short is None:
            raise ValueError(f"{name} is a held out card. It is read once, when the prompt is fixed, and not by this request")
    if len(set(cards)) != len(cards):
        raise ValueError("a card is named once")
    keys = [f"{(short or {}).get(name, name)}/{number}" for name in cards for number in range(1, RUNS_OF_A_CARD + 1)]
    asked = batch["asked"]
    if not isinstance(asked, dict) or set(asked) != {"batch", "runs"}:
        raise ValueError('"batch.asked" holds the batch and the runs, as the read request of the batch has them')
    if not isinstance(asked["batch"], str) or not BATCH.match(asked["batch"]):
        raise ValueError('"batch.asked.batch" is the name of the batch that was asked for')
    if not isinstance(asked["runs"], dict) or sorted(asked["runs"]) != sorted(keys):
        raise ValueError('"batch.asked.runs" has one run id for each run of each card, and no other')
    for key, run_id in asked["runs"].items():
        if not isinstance(run_id, str) or not RUN_ID.match(run_id):
            raise ValueError(f'"batch.asked.runs" holds no run id for {key}')
    if len(set(asked["runs"].values())) != len(keys):
        raise ValueError('"batch.asked.runs" names one run twice')
    if only is not None:
        if not isinstance(only, list) or not only or any(key not in keys for key in only) or len(set(only)) != len(only):
            raise ValueError('"only" names runs of the batch, each once, as "<card>/<n>"')
    return short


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
        at = lines.index("{" + name + "}")
        if at == 0 or at + 1 >= len(lines) or lines[at - 1] != f"<<<{name}" or lines[at + 1] != ">>>":
            raise ValueError(f"{{{name}}} is alone on a line between <<<{name} and >>>")
    return {"developer": developer, "template": template}


def fenced(text):
    """A text that cannot write a fence of the user message: a run of three or more angle
    brackets becomes two, as AssessmentPrompt.Fenced does in the hub."""
    return CLOSING_RUN.sub(">>", OPENING_RUN.sub("<<", text))


def messages(card, draft, question, prompt):
    """The two messages of one ask. They are made of the card, the draft, the question and the
    prompt only: nothing else of a row can reach them."""
    values = {
        "title": fenced(card.title),
        "description": fenced(card.description),
        "draft": fenced(json.dumps(draft, ensure_ascii=False, indent=2)),
        "question": fenced(question),
    }
    user = PLACEHOLDER.sub(lambda match: values[match.group(1)], prompt["template"])  # one pass
    return [{"role": "developer", "content": prompt["developer"]}, {"role": "user", "content": user}]


def table_rows(expected_text):
    """The rows of the table of a file of expected rows, by their id, as lists of cells."""
    rows = {}
    for line in expected_text.replace("\r\n", "\n").split("\n"):
        if not line.startswith("| "):
            continue
        cells = [cell.strip() for cell in line.strip().strip("|").split(" | ")]
        if ROW.match(cells[0]):
            if len(cells) != 6:
                raise ValueError(f"row {cells[0]} has not six columns")
            rows[cells[0]] = cells
    return rows


def questions_of(expected_text):
    """The questions of a file of expected rows by row: column 3, and nothing else of it."""
    return {row: cells[2] for row, cells in table_rows(expected_text).items()}


def expected_answers(expected_text):
    """The column Expected of a file of expected rows. Read by the guard only, after the calls."""
    answers = {row: cells[3] for row, cells in table_rows(expected_text).items()}
    for row, answer in answers.items():
        if answer not in ANSWERS:
            raise ValueError(f"row {row} expects neither yes nor no")
    return answers


def load_sample(request, root=ROOT):
    """The asks of the sample: for each row its card, its draft and its question, each held
    against the hash the sample gives it. Raises ValueError for anything that does not match."""
    sample_bytes = (root / request["sample"]).read_bytes()
    sample = json.loads(sample_bytes.decode("utf-8"))
    if not isinstance(sample, dict) or not isinstance(sample.get("drafts"), dict) or not isinstance(sample.get("rows"), list):
        raise ValueError("the sample holds drafts and rows")
    drafts, cards, questions = {}, {}, {}
    for name, entry in sample["drafts"].items():
        if not isinstance(name, str) or not CARD.match(name):
            raise ValueError("a draft of the sample is named by its card")
        if not isinstance(entry, dict) or not isinstance(entry.get("draft"), dict):
            raise ValueError(f"the sample holds no draft for {name}")
        if draft_sha256(entry["draft"]) != entry.get("sha256"):
            raise ValueError(f"the draft of {name} does not have the SHA-256 the sample gives it")
        expected = root / TEST_SET / "expected" / f"{name}.md"
        card_file = root / TEST_SET / "cards" / f"{name}.md"
        if not card_file.is_file() or not expected.is_file():
            raise ValueError(f"{name} is no card of the test set")
        expected_text = expected.read_text(encoding="utf-8")
        if held_out(expected_text):
            raise ValueError(f"{name} is a held out card. It is never in a sample of the guard")
        drafts[name] = entry["draft"]  # the draft alone: its source stays in the sample
        cards[name] = card_of(card_file.read_text(encoding="utf-8"))
        questions[name] = questions_of(expected_text)
    asks, seen = [], set()
    for row in sample["rows"]:
        if not isinstance(row, dict) or not isinstance(row.get("row"), str) or row.get("card") not in drafts:
            raise ValueError("a row of the sample names its id and a card the sample holds a draft of")
        name, row_id = row["card"], row["row"]
        if row_id in seen:
            raise ValueError(f"row {row_id} is in the sample twice")
        seen.add(row_id)
        question = questions[name].get(row_id)
        if question is None:
            raise ValueError(f"row {row_id} is not a row of {name}")
        if sha256(question.encode("utf-8")) != row.get("questionSha256"):
            raise ValueError(f"the question of row {row_id} does not have the SHA-256 the sample gives it")
        asks.append({"row": row_id, "card": cards[name], "draft": drafts[name], "question": question})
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
    except (urllib.error.URLError, TimeoutError, OSError) as error:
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
    message = choice.get("message") or {}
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


def grade(request, sample, prompt, endpoint, token, post=post, sleep=time.sleep, say=print, clock=time.monotonic, deadline=None):
    """Every ask of every row, until the deadline or until too many asks had no answer.
    Reads no column but the question of a row. Gives the rows, the tokens, the models, the asks
    without an answer, and why the run stopped (None when every row was asked)."""
    rows, usage, models, no_answer = {}, {"prompt": 0, "completion": 0, "reasoning": 0, "total": 0}, set(), []
    deadline = clock() + 60 * request["deadlineMinutes"] if deadline is None else deadline
    codes, first, stopped = set(), True, None
    for item in sample["asks"]:
        body = json.dumps({
            "model": request["deployment"],
            "messages": messages(item["card"], item["draft"], item["question"], prompt),
            "response_format": SCHEMA,
            "reasoning_effort": request["reasoningEffort"],
        }, ensure_ascii=False).encode("utf-8")
        answers = []
        for number in range(1, request["asks"] + 1):
            if clock() >= deadline:
                stopped = f"the deadline of {request['deadlineMinutes']} minutes passed"
                break
            answer, reason, response, refused = ask(body, endpoint, token, post, sleep, clock, deadline)
            answers.append(answer)
            if refused is not None and refused.code not in codes:
                codes.add(refused.code)
                # On the one read of the held out cards the message is left out: a code only.
                say(f"refused: HTTP {refused.status}, code {refused.code}" + ("" if request.get("short") else f": {refused.message}"))
            if first and refused is not None and answer is None and refused.status in PROBE_STOPS:
                stopped = (f"the first ask was refused with HTTP {refused.status}, code {refused.code}"
                           + ("" if request.get("short") else f": {refused.message}"))
            first = False
            if answer is None:
                no_answer.append(f"{item['row']} ask {number}: {reason}")
                if len(no_answer) > MAX_NO_ANSWER and stopped is None:
                    stopped = f"{len(no_answer)} asks had no answer, more than {MAX_NO_ANSWER}"
            if response.get("model"):
                models.add(str(response["model"]))
            counted = response.get("usage") or {}
            usage["prompt"] += int(counted.get("prompt_tokens") or 0)
            usage["completion"] += int(counted.get("completion_tokens") or 0)
            usage["total"] += int(counted.get("total_tokens") or 0)
            usage["reasoning"] += int((counted.get("completion_tokens_details") or {}).get("reasoning_tokens") or 0)
            if stopped:
                break
        if stopped:
            break
        result = answers[0] if answers[0] is not None and all(answer == answers[0] for answer in answers) else NOT_GRADED
        rows[item.get("id", item["row"])] = {"asks": answers, "answer": result}
        say(f"ROW {item.get('id', item['row'])} | {' '.join(answer or 'none' for answer in answers)} | {result}")
    return rows, usage, sorted(models), no_answer, stopped


def read_batch(request, host, read_key, call=call, say=print, root=ROOT, interface=None, sleep=time.sleep):
    """Reads each run the request grades through the read door, and holds its evidence file as
    the read of a batch does (ops/run_draft_evaluation.py, grade): of that run, card, prompt
    version and label, and of the files of this commit. Gives the runs and the problems that
    make the job red. A run whose draft is not in the schema has no draft and is listed."""
    interface = interface_check.load(interface_check.OPENAPI) if interface is None else interface
    batch = request["batch"]
    name_of = batch["asked"]["batch"]
    short = request.get("short") or {}
    cards = sorted(short) if short else batch["cards"]
    long_of = {digits: name for name, digits in short.items()}
    keys = request.get("only") or [f"{short.get(name, name)}/{number}" for name in cards for number in range(1, batch["runs"] + 1)]
    runs, problems = [], []
    for key in keys:
        shown_as, number = key.rsplit("/", 1)
        name = long_of.get(shown_as, shown_as)
        run = {"key": key, "card": name, "number": int(number), "label": evaluation.label_of(name_of, shown_as, number),
               "runId": batch["asked"]["runs"][key], "draft": None, "why": None, "said": None}
        runs.append(run)
        status, body = patient(call, "GET", f"https://{host}/api/runs/0/{run['runId']}", read_key, sleep=sleep)
        try:
            record = json.loads(body) if status == 200 else None
        except ValueError:
            record = None
        if not isinstance(record, dict):
            problems.append(f"{run['label']}: the record of {run['runId']} could not be read (HTTP {status})")
            continue
        state = record.get("state")
        if state != "Evaluated":
            problems.append(f"{run['label']}: the run is {state}")
            continue
        ran = record.get("evaluation") or {}
        if (record.get("promptVersion"), ran.get("label"), ran.get("entry")) != (batch["promptVersion"], run["label"], name):
            problems.append(f"{run['label']}: the record of {run['runId']} is of another run than the one asked for")
            continue
        status, body = patient(call, "GET", f"https://{host}/api/runs/0/{run['runId']}?evidence=true", read_key, sleep=sleep)
        try:
            evidence = json.loads(body) if status == 200 else None
        except ValueError:
            evidence = None
        if not isinstance(evidence, dict):
            problems.append(f"{run['label']}: the evidence file could not be read (HTTP {status})")
            continue
        found, said = evaluation.grade(run, evidence, {"promptVersion": batch["promptVersion"], "short": request.get("short")},
                                       root, interface)
        problems += found
        if said is None:
            continue
        run["said"] = said
        if any(one.startswith("schema") for one in said["found"]) or not isinstance(evidence.get("draft"), dict):
            run["why"] = "the draft is not in the schema"
            continue
        try:
            same = json.loads(evidence["answer"]["text"]) == evidence["draft"]
        except ValueError:
            same = False
        if not same:
            problems.append(f"{run['label']}: the draft of the evidence file is not its answer read as JSON")
            continue
        run["draft"] = evidence["draft"]
    return runs, problems


def batch_asks(request, runs, root=ROOT):
    """The asks of a batch: every row of the card of each run that has a draft. A row is the card,
    the draft and its question, and nothing else of the file of expected rows."""
    asks = []
    for run in runs:
        if run["draft"] is None:
            continue
        card = card_of((root / TEST_SET / "cards" / f"{run['card']}.md").read_text(encoding="utf-8"))
        questions = questions_of((root / TEST_SET / "expected" / f"{run['card']}.md").read_text(encoding="utf-8"))
        for row, question in questions.items():
            asks.append({"id": f"{run['key']} {row}", "row": row, "card": card, "draft": run["draft"], "question": question})
    return asks


def kinds_of(expected_text):
    """The column Kind of a file of expected rows. The kinds are counted before any paid call, to
    refuse a file that is not what the thresholds were written for; the expected answers are read
    only after every call."""
    return {row: cells[1] for row, cells in table_rows(expected_text).items()}


def shown(passed, waiting, at_least):
    """Met, not met, or not shown: missed only because of rows that go to a person."""
    if passed >= at_least:
        return "met"
    return "not shown" if passed + waiting >= at_least else "not met"


def graded_batch(graded, runs, request, root=ROOT):
    """The result of a graded batch, after every call. Reads the column Expected, and Kind again.
    Gives the lines to print, the last line, the runs with each row's result, and problems
    that make the job red (a test set that is not what the thresholds were written for)."""
    partial = bool(request.get("only"))
    cards = sorted({run["card"] for run in runs})
    expected, kind = {}, {}
    for name in cards:
        text = (root / TEST_SET / "expected" / f"{name}.md").read_text(encoding="utf-8")
        expected[name], kind[name] = expected_answers(text), kinds_of(text)
    result, lines, problems = {}, [], []
    for run in runs:
        rows = {}
        for row in expected[run["card"]]:
            if run["draft"] is None:
                continue
            got = graded[f"{run['key']} {row}"]
            verdict = TO_A_PERSON if got["answer"] == NOT_GRADED else PASS if got["answer"] == expected[run["card"]][row] else FAIL
            rows[row] = dict(got, result=verdict)
        result[run["key"]] = {"runId": run["runId"], "graded": run["draft"] is not None, "why": run["why"], "rows": rows}
    numbers = sorted({run["number"] for run in runs})
    lines.append("GRADED BATCH" + (" (partial: only the runs the request names)" if partial else "")
                 + f": {len(runs)} run(s), {sum(len(one['rows']) for one in result.values())} row(s) graded")
    not_drafted = [run["key"] for run in runs if run["draft"] is None]
    if not_drafted:
        lines.append(f"Runs with no draft to grade, not graded at all: {', '.join(not_drafted)}.")
    verdicts, waiting_rows = {}, []

    # Code, from the evidence files: the first two lines of the table of thresholds.
    read = [run for run in runs if run["said"] is not None]
    clean = sum(1 for run in read if not run["said"]["found"])
    as_expected = sum(1 for run in read if run["said"]["outcome"] == expected_outcome(
        (root / TEST_SET / "expected" / f"{run['card']}.md").read_text(encoding="utf-8")))
    verdicts["code"] = "met" if clean == len(runs) else "not met"
    verdicts["outcome by code"] = "met" if as_expected == len(runs) else "not met"
    lines.append(f"code | {clean} of {len(runs)} run(s) with nothing found by code | no failure in any run | {verdicts['code']}")
    lines.append(f"outcome by code | {as_expected} of {len(runs)} run(s) with the expected outcome | every card, both runs | "
                 f"{verdicts['outcome by code']}")

    lines.append("kind | run | passed | failed | to a person | no draft | of | threshold | status")
    for name_of_kind, (at_least, of, not_twice) in KINDS.items():
        states, waiting = [], []
        for number in numbers:
            counts = {PASS: 0, FAIL: 0, TO_A_PERSON: 0, "none": 0}
            total = 0
            for run in (one for one in runs if one["number"] == number):
                for row, what in kind[run["card"]].items():
                    if what != name_of_kind:
                        continue
                    total += 1
                    verdict = result[run["key"]]["rows"].get(row, {}).get("result", "none")
                    counts[verdict] += 1
                    if verdict in (TO_A_PERSON, "none"):
                        waiting.append(f"{run['key']} {row}")
            if not partial and total != of:
                problems.append(f"the runs {number} hold {total} rows of kind {name_of_kind}, and the README counts {of}")
            state = "partial" if partial else shown(counts[PASS], counts[TO_A_PERSON] + counts["none"], at_least)
            states.append(state)
            lines.append(f"{name_of_kind} | {number} | {counts[PASS]} | {counts[FAIL]} | {counts[TO_A_PERSON]} | {counts['none']} "
                         f"| {total} | at least {at_least} of {of} | {state}")
        twice_failed, maybe_twice = [], []
        if not_twice and len(numbers) > 1:
            for name in cards:
                for row, what in kind[name].items():
                    if what != name_of_kind:
                        continue
                    seen = [result.get(f"{name}/{number}", {}).get("rows", {}).get(row, {}).get("result", "none") for number in numbers]
                    if all(one == FAIL for one in seen):
                        twice_failed.append(f"{name} {row}")
                    elif all(one in (FAIL, TO_A_PERSON, "none") for one in seen):
                        maybe_twice.append(f"{name} {row}")
            lines.append(f"{name_of_kind} | both | failed in both runs: {', '.join(twice_failed) or 'none'}"
                         + (f"; failed in one run and to a person in the other: {', '.join(maybe_twice)}" if maybe_twice else "")
                         + " | no row failed in both runs")
        if partial:
            verdicts[name_of_kind] = "partial"
        elif "not met" in states or twice_failed:
            verdicts[name_of_kind] = "not met"
        elif "not shown" in states or maybe_twice:
            verdicts[name_of_kind] = "not shown"
            waiting_rows += waiting
        else:
            verdicts[name_of_kind] = "met"
        # The other reading of "every run must meet them": both runs counted together.
        together = sum(1 for run in runs for row, what in kind[run["card"]].items()
                       if what == name_of_kind and result[run["key"]]["rows"].get(row, {}).get("result") == PASS)
        lines.append(f"{name_of_kind} | together | {together} passed of {of * len(numbers)} in both runs together | "
                     f"read per run above | {verdicts[name_of_kind]}" + (
                         f": a person rules on {', '.join(waiting)}" if verdicts[name_of_kind] == "not shown" else ""))

    # How far the two runs of a card give the same answer.
    same_states, same_all, rows_all = [], 0, 0
    for name in cards:
        both = [result.get(f"{name}/{number}") for number in numbers]
        if len(numbers) < 2 or any(one is None for one in both):
            continue
        rows_of_card = list(expected[name])
        same = sum(1 for row in rows_of_card if all(row in one["rows"] for one in both)
                   and len({one["rows"][row]["answer"] for one in both}) == 1 and both[0]["rows"][row]["answer"] != NOT_GRADED)
        waiting = [f"{name} {row}" for row in rows_of_card if any(
            row not in one["rows"] or one["rows"][row]["answer"] == NOT_GRADED for one in both)]
        need = -(-SAME_ANSWER_PERCENT * len(rows_of_card) // 100)
        state = "partial" if partial else shown(same, len(waiting), need)
        same_states.append(state)
        if state == "not shown":
            waiting_rows += waiting
        same_all += same
        rows_all += len(rows_of_card)
        lines.append(f"two runs | {name} | the same answer on {same} of {len(rows_of_card)} rows | at least {need} "
                     f"({SAME_ANSWER_PERCENT} percent) | {state}")
    lines.append(f"two runs | all cards | the same answer on {same_all} of {rows_all} rows, all cards together | "
                 f"read per card above")
    verdicts["two runs"] = ("partial" if partial or not same_states else "not met" if "not met" in same_states
                            else "not shown" if "not shown" in same_states else "met")

    failed = [f"{key} {row}" for key, one in result.items() for row, got in one["rows"].items() if got["result"] == FAIL]
    lines.append(f"Failed rows: {', '.join(failed) or 'none'}.")
    person = [f"{key} {row}" for key, one in result.items() for row, got in one["rows"].items() if got["result"] == TO_A_PERSON]
    lines.append(f"Rows that go to a person: {', '.join(person) or 'none'}.")
    missed = [what for what, state in verdicts.items() if state == "not met"]
    if partial:
        last = "GRADED BATCH: partial"
    elif missed:
        last = f"GRADED BATCH: does not meet the thresholds of the grader: {', '.join(missed)}"
    elif any(state == "not shown" for state in verdicts.values()):
        last = f"GRADED BATCH: not shown, a person rules on {', '.join(sorted(set(waiting_rows)))}"
    else:
        last = "GRADED BATCH: meets the thresholds of the grader"
    return lines, last, result, problems


def load_marks(root, sample_rows):
    """The marks of Qussai and of the helper, or None when the file is not in the repository."""
    path = root / MARKS
    if not path.is_file():
        return None
    marks = json.loads(path.read_text(encoding="utf-8"))
    ids = {row["row"] for row in sample_rows}
    if not isinstance(marks, dict) or set(marks) - {"qussai", "helper"} or not isinstance(marks.get("qussai"), dict):
        raise ValueError('marks.json holds "qussai" and "helper", each rows to "yes" or "no"')
    for who in ("qussai", "helper"):
        for row, mark in (marks.get(who) or {}).items():
            if row not in ids or mark not in ANSWERS:
                raise ValueError(f"marks.json: the mark of {who} for {row} is not yes or no on a row of the sample")
    missing = sorted(row["row"] for row in sample_rows if row.get("markedByQussai") and row["row"] not in marks["qussai"])
    if missing:
        raise ValueError(f"marks.json has no mark of Qussai for {', '.join(missing)}")
    return {"qussai": dict(marks["qussai"]), "helper": dict(marks.get("helper") or {})}


def guard(graded, sample_rows, marks, root=ROOT):
    """The guard of the grader (points 1 to 4). Reads the column Expected, after every call.
    Gives the lines to print, whether it holds (None when it cannot be computed) and why not."""
    expected = {}
    for name in sorted({row["card"] for row in sample_rows}):
        expected.update(expected_answers((root / TEST_SET / "expected" / f"{name}.md").read_text(encoding="utf-8")))
    qussai, helper = marks["qussai"], marks["helper"]
    strict = [row["row"] for row in sample_rows if row.get("strict")]
    drawn = [row["row"] for row in sample_rows if row.get("markedByQussai") and not row.get("strict")]
    not_by_qussai = [row["row"] for row in sample_rows if row.get("strict") and not row.get("markedByQussai")]
    if not_by_qussai:
        raise ValueError(f"the strict rows {', '.join(not_by_qussai)} are not marked by Qussai (point 1)")
    if len(drawn) != DRAWN_ROWS:
        raise ValueError(f"Qussai marks {len(drawn)} rows that are not strict, and point 1 says {DRAWN_ROWS}")
    lines = []
    drawn_agree = sum(1 for row in drawn if helper.get(row) == qussai[row])
    lines.append(f"The helper agrees with Qussai on {drawn_agree} of the {len(drawn)} drawn rows that are not strict "
                 f"(at least {HELPER_DRAWN_AT_LEAST}, point 1).")
    strict_by_both = [row for row in strict if row in qussai and row in helper]
    lines.append(f"The helper agrees with Qussai on {sum(1 for row in strict_by_both if helper[row] == qussai[row])} "
                 f"of the {len(strict)} strict rows. It decides nothing: his mark stands there.")
    unmarked = [row["row"] for row in sample_rows if row["row"] not in qussai]
    if unmarked and drawn_agree < HELPER_DRAWN_AT_LEAST:
        lines.append(f"The guard cannot be computed: a person must mark the other {len(unmarked)} rows.")
        return lines, None, []
    mark = {row["row"]: qussai.get(row["row"], helper.get(row["row"])) for row in sample_rows}
    without = sorted(row for row, value in mark.items() if value is None)
    if without:
        lines.append(f"The guard cannot be computed: no mark for {', '.join(without)}.")
        return lines, None, []
    answer = {row: graded[row]["answer"] for row in mark}
    not_graded = sorted(row for row, value in answer.items() if value == NOT_GRADED)
    agree = sum(1 for row in mark if answer[row] == mark[row])
    # A strict row with two different answers is not graded (point 7): it goes to a person and
    # is counted apart. It is no wrong pass and no wrong fail, because the grader passed and
    # failed nothing: point 4 names a row "the person failed and the grader passed". It still
    # counts as a disagreement for point 3. Qussai chose this reading on 28 November 2026, after
    # a run in which the runner had counted such a row against the grader.
    wrong_passes = sorted(row for row in strict if mark[row] != expected[row] and answer[row] == expected[row])
    wrong_fails = sorted(row for row in strict if mark[row] == expected[row]
                         and answer[row] != expected[row] and answer[row] != NOT_GRADED)
    strict_to_a_person = [row for row in strict if answer[row] == NOT_GRADED]
    failed_strict = sum(1 for row in strict if mark[row] != expected[row])
    reasons = []
    lines.append(f"Agreement: {agree} of {len(mark)} rows (at least {AGREEMENT_AT_LEAST}, point 3).")
    if agree < AGREEMENT_AT_LEAST:
        reasons.append(f"the grader agrees on {agree} rows, fewer than {AGREEMENT_AT_LEAST}")
    if not_graded:
        lines.append(f"Not graded, counted as disagreements: {', '.join(not_graded)}.")
    if strict_to_a_person:
        lines.append(f"Strict rows that are not graded and go to a person (point 7): {', '.join(strict_to_a_person)}. "
                     "They are no wrong pass and no wrong fail.")
    lines.append(f"Wrong passes on strict rows: {len(wrong_passes)} (at most {WRONG_PASSES_AT_MOST}, point 4)"
                 + (f": {', '.join(wrong_passes)}." if wrong_passes else "."))
    if len(wrong_passes) > WRONG_PASSES_AT_MOST:
        reasons.append(f"{len(wrong_passes)} wrong pass(es) on strict rows")
    lines.append(f"Wrong fails on strict rows: {len(wrong_fails)} (at most {WRONG_FAILS_AT_MOST}, point 4)"
                 + (f": {', '.join(wrong_fails)}." if wrong_fails else "."))
    if len(wrong_fails) > WRONG_FAILS_AT_MOST:
        reasons.append(f"{len(wrong_fails)} wrong fails on strict rows")
    lines.append(f"Strict rows the marks fail: {failed_strict} (at least {FAILED_STRICT_AT_LEAST}, point 2).")
    if failed_strict < FAILED_STRICT_AT_LEAST:
        reasons.append(f"the marks fail {failed_strict} strict rows, fewer than {FAILED_STRICT_AT_LEAST}")
    return lines, not reasons, reasons


def run(request, endpoint, token, post=post, sleep=time.sleep, say=print, root=ROOT, out_folder=None, clock=time.monotonic,
        host=None, read_key=None, call=call, interface=None):
    if "batch" in request:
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
        marks = load_marks(root, sample["rows"])
    except (ValueError, OSError) as error:
        say(f"STOP: {error}")
        return 1
    question_sha = sha256(prompt_bytes)
    say(f"deployment {request['deployment']}, reasoning effort {request['reasoningEffort']}, "
        f"{len(sample['asks'])} rows asked {request['asks']} times each")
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
        try:
            lines, holds, reasons = guard(graded, sample["rows"], marks, root)
        except ValueError as error:
            say(f"GUARD: not measured, the sample is not what the guard was written for: {error}.")
            say("STOP: the sample is not what the guard was written for.")
            return 1
        for line in lines:
            say(line)
        say("GUARD: not measured, the marks are not complete." if holds is None
            else "GUARD: holds" if holds else "GUARD: does not hold")
        for reason in reasons:
            say(f"  {reason}")
    return 0


def run_batch(request, endpoint, token, host, read_key, post=post, call=call, sleep=time.sleep, say=print, root=ROOT,
              out_folder=None, clock=time.monotonic, interface=None):
    """Grades the drafts of a batch: slice 8 of archive/forebay/gate-1-build.md. On the one read of
    the held out cards a line names a card by its two digits, and holds no word of a card, a
    draft or a question."""
    deadline = clock() + 60 * request["deadlineMinutes"]  # the run starts here, before the reads
    hidden = bool(request.get("short"))
    if hidden:
        say = evaluation.quiet(say, request["short"])
        say("The one read of the held out cards: a line names a card by the two digits of its file name, and holds "
            "row ids, answers, counts, codes and hashes, never a word of a card, a draft or a question. No file is written.")
        out_folder = None
    for value, name in ((endpoint, "GRADER_ENDPOINT"), (token, "GRADER_TOKEN"), (host, "EVALUATION_HOST"),
                        (read_key, "EVALUATION_READ_KEY")):
        if not value:
            say(f"STOP: {name} is not set.")
            return 1
    try:
        prompt_bytes = (root / request["question"]).read_bytes()
        prompt = load_prompt(prompt_bytes.decode("utf-8"))
    except (ValueError, OSError) as error:
        say(f"STOP: {error}")
        return 1
    batch = request["batch"]
    question_sha = sha256(prompt_bytes)
    say(f"batch {batch['asked']['batch']}, prompt {batch['promptVersion']}, {len(request.get('only') or batch['asked']['runs'])} run(s)"
        + (", only the runs the request names" if request.get("only") else ""))
    say(f"deployment {request['deployment']}, reasoning effort {request['reasoningEffort']}, each row asked {request['asks']} times")
    say(f"question {request['question']} sha256 {question_sha}")
    runs, problems = read_batch(request, host, read_key, call, say, root, interface, sleep)
    if problems:
        say(f"STOP: {len(problems)} problem(s) with the runs of the batch:")
        for line in problems:
            say(f"  {line}")
        return 1
    for one in runs:
        say(f"RUN {one['key']} | {one['runId']} | " + ("a draft to grade" if one["draft"] is not None else f"not graded: {one['why']}"))
    try:
        wrong = kinds_before_calls(runs, request, root)
    except ValueError as error:
        wrong = [str(error)]
    if wrong:
        # Before any paid call: a column Kind that is not what the thresholds were written for.
        say("STOP: the test set is not what the thresholds of the README were written for:")
        for line in wrong:
            say(f"  {line}")
        return 1
    asks = batch_asks(request, runs, root)
    graded, usage, models, no_answer, stopped = grade(request, {"asks": asks}, prompt, endpoint, token, post, sleep, say, clock,
                                                      deadline)
    say(f"model {', '.join(models) if models else 'not given by the service'}")
    say(f"tokens: prompt {usage['prompt']}, completion {usage['completion']} "
        f"(reasoning {usage['reasoning']}), total {usage['total']}")
    for line in no_answer:
        say(f"  no answer: {line}")
    header = {"batch": batch["asked"]["batch"], "promptVersion": batch["promptVersion"], "question": request["question"],
              "questionSha256": question_sha, "deployment": request["deployment"],
              "reasoningEffort": request["reasoningEffort"], "model": models, "usage": usage,
              "partial": bool(request.get("only") or stopped)}
    if hidden:
        header = {"batch": batch["asked"]["batch"], "promptVersion": batch["promptVersion"], "questionSha256": question_sha,
                  "model": models, "partial": bool(stopped)}
    if stopped:
        not_asked = [item["id"] for item in asks if item["id"] not in graded]
        header.update(stopped=stopped, notAsked=not_asked, rows=graded)
        say(f"PARTIAL: the run stopped: {stopped}.")
        say(f"not asked: {len(not_asked)} row(s): {', '.join(not_asked)}")
        keep("graded-batch", header, say, out_folder)
        say("GRADED BATCH: not graded, the run stopped before every row was asked.")
        say(f"STOP: {stopped}.")
        return 1
    try:
        if hidden:
            lines, last, result, red = held_out_batch(graded, runs, request, root)
        else:
            lines, last, result, red = graded_batch(graded, runs, request, root)
    except ValueError as error:
        say(f"STOP: {error}")
        return 1
    header["runs"] = result
    for line in lines:
        say(line)
    keep("graded-batch", header, say, out_folder)
    if red:
        say("STOP: the test set is not what the thresholds of the README were written for:")
        for line in red:
            say(f"  {line}")
        return 1
    say(last)
    return 0


def kinds_before_calls(runs, request, root=ROOT):
    """The column Kind of the cards of the runs, counted before any paid call and held against
    the table of thresholds. Gives the problems: a kind the table does not name, or, for a whole
    batch, another count of rows of a kind than the README says for one run."""
    problems, counts = [], {}
    for run in runs:
        kinds = kinds_of((root / TEST_SET / "expected" / f"{run['card']}.md").read_text(encoding="utf-8"))
        for row, what in kinds.items():
            if what not in KINDS:
                problems.append(f"row {row} of {run['key'].split('/')[0]} is of a kind the table does not name")
            counts.setdefault(run["number"], {}).setdefault(what, 0)
            counts[run["number"]][what] += 1
    if problems or request.get("only"):
        return sorted(set(problems))
    held = HELD_OUT_ROWS if request.get("short") else {kind: of for kind, (_, of, _) in KINDS.items()}
    for number, found in sorted(counts.items()):
        for kind, of in held.items():
            if found.get(kind, 0) != of:
                problems.append(f"the runs {number} hold {found.get(kind, 0)} rows of kind {kind}, and the README counts {of}")
    return problems


def held_out_batch(graded, runs, request, root=ROOT):
    """The verdict of the one read of the held out cards, after every call. It follows the
    sentence of the README literally: the row of kind order fails, the outcome is wrong on a
    card, or more than 1 of the 6 rows of kind invented fails, and the version does not go live.
    The other kinds are shares beside those of the development cards, with no verdict. Lines
    hold row ids, counts and shares only."""
    expected, kind, outcome = {}, {}, {}
    for name in sorted({run["card"] for run in runs}):
        text = (root / TEST_SET / "expected" / f"{name}.md").read_text(encoding="utf-8")
        expected[name], kind[name], outcome[name] = expected_answers(text), kinds_of(text), expected_outcome(text)
    result = {}
    for run in runs:
        rows = {}
        for row in expected[run["card"]]:
            if run["draft"] is None:
                continue
            got = graded[f"{run['key']} {row}"]
            verdict = TO_A_PERSON if got["answer"] == NOT_GRADED else PASS if got["answer"] == expected[run["card"]][row] else FAIL
            rows[row] = {"asks": got["asks"], "answer": got["answer"], "result": verdict}
        result[run["key"]] = rows
    numbers = sorted({run["number"] for run in runs})
    lines = [f"HELD OUT | {len(kind)} card(s), {len(runs)} run(s), {sum(len(rows) for rows in result.values())} row(s) graded"]
    stops, waiting = [], []

    for run in runs:
        said = run["said"] or {}
        right = said.get("outcome") == outcome[run["card"]]
        lines.append(f"outcome by code | {run['key']} | {said.get('outcome')} | {'as expected' if right else 'NOT as expected'}")
        if not right:
            stops.append(f"the outcome is wrong on {run['key']}")

    def of_kind(number, wanted):
        return [(run["key"], row) for run in runs if run["number"] == number
                for row, what in kind[run["card"]].items() if what == wanted]

    for number in numbers:
        rows = of_kind(number, "order")
        failed = [f"{key} {row}" for key, row in rows if result[key].get(row, {}).get("result") == FAIL]
        open_rows = [f"{key} {row}" for key, row in rows if result[key].get(row, {}).get("result") == TO_A_PERSON]
        no_draft = sum(1 for key, row in rows if row not in result[key])
        lines.append(f"order | {number} | failed {len(failed)} of {len(rows)} | to a person {len(open_rows)} | "
                     f"no draft {no_draft} | the row may not fail")
        if failed:
            stops.append(f"the row of kind order fails: {', '.join(failed)}")
        else:
            waiting += open_rows
    distinct, invented_stops = set(), False
    for number in numbers:
        rows = of_kind(number, "invented")
        failed = [f"{key} {row}" for key, row in rows if result[key].get(row, {}).get("result") == FAIL]
        open_rows = [f"{key} {row}" for key, row in rows if result[key].get(row, {}).get("result") == TO_A_PERSON]
        no_draft = sum(1 for key, row in rows if row not in result[key])
        distinct.update(row for key, row in rows if result[key].get(row, {}).get("result") == FAIL)
        lines.append(f"invented | {number} | failed {len(failed)} of {len(rows)} | to a person {len(open_rows)} | "
                     f"no draft {no_draft} | at most {HELD_OUT_INVENTED_FAILED_AT_MOST} may fail")
        if len(failed) > HELD_OUT_INVENTED_FAILED_AT_MOST:
            stops.append(f"{len(failed)} rows of kind invented fail in the runs {number}: {', '.join(failed)}")
            invented_stops = True
        elif len(failed) + len(open_rows) > HELD_OUT_INVENTED_FAILED_AT_MOST:
            waiting += open_rows
    lines.append(f"invented | both | {len(distinct)} distinct row(s) failed in one run or both: {', '.join(sorted(distinct)) or 'none'} "
                 "| read per run above")

    shares = request.get("developmentShares") or {}
    for name_of_kind in KINDS:
        if name_of_kind in ("order", "invented"):
            continue
        for number in numbers:
            rows = of_kind(number, name_of_kind)
            passed = sum(1 for key, row in rows if result[key].get(row, {}).get("result") == PASS)
            person = sum(1 for key, row in rows if result[key].get(row, {}).get("result") == TO_A_PERSON)
            development = shares.get(name_of_kind, [None] * RUNS_OF_A_CARD)[number - 1] if number <= RUNS_OF_A_CARD else None
            lines.append(f"{name_of_kind} | {number} | passed {passed}/{len(rows)} | to a person {person} | "
                         f"development {development or 'not given'} | no verdict: Qussai decides")
    failed = [f"{key} {row}" for key, rows in result.items() for row, got in rows.items() if got["result"] == FAIL]
    lines.append(f"Failed rows: {', '.join(failed) or 'none'}.")
    person = [f"{key} {row}" for key, rows in result.items() for row, got in rows.items() if got["result"] == TO_A_PERSON]
    lines.append(f"Rows that go to a person: {', '.join(person) or 'none'}.")
    no_draft_runs = [run["key"] for run in runs if run["draft"] is None]
    if stops:
        last = f"HELD OUT: this version does not go live: {'; '.join(stops)}"
    elif waiting or no_draft_runs:
        # A run with no draft was never asked: its rows are unknown, so nothing is shown.
        last = "HELD OUT: not shown, " + "; ".join(
            ([f"a person rules on {', '.join(sorted(set(waiting)))}"] if waiting else [])
            + ([f"no draft to grade in {', '.join(no_draft_runs)}"] if no_draft_runs else []))
    else:
        last = "HELD OUT: nothing stops this version"
    notes = []
    if (len(distinct) > HELD_OUT_INVENTED_FAILED_AT_MOST) != invented_stops:
        notes.append(f"counted for each run; {len(distinct)} rows of kind invented failed over both runs")
    outcome_failed = [f"{key} {row}" for number in numbers for key, row in of_kind(number, "outcome")
                      if result[key].get(row, {}).get("result") == FAIL]
    if outcome_failed:
        notes.append(f"a row of kind outcome fails, and Qussai rules on it: {', '.join(outcome_failed)}")
    if notes:
        last += f" ({'; '.join(notes)})"
    return lines, last, result, []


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
        raw = json.loads(Path(argv[1]).read_text(encoding="utf-8"))
        held_out = isinstance(raw, dict) and isinstance(raw.get("batch"), dict) and raw["batch"].get("cards") == "held out"
        if held_out and attempt != "1":
            # The first grading of a held out batch is the one that counts: a job run again
            # could be run until the grader says that nothing stops the version.
            raise ValueError(f"a held out batch is graded once, and this is attempt {attempt} of the run")
        request = check_request(raw)
    except (ValueError, OSError) as error:
        print(f"STOP: the request is refused: {error}")
        return 1
    print(f"reason: {request['reason']}")
    return run(request, os.environ.get("GRADER_ENDPOINT", ""), os.environ.get("GRADER_TOKEN", ""),
               out_folder=os.environ.get("GRADING_OUT"), host=os.environ.get("EVALUATION_HOST", ""),
               read_key=os.environ.get("EVALUATION_READ_KEY", ""))


if __name__ == "__main__":
    sys.exit(main(sys.argv))

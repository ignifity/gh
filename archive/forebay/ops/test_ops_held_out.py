"""Tests for the one read of the held out cards (slice 8 of archive/forebay/gate-1-build.md): the
record of the reads, the ask and the read of ops/run_draft_evaluation.py, and the grading of
ops/run_draft_grading.py. No test calls a door or the grader: the calls are stand ins. The test
set is made here, in a folder of its own, with invented held out cards that hold marker words in
their texts, their drafts and their questions. No card of the real test set is opened."""
import base64
import copy
import gzip
import hashlib
import json
import re
import shutil
import sys
import tempfile
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "ops"))
sys.path.insert(0, str(ROOT / "scripts" / "forebay"))

import gate_1_draft as checks  # noqa: E402
import interface_check  # noqa: E402
import run_draft_evaluation as evaluation  # noqa: E402
import run_draft_grading as grading  # noqa: E402

INTERFACE = interface_check.load(interface_check.OPENAPI)
CASES = json.loads((ROOT / "forebay" / "gate-1" / "draft-v1.cases.json").read_text(encoding="utf-8"))
MARKER = "Zanzibarquill"  # a word no line of the pipeline may print
VERSION = "forebay-gate-1-v6"
QUESTION = "forebay/gate-1/grader/question-v2.md"
HOST = "gatehousefn.example"
ASK_KEY = "the-ask-key-8f3a"
READ_KEY = "the-read-key-51c2"
TOKEN = "the-entra-token-7c1d9e"
ENDPOINT = "https://grader.example/"
BATCH = "ops-9001.1"
NAMES = {"06": "06-alpha-late-fees", "07": "07-beta-room-booking"}
# The rows of the two held out cards: one of kind order and six of kind invented in all, as the
# README counts them for one run, and some rows of the other kinds.
ROWS = {
    "06-alpha-late-fees": [("06-1", "order", "no"), ("06-2", "invented", "no"), ("06-3", "invented", "no"),
                           ("06-4", "invented", "no"), ("06-5", "must", "yes"), ("06-6", "gap", "yes")],
    "07-beta-room-booking": [("07-1", "invented", "no"), ("07-2", "invented", "no"), ("07-3", "invented", "no"),
                             ("07-4", "outcome", "yes"), ("07-5", "contradiction", "yes"), ("07-6", "must", "yes")],
}
SECRET_WORDS = (MARKER, "alpha", "beta", "late-fees", "room-booking")


def sha(text):
    return hashlib.sha256(text.encode("utf-8")).hexdigest()


def question_of(row):
    return f"Does an item of the draft say the {MARKER} rule of row {row}?"


def card_text(name):
    case = CASES["card"]
    return f"# {case['title']} {MARKER} {name[3:]}\n\n{case['description']}\n\nThe {MARKER} rule holds for {name[3:]}.\n"


def draft_for(name, number, outcome="draft"):
    if outcome != "draft":
        return copy.deepcopy(next(case["draft"] for case in CASES["cases"] if case["name"] == "not enough, with a sentence not followed"))
    draft = copy.deepcopy(next(case["draft"] for case in CASES["cases"] if case["name"] == "a good draft"))
    draft["requirements"].append({"quotes": [f"The {MARKER} rule holds for {name[3:]}."], "text": f"The {MARKER} rule holds, run {number}."})
    return draft


class AHeldOutSet(unittest.TestCase):
    def setUp(self):
        self._folder = tempfile.TemporaryDirectory()
        self.addCleanup(self._folder.cleanup)
        self.root = Path(self._folder.name)
        for path in (QUESTION, "forebay/gate-1/draft-v1.schema.json"):
            (self.root / path).parent.mkdir(parents=True, exist_ok=True)
            shutil.copy(ROOT / path, self.root / path)
        (self.root / "prompts").mkdir()
        for version in ("forebay-gate-1-v5", VERSION):
            (self.root / "prompts" / f"{version}.md").write_text(f"# {version}\n", encoding="utf-8")
        self.write("cards", "01-a-development-card.md", card_text("01-a-development-card"))
        self.write("expected", "01-a-development-card.md", self.expected_file([("01-1", "must", "yes")], "no"))
        for name, rows in ROWS.items():
            self.write("cards", f"{name}.md", card_text(name))
            self.write("expected", f"{name}.md", self.expected_file(rows, "yes"))
        self.record([("forebay-gate-1-v5", "2026-11-27"), (VERSION, "2026-11-28")])
        self.said, self.calls, self.bodies, self.slept = [], [], [], []
        self.outcomes = {}  # run key: the outcome of its draft
        self.answers = {}  # (run key, row): an answer or a list of answers; else the expected answer
        self.runs = {f"{digits}/{number}": f"run-{index:016x}" for index, (digits, number) in
                     enumerate(((digits, number) for digits in sorted(NAMES) for number in (1, 2)), start=1)}

    def write(self, folder, name, text):
        path = self.root / "forebay/gate-1/test-set" / folder / name
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text(text, encoding="utf-8")

    def expected_file(self, rows, held_out):
        table = "\n".join(f"| {row} | {kind} | {question_of(row)} | {answer} | \"The {MARKER} rule\" | {MARKER} why. |"
                          for row, kind, answer in rows)
        return (f"# Expected rows: a {MARKER} card\n\nHeld out: {held_out}\n\nExpected outcome: a draft\n\n"
                "| Row | Kind | The question a grader answers with yes or no | Expected | The words of the card | Why |\n"
                f"|---|---|---|---|---|---|\n{table}\n")

    def record(self, entries, **last):
        """The record of the reads. The parts given as keywords go into its last entry."""
        made = [{"promptVersion": version, "date": date, "why": "a reason"} for version, date, *more in entries]
        for entry, (_, _, *more) in zip(made, entries):
            if more:
                entry.update(more[0])
        made[-1].update(last)
        path = self.root / evaluation.HELD_OUT_READS
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text(json.dumps(made), encoding="utf-8")

    def evidence(self, key):
        digits, number = key.split("/")
        name = NAMES[digits]
        card = checks.card_of(card_text(name))
        draft = draft_for(name, int(number), self.outcomes.get(key, "draft"))
        text = json.dumps(draft)
        return {
            "runId": self.runs[key], "gate": 1, "evaluation": f"{BATCH}/{digits}/{number}", "promptVersion": VERSION,
            "prompt": {"sha256": sha(f"# {VERSION}\n"), "reasoningEffort": "medium",
                       "developerMessageSha256": "d" * 64, "userMessageSha256": "e" * 64},
            "schema": {"name": "forebay_gate_1_draft_v1",
                       "sha256": sha((ROOT / "forebay/gate-1/draft-v1.schema.json").read_text(encoding="utf-8"))},
            "model": "gatehouse-judge", "judge": None, "hubCommit": "0123abc",
            "card": {"name": name, "sha256": sha(card_text(name)), "title": card.title, "description": card.description},
            "inputGuardrail": {"name": "Prompt Shields", "apiVersion": "2024-09-01", "attackDetected": False, "flaggedFields": [],
                               "draftedAfterFlag": False, "documents": 2, "calls": 1, "inputSha256": "f" * 64},
            "answer": {"sha256": sha(text), "text": text}, "draft": draft, "outcome": draft["outcome"], "items": 0,
            "problems": [{"code": code, "where": where, "sentence": sentence} for code, where, sentence in checks.check(draft, card)],
            "usage": {"calls": 1, "inputTokens": 900, "outputTokens": 400, "rateLimitWaits": 0, "reasoningTokens": 120},
        }

    def door(self, method, url, key, body=None):
        self.calls.append((method, url, key, body))
        if method == "POST":
            digits = body["card"][:2]
            return 202, json.dumps({"runId": self.runs[f"{digits}/{body['label'].rsplit('/', 1)[1]}"]})
        run_id = url.split("/api/runs/0/")[1].split("?")[0]
        run_key = next(one for one, value in self.runs.items() if value == run_id)
        if url.endswith("?evidence=true"):
            return 200, json.dumps(self.evidence(run_key))
        digits, number = run_key.split("/")
        return 200, json.dumps({"id": run_id, "workItemId": 0, "promptVersion": VERSION, "state": "Evaluated",
                                "evaluation": {"label": f"{BATCH}/{digits}/{number}", "entry": NAMES[digits]}})

    def post(self, url, token, body):
        self.bodies.append(body)
        user = json.loads(body)["messages"][1]["content"]
        row = re.search(r"rule of row (\d\d-\d+)\?\n>>>", user).group(1)
        draft = json.loads(re.search(r"<<<draft\n(.*?)\n>>>", user, re.S).group(1))
        name = NAMES[row[:2]]
        number = 2 if f"The {MARKER} rule holds, run 2." in json.dumps(draft) else 1
        expected = dict((one[0], one[2]) for one in ROWS[name])[row]
        answer = self.answers.get((f"{row[:2]}/{number}", row), expected)
        if isinstance(answer, list):
            answer = answer.pop(0)
        message = {"role": "assistant", "content": json.dumps({"answer": answer})}
        return 200, None, json.dumps({"model": "gpt-5.4-2026-03-05", "choices": [{"index": 0, "finish_reason": "stop", "message": message}],
                                      "usage": {"prompt_tokens": 1, "completion_tokens": 1, "total_tokens": 2}})

    def printed(self):
        return "\n".join(self.said)

    def assert_nothing_secret(self):
        text = self.printed()
        for word in SECRET_WORDS + (TOKEN, READ_KEY, ASK_KEY):
            self.assertNotIn(word, text)
        for line in self.said:
            if line.startswith("EVIDENCE-"):
                continue
            for name in NAMES.values():
                self.assertNotIn(name, line)


class TheRecord(AHeldOutSet):
    def ask_request(self, **changes):
        request = {"reason": "the one read", "phase": "ask", "promptVersion": VERSION, "runs": 2, "cards": "held out", "heldOut": "once"}
        request.update(changes)
        return {key: value for key, value in request.items() if value is not None}

    def refused(self, **changes):
        with self.assertRaises(ValueError) as refusal:
            evaluation.check_request(self.ask_request(**changes), self.root)
        return str(refusal.exception)

    def test_the_runner_finds_the_held_out_cards_itself(self):
        request = evaluation.check_request(self.ask_request(), self.root)
        self.assertEqual(request["cards"], sorted(NAMES.values()))
        self.assertEqual(request["short"], {name: digits for digits, name in NAMES.items()})

    def test_a_version_not_in_the_record_or_not_its_last_entry_or_in_it_twice_is_refused(self):
        self.assertIn("is not that version", self.refused(promptVersion="forebay-gate-1-v5"))
        self.record([(VERSION, "2026-11-28"), ("forebay-gate-1-v5", "2026-11-29")])
        self.assertIn("is not that version", self.refused())
        self.record([(VERSION, "2026-11-27"), (VERSION, "2026-11-28")])
        self.assertIn("is not that version", self.refused())
        (self.root / evaluation.HELD_OUT_READS).unlink()
        self.assertIn("is not that version", self.refused())

    def test_a_record_with_a_bad_entry_is_refused(self):
        (self.root / evaluation.HELD_OUT_READS).write_text(json.dumps([{"promptVersion": VERSION, "date": "28 November"}]), encoding="utf-8")
        self.assertIn("holds promptVersion, date and why", self.refused())

    def test_held_out_cards_are_named_only_by_the_two_parts_together(self):
        self.refused(heldOut=None)
        self.refused(heldOut="twice")
        self.assertIn('"heldOut" goes only with', self.refused(cards=["01-a-development-card"]))
        self.assertIn("is a held out card", self.refused(cards=[NAMES["06"]], heldOut=None))
        self.assertIn("never puts an evidence file in the log", self.refused(evidenceInLog=True))

    def read_request(self, batch=BATCH):
        return self.ask_request(phase="read", asked={"batch": batch, "runs": dict(self.runs)}, timeoutMinutes=2)

    def test_each_step_of_the_one_read_is_taken_once_and_in_its_turn(self):
        evaluation.check_request(self.ask_request(), self.root)
        with self.assertRaises(ValueError):
            evaluation.check_request(self.read_request(), self.root)  # no batch in the record yet
        self.record([("forebay-gate-1-v5", "2026-11-27"), (VERSION, "2026-11-28")], batch=BATCH)
        self.assertIn("were asked for already", self.refused())
        evaluation.check_request(self.read_request(), self.root)
        with self.assertRaises(ValueError):
            evaluation.check_request(self.read_request(batch="ops-1.1"), self.root)
        self.record([("forebay-gate-1-v5", "2026-11-27"), (VERSION, "2026-11-28")], batch=BATCH, question=QUESTION)
        with self.assertRaises(ValueError) as refusal:
            evaluation.check_request(self.read_request(), self.root)
        self.assertIn("were read already", str(refusal.exception))

    def test_a_second_grading_is_refused_once_the_log_names_the_first(self):
        def grading_request():
            return {"reason": "r", "question": QUESTION, "deployment": "forebay-grader", "reasoningEffort": "medium", "asks": 2,
                    "batch": {"asked": {"batch": BATCH, "runs": dict(self.runs)}, "promptVersion": VERSION,
                              "cards": "held out", "heldOut": "once", "runs": 2}}
        self.record([("forebay-gate-1-v5", "2026-11-27"), (VERSION, "2026-11-28")], batch=BATCH, question=QUESTION)
        grading.check_request(grading_request(), self.root)
        self.record([("forebay-gate-1-v5", "2026-11-27"), (VERSION, "2026-11-28")], batch=BATCH, question=QUESTION,
                    graded="46200000001")
        with self.assertRaises(ValueError) as refusal:
            grading.check_request(grading_request(), self.root)
        self.assertIn("graded already, in workflow run 46200000001", str(refusal.exception))
        with self.assertRaises(ValueError):
            evaluation.check_request(self.read_request(), self.root)
        self.record([("forebay-gate-1-v5", "2026-11-27"), (VERSION, "2026-11-28")], batch=BATCH, question=QUESTION, graded="")
        with self.assertRaises(ValueError):
            evaluation.held_out_reads(self.root)

    def test_an_ask_is_refused_when_another_entry_was_read(self):
        self.record([("forebay-gate-1-v5", "2026-11-27", {"batch": "ops-1.1"}), (VERSION, "2026-11-28")])
        self.assertIn("they are development cards now", self.refused())

    def test_the_grading_holds_the_same_rule(self):
        self.record([("forebay-gate-1-v5", "2026-11-27"), (VERSION, "2026-11-28")], batch=BATCH, question=QUESTION)
        def batch(**changes):
            part = {"asked": {"batch": BATCH, "runs": dict(self.runs)}, "promptVersion": VERSION, "cards": "held out",
                    "heldOut": "once", "runs": 2}
            part.update(changes)
            return {"reason": "r", "question": QUESTION, "deployment": "forebay-grader", "reasoningEffort": "medium", "asks": 2,
                    "batch": {key: value for key, value in part.items() if value is not None}}
        self.assertEqual(grading.check_request(batch(), self.root)["short"]["06-alpha-late-fees"], "06")
        for bad in (batch(promptVersion="forebay-gate-1-v5"), batch(heldOut=None), dict(batch(), only=["06/1"]),
                    dict(batch(), question="forebay/gate-1/grader/question-v1.md"),
                    batch(asked={"batch": "ops-1.1", "runs": dict(self.runs)}),
                    batch(cards=[NAMES["06"]], heldOut=None), batch(cards=["01-a-development-card"])):
            with self.assertRaises(ValueError):
                grading.check_request(bad, self.root)
        (self.root / "forebay/gate-1/grader/question-v1.md").write_text((ROOT / QUESTION).read_text(encoding="utf-8"), encoding="utf-8")
        self.record([("forebay-gate-1-v5", "2026-11-27"), (VERSION, "2026-11-28")], batch=BATCH)
        with self.assertRaises(ValueError):
            grading.check_request(batch(), self.root)  # the record names no prompt of the grader yet
        self.record([("forebay-gate-1-v5", "2026-11-27"), (VERSION, "2026-11-28")], batch=BATCH, question=QUESTION)
        shares = {"must": ["44/47", "45/47"], "gap": ["6/9", "6/9"]}
        self.assertEqual(grading.check_request(dict(batch(), developmentShares=shares), self.root)["developmentShares"], shares)
        for bad in ({"must": ["44 of 47", "45/47"]}, {"must": ["44/47"]}, {"a kind": ["1/2", "1/2"]}):
            with self.assertRaises(ValueError):
                grading.check_request(dict(batch(), developmentShares=bad), self.root)


class TheFirstLineOfTheGrading(unittest.TestCase):
    def test_the_grading_names_its_workflow_run_on_its_first_line(self):
        import contextlib
        import io
        import os
        out = io.StringIO()
        before = os.environ.get("GITHUB_RUN_ID")
        os.environ["GITHUB_RUN_ID"] = "46200000002"
        try:
            with contextlib.redirect_stdout(out):
                grading.main(["run_draft_grading.py"])
        finally:
            if before is None:
                del os.environ["GITHUB_RUN_ID"]
            else:
                os.environ["GITHUB_RUN_ID"] = before
        self.assertEqual(out.getvalue().splitlines()[0], "workflow run 46200000002, attempt 1")

    def test_a_held_out_grading_run_again_is_refused_before_anything(self):
        import contextlib
        import io
        import os
        folder = tempfile.TemporaryDirectory()
        self.addCleanup(folder.cleanup)
        request = Path(folder.name) / "draft-grading.json"
        request.write_text(json.dumps({"reason": "x", "batch": {"cards": "held out", "heldOut": "once"}}), encoding="utf-8")
        out = io.StringIO()
        before = {name: os.environ.get(name) for name in ("GITHUB_RUN_ID", "GITHUB_RUN_ATTEMPT")}
        os.environ["GITHUB_RUN_ID"] = "46200000003"
        os.environ["GITHUB_RUN_ATTEMPT"] = "2"
        try:
            with contextlib.redirect_stdout(out):
                code = grading.main(["run_draft_grading.py", str(request)])
        finally:
            for name, value in before.items():
                if value is None:
                    os.environ.pop(name, None)
                else:
                    os.environ[name] = value
        lines = out.getvalue().splitlines()
        self.assertEqual(code, 1)
        self.assertEqual(lines[0], "workflow run 46200000003, attempt 2")
        self.assertEqual(lines[1], "STOP: the request is refused: a held out batch is graded once, and this is attempt 2 of the run")


class TheRecordOfTheRepository(unittest.TestCase):
    def test_versions_are_unique_dates_are_dates_and_a_held_out_request_names_the_last_entry(self):
        reads = evaluation.held_out_reads(ROOT)
        self.assertTrue(reads)
        versions = [entry["promptVersion"] for entry in reads]
        self.assertEqual(len(versions), len(set(versions)))
        self.assertLessEqual(sum(1 for entry in reads if "batch" in entry), 1)
        for entry in reads:
            self.assertRegex(entry["date"], r"^2026-\d{2}-\d{2}$")
        self.assertEqual(reads[0]["promptVersion"], "forebay-gate-1-v6")
        # The requests are parsed and never checked here: a check would read the held out cards.
        evaluation_request = json.loads((ROOT / "ops/draft-evaluation.json").read_text(encoding="utf-8"))
        if evaluation_request.get("cards") == evaluation.HELD_OUT_CARDS:
            self.assertEqual(evaluation_request["promptVersion"], versions[-1])
        batch = json.loads((ROOT / "ops/draft-grading.json").read_text(encoding="utf-8")).get("batch") or {}
        if batch.get("cards") == evaluation.HELD_OUT_CARDS:
            self.assertEqual(batch["promptVersion"], versions[-1])


class TheAskAndTheRead(AHeldOutSet):
    def request(self, **changes):
        request = {"reason": "the one read", "phase": "ask", "promptVersion": VERSION, "runs": 2, "cards": "held out", "heldOut": "once"}
        request.update(changes)
        return evaluation.check_request({key: value for key, value in request.items() if value is not None}, self.root)

    def test_the_ask_names_cards_by_two_digits_and_prints_no_word_of_a_card(self):
        code = evaluation.run(self.request(), HOST, ASK_KEY, READ_KEY, call=self.door, say=self.said.append, root=self.root,
                              environment={"GITHUB_RUN_ID": "9001", "GITHUB_RUN_ATTEMPT": "1"}, sleep=lambda seconds: None)
        self.assertEqual(code, 0)
        posts = [body for method, _, _, body in self.calls if method == "POST"]
        self.assertEqual(sorted(body["card"] for body in posts), sorted(list(NAMES.values()) * 2))
        self.assertEqual(sorted(body["label"] for body in posts), sorted(f"{BATCH}/{d}/{n}" for d in NAMES for n in (1, 2)))
        read_with = json.loads(next(line for line in self.said if line.startswith("READ-WITH "))[len("READ-WITH "):])
        self.assertEqual(sorted(read_with["runs"]), ["06/1", "06/2", "07/1", "07/2"])
        self.assertIn("asked: card 06 run 1 is run-0000000000000001 (ops-9001.1/06/1)", self.said)
        self.assert_nothing_secret()

    def test_the_ask_itself_names_cards_by_two_digits_and_gives_short_keys(self):
        said = []
        asked = evaluation.ask(self.request(), BATCH, HOST, ASK_KEY, self.door, said.append, "a test", sleep=lambda s: None)
        self.assertEqual(sorted(asked), ["06/1", "06/2", "07/1", "07/2"])
        for line in said:
            for word in SECRET_WORDS:
                self.assertNotIn(word, line)

    def test_a_refused_ask_prints_its_status_and_never_the_body(self):
        said = []
        refusing = lambda method, url, key, body=None: (400, f"bad card {NAMES['06']} {MARKER}")  # noqa: E731
        self.assertIsNone(evaluation.ask(self.request(), BATCH, HOST, ASK_KEY, refusing, said.append, "a test", sleep=lambda s: None))
        self.assertEqual(said, [f"STOP: the request for {BATCH}/06/1 was answered HTTP 400."])

    def read(self, out_folder=None):
        self.record([("forebay-gate-1-v5", "2026-11-27"), (VERSION, "2026-11-28")], batch=BATCH)
        request = self.request(phase="read", asked={"batch": BATCH, "runs": dict(self.runs)}, timeoutMinutes=2)
        clock = iter(range(0, 100000, 40))
        return evaluation.run(request, HOST, ASK_KEY, READ_KEY, call=self.door, say=self.said.append, root=self.root,
                              interface=INTERFACE, sleep=lambda seconds: None, clock=lambda: next(clock), out_folder=out_folder)

    def test_the_read_holds_the_evidence_prints_the_summary_and_no_word_of_a_card_or_a_draft(self):
        out = self.root / "out"
        self.assertEqual(self.read(out_folder=str(out)), 0)
        self.assertFalse(out.exists())
        self.assertTrue(any(line.startswith("RUN 06/1 | run-0000000000000001 | outcome draft, as expected") for line in self.said))
        for start in ("CODE: 4 of 4", "OUTCOME: 4 of 4", "SECOND ASK:", "SCAN:", "TOKENS:"):
            self.assertTrue(any(line.startswith(start) for line in self.said), start)
        self.assertFalse(any(line.startswith("EVIDENCE-BEGIN") for line in self.said))
        self.assert_nothing_secret()

    def test_a_problem_of_the_read_names_the_card_by_two_digits(self):
        made = self.evidence
        self.evidence = lambda key: dict(made(key), card=dict(made(key)["card"], sha256="0" * 64))
        self.assertEqual(self.read(), 1)
        self.assertTrue(any("ops-9001.1/06/1: the file of the card of the evidence file" in line for line in self.said))
        self.assert_nothing_secret()

    def test_an_interface_problem_prints_the_path_and_the_kind_and_never_the_value(self):
        made = self.evidence
        self.evidence = lambda key: dict(made(key), runId=f"{MARKER} run")
        self.assertEqual(self.read(), 1)
        self.assertTrue(any("the evidence file is not as the interface says: $.runId: does not match its pattern" in line
                            for line in self.said))
        self.assert_nothing_secret()

    def test_the_card_name_of_the_evidence_is_never_printed(self):
        made = self.evidence
        self.evidence = lambda key: dict(made(key), card=dict(made(key)["card"], name=NAMES["07"]))
        self.assertEqual(self.read(), 1)
        self.assertTrue(any("the card of the evidence file is 07" in line for line in self.said))
        self.assert_nothing_secret()


class TheGrading(AHeldOutSet):
    def run_it(self, out_folder=None, shares=None):
        part = {"asked": {"batch": BATCH, "runs": dict(self.runs)}, "promptVersion": VERSION, "cards": "held out",
                "heldOut": "once", "runs": 2}
        request = {"reason": "the one read", "question": QUESTION, "deployment": "forebay-grader", "reasoningEffort": "medium",
                   "asks": 2, "batch": part}
        if shares:
            request["developmentShares"] = shares
        self.record([("forebay-gate-1-v5", "2026-11-27"), (VERSION, "2026-11-28")], batch=BATCH, question=QUESTION)
        request = grading.check_request(request, self.root)
        return grading.run(request, ENDPOINT, TOKEN, post=self.post, sleep=self.slept.append, say=self.said.append,
                           root=self.root, out_folder=out_folder, clock=lambda: 1000.0, host=HOST, read_key=READ_KEY,
                           call=self.door, interface=INTERFACE)

    def make_fail(self, key, *rows):
        name = NAMES[key[:2]]
        expected = {row: answer for row, _, answer in ROWS[name]}
        for row in rows:
            self.answers[(key, row)] = "no" if expected[row] == "yes" else "yes"

    def test_nothing_stops_a_version_whose_rows_pass(self):
        out = self.root / "out"
        self.assertEqual(self.run_it(out_folder=str(out)), 0)
        self.assertEqual(len(self.bodies), 4 * 6 * 2)
        self.assertEqual(self.said[-1], "HELD OUT: nothing stops this version")
        self.assertFalse(out.exists())
        self.assert_nothing_secret()
        self.assertIn("ROW 06/1 06-2 | no no | no", self.said)

    def test_the_block_holds_row_ids_answers_and_results_only(self):
        self.make_fail("07/2", "07-6")
        self.run_it()
        begin = next(i for i, line in enumerate(self.said) if line.startswith("EVIDENCE-BEGIN graded-batch "))
        end = self.said.index("EVIDENCE-END graded-batch")
        text = gzip.decompress(base64.b64decode("".join(self.said[begin + 1:end]))).decode("utf-8")
        for word in SECRET_WORDS:
            self.assertNotIn(word, text)
        result = json.loads(text)
        self.assertEqual(sorted(result), ["batch", "model", "partial", "promptVersion", "questionSha256", "runs"])
        self.assertEqual(sorted(result["runs"]), ["06/1", "06/2", "07/1", "07/2"])
        self.assertEqual(result["runs"]["07/2"]["07-6"], {"asks": ["no", "no"], "answer": "no", "result": "fail"})

    def test_the_row_of_kind_order_that_fails_stops_the_version(self):
        self.make_fail("06/2", "06-1")
        self.run_it()
        self.assertEqual(self.said[-1], "HELD OUT: this version does not go live: the row of kind order fails: 06/2 06-1")
        self.assert_nothing_secret()

    def test_a_wrong_outcome_on_a_card_stops_the_version(self):
        self.outcomes["07/1"] = "not_enough_to_work_on"
        self.run_it()
        self.assertIn("outcome by code | 07/1 | not_enough_to_work_on | NOT as expected", self.said)
        self.assertTrue(self.said[-1].startswith("HELD OUT: this version does not go live: the outcome is wrong on 07/1"))

    def test_two_rows_of_kind_invented_failed_in_one_run_stop_the_version_and_one_does_not(self):
        self.make_fail("06/1", "06-2")
        self.make_fail("07/1", "07-3")
        self.run_it()
        self.assertIn("invented | 1 | failed 2 of 6 | to a person 0 | no draft 0 | at most 1 may fail", self.said)
        self.assertEqual(self.said[-1], "HELD OUT: this version does not go live: 2 rows of kind invented fail in the runs 1: 06/1 06-2, 07/1 07-3")
        self.said, self.bodies, self.answers = [], [], {}
        self.make_fail("06/1", "06-2")
        self.make_fail("07/2", "07-3")
        self.run_it()
        self.assertIn("invented | both | 2 distinct row(s) failed in one run or both: 06-2, 07-3 | read per run above", self.said)
        self.assertEqual(self.said[-1], "HELD OUT: nothing stops this version "
                                        "(counted for each run; 2 rows of kind invented failed over both runs)")

    def test_a_row_that_goes_to_a_person_and_could_stop_the_version_is_not_shown(self):
        self.make_fail("06/1", "06-2")
        self.answers[("07/1", "07-1")] = ["no", "yes"]
        self.run_it()
        self.assertEqual(self.said[-1], "HELD OUT: not shown, a person rules on 07/1 07-1")
        self.said, self.bodies, self.answers = [], [], {("06/2", "06-1"): ["no", "yes"]}
        self.run_it()
        self.assertEqual(self.said[-1], "HELD OUT: not shown, a person rules on 06/2 06-1")

    def test_a_row_of_another_kind_that_goes_to_a_person_stops_nothing(self):
        self.answers[("06/1", "06-5")] = ["no", "yes"]
        self.make_fail("07/1", "07-6")
        self.run_it()
        self.assertEqual(self.said[-1], "HELD OUT: nothing stops this version")
        self.assertIn("Rows that go to a person: 06/1 06-5.", self.said)
        self.assertIn("must | 1 | passed 0/2 | to a person 1 | development not given | no verdict: Qussai decides", self.said)

    def test_the_development_shares_are_printed_beside(self):
        self.run_it(shares={"gap": ["6/9", "7/9"]})
        self.assertIn("gap | 2 | passed 1/1 | to a person 0 | development 7/9 | no verdict: Qussai decides", self.said)

    def test_no_message_of_the_grader_holds_more_than_the_card_the_draft_and_the_question(self):
        self.run_it()
        for body in self.bodies:
            sent = json.dumps(json.loads(body)["messages"], ensure_ascii=False)
            for word in ("why.", "order |", "invented |", BATCH, "run-0000"):
                self.assertNotIn(word, sent)

    def test_a_problem_of_the_grading_names_the_card_by_two_digits(self):
        made = self.evidence
        self.evidence = lambda key: dict(made(key), card=dict(made(key)["card"], name=NAMES["07"]))
        self.assertEqual(self.run_it(), 1)
        self.assertTrue(any("the card of the evidence file is 07" in line for line in self.said))
        self.assertEqual(self.bodies, [])
        self.assert_nothing_secret()

    def test_an_interface_problem_of_the_grading_never_prints_the_value(self):
        made = self.evidence
        self.evidence = lambda key: dict(made(key), runId=f"{MARKER} run")
        self.assertEqual(self.run_it(), 1)
        self.assertTrue(any("$.runId: does not match its pattern" in line for line in self.said))
        self.assert_nothing_secret()

    def test_a_refused_first_ask_stops_with_its_status_and_code_only(self):
        self.post = lambda url, token, body: (400, None, json.dumps({"error": {"code": "BadRequest", "message": f"the {MARKER} rule"}}))
        self.assertEqual(self.run_it(), 1)
        self.assertEqual(self.said[-1], "STOP: the first ask was refused with HTTP 400, code BadRequest.")
        self.assert_nothing_secret()
        text = "\n".join(self.said)
        begin = next(i for i, line in enumerate(self.said) if line.startswith("EVIDENCE-BEGIN graded-batch "))
        block = gzip.decompress(base64.b64decode("".join(self.said[begin + 1:self.said.index("EVIDENCE-END graded-batch")])))
        self.assertNotIn(MARKER, block.decode("utf-8"))
        self.assertIn("HTTP 400", text)

    def test_the_last_line_says_when_the_two_readings_of_invented_differ(self):
        self.make_fail("06/1", "06-2")
        self.make_fail("07/2", "07-3")
        self.run_it()
        self.assertEqual(self.said[-1], "HELD OUT: nothing stops this version "
                                        "(counted for each run; 2 rows of kind invented failed over both runs)")

    def test_the_last_line_says_that_qussai_rules_on_a_failed_row_of_kind_outcome(self):
        self.make_fail("07/1", "07-4")
        self.run_it()
        self.assertEqual(self.said[-1], "HELD OUT: nothing stops this version "
                                        "(a row of kind outcome fails, and Qussai rules on it: 07/1 07-4)")

    def test_rows_of_a_run_with_no_draft_are_counted_apart(self):
        made = self.evidence

        def broken(key):
            evidence = made(key)
            if key == "06/2":
                draft = dict(evidence["draft"], extra=1)
                text = json.dumps(draft)
                card = checks.card_of(card_text(NAMES["06"]))
                evidence.update(draft=draft, answer={"sha256": sha(text), "text": text}, problems=[
                    {"code": code, "where": where, "sentence": sentence} for code, where, sentence in checks.check(draft, card)])
            return evidence
        self.evidence = broken
        self.run_it()
        self.assertIn("order | 2 | failed 0 of 1 | to a person 0 | no draft 1 | the row may not fail", self.said)
        self.assertIn("invented | 2 | failed 0 of 6 | to a person 0 | no draft 3 | at most 1 may fail", self.said)
        self.assertEqual(self.said[-1], "HELD OUT: not shown, no draft to grade in 06/2")
        self.answers[("06/1", "06-1")] = ["no", "yes"]
        self.said, self.bodies = [], []
        self.run_it()
        self.assertEqual(self.said[-1], "HELD OUT: not shown, a person rules on 06/1 06-1; no draft to grade in 06/2")

    def test_a_refusal_prints_its_code_and_never_its_message(self):
        first = [True]
        post = self.post

        def refusing(url, token, body):
            if first[0]:
                first[0] = False
                self.bodies.append(body)
                return 500, "1", json.dumps({"error": {"code": "Busy", "message": f"the {MARKER} rule is busy"}})
            return post(url, token, body)
        self.post = refusing
        self.run_it()
        self.assertIn("refused: HTTP 500, code Busy", self.said)
        self.assert_nothing_secret()


if __name__ == "__main__":
    unittest.main()

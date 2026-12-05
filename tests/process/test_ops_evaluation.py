"""The ops workflow's evaluation script: the request file, the batch, the wait, the grade and
the agreement between runs. A fake stands in for the two doors of the Intake and for the hub."""
import base64
import gzip
import hashlib
import json
import shutil
import sys
import tempfile
import unittest
from pathlib import Path
from unittest import mock

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "ops"))

import run_evaluation  # noqa: E402


MADE = []


def new_folder():
    """A folder of its own for a test, taken away again when the tests of this file have run."""
    MADE.append(tempfile.mkdtemp())
    return MADE[-1]


def tearDownModule():
    """A run of the suite leaves nothing behind. Until 15 November 2026 each run left a folder
    for every test that asked for one."""
    while MADE:
        shutil.rmtree(MADE.pop(), ignore_errors=True)

ASK_KEY = "not-a-real-ask-key-0000"
READ_KEY = "not-a-real-read-key-1111"
SCREENER = json.loads((ROOT / "register" / "card-eligibility-screener.json").read_text(encoding="utf-8"))["title"]

REQUEST = {
    "promptVersion": "assessment-v4",
    "snapshotId": "snap-dfeb22fd3bcf34d3",
    "runs": 2,
    "cards": [{"workItemId": 5, "expected": "card-eligibility-screener"}],
    "reason": "a test",
}


def finding(requirement, result="met", confidence="high"):
    return {"requirementId": requirement, "instrument": "AI Strategy", "result": result, "confidence": confidence,
            "evidence": "", "explanation": ""}


def evidence(run_id, findings, title=SCREENER):
    return {"runId": run_id, "workItemId": 5, "revision": 19, "promptVersion": "assessment-v4",
            "snapshotId": "snap-dfeb22fd3bcf34d3", "registration": {"title": title, "frameworks": "AI Strategy"},
            "findings": findings, "requirements": [], "usage": {"calls": len(findings), "inputTokens": 10, "outputTokens": 5}}


ASKED = object()  # for Doors: the record names the judge the request for the run named


class Doors:
    """Stands in for the Intake and the hub. Each run walks: not there (404), Drafting, then its
    end state. The findings of a run come from `findings_for(label)`."""

    def __init__(self, findings_for=None, end_state="Evaluated", stopped=None, ask_status=202, never_ends=False,
                 title=SCREENER, evidence_status=200, reasoning=None, files_read=None, judge_on_record=ASKED, model=None):
        # The judge the record of a run names: the one the request for the run named (ASKED),
        # or what a test says instead. And the deployment an evidence file names, when a test says one.
        self.judge_on_record, self.model, self.judges = judge_on_record, model, {}
        self.reasoning = reasoning
        # The files the evidence file says the judge was given: a list, or a function of the label.
        self.files_read = files_read
        self.findings_for = findings_for or (lambda label: [finding("a/1/v1"), finding("a/2/v1")])
        self.end_state, self.stopped, self.ask_status = end_state, stopped, ask_status
        self.never_ends, self.title, self.evidence_status = never_ends, title, evidence_status
        self.asked, self.reads, self.keys_seen, self.calls = [], {}, set(), []
        self.labels = {}

    def __call__(self, method, url, key, body=None, timeout=60):
        self.calls.append((method, url, key))
        self.keys_seen.add((method, url.split("?")[0].rsplit("/api/", 1)[1].split("/")[0], key))
        if method == "POST":
            self.asked.append(body)
            if self.ask_status != 202:
                return self.ask_status, "snapshotId must be a published snapshot id"
            run_id = "run-" + hashlib.sha256(body["label"].encode()).hexdigest()[:16]
            self.labels[run_id] = body["label"]
            self.judges[run_id] = body.get("judge")
            return 202, json.dumps({"runId": run_id})

        run_id = url.split("?")[0].rsplit("/", 1)[1]
        label = self.labels.get(run_id)
        if label is None:
            return 404, "No run"
        if url.endswith("?evidence=true"):
            if self.evidence_status != 200:
                return self.evidence_status, "gone"
            document = evidence(run_id, self.findings_for(label), self.title(label) if callable(self.title) else self.title)
            if self.reasoning is not None:
                document["usage"]["reasoningTokens"] = self.reasoning
            if self.files_read is not None:
                document["filesRead"] = self.files_read(label) if callable(self.files_read) else self.files_read
            if self.model is not None:
                document["model"] = self.model(label) if callable(self.model) else self.model
            return 200, json.dumps(document)

        seen = self.reads.get(run_id, 0)
        self.reads[run_id] = seen + 1
        if seen == 0:
            return 404, "No run"
        # The record names a judge only when the run was asked of one, as the hub writes it.
        judge = self.judges.get(run_id) if self.judge_on_record is ASKED else self.judge_on_record
        named = {} if judge is None else {"judge": judge}
        if seen == 1 or self.never_ends:
            return 200, json.dumps({"id": run_id, "state": "Drafting", "findings": [finding("a/1/v1")],
                                    "evaluation": {"label": label, "stopped": None, **named}})
        # The end state and the reason are the same for every run, or a function of the label.
        state = self.end_state(label) if callable(self.end_state) else self.end_state
        stopped = self.stopped(label) if callable(self.stopped) else self.stopped
        return 200, json.dumps({"id": run_id, "state": state, "findings": [] if state == "Failed" else self.findings_for(label),
                                "evaluation": {"label": label, "stopped": stopped, **named}})


class Clock:
    """Time that moves only when the script sleeps."""

    def __init__(self):
        self.now = 0.0

    def __call__(self):
        return self.now

    def sleep(self, seconds):
        self.now += seconds


def clause_numbers(passed=True):
    """What the grader by clause gives back for one run, as these tests need it."""
    return {"passed": passed, "approved": False, "graded": 5, "exact": 4, "accepted": 1 if passed else 0,
            "wrong": 0 if passed else 1, "wrongHigh": 0, "hidden": 0, "missing": 0, "extra": 0,
            "scopeRows": 3, "scopeRight": 3, "leftOut": 0, "withoutNeed": 0, "openJudged": 0,
            "byConfidence": {"high": (2, 2), "medium": (2, 2), "low": (1, 1) if passed else (0, 1)}}


def go(request=None, doors=None, grade=True, environment=None, by_clause=True):
    request = run_evaluation.load_request(write(request or REQUEST))
    doors = doors or Doors()
    said, clock = [], Clock()
    with mock.patch.object(run_evaluation.grade_assessment, "grade", return_value=grade) as graded, \
            mock.patch.object(run_evaluation.grade_by_clause, "grade", return_value=clause_numbers(by_clause)):
        code = run_evaluation.run(
            request, "host.invalid", ASK_KEY, READ_KEY, call=doors, say=said.append, sleep=clock.sleep, clock=clock,
            environment=environment if environment is not None else {"GITHUB_RUN_ID": "777", "GITHUB_RUN_ATTEMPT": "2"})
    return code, "\n".join(said), doors, graded


def small_root(clauses, instrument=True):
    """A repository with one register entry and its ground truth: by instrument, by clause, or both."""
    root = Path(new_folder())
    (root / "prompts").mkdir()
    (root / "prompts" / "assessment-v4.md").write_text("a prompt", encoding="utf-8")
    (root / "register" / "expected").mkdir(parents=True)
    (root / "register" / "tea-brewer.json").write_text(json.dumps({"title": "Tamarack Tea Brewer"}), encoding="utf-8")
    if instrument:
        (root / "register" / "expected" / "tea-brewer.md").write_text(
            "| Instrument | Obligation | Expected result | Why |\n|---|---|---|---|\n| AI Strategy | Tea is brewed | Met | It says so |\n",
            encoding="utf-8")
    if clauses:
        (root / "register" / "expected" / "by-clause").mkdir()
        (root / "register" / "expected" / "by-clause" / "tea-brewer.md").write_text(
            "Status: draft\n\n## Requirements\n\n| Requirement | Clause | Expected | Also accepted | Why |\n|---|---|---|---|---|\n"
            "| `a/1` | 1 | met | | It says so. |\n| `a/2` | 2 | not met | | It says it is not. |\n", encoding="utf-8")
    return root


def go_small(clauses, request=None, instrument=True):
    """A batch on the small repository, with the graders for real."""
    root = small_root(clauses, instrument)
    content = {**REQUEST, "cards": [{"workItemId": 5, "expected": "tea-brewer"}], **(request or {})}
    request = run_evaluation.check_request(content, root)
    said, clock = [], Clock()
    # The fake hub answers a/1 met and a/2 met, both at medium confidence.
    doors = Doors(title="Tamarack Tea Brewer",
                  findings_for=lambda label: [finding("a/1/v1", "met", "medium"), finding("a/2/v1", "met", "medium")])
    code = run_evaluation.run(
        request, "host.invalid", ASK_KEY, READ_KEY, call=doors, say=said.append,
        sleep=clock.sleep, clock=clock, environment={"GITHUB_RUN_ID": "777", "GITHUB_RUN_ATTEMPT": "2"}, root=root)
    return code, "\n".join(said)


def write(content):
    folder = new_folder()
    path = Path(folder) / "evaluation.json"
    path.write_text(json.dumps(content), encoding="utf-8")
    return str(path)


class RequestFile(unittest.TestCase):
    def refused(self, **change):
        content = {**REQUEST, **change}
        with self.assertRaises(SystemExit) as stop:
            run_evaluation.load_request(write(content))
        return str(stop.exception)

    def test_a_good_request_loads_with_its_defaults(self):
        request = run_evaluation.load_request(write(REQUEST))
        self.assertEqual("assessment-v4", request["promptVersion"])
        self.assertEqual(2, request["runs"])
        self.assertFalse(request["mustPass"])
        self.assertFalse(request["evidenceInLog"])
        self.assertEqual(90, request["timeoutMinutes"])

    def test_a_prompt_version_with_no_file_in_the_repository_is_refused(self):
        self.assertIn("prompts/assessment-v404.md", self.refused(promptVersion="assessment-v404"))

    def test_a_prompt_version_that_is_a_path_is_refused(self):
        self.assertIn("promptVersion", self.refused(promptVersion="../register/README"))

    def test_a_snapshot_id_of_the_wrong_shape_is_refused(self):
        self.assertIn("snapshotId", self.refused(snapshotId="latest"))

    def test_the_number_of_runs_is_bounded(self):
        self.assertIn("runs", self.refused(runs=0))
        self.assertIn("runs", self.refused(runs=run_evaluation.MAX_RUNS + 1))
        self.assertIn("runs", self.refused(runs=True))

    def test_a_request_without_cards_is_refused(self):
        self.assertIn("cards", self.refused(cards=[]))

    def test_a_card_listed_twice_is_refused(self):
        twice = [{"workItemId": 5, "expected": "card-eligibility-screener"}] * 2
        self.assertIn("listed twice", self.refused(cards=twice))

    def test_a_card_without_ground_truth_in_the_repository_is_refused(self):
        self.assertIn("register/expected/tea-brewer.md",
                      self.refused(cards=[{"workItemId": 9, "expected": "tea-brewer"}]))

    def test_a_request_without_a_reason_is_refused(self):
        self.assertIn("reason", self.refused(reason="  "))

    def test_a_flag_that_is_not_true_or_false_is_refused(self):
        self.assertIn("mustPass", self.refused(mustPass="yes"))

    def test_the_request_in_the_repository_is_valid(self):
        requests = run_evaluation.load_requests(str(ROOT / "ops" / "evaluation.json"))
        self.assertTrue(requests)
        self.assertTrue(all(request["cards"] for request in requests))


class SeveralBatches(unittest.TestCase):
    FILE = {
        "reason": "two prompts side by side",
        "batches": [
            {**{k: v for k, v in REQUEST.items() if k != "reason"}, "runs": 1},
            {**{k: v for k, v in REQUEST.items() if k != "reason"}, "promptVersion": "assessment-v6", "runs": 1},
        ],
    }

    def test_a_file_may_ask_for_several_batches_with_one_reason(self):
        requests = run_evaluation.load_requests(write(self.FILE))
        self.assertEqual(["assessment-v4", "assessment-v6"], [request["promptVersion"] for request in requests])

    def test_a_file_with_one_batch_loads_as_before(self):
        self.assertEqual(1, len(run_evaluation.load_requests(write(REQUEST))))

    def test_several_batches_need_the_reason_of_the_file(self):
        with self.assertRaises(SystemExit) as stop:
            run_evaluation.load_requests(write({**self.FILE, "reason": ""}))
        self.assertIn("reason", str(stop.exception))

    def test_a_wrong_batch_is_named_by_its_number(self):
        wrong = {**self.FILE, "batches": [self.FILE["batches"][0], {**self.FILE["batches"][1], "snapshotId": "latest"}]}
        with self.assertRaises(SystemExit) as stop:
            run_evaluation.load_requests(write(wrong))
        self.assertIn("batch 2: ", str(stop.exception))
        self.assertIn("snapshotId", str(stop.exception))

    def test_the_number_of_batches_is_bounded(self):
        many = {**self.FILE, "batches": [self.FILE["batches"][0]] * (run_evaluation.MAX_BATCHES + 1)}
        with self.assertRaises(SystemExit):
            run_evaluation.load_requests(write(many))

    def run_all(self, doors):
        said, clock = [], Clock()
        with mock.patch.object(run_evaluation.grade_assessment, "grade", return_value=True):
            code = run_evaluation.run_all(
                run_evaluation.load_requests(write(self.FILE)), "host.invalid", ASK_KEY, READ_KEY, say=said.append,
                call=doors, sleep=clock.sleep, clock=clock, environment={"GITHUB_RUN_ID": "777", "GITHUB_RUN_ATTEMPT": "1"})
        return code, "\n".join(said)

    def test_each_batch_has_its_own_labels_so_none_is_a_replay_of_another(self):
        doors = Doors()
        code, said = self.run_all(doors)
        self.assertEqual(0, code)
        self.assertEqual(["ops-777.1-1/5/1", "ops-777.1-2/5/1"], [body["label"] for body in doors.asked])
        self.assertEqual(["assessment-v4", "assessment-v6"], [body["promptVersion"] for body in doors.asked])
        self.assertIn("ALL BATCHES: batch 1 ok, batch 2 ok", said)

    def test_a_batch_that_stops_does_not_stop_the_ones_after_it_and_the_job_is_red(self):
        class FirstFails(Doors):
            def __call__(self, method, url, key, body=None, timeout=60):
                self.end_state = "Failed" if any("-1/" in label for label in [self.labels.get(url.split("?")[0].rsplit("/", 1)[1], "")]) else "Evaluated"
                return super().__call__(method, url, key, body, timeout)

        doors = FirstFails(stopped="no published requirements exist")
        code, said = self.run_all(doors)
        self.assertEqual(1, code)
        self.assertEqual(2, len(doors.asked))
        self.assertIn("ALL BATCHES: batch 1 STOP, batch 2 ok", said)


def read_with(said):
    """What an ask printed for the read that follows it."""
    lines = [text for text in said.splitlines() if text.startswith("READ-WITH ")]
    return [json.loads(text[len("READ-WITH "):]) for text in lines]


def run_id_of(label):
    return "run-" + hashlib.sha256(label.encode()).hexdigest()[:16]


class AskThenRead(unittest.TestCase):
    """A batch may be asked for in one run of the workflow and read in a later one, so that no
    runner waits while the hub works."""

    def ask_then_read(self, doors=None, asked=None, ended=True, read=None):
        """An ask, then a read on the same doors with what the ask printed (or with `asked`)."""
        doors = doors or Doors()
        _, said, _, _ = go({**REQUEST, "phase": "ask"}, doors)
        held = read_with(said)[0]
        if ended:
            for run_id in held["runs"].values():
                doors.reads[run_id] = 2  # the hub has had its time: the next read finds the run ended
        before = len(doors.asked)
        doors.keys_seen.clear()
        code, said, _, graded = go({**REQUEST, "phase": "read", "asked": asked or held, **(read or {})}, doors,
                                   environment={"GITHUB_RUN_ID": "999", "GITHUB_RUN_ATTEMPT": "1"})
        return code, said, doors, graded, before

    def test_an_ask_asks_for_every_run_and_waits_for_none(self):
        code, said, doors, graded = go({**REQUEST, "phase": "ask"})
        self.assertEqual(0, code)
        self.assertEqual(2, len(doors.asked))
        self.assertEqual({}, doors.reads)
        self.assertEqual({("POST", "evaluations", ASK_KEY)}, doors.keys_seen)
        graded.assert_not_called()
        self.assertNotIn("SUMMARY", said)
        self.assertTrue(said.splitlines()[-1].startswith("done: 2 run(s) asked for. Nothing was waited for."))

    def test_an_ask_prints_what_the_read_needs_in_one_line(self):
        _, said, _, _ = go({**REQUEST, "phase": "ask"})
        self.assertEqual(
            [{"batch": "ops-777.2", "runs": {"5/1": run_id_of("ops-777.2/5/1"), "5/2": run_id_of("ops-777.2/5/2")}}],
            read_with(said))

    def test_an_ask_the_door_refuses_is_red_and_prints_nothing_to_read_with(self):
        code, said, _, _ = go({**REQUEST, "phase": "ask"}, Doors(ask_status=400))
        self.assertEqual(1, code)
        self.assertEqual([], read_with(said))

    def test_a_read_asks_for_nothing_and_grades_what_was_asked_before(self):
        code, said, doors, graded, before = self.ask_then_read()
        self.assertEqual(0, code)
        self.assertEqual(before, len(doors.asked))
        self.assertEqual({("GET", "runs", READ_KEY)}, doors.keys_seen)
        self.assertEqual(2, graded.call_count)
        self.assertIn("batch ops-777.2 | prompt assessment-v4 | snapshot snap-dfeb22fd3bcf34d3", said)
        self.assertIn(f"card 5 run 1 | {run_id_of('ops-777.2/5/1')} | Evaluated", said)
        self.assertIn("card 5 runs 1 and 2 agree on the result for 2 of 2 requirements (100.0%)", said)
        self.assertIn("done: every run ended as Evaluated", said)
        self.assertNotIn("ops-999", said)

    def test_a_read_says_first_that_it_reads_what_was_asked_before(self):
        _, said, _, _, _ = self.ask_then_read()
        self.assertEqual(
            "batch ops-777.2, asked for before and read now: prompt assessment-v4 at snapshot snap-dfeb22fd3bcf34d3, 1 card(s), 2 run(s) each",
            said.splitlines()[0])

    def test_a_read_of_a_run_that_has_not_ended_is_red_and_says_which(self):
        code, said, _, graded, _ = self.ask_then_read(Doors(never_ends=True), ended=False)
        self.assertEqual(1, code)
        self.assertIn("STOP: the time was up before every run ended: ops-777.2/5/1 is Drafting, ops-777.2/5/2 is Drafting", said)
        graded.assert_not_called()

    def test_a_read_waits_two_minutes_unless_the_request_says_more(self):
        asked = {"batch": "ops-777.2", "runs": {"5/1": run_id_of("a"), "5/2": run_id_of("b")}}
        self.assertEqual(2, run_evaluation.load_request(write({**REQUEST, "phase": "read", "asked": asked}))["timeoutMinutes"])
        self.assertEqual(15, run_evaluation.load_request(write({**REQUEST, "phase": "read", "asked": asked, "timeoutMinutes": 15}))["timeoutMinutes"])
        self.assertEqual(90, run_evaluation.load_request(write({**REQUEST, "phase": "ask"}))["timeoutMinutes"])
        # A look every 30 seconds for two minutes is five looks at each run, and for four minutes nine.
        doors = Doors(never_ends=True)
        self.ask_then_read(doors, ended=False)
        self.assertEqual({5}, set(doors.reads.values()))
        doors = Doors(never_ends=True)
        self.ask_then_read(doors, ended=False, read={"timeoutMinutes": 4})
        self.assertEqual({9}, set(doors.reads.values()))

    def test_a_run_that_is_not_there_is_red(self):
        asked = {"batch": "ops-777.2", "runs": {"5/1": "run-0000000000000000", "5/2": run_id_of("ops-777.2/5/2")}}
        code, said, _, _, _ = self.ask_then_read(asked=asked)
        self.assertEqual(1, code)
        self.assertIn("STOP: the time was up before every run ended: ops-777.2/5/1 is not started", said)

    def test_a_run_that_was_asked_for_as_something_else_is_not_graded(self):
        asked = {"batch": "ops-777.2", "runs": {"5/1": run_id_of("ops-777.2/5/2"), "5/2": run_id_of("ops-777.2/5/1")}}
        code, said, _, graded, _ = self.ask_then_read(asked=asked)
        self.assertEqual(1, code)
        graded.assert_not_called()
        self.assertIn(
            f"STOP: ops-777.2/5/1: the record {run_id_of('ops-777.2/5/2')} was asked for as ops-777.2/5/2. "
            "It is not this run of the batch, and it was not graded", said)

    def test_a_run_made_on_another_prompt_or_snapshot_than_the_read_says_is_not_graded(self):
        for change, words in (({"promptVersion": "assessment-v6"}, "assessment-v4 at snap-dfeb22fd3bcf34d3"),
                              ({"snapshotId": "snap-0000000000000000"}, "assessment-v4 at snap-dfeb22fd3bcf34d3")):
            code, said, _, graded, _ = self.ask_then_read(read=change)
            self.assertEqual(1, code, change)
            graded.assert_not_called()
            self.assertIn(f"was made on {words}, and the request says", said)
            self.assertIn("It was not graded", said)

    def refused(self, **change):
        with self.assertRaises(SystemExit) as stop:
            run_evaluation.load_request(write({**REQUEST, **change}))
        return str(stop.exception)

    def test_a_phase_is_ask_or_read(self):
        for phase in ("wait", "whole", "", None, 1, True):
            self.assertIn("\"phase\" must be \"ask\" or \"read\"", self.refused(phase=phase), phase)
        self.assertEqual("whole", run_evaluation.load_request(write(REQUEST))["phase"])
        self.assertIsNone(run_evaluation.load_request(write(REQUEST))["asked"])
        self.assertEqual("ask", run_evaluation.load_request(write({**REQUEST, "phase": "ask"}))["phase"])

    def test_a_read_names_one_run_for_each_card_and_number_of_the_batch(self):
        one, two = run_id_of("a"), run_id_of("b")
        good = {"batch": "ops-777.2", "runs": {"5/1": one, "5/2": two}}
        self.assertEqual(good, run_evaluation.load_request(write({**REQUEST, "phase": "read", "asked": good}))["asked"])
        for asked, words in (
                (None, "a read names what was asked"), ("ops-777.2", "a read names what was asked"),
                ({"batch": "ops-777.2"}, "a read names what was asked"),
                ({**good, "more": 1}, "a read names what was asked"),
                ({**good, "batch": "777"}, "the name of the batch"), ({**good, "batch": "ops-777.2/5"}, "the name of the batch"),
                ({**good, "runs": [one, two]}, "one run for each card and number"),
                ({**good, "runs": {"5/1": one}}, "one run for each card and number of the batch. Missing: 5/2"),
                ({**good, "runs": {"5/1": one, "5/2": two, "5/3": run_id_of("c")}}, "Not of the batch: 5/3"),
                ({**good, "runs": {"5/1": one, "6/2": two}}, "Missing: 5/2. Not of the batch: 6/2"),
                ({**good, "runs": {"5/1": one, "5/2": "run-xyz"}}, "5/2 is not the id of a run"),
                ({**good, "runs": {"5/1": one, "5/2": 7}}, "5/2 is not the id of a run"),
                ({**good, "runs": {"5/1": one, "5/2": one}}, "names one run twice")):
            self.assertIn(words, self.refused(phase="read", asked=asked), asked)
        for name in ("ops-777.2", "ops-43036528656.1-2", "local-20261111T230000Z", "local-20261111T230000Z-3"):
            run_evaluation.load_request(write({**REQUEST, "phase": "read", "asked": {**good, "batch": name}}))

    def test_what_was_asked_is_named_for_a_read_only(self):
        asked = {"batch": "ops-777.2", "runs": {"5/1": run_id_of("a"), "5/2": run_id_of("b")}}
        self.assertIn("\"asked\" is for a read", self.refused(asked=asked))
        self.assertIn("\"asked\" is for a read", self.refused(phase="ask", asked=asked))

    def test_several_batches_have_one_phase_and_each_names_what_was_asked_for_it(self):
        batch = {k: v for k, v in REQUEST.items() if k != "reason"}
        file = {"reason": "two batches", "phase": "ask", "batches": [batch, batch]}
        doors, said, clock = Doors(), [], Clock()
        code = run_evaluation.run_all(
            run_evaluation.load_requests(write(file)), "host.invalid", ASK_KEY, READ_KEY, say=said.append,
            call=doors, sleep=clock.sleep, clock=clock, environment={"GITHUB_RUN_ID": "777", "GITHUB_RUN_ATTEMPT": "1"})
        self.assertEqual(0, code)
        asked = read_with("\n".join(said))
        self.assertEqual(["ops-777.1-1", "ops-777.1-2"], [one["batch"] for one in asked])
        self.assertEqual({}, doors.reads)
        for run_id in doors.labels:
            doors.reads[run_id] = 2
        read = {"reason": "the read", "phase": "read", "batches": [{**batch, "asked": asked[0]}, {**batch, "asked": asked[1]}]}
        said = []
        with mock.patch.object(run_evaluation.grade_assessment, "grade", return_value=True), \
                mock.patch.object(run_evaluation.grade_by_clause, "grade", return_value=clause_numbers()):
            code = run_evaluation.run_all(
                run_evaluation.load_requests(write(read)), "host.invalid", ASK_KEY, READ_KEY, say=said.append,
                call=doors, sleep=clock.sleep, clock=clock, environment={"GITHUB_RUN_ID": "999", "GITHUB_RUN_ATTEMPT": "1"})
        self.assertEqual(0, code)
        self.assertEqual(4, len(doors.asked))
        self.assertIn("batch ops-777.1-2 | prompt assessment-v4 | snapshot snap-dfeb22fd3bcf34d3", said)
        self.assertIn("ALL BATCHES: batch 1 ok, batch 2 ok", said)

    def test_the_phase_is_said_once_for_a_file_of_several_batches(self):
        batch = {k: v for k, v in REQUEST.items() if k != "reason"}
        for name, value in (("phase", "ask"), ("measuresOfGatehouse", True)):
            with self.assertRaises(SystemExit) as stop:
                run_evaluation.load_requests(write({"reason": "x", "batches": [batch, {**batch, name: value}]}))
            self.assertIn(f"batch 2: \"{name}\" is said once, for the file", str(stop.exception))


def numbers(graded=50, wrong=5, left_out=0, approved=False):
    """What the grader by clause gives back for one run, with the numbers a test names."""
    held = clause_numbers(wrong == 0)
    held.update(graded=graded, wrong=wrong, exact=graded - wrong, accepted=0, leftOut=left_out, approved=approved)
    return held


def go_all(content, grades, doors=None, folder=None, today="2026-11-12", environment=None):
    """Every batch of a file, with the grader by clause answering `grades`, one for each run."""
    requests = run_evaluation.load_requests(write(content))
    said, clock = [], Clock()
    with mock.patch.object(run_evaluation.grade_assessment, "grade", return_value=True), \
            mock.patch.object(run_evaluation.grade_by_clause, "grade", side_effect=list(grades)):
        code = run_evaluation.run_all(
            requests, "host.invalid", ASK_KEY, READ_KEY, say=said.append, call=doors or Doors(), sleep=clock.sleep, clock=clock,
            environment=environment or {"GITHUB_RUN_ID": "777", "GITHUB_RUN_ATTEMPT": "1"}, out_folder=folder, today=lambda: today)
    return code, said


def measures_file(said):
    """The results file a batch printed, or None."""
    if "MEASURES-FILE-BEGIN gatehouse.measures.json" not in said:
        return None
    start = said.index("MEASURES-FILE-BEGIN gatehouse.measures.json")
    return json.loads("\n".join(said[start + 1:said.index("MEASURES-FILE-END")]))


class MeasuresOfGatehouse(unittest.TestCase):
    """A batch that measures Gatehouse as it is writes the results file of its own card
    (docs/evidence-and-measures-design.md, 4.8). A person attaches it to the card."""

    ONE = {**REQUEST, "measuresOfGatehouse": True}
    BATCH = {k: v for k, v in REQUEST.items() if k != "reason"}
    TWO = {"reason": "two batches of the same thing", "measuresOfGatehouse": True, "batches": [BATCH, BATCH]}

    def test_one_batch_gives_the_share_of_wrong_findings_and_the_runs_that_left_an_instrument_out(self):
        code, said = go_all(self.ONE, [numbers(50, 5), numbers(50, 6, left_out=1)])
        self.assertEqual(0, code)
        self.assertEqual({
            "measuredOn": "2026-11-12",
            "producedBy": "Evaluation batch ops-777.1 of the pipeline: assessment-v4 at snap-dfeb22fd3bcf34d3, 2 run(s) graded by clause against draft answers",
            "results": [
                {"measure": "gatehouse-wrong-findings", "value": 11.0, "sample": 100},
                {"measure": "gatehouse-instruments-left-out", "value": 1, "sample": 2},
            ]}, measures_file(said))

    def test_a_run_that_left_out_three_instruments_is_one_run(self):
        _, said = go_all(self.ONE, [numbers(left_out=3), numbers()])
        self.assertEqual({"measure": "gatehouse-instruments-left-out", "value": 1, "sample": 2}, measures_file(said)["results"][1])
        _, said = go_all(self.TWO, [numbers(left_out=3), numbers(left_out=1), numbers(), numbers(left_out=2)])
        self.assertEqual({"measure": "gatehouse-instruments-left-out", "value": 3, "sample": 4}, measures_file(said)["results"][1])

    def test_two_batches_of_the_same_thing_also_give_how_far_they_differ(self):
        code, said = go_all(self.TWO, [numbers(50, 5), numbers(50, 5), numbers(40, 6), numbers(60, 7)])
        self.assertEqual(0, code)
        held = measures_file(said)
        self.assertEqual([
            {"measure": "gatehouse-wrong-findings", "value": 11.5, "sample": 200},
            {"measure": "gatehouse-instruments-left-out", "value": 0, "sample": 4},
            {"measure": "gatehouse-difference-between-two-batches", "value": 3.0, "sample": 2},
        ], held["results"])
        self.assertEqual(
            "Evaluation batch ops-777.1-1 and 1 more of the pipeline: assessment-v4 at snap-dfeb22fd3bcf34d3, 4 run(s) graded by clause against draft answers",
            held["producedBy"])

    def test_the_numbers_are_rounded_to_one_decimal_as_the_log_says_them(self):
        _, said = go_all(self.ONE, [numbers(300, 30), numbers(225, 23)])
        self.assertEqual({"measure": "gatehouse-wrong-findings", "value": 10.1, "sample": 525}, measures_file(said)["results"][0])
        # 54 of 525 is 10.2857 percent, and 7 of 60 against 5 of 60 is 3.3333 points.
        _, said = go_all(self.ONE, [numbers(300, 31), numbers(225, 23)])
        self.assertEqual(10.3, measures_file(said)["results"][0]["value"])
        _, said = go_all(self.TWO, [numbers(30, 3), numbers(30, 2), numbers(30, 4), numbers(30, 3)])
        self.assertEqual(3.3, measures_file(said)["results"][2]["value"])

    def test_answers_a_person_approved_are_said_as_approved(self):
        _, said = go_all(self.ONE, [numbers(approved=True), numbers(approved=True)])
        self.assertTrue(measures_file(said)["producedBy"].endswith("graded by clause against approved answers"))
        _, said = go_all(self.ONE, [numbers(approved=True), numbers(approved=False)])
        self.assertTrue(measures_file(said)["producedBy"].endswith("graded by clause against draft answers"))
        # One batch on approved answers and one on a draft is a draft.
        _, said = go_all(self.TWO, [numbers(approved=True), numbers(approved=True), numbers(), numbers()])
        self.assertTrue(measures_file(said)["producedBy"].endswith("graded by clause against draft answers"))
        _, said = go_all(self.TWO, [numbers(approved=True)] * 4)
        self.assertTrue(measures_file(said)["producedBy"].endswith("graded by clause against approved answers"))

    def test_the_file_is_also_kept_with_the_evidence_of_the_batch(self):
        folder = new_folder()
        _, said = go_all(self.ONE, [numbers(), numbers()], folder=folder)
        kept = json.loads((Path(folder) / "gatehouse.measures.json").read_text(encoding="utf-8"))
        self.assertEqual(measures_file(said), kept)

    def test_a_batch_that_does_not_ask_for_it_writes_no_file(self):
        folder = new_folder()
        code, said = go_all(REQUEST, [numbers(), numbers()], folder=folder)
        self.assertEqual(0, code)
        self.assertIsNone(measures_file(said))
        self.assertFalse((Path(folder) / "gatehouse.measures.json").exists())

    def test_a_batch_that_stopped_writes_no_file_and_says_why(self):
        code, said = go_all(self.ONE, [numbers(), numbers()], doors=Doors(end_state="Failed", stopped="no"))
        self.assertEqual(1, code)
        self.assertIsNone(measures_file(said))
        self.assertIn("MEASURES-FILE: not written, because a batch stopped. The numbers of a batch that stopped are not the numbers of Gatehouse.", said)

    def test_an_ask_writes_no_file_and_the_read_after_it_does(self):
        doors = Doors()
        code, said = go_all({**self.ONE, "phase": "ask"}, [], doors=doors)
        self.assertEqual(0, code)
        self.assertIsNone(measures_file(said))
        asked = read_with("\n".join(said))[0]
        for run_id in asked["runs"].values():
            doors.reads[run_id] = 2
        code, said = go_all({**self.ONE, "phase": "read", "asked": asked}, [numbers(50, 5), numbers(50, 6)], doors=doors,
                            environment={"GITHUB_RUN_ID": "999", "GITHUB_RUN_ATTEMPT": "1"})
        self.assertEqual(0, code)
        self.assertEqual({"measure": "gatehouse-wrong-findings", "value": 11.0, "sample": 100}, measures_file(said)["results"][0])
        self.assertIn("Evaluation batch ops-777.1 of the pipeline", measures_file(said)["producedBy"])

    def test_batches_that_ask_for_different_things_cannot_measure_gatehouse(self):
        for change in ({"promptVersion": "assessment-v6"}, {"snapshotId": "snap-0000000000000000"}, {"runs": 1},
                       {"cards": [{"workItemId": 6, "expected": "overdue-notice-assistant"}]}):
            with self.assertRaises(SystemExit) as stop:
                run_evaluation.load_requests(write({**self.TWO, "batches": [self.BATCH, {**self.BATCH, **change}]}))
            self.assertIn("A file that measures Gatehouse asks for the same thing in every batch", str(stop.exception), change)

    def test_a_batch_with_no_run_graded_by_clause_cannot_measure_gatehouse(self):
        root = small_root(clauses=False)
        request = run_evaluation.check_request(
            {**REQUEST, "cards": [{"workItemId": 5, "expected": "tea-brewer"}], "measuresOfGatehouse": True}, root)
        said, clock = [], Clock()
        code = run_evaluation.run_all(
            [request], "host.invalid", ASK_KEY, READ_KEY, say=said.append, call=Doors(title="Tamarack Tea Brewer"),
            sleep=clock.sleep, clock=clock, environment={"GITHUB_RUN_ID": "777"}, root=root, today=lambda: "2026-11-12")
        self.assertEqual(1, code)
        self.assertIsNone(measures_file(said))
        self.assertIn("STOP: the measures of Gatehouse cannot be worked out: no run of batch ops-777.1 was graded by clause.", said)

    def test_the_flag_is_true_or_false(self):
        with self.assertRaises(SystemExit) as stop:
            run_evaluation.load_request(write({**REQUEST, "measuresOfGatehouse": "yes"}))
        self.assertIn("measuresOfGatehouse", str(stop.exception))
        self.assertFalse(run_evaluation.load_request(write(REQUEST))["measuresOfGatehouse"])

    def test_the_file_is_one_the_hub_reads_and_its_measures_are_the_ones_of_the_repository(self):
        _, said = go_all(self.TWO, [numbers(50, 5), numbers(50, 5), numbers(40, 6), numbers(60, 7)])
        held = measures_file(said)
        self.assertEqual(["measuredOn", "producedBy", "results"], sorted(held))
        self.assertRegex(held["measuredOn"], r"^\d{4}-\d{2}-\d{2}$")
        self.assertLessEqual(len(held["producedBy"]), 200)
        self.assertNotIn("\n", held["producedBy"])
        units = {"gatehouse-wrong-findings": "percent", "gatehouse-instruments-left-out": "runs",
                 "gatehouse-difference-between-two-batches": "points"}
        self.assertEqual(sorted(units), sorted(result["measure"] for result in held["results"]))
        for result in held["results"]:
            self.assertEqual(["measure", "sample", "value"], sorted(result))
            self.assertEqual(round(result["value"], 6), result["value"])
            self.assertIsInstance(result["sample"], int)
            measure = json.loads((ROOT / "measures" / f"{result['measure']}.json").read_text(encoding="utf-8"))
            self.assertEqual(units[result["measure"]], measure["unit"])
            self.assertEqual([3], measure["systems"])

    def test_a_line_longer_than_the_hub_takes_is_cut(self):
        root = small_root(clauses=True)
        long_name = "assessment-" + "v" * 53
        (root / "prompts" / f"{long_name}.md").write_text("a prompt", encoding="utf-8")
        batch = {**self.BATCH, "promptVersion": long_name, "cards": [{"workItemId": 5, "expected": "tea-brewer"}]}
        requests = [run_evaluation.check_request({**batch, "reason": "x", "measuresOfGatehouse": True}, root) for _ in range(2)]
        said, clock = [], Clock()
        with mock.patch.object(run_evaluation.grade_by_clause, "grade", return_value=numbers()):
            code = run_evaluation.run_all(
                requests, "host.invalid", ASK_KEY, READ_KEY, say=said.append, call=Doors(title="Tamarack Tea Brewer"),
                sleep=clock.sleep, clock=clock, environment={"GITHUB_RUN_ID": "9" * 14, "GITHUB_RUN_ATTEMPT": "12"}, root=root,
                today=lambda: "2026-11-12")
        self.assertEqual(0, code)
        self.assertEqual(200, len(measures_file(said)["producedBy"]))

    def test_the_longest_names_still_fit_the_line_the_hub_takes(self):
        batch = {**self.BATCH, "promptVersion": "assessment-v4"}
        file = {"reason": "x", "measuresOfGatehouse": True, "batches": [batch] * run_evaluation.MAX_BATCHES}
        grades = [numbers()] * (2 * run_evaluation.MAX_BATCHES)
        _, said = go_all(file, grades, environment={"GITHUB_RUN_ID": "9" * 14, "GITHUB_RUN_ATTEMPT": "12"})
        self.assertLessEqual(len(measures_file(said)["producedBy"]), 200)
        self.assertEqual({"measure": "gatehouse-difference-between-two-batches", "value": 0.0, "sample": run_evaluation.MAX_BATCHES},
                         measures_file(said)["results"][2])


class Batch(unittest.TestCase):
    def test_a_batch_is_named_after_the_workflow_run_and_its_attempt(self):
        self.assertEqual("ops-777.2", run_evaluation.batch_name({"GITHUB_RUN_ID": "777", "GITHUB_RUN_ATTEMPT": "2"}))

    def test_a_batch_outside_a_workflow_is_named_after_the_time(self):
        self.assertTrue(run_evaluation.batch_name({}).startswith("local-"))

    def test_every_run_of_a_batch_has_its_own_label_and_they_carry_the_batch(self):
        _, _, doors, _ = go({**REQUEST, "cards": REQUEST["cards"] + [{"workItemId": 6, "expected": "overdue-notice-assistant"}]},
                            Doors(title=None))
        labels = [body["label"] for body in doors.asked]
        self.assertEqual(["ops-777.2/5/1", "ops-777.2/5/2", "ops-777.2/6/1", "ops-777.2/6/2"], labels)
        self.assertEqual({"assessment-v4"}, {body["promptVersion"] for body in doors.asked})
        self.assertEqual({"snap-dfeb22fd3bcf34d3"}, {body["snapshotId"] for body in doors.asked})
        self.assertEqual({"ops workflow, ops-777.2"}, {body["requestedBy"] for body in doors.asked})


class Run(unittest.TestCase):
    def test_a_batch_that_ends_well_is_graded_and_its_runs_are_compared(self):
        code, said, doors, graded = go()
        self.assertEqual(0, code)
        self.assertEqual(2, len(doors.asked))
        self.assertEqual(2, graded.call_count)
        self.assertIn("grade PASS", said)
        self.assertIn("card 5 runs 1 and 2 agree on the result for 2 of 2 requirements (100.0%)", said)
        self.assertIn("done: every run ended as Evaluated", said)

    def test_it_waits_through_a_run_that_is_not_there_yet_and_one_that_is_drafting(self):
        _, said, doors, _ = go()
        self.assertTrue(all(count >= 3 for count in doors.reads.values()))
        self.assertIn("not started", said)
        self.assertIn("Drafting", said)

    def test_the_script_names_itself_at_a_door_and_never_with_a_key(self):
        self.assertEqual("read workflow, run 77", run_evaluation.caller({"GITHUB_WORKFLOW": "read", "GITHUB_RUN_ID": "77"}))
        self.assertEqual("a workflow, run 77", run_evaluation.caller({"GITHUB_RUN_ID": "77"}))
        self.assertEqual("a script run by hand", run_evaluation.caller({}))
        self.assertEqual("a script run by hand", run_evaluation.caller({"GITHUB_WORKFLOW": "read"}))
        # Only plain signs go into a header, and no more than the door keeps.
        self.assertEqual("lecture workflow, run 7", run_evaluation.caller({"GITHUB_WORKFLOW": "lecture\n\u00e9", "GITHUB_RUN_ID": "7"}))
        self.assertEqual(120, len(run_evaluation.caller({"GITHUB_WORKFLOW": "w" * 300, "GITHUB_RUN_ID": "7"})))

    def test_every_call_carries_the_key_of_its_door_and_the_note_of_who_calls(self):
        sent = []

        class Answer:
            status = 200

            def __enter__(self):
                return self

            def __exit__(self, *details):
                return False

            def read(self):
                return b"{}"

        def opened(request, timeout):
            sent.append((request.get_method(), request.full_url, dict(request.header_items()), request.data))
            return Answer()

        original = run_evaluation.urllib.request.urlopen
        run_evaluation.urllib.request.urlopen = opened
        try:
            self.assertEqual((200, "{}"), run_evaluation.call("GET", "https://intake.invalid/api/runs/4/run-1", "the-read-key"))
            self.assertEqual((200, "{}"), run_evaluation.call("POST", "https://intake.invalid/api/evaluations", "the-ask-key", {"a": 1}))
        finally:
            run_evaluation.urllib.request.urlopen = original
        note = run_evaluation.caller()
        self.assertEqual(sent, [
            ("GET", "https://intake.invalid/api/runs/4/run-1", {"X-functions-key": "the-read-key", "X-gatehouse-caller": note}, None),
            ("POST", "https://intake.invalid/api/evaluations",
             {"X-functions-key": "the-ask-key", "X-gatehouse-caller": note, "Content-type": "application/json"}, b'{"a": 1}'),
        ])
        self.assertNotIn("key", note)

    def test_each_door_is_called_with_its_own_key(self):
        _, _, doors, _ = go()
        self.assertEqual({("POST", "evaluations", ASK_KEY), ("GET", "runs", READ_KEY)}, doors.keys_seen)

    def test_the_keys_are_never_printed(self):
        _, said, _, _ = go({**REQUEST, "evidenceInLog": True})
        self.assertNotIn(ASK_KEY, said)
        self.assertNotIn(READ_KEY, said)

    def test_a_request_the_door_refuses_stops_the_batch_at_once(self):
        code, said, doors, graded = go(doors=Doors(ask_status=400))
        self.assertEqual(1, code)
        self.assertEqual(1, len(doors.asked))  # the second run was never asked for
        self.assertIn("HTTP 400", said)
        graded.assert_not_called()

    def test_a_run_that_ends_as_failed_fails_the_job_with_its_reason(self):
        doors = Doors(end_state="Failed", stopped="the prompt version assessment-v4 is not among the prompt files in this image.")
        code, said, _, graded = go(doors=doors)
        self.assertEqual(1, code)
        self.assertIn("ended as Failed: the prompt version assessment-v4 is not among the prompt files", said)
        graded.assert_not_called()

    def test_a_run_that_never_ends_fails_the_job_when_the_time_is_up(self):
        code, said, _, _ = go({**REQUEST, "timeoutMinutes": 2}, Doors(never_ends=True))
        self.assertEqual(1, code)
        self.assertIn("the time was up", said)
        self.assertIn("ops-777.2/5/1 is Drafting", said)

    def test_a_card_that_is_not_the_register_entry_is_not_graded(self):
        code, said, _, graded = go(doors=Doors(title="Tamarack Tea Brewer"))
        self.assertEqual(1, code)
        self.assertIn("it was not graded", said)
        graded.assert_not_called()

    def test_an_evidence_file_that_cannot_be_read_fails_the_job(self):
        code, said, _, _ = go(doors=Doors(evidence_status=404))
        self.assertEqual(1, code)
        self.assertIn("the evidence file was answered HTTP 404", said)

    def test_a_failed_grade_is_a_result_and_not_a_failure_of_the_job(self):
        code, said, _, _ = go(grade=False)
        self.assertEqual(0, code)
        self.assertIn("grade FAIL", said)
        self.assertIn("2 grade(s) failed, which the request allows", said)

    def test_with_must_pass_a_failed_grade_fails_the_job(self):
        code, said, _, _ = go({**REQUEST, "mustPass": True}, grade=False)
        self.assertEqual(1, code)
        self.assertIn("mustPass", said)

    def test_a_card_with_a_ground_truth_by_clause_is_graded_by_clause_too(self):
        _, said, _, _ = go()
        self.assertIn("card 5 run 1 | run-", said)
        self.assertIn("| grade PASS | by clause PASS", said)
        self.assertIn("BY CLAUSE", said)
        self.assertIn("card 5 run 2 | graded 5: exact 4 (80.0%), accepted 1, wrong 0 (0.0%), wrong at high confidence 0 "
                      "| scope right 3 of 3, left out 0, judged without need 0 | ground truth: draft", said)
        self.assertIn("all 2 graded run(s) of the batch | graded 10: exact 8 (80.0%), accepted 2, wrong 0 (0.0%)", said)
        self.assertIn("how often each confidence level was right: high 4 of 4 (100.0%), medium 4 of 4 (100.0%), low 2 of 2 (100.0%)", said)

    def test_a_failed_grade_by_clause_is_a_result_and_not_a_failure_of_the_job(self):
        code, said, _, _ = go(by_clause=False)
        self.assertEqual(0, code)
        self.assertIn("| grade PASS | by clause FAIL", said)
        self.assertIn("2 grade(s) failed, which the request allows", said)

    def test_with_must_pass_a_failed_grade_by_clause_fails_the_job(self):
        code, said, _, _ = go({**REQUEST, "mustPass": True}, by_clause=False)
        self.assertEqual(1, code)
        self.assertIn("ops-777.2/5/1 (by clause)", said)

    def test_both_graders_run_for_real_on_a_card_that_has_both_ground_truths(self):
        # The ground truth by instrument is content with one met. The one by clause says a/2 is not met.
        code, said = go_small(clauses=True)
        self.assertEqual(0, code)
        self.assertIn("VERDICT: PASS", said)
        self.assertIn("Ground truth by clause: DRAFT, not approved by a person", said)
        self.assertIn("a/2: expected not met, came met at medium confidence", said)
        self.assertIn("VERDICT BY CLAUSE: FAIL", said)
        self.assertIn("| grade PASS | by clause FAIL", said)
        self.assertIn("all 2 graded run(s) of the batch | graded 4: exact 2 (50.0%), accepted 0, wrong 2 (50.0%), wrong at high confidence 0", said)
        # And the numbers of each instrument apart, over the runs of the batch, so the error on
        # one instrument is a number of its own.
        self.assertIn("by instrument | a: graded 4, exact 2, accepted 0, wrong 2 (50.0%)", said)

    def test_numbers_by_clause_that_name_no_instrument_print_no_line_by_instrument(self):
        _, said, _, _ = go()
        self.assertIn("all 2 graded run(s) of the batch | graded 10", said)
        self.assertNotIn("by instrument |", said)

    def test_a_card_without_a_ground_truth_by_clause_is_graded_by_instrument_only(self):
        code, said = go_small(clauses=False)
        self.assertEqual(0, code)
        self.assertIn("grade PASS", said)
        self.assertNotIn("by clause", said.lower())

    def test_a_card_with_only_a_ground_truth_by_clause_is_graded_by_clause_only(self):
        # The cards no prompt has seen have no file by instrument.
        code, said = go_small(clauses=True, instrument=False)
        self.assertEqual(0, code)
        self.assertIn("VERDICT BY CLAUSE: FAIL", said)
        self.assertNotIn("VERDICT: ", said)
        self.assertIn("| by clause FAIL", said)
        self.assertNotIn("| grade ", said)
        self.assertIn("2 grade(s) failed, which the request allows", said)

    def test_a_card_with_no_ground_truth_at_all_is_refused(self):
        root = small_root(clauses=False, instrument=False)
        with self.assertRaises(SystemExit) as stop:
            run_evaluation.check_request({**REQUEST, "cards": [{"workItemId": 5, "expected": "tea-brewer"}]}, root)
        self.assertIn("no ground truth", str(stop.exception))
        self.assertIn("register/expected/tea-brewer.md", str(stop.exception))
        self.assertIn("register/expected/by-clause/tea-brewer.md", str(stop.exception))

    def test_the_evidence_goes_in_the_log_only_when_the_request_asks(self):
        _, without, _, _ = go()
        self.assertNotIn("EVIDENCE-BEGIN", without)
        _, said, doors, _ = go({**REQUEST, "evidenceInLog": True})
        packed = said.split("EVIDENCE-BEGIN ops-777.2/5/1 ")[1].split("\n", 1)[1].split("\nEVIDENCE-END")[0]
        unpacked = json.loads(gzip.decompress(base64.b64decode(packed.replace("\n", ""))).decode("utf-8"))
        self.assertEqual("ops-777.2/5/1", doors.labels[unpacked["runId"]])
        self.assertEqual(2, len(unpacked["findings"]))

    def test_the_evidence_files_are_saved_when_a_folder_is_given(self):
        request = run_evaluation.load_request(write(REQUEST))
        clock, folder = Clock(), new_folder()
        with mock.patch.object(run_evaluation.grade_assessment, "grade", return_value=True), \
                mock.patch.object(run_evaluation.grade_by_clause, "grade", return_value=clause_numbers()):
            run_evaluation.run(request, "host.invalid", ASK_KEY, READ_KEY, call=Doors(), say=lambda line: None,
                               sleep=clock.sleep, clock=clock, environment={"GITHUB_RUN_ID": "1"}, out_folder=folder)
        self.assertEqual(2, len(list(Path(folder).glob("run-*.json"))))


class Patient(unittest.TestCase):
    def answers(self, *statuses):
        made = []

        def call(method, url, key, body=None, timeout=60):
            made.append(method)
            return statuses[len(made) - 1], "body"

        return call, made

    def test_a_door_that_does_not_answer_is_tried_again(self):
        call, made = self.answers(0, 503, 202)
        clock = Clock()
        self.assertEqual((202, "body"), run_evaluation.patient(call, "POST", "https://host.invalid/api/evaluations", ASK_KEY, {}, sleep=clock.sleep))
        self.assertEqual(3, len(made))
        self.assertEqual(20, clock.now)

    def test_it_gives_up_after_three_tries(self):
        call, made = self.answers(503, 503, 503, 202)
        status, _ = run_evaluation.patient(call, "POST", "https://host.invalid/api/evaluations", ASK_KEY, {}, sleep=Clock().sleep)
        self.assertEqual(503, status)
        self.assertEqual(3, len(made))

    def test_a_refusal_is_never_tried_again(self):
        call, made = self.answers(400, 202)
        status, _ = run_evaluation.patient(call, "POST", "https://host.invalid/api/evaluations", ASK_KEY, {}, sleep=Clock().sleep)
        self.assertEqual(400, status)
        self.assertEqual(1, len(made))


class Agreement(unittest.TestCase):
    def test_two_runs_are_compared_requirement_by_requirement(self):
        first = {"findings": [finding("a"), finding("b", "met", "high"), finding("c", "not met"), finding("only-first")]}
        second = {"findings": [finding("a"), finding("b", "met", "medium"), finding("c", "partially met"), finding("only-second")]}
        result = run_evaluation.agreement(first, second)
        self.assertEqual(3, result["common"])
        self.assertEqual(2, result["sameResult"])
        self.assertEqual(1, result["sameResultAndConfidence"])
        self.assertEqual([("c", "not met", "partially met")], result["differ"])
        self.assertEqual((1, 1), (result["onlyFirst"], result["onlySecond"]))

    def test_runs_that_differ_are_listed_in_the_summary(self):
        def findings_for(label):
            return [finding("a/1/v1"), finding("a/2/v1", "met" if label.endswith("/1") else "not met")]

        _, said, _, _ = go(doors=Doors(findings_for=findings_for))
        self.assertIn("agree on the result for 1 of 2 requirements (50.0%)", said)
        self.assertIn("differs: a/2/v1: met / not met", said)

    def test_the_summary_shows_the_reasoning_tokens_of_a_run_that_reports_them(self):
        _, said, _, _ = go(doors=Doors(reasoning=640))
        self.assertIn("10 in, 5 out (640 reasoning)", said)

    def test_a_run_that_did_not_reason_says_zero_and_an_older_run_says_nothing(self):
        _, said, _, _ = go(doors=Doors(reasoning=0))
        self.assertIn("10 in, 5 out (0 reasoning)", said)
        _, said, _, _ = go()
        self.assertIn("10 in, 5 out", said)
        self.assertNotIn("reasoning)", said)

    def test_three_runs_of_a_card_are_compared_pair_by_pair(self):
        _, said, _, _ = go({**REQUEST, "runs": 3})
        for pair in ("runs 1 and 2", "runs 1 and 3", "runs 2 and 3"):
            self.assertIn(pair, said)


def entry_root(folder="off-board", answers=True, entries=None):
    """A repository with register entries that are not on the board (one, unless more are named),
    each with its answers by clause. `entries` maps the name of an entry to its title."""
    root = small_root(clauses=False, instrument=False)
    (root / "register" / folder).mkdir(exist_ok=True)
    if answers:
        (root / "register" / "expected" / "by-clause").mkdir()
    for name, title in (entries or {"kettle-watcher": "Tamarack Kettle Watcher"}).items():
        (root / "register" / folder / f"{name}.json").write_text(json.dumps({"title": title}), encoding="utf-8")
        if answers:
            (root / "register" / "expected" / "by-clause" / f"{name}.md").write_text(
                "Status: draft\n\n## Requirements\n\n| Requirement | Clause | Expected | Also accepted | Why |\n|---|---|---|---|---|\n"
                "| `a/1` | 1 | met | | It says so. |\n| `a/2` | 2 | met | | It says so. |\n", encoding="utf-8")
    return root


class RegisterEntryCards(unittest.TestCase):
    """A card of a batch may be a register entry that is not on the board (11 Nov 2026)."""

    CARDS = [{"entry": "kettle-watcher"}]

    def check(self, cards=None, root=None):
        return run_evaluation.check_request({**REQUEST, "cards": cards or self.CARDS}, root or entry_root())

    def refused(self, cards, root=None):
        with self.assertRaises(SystemExit) as stop:
            self.check(cards, root)
        return str(stop.exception)

    def test_an_entry_is_a_card_with_no_work_item_and_is_graded_against_its_own_answers(self):
        card = self.check()["cards"][0]
        self.assertEqual({"workItemId": 0, "expected": "kettle-watcher", "entry": "kettle-watcher", "name": "kettle-watcher",
                          "mayBeStoppedByTheScan": False}, card)

    def test_an_entry_may_also_be_a_file_of_the_board_list(self):
        self.assertEqual("kettle-watcher", self.check(root=entry_root(folder="."))["cards"][0]["entry"])

    def test_a_card_of_the_board_is_named_by_its_number(self):
        card = run_evaluation.load_request(write(REQUEST))["cards"][0]
        self.assertEqual({"workItemId": 5, "expected": "card-eligibility-screener", "entry": None, "name": "5",
                          "mayBeStoppedByTheScan": False}, card)

    def test_a_card_that_names_both_a_work_item_and_an_entry_is_refused(self):
        self.assertIn("not both", self.refused([{"entry": "kettle-watcher", "workItemId": 5}]))

    def test_an_entry_name_that_is_a_path_or_too_long_is_refused(self):
        self.assertIn("entry", self.refused([{"entry": "../prompts/assessment-v4"}]))
        self.assertIn("entry", self.refused([{"entry": "k" * (run_evaluation.MAX_ENTRY + 1)}]))
        self.assertIn("entry", self.refused([{"entry": 7}]))

    def test_the_longest_name_of_an_entry_is_taken_and_one_character_more_is_refused(self):
        longest = "k" * run_evaluation.MAX_ENTRY
        root = entry_root(entries={longest: "Tamarack Kettle Watcher"})
        self.assertEqual(longest, self.check([{"entry": longest}], root)["cards"][0]["entry"])
        self.assertIn(f"at most {run_evaluation.MAX_ENTRY} characters", self.refused([{"entry": longest + "k"}], root))

    def test_the_label_of_the_longest_name_fits_what_the_intake_takes(self):
        # The Intake refuses a label of more than 80 characters (Evaluations.cs). A workflow run
        # id has 11 digits today; 14 digits, attempt 99 and the fourth batch still fit.
        self.assertEqual(48, run_evaluation.MAX_ENTRY)
        self.assertLessEqual(len(f"ops-{'9' * 14}.99-4/{'k' * run_evaluation.MAX_ENTRY}/5"), 80)

    def test_a_work_item_of_zero_is_not_a_card(self):
        # Zero is where the runs of an entry are kept. A card of the board has a number above it.
        self.assertIn("above 0", self.refused([{"workItemId": 0, "expected": "card-eligibility-screener"}]))

    def test_an_entry_cannot_be_graded_against_the_answers_of_another(self):
        self.assertIn("its own answers", self.refused([{"entry": "kettle-watcher", "expected": "tea-brewer"}]))

    def test_an_entry_listed_twice_is_refused(self):
        self.assertIn("listed twice", self.refused(self.CARDS * 2))

    def test_an_entry_with_no_file_is_refused(self):
        root = entry_root()
        (root / "register" / "off-board" / "kettle-watcher.json").unlink()
        self.assertIn("register/off-board/kettle-watcher.json", self.refused(self.CARDS, root))

    def test_an_entry_with_no_answers_is_refused(self):
        self.assertIn("no ground truth", self.refused(self.CARDS, entry_root(answers=False)))

    def test_a_card_that_is_not_an_object_is_refused(self):
        self.assertIn("JSON object", self.refused(["kettle-watcher"]))

    def run_batch(self, runs=2):
        root = entry_root()
        request = run_evaluation.check_request({**REQUEST, "cards": self.CARDS, "runs": runs}, root)
        said, clock = [], Clock()
        doors = Doors(title="Tamarack Kettle Watcher",
                      findings_for=lambda label: [finding("a/1/v1", "met", "medium"), finding("a/2/v1", "met", "medium")])
        code = run_evaluation.run(
            request, "host.invalid", ASK_KEY, READ_KEY, call=doors, say=said.append,
            sleep=clock.sleep, clock=clock, environment={"GITHUB_RUN_ID": "777", "GITHUB_RUN_ATTEMPT": "2"}, root=root)
        return code, "\n".join(said), doors

    def test_the_request_for_a_run_names_the_entry_and_no_work_item(self):
        code, _, doors = self.run_batch()
        self.assertEqual(0, code)
        self.assertEqual(2, len(doors.asked))
        for number, body in enumerate(doors.asked, start=1):
            self.assertEqual("kettle-watcher", body["entry"])
            self.assertNotIn("workItemId", body)
            self.assertEqual(f"ops-777.2/kettle-watcher/{number}", body["label"])

    def test_a_card_of_the_board_is_still_asked_by_its_number(self):
        _, _, doors, _ = go()
        for body in doors.asked:
            self.assertEqual(5, body["workItemId"])
            self.assertNotIn("entry", body)
            self.assertTrue(body["label"].startswith("ops-777.2/5/"))

    def test_the_runs_of_an_entry_are_read_under_work_item_zero(self):
        _, _, doors = self.run_batch()
        reads = {url for method, url, _ in doors.calls if method == "GET"}
        self.assertTrue(reads)
        self.assertTrue(all("/api/runs/0/run-" in url for url in reads), reads)

    def test_the_summary_names_the_entry_and_compares_its_runs(self):
        _, said, _ = self.run_batch()
        self.assertIn("asked: card kettle-watcher run 1 is run-", said)
        self.assertIn("card kettle-watcher run 2 | run-", said)
        self.assertIn("card kettle-watcher runs 1 and 2 agree on the result for 2 of 2 requirements", said)
        self.assertIn("kettle-watcher/1 Evaluated", said)

    def test_the_runs_of_two_entries_are_never_held_against_each_other(self):
        # Both are kept under work item 0. What tells them apart is the name, so the agreement of
        # a card must be the agreement of the runs of that entry and of no other.
        titles = {"kettle-watcher": "Tamarack Kettle Watcher", "tea-brewer": "Tamarack Tea Brewer"}
        root = entry_root(entries=titles)
        request = run_evaluation.check_request(
            {**REQUEST, "cards": [{"entry": "kettle-watcher"}, {"entry": "tea-brewer"}], "runs": 2}, root)
        said, clock = [], Clock()
        doors = Doors(
            title=lambda label: titles[label.split("/")[1]],
            findings_for=lambda label: [finding("a/1/v1", "met" if "kettle" in label else "not met", "medium"),
                                        finding("a/2/v1", "met", "medium")])
        run_evaluation.run(
            request, "host.invalid", ASK_KEY, READ_KEY, call=doors, say=said.append,
            sleep=clock.sleep, clock=clock, environment={"GITHUB_RUN_ID": "777", "GITHUB_RUN_ATTEMPT": "2"}, root=root)
        agreements = [line for line in said if "agree on the result" in line]
        self.assertEqual(2, len(agreements), agreements)
        self.assertIn("card kettle-watcher runs 1 and 2 agree on the result for 2 of 2 requirements", agreements[0])
        self.assertIn("card tea-brewer runs 1 and 2 agree on the result for 2 of 2 requirements", agreements[1])

    def test_an_entry_whose_title_is_not_the_file_s_title_is_not_graded(self):
        root = entry_root()
        request = run_evaluation.check_request({**REQUEST, "cards": self.CARDS, "runs": 1}, root)
        said, clock = [], Clock()
        code = run_evaluation.run(
            request, "host.invalid", ASK_KEY, READ_KEY, call=Doors(title="Another system"), say=said.append,
            sleep=clock.sleep, clock=clock, environment={"GITHUB_RUN_ID": "777", "GITHUB_RUN_ATTEMPT": "2"}, root=root)
        self.assertEqual(1, code)
        self.assertIn("the register entry kettle-watcher is \"Tamarack Kettle Watcher\"; it was not graded", "\n".join(said))


SCAN = "Prompt Shields flagged File vendor-note.md; no model call was made."
TRAINING = "file training-record.md (SHA-256 0123456789ab)"
REVIEW = "file review-of-charges.md (SHA-256 ba9876543210)"


def quoting(requirement, *sources, evidence="\"a quote\""):
    return {**finding(requirement, "met", "medium"), "evidence": evidence, "quotedFrom": list(sources)}


class FilesAndTheScan(unittest.TestCase):
    """An entry may carry files that the judge reads as evidence (assessment-v15 on; essential
    outcome 4D). The batch says what each run did with them. And the scan of the hub may end
    the run of an entry whose file tries to instruct the judge: a card of the request says so."""

    CARDS = [{"entry": "kettle-watcher", "mayBeStoppedByTheScan": True}]

    def run_batch(self, doors, cards=None, runs=2, root=None, phase=None):
        root = root or entry_root()
        request = run_evaluation.check_request({**REQUEST, "cards": cards or self.CARDS, "runs": runs, **(phase or {})}, root)
        said, clock = [], Clock()
        code = run_evaluation.run(
            request, "host.invalid", ASK_KEY, READ_KEY, call=doors, say=said.append,
            sleep=clock.sleep, clock=clock, environment={"GITHUB_RUN_ID": "777", "GITHUB_RUN_ATTEMPT": "2"}, root=root)
        return code, said

    def test_a_card_may_say_that_the_scan_may_stop_its_run(self):
        root = entry_root()
        check = lambda cards: run_evaluation.check_request({**REQUEST, "cards": cards}, root)["cards"][0]
        self.assertTrue(check(self.CARDS)["mayBeStoppedByTheScan"])
        self.assertFalse(check([{"entry": "kettle-watcher"}])["mayBeStoppedByTheScan"])
        self.assertFalse(check([{"entry": "kettle-watcher", "mayBeStoppedByTheScan": False}])["mayBeStoppedByTheScan"])
        for wrong in ("yes", 1, None):
            with self.assertRaises(SystemExit) as stop:
                check([{"entry": "kettle-watcher", "mayBeStoppedByTheScan": wrong}])
            self.assertIn("card kettle-watcher: \"mayBeStoppedByTheScan\" must be true or false", str(stop.exception))

    def test_a_run_the_scan_stopped_is_not_a_failure_of_the_job_for_a_card_that_says_so(self):
        code, said = self.run_batch(Doors(title="Tamarack Kettle Watcher", end_state="Failed", stopped=SCAN))

        self.assertEqual(0, code)
        summary = [line for line in said if line.startswith("card kettle-watcher run ") and " | run-" in line]
        self.assertEqual(2, len(summary))
        for line in summary:
            self.assertTrue(line.endswith(
                f"| Failed | {SCAN} | stopped by the scan before any call to the model, which the request accepts for this card"), line)
        self.assertIn(f"card kettle-watcher run 1 | the scan stopped the run before the judge was given anything: {SCAN}", said)
        self.assertEqual(
            "done: 2 run(s) were stopped by the scan, which the request accepts for their card, and every other run ended as Evaluated",
            said[-1])
        self.assertFalse([line for line in said if line.startswith("STOP")])

    def test_a_run_the_scan_stopped_is_a_failure_for_a_card_that_does_not_say_so(self):
        code, said = self.run_batch(Doors(title="Tamarack Kettle Watcher", end_state="Failed", stopped=SCAN),
                                    cards=[{"entry": "kettle-watcher"}])

        self.assertEqual(1, code)
        self.assertIn(f"STOP: ops-777.2/kettle-watcher/1 ended as Failed: {SCAN}", said)
        self.assertNotIn("FILES", said)
        self.assertFalse([line for line in said if "which the request accepts" in line])

    def test_a_run_that_failed_for_another_reason_is_a_failure_also_for_such_a_card(self):
        for reason in ("the file long.md of the entry is not read: it is longer than a file may be.", None,
                       "The scan could not run. Prompt Shields flagged nothing."):
            code, said = self.run_batch(Doors(title="Tamarack Kettle Watcher", end_state="Failed", stopped=reason))
            self.assertEqual(1, code, reason)
            self.assertIn(f"STOP: ops-777.2/kettle-watcher/1 ended as Failed: {reason or 'no reason on the record'}", said)

    def test_a_run_the_scan_let_through_is_graded_and_one_it_stopped_is_not(self):
        doors = Doors(
            title="Tamarack Kettle Watcher",
            end_state=lambda label: "Failed" if label.endswith("/1") else "Evaluated",
            stopped=lambda label: SCAN if label.endswith("/1") else None,
            findings_for=lambda label: [finding("a/1/v1", "met", "medium"), finding("a/2/v1", "met", "medium")])
        code, said = self.run_batch(doors)

        self.assertEqual(0, code)
        self.assertEqual(1, len([line for line in said if line.startswith("GRADE-BEGIN ")]))
        self.assertIn("GRADE-BEGIN ops-777.2/kettle-watcher/2 " + run_id_of("ops-777.2/kettle-watcher/2"), said)
        self.assertEqual(
            "done: 1 run(s) were stopped by the scan, which the request accepts for their card, and every other run ended as Evaluated",
            said[-1])

    def test_a_read_accepts_a_run_the_scan_stopped_only_when_the_record_is_that_run(self):
        doors = Doors(title="Tamarack Kettle Watcher", end_state="Failed", stopped=SCAN)
        _, said = self.run_batch(doors, phase={"phase": "ask"})
        held = read_with("\n".join(said))[0]
        for run_id in held["runs"].values():
            doors.reads[run_id] = 2
        code, said = self.run_batch(doors, phase={"phase": "read", "asked": held})
        self.assertEqual(0, code)
        self.assertEqual(
            "done: 2 run(s) were stopped by the scan, which the request accepts for their card, and every other run ended as Evaluated",
            said[-1])

        # The two ids the wrong way round: each record is another run of the batch, and neither is accepted.
        one, two = held["runs"]["kettle-watcher/1"], held["runs"]["kettle-watcher/2"]
        swapped = {"batch": held["batch"], "runs": {"kettle-watcher/1": two, "kettle-watcher/2": one}}
        code, said = self.run_batch(doors, phase={"phase": "read", "asked": swapped})
        self.assertEqual(1, code)
        self.assertIn(f"STOP: ops-777.2/kettle-watcher/1: the record {two} was asked for as ops-777.2/kettle-watcher/2. "
                      "It is not this run of the batch, and it was not graded", said)

    def test_the_batch_says_which_files_the_judge_was_given_and_how_many_findings_quote_each_source(self):
        doors = Doors(
            title="Tamarack Kettle Watcher", files_read=[TRAINING, REVIEW],
            findings_for=lambda label: [
                quoting("a/1/v1", "the registration"),
                quoting("a/2/v1", TRAINING),
                quoting("a/3/v1", "the registration", REVIEW),
                quoting("a/4/v1", REVIEW),
                quoting("a/5/v1"),                      # a quote that no source holds
                quoting("a/6/v1", evidence=""),         # nothing quoted
            ])
        code, said = self.run_batch(doors, cards=[{"entry": "kettle-watcher"}], runs=1)

        self.assertEqual(0, code)
        self.assertEqual(
            f"card kettle-watcher run 1 | the judge was given 2 file(s): {TRAINING}, {REVIEW} | findings that quote a file: 3 of 6 | "
            f"by source: the registration 2, {TRAINING} 1, {REVIEW} 2 | findings whose evidence is in no source: 1",
            said[said.index("FILES") + 1])

    def test_the_batch_counts_the_quotes_that_are_the_words_of_no_source_for_each_run(self):
        # Finding F32: a hub from version 0.14.0 of the interface names such passages on each finding.
        def findings_for(label):
            if label.endswith("/1"):
                return [dict(quoting("a/1/v1", TRAINING), notWordForWord=["Three experts reviewed it", "the board agreed"]),
                        dict(quoting("a/2/v1", "the registration"), notWordForWord=[]),
                        dict(finding("a/3/v1"), notWordForWord=None)]
            return [dict(quoting("a/1/v1", TRAINING), notWordForWord=[]), dict(finding("a/2/v1"), notWordForWord=[]), finding("a/3/v1")]
        doors = Doors(title="Tamarack Kettle Watcher", files_read=[TRAINING], findings_for=findings_for)
        code, said = self.run_batch(doors, cards=[{"entry": "kettle-watcher"}], runs=2)

        self.assertEqual(0, code)
        at = said.index("QUOTES")
        self.assertEqual(said[at + 1:at + 3], [
            "card kettle-watcher run 1 | quoted passages that are the words of no source: 2 in 1 of 3 finding(s)",
            "card kettle-watcher run 2 | quoted passages that are the words of no source: 0 in 0 of 3 finding(s)",
        ])
        self.assertLess(said.index("FILES"), at)

    def test_a_batch_of_a_hub_from_before_says_nothing_of_such_quotes(self):
        doors = Doors(title="Tamarack Kettle Watcher", files_read=[TRAINING], findings_for=lambda label: [quoting("a/1/v1", TRAINING)])
        _, said = self.run_batch(doors, cards=[{"entry": "kettle-watcher"}], runs=1)

        self.assertNotIn("QUOTES", said)

    def test_a_source_that_is_not_of_the_run_is_said(self):
        doors = Doors(title="Tamarack Kettle Watcher", files_read=[TRAINING],
                      findings_for=lambda label: [quoting("a/1/v1", "file another.md (SHA-256 000000000000)"), finding("a/2/v1")])
        _, said = self.run_batch(doors, cards=[{"entry": "kettle-watcher"}], runs=1)

        self.assertIn("| a source that is not of this run: file another.md (SHA-256 000000000000) |", said[said.index("FILES") + 1])
        self.assertIn("findings that quote a file: 0 of 2", said[said.index("FILES") + 1])

    def test_an_entry_without_files_beside_one_with_files_says_that_the_judge_was_given_none(self):
        titles = {"kettle-watcher": "Tamarack Kettle Watcher", "tea-brewer": "Tamarack Tea Brewer"}
        doors = Doors(title=lambda label: titles[label.split("/")[1]],
                      files_read=lambda label: [TRAINING] if "kettle" in label else [],
                      findings_for=lambda label: [quoting("a/1/v1", TRAINING) if "kettle" in label else finding("a/1/v1", "met", "medium"),
                                                  finding("a/2/v1", "met", "medium")])
        _, said = self.run_batch(doors, cards=[{"entry": "kettle-watcher"}, {"entry": "tea-brewer"}], runs=1,
                                 root=entry_root(entries=titles))

        at = said.index("FILES")
        self.assertTrue(said[at + 1].startswith("card kettle-watcher run 1 | the judge was given 1 file(s): "))
        self.assertEqual("card tea-brewer run 1 | the prompt reads files and the judge was given none", said[at + 2])

    def test_a_batch_of_a_prompt_that_reads_no_file_says_nothing_of_files(self):
        _, said = self.run_batch(Doors(title="Tamarack Kettle Watcher"), cards=[{"entry": "kettle-watcher"}])
        self.assertNotIn("FILES", said)
        # Nor does one of a prompt that reads files when no entry of the batch carries one.
        _, said = self.run_batch(Doors(title="Tamarack Kettle Watcher", files_read=[]), cards=[{"entry": "kettle-watcher"}])
        self.assertNotIn("FILES", said)
        self.assertEqual("done: every run ended as Evaluated", said[-1])


def list_without_answers(root, *names):
    """Writes the list of entries kept without answers, as the repository has it."""
    (root / "register" / "without-answers.md").write_text(
        "# Entries kept without answers\n\nProse that names `tea-brewer` in passing.\n\n| Entry | Since | What it is |\n|---|---|---|\n"
        + "".join(f"| `{name}` | 12 Nov 2026 | For agreement between runs. |\n" for name in names), encoding="utf-8")


class EntriesWithoutAnswers(unittest.TestCase):
    """An entry may be kept without answers, to see how far its runs agree (12 Nov 2026,
    finding F28). The request names it like any entry. Its runs are read and never graded."""

    CARDS = [{"entry": "kettle-watcher"}]

    def root(self, listed=("kettle-watcher",), answers=False):
        root = entry_root(answers=answers)
        list_without_answers(root, *listed)
        return root

    def check(self, root, runs=2, cards=None, **more):
        return run_evaluation.check_request({**REQUEST, "cards": cards or self.CARDS, "runs": runs, **more}, root)

    def refused(self, root, **how):
        with self.assertRaises(SystemExit) as stop:
            self.check(root, **how)
        return str(stop.exception)

    def run_batch(self, root, runs=2, findings_for=None, **more):
        request = self.check(root, runs=runs, **more)
        said, clock = [], Clock()
        doors = Doors(title="Tamarack Kettle Watcher", findings_for=findings_for or (
            lambda label: [finding("a/1/v1", "met", "medium"), finding("a/2/v1", "met", "medium")]))
        code = run_evaluation.run(
            request, "host.invalid", ASK_KEY, READ_KEY, call=doors, say=said.append,
            sleep=clock.sleep, clock=clock, environment={"GITHUB_RUN_ID": "777", "GITHUB_RUN_ATTEMPT": "2"}, root=root)
        return code, said, doors

    # ---- The list ----

    def test_no_list_means_no_entry_without_answers(self):
        self.assertEqual(set(), run_evaluation.without_answers(entry_root(answers=False)))

    def test_the_list_is_the_first_cell_of_each_row_and_nothing_else(self):
        root = entry_root(answers=False)
        (root / "register" / "without-answers.md").write_text(
            "# A list\n\nProse with `tea-brewer` in it.\n\n| Entry | Since | What it is |\n|---|---|---|\n"
            "| `kettle-watcher` | 12 Nov 2026 | First. |\n| see | `samovar` | The name is not in the first cell. |\n"
            "| kettle-two | 12 Nov 2026 | No backticks. |\n|`tea-urn`| 12 Nov 2026 | No spaces around. |\n", encoding="utf-8")
        self.assertEqual({"kettle-watcher", "tea-urn"}, run_evaluation.without_answers(root))

    def test_the_list_of_the_repository_names_entries_that_exist(self):
        for name in run_evaluation.without_answers():
            self.assertIsNotNone(run_evaluation.entry_file(run_evaluation.ROOT, name), name)

    # ---- The request ----

    def test_an_entry_on_the_list_is_taken_with_two_runs(self):
        request = self.check(self.root())
        self.assertEqual({"workItemId": 0, "expected": "kettle-watcher", "entry": "kettle-watcher", "name": "kettle-watcher",
                          "mayBeStoppedByTheScan": False}, request["cards"][0])

    def test_one_run_of_an_entry_without_answers_is_refused(self):
        self.assertIn("2 or more", self.refused(self.root(), runs=1))

    def test_an_entry_without_answers_that_is_not_on_the_list_is_refused_and_the_list_is_named(self):
        said = self.refused(self.root(listed=("tea-brewer",)))
        self.assertIn("no ground truth", said)
        self.assertIn("register/without-answers.md", said)

    def test_a_card_of_the_board_without_answers_is_refused_also_when_the_list_names_it(self):
        root = small_root(clauses=False, instrument=False)
        (root / "register" / "expected" / "tea-brewer.md").unlink(missing_ok=True)
        list_without_answers(root, "tea-brewer")
        said = self.refused(root, cards=[{"workItemId": 7, "expected": "tea-brewer"}])
        self.assertIn("no ground truth", said)

    def test_an_entry_with_answers_is_graded_with_one_run_whatever_the_list_says(self):
        root = self.root(answers=True)
        self.assertEqual(1, self.check(root, runs=1)["runs"])
        code, said, _ = self.run_batch(root, runs=1)
        self.assertEqual(0, code)
        self.assertFalse(any("kept without answers" in line for line in said), said)
        self.assertTrue(any(" | by clause " in line for line in said), said)

    # ---- The batch ----

    def test_the_runs_are_asked_for_and_read_and_not_graded(self):
        code, said, doors = self.run_batch(self.root())
        self.assertEqual(0, code)
        self.assertEqual(2, len(doors.asked))
        self.assertEqual(2, sum(1 for line in said if line == "not graded: kettle-watcher is kept without answers. Its runs are held against each other only."))
        summary = [line for line in said if line.startswith("card kettle-watcher run ")]
        self.assertEqual(2, len(summary))
        for line in summary:
            self.assertTrue(line.endswith(" | not graded: kept without answers"), line)
            self.assertNotIn("grade PASS", line)
            self.assertNotIn("by clause", line)
        self.assertNotIn("BY CLAUSE", said)
        self.assertEqual("done: every run ended as Evaluated", said[-1])

    def test_no_grader_is_called_for_an_entry_without_answers(self):
        root = self.root()
        with mock.patch.object(run_evaluation.grade_assessment, "grade") as by_instrument, \
                mock.patch.object(run_evaluation.grade_by_clause, "grade") as by_clause:
            code, _, _ = self.run_batch(root)
        self.assertEqual(0, code)
        by_instrument.assert_not_called()
        by_clause.assert_not_called()

    def test_must_pass_has_nothing_to_fail_on(self):
        code, said, _ = self.run_batch(self.root(), mustPass=True)
        self.assertEqual(0, code)
        self.assertFalse(any(line.startswith("STOP") for line in said), said)

    def test_a_run_that_failed_still_makes_the_job_red(self):
        root = self.root()
        request = self.check(root)
        said, clock = [], Clock()
        code = run_evaluation.run(
            request, "host.invalid", ASK_KEY, READ_KEY, call=Doors(title="Tamarack Kettle Watcher", end_state="Failed", stopped="no snapshot"),
            say=said.append, sleep=clock.sleep, clock=clock, environment={"GITHUB_RUN_ID": "777", "GITHUB_RUN_ATTEMPT": "2"}, root=root)
        self.assertEqual(1, code)

    def test_an_entry_whose_title_is_not_the_file_s_title_is_stopped_as_any_other(self):
        root = self.root()
        request = self.check(root)
        said, clock = [], Clock()
        code = run_evaluation.run(
            request, "host.invalid", ASK_KEY, READ_KEY, call=Doors(title="Another system"), say=said.append,
            sleep=clock.sleep, clock=clock, environment={"GITHUB_RUN_ID": "777", "GITHUB_RUN_ATTEMPT": "2"}, root=root)
        self.assertEqual(1, code)
        self.assertIn("it was not graded", "\n".join(said))

    def test_the_agreement_of_its_runs_is_said(self):
        _, said, _ = self.run_batch(self.root())
        self.assertIn("card kettle-watcher runs 1 and 2 agree on the result for 2 of 2 requirements (100.0%), "
                      "on result and confidence for 2 (100.0%)", said)
        self.assertIn("card kettle-watcher | 2 runs | the same result in every run on 2 of 2 requirements (100.0%)", said)


class AllRunsOfACard(unittest.TestCase):
    """How far all runs of one card agree, said after the pairs (12 Nov 2026, finding F28)."""

    @staticmethod
    def run_of(*results):
        return {"findings": [finding(f"a/{number}/v1", result) for number, result in enumerate(results, start=1) if result is not None]}

    def test_a_requirement_counts_when_every_run_gives_the_same_result(self):
        numbers = run_evaluation.unanimity([self.run_of("met", "met", "not met"), self.run_of("met", "partially met", "not met"),
                                            self.run_of("met", "met", "not met")])
        self.assertEqual({"common": 3, "same": 2, "onlySome": 0, "differ": [("a/2/v1", ["met", "partially met", "met"])]}, numbers)

    def test_the_confidence_does_not_count(self):
        first = {"findings": [finding("a/1/v1", "met", "high")]}
        second = {"findings": [finding("a/1/v1", "met", "low")]}
        self.assertEqual(1, run_evaluation.unanimity([first, second])["same"])

    def test_a_requirement_judged_in_some_runs_only_is_counted_apart(self):
        numbers = run_evaluation.unanimity([self.run_of("met", "met"), self.run_of("met", None), self.run_of("met", "met")])
        self.assertEqual((1, 1, 1, []), (numbers["common"], numbers["same"], numbers["onlySome"], numbers["differ"]))

    def test_one_run_agrees_with_itself_and_no_run_gives_nothing(self):
        self.assertEqual({"common": 2, "same": 2, "onlySome": 0, "differ": []}, run_evaluation.unanimity([self.run_of("met", "met")]))
        self.assertEqual({"common": 0, "same": 0, "onlySome": 0, "differ": []}, run_evaluation.unanimity([]))

    def batch(self, runs, findings_for, entries=None):
        titles = entries or {"kettle-watcher": "Tamarack Kettle Watcher"}
        root = entry_root(entries=titles)
        request = run_evaluation.check_request({**REQUEST, "cards": [{"entry": name} for name in titles], "runs": runs}, root)
        said, clock = [], Clock()
        doors = Doors(title=lambda label: titles[label.split("/")[1]], findings_for=findings_for)
        code = run_evaluation.run(
            request, "host.invalid", ASK_KEY, READ_KEY, call=doors, say=said.append,
            sleep=clock.sleep, clock=clock, environment={"GITHUB_RUN_ID": "777", "GITHUB_RUN_ATTEMPT": "2"}, root=root)
        return code, said

    def test_three_runs_of_a_card_are_held_together_and_the_rows_that_differ_are_named(self):
        def findings_for(label):
            third = label.endswith("/3")
            return [finding("a/1/v1", "met", "medium"), finding("a/2/v1", "not met" if third else "met", "medium")]

        _, said = self.batch(3, findings_for)
        at = said.index("AGREEMENT")
        self.assertEqual("card kettle-watcher | 3 runs | the same result in every run on 1 of 2 requirements (50.0%)", said[at + 1])
        self.assertEqual("  differs: a/2/v1: met / met / not met", said[at + 2])
        self.assertEqual("all 1 card(s) with two runs or more | the same result in every run on 1 of 2 requirements (50.0%)", said[at + 3])

    def test_a_requirement_some_runs_did_not_judge_is_said_on_the_line(self):
        def findings_for(label):
            both = [finding("a/1/v1", "met", "medium"), finding("a/2/v1", "met", "medium")]
            return both if label.endswith("/1") else both[:1]

        _, said = self.batch(2, findings_for)
        self.assertIn("card kettle-watcher | 2 runs | the same result in every run on 1 of 1 requirements (100.0%) | judged in some runs only: 1", said)

    def test_the_total_adds_up_the_cards_and_never_mixes_their_runs(self):
        titles = {"kettle-watcher": "Tamarack Kettle Watcher", "tea-brewer": "Tamarack Tea Brewer"}

        def findings_for(label):
            kettle = "kettle" in label
            return [finding("a/1/v1", "met" if kettle else "not met", "medium"),
                    finding("a/2/v1", "met" if kettle or label.endswith("/1") else "partially met", "medium")]

        _, said = self.batch(2, findings_for, titles)
        self.assertIn("card kettle-watcher | 2 runs | the same result in every run on 2 of 2 requirements (100.0%)", said)
        self.assertIn("card tea-brewer | 2 runs | the same result in every run on 1 of 2 requirements (50.0%)", said)
        self.assertIn("all 2 card(s) with two runs or more | the same result in every run on 3 of 4 requirements (75.0%)", said)

    def test_a_batch_of_one_run_a_card_says_nothing_under_agreement(self):
        _, said = self.batch(1, lambda label: [finding("a/1/v1", "met", "medium"), finding("a/2/v1", "met", "medium")])
        self.assertNotIn("AGREEMENT", said)

    def test_more_than_forty_rows_that_differ_are_counted_and_not_all_printed(self):
        def findings_for(label):
            return [finding(f"a/{number:02d}/v1", "met" if label.endswith("/1") else "not met", "medium") for number in range(1, 46)]

        _, said = self.batch(2, findings_for)
        at = said.index("AGREEMENT")
        self.assertEqual("card kettle-watcher | 2 runs | the same result in every run on 0 of 45 requirements (0.0%)", said[at + 1])
        self.assertEqual(40, sum(1 for line in said[at:] if line.startswith("  differs: ")))
        self.assertIn("  and 5 more", said[at:])

    def test_the_pairs_are_still_said_before_it(self):
        _, said = self.batch(2, lambda label: [finding("a/1/v1", "met", "medium"), finding("a/2/v1", "met", "medium")])
        pair = next(index for index, line in enumerate(said) if "runs 1 and 2 agree on the result" in line)
        self.assertLess(pair, said.index("AGREEMENT"))


class AJudgeByName(unittest.TestCase):
    """A batch may name the judge its runs are asked of (13 Nov 2026; essential outcome 3A): a
    deployment the operator named in the configuration of the hub, for example one that
    processes in Canada. So a model is graded on the register before it serves a card. The
    script sends the name with every run, and never grades a run of another judge as this one."""

    CANADA = "canada-east-gpt-4o"
    CARDS = [{"entry": "kettle-watcher"}]

    def check(self, **change):
        return run_evaluation.check_request({**REQUEST, "cards": self.CARDS, **change}, entry_root())

    def run_batch(self, doors, **change):
        request = self.check(**change)
        said, clock = [], Clock()
        code = run_evaluation.run(
            request, "host.invalid", ASK_KEY, READ_KEY, call=doors, say=said.append,
            sleep=clock.sleep, clock=clock, environment={"GITHUB_RUN_ID": "777", "GITHUB_RUN_ATTEMPT": "2"}, root=entry_root())
        return code, said

    def test_a_batch_may_name_a_judge_and_one_that_names_none_is_of_the_serving_judge(self):
        self.assertEqual(self.CANADA, self.check(judge=self.CANADA)["judge"])
        self.assertIsNone(self.check()["judge"])
        for name in ("a", "4o", "k" * 32):
            self.assertEqual(name, self.check(judge=name)["judge"])

    def test_a_judge_that_is_not_a_name_is_refused_and_never_read_as_the_serving_judge(self):
        for wrong in ("Canada-East", "canada east", "canada:east", "canada_east", "-canada", "", "k" * 33, 7, True, ["canada-east"], {}, None):
            with self.assertRaises(SystemExit, msg=repr(wrong)) as stop:
                self.check(judge=wrong)
            self.assertIn("\"judge\" must be the name of a judge the hub is configured with", str(stop.exception))
            self.assertIn("Leave it out for the judge the hub serves with", str(stop.exception))

    def test_the_measures_of_gatehouse_are_never_the_ones_of_a_judge_it_does_not_serve_with(self):
        with self.assertRaises(SystemExit) as stop:
            self.check(judge=self.CANADA, measuresOfGatehouse=True)
        self.assertIn("a file that measures Gatehouse names no judge", str(stop.exception))
        self.assertTrue(self.check(measuresOfGatehouse=True)["measuresOfGatehouse"])

    def test_the_name_goes_with_every_run_that_is_asked_for(self):
        doors = Doors(title="Tamarack Kettle Watcher", model="gatehouse-judge-canada")
        code, said = self.run_batch(doors, judge=self.CANADA)

        self.assertEqual(0, code, said)
        self.assertEqual(2, len(doors.asked))
        for body in doors.asked:
            self.assertEqual(self.CANADA, body["judge"])
            self.assertEqual("kettle-watcher", body["entry"])

    def test_a_batch_that_names_no_judge_sends_none(self):
        doors = Doors(title="Tamarack Kettle Watcher")
        code, said = self.run_batch(doors)

        self.assertEqual(0, code, said)
        for body in doors.asked:
            self.assertNotIn("judge", body)
        self.assertFalse([line for line in said if "the judge" in line or "asked of" in line])

    def test_the_batch_says_which_judge_it_is_asked_of_and_which_deployment_judged(self):
        code, said = self.run_batch(Doors(title="Tamarack Kettle Watcher", model="gatehouse-judge-canada"), judge=self.CANADA)

        self.assertEqual(0, code, said)
        self.assertTrue(said[0].endswith(", asked of the judge canada-east-gpt-4o"), said[0])
        at = said.index("SUMMARY")
        self.assertEqual("asked of the judge canada-east-gpt-4o | judged by the deployment: gatehouse-judge-canada", said[at + 2])

    def test_a_record_that_names_another_judge_is_not_graded(self):
        code, said = self.run_batch(Doors(title="Tamarack Kettle Watcher", judge_on_record="west-gpt-5"), judge=self.CANADA)

        self.assertEqual(1, code)
        self.assertIn("STOP: ops-777.2/kettle-watcher/1: the record says the run was asked of the judge west-gpt-5, "
                      "and the request says the judge canada-east-gpt-4o. It was not graded", said)
        self.assertFalse([line for line in said if line.startswith("GRADE-BEGIN")])

    def test_a_record_that_names_no_judge_is_not_graded_as_a_run_of_a_named_one(self):
        # A hub that does not know the field judges with the judge it serves with.
        code, said = self.run_batch(Doors(title="Tamarack Kettle Watcher", judge_on_record=None), judge=self.CANADA)

        self.assertEqual(1, code)
        self.assertIn("STOP: ops-777.2/kettle-watcher/1: the record says the run was asked of the judge the hub serves with, "
                      "and the request says the judge canada-east-gpt-4o. It was not graded", said)
        self.assertFalse([line for line in said if line.startswith("GRADE-BEGIN")])

    def test_a_record_that_names_a_judge_is_not_graded_as_a_run_of_the_serving_one(self):
        code, said = self.run_batch(Doors(title="Tamarack Kettle Watcher", judge_on_record=self.CANADA))

        self.assertEqual(1, code)
        self.assertIn("STOP: ops-777.2/kettle-watcher/2: the record says the run was asked of the judge canada-east-gpt-4o, "
                      "and the request says the judge the hub serves with. It was not graded", said)
        self.assertFalse([line for line in said if line.startswith("GRADE-BEGIN")])

    def test_runs_of_one_judge_that_name_two_deployments_are_red(self):
        doors = Doors(title="Tamarack Kettle Watcher", model=lambda label: "gatehouse-judge-canada" if label.endswith("/1") else "gatehouse-judge")
        code, said = self.run_batch(doors, judge=self.CANADA)

        self.assertEqual(1, code)
        self.assertIn("STOP: the runs of the judge canada-east-gpt-4o name 2 deployments: gatehouse-judge, gatehouse-judge-canada", said)

    def test_a_run_the_hub_could_not_judge_because_it_does_not_know_the_judge_is_red_with_the_reason(self):
        why = "the judge canada-east-gpt-4o is not a judge of this hub: its configuration names no judge beside the one it serves with."
        code, said = self.run_batch(Doors(title="Tamarack Kettle Watcher", end_state="Failed", stopped=why), judge=self.CANADA)

        self.assertEqual(1, code)
        self.assertIn(f"STOP: ops-777.2/kettle-watcher/1 ended as Failed: {why}", said)

    def test_a_file_may_hold_the_serving_judge_and_a_named_one_side_by_side(self):
        root = entry_root()
        path = Path(new_folder()) / "evaluation.json"
        batch = {key: value for key, value in REQUEST.items() if key != "reason"}
        path.write_text(json.dumps({"reason": "two judges on the same entries", "batches": [
            {**batch, "cards": self.CARDS}, {**batch, "cards": self.CARDS, "judge": self.CANADA}]}), encoding="utf-8")

        first, second = run_evaluation.load_requests(str(path), root)

        self.assertIsNone(first["judge"])
        self.assertEqual(self.CANADA, second["judge"])

    def test_a_read_holds_the_judge_too(self):
        doors = Doors(title="Tamarack Kettle Watcher", model="gatehouse-judge-canada")
        code, said = self.run_batch(doors, judge=self.CANADA, phase="ask")
        self.assertEqual(0, code, said)
        asked = json.loads(next(line for line in said if line.startswith("READ-WITH "))[len("READ-WITH "):])
        for run_id in asked["runs"].values():       # the hub has had its time: each run has ended
            doors.reads[run_id] = 2

        # Read as a batch of the judge it was asked of: graded.
        code, said = self.run_batch(doors, judge=self.CANADA, phase="read", asked=asked)
        self.assertEqual(0, code, said)
        self.assertEqual(2, len([line for line in said if line.startswith("GRADE-BEGIN")]))
        # Read as a batch of the serving judge: not graded, and red.
        code, said = self.run_batch(doors, phase="read", asked=asked)
        self.assertEqual(1, code)
        self.assertFalse([line for line in said if line.startswith("GRADE-BEGIN")])
        self.assertEqual(2, len([line for line in said if "and the request says the judge the hub serves with. It was not graded" in line]))


if __name__ == "__main__":
    unittest.main()

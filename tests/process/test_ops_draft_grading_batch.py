"""Tests for the batch mode of ops/run_draft_grading.py: a batch of draft registrations graded
by the grader of the intake, for measures 3 and 5 (slice 6 of docs/intake/plan.md). No test
calls a door or the grader: the calls are stand ins. The test set, the runs and the guard of
these tests are made here, in a folder of their own, with invented sources
(tests/process/invented_intake.py). No source of the real test set is opened. The page of the
real test set is read for its table of thresholds, and one test reads the rows of the real
development part for the field and the status of each, to count the asks of a whole batch."""
import base64
import copy
import gzip
import hashlib
import inspect
import json
import re
import sys
import tempfile
import threading
import time
import unittest
from pathlib import Path
from unittest import mock

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "ops"))
sys.path.insert(0, str(ROOT / "scripts" / "registration"))
sys.path.insert(0, str(Path(__file__).resolve().parent))

import grade_drafts  # noqa: E402
import grader_rows  # noqa: E402
import guard_sample  # noqa: E402
import interface_check  # noqa: E402
import invented_intake as invented  # noqa: E402
import run_draft_evaluation as evaluation  # noqa: E402
import run_draft_grading as grading  # noqa: E402

INTERFACE = interface_check.load(interface_check.OPENAPI)
PROMPT = "registration/grader/question-v1.md"
ENDPOINT = "https://grader.example/"
TOKEN = "the-entra-token-7c1d9e"
HOST = "gatehousefn.example"
READ_KEY = "the-read-key-51c2"
MODEL = "gpt-5.4-2026-03-05"
MARKER = "ZQXMARK"
LARCH, BIRCH, ALDER = "01-pothole-sorter-larch-hollow", "02-pothole-sorter-birch-landing", "03-pothole-sorter-alder-bay"
TOWN = {"01": "Larch Hollow", "02": "Birch Landing", "03": "Alder Bay"}
NAME = {"01": LARCH, "02": BIRCH, "03": ALDER}


def answered(answer, model=MODEL):
    body = {"model": model, "choices": [{"index": 0, "finish_reason": "stop",
                                         "message": {"role": "assistant", "content": json.dumps({"answer": answer})}}],
            "usage": {"prompt_tokens": 100, "completion_tokens": 20, "total_tokens": 120,
                      "completion_tokens_details": {"reasoning_tokens": 15}}}
    return 200, None, json.dumps(body)


class ABatch(unittest.TestCase):
    """Three development sources, each drafted twice. 01 and 02 are about a tool and their
    drafts state every field: 22 rows of kind says and 22 of kind carries a draft, 176 rows in
    all. 03 names no AI system: its drafts state nothing and get no row. And a guard that held:
    a sample, its marks, and the file that says so."""

    def setUp(self):
        self._folder = tempfile.TemporaryDirectory()
        self.addCleanup(self._folder.cleanup)
        self.root = Path(self._folder.name)
        self.set = invented.ASet(self.root)
        self.drafts, self.evidence, self.records = {}, {}, {}
        for number in ("01", "02"):
            self.set.source(number, TOWN[number])
        self.set.source("03", TOWN["03"], draft=invented.nothing_stated())
        for number in ("01", "02", "03"):
            for run in (1, 2):
                draft = invented.nothing_stated() if number == "03" else invented.draft_of(TOWN[number], second=run == 2)
                self.draft(number, run, draft)
        self.a_guard_that_held()
        self.said, self.bodies, self.calls, self.slept = [], [], [], []
        self.answers = {}  # row of the batch: a list of answers in the order of the asks, or one answer
        self.row_of = None

    def draft(self, number, run, draft, change=None, **parts):
        """One run of a source: its evidence file as the hub writes it, and its record."""
        made = self.set.run(number, draft=draft, run=run, change=change, **parts)
        self.drafts[(number, run)] = draft
        self.evidence[made["runId"]] = made
        self.records[made["runId"]] = {"state": "Evaluated", "promptVersion": invented.VERSION,
                                       "evaluation": {"label": made["evaluation"], "entry": NAME[number]}}
        return made

    def a_guard_that_held(self):
        """The sample of the guard, its marks and held.json, as a guard that held leaves them."""
        _, expected = guard_sample.read_expected(self.root / "registration/test-set/expected/01.md")
        rows = grader_rows.rows_of("01", invented.draft_of(TOWN["01"]), expected, invented.CHECKLIST, grader_rows.load_questions(self.root))[:4]
        for row in rows:
            row["markedByQussai"] = True
            row["sha256"] = grader_rows.asked_sha256(row["asked"])
        self.sample = {"about": "a sample", "id": grader_rows.sample_id(rows), "seed": 1, "drafts": {"01": {"source": LARCH, "from": "run"}},
                       "rows": rows}
        self.id = self.sample["id"]
        self.marks = {"sample": self.id, "rows": {row["id"]: row["sha256"] for row in rows},
                      "qussai": {row["id"]: "yes" for row in rows}, "helper": {}}
        self.held = {"sample": self.id, "marks": hashlib.sha256(json.dumps(self.marks, ensure_ascii=False).encode("utf-8")).hexdigest(),
                     "question": hashlib.sha256((self.root / PROMPT).read_bytes()).hexdigest(),
                     "deployment": "forebay-grader", "model": MODEL, "reasoningEffort": "medium", "asks": 2, "run": "4711", "guard": "holds"}
        self.write_guard()

    def write_guard(self):
        folder = self.root / "registration/guard"
        folder.mkdir(parents=True, exist_ok=True)
        for name, held in (("sample.json", self.sample), ("marks.json", self.marks), ("held.json", self.held)):
            if held is None:
                (folder / name).unlink(missing_ok=True)
            else:
                (folder / name).write_text(json.dumps(held, ensure_ascii=False), encoding="utf-8")

    def asked(self, sources=(LARCH, BIRCH, ALDER)):
        return {"batch": invented.BATCH, "runs": {f"{name}/{run}": f"run-{int(name[:2]):08x}{run:08x}" for name in sources for run in (1, 2)}}

    def request(self, sources="development", only=None, **changes):
        names = (LARCH, BIRCH, ALDER) if sources == "development" else sources
        request = {"reason": "the first graded batch", "phase": "batch",
                   "batch": {"asked": self.asked(names), "promptVersion": invented.VERSION, "sources": sources, "runs": 2},
                   "only": only, "question": PROMPT, "deployment": "forebay-grader", "reasoningEffort": "medium", "asks": 2, "parallel": 1}
        request.update(changes)  # one ask at a time, unless a test says otherwise: then the order of the calls is the order of the rows
        return {key: value for key, value in request.items() if value is not None}

    def refused(self, **changes):
        with self.assertRaises(ValueError) as refusal:
            grading.check_request(self.request(**changes), self.root)
        return str(refusal.exception)

    def with_batch(self, **parts):
        batch = self.request()["batch"]
        batch.update(parts)
        return {part: value for part, value in batch.items() if value is not None}

    def call(self, method, url, key, body=None):
        """The read door: the record of a run, and with ?evidence=true its evidence file."""
        self.calls.append((method, url, key, len(self.bodies)))
        run_id, _, query = url.rsplit("/", 1)[1].partition("?")
        held = self.evidence if query == "evidence=true" else self.records
        if run_id not in held:
            return 404, "no such run"
        return 200, held[run_id] if isinstance(held[run_id], str) else json.dumps(held[run_id])

    def rows(self):
        """The rows the batch asks, by the user message that asks each: made here a second time,
        from the drafts of the test and with the function that makes the rows of the sample."""
        prompt = grading.load_prompt((ROOT / PROMPT).read_text(encoding="utf-8"))
        found = {}
        for (number, run), draft in sorted(self.drafts.items()):
            if number == "03":
                continue
            _, expected = guard_sample.read_expected(self.root / "registration/test-set/expected" / f"{number}.md")
            for row in grader_rows.rows_of(number, draft, [one for one in expected if one.get("id")], invented.CHECKLIST,
                                           grader_rows.load_questions(self.root)):
                user = grading.messages(*(row["asked"][part] for part in grader_rows.ASKED), prompt)[1]["content"]
                self.assertNotIn(user, found, "two rows of the batch of a test ask the same thing")
                found[user] = f"{row['id']}/{run}"
        return found

    def post(self, url, token, body):
        self.bodies.append((url, token, body))
        self.row_of = self.rows() if self.row_of is None else self.row_of
        row = self.row_of[json.loads(body)["messages"][1]["content"]]
        answer = self.answers.get(row, "yes")
        if isinstance(answer, list):
            answer = answer.pop(0)
        return answer(row) if callable(answer) else answered(answer)

    def run_it(self, endpoint=ENDPOINT, token=TOKEN, host=HOST, read_key=READ_KEY, post=None, out_folder=None, clock=None, held=None,
               **changes):
        if held is not None:
            self.held = held
            self.write_guard()
        request = grading.check_request(self.request(**changes), self.root)
        return grading.run(request, endpoint, token, post=post or self.post, sleep=self.slept.append, say=self.said.append,
                           root=self.root, out_folder=out_folder, clock=clock or (lambda: 1000.0 + sum(self.slept)),
                           host=host, read_key=read_key, call=self.call, interface=INTERFACE)

    def red(self, **changes):
        """A run that stops before any call of the grader. Gives the lines from STOP on."""
        self.said, self.bodies = [], []
        self.assertEqual(self.run_it(**changes), 1)
        self.assertEqual(self.bodies, [], "the grader was asked")
        at = next(at for at, line in enumerate(self.said) if line.startswith("STOP: "))
        return self.said[at:]

    def text(self):
        return "\n".join(self.said)

    def line(self, start):
        found = [line for line in self.said if line.startswith(start)]
        self.assertEqual(len(found), 1, start)
        return found[0]

    def kept(self, out):
        begin = next(i for i, line in enumerate(self.said) if line.startswith("EVIDENCE-BEGIN graded-batch "))
        end = self.said.index("EVIDENCE-END graded-batch")
        result = json.loads(gzip.decompress(base64.b64decode("".join(self.said[begin + 1:end]))).decode("utf-8"))
        self.assertEqual(result, json.loads((out / "graded-batch.json").read_text(encoding="utf-8")))
        return result


class TheRequest(ABatch):
    def test_a_request_for_a_batch_is_taken_with_its_sources_named(self):
        request = grading.check_request(self.request(reason=" the first graded batch "), self.root)
        self.assertEqual(request, {"reason": "the first graded batch", "phase": "batch", "question": PROMPT, "deployment": "forebay-grader",
                                   "reasoningEffort": "medium", "asks": 2, "parallel": 1, "deadlineMinutes": 38, "only": None,
                                   "batch": {"asked": self.asked(), "promptVersion": invented.VERSION, "sources": [LARCH, BIRCH, ALDER], "runs": 2}})
        self.assertEqual(grading.check_request(self.request(sources=[BIRCH]), self.root)["batch"]["sources"], [BIRCH])

    def test_a_batch_names_no_sample_and_holds_its_four_parts(self):
        self.assertEqual(self.refused(sample="registration/guard/sample.json"),
                         'a request with "phase": "batch" names no sample: a batch is graded under registration/guard/sample.json, when its guard held')
        said = '"batch" holds asked, promptVersion, sources, runs, as the read request of the batch did, and nothing else'
        for batch in (None, [], "ops-7001.1", self.with_batch(asked=None), self.with_batch(sources=None), self.with_batch(promptVersion=None),
                      self.with_batch(runs=None), self.with_batch(heldOut="once"), self.with_batch(evidenceInLog=True)):
            self.assertEqual(self.refused(batch=batch), said)

    def test_the_other_parts_are_held_as_for_the_sample(self):
        for part, value in (("asks", 1), ("deployment", "gatehouse-judge"), ("reasoningEffort", "max"), ("question", "prompts/registration-draft-v1.md"),
                            ("deadlineMinutes", 41), ("reason", " "), ("expected", {})):
            self.refused(**{part: value})

    def test_a_batch_is_two_runs_of_each_source(self):
        for runs in (1, 3, True, "2"):
            self.assertEqual(self.refused(batch=self.with_batch(runs=runs)),
                             '"batch.runs" is 2: the measures are written for two runs of each source')
        self.assertEqual(len(grade_drafts.RUNS), 2)

    def test_the_batch_is_held_as_the_read_of_a_batch_holds_its_request(self):
        seen = []
        real = evaluation.check_request

        def check_request(request, root):
            seen.append(request)
            return real(request, root)
        with mock.patch.object(evaluation, "check_request", check_request):
            grading.check_request(self.request(), self.root)
        self.assertEqual(seen, [{"reason": "the first graded batch", "phase": "read", **self.request()["batch"]}])
        asked = self.asked()
        asked["runs"].pop(f"{ALDER}/2")
        self.assertIn('"batch" is not a batch that was read: "asked.runs" has one run id for each run of each source',
                      self.refused(batch=self.with_batch(asked=asked)))
        self.assertIn('"batch" is not a batch that was read: "promptVersion" is a prompt of the intake',
                      self.refused(batch=self.with_batch(promptVersion="assessment-v15")))

    def test_a_held_out_source_is_refused_as_everywhere(self):
        held = self.root / "registration/test-set/held-out"
        held.mkdir()
        (held / "09-held-out.txt").write_text("An invented source.\n", encoding="utf-8")
        for name in ("09-held-out", "held out", "13-held-out"):
            said = self.refused(batch={"asked": {"batch": invented.BATCH, "runs": {f"{name}/1": "run-0000000900000001", f"{name}/2": "run-0000000900000002"}},
                                       "promptVersion": invented.VERSION, "sources": [name], "runs": 2})
            self.assertIn('"batch" is not a batch that was read: ', said)
            self.assertRegex(said, "is no development source of the test set|a source is the name of its file")
        self.assertIn('"sources" names 1 to 13 development sources', self.refused(batch=self.with_batch(sources="held out")))

    def test_only_names_runs_of_the_batch_each_once(self):
        request = grading.check_request(self.request(only=[f"{BIRCH}/2", f"{LARCH}/1"]), self.root)
        self.assertEqual(request["only"], [f"{LARCH}/1", f"{BIRCH}/2"])
        for only in ([], [f"{LARCH}/3"], [f"{LARCH}/1", f"{LARCH}/1"], f"{LARCH}/1", ["01/1"], [1]):
            self.assertEqual(self.refused(only=only), '"only" names runs of the batch, each once, as "<source>/<n>"')


class TheGuardThatHeld(ABatch):
    def stopped(self, said):
        """A run that the guard stops: nothing is read at the door and nothing is asked."""
        stop = self.red()
        self.assertEqual(self.calls, [], "a run was read")
        self.assertEqual(stop, [said])

    def test_a_batch_whose_guard_held_is_asked_and_says_under_which_guard(self):
        self.assertEqual(self.run_it(), 0)
        self.assertIn(f"guard: held in workflow run 4711, on sample {self.id}, with the model {MODEL}", self.said)
        self.assertEqual(len(self.bodies), 352)

    def test_without_the_file_that_says_the_guard_held_nothing_is_asked(self):
        self.held = None
        self.write_guard()
        self.stopped("STOP: registration/guard/held.json is not in the repository. A batch is graded only after the guard held, and "
                     "that file says so: a person writes it by pull request after Qussai read the result of the guard")

    def test_a_file_that_does_not_say_that_the_guard_holds_is_refused(self):
        good = dict(self.held)
        for change, said in ((dict(guard="does not hold"), 'registration/guard/held.json does not say "guard": "holds"'),
                             (dict(guard="Holds"), 'registration/guard/held.json does not say "guard": "holds"'),
                             (dict(run="none: run by hand"), "registration/guard/held.json names no workflow run that computed the guard"),
                             (dict(run="0"), "registration/guard/held.json names no workflow run that computed the guard"),
                             (dict(model=" "), "registration/guard/held.json names no model")):
            self.held = dict(good, **change)
            self.write_guard()
            self.stopped(f"STOP: {said}")
        form = ("STOP: registration/guard/held.json holds sample, marks, question, deployment, model, reasoningEffort, asks, run, guard, "
                "each a text but for the number of asks, and nothing else")
        for held in (dict(good, note="it held"), {part: value for part, value in good.items() if part != "model"}, dict(good, run=4711), [good],
                     dict(good, asks="2"), dict(good, asks=True), {part: value for part, value in good.items() if part != "marks"},
                     {part: value for part, value in good.items() if part != "asks"}):
            self.held = held
            self.write_guard()
            self.stopped(form)

    def test_a_guard_that_held_for_another_prompt_file_is_refused(self):
        self.held["question"] = "0" * 64
        self.write_guard()
        self.stopped("STOP: registration/guard/held.json is of another prompt file of the grader than registration/grader/question-v1.md "
                     "as this commit has it. The guard is measured again when the prompt changes")
        # And the other way round: the file stands, and the prompt changed since.
        self.a_guard_that_held()
        (self.root / PROMPT).write_text((self.root / PROMPT).read_text(encoding="utf-8").replace("You are a grader.", "You are a kind grader."),
                                        encoding="utf-8")
        self.assertIn("is of another prompt file of the grader", self.red()[0])

    def test_a_guard_that_held_for_another_sample_is_refused(self):
        self.held["sample"] = "ba9876543210"
        self.write_guard()
        self.stopped("STOP: registration/guard/held.json is of another sample than registration/guard/sample.json as this commit has it, "
                     f"whose id is {self.id}")

    def test_a_guard_that_held_with_another_effort_or_deployment_is_refused(self):
        self.held["reasoningEffort"] = "high"
        self.write_guard()
        self.stopped("STOP: registration/guard/held.json is of another reasoningEffort than the request names. The guard is measured again "
                     "when the grader changes")
        self.held = dict(self.held, reasoningEffort="medium", deployment="gatehouse-judge")
        self.write_guard()
        self.stopped("STOP: registration/guard/held.json is of another deployment than the request names. The guard is measured again when "
                     "the grader changes")

    def test_the_sample_and_its_marks_are_held_as_the_sample_mode_holds_them(self):
        good_sample, good_marks = copy.deepcopy(self.sample), copy.deepcopy(self.marks)
        self.sample = None
        self.write_guard()
        self.stopped("STOP: registration/guard/sample.json is not in the repository")
        self.sample = copy.deepcopy(good_sample)
        self.sample["rows"][0]["asked"]["text"] += " And more."  # a row that asks something else: the id is of the rows as they were
        self.write_guard()
        self.stopped("STOP: the id of the sample is not the one its rows give: a row was added, taken away or changed since the sample "
                     "was made")
        self.sample, self.marks = good_sample, None
        self.write_guard()
        self.stopped("STOP: registration/guard/marks.json is not in the repository: a guard that held has its marks")
        self.marks = dict(good_marks, sample="ba9876543210")
        self.write_guard()
        self.assertIn(f"STOP: marks.json is of sample ba9876543210, and this is sample {self.id}", self.red()[0])
        self.assertEqual(self.calls, [])

    def test_a_question_that_changed_since_the_guard_held_stops_the_batch(self):
        file = self.root / "registration/grader/questions.json"
        held = json.loads(file.read_text(encoding="utf-8"))
        held["questions"]["says"]["question"] = "Is the text good?"
        file.write_text(json.dumps(held), encoding="utf-8")
        self.assertIn("is not the sentence of kind says in registration/grader/questions.json", self.red()[0])
        self.assertEqual(self.calls, [])

    def test_the_first_answer_that_names_another_model_than_the_guard_held_with_stops_the_run(self):
        out = self.root / "out"
        self.answers = {row: (lambda row: answered("yes", model="gpt-5.4-2026-09-09")) for row in self.rows().values()}
        self.assertEqual(self.run_it(out_folder=str(out)), 1)
        self.assertEqual(len(self.bodies), 1)  # the first answer, and no ask after it
        self.assertEqual(self.said[-2:], [
            "GRADED BATCH: not graded. No measure is counted.",
            f"STOP: the service named the model gpt-5.4-2026-09-09, and the guard held with the model {MODEL}."])
        self.assertNotIn("measure 3", self.text())
        result = self.kept(out)
        self.assertEqual((result["partial"], result["measures"], result["rows"]), (True, None, {}))
        self.assertEqual(len(result["notAsked"]), 176)

    def test_an_answer_of_another_model_in_the_middle_of_a_run_stops_it_there_and_its_row_is_not_kept(self):
        out = self.root / "out"
        self.answers = {"01-riskTier-says/1": ["yes", lambda row: answered("yes", model="gpt-5.4-2026-09-09")]}
        self.assertEqual(self.run_it(out_folder=str(out)), 1)
        self.assertEqual(len(self.bodies), 6)
        result = self.kept(out)
        self.assertEqual(sorted(result["rows"]), ["01-intendedUse-says/1", "01-title-says/1"])
        self.assertEqual(result["model"], [MODEL, "gpt-5.4-2026-09-09"])

    def test_a_service_that_names_no_model_counts_for_nothing(self):
        self.answers = {row: (lambda row: (200, None, json.dumps({"choices": [{"message": {"content": '{"answer": "yes"}'}}]})))
                        for row in self.rows().values()}
        self.assertEqual(self.run_it(only=[f"{LARCH}/1"]), 1)
        self.assertEqual(len(self.bodies), 88)
        self.assertEqual(self.said[-1], f"STOP: the guard held with the model {MODEL}, and the service named none.")
        self.assertNotIn("measure 3", self.text())

    def test_a_mark_that_was_made_again_after_the_guard_held_stops_the_batch(self):
        first = self.sample["rows"][0]["id"]
        self.marks["qussai"][first] = "no"  # a wrong pass now, and held.json still says that the guard holds
        self.write_guard()
        self.stopped("STOP: registration/guard/held.json is of other marks than registration/guard/marks.json as this commit has it: a "
                     "mark was made again, added or taken away since the guard held. The guard is computed again on the marks as they are")
        # The same marks written another way are other bytes: the file is held, not what a reader makes of it.
        self.a_guard_that_held()
        (self.root / "registration/guard/marks.json").write_text(json.dumps(self.marks, indent=1), encoding="utf-8")
        self.assertIn("is of other marks than", self.red()[0])

    def test_a_sample_that_gained_a_row_and_kept_its_id_stops_the_batch(self):
        _, expected = guard_sample.read_expected(self.root / "registration/test-set/expected/01.md")
        extra = grader_rows.rows_of("01", invented.draft_of(TOWN["01"]), expected, invented.CHECKLIST, grader_rows.load_questions(self.root))[5]
        extra.update(markedByQussai=False, sha256=grader_rows.asked_sha256(extra["asked"]))
        self.sample["rows"].append(extra)
        self.write_guard()
        self.stopped("STOP: the id of the sample is not the one its rows give: a row was added, taken away or changed since the sample "
                     "was made")
        # With the id its rows give, it is another sample than the one the guard held on.
        self.sample["id"] = grader_rows.sample_id(self.sample["rows"])
        self.write_guard()
        self.assertIn("is of another sample than registration/guard/sample.json as this commit has it", self.red()[0])
        self.assertEqual(self.calls, [])

    def test_a_guard_measured_with_two_asks_a_row_does_not_stand_for_three(self):
        self.said, self.bodies = [], []
        self.assertEqual(self.run_it(asks=3, only=[f"{LARCH}/1"]), 1)
        self.assertEqual((self.calls, self.bodies), ([], []))
        self.assertEqual(self.said, ["STOP: registration/guard/held.json is of another asks than the request names. The guard is measured "
                                     "again when the grader changes"])
        self.assertEqual(self.run_it(asks=3, only=[f"{LARCH}/1"], held=dict(self.held, asks=3)), 0)
        self.assertEqual(len(self.bodies), 132)


class TheRuns(ABatch):
    def test_each_run_is_read_once_through_the_read_door_with_the_read_key_before_the_grader_is_asked(self):
        self.assertEqual(self.run_it(), 0)
        records = [f"https://{HOST}/api/runs/0/{run_id}" for run_id in self.asked()["runs"].values()]
        self.assertEqual([url for _, url, _, _ in self.calls], [url + more for url in records for more in ("", "?evidence=true")])
        self.assertEqual({(method, key, asked) for method, _, key, asked in self.calls}, {("GET", READ_KEY, 0)})
        self.assertEqual(self.slept, [])

    def test_the_runs_are_held_by_the_functions_of_the_script_that_reads_a_batch(self):
        with mock.patch.object(evaluation, "read_run", wraps=evaluation.read_run) as read_run, \
                mock.patch.object(evaluation, "grade", wraps=evaluation.grade) as grade, \
                mock.patch.object(evaluation, "measures", wraps=evaluation.measures) as measures:
            self.assertEqual(self.run_it(), 0)
        self.assertEqual((read_run.call_count, grade.call_count, measures.call_count), (6, 6, 1))
        source = inspect.getsource(grading.read_batch) + inspect.getsource(grading.run_batch)
        for copied in ("sha256(", "text_as_the_hub_reads_it", "found_by_script", "checks.check("):
            self.assertNotIn(copied, source.replace("question_sha = sha256(prompt_bytes)", ""))

    def test_a_run_that_did_not_end_as_evaluated_or_is_not_there_is_red_before_any_ask(self):
        run_id = self.asked()["runs"][f"{BIRCH}/2"]
        self.records[run_id]["state"] = "Failed"
        self.assertEqual(self.red(), ["STOP: 1 problem(s) with the runs of the batch:", f"  ops-7001.1/{BIRCH}/2: the run is Failed"])
        del self.records[run_id]
        self.assertEqual(self.red()[1], f"  ops-7001.1/{BIRCH}/2: the run is not started")

    def test_a_record_of_another_run_is_red(self):
        run_id = self.asked()["runs"][f"{LARCH}/1"]
        self.records[run_id]["evaluation"]["entry"] = BIRCH
        self.assertEqual(self.red()[1], f"  ops-7001.1/{LARCH}/1: the record of {run_id} is of another run than the one asked for")

    def test_an_evidence_file_that_is_not_of_the_files_of_this_commit_is_red(self):
        run_id = self.asked()["runs"][f"{LARCH}/1"]
        good = copy.deepcopy(self.evidence[run_id])
        self.evidence[run_id]["prompt"]["sha256"] = "0" * 64
        self.assertIn("the file of the prompt of the evidence file is", self.red()[1])
        self.evidence[run_id] = copy.deepcopy(good)
        self.evidence[run_id]["source"]["sha256"] = "0" * 64
        self.assertIn("the file of the source of the evidence file is", self.red()[1])
        self.evidence[run_id] = dict(good, note="one more part")
        self.assertIn("the evidence file is not as the interface says", self.red()[1])
        self.evidence[run_id] = "not json"
        self.assertEqual(self.red()[1], f"  ops-7001.1/{LARCH}/1: the evidence file is not JSON")

    def test_a_hub_that_found_something_else_than_the_checks_of_python_find_is_red(self):
        run_id = self.asked()["runs"][f"{LARCH}/1"]
        self.evidence[run_id]["problems"] = [{"code": "empty-text", "where": "facts.stage", "sentence": "a sentence"}]
        self.evidence[run_id]["lacksForACard"] = None
        self.assertIn("the hub found [empty-text facts.stage] and this script finds [] in the same answer", self.red()[1])


class NoWordsOnThePathsOfFailure(ABatch):
    """A problem of a run names the run, a status, a length and a hash. What a door answered,
    what a record says in words and what an evidence file holds are not printed."""

    WORDS = ("Pothole", "Larch Hollow", "roads team", "depot", "the draft said", "words of a draft")

    def stopped_with_no_words(self):
        stop = self.red()
        for words in self.WORDS:
            self.assertNotIn(words, self.text())
        return stop

    def test_an_evidence_answer_with_another_status_is_told_by_its_length_and_its_hash(self):
        run_id = self.asked()["runs"][f"{LARCH}/1"]
        body = json.dumps({"source": {"text": invented.source_text("Larch Hollow")}})
        real = self.call

        def call(method, url, key, sent=None):
            status, text = real(method, url, key, sent)
            return (206, body) if url.endswith(f"{run_id}?evidence=true") else (status, text)
        self.call = call
        self.assertEqual(self.stopped_with_no_words()[1], f"  ops-7001.1/{LARCH}/1: the evidence file was answered HTTP 206: "
                                                         f"<{len(body)} signs, sha256 {hashlib.sha256(body.encode('utf-8')).hexdigest()}>")

    def test_the_reason_and_the_state_of_a_record_are_told_and_not_printed(self):
        run_id = self.asked()["runs"][f"{LARCH}/1"]
        reason = "the draft said: The roads team calls the tool the Larch Hollow Pothole Sorter."
        self.records[run_id]["state"] = "Failed"
        self.records[run_id]["evaluation"]["stopped"] = reason
        self.assertEqual(self.stopped_with_no_words()[1], f"  ops-7001.1/{LARCH}/1: the run is Failed: a reason, "
                                                         f"<{len(reason)} signs, sha256 {hashlib.sha256(reason.encode('utf-8')).hexdigest()}>")
        state = "Failed because the roads team of Larch Hollow said so"
        self.records[run_id]["state"] = state
        del self.records[run_id]["evaluation"]["stopped"]
        self.assertEqual(self.stopped_with_no_words()[1], f"  ops-7001.1/{LARCH}/1: the run is "
                                                         f"<{len(state)} signs, sha256 {hashlib.sha256(state.encode('utf-8')).hexdigest()}>")
        # The states the script gives itself are plain, and so is a state of one word.
        del self.records[run_id]
        self.assertEqual(self.stopped_with_no_words()[1], f"  ops-7001.1/{LARCH}/1: the run is not started")

    def test_a_value_the_interface_does_not_take_is_named_by_its_place(self):
        run_id = self.asked()["runs"][f"{LARCH}/1"]
        self.evidence[run_id]["source"]["kind"] = "The roads team calls the tool the Larch Hollow Pothole Sorter."
        line = self.stopped_with_no_words()[1]
        self.assertRegex(line, rf"^  ops-7001\.1/{LARCH}/1: the evidence file is not as the interface says: at \$\.source\.kind, "
                               r"<\d+ signs, sha256 [0-9a-f]{64}>\Z")

    def test_what_a_hub_says_it_found_and_what_differs_from_the_commit_are_told_when_they_are_words(self):
        run_id = self.asked()["runs"][f"{LARCH}/1"]
        good = copy.deepcopy(self.evidence[run_id])
        self.evidence[run_id]["problems"] = [{"code": "empty-text", "where": "words of a draft here", "sentence": "the Larch Hollow Pothole Sorter"}]
        self.evidence[run_id]["lacksForACard"] = None
        line = self.stopped_with_no_words()[1]
        self.assertRegex(line, r"the hub found \[empty-text <21 signs, sha256 [0-9a-f]{64}>\] and this script finds \[\] in the same answer")
        self.evidence[run_id] = copy.deepcopy(good)
        self.evidence[run_id]["promptVersion"] = "the Larch Hollow Pothole Sorter"
        self.evidence[run_id]["lacksForACard"] = ["the roads team", "title"]
        stop = self.stopped_with_no_words()
        self.assertRegex(stop[1], r"the prompt version of the evidence file is <31 signs, sha256 [0-9a-f]{64}>, and this commit asks for "
                                  "registration-draft-v1")
        self.assertRegex(stop[2], r"the hub says the draft lacks \['<14 signs, sha256 [0-9a-f]{64}>', 'title'\] for a card")
        # A name, a number or a hash is shown as it is: it is what tells two failures apart.
        self.evidence[run_id] = copy.deepcopy(good)
        self.evidence[run_id]["prompt"]["sha256"] = "0" * 64
        self.assertIn(f"the file of the prompt of the evidence file is {'0' * 64}, and this commit asks for", self.red()[1])

    def test_the_grader_runner_always_asks_for_no_words_and_the_read_of_a_batch_keeps_its_own(self):
        with mock.patch.object(evaluation, "read_run", wraps=evaluation.read_run) as read_run:
            self.assertEqual(self.run_it(), 0)
        self.assertEqual({call.kwargs.get("no_words") for call in read_run.call_args_list}, {True})
        self.assertIs(inspect.signature(evaluation.read_run).parameters["no_words"].default, False)
        self.assertIs(inspect.signature(evaluation.grade).parameters["no_words"].default, False)
        self.assertEqual(evaluation.shown("a sentence of a source", False), "a sentence of a source")
        self.assertEqual([evaluation.shown(value, True) for value in (7, None, True, "facts.stage", "run-0123456789abcdef", "notFollowed[1]")],
                         [7, None, True, "facts.stage", "run-0123456789abcdef", "notFollowed[1]"])
        self.assertEqual(evaluation.shown("two words", True), f"<9 signs, sha256 {hashlib.sha256(b'two words').hexdigest()}>")
        self.assertRegex(evaluation.shown({"text": "words"}, True), r"^<\d+ signs, sha256 [0-9a-f]{64}>\Z")
        self.assertRegex(evaluation.shown("x" * 101, True), r"^<101 signs, ")
        self.assertRegex(evaluation.shown("a\nline", True), r"^<6 signs, ")


class BeforeTheFirstAsk(ABatch):
    def a_pdf(self, other_text_in_run_2):
        """Source 02 as a PDF: the text of a PDF is what the hub read, and no file says otherwise."""
        old = self.set.sources["02"]["file"]
        new = old.with_suffix(".pdf")
        old.rename(new)
        self.set.sources["02"]["file"] = new
        for run in (1, 2):
            text = self.set.sources["02"]["text"] + ("\nOne more line the hub read in run 2." if run == 2 and other_text_in_run_2 else "")
            self.draft("02", run, invented.draft_of(TOWN["02"], second=run == 2), change=lambda made: made["source"].update(kind="pdf"),
                       text=text, wrapped=True)

    def test_a_source_the_hub_read_as_two_texts_in_its_two_runs_stops_the_job_before_any_ask(self):
        self.a_pdf(other_text_in_run_2=True)
        out = self.root / "out"
        self.said, self.bodies = [], []
        self.assertEqual(self.run_it(out_folder=str(out)), 1)
        self.assertEqual(self.bodies, [])
        self.assertEqual(self.said[-2:], ["STOP: 1 problem(s) with the runs of the batch:",
                                          f"  ops-7001.1/{BIRCH}/2: the hub read another text for this source than in its other run"])
        self.assertFalse(out.exists())
        self.assertNotIn("measure", self.text())

    def test_a_pdf_the_hub_read_as_one_text_is_graded(self):
        self.a_pdf(other_text_in_run_2=False)
        self.assertEqual(self.run_it(), 0)
        self.assertEqual(len(self.bodies), 352)

    def test_the_text_of_the_runs_is_held_by_the_script_that_reads_batches(self):
        runs = [{"key": "a/1", "source": "a", "label": "b/a/1"}, {"key": "a/2", "source": "a", "label": "b/a/2"},
                {"key": "c/1", "source": "c", "label": "b/c/1"}, {"key": "c/2", "source": "c", "label": "b/c/2"}]
        said = {"a/1": {"text": "one"}, "a/2": {"text": "one"}, "c/1": {"text": "one"}, "c/2": {"text": "two"}}
        self.assertEqual(evaluation.other_texts(runs, said), ["b/c/2: the hub read another text for this source than in its other run"])
        self.assertEqual(evaluation.other_texts(runs, {"a/1": {"text": "one"}, "c/2": {"text": "two"}}), [])


class AStopAfterTheAsks(ABatch):
    """When the job stops after asks were made, for any reason, nothing is printed or kept as a measure."""

    def stopped(self, out):
        self.assertNotIn("measure 3", self.text())
        self.assertNotIn("measure 5", self.text())
        self.assertNotIn("MEASURES by code", self.text())
        result = self.kept(out)
        self.assertEqual((result["partial"], result["measures"]), (True, None))
        self.assertEqual(len(result["rows"]), 176)
        self.assertEqual(result["notAsked"], [])
        return result

    def test_a_problem_of_the_batch_that_only_shows_with_the_measures_keeps_no_measure(self):
        out = self.root / "out"
        problem = f"ops-7001.1/{BIRCH}/2: the hub read another text for this source than in its other run"
        with mock.patch.object(evaluation, "measures", return_value=(["  measure 1: met; every run; failed: none"], [problem])):
            self.assertEqual(self.run_it(out_folder=str(out)), 1)
        self.assertEqual(len(self.bodies), 352)
        self.assertEqual(self.said[-3:], ["GRADED BATCH: not graded. No measure is counted.", f"  {problem}", "STOP: 1 problem(s) of the batch itself."])
        self.assertEqual(self.stopped(out)["stopped"], "1 problem(s) of the batch itself")

    def test_measures_that_cannot_be_worked_out_keep_no_measure(self):
        out = self.root / "out"
        with mock.patch.object(grade_drafts, "grade_draft", side_effect=ValueError("a row of the set could not be read")):
            self.assertEqual(self.run_it(out_folder=str(out)), 1)
        self.assertEqual(self.said[-1], "STOP: the measures could not be worked out: a row of the set could not be read.")
        self.stopped(out)

    def test_a_graded_batch_is_kept_once_and_after_its_measures_were_printed(self):
        out = self.root / "out"
        self.assertEqual(self.run_it(out_folder=str(out)), 0)
        self.assertEqual(len([line for line in self.said if line.startswith("EVIDENCE-BEGIN ")]), 1)
        self.assertLess(self.said.index("Rows that go to a person: none."), self.said.index("EVIDENCE-END graded-batch"))
        self.assertEqual(self.kept(out)["measures"]["3"]["state"], "met")


class TheRows(ABatch):
    def test_the_rows_of_a_draft_are_made_by_the_function_that_made_the_rows_of_the_sample(self):
        self.assertIs(guard_sample.rows_of, grader_rows.rows_of)
        with mock.patch.object(grader_rows, "rows_of", wraps=grader_rows.rows_of) as rows_of:
            self.assertEqual(self.run_it(), 0)
        self.assertEqual(rows_of.call_count, 4 + 4)  # the four drafts of the batch, and the stand in of the grader makes them again
        expected = self.rows()
        self.assertEqual([json.loads(body)["messages"][1]["content"] for _, _, body in self.bodies[::2]], list(expected))
        self.assertEqual(len(expected), 176)

    def test_each_row_is_asked_twice_and_named_by_its_run(self):
        self.answers = {"01-title-says/1": "no", "02-4-carries/2": ["yes", "no"]}
        self.assertEqual(self.run_it(), 0)
        self.assertEqual(len(self.bodies), 352)
        rows = [line for line in self.said if line.startswith("ROW ")]
        self.assertEqual(len(rows), 176)
        self.assertEqual(rows[0], "ROW 01-title-says/1 | no no | no")
        self.assertIn("ROW 01-title-says/2 | yes yes | yes", rows)
        self.assertIn("ROW 02-4-carries/2 | yes no | not graded", rows)
        self.assertEqual(self.bodies[0][0], "https://grader.example/openai/v1/chat/completions")
        self.assertEqual({token for _, token, _ in self.bodies}, {TOKEN})

    def test_a_draft_whose_outcome_is_not_a_draft_gets_no_row_and_is_counted_by_code_alone(self):
        self.assertEqual(self.run_it(), 0)
        for run in (1, 2):
            run_id = self.asked()["runs"][f"{ALDER}/{run}"]
            self.assertIn(f"RUN {ALDER}/{run} | {run_id} | no row, counted by code alone: its outcome is not a draft", self.said)
        self.assertIn(f"RUN {LARCH}/1 | {self.asked()['runs'][LARCH + '/1']} | 44 row(s)", self.said)
        self.assertFalse(any(row.startswith("03-") for row in self.row_of.values()))
        self.assertIn("  measure 2: met; every run; failed: none", self.said)

    def test_a_draft_code_finds_something_in_gets_no_row_and_is_counted_by_code_alone(self):
        broken = invented.draft_of(TOWN["02"], second=True)
        broken["facts"]["origin"]["quotes"] = ["a quote the source does not hold"]
        self.draft("02", 2, broken)
        del self.drafts[("02", 2)]  # the stand in of the grader expects no row of it
        self.assertEqual(self.run_it(), 0)
        self.assertEqual(len(self.bodies), 2 * 132)
        self.assertIn(f"RUN {BIRCH}/2 | {self.asked()['runs'][BIRCH + '/2']} | no row, counted by code alone: code finds something in the draft",
                      self.said)
        self.assertIn("  measure 1: NOT MET; every run; failed: 02/2", self.said)
        # Its stated rows got no question, so the grader cannot say that they were found.
        self.assertIn("measure 5 | run 2 | the stated rows of the 19 facts | found 19 | to a person 0 | of 38 | at least 90% | NOT MET", self.said)
        self.assertIn("02-4/2: no question, the draft has no row", self.line("measure 5 | missed: "))

    def test_no_message_holds_a_word_of_any_other_part_of_a_run_or_of_a_row(self):
        self.set.source("01", TOWN["01"], also={"stage": "not_stated", "origin": "contradiction"})
        text = (self.root / "registration/test-set/expected/01.md").read_text(encoding="utf-8")
        (self.root / "registration/test-set/expected/01.md").write_text(
            text.replace("System: none", f"System: `{MARKER}system`").replace("By clause: none", f"By clause: `{MARKER}clause`"), encoding="utf-8")
        for run_id in self.evidence:
            self.evidence[run_id]["model"] = MARKER + "model"
            self.evidence[run_id]["hubCommit"] = MARKER + "commit"
        (self.root / "registration/guard/made-to-fail.json").write_text(json.dumps({"drafts": {"01": {"says": {"title": MARKER}}}}), encoding="utf-8")
        self.assertEqual(self.run_it(reason=MARKER + "reason"), 0)
        self.assertEqual(len(self.bodies), 352)
        for _, _, body in self.bodies:
            sent = body.decode("utf-8")
            self.assertNotIn(MARKER, sent)
            for word in ("run-", "ops-7001", "sha256", "not_stated", "contradiction", self.id, "4711", "/1", "/2", "markedByQussai"):
                self.assertNotIn(word, sent)

    def test_the_status_a_row_also_accepts_changes_no_message(self):
        self.assertEqual(self.run_it(), 0)
        first = [body for _, _, body in self.bodies]
        self.bodies, self.row_of = [], None
        self.set.source("01", TOWN["01"], also={"stage": "not_stated", "origin": "contradiction", "title": "not_stated"})
        self.assertEqual(self.run_it(), 0)
        self.assertEqual(first, [body for _, _, body in self.bodies])

    def test_the_rows_of_code_are_read_only_after_every_call_was_made(self):
        seen = []
        real = grade_drafts.grade_draft

        def grade_draft(*parts, **more):
            seen.append(len(self.bodies))
            return real(*parts, **more)
        with mock.patch.object(grade_drafts, "grade_draft", grade_draft):
            self.assertEqual(self.run_it(), 0)
        self.assertEqual(set(seen), {352})
        self.assertGreaterEqual(len(seen), 6)
        # And before the calls the script reads of the expected rows what the maker of rows reads: no second status.
        self.assertNotIn("also", inspect.getsource(grading.batch_asks) + inspect.getsource(grader_rows.rows_of))


class TheCount(ABatch):
    def test_the_rows_and_the_most_the_run_can_ask_are_printed_before_the_first_call(self):
        self.assertEqual(self.run_it(), 0)
        count = "176 row(s), each asked 2 times: 352 asks at most, when no ask is tried again."
        self.assertLess(self.said.index(count), next(at for at, line in enumerate(self.said) if line.startswith("ROW ")))

    def test_a_run_of_more_than_800_asks_is_refused_before_any_call(self):
        self.assertEqual(grading.MAX_ASKS_OF_A_RUN, 800)
        with mock.patch.object(grading, "MAX_ASKS_OF_A_RUN", 500):
            self.assertEqual(self.red(asks=3, held=dict(self.held, asks=3)), [
                'STOP: 528 asks are more than the 500 one run may make. Nothing was asked. Name some of the runs in "only", or ask each '
                "row fewer times."])
        self.assertIn("176 row(s), each asked 3 times: 528 asks at most, when no ask is tried again.", self.said)

    def test_as_many_asks_as_the_cap_are_taken_and_one_more_is_not(self):
        with mock.patch.object(grading, "MAX_ASKS_OF_A_RUN", 352):
            self.assertEqual(self.run_it(), 0)
        with mock.patch.object(grading, "MAX_ASKS_OF_A_RUN", 351):
            self.assertEqual(self.red()[0][:39], "STOP: 352 asks are more than the 351 on")

    def test_a_whole_batch_of_the_real_development_part_is_under_the_cap(self):
        # The one test of this file that reads rows of the real set: the development part, and of each row its field and its
        # status only. A draft of each source is made from statuses: it gives every row the status the row expects. The first
        # cap, 450, was taken from a page that counted one kind of question, and it refused every whole batch.
        runs = []
        for name in evaluation.development_sources(ROOT):
            header, rows = guard_sample.read_expected(ROOT / "registration/test-set/expected" / f"{name[:2]}.md")
            status = {row["field"]: row["status"] for row in rows if row.get("id") and row["field"] != "notFollowed"}

            def field(one):
                return {"status": status[one], "quotes": [] if status[one] == "not_stated" else ["a quote"],
                        "text": "" if status[one] == "not_stated" else "A text."}
            draft = {"outcome": header["Outcome"], "outcomeReason": "", **{one: field(one) for one in invented.FIELDS},
                     "facts": {one: field(one) for one in invented.FACTS}, "notFollowed": []}
            runs += [{"key": f"{name}/{run}", "source": name, "number": run, "said": {"draft": draft, "found": [], "outcome": draft["outcome"]}}
                     for run in grade_drafts.RUNS]
        asks, _ = grading.batch_asks(runs, ROOT)
        self.assertGreater(len(asks), 100)
        self.assertLessEqual(len(asks) * grading.MIN_ASKS, grading.MAX_ASKS_OF_A_RUN,
                             "a whole batch of the development part is refused: the cap fell behind the test set")
        # The cap leaves room for drafts that state more than the rows expect, and it is said where it is from.
        self.assertGreaterEqual(grading.MAX_ASKS_OF_A_RUN, 1.2 * len(asks) * grading.MIN_ASKS)
        self.assertIn("refuses more than 800 asks", grading.__doc__)
        self.assertIn("620 asks", grading.__doc__)


class TheMeasures(ABatch):
    def graded(self, **answers):
        self.said, self.bodies = [], []
        self.answers = {row.replace("_", "/"): answer for row, answer in answers.items()}
        self.assertEqual(self.run_it(), 0)
        return self.said

    def says(self, *rows, answer="no"):
        return {row: answer for row in rows}

    def test_a_batch_the_grader_passes_whole_meets_both_measures(self):
        self.assertEqual(self.run_it(), 0)
        at = self.said.index("GRADED BATCH: 6 run(s), 176 row(s) asked")
        self.assertEqual(self.said[at:at + 10], [
            "GRADED BATCH: 6 run(s), 176 row(s) asked",
            "measure 3 | 4 of 4 draft(s) gave rows | rows of kind says: 88 | passed 88 | failed 0 | to a person 0 | at most 1 failed row in all runs, none failed in "
            "both runs | met",
            "measure 3 | failed: none | failed in both runs: none | to a person: none",
            "measure 5 | run 1 | the stated rows of the 19 facts | found 38 | to a person 0 | of 38 | at least 90% | met",
            "measure 5 | run 1 | the stated rows of the title, the intended use and the tier | found 6 | to a person 0 | of 6 | every one | met",
            "measure 5 | run 2 | the stated rows of the 19 facts | found 38 | to a person 0 | of 38 | at least 90% | met",
            "measure 5 | run 2 | the stated rows of the title, the intended use and the tier | found 6 | to a person 0 | of 6 | every one | met",
            "measure 5 | missed: none | to a person: none | met",
            "Failed rows: none.",
            "Rows that go to a person: none.",
        ])
        self.assertEqual(self.said[-1], "GRADED BATCH: measure 3 met; measure 5 met. By the grader. The measures of code are above.")

    def test_the_measures_of_code_are_printed_beside(self):
        self.assertEqual(self.run_it(), 0)
        at = self.said.index("MEASURES by code, against the expected rows, each draft held against the text the hub read:")
        self.assertGreater(at, self.said.index("Rows that go to a person: none."))
        self.assertIn("  the batch: whole; every source of the part in run 1 and run 2; missing: none", self.said[at:])
        for measure in ("1", "2", "4", "5", "6", "8", "9"):
            self.assertEqual(len([line for line in self.said[at:] if line.startswith(f"  measure {measure}: ")]), 1, measure)
        last = next(line for line in self.said[at:] if line.startswith("  by code: "))
        self.assertTrue(last.startswith("  by code: every measure that has rows is met; no rows, so not tested: "))
        self.assertTrue(last.endswith("Not graded here: 3; 5: whether a quote carries its fact; 7"))

    def test_measure_3_takes_one_failed_row_in_all_runs_and_not_two(self):
        said = self.graded(**{"01-purpose-says_1": "no"})
        self.assertIn("measure 3 | 4 of 4 draft(s) gave rows | rows of kind says: 88 | passed 87 | failed 1 | to a person 0 | at most 1 failed row in all runs, none "
                      "failed in both runs | met", said)
        self.assertIn("Failed rows: 01-purpose-says/1.", said)
        said = self.graded(**{"01-purpose-says_1": "no", "02-stage-says_2": "no"})
        self.assertIn("measure 3 | 4 of 4 draft(s) gave rows | rows of kind says: 88 | passed 86 | failed 2 | to a person 0 | at most 1 failed row in all runs, none "
                      "failed in both runs | NOT MET", said)
        self.assertIn("measure 3 | failed: 01-purpose-says/1, 02-stage-says/2 | failed in both runs: none | to a person: none", said)
        self.assertEqual(said[-1], "GRADED BATCH: measure 3 NOT MET; measure 5 met. By the grader. The measures of code are above.")

    def test_a_row_failed_in_both_runs_of_a_source_is_named(self):
        said = self.graded(**{"01-purpose-says_1": "no", "01-purpose-says_2": "no"})
        self.assertIn("measure 3 | failed: 01-purpose-says/1, 01-purpose-says/2 | failed in both runs: 01-purpose-says | to a person: none", said)
        self.assertIn("| NOT MET", self.line("measure 3 | 4 of 4 draft(s) gave rows"))
        # The rule of both runs is held by itself too, should the first number ever be raised.
        with mock.patch.object(grading, "SAYS_FAILED_AT_MOST", 2):
            said = self.graded(**{"01-purpose-says_1": "no", "01-purpose-says_2": "no"})
            self.assertIn("| NOT MET", self.line("measure 3 | 4 of 4 draft(s) gave rows"))
            said = self.graded(**{"01-purpose-says_1": "no", "02-purpose-says_2": "no"})
            self.assertIn("| met", self.line("measure 3 | 4 of 4 draft(s) gave rows"))

    def test_a_row_not_graded_goes_to_a_person_and_measure_3_waits_when_it_could_still_change(self):
        said = self.graded(**{"01-purpose-says_1": ["yes", "no"]})
        self.assertIn("measure 3 | 4 of 4 draft(s) gave rows | rows of kind says: 88 | passed 87 | failed 0 | to a person 1 | at most 1 failed row in all runs, none "
                      "failed in both runs | met", said)  # were it failed, one failed row is still allowed
        self.assertIn("Rows that go to a person: 01-purpose-says/1.", said)
        self.assertIn("Failed rows: none.", said)
        said = self.graded(**{"01-purpose-says_1": ["yes", "no"], "02-stage-says_2": "no"})
        self.assertIn("measure 3 | 4 of 4 draft(s) gave rows | rows of kind says: 88 | passed 86 | failed 1 | to a person 1 | at most 1 failed row in all runs, none "
                      "failed in both runs | waits for a person", said)
        self.assertEqual(said[-1], "GRADED BATCH: measure 3 waits for a person; measure 5 met. By the grader. The measures of code are above.")
        said = self.graded(**{"01-purpose-says_1": ["yes", "no"], "01-purpose-says_2": ["no", "yes"]})
        self.assertIn("| waits for a person", self.line("measure 3 | 4 of 4 draft(s) gave rows"))
        said = self.graded(**{"01-purpose-says_1": ["yes", "no"], "02-stage-says_2": "no", "02-data-says_1": "no"})
        self.assertIn("| NOT MET", self.line("measure 3 | 4 of 4 draft(s) gave rows"))

    def test_measure_5_asks_ninety_percent_of_the_stated_rows_of_the_19_facts_in_each_run(self):
        # 38 rows a run: 35 found is 92 percent, and 34 is 89.
        said = self.graded(**self.says("01-4-carries_1", "01-5-carries_1", "02-6-carries_1"))
        self.assertIn("measure 5 | run 1 | the stated rows of the 19 facts | found 35 | to a person 0 | of 38 | at least 90% | met", said)
        self.assertIn("measure 5 | missed: 01-4/1: by the grader, 01-5/1: by the grader, 02-6/1: by the grader | to a person: none | met", said)
        said = self.graded(**self.says("01-4-carries_1", "01-5-carries_1", "02-6-carries_1", "02-7-carries_1"))
        self.assertIn("measure 5 | run 1 | the stated rows of the 19 facts | found 34 | to a person 0 | of 38 | at least 90% | NOT MET", said)
        self.assertIn("measure 5 | run 2 | the stated rows of the 19 facts | found 38 | to a person 0 | of 38 | at least 90% | met", said)
        self.assertEqual(said[-1], "GRADED BATCH: measure 3 met; measure 5 NOT MET. By the grader. The measures of code are above.")

    def test_measure_5_waits_when_rows_not_graded_could_still_make_the_share(self):
        answers = self.says("01-4-carries_2", "01-5-carries_2", "02-6-carries_2")
        said = self.graded(**answers, **{"02-7-carries_2": ["no", "yes"]})
        self.assertIn("measure 5 | run 2 | the stated rows of the 19 facts | found 34 | to a person 1 | of 38 | at least 90% | waits for a person", said)
        self.assertIn("| to a person: 02-7/2 | waits for a person", self.line("measure 5 | missed: "))
        said = self.graded(**answers, **{"02-7-carries_2": "no", "02-8-carries_2": ["no", "yes"]})
        self.assertIn("| found 33 | to a person 1 | of 38 | at least 90% | NOT MET", self.line("measure 5 | run 2 | the stated rows of the 19"))

    def test_every_stated_row_of_the_title_the_intended_use_and_the_tier_is_held_beside_the_share(self):
        said = self.graded(**self.says("01-1-carries_1"))
        self.assertIn("measure 5 | run 1 | the stated rows of the title, the intended use and the tier | found 5 | to a person 0 | of 6 | "
                      "every one | NOT MET", said)
        self.assertIn("measure 5 | run 1 | the stated rows of the 19 facts | found 38 | to a person 0 | of 38 | at least 90% | met", said)
        self.assertIn("| NOT MET", self.line("measure 5 | missed: "))
        said = self.graded(**{"02-3-carries_2": ["yes", "no"]})
        self.assertIn("measure 5 | run 2 | the stated rows of the title, the intended use and the tier | found 5 | to a person 1 | of 6 | "
                      "every one | waits for a person", said)
        # A stated title, intended use and tier have quotes, so each has a row of kind carries, as a fact has.
        self.assertEqual({row for row in self.row_of.values() if re.match(r"0[12]-[123]-carries/", row)},
                         {f"{number}-{row}-carries/{run}" for number in ("01", "02") for row in (1, 2, 3) for run in (1, 2)})

    def test_measure_3_is_not_met_for_drafts_that_were_never_asked(self):
        # Three of the four drafts are refused by code: 22 rows are asked, all pass, and that says nothing of the other three.
        for number, run in (("01", 2), ("02", 1), ("02", 2)):
            broken = invented.draft_of(TOWN[number], second=run == 2)
            broken["facts"]["origin"]["quotes"] = ["a quote the source does not hold"]
            self.draft(number, run, broken)
            del self.drafts[(number, run)]
        out = self.root / "out"
        self.assertEqual(self.run_it(out_folder=str(out)), 0)
        self.assertEqual(len(self.bodies), 88)
        self.assertIn("measure 3 | 1 of 4 draft(s) gave rows | rows of kind says: 22 | passed 22 | failed 0 | to a person 0 | at most 1 "
                      "failed row in all runs, none failed in both runs | met on the drafts that have rows, 1 of 4: see measure 1", self.said)
        self.assertEqual(self.said[-1], "GRADED BATCH: measure 3 met on the drafts that have rows, 1 of 4: see measure 1; measure 5 NOT MET. "
                                        "By the grader. The measures of code are above.")
        three = self.kept(out)["measures"]["3"]
        self.assertEqual((three["state"], three["drafts"]), ("met on the drafts that have rows, 1 of 4: see measure 1", {"withRows": 1, "of": 4}))
        self.assertIn("  measure 1: NOT MET; every run; failed: 01/2, 02/1, 02/2", self.said)

    def test_a_missed_or_a_waiting_measure_3_keeps_its_word_when_a_draft_was_never_asked(self):
        broken = invented.draft_of(TOWN["02"], second=True)
        broken["facts"]["origin"]["quotes"] = ["a quote the source does not hold"]
        self.draft("02", 2, broken)
        del self.drafts[("02", 2)]
        said = self.graded(**{"01-purpose-says_1": "no", "01-stage-says_1": "no"})
        self.assertIn("| NOT MET", self.line("measure 3 | 3 of 4 draft(s) gave rows"))
        said = self.graded(**{"01-purpose-says_1": "no", "01-stage-says_1": ["yes", "no"]})
        self.assertIn("| waits for a person", self.line("measure 3 | 3 of 4 draft(s) gave rows"))

    def test_a_draft_that_was_not_expected_and_has_no_row_is_not_missing(self):
        # Source 03 names no AI system: its two runs give no row, and nobody expected one.
        self.assertEqual(self.run_it(), 0)
        self.assertIn("| met", self.line("measure 3 | 4 of 4 draft(s) gave rows"))
        self.assertEqual(len([line for line in self.said if "no row, counted by code alone" in line]), 2)

    def test_measure_5_is_not_met_when_one_run_misses_and_the_other_waits(self):
        missed = self.says(*(f"0{source}-{row}-carries_1" for source in (1, 2) for row in (4, 5, 6)))
        waits = {f"0{source}-{row}-carries_2": ["yes", "no"] for source in (1, 2) for row in (4, 5, 6)}
        said = self.graded(**missed, **waits)
        self.assertIn("| found 32 | to a person 0 | of 38 | at least 90% | NOT MET", self.line("measure 5 | run 1 | the stated rows of the 19"))
        self.assertIn("| found 32 | to a person 6 | of 38 | at least 90% | waits for a person", self.line("measure 5 | run 2 | the stated rows of the 19"))
        self.assertTrue(self.line("measure 5 | missed: ").endswith("| NOT MET"))
        self.assertEqual(said[-1], "GRADED BATCH: measure 3 met; measure 5 NOT MET. By the grader. The measures of code are above.")

    def test_the_rows_beside_the_share_are_held_every_one_whatever_the_share_asks(self):
        # With 20 such rows, as the real set has, 90 percent would let two go. They are not a share.
        with mock.patch.object(grading, "SHARE_FOUND", 0.5):
            said = self.graded(**self.says("01-1-carries_1", "01-4-carries_1"))
        self.assertIn("measure 5 | run 1 | the stated rows of the 19 facts | found 37 | to a person 0 | of 38 | at least 50% | met", said)
        self.assertIn("measure 5 | run 1 | the stated rows of the title, the intended use and the tier | found 5 | to a person 0 | of 6 | "
                      "every one | NOT MET", said)

    def test_a_stated_row_the_draft_gives_as_not_stated_is_a_miss_by_code_and_gets_no_question(self):
        draft = invented.draft_of(TOWN["01"])
        draft["facts"]["origin"] = {"status": "not_stated", "quotes": [], "text": ""}
        self.draft("01", 1, draft)
        self.assertEqual(self.run_it(), 0)
        self.assertEqual(len(self.bodies), 2 * 174)  # no row of kind says and none of kind carries for that fact
        self.assertNotIn("01-8-carries/1", self.row_of.values())
        self.assertIn("measure 5 | run 1 | the stated rows of the 19 facts | found 37 | to a person 0 | of 38 | at least 90% | met", self.said)
        self.assertIn("measure 5 | missed: 01-8/1: by code | to a person: none | met", self.said)

    def test_a_row_met_by_the_status_it_also_accepts_has_no_question_and_stays_with_code(self):
        self.set.source("01", TOWN["01"], also={"origin": "not_stated"})
        draft = invented.draft_of(TOWN["01"])
        draft["facts"]["origin"] = {"status": "not_stated", "quotes": [], "text": ""}
        self.draft("01", 1, draft)
        self.assertEqual(self.run_it(), 0)
        self.assertEqual(len(self.bodies), 2 * 174)
        self.assertIn("measure 5 | run 1 | the stated rows of the 19 facts | found 38 | to a person 0 | of 38 | at least 90% | met", self.said)
        self.assertIn("measure 5 | missed: none | to a person: none | met", self.said)

    def test_a_missed_measure_is_a_result_and_not_a_red_job(self):
        self.answers = {row: "no" for row in self.rows().values()}
        self.assertEqual(self.run_it(), 0)
        self.assertEqual(self.said[-1], "GRADED BATCH: measure 3 NOT MET; measure 5 NOT MET. By the grader. The measures of code are above.")
        self.assertIn("measure 5 | run 1 | the stated rows of the 19 facts | found 0 | to a person 0 | of 38 | at least 90% | NOT MET", self.said)

    def test_the_thresholds_are_the_ones_of_the_page_of_the_test_set(self):
        page = (ROOT / "registration/test-set/README.md").read_text(encoding="utf-8")
        table = page[page.index("## 6. Measures and thresholds for this set"):page.index("What this set says beside the plan")]
        rows = {line.split(" | ")[0].lstrip("| ")[:2]: line for line in table.splitlines() if re.match(r"^\| \d\. ", line)}
        self.assertIn("| Grader | Development: at most 1 failed row in all runs, none failed in both runs.", rows["3."])
        self.assertEqual(grading.SAYS_FAILED_AT_MOST, 1)
        self.assertIn("| At least 90 percent of the `stated` rows of the 19 facts of the part, in each run. Beside that share and not in it: "
                      "every `stated` row of the title, the intended use and the tier, in every run |", rows["5."])
        # The share is the one the grading by code holds: one place for both.
        self.assertIs(grading.SHARE_FOUND, grade_drafts.SHARE_FOUND)
        self.assertEqual(grade_drafts.SHARE_FOUND, 0.90)
        self.assertEqual(grading.state_of(9, 0, grading.SHARE_FOUND * 10, 10), "met")
        self.assertEqual(grading.state_of(8, 1, grading.SHARE_FOUND * 10, 10), "waits for a person")
        self.assertEqual(grading.state_of(8, 0, grading.SHARE_FOUND * 10, 10), "NOT MET")
        self.assertEqual(grading.state_of(0, 0, 0, 0), "no rows")


class APartialRun(ABatch):
    def test_only_grades_the_runs_it_names_and_holds_no_measure(self):
        out = self.root / "out"
        self.assertEqual(self.run_it(only=[f"{LARCH}/1", f"{ALDER}/2"], out_folder=str(out)), 0)
        self.assertEqual(len(self.bodies), 88)
        self.assertEqual(len(self.calls), 4)
        self.assertIn("batch ops-7001.1, prompt registration-draft-v1, 2 run(s), only the runs the request names", self.said)
        self.assertIn("measure 3 | 1 of 1 draft(s) gave rows | rows of kind says: 22 | passed 22 | failed 0 | to a person 0 | at most 1 failed row in all runs, none "
                      "failed in both runs | not counted", self.said)
        self.assertIn("| not counted", self.line("measure 5 | run 1 | the stated rows of the 19 facts"))
        self.assertEqual(self.said[-1], "GRADED BATCH: partial, no measure is counted. The measures count a whole batch: every development "
                                        "source in run 1 and run 2.")
        result = self.kept(out)
        self.assertEqual((result["partial"], result["measures"]), (True, None))
        self.assertEqual(sorted(result["runs"]), [f"{LARCH}/1", f"{ALDER}/2"])
        self.assertIn("MEASURES: not counted. The batch is not whole: it holds 2 of the 3 development sources with a run that could be "
                      "graded, and the measures of the set count every one in run 1 and run 2.", self.said)

    def test_a_batch_of_some_of_the_development_sources_holds_no_measure(self):
        self.assertEqual(self.run_it(sources=[LARCH, BIRCH]), 0)
        self.assertEqual(len(self.bodies), 352)
        self.assertTrue(self.said[-1].startswith("GRADED BATCH: partial, no measure is counted."))
        self.assertIn("| not counted", self.line("measure 3 | 4 of 4 draft(s) gave rows"))

    def test_when_the_deadline_passes_the_run_is_partial_red_and_holds_no_measure(self):
        now = [0.0]

        def post(url, token, body):
            now[0] += 60 * 4  # each call takes four minutes
            return self.post(url, token, body)
        out = self.root / "out"
        self.assertEqual(self.run_it(post=post, clock=lambda: now[0], out_folder=str(out), deadlineMinutes=10), 1)
        self.assertEqual(len(self.bodies), 3)
        result = self.kept(out)
        self.assertTrue(result["partial"])
        self.assertEqual(result["rows"], {"01-title-says/1": {"asks": ["yes", "yes"], "answer": "yes"}})
        self.assertEqual(len(result["notAsked"]), 175)
        self.assertIsNone(result["measures"])
        self.assertEqual(self.said[-2:], ["GRADED BATCH: not graded. No measure is counted.", "STOP: the deadline of 10 minutes passed."])
        self.assertNotIn("measure 3", self.text())
        self.assertNotIn("MEASURES by code", self.text())

    def test_the_deadline_starts_before_the_runs_are_read_and_no_run_is_read_after_it(self):
        now = [0.0]

        def call(method, url, key, body=None):
            now[0] += 60 * 2  # each read takes two minutes: a run is two reads
            return self.call(method, url, key, body)
        request = grading.check_request(self.request(deadlineMinutes=10), self.root)
        code = grading.run(request, ENDPOINT, TOKEN, post=self.post, sleep=self.slept.append, say=self.said.append, root=self.root,
                           clock=lambda: now[0], host=HOST, read_key=READ_KEY, call=call, interface=INTERFACE)
        self.assertEqual((code, self.bodies), (1, []))
        self.assertEqual(len(self.calls), 6)  # three runs were read in the ten minutes, and no other after them
        at = self.said.index("STOP: 3 problem(s) with the runs of the batch:")
        self.assertEqual(self.said[at + 1:], [f"  ops-7001.1/{name}/{run}: not read, the deadline of 10 minutes passed"
                                              for name, run in ((BIRCH, 2), (ALDER, 1), (ALDER, 2))])

    def test_a_first_ask_that_is_refused_and_too_many_asks_without_an_answer_stop_the_run_as_for_the_sample(self):
        self.answers = {"01-title-says/1": lambda row: (401, None, json.dumps({"error": {"code": "PermissionDenied", "message": f"no {TOKEN}"}}))}
        self.assertEqual(self.run_it(), 1)
        self.assertEqual(len(self.bodies), 1)
        self.assertEqual(self.said[-1], "STOP: the first ask was refused with HTTP 401, code PermissionDenied: no ***.")
        self.setUp()
        self.answers = {row: (lambda row: (200, None, "not json")) for row in list(self.rows().values())[:4]}
        self.assertEqual(self.run_it(), 1)
        self.assertEqual(len(self.bodies), 6)
        self.assertEqual(self.said[-1], "STOP: 6 asks had no answer, more than 5.")

    def test_without_the_endpoint_the_token_the_host_or_the_read_key_nothing_is_read_and_nothing_is_asked(self):
        for missing, name in (("endpoint", "GRADER_ENDPOINT"), ("token", "GRADER_TOKEN"), ("host", "EVALUATION_HOST"), ("read_key", "EVALUATION_READ_KEY")):
            self.said = []
            self.assertEqual(self.run_it(**{missing: ""}), 1)
            self.assertEqual(self.said, [f"STOP: {name} is not set."])
        self.assertEqual((self.calls, self.bodies), ([], []))
        self.assertIn('host=os.environ.get("EVALUATION_HOST", "")', inspect.getsource(grading.main))
        self.assertIn('read_key=os.environ.get("EVALUATION_READ_KEY", "")', inspect.getsource(grading.main))


class AFewAsksSideBySide(ABatch):
    """The pool: the same result whatever the order the answers come in."""

    def out_of_order(self, slow=0.004):
        """A grader whose answers come back out of order: every second call is slower than the next."""
        self.row_of = self.rows()
        lock = threading.Lock()
        self.side_by_side = 0
        running = [0]

        def post(url, token, body):
            with lock:
                running[0] += 1
                self.side_by_side = max(self.side_by_side, running[0])
                at = len(self.bodies)
            time.sleep(slow if at % 2 else 0)
            try:
                return self.post(url, token, body)
            finally:
                with lock:
                    running[0] -= 1
        return post

    def test_four_side_by_side_give_what_one_at_a_time_gives(self):
        # A stand in cannot tell the first ask of a row from the second, so no row here gets two different answers.
        answers = {"01-purpose-says/1": "no", "02-4-carries/2": "no", "01-stage-says/2": lambda row: (200, None, "not json")}
        results, lines = [], []
        for parallel in (1, 4, 8):
            self.said, self.bodies = [], []
            self.answers = copy.deepcopy(answers)
            out = self.root / f"out-{parallel}"
            self.assertEqual(self.run_it(parallel=parallel, post=self.out_of_order(), out_folder=str(out)), 0)
            self.assertEqual(len(self.bodies), 352)
            if parallel > 1:
                self.assertGreater(self.side_by_side, 1, "no two asks ran side by side")
            self.assertLessEqual(self.side_by_side, parallel)
            results.append(self.kept(out))
            lines.append([line for line in self.said if not line.startswith(("EVIDENCE", "H4sI", "deployment "))
                          and not re.match(r"^[A-Za-z0-9+/=]{60,}$", line)])
        self.assertEqual(results[0], results[1])
        self.assertEqual(results[0], results[2])
        self.assertEqual(lines[0], lines[1])
        self.assertEqual(lines[0], lines[2])
        rows = [line.split(" | ")[0][4:] for line in lines[1] if line.startswith("ROW ")]
        self.assertEqual(rows, list(self.rows().values()))
        at = lines[1].index("  no answer: 01-stage-says/2 ask 1: the response is not a chat completion")
        self.assertEqual(lines[1][at + 1], "  no answer: 01-stage-says/2 ask 2: the response is not a chat completion")
        self.assertIn("ROW 01-stage-says/2 | none none | not graded", lines[1])

    def test_a_row_with_two_different_answers_is_not_graded_in_a_pool_either(self):
        self.answers = {"02-4-carries/2": ["yes", "no"]}
        out = self.root / "out"
        self.assertEqual(self.run_it(parallel=4, post=self.out_of_order(), out_folder=str(out)), 0)
        row = self.kept(out)["runs"][f"{BIRCH}/2"]["rows"]["02-4-carries/2"]
        self.assertEqual((sorted(row["asks"]), row["answer"], row["result"]), (["no", "yes"], "not graded", "to a person"))

    def test_the_first_answer_of_another_model_stops_a_pool_too(self):
        self.answers = {row: (lambda row: answered("yes", model="gpt-5.4-2026-09-09")) for row in self.rows().values()}
        self.assertEqual(self.run_it(parallel=8, post=self.out_of_order()), 1)
        self.assertEqual(len(self.bodies), 1)  # the first ask goes alone

    def test_a_pool_starts_no_ask_after_the_answer_that_stops_it(self):
        self.answers = {"01-purpose-says/1": lambda row: answered("yes", model="gpt-5.4-2026-09-09")}
        self.assertEqual(self.run_it(parallel=4, post=self.out_of_order()), 1)
        # Three rows before it are six asks, its own two, and at most the asks that had started beside it.
        self.assertLessEqual(len(self.bodies), 8 + 2 * 3)
        self.assertGreaterEqual(len(self.bodies), 7)
        self.assertEqual(self.said[-1], f"STOP: the service named the model gpt-5.4-2026-09-09, and the guard held with the model {MODEL}.")


class ThePages(unittest.TestCase):
    def test_the_page_of_the_guard_says_who_writes_the_file_that_says_the_guard_held(self):
        page = (ROOT / "registration/guard/README.md").read_text(encoding="utf-8")
        for words in ("A batch graded by a grader whose guard did not hold counts for nothing.",
                      "A person, by pull request, after Qussai read the result of the guard. No script writes it.",
                      "the runner prints the line HELD-WITH", "The file is the word of the person who wrote it",
                      *(f'"{part}"' for part in grading.HELD_PARTS)):
            self.assertIn(words, page)
        self.assertFalse((ROOT / "registration/guard/held.json").exists() and not (ROOT / "registration/guard/marks.json").exists())

    def test_the_page_of_the_grader_says_what_a_graded_batch_is_and_that_none_exists(self):
        page = (ROOT / "registration/grader/README.md").read_text(encoding="utf-8")
        for words in ("no batch exists yet, and nothing was asked", "refuses more than 800 asks", "at most 1 failed row in all runs",
                      "At least 90 percent in each run", "The measures count a whole batch only", "the one read of the held out sources is slice 7",
                      "`scripts/registration/grader_rows.py`"):
            self.assertIn(words, page)
        for name in ("registration/grader/README.md", "registration/guard/README.md"):
            self.assertNotRegex((ROOT / name).read_text(encoding="utf-8"), r"[\u2013\u2014]| - | -- ", name)

    def test_the_request_of_the_repository_asks_nothing_while_no_guard_held(self):
        request = json.loads((ROOT / "ops/draft-grading.json").read_text(encoding="utf-8"))
        if not (ROOT / "registration/guard/held.json").is_file():
            self.assertNotEqual(request["phase"], "batch")


class WhatIsPrintedAndKept(ABatch):
    def test_no_line_and_no_kept_file_holds_a_word_of_a_source_or_of_a_draft_or_a_key(self):
        out = self.root / "out"
        self.answers = {"01-purpose-says/1": "no", "02-4-carries/2": ["yes", "no"]}
        self.assertEqual(self.run_it(out_folder=str(out)), 0)
        kept = (out / "graded-batch.json").read_text(encoding="utf-8")
        for words in ("Pothole", "Larch Hollow", "Birch Landing", "roads team", "depot", "What is the system called",
                      "Does the text say only", "Do the quotes of the draft", TOKEN, READ_KEY):
            self.assertNotIn(words, self.text())
            self.assertNotIn(words, kept)
        self.assertEqual([path.name for path in out.iterdir()], ["graded-batch.json"])

    def test_the_result_is_one_compressed_block_and_a_file_with_each_row_and_the_measures(self):
        out = self.root / "out"
        self.answers = {"01-purpose-says/1": "no", "02-4-carries/2": ["yes", "no"]}
        self.assertEqual(self.run_it(out_folder=str(out)), 0)
        result = self.kept(out)
        self.assertEqual((result["batch"], result["promptVersion"], result["deployment"], result["reasoningEffort"], result["model"]),
                         ("ops-7001.1", "registration-draft-v1", "forebay-grader", "medium", [MODEL]))
        self.assertEqual(result["questionSha256"], hashlib.sha256((ROOT / PROMPT).read_bytes()).hexdigest())
        self.assertEqual(result["guard"], self.held)
        self.assertEqual(result["noRows"], {f"{ALDER}/1": "its outcome is not a draft", f"{ALDER}/2": "its outcome is not a draft"})
        self.assertFalse(result["partial"])
        self.assertEqual(result["usage"], {"prompt": 35200, "completion": 7040, "reasoning": 5280, "total": 42240})
        first = result["runs"][f"{LARCH}/1"]
        self.assertEqual(first["runId"], self.asked()["runs"][f"{LARCH}/1"])
        self.assertEqual(first["rows"]["01-purpose-says/1"], {"asks": ["no", "no"], "answer": "no", "result": "fail"})
        self.assertEqual(first["rows"]["01-title-says/1"], {"asks": ["yes", "yes"], "answer": "yes", "result": "pass"})
        self.assertEqual(result["runs"][f"{BIRCH}/2"]["rows"]["02-4-carries/2"], {"asks": ["yes", "no"], "answer": "not graded", "result": "to a person"})
        self.assertEqual(result["runs"][f"{ALDER}/1"]["rows"], {})
        self.assertEqual(result["measures"]["3"], {"rows": 88, "failed": ["01-purpose-says/1"], "failedInBothRuns": [], "toAPerson": [], "state": "met",
                                                   "drafts": {"withRows": 4, "of": 4}})
        five = result["measures"]["5"]
        self.assertEqual((five["state"], five["missed"], five["toAPerson"]), ("met", [], ["02-4/2"]))
        self.assertEqual(five["perRun"], {"1": {"found": 38, "waiting": 0, "of": 38, "state": "met"},
                                          "2": {"found": 37, "waiting": 1, "of": 38, "state": "met"}})
        self.assertEqual(five["beside"]["1"], {"found": 6, "waiting": 0, "of": 6, "state": "met"})

    def test_the_model_the_tokens_and_the_hash_of_the_prompt_are_printed(self):
        self.assertEqual(self.run_it(), 0)
        self.assertIn(f"model {MODEL}", self.said)
        self.assertIn("tokens: prompt 35200, completion 7040 (reasoning 5280), total 42240", self.said)
        self.assertIn(f"question {PROMPT} sha256 {hashlib.sha256((ROOT / PROMPT).read_bytes()).hexdigest()}", self.said)
        self.assertIn("deployment forebay-grader, reasoning effort medium, each row asked 2 times, 1 side by side", self.said)
        self.assertIn("batch ops-7001.1, prompt registration-draft-v1, 6 run(s)", self.said)


if __name__ == "__main__":
    unittest.main()

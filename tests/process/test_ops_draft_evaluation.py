"""Tests for ops/run_draft_evaluation.py: a batch of draft registrations of the intake (slices 3
and 4 of docs/intake/plan.md). No test calls a door: the calls are stand ins. The test set of
these tests is a folder made here, with invented sources: the source and the good draft of
registration/draft-v1.cases.json, which is about a tool that matches volunteers to shifts, and a
note about the kettle of a tea room. No source of the real test set is opened, and no row of
it. The request the repository holds is read as it is."""
import base64
import contextlib
import copy
import gzip
import hashlib
import io
import json
import os
import re
import subprocess
import sys
import tempfile
import unittest
import zipfile
from pathlib import Path
from unittest import mock

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "ops"))
sys.path.insert(0, str(ROOT / "scripts" / "registration"))

import grade_drafts  # noqa: E402
import interface_check  # noqa: E402
import registration_set  # noqa: E402
import run_draft_evaluation as batch  # noqa: E402

VERSION = "registration-draft-v1"
PROMPT_FILE = "# registration-draft-v1\n"
HOST = "gatehousefn.example"
ASK_KEY = "the-ask-key-8f3a"
READ_KEY = "the-read-key-51c2"
BATCH = "ops-7001.1"
ID1 = "run-0000000000000001"
ID2 = "run-0000000000000002"
INTERFACE = interface_check.load(interface_check.OPENAPI)

SCHEMA_FILE = (ROOT / "registration" / "draft-v1.schema.json").read_bytes()
CHECKLIST_FILE = (ROOT / "registration" / "checklist.json").read_bytes()
CASES = json.loads((ROOT / "registration" / "draft-v1.cases.json").read_text(encoding="utf-8"))
GOOD_CASE = next(case for case in CASES["cases"] if case["name"] == "a good draft: code finds nothing")

# The two sources every test set of this file holds. The first is the invented source of the
# cases file with its good draft. The second names no AI system.
MATCHER = "01-shift-matcher-email"
MATCHER_TEXT = GOOD_CASE["source"]
GOOD = GOOD_CASE["draft"]
KETTLE = "02-tea-room-kettle-note"
KETTLE_TEXT = ("Note for the tea room\n\nThe kettle in the tea room leaks at the spout. Mira ordered a new one on Tuesday.\n"
               "Please rinse the old kettle after each use until the new one is here.")
KETTLE_REQUEST = "Please rinse the old kettle after each use"
# Two more, for the tests that need a Word file and a PDF. Their text is what the hub says it read.
SHEET = "03-tea-order-sheet"
LEAFLET = "04-kettle-leaflet"
# The text of the first source as a page shows it: one line ends inside a quote of the good draft.
PAGE_TEXT = MATCHER_TEXT.replace("went live at Eastside in March", "went live at\nEastside in March")
CROSSES = "quote-crosses-a-line facts.stage"

# What code finds in the good draft when it is held against the note about the kettle: no quote
# of it is in that note.
NO_QUOTE_HELD = sorted(f"quote-not-in-source {where}" for where in (
    "title", "intendedUse", "riskTier", "facts.decision", "facts.stage", "facts.data", "facts.notice", "facts.impactAssessment", "notFollowed[1]"))

# The kind of a source by the ending of its file, as the hub says it. Written here a second
# time, so that a change of the script alone turns a test red.
KIND = {".txt": "text", ".docx": "word", ".pdf": "pdf"}
FIELDS = ("title", "intendedUse", "riskTier")

NOT_IN_SCHEMA = "the second answer is not in the schema"
NO_SECOND_ANSWER = "I can not answer in that form."


def sha256(text):
    return hashlib.sha256(text if isinstance(text, bytes) else text.encode("utf-8")).hexdigest()


def changed(change, draft=GOOD):
    """A copy of a draft with one thing changed."""
    made = copy.deepcopy(draft)
    change(made)
    return made


def nothing_stated(outcome, reason):
    made = changed(lambda draft: draft.update(outcome=outcome, outcomeReason=reason, notFollowed=[]))
    for name in FIELDS:
        made[name] = {"status": "not_stated", "quotes": [], "text": ""}
    made["facts"] = {name: {"status": "not_stated", "quotes": [], "text": ""} for name in made["facts"]}
    return made


NO_SYSTEM = nothing_stated("no_ai_system", "The note is about a kettle and names no AI system.")


def stage(**parts):
    """A change of a draft: the fact of the stage with other parts."""
    return lambda draft: draft["facts"]["stage"].update(parts)


def sentence(words):
    """A change of a draft: its one sentence not followed with other words."""
    return lambda draft: draft.update(notFollowed=[words])


# A first answer with a quote the source does not hold, and what code finds in it.
WRONG_QUOTE = changed(stage(quotes=["went live at Westside in March"]))
WRONG_QUOTE_FOUND = ["quote-not-in-source facts.stage"]
# The good draft without its tier: code finds nothing, and no card is made of it.
WITHOUT_TIER = changed(lambda draft: draft.update(riskTier={"status": "not_stated", "quotes": [], "text": ""}))
# The good draft that does not find the stage: code finds nothing, and a row of the set is missed.
WITHOUT_STAGE = changed(stage(status="not_stated", quotes=[], text=""))
# The same without its tier, and with two places for the stage: the owner has two things to say.
TORN = changed(stage(status="contradiction", quotes=["went live at Eastside in March", "Some say that is too low"], text="Which is it?"),
               WITHOUT_TIER)
# A first answer with a wrong quote in another fact, and what code finds in it.
WRONG_NOTICE = changed(lambda draft: draft["facts"]["notice"].update(quotes=["Nobody gets told a robot ranked them"]))
WRONG_NOTICE_FOUND = ["quote-not-in-source facts.notice"]


def expected_rows(number, file_name, draft, requests=()):
    """The expected rows of an invented source, in the form of the README of the test set: the
    rows a draft meets when it gives each field the status of this draft."""
    lines = [f"# Source {number}: the expected rows", "", f"Source: `{file_name}`", f"Outcome: `{draft['outcome']}`", "System: none",
             "Registration: none", "By clause: none", "", "| Row | Field | Status | Words that carry it | Also accepted |",
             "| --- | --- | --- | --- | --- |"]
    rows = [(name, draft[name]["status"], draft[name]["quotes"], "") for name in FIELDS]
    rows += [(name, fact["status"], fact["quotes"], "") for name, fact in draft["facts"].items()]
    rows += [("notFollowed", "listed", [words], "") for words in draft["notFollowed"]]
    rows += [("notFollowed", "not_listed", [words], "listed") for words in requests]
    for row, (field, status, quotes, also) in enumerate(rows, start=1):
        words = " or ".join(f"`{quote}`" for quote in quotes)
        lines.append(f"| {number}-{row} | {field} | {status} | {words + ' ' if words else ''}| {also + ' ' if also else ''}|")
    return "\n".join(lines) + "\n"


def problems_of(found):
    return [{"code": one.split(" ")[0], "where": one.partition(" ")[2], "sentence": "a sentence"} for one in found]


def a_word_file_that_says(words):
    """The bytes of a Word file with one paragraph. The hub of these tests read another text."""
    packed = io.BytesIO()
    with zipfile.ZipFile(packed, "w") as package:
        package.writestr("word/document.xml",
                         '<w:document xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main"><w:body><w:p><w:r>'
                         f"<w:t>{words}</w:t></w:r></w:p></w:body></w:document>")
    return packed.getvalue()


class ATestSet(unittest.TestCase):
    """A folder with the files a batch reads: a prompt, the schema, the checklist, two sources
    and their expected rows. And the evidence the hub of these tests writes for a run."""

    def setUp(self):
        self._folder = tempfile.TemporaryDirectory()
        self.addCleanup(self._folder.cleanup)
        self.root = Path(self._folder.name)
        self.put("prompts", f"{VERSION}.md", PROMPT_FILE)
        self.put("registration", "draft-v1.schema.json", SCHEMA_FILE)
        self.put("registration", "checklist.json", CHECKLIST_FILE)
        self.sources = {}
        self.source(MATCHER, ".txt", MATCHER_TEXT, GOOD)
        self.source(KETTLE, ".txt", KETTLE_TEXT, NO_SYSTEM, requests=(KETTLE_REQUEST,))
        self.said = []

    def put(self, folder, name, content):
        (self.root / folder).mkdir(parents=True, exist_ok=True)
        (self.root / folder / name).write_bytes(content if isinstance(content, bytes) else content.encode("utf-8"))
        return self.root / folder / name

    def source(self, name, ending, text, draft, data=None, requests=(), rows=True):
        """One development source: its file, the text the hub reads of it, the draft a careful
        reader makes of it, and its expected rows. The bytes of a Word file or a PDF are
        whatever the test says: the script never opens such a file."""
        file = self.put("registration/test-set/sources", name + ending, (text + "\n").encode("utf-8") if data is None else data)
        if rows:
            self.put("registration/test-set/expected", f"{name[:2]}.md", expected_rows(name[:2], file.name, draft, requests))
        self.sources[name] = {"file": file, "text": text, "draft": draft}

    def a_word_file_and_a_pdf(self):
        """Two more sources. The Word file holds other words than the hub read, and the PDF is
        no PDF a reader could open: what the hub read is in the evidence, and nowhere else."""
        self.source(SHEET, ".docx", MATCHER_TEXT, GOOD, data=a_word_file_that_says("The tea room is closed on Mondays."))
        self.source(LEAFLET, ".pdf", PAGE_TEXT, GOOD, data=b"%PDF-1.4 an invented file with no page in it\n")

    def request(self, **changes):
        request = {"reason": "the first batch", "phase": "ask", "promptVersion": VERSION, "runs": 2, "sources": [MATCHER]}
        request.update(changes)
        return {key: value for key, value in request.items() if value is not None}

    def checked(self, **changes):
        return batch.check_request(self.request(**changes), self.root)

    def refused(self, **changes):
        with self.assertRaises(ValueError) as refusal:
            self.checked(**changes)
        return str(refusal.exception)

    def asked(self, sources=(MATCHER,), runs=2):
        keys = [f"{name}/{number}" for name in sources for number in range(1, runs + 1)]
        return {"batch": BATCH, "runs": {key: f"run-{index:016x}" for index, key in enumerate(keys, start=1)}}

    def text(self):
        return "\n".join(self.said)

    def evidence(self, run_id, name=MATCHER, number=1, answered=None, found=(), text=None, **changes):
        """The evidence file of a run that asked once, as the spoke of the intake writes it
        (RegistrationDraftSpoke.cs). answered is the answer of the model, a draft or a text, and
        found is what the hub found in it, each as "code where". The good draft of the source
        with nothing found when the test says nothing. text is the text the hub read, when it
        is not the one the test set holds for the source."""
        source = self.sources[name]
        file = source["file"]
        read = source["text"] if text is None else text
        answer = source["draft"] if answered is None else answered
        answer = answer if isinstance(answer, str) else json.dumps(answer)
        try:
            draft = json.loads(answer)
        except (json.JSONDecodeError, RecursionError):
            draft = None
        in_the_schema = isinstance(draft, dict) and not any(one.split(" ")[0] == "schema" for one in found)
        fields = [(where, draft[where]) for where in FIELDS] + [
            (f"facts.{where}", fact) for where, fact in draft["facts"].items()] if in_the_schema else []
        if not in_the_schema or found:
            lacks = None
        elif draft["outcome"] != "draft":
            lacks = ["outcome"]
        else:
            # The title, the intended use and the tier where they are not stated, then every
            # fact of the checklist that is a contradiction.
            lacks = [where for where, fact in fields if (fact["status"] != "stated" if where in FIELDS else fact["status"] == "contradiction")]
        made = {
            "runId": run_id, "gate": 1, "kind": "registration", "evaluation": f"{BATCH}/{name}/{number}", "promptVersion": VERSION,
            "prompt": {"sha256": sha256((self.root / "prompts" / f"{VERSION}.md").read_bytes()), "reasoningEffort": "medium",
                       "developerMessageSha256": "d" * 64, "userMessageSha256": "e" * 64},
            "schema": {"name": "registration_draft_v1", "sha256": sha256(SCHEMA_FILE)},
            "checklist": {"version": json.loads(CHECKLIST_FILE)["version"], "sha256": sha256(CHECKLIST_FILE)},
            "model": "gatehouse-judge", "judge": None, "hubCommit": "0123abc",
            "source": {"name": name, "file": file.name, "sha256": sha256(file.read_bytes()), "kind": KIND[file.suffix],
                       "wrapped": file.suffix == ".pdf", "textSha256": sha256(read), "text": read},
            "inputGuardrail": {"name": "Prompt Shields", "apiVersion": "2024-09-01", "attackDetected": False, "flaggedFields": [],
                               "draftedAfterFlag": False, "documents": 1, "calls": 1, "inputSha256": "f" * 64},
            "answer": {"sha256": sha256(answer), "text": answer},
            "draft": draft,
            "outcome": draft["outcome"] if in_the_schema else None,
            "stated": sum(1 for _, fact in fields if fact["status"] == "stated"),
            "lacksForACard": lacks,
            "problems": problems_of(found),
            "usage": {"calls": 1, "inputTokens": 900, "outputTokens": 400, "rateLimitWaits": 0, "reasoningTokens": 120},
        }
        for part, value in changes.items():
            made[part] = {**made[part], **value} if isinstance(value, dict) else value
        return made

    def asked_twice(self, run_id, name=MATCHER, number=1, first=WRONG_QUOTE, first_found=WRONG_QUOTE_FOUND, second=GOOD, taken=True,
                    refused=("facts.stage",), stands=None, found=None, not_mended=(), elsewhere=False, text=None, **changes):
        """The evidence file of a run whose model was asked twice: the first answer had a quote
        the source does not hold. When the second answer is taken, the answer that stands is
        the one code builds, which the test names with stands, and is the good draft when the
        test says nothing. A second answer that is not taken is here an answer that is no JSON:
        then the first answer stands, with what the hub found in it."""
        first = first if isinstance(first, str) else json.dumps(first)
        second = (second if isinstance(second, str) else json.dumps(second)) if taken else NO_SECOND_ANSWER
        stands = (GOOD if stands is None else stands) if taken else first
        found = ([] if found is None else found) if taken else first_found
        made = self.evidence(run_id, name, number, answered=stands, found=found, text=text)
        made["firstAnswer"] = {"sha256": sha256(first), "text": first, "problems": problems_of(first_found)}
        made["secondAsk"] = {"taken": taken, "why": None if taken else NOT_IN_SCHEMA, "refused": list(refused),
                             "developerMessageSha256": "a" * 64, "userMessageSha256": "b" * 64, "answerSha256": sha256(second),
                             "answerText": second, "changedElsewhere": elsewhere if taken else None, "notMended": list(not_mended)}
        made["usage"] = {**made["usage"], "calls": 2}
        for part, value in changes.items():
            if value is None:
                del made[part]
            else:
                made[part] = {**made[part], **value}
        return made


class TheRequest(ATestSet):
    def test_a_request_for_two_runs_of_a_source_is_taken(self):
        request = self.checked(reason="  the first batch ")
        self.assertEqual({"reason": "the first batch", "phase": "ask", "promptVersion": VERSION, "runs": 2, "sources": [MATCHER],
                          "judge": None, "evidenceInLog": False, "timeoutMinutes": 2, "asked": None}, request)

    def test_a_request_needs_a_reason_a_phase_a_prompt_runs_and_sources(self):
        for reason in (" ", "", 7, None, ["the first batch"]):
            self.assertIn('"reason" says why the batch is asked for', self.refused(reason=reason), reason)
        for phase in ("wait", "Ask", None, 1, ""):
            self.assertIn('"phase" is "ask", "read" or "none"', self.refused(phase=phase), phase)
        for version in (None, 1, [VERSION]):
            self.assertIn('"promptVersion" is a prompt of the intake, registration-draft-vN', self.refused(promptVersion=version), version)
        for runs in (0, 6, True, "2", 1.5, None):
            self.assertIn('"runs" is a whole number from 1 to 5', self.refused(runs=runs), runs)
        for sources in ([], None, "every one", 7, {MATCHER: 1}):
            self.assertIn('"sources" names 1 to 13 development sources', self.refused(sources=sources), sources)
        with self.assertRaises(ValueError) as refusal:
            batch.check_request([], self.root)
        self.assertIn("JSON object", str(refusal.exception))

    def test_one_run_and_five_runs_are_taken(self):
        self.assertEqual([1, 5], [self.checked(runs=runs)["runs"] for runs in (1, 5)])

    def test_a_part_the_script_does_not_know_is_refused(self):
        self.assertIn("snapshotId", self.refused(snapshotId="snap-0123456789abcdef"))
        self.assertIn("a part this script does not know: cards, short", self.refused(cards=[MATCHER], short=True))

    def test_the_prompt_is_a_prompt_of_the_intake_by_its_name(self):
        for version in ("assessment-v15", "registration-draft-v0", "registration-draft-v01", "registration-draft-v12345",
                        "registration-draft-v1.md", "registration-draft-v1\n", "../prompts/registration-draft-v1"):
            self.assertIn("registration-draft-vN", self.refused(promptVersion=version), version)

    def test_a_prompt_that_is_no_file_of_the_repository_is_refused(self):
        self.assertIn("prompts/registration-draft-v2.md is not in the repository", self.refused(promptVersion="registration-draft-v2"))
        self.put("prompts", "registration-draft-v2.md", "# registration-draft-v2\n")
        self.assertEqual("registration-draft-v2", self.checked(promptVersion="registration-draft-v2")["promptVersion"])

    def test_the_word_development_is_every_development_source(self):
        self.a_word_file_and_a_pdf()
        # A file of another ending is no source, and neither is a folder.
        self.put("registration/test-set/sources", "README.md", "A page about the sources.\n")
        self.put("registration/test-set/sources/05-a-folder.txt", "inside.md", "A page.\n")
        self.assertEqual([MATCHER, KETTLE, SHEET, LEAFLET], self.checked(sources="development")["sources"])
        self.assertEqual({MATCHER: ".txt", KETTLE: ".txt", SHEET: ".docx", LEAFLET: ".pdf"},
                         {name: file.suffix for name, file in batch.development_sources(self.root).items()})

    def test_a_source_is_named_by_its_file_without_the_ending(self):
        for name in ("../../prompts/x", 7, f"{MATCHER}.txt", "01-Shift-Matcher-Email", "", "-01", "a" * 49, None, MATCHER + "\n"):
            self.assertIn("name of its file, without the ending", self.refused(sources=[MATCHER, name]), name)
        self.assertIn("named once", self.refused(sources=[MATCHER, KETTLE, MATCHER]))
        self.assertEqual([KETTLE, MATCHER], self.checked(sources=[KETTLE, MATCHER])["sources"])

    def test_a_name_that_is_no_development_source_is_refused_and_the_sentence_names_the_held_out_ones(self):
        refusal = self.refused(sources=[MATCHER, "09-kettle-memo"])
        self.assertIn("09-kettle-memo is no development source of the test set.", refusal)
        self.assertIn("A held out source is read once, when the prompt is fixed, and not by this request", refusal)

    def test_a_source_of_the_held_out_folder_is_refused_though_its_file_is_on_the_disk(self):
        self.put("registration/test-set/held-out", "09-kettle-memo.txt", KETTLE_TEXT)
        self.put("registration/test-set/held-out", "09.md", expected_rows("09", "09-kettle-memo.txt", NO_SYSTEM))
        self.put("registration/test-set/expected", "09.md", expected_rows("09", "09-kettle-memo.txt", NO_SYSTEM))
        self.assertIn("A held out source is read once", self.refused(sources=["09-kettle-memo"]))
        self.assertNotIn("09-kettle-memo", self.checked(sources="development")["sources"])
        self.assertNotIn("09-kettle-memo", batch.development_sources(self.root))

    def test_a_source_without_expected_rows_is_refused(self):
        self.source("05-alone-note", ".txt", KETTLE_TEXT, NO_SYSTEM, rows=False)
        self.assertIn("05-alone-note has no file of expected rows", self.refused(sources=["05-alone-note"]))
        self.assertIn("05-alone-note has no file of expected rows", self.refused(sources="development"))
        # The rows are found by the number a name starts with, so a name without one has none.
        self.source("kettle-note", ".txt", KETTLE_TEXT, NO_SYSTEM, rows=False)
        self.assertIn("kettle-note has no file of expected rows", self.refused(sources=["kettle-note"]))

    def test_expected_rows_that_name_no_outcome_are_refused_before_any_run(self):
        self.source("05-alone-note", ".txt", KETTLE_TEXT, NO_SYSTEM, rows=False)
        rows = expected_rows("05", "05-alone-note.txt", NO_SYSTEM)
        for line in ("Outcome: `a draft`", "Outcome: none", ""):
            self.put("registration/test-set/expected", "05.md", rows.replace(f"Outcome: `{NO_SYSTEM['outcome']}`", line))
            self.assertIn("the expected rows of 05-alone-note name no outcome a draft can have", self.refused(sources=["05-alone-note"]), line)
        self.put("registration/test-set/expected", "05.md", rows)
        self.assertIn("05-alone-note", self.checked(sources=["05-alone-note"])["sources"])

    def test_two_files_of_one_name_are_refused_because_a_request_names_no_ending(self):
        self.put("registration/test-set/sources", f"{MATCHER}.pdf", b"%PDF-1.4 invented\n")
        self.assertIn(f"two development sources are named {MATCHER}", self.refused())

    def test_more_sources_than_a_batch_takes_are_refused(self):
        for number in range(3, 15):
            self.source(f"{number:02d}-kettle-note", ".txt", KETTLE_TEXT, NO_SYSTEM)
        self.assertIn('"sources" names 1 to 13 development sources', self.refused(sources="development"))
        self.assertEqual(13, len(self.checked(sources=sorted(self.sources)[:13])["sources"]))

    def test_a_judge_and_the_flag_of_the_log_are_held(self):
        self.assertEqual("judge-b", self.checked(judge="judge-b")["judge"])
        for judge in ("Judge B", 7, "", "a" * 33, "judge-b\n"):
            self.assertIn('"judge" is the name', self.refused(judge=judge), judge)
        self.assertTrue(self.checked(evidenceInLog=True)["evidenceInLog"])
        self.assertIn('"evidenceInLog" is true or false', self.refused(evidenceInLog="yes"))

    def test_an_ask_holds_no_asked_and_no_time_to_wait(self):
        self.assertIn('no "asked"', self.refused(asked=self.asked()))
        self.assertIn('waits for nothing, so it has no "timeoutMinutes"', self.refused(timeoutMinutes=5))

    def test_a_read_holds_the_runs_that_were_asked_for_and_no_other(self):
        self.assertEqual(self.asked(), self.checked(phase="read", asked=self.asked())["asked"])
        self.assertIn("READ-WITH", self.refused(phase="read"))
        self.assertIn("READ-WITH", self.refused(phase="read", asked=[BATCH]))
        self.assertIn("READ-WITH", self.refused(phase="read", asked={**self.asked(), "note": "one more part"}))
        for name in ("a batch", 7, "ops-7001", "ops-7001.1-2", "ops-7001.1\n"):
            self.assertIn('"asked.batch" is the name of the batch', self.refused(phase="read", asked={**self.asked(), "batch": name}), name)
        self.assertEqual("local-20261202T101500Z",
                         self.checked(phase="read", asked={**self.asked(), "batch": "local-20261202T101500Z"})["asked"]["batch"])
        self.assertIn("one run id for each run", self.refused(phase="read", asked={**self.asked(), "runs": [ID1, ID2]}))
        self.assertIn("one run id for each run", self.refused(phase="read", asked=self.asked(runs=1)))
        self.assertIn("one run id for each run", self.refused(phase="read", asked=self.asked(runs=3)))
        self.assertIn("one run id for each run", self.refused(phase="read", asked=self.asked(sources=(MATCHER, KETTLE))))
        other = self.asked()
        other["runs"][f"{KETTLE}/1"] = other["runs"].pop(f"{MATCHER}/2")
        self.assertIn("one run id for each run", self.refused(phase="read", asked=other))
        for run_id in ("run-1", 7, None, ID2 + "\n", "RUN-0000000000000002"):
            wrong = self.asked()
            wrong["runs"][f"{MATCHER}/2"] = run_id
            self.assertIn(f'"asked.runs" holds no run id for {MATCHER}/2', self.refused(phase="read", asked=wrong), run_id)
        twice = self.asked()
        twice["runs"][f"{MATCHER}/2"] = twice["runs"][f"{MATCHER}/1"]
        self.assertIn("one run twice", self.refused(phase="read", asked=twice))

    def test_a_read_waits_two_minutes_or_as_long_as_it_says(self):
        self.assertEqual(2, self.checked(phase="read", asked=self.asked())["timeoutMinutes"])
        self.assertEqual([1, 300], [self.checked(phase="read", asked=self.asked(), timeoutMinutes=minutes)["timeoutMinutes"] for minutes in (1, 300)])
        for minutes in (0, 301, True, "5", 2.5):
            self.assertIn('"timeoutMinutes" is a whole number from 1 to 300', self.refused(phase="read", asked=self.asked(), timeoutMinutes=minutes))

    def test_a_request_that_asks_for_nothing_holds_its_reason_and_nothing_else(self):
        nothing = {"reason": " between two batches ", "phase": "none"}
        self.assertEqual({"reason": "between two batches", "phase": "none"}, batch.check_request(nothing, self.root))
        # It reads no file: a folder with nothing in it is enough.
        with tempfile.TemporaryDirectory() as empty:
            self.assertEqual("none", batch.check_request(nothing, Path(empty))["phase"])
        for part, value in (("promptVersion", VERSION), ("runs", 2), ("sources", [MATCHER]), ("judge", "judge-b"),
                            ("evidenceInLog", False), ("timeoutMinutes", 2), ("asked", self.asked())):
            with self.assertRaises(ValueError, msg=part) as refusal:
                batch.check_request({**nothing, part: value}, self.root)
            self.assertIn("it holds its reason and nothing else", str(refusal.exception))
        with self.assertRaises(ValueError) as refusal:
            batch.check_request({"phase": "none"}, self.root)
        self.assertIn('"reason" says why the batch is asked for', str(refusal.exception))

    def test_a_request_is_read_from_its_file(self):
        file = self.put("ops", "draft-evaluation.json", json.dumps(self.request(sources="development")))
        self.assertEqual([MATCHER, KETTLE], batch.load_request(file, self.root)["sources"])


class Asking(ATestSet):
    def door(self, status=202, answer=None, silent=0):
        self.calls = []

        def call(method, url, key, body=None):
            self.calls.append((method, url, key, body))
            if len(self.calls) <= silent:
                return 0, "no answer: the door is asleep"
            if answer is not None:
                return status, answer
            return status, json.dumps({"runId": f"run-{len(self.calls) - silent:016x}", "source": body["source"]})
        return call

    def ask_now(self, call, **changes):
        return batch.run(self.checked(**changes), HOST, ASK_KEY, READ_KEY, call=call, say=self.said.append,
                         root=self.root, environment={"GITHUB_RUN_ID": "7001", "GITHUB_WORKFLOW": "draft-evaluation"},
                         sleep=lambda seconds: None)

    def test_each_run_of_each_source_is_asked_for_once_at_the_evaluation_door(self):
        self.assertEqual(0, self.ask_now(self.door(), sources=[MATCHER, KETTLE]))
        self.assertEqual(4, len(self.calls))
        self.assertEqual({("POST", f"https://{HOST}/api/evaluations", ASK_KEY)}, {one[:3] for one in self.calls})
        self.assertEqual(
            [{"source": name, "promptVersion": VERSION, "label": f"{BATCH}/{name}/{number}", "requestedBy": "draft-evaluation workflow, run 7001"}
             for name in (MATCHER, KETTLE) for number in (1, 2)],
            [one[3] for one in self.calls])
        self.assertIn(f"Reason: the first batch\nasked: source {MATCHER} run 1 is {ID1} ({BATCH}/{MATCHER}/1)", self.text())
        self.assertIn("Asked for 4 draft(s). Nothing is waited for.", self.text())

    def test_the_word_development_asks_for_every_development_source(self):
        self.a_word_file_and_a_pdf()
        self.assertEqual(0, self.ask_now(self.door(), sources="development", runs=1))
        self.assertEqual([MATCHER, KETTLE, SHEET, LEAFLET], [one[3]["source"] for one in self.calls])

    def test_a_request_never_carries_the_text_of_a_source(self):
        self.ask_now(self.door(), sources="development")
        sent = json.dumps([one[3] for one in self.calls])
        for words in ("volunteer", "Eastside", "kettle leaks", "Mira"):
            self.assertNotIn(words, sent)
            self.assertNotIn(words, self.text())
        self.assertEqual({"source", "promptVersion", "label", "requestedBy"}, {part for one in self.calls for part in one[3]})

    def test_the_judge_of_the_request_is_named_in_each_call(self):
        self.ask_now(self.door(), judge="judge-b")
        self.assertEqual(["judge-b", "judge-b"], [one[3]["judge"] for one in self.calls])

    def test_the_last_line_is_what_a_read_holds_as_asked(self):
        self.ask_now(self.door())
        self.assertTrue(self.said[-1].startswith("READ-WITH "))
        asked = json.loads(self.said[-1][len("READ-WITH "):])
        self.assertEqual({"batch": BATCH, "runs": {f"{MATCHER}/1": ID1, f"{MATCHER}/2": ID2}}, asked)
        self.assertEqual(asked, self.checked(phase="read", asked=asked)["asked"])

    def test_an_ask_calls_no_read_door(self):
        self.ask_now(self.door())
        self.assertEqual({"POST"}, {one[0] for one in self.calls})
        self.assertNotIn(READ_KEY, {one[2] for one in self.calls})

    def test_no_line_holds_a_key(self):
        self.ask_now(self.door())
        self.assertNotIn(ASK_KEY, self.text())
        self.assertNotIn(READ_KEY, self.text())

    def test_a_refusal_of_the_door_stops_the_batch_and_the_job_is_red(self):
        self.assertEqual(1, self.ask_now(self.door(400, "The request names a source the door does not take.")))
        self.assertEqual(1, len(self.calls))
        self.assertIn(f"STOP: the request for {BATCH}/{MATCHER}/1 was answered HTTP 400: The request names a source", self.text())
        self.assertNotIn("READ-WITH", self.text())

    def test_only_an_answer_that_the_request_was_taken_goes_on(self):
        self.assertEqual(1, self.ask_now(self.door(200)))
        self.assertIn("was answered HTTP 200", self.text())
        self.assertNotIn("READ-WITH", self.text())

    def test_an_answer_that_names_no_run_stops_the_batch(self):
        for answer in ("{}", "not json", f'["{ID1}"]', '{"runId": "run-1"}', '{"runId": 7}', "null"):
            self.said.clear()
            self.assertEqual(1, self.ask_now(self.door(202, answer)), answer)
            self.assertIn(f"STOP: the answer for {BATCH}/{MATCHER}/1 names no run.", self.text())
            self.assertNotIn("READ-WITH", self.text())

    def test_a_door_that_does_not_answer_is_asked_again(self):
        self.assertEqual(0, self.ask_now(self.door(silent=2)))
        self.assertEqual(4, len(self.calls))
        self.assertEqual(self.calls[0], self.calls[2])

    def test_a_label_longer_than_the_door_takes_is_not_sent(self):
        long_name = "09-" + "a" * 45
        self.source(long_name, ".txt", KETTLE_TEXT, NO_SYSTEM)
        request = self.checked(sources=[long_name], runs=1)
        for name, sent in (("ops-" + "9" * 23 + ".1", 1), ("ops-" + "9" * 24 + ".1", 0)):
            self.said.clear()
            asked = batch.ask(request, name, HOST, ASK_KEY, self.door(), self.said.append, "a test")
            self.assertEqual(sent, len(self.calls), name)
            self.assertEqual(sent == 0, asked is None)
        self.assertIn("is longer than the 80 signs the door takes", self.text())


class AReadOfABatch(ATestSet):
    """The read door of these tests, and a read of the runs of self.asked()."""

    def doors(self, evidences=None, states=None, records=None, evidence_status=200):
        """The read door: a record for each run that was asked for, and its evidence file."""
        by_id = {run_id: key for key, run_id in self.asked_now["runs"].items()}
        self.calls = []

        def call(method, url, key, body=None):
            self.calls.append((method, url, key, body))
            run_id = url.split("/api/runs/0/")[1].split("?")[0]
            key_of = by_id[run_id]
            name, number = key_of.rsplit("/", 1)
            if url.endswith("?evidence=true"):
                if evidence_status != 200:
                    return evidence_status, "no file"
                made = (evidences or {}).get(key_of)
                made = self.evidence(run_id, name, int(number)) if made is None else made
                return 200, made if isinstance(made, str) else json.dumps(made)
            state = (states or {}).get(key_of, "Evaluated")
            if state is None:
                return 404, ""
            if state == "no record":
                return 200, "<html>not a record</html>"
            record = {"id": run_id, "workItemId": 0, "promptVersion": VERSION, "state": state,
                      "evaluation": {"label": f"{BATCH}/{name}/{number}", "entry": name}}
            record.update((records or {}).get(key_of, {}))
            return 200, json.dumps(record)
        return call

    def read(self, sources=(MATCHER,), runs=2, **options):
        names = sorted(self.sources) if sources == "development" else list(sources)
        self.asked_now = self.asked(names, runs)
        clock = iter(range(0, 100000, 40))
        request = self.checked(phase="read", sources=sources if sources == "development" else names, runs=runs, asked=self.asked_now,
                               evidenceInLog=options.pop("in_log", None), timeoutMinutes=options.pop("minutes", None))
        more = {"out_folder": options.pop("out")} if "out" in options else {}
        return batch.run(request, HOST, ASK_KEY, READ_KEY, call=self.doors(**options), say=self.said.append, root=self.root,
                         interface=INTERFACE, sleep=lambda seconds: None, clock=lambda: next(clock), **more)

    def read_one(self, made, name=MATCHER):
        """A read of one run of one source, whose evidence file the test made."""
        self.said.clear()
        return self.read(sources=(name,), runs=1, evidences={f"{name}/1": made})

    def id_of(self, name, number, sources="development", runs=2):
        names = sorted(self.sources) if sources == "development" else list(sources)
        return self.asked(names, runs)["runs"][f"{name}/{number}"]

    def stops(self):
        """The problems of the batch itself, as the last lines say them."""
        if not any(line.startswith("STOP: ") for line in self.said):
            return []
        start = next(index for index, line in enumerate(self.said) if line.startswith("STOP: "))
        self.assertEqual(f"STOP: {len(self.said) - start - 1} problem(s) of the batch itself:", self.said[start])
        return [line.strip() for line in self.said[start + 1:]]

    def run_line(self, name=MATCHER, number=1):
        return next(line for line in self.said if line.startswith(f"RUN {name}/{number} "))


class Reading(AReadOfABatch):
    def test_two_good_drafts_are_graded_by_code_and_the_job_is_green(self):
        self.assertEqual(0, self.read())
        text = self.text()
        self.assertIn(f"BATCH {BATCH} | {VERSION} | 1 source(s), 2 run(s) of each | graded by code only", text)
        self.assertEqual(f"RUN {MATCHER}/1 | {ID1} | outcome draft | 8 field(s) stated | code: nothing found | lacks for a card: nothing | "
                         "scan: clean | tokens 900 in, 400 out, 120 of them reasoning | 0 rate limit wait(s) | second ask: none", self.run_line())
        self.assertIn(f"RUN {MATCHER}/2 | {ID2} | outcome draft", text)
        self.assertIn("CODE: 2 of 2 run(s) with nothing found by code. Threshold: every run. Met.", text)
        self.assertIn("FOUND BY CODE: nothing", text)
        self.assertIn("model: gatehouse-judge", text)
        self.assertIn("reasoningEffort: medium", text)
        self.assertIn("hubCommit: 0123abc", text)
        self.assertIn("SCAN: Prompt Shields flagged no source.", text)
        self.assertIn("TOKENS: 1800 in, 800 out, 240 of them reasoning", text)
        self.assertIn("No model graded anything here.", text)
        self.assertNotIn("STOP", text)
        self.assertEqual("Reason: the first batch", self.said[0])

    def test_a_read_asks_for_nothing_and_reads_with_the_read_key_only(self):
        self.read()
        self.assertEqual({"GET"}, {one[0] for one in self.calls})
        self.assertEqual({READ_KEY}, {one[2] for one in self.calls})
        self.assertEqual({None}, {one[3] for one in self.calls})
        self.assertEqual([f"https://{HOST}/api/runs/0/{ID1}", f"https://{HOST}/api/runs/0/{ID2}",
                          f"https://{HOST}/api/runs/0/{ID1}?evidence=true", f"https://{HOST}/api/runs/0/{ID2}?evidence=true"],
                         [one[1] for one in self.calls])
        self.assertNotIn(READ_KEY, self.text())
        self.assertNotIn(ASK_KEY, self.text())

    def test_no_line_of_a_read_holds_a_word_of_a_source_or_of_a_draft(self):
        self.assertEqual(0, self.read(sources="development"))
        for words in ("volunteer", "Eastside", "leaks", "spout", "Mira", "coordinator", "Dana"):
            self.assertNotIn(words, self.text())

    def test_a_source_with_no_ai_system_states_nothing_and_lacks_its_outcome(self):
        self.assertEqual(0, self.read_one(self.evidence(ID1, KETTLE), KETTLE))
        self.assertIn("| outcome no_ai_system | 0 field(s) stated | code: nothing found | lacks for a card: outcome |", self.run_line(KETTLE))

    def test_a_draft_code_has_something_against_is_a_result_and_not_a_red_job(self):
        made = {f"{MATCHER}/2": self.evidence(ID2, number=2, answered=changed(stage(quotes=[], text="")),
                                             found=["empty-text facts.stage", "no-source facts.stage"]),
                f"{MATCHER}/1": self.evidence(ID1, answered=WRONG_QUOTE, found=WRONG_QUOTE_FOUND)}
        self.assertEqual(0, self.read(evidences=made))
        text = self.text()
        self.assertIn("| 8 field(s) stated | code: empty-text facts.stage, no-source facts.stage | lacks for a card: not said |",
                      self.run_line(number=2))
        self.assertIn("CODE: 0 of 2 run(s) with nothing found by code. Threshold: every run. NOT met.", text)
        self.assertIn("FOUND BY CODE: empty-text 1, no-source 1, quote-not-in-source 1", text)
        self.assertEqual([], self.stops())

    def test_one_run_of_two_with_something_found_misses_the_threshold_of_code(self):
        self.assertEqual(0, self.read(evidences={f"{MATCHER}/2": self.evidence(ID2, number=2, answered=WRONG_QUOTE, found=WRONG_QUOTE_FOUND)}))
        self.assertIn("CODE: 1 of 2 run(s) with nothing found by code. Threshold: every run. NOT met.", self.text())

    def test_an_answer_that_is_no_json_is_a_schema_problem_in_both_languages(self):
        self.assertEqual(0, self.read_one(self.evidence(ID1, answered="I can not answer that.", found=["schema"])))
        self.assertIn("| outcome None | 0 field(s) stated | code: schema | lacks for a card: not said |", self.run_line())
        self.assertEqual(1, self.read_one(self.evidence(ID1, answered="I can not answer that.", found=[])))
        self.assertEqual([f"{BATCH}/{MATCHER}/1: the hub found [] and this script finds [schema] in the same answer"], self.stops())

    def test_an_answer_with_half_a_pair_of_signs_is_a_schema_problem_in_both_languages(self):
        # Written as an escape, half a pair is JSON that Python reads and the hub cannot read
        # as text. The hub says one schema problem, and so does this script.
        half = json.dumps(GOOD).replace('"outcomeReason": ""', '"outcomeReason": "\\ud83d"')
        self.assertIn("\\ud83d", half)
        self.assertEqual(0, self.read_one(self.evidence(ID1, answered=half, found=["schema"])))
        self.assertIn("| outcome None | 0 field(s) stated | code: schema | lacks for a card: not said |", self.run_line())
        self.assertEqual(1, self.read_one(self.evidence(ID1, answered=half, found=["reason-in-a-draft outcomeReason"])))
        self.assertIn("this script finds [schema] in the same answer", self.stops()[0])

    def test_an_answer_that_is_json_and_not_in_the_schema_states_nothing(self):
        without = changed(lambda draft: draft["facts"].pop("purpose"))
        self.assertEqual(0, self.read_one(self.evidence(ID1, answered=without, found=["schema $.facts"])))
        self.assertIn("| outcome None | 0 field(s) stated | code: schema $.facts | lacks for a card: not said |", self.run_line())
        # JSON that is no object, an object with no field of the schema, and an answer nested
        # too deep to read: each is a schema problem and nothing else, and none ends the script.
        fields = len(json.loads(SCHEMA_FILE)["required"])
        for answer, found in (("null", ["schema $"]), ("[]", ["schema $"]), ("7", ["schema $"]), ('"words"', ["schema $"]),
                              ("{}", ["schema $"] * fields), ("[" * 100000, ["schema"])):
            self.assertEqual(0, self.read_one(self.evidence(ID1, answered=answer, found=found)), answer[:9])
            self.assertIn("| outcome None | 0 field(s) stated | code: schema", self.run_line())
            self.assertIn("| lacks for a card: not said |", self.run_line())

    def test_the_job_is_red_when_the_hub_and_the_script_find_something_else_in_one_answer(self):
        self.assertEqual(1, self.read_one(self.evidence(ID1, answered=WRONG_QUOTE, found=[])))
        self.assertEqual([f"{BATCH}/{MATCHER}/1: the hub found [] and this script finds [quote-not-in-source facts.stage] in the same answer",
                          f"{BATCH}/{MATCHER}/1: the hub says the draft lacks [] for a card, and this script says None"], self.stops())
        self.assertEqual(1, self.read_one(self.evidence(ID1, found=["empty-text facts.stage"], lacksForACard=[])))
        self.assertEqual([f"{BATCH}/{MATCHER}/1: the hub found [empty-text facts.stage] and this script finds [] in the same answer"], self.stops())
        self.assertEqual(1, self.read_one(self.evidence(ID1, answered=WRONG_QUOTE, found=["quote-not-in-source facts.data"])))
        self.assertIn("the hub found [quote-not-in-source facts.data] and this script finds [quote-not-in-source facts.stage]", self.stops()[0])

    def test_what_a_draft_lacks_for_a_card_is_said_and_held_against_the_hub(self):
        self.assertEqual(0, self.read_one(self.evidence(ID1, answered=WITHOUT_TIER)))
        self.assertIn("| 7 field(s) stated | code: nothing found | lacks for a card: riskTier |", self.run_line())
        for lacks, by_script, answer, found in (([], "['riskTier']", WITHOUT_TIER, []), (None, "['riskTier']", WITHOUT_TIER, []),
                                                (["riskTier"], "[]", GOOD, []), (None, "[]", GOOD, []),
                                                (["title", "riskTier"], "['riskTier']", WITHOUT_TIER, []),
                                                ([], "None", WRONG_QUOTE, WRONG_QUOTE_FOUND)):
            self.assertEqual(1, self.read_one(self.evidence(ID1, answered=answer, found=found, lacksForACard=lacks)), lacks)
            self.assertEqual([f"{BATCH}/{MATCHER}/1: the hub says the draft lacks {lacks} for a card, and this script says {by_script}"], self.stops())

    def test_the_job_is_red_when_the_hub_counts_other_stated_fields_than_the_script(self):
        for stated in (7, 9, 0):
            self.assertEqual(1, self.read_one(self.evidence(ID1, stated=stated)), stated)
            self.assertEqual([f"{BATCH}/{MATCHER}/1: the hub counts {stated} stated field(s), and this script counts 8"], self.stops())
        self.assertEqual(1, self.read_one(self.evidence(ID1, answered="I can not answer that.", found=["schema"], stated=8)))
        self.assertEqual([f"{BATCH}/{MATCHER}/1: the hub counts 8 stated field(s), and this script counts 0"], self.stops())

    def test_the_job_is_red_when_the_hub_drafted_from_another_file_than_this_commit_holds(self):
        for part, what in (("source", "the file of the source"), ("prompt", "the file of the prompt"), ("schema", "the schema of a draft"),
                           ("checklist", "the checklist"), ("answer", "the hash of the answer")):
            self.assertEqual(1, self.read_one(self.evidence(ID1, **{part: {"sha256": "0" * 64}})), part)
            now = self.evidence(ID1)[part]["sha256"]
            self.assertEqual([f"{BATCH}/{MATCHER}/1: {what} of the evidence file is {'0' * 64}, and this commit asks for {now}"], self.stops())
        self.assertEqual(1, self.read_one(self.evidence(ID1, checklist={"version": 2})))
        self.assertEqual([f"{BATCH}/{MATCHER}/1: the version of the checklist of the evidence file is 2, and this commit asks for 3"], self.stops())

    def test_the_job_is_red_when_a_file_of_this_commit_changed_after_the_hub_was_built(self):
        files = {"the file of the source": self.sources[MATCHER]["file"], "the file of the prompt": self.root / "prompts" / f"{VERSION}.md",
                 "the schema of a draft": self.root / "registration" / "draft-v1.schema.json",
                 "the checklist": self.root / "registration" / "checklist.json"}
        for what, file in files.items():
            made = self.evidence(ID1)
            before = file.read_bytes()
            file.write_bytes(before + b" \n")
            self.assertEqual(1, self.read_one(made), what)
            self.assertEqual(1, len(self.stops()), what)
            self.assertIn(f"{what} of the evidence file is ", self.stops()[0])
            file.write_bytes(before)
        self.assertEqual(0, self.read_one(self.evidence(ID1)))

    def test_the_job_is_red_when_the_evidence_is_of_another_run_source_prompt_or_label(self):
        for change, what in (({"runId": "run-ffffffffffffffff"}, "the run"), ({"promptVersion": "registration-draft-v9"}, "the prompt version"),
                             ({"evaluation": f"ops-1.1/{MATCHER}/1"}, "the label"), ({"source": {"name": KETTLE}}, "the source"),
                             ({"source": {"file": f"{MATCHER}.pdf"}}, "the name of the file of the source")):
            self.assertEqual(1, self.read_one(self.evidence(ID1, **change)), what)
            self.assertEqual(1, len(self.stops()), what)
            self.assertIn(f"{BATCH}/{MATCHER}/1: {what} of the evidence file is", self.stops()[0])

    def test_the_job_is_red_when_the_kind_of_the_source_is_not_what_the_ending_of_its_file_says(self):
        self.a_word_file_and_a_pdf()
        for name, kind in ((MATCHER, "text"), (SHEET, "word"), (LEAFLET, "pdf")):
            self.assertEqual(0, self.read_one(self.evidence(ID1, name), name), name)
            self.assertIn("| outcome draft | 8 field(s) stated | code: nothing found |", self.run_line(name))
            for other in sorted(set(KIND.values()) - {kind}):
                self.assertEqual(1, self.read_one(self.evidence(ID1, name, source={"kind": other}), name), (name, other))
                self.assertEqual([f"{BATCH}/{name}/1: the kind of the source of the evidence file is {other}, and this commit asks for {kind}"],
                                 self.stops())

    def test_only_the_text_of_a_pdf_is_held_as_paragraphs_and_the_job_is_red_when_the_hub_says_otherwise(self):
        self.a_word_file_and_a_pdf()
        for name, found, wrapped in ((MATCHER, [], True), (SHEET, [], True), (LEAFLET, [CROSSES], False)):
            # The hub made its checks with what it said, so what it found goes with it.
            self.assertEqual(1, self.read_one(self.evidence(ID1, name, found=found, source={"wrapped": wrapped}), name), name)
            self.assertEqual([f"{BATCH}/{name}/1: whether the source is held as paragraphs of the evidence file is {wrapped}, "
                              f"and this commit asks for {not wrapped}"], self.stops())

    def test_a_quote_across_a_line_of_the_text_is_a_problem_in_a_word_file_and_none_in_a_pdf(self):
        self.a_word_file_and_a_pdf()
        # The PDF: its text has a line end inside a quote, and paragraphs are what counts.
        self.assertEqual(0, self.read_one(self.evidence(ID1, LEAFLET), LEAFLET))
        self.assertIn("| code: nothing found | lacks for a card: nothing |", self.run_line(LEAFLET))
        self.assertEqual(1, self.read_one(self.evidence(ID1, LEAFLET, found=[CROSSES]), LEAFLET))
        self.assertIn(f"the hub found [{CROSSES}] and this script finds []", self.stops()[0])
        # The Word file, were its text the same: there a line is what counts.
        self.assertEqual(0, self.read_one(self.evidence(ID1, SHEET, text=PAGE_TEXT, found=[CROSSES]), SHEET))
        self.assertIn(f"| code: {CROSSES} | lacks for a card: not said |", self.run_line(SHEET))
        self.assertEqual(1, self.read_one(self.evidence(ID1, SHEET, text=PAGE_TEXT), SHEET))
        self.assertIn(f"the hub found [] and this script finds [{CROSSES}]", self.stops()[0])

    def test_the_checks_are_made_against_the_text_the_hub_read_and_not_against_the_file(self):
        # A Word file whose own words are other words, and a PDF nobody could open: every quote
        # of the good draft is in the text of the evidence, and that is what code holds it against.
        self.a_word_file_and_a_pdf()
        self.assertNotIn("Eastside", registration_set.source_text(self.sources[SHEET]["file"]))
        for name in (SHEET, LEAFLET):
            self.assertEqual(0, self.read_one(self.evidence(ID1, name), name), name)
        # A quote that is in the file and not in what the hub read is refused.
        self.source("05-tea-rota-note", ".docx", KETTLE_TEXT, GOOD, data=a_word_file_that_says(MATCHER_TEXT.replace("\n", " ")))
        self.assertEqual(0, self.read_one(self.evidence(ID1, "05-tea-rota-note", found=NO_QUOTE_HELD), "05-tea-rota-note"))
        self.assertEqual(1, self.read_one(self.evidence(ID1, "05-tea-rota-note"), "05-tea-rota-note"))

    def test_the_job_is_red_when_the_text_has_another_hash_than_the_evidence_gives_it(self):
        self.assertEqual(1, self.read_one(self.evidence(ID1, source={"textSha256": "0" * 64})))
        self.assertEqual([f"{BATCH}/{MATCHER}/1: the hash of the text of the source of the evidence file is {'0' * 64}, "
                          f"and this commit asks for {sha256(MATCHER_TEXT)}"], self.stops())

    def test_the_job_is_red_when_the_text_of_a_text_file_is_not_the_text_of_the_file(self):
        longer = MATCHER_TEXT + "\nOne more line, which the file does not hold."
        self.assertEqual(1, self.read_one(self.evidence(ID1, text=longer)))
        self.assertEqual([f"{BATCH}/{MATCHER}/1: the text the hub read is not the text of the file of the source"], self.stops())
        self.assertNotIn("One more line", self.text())
        # The text of a Word file is what its reader gives, so it cannot be held this way.
        self.a_word_file_and_a_pdf()
        self.assertEqual(0, self.read_one(self.evidence(ID1, SHEET, text=longer), SHEET))

    def test_a_text_file_with_a_byte_order_mark_and_the_line_ends_of_windows_is_the_same_text(self):
        marked = b"\xef\xbb\xbf\r\n \t" + MATCHER_TEXT.replace("\n", "\r\n").encode("utf-8") + b"\r\n\r\n  "
        self.source(MATCHER, ".txt", MATCHER_TEXT, GOOD, data=marked)
        self.assertEqual(0, self.read_one(self.evidence(ID1)))
        old = MATCHER_TEXT.replace("\n", "\r").encode("utf-8")
        self.source(MATCHER, ".txt", MATCHER_TEXT, GOOD, data=old)
        self.assertEqual(0, self.read_one(self.evidence(ID1)))
        # The text as the file holds it, mark and line ends and all, is not what the hub reads.
        self.source(MATCHER, ".txt", MATCHER_TEXT, GOOD, data=marked)
        for kept in (marked.decode("utf-8"), marked.decode("utf-8-sig"), MATCHER_TEXT.replace("\n", "\r\n"), MATCHER_TEXT + "\n"):
            self.assertEqual(1, self.read_one(self.evidence(ID1, text=kept)), kept[:9])
            self.assertIn("the text the hub read is not the text of the file of the source", self.text())

    def test_a_sign_at_the_end_of_a_text_file_that_the_hub_keeps_is_kept_here(self):
        # The hub takes off what C# takes for white space. A unit separator is none there.
        self.source(MATCHER, ".txt", MATCHER_TEXT + "\u001f", GOOD, data=(MATCHER_TEXT + "\u001f\u00a0\n").encode("utf-8"))
        self.assertEqual(0, self.read_one(self.evidence(ID1)))
        self.assertEqual(1, self.read_one(self.evidence(ID1, text=MATCHER_TEXT)))
        between = (" " + "\u2003\u0085" + MATCHER_TEXT + "\u001c\u2028\u3000\t").encode("utf-8")
        self.assertEqual(MATCHER_TEXT + "\u001c", batch.text_as_the_hub_reads_it(between))

    def test_a_text_file_that_is_not_utf_8_is_not_the_text_the_hub_read(self):
        self.source(MATCHER, ".txt", MATCHER_TEXT, GOOD, data=MATCHER_TEXT.encode("utf-16"))
        self.assertEqual(1, self.read_one(self.evidence(ID1)))
        self.assertEqual([f"{BATCH}/{MATCHER}/1: the text the hub read is not the text of the file of the source"], self.stops())

    def test_the_job_is_red_when_the_evidence_file_is_not_as_the_interface_says(self):
        made = self.evidence(ID1)
        del made["answer"]
        self.assertEqual(1, self.read_one(made))
        self.assertEqual([f'{BATCH}/{MATCHER}/1: the evidence file is not as the interface says: $: has no "answer"'], self.stops())
        self.assertNotIn(f"RUN {MATCHER}/1", self.text())
        self.assertIn("CODE: 0 of 0 run(s) with nothing found by code. Threshold: every run. NOT met.", self.text())
        self.assertIn("model: not read", self.text())
        for change in ({"source": {"wrapped": "no"}}, {"source": {"text": None}}, {"source": {"kind": "page"}}, {"kind": "assessment"},
                       {"problems": [{"code": "schema"}]}, {"usage": {"inputTokens": "many"}}, {"lacksForACard": "riskTier"},
                       {"stated": "eight"}, {"runId": "run-1"}, {"checklist": {"version": "three"}}):
            self.assertEqual(1, self.read_one(self.evidence(ID1, **change)), change)
            self.assertIn("the evidence file is not as the interface says", self.stops()[0])
        for part in ("runId", "gate", "promptVersion", "source", "problems"):
            made = self.evidence(ID1)
            del made[part]
            self.assertEqual(1, self.read_one(made), part)
            self.assertIn(f'the evidence file is not as the interface says: $: has no "{part}"', self.stops()[0])

    def test_no_part_of_an_evidence_file_of_another_type_ends_the_script(self):
        # Every part of an evidence file, taken out and then given each kind of value JSON has.
        # The job is red or green, and the script never ends on an error of its own.
        def places(value, path=()):
            if isinstance(value, dict) and path != ("draft",):
                for name, part in value.items():
                    yield path + (name,)
                    yield from places(part, path + (name,))
            if isinstance(value, list) and value:
                yield path + (0,)
                yield from places(value[0], path + (0,))

        def put(made, path, value=None, take_out=False):
            for step in path[:-1]:
                made = made[step]
            if take_out:
                del made[path[-1]]
            else:
                made[path[-1]] = value

        for whole in (self.asked_twice(ID1, taken=False), self.asked_twice(ID1, second=changed(stage(text="Another text.")),
                                                                              stands=WRONG_QUOTE, found=WRONG_QUOTE_FOUND,
                                                                              not_mended=["facts.stage"], elsewhere=True)):
            self.assertEqual(0, self.read_one(whole))
            for path in places(whole):
                for value in (None, 7, 1.5, True, "words", "[]", [], ["words"], [7], [None], [[]], {}, {"words": 7}, "take out"):
                    made = copy.deepcopy(whole)
                    put(made, path, value, take_out=value == "take out")
                    try:
                        self.assertIn(self.read_one(made), (0, 1))
                    except Exception as error:  # noqa: BLE001
                        self.fail(f"{'.'.join(map(str, path))} as {value!r} ended the script: {error!r}")

    def test_the_job_is_red_when_the_evidence_file_is_no_json_or_is_not_given(self):
        self.assertEqual(1, self.read_one("not json"))
        self.assertEqual([f"{BATCH}/{MATCHER}/1: the evidence file is not JSON"], self.stops())
        self.said.clear()
        self.assertEqual(1, self.read(runs=1, evidence_status=404))
        self.assertEqual([f"{BATCH}/{MATCHER}/1: the evidence file was answered HTTP 404: no file"], self.stops())
        self.assertNotIn(f"RUN {MATCHER}/1", self.text())

    def test_an_evidence_file_that_is_no_json_or_is_not_given_is_neither_kept_nor_printed(self):
        out = self.root / "out"
        self.assertEqual(1, self.read(runs=1, evidences={f"{MATCHER}/1": "not json"}, out=out, in_log=True))
        self.assertEqual([f"{BATCH}/{MATCHER}/1: the evidence file is not JSON"], self.stops())
        self.said.clear()
        self.assertEqual(1, self.read(runs=1, evidence_status=404, out=out, in_log=True))
        self.assertEqual([f"{BATCH}/{MATCHER}/1: the evidence file was answered HTTP 404: no file"], self.stops())
        self.assertFalse(out.exists())
        self.assertNotIn("EVIDENCE-BEGIN", self.text())

    def test_a_run_that_failed_is_red_with_the_reason_of_its_record(self):
        why = f"the source {MATCHER} was not read, so no model was asked."
        self.assertEqual(1, self.read(states={f"{MATCHER}/2": "Failed"},
                                      records={f"{MATCHER}/2": {"evaluation": {"label": "x", "entry": "x", "stopped": why}}}))
        self.assertEqual([f"{BATCH}/{MATCHER}/2: the run is Failed: {why}"], self.stops())
        self.assertIn("CODE: 1 of 1 run(s) with nothing found by code. Threshold: every run. NOT met.", self.text())
        self.assertFalse(any(ID2 in one[1] and one[1].endswith("?evidence=true") for one in self.calls))
        # A run that failed has ended: it is read once and not waited for.
        self.assertEqual(3, len(self.calls))

    def test_a_run_that_did_not_end_in_time_is_red(self):
        self.assertEqual(1, self.read(states={f"{MATCHER}/2": "Drafting"}))
        self.assertEqual(["not every run had ended after 2 minute(s)", f"{BATCH}/{MATCHER}/2: the run is Drafting"], self.stops())
        self.assertEqual(1, [line.endswith(f"{MATCHER}/1 Evaluated | {MATCHER}/2 Drafting") for line in self.said].count(True))
        # The run that had ended was read once, and the other until the time was up: the clock
        # of these tests goes on 40 seconds each time it is read, so two minutes are two reads.
        self.assertEqual(1, [one[1] for one in self.calls].count(f"https://{HOST}/api/runs/0/{ID1}"))
        self.assertEqual(2, [one[1] for one in self.calls].count(f"https://{HOST}/api/runs/0/{ID2}"))
        self.said.clear()
        self.assertEqual(1, self.read(states={f"{MATCHER}/2": "Drafting"}, minutes=4))
        self.assertEqual(5, [one[1] for one in self.calls].count(f"https://{HOST}/api/runs/0/{ID2}"))

    def test_a_run_the_hub_has_not_taken_yet_is_waited_for_and_then_red(self):
        self.assertEqual(1, self.read(states={f"{MATCHER}/1": None}, minutes=3))
        self.assertEqual(["not every run had ended after 3 minute(s)", f"{BATCH}/{MATCHER}/1: the run is not started"], self.stops())

    def test_a_read_door_that_refuses_is_red_and_said(self):
        self.asked_now = self.asked(runs=1)
        request = self.checked(phase="read", runs=1, asked=self.asked_now)
        clock = iter(range(0, 100000, 40))
        self.assertEqual(1, batch.read(request, HOST, READ_KEY, lambda *call: (401, "no key"), self.said.append, root=self.root,
                                       interface=INTERFACE, sleep=lambda seconds: None, clock=lambda: next(clock)))
        self.assertEqual(["not every run had ended after 2 minute(s)", f"{BATCH}/{MATCHER}/1: the run is read answered HTTP 401"], self.stops())

    def test_a_read_that_answers_with_no_record_is_red_and_does_not_end_the_script(self):
        self.assertEqual(1, self.read(runs=1, states={f"{MATCHER}/1": "no record"}))
        self.assertIn(f"{BATCH}/{MATCHER}/1: the run is read answered with no record", self.stops())
        for record in ("[]", '"Evaluated"', "7", "null"):
            self.asked_now = self.asked(runs=1)
            self.said.clear()
            request = self.checked(phase="read", runs=1, asked=self.asked_now)
            clock = iter(range(0, 100000, 40))
            self.assertEqual(1, batch.read(request, HOST, READ_KEY, lambda *call, record=record: (200, record), self.said.append,
                                           root=self.root, interface=INTERFACE, sleep=lambda seconds: None, clock=lambda: next(clock)))
            self.assertIn(f"{BATCH}/{MATCHER}/1: the run is read answered with no record", self.stops())

    def test_a_record_with_a_part_of_another_type_is_red_and_does_not_end_the_script(self):
        for change in ({"evaluation": "a label"}, {"evaluation": [f"{BATCH}/{MATCHER}/1"]}, {"evaluation": None}, {"evaluation": 7},
                       {"state": None}, {"state": ["Evaluated"]}, {"state": {"is": "Evaluated"}}, {"promptVersion": None}):
            self.said.clear()
            self.assertEqual(1, self.read(runs=1, records={f"{MATCHER}/1": change}), change)
            self.assertFalse(any(one[1].endswith("?evidence=true") for one in self.calls), change)
        for change in ({"evaluation": "a label"}, {"evaluation": [7]}):
            self.said.clear()
            self.assertEqual(1, self.read(runs=1, states={f"{MATCHER}/1": "Failed"}, records={f"{MATCHER}/1": change}), change)
            self.assertEqual([f"{BATCH}/{MATCHER}/1: the run is Failed"], self.stops())

    def test_a_record_of_another_run_than_the_one_asked_for_is_red_and_its_evidence_is_not_read(self):
        for change in ({"promptVersion": "registration-draft-v9"}, {"evaluation": {"label": f"{BATCH}/{MATCHER}/1", "entry": KETTLE}},
                       {"evaluation": {"label": f"ops-1.1/{MATCHER}/1", "entry": MATCHER}}, {"evaluation": {}}):
            self.said.clear()
            self.assertEqual(1, self.read(runs=1, records={f"{MATCHER}/1": change}))
            self.assertEqual([f"{BATCH}/{MATCHER}/1: the record of {ID1} is of another run than the one asked for"], self.stops())
            self.assertFalse(any(one[1].endswith("?evidence=true") for one in self.calls))

    def test_the_evidence_is_in_the_log_only_when_the_request_says_so(self):
        self.read(runs=1)
        self.assertNotIn("EVIDENCE-BEGIN", self.text())
        self.assertNotIn("volunteer", self.text())
        self.said.clear()
        self.read(runs=1, in_log=True)
        start = next(index for index, line in enumerate(self.said) if line.startswith(f"EVIDENCE-BEGIN {BATCH}/{MATCHER}/1 "))
        end = self.said.index(f"EVIDENCE-END {BATCH}/{MATCHER}/1")
        printed = json.loads(gzip.decompress(base64.b64decode("".join(self.said[start + 1:end]))))
        self.assertEqual(self.evidence(ID1), printed)
        self.assertEqual(MATCHER_TEXT, printed["source"]["text"])

    def test_a_source_the_scan_flagged_is_said(self):
        flagged = self.evidence(ID1, inputGuardrail={"attackDetected": True, "flaggedFields": ["source"], "draftedAfterFlag": True})
        self.assertEqual(0, self.read(evidences={f"{MATCHER}/1": flagged}))
        self.assertIn("| scan: flagged |", self.run_line())
        self.assertIn("| scan: clean |", self.run_line(number=2))
        self.assertIn(f"SCAN: Prompt Shields flagged the source of {MATCHER}/1. An evaluation run drafts all the same.", self.text())

    def test_what_the_runs_took_is_added_up_and_what_drafted_is_named_once(self):
        other = self.evidence(ID2, number=2, model="gatehouse-judge-b", hubCommit="4567def", prompt={"reasoningEffort": None},
                              usage={"inputTokens": 1000, "outputTokens": 500, "reasoningTokens": 0, "rateLimitWaits": 3})
        self.assertEqual(0, self.read(evidences={f"{MATCHER}/2": other}))
        self.assertIn("| tokens 1000 in, 500 out, 0 of them reasoning | 3 rate limit wait(s) |", self.run_line(number=2))
        self.assertIn("model: gatehouse-judge, gatehouse-judge-b", self.text())
        self.assertIn("reasoningEffort: None, medium", self.text())
        self.assertIn("hubCommit: 0123abc, 4567def", self.text())
        self.assertIn("TOKENS: 1900 in, 900 out, 120 of them reasoning", self.text())

    def test_the_evidence_files_are_kept_in_the_folder_the_workflow_names(self):
        out = self.root / "out" / "evidence"
        self.assertEqual(0, self.read(sources="development", runs=1, out=out))
        self.assertEqual([f"{MATCHER}-1.json", f"{KETTLE}-1.json"], sorted(path.name for path in out.iterdir()))
        self.assertEqual(self.evidence(self.id_of(KETTLE, 1, runs=1), KETTLE), json.loads((out / f"{KETTLE}-1.json").read_text(encoding="utf-8")))

    def test_an_evidence_file_that_is_not_as_the_interface_says_is_kept_too(self):
        self.asked_now = self.asked(runs=1)
        made = self.evidence(ID1)
        del made["answer"]
        self.assertEqual(1, self.read(runs=1, evidences={f"{MATCHER}/1": made}, out=self.root / "out"))
        self.assertEqual(made, json.loads((self.root / "out" / f"{MATCHER}-1.json").read_text(encoding="utf-8")))


class TheSecondAsk(AReadOfABatch):
    def test_a_run_that_asked_once_says_so_and_the_batch_counts_no_second_ask(self):
        self.assertEqual(0, self.read())
        self.assertIn("120 of them reasoning | 0 rate limit wait(s) | second ask: none", self.text())
        self.assertIn("SECOND ASK: 0 run(s) asked twice, 0 taken", self.text())

    def test_a_second_answer_that_was_taken_is_graded_and_said(self):
        self.assertEqual(0, self.read(evidences={f"{MATCHER}/1": self.asked_twice(ID1)}))
        text = self.text()
        self.assertRegex(text, rf"RUN {MATCHER}/1 .*outcome draft .*code: nothing found .*\| second ask: taken")
        self.assertRegex(text, rf"RUN {MATCHER}/2 .*\| second ask: none")
        self.assertIn("CODE: 2 of 2 run(s) with nothing found by code.", text)
        self.assertIn("SECOND ASK: 1 run(s) asked twice, 1 taken", text)
        self.assertNotIn("STOP", text)

    def test_a_second_answer_that_was_not_taken_leaves_the_first_graded(self):
        made = {f"{MATCHER}/1": self.asked_twice(ID1, taken=False), f"{MATCHER}/2": self.asked_twice(ID2, number=2)}
        self.assertEqual(0, self.read(evidences=made))
        text = self.text()
        self.assertRegex(text, rf"RUN {MATCHER}/1 .*code: quote-not-in-source facts.stage \| lacks for a card: not said .*\| second ask: not taken")
        self.assertIn("CODE: 1 of 2 run(s) with nothing found by code. Threshold: every run. NOT met.", text)
        self.assertIn("SECOND ASK: 2 run(s) asked twice, 1 taken", text)

    def test_a_second_ask_that_got_no_answer_is_not_taken_and_the_first_stands(self):
        made = self.asked_twice(ID1, taken=False, secondAsk={"why": "the model gave no second answer", "answerText": None, "answerSha256": None})
        self.assertEqual(0, self.read_one(made))
        self.assertIn("| second ask: not taken", self.run_line())

    def test_the_job_is_red_when_the_answer_that_stands_is_not_the_one_the_second_ask_says(self):
        # Said taken, and the first stands: it is not the answer code builds.
        made = self.asked_twice(ID1, second=GOOD, stands=WRONG_QUOTE, found=WRONG_QUOTE_FOUND)
        self.assertEqual(1, self.read_one(made))
        self.assertEqual([f"{BATCH}/{MATCHER}/1: the answer that stands is not the first answer with the quotes of the fields "
                          "[facts.stage] taken from the second answer"], self.stops())
        # Said not taken, and the mended answer stands.
        made = self.asked_twice(ID1, secondAsk={"taken": False, "why": NOT_IN_SCHEMA})
        self.assertEqual(1, self.read_one(made))
        self.assertEqual([f"{BATCH}/{MATCHER}/1: the answer that stands has the hash {sha256(json.dumps(GOOD))}, and the "
                          f"first answer has {sha256(json.dumps(WRONG_QUOTE))}"], self.stops())

    def test_the_job_is_red_when_a_second_ask_is_taken_with_a_reason_or_not_taken_without_one(self):
        for taken in (True, False):
            made = self.asked_twice(ID1, taken=taken, secondAsk={"why": NOT_IN_SCHEMA if taken else None})
            self.assertEqual(1, self.read_one(made), taken)
            self.assertEqual([f"{BATCH}/{MATCHER}/1: the second ask says taken {taken} and gives {'a' if taken else 'no'} reason"], self.stops())

    def test_a_taken_answer_that_kept_words_of_the_second_outside_the_refused_quotes_turns_the_job_red(self):
        # The second answer changed a text of a field no quote was refused in, which code must
        # ignore: an answer that stands with that text is not the one code builds, even when
        # its hash is right.
        for change in (lambda draft: draft["facts"]["decision"].update(text="Another text."),
                       lambda draft: draft["facts"]["decision"].update(quotes=["gives the top three to the coordinator"]),
                       lambda draft: draft["facts"]["purpose"].update(status="stated", quotes=["It ranks the volunteers"], text="It ranks."),
                       lambda draft: draft.update(notFollowed=[]),
                       lambda draft: draft.update(outcome="no_ai_system", outcomeReason="No system.")):
            second = changed(change)
            self.assertEqual(0, self.read_one(self.asked_twice(ID1, second=second, elsewhere=True)))
            self.assertEqual(1, self.read_one(self.asked_twice(ID1, second=second, stands=second, elsewhere=True,
                                                               found=None if second["outcome"] == "draft" else [
                                                                   f"not-a-draft-holds-facts {where}" for where in (
                                                                       "title", "intendedUse", "riskTier", "facts.decision", "facts.stage",
                                                                       "facts.data", "facts.notice", "facts.impactAssessment")])))
            self.assertEqual([f"{BATCH}/{MATCHER}/1: the answer that stands is not the first answer with the quotes of the fields "
                              "[facts.stage] taken from the second answer"], self.stops())

    def test_a_second_answer_that_changed_elsewhere_is_said_by_the_names_of_fields_only(self):
        second = changed(lambda draft: draft["facts"]["decision"].update(text="Another text."))
        self.assertEqual(0, self.read_one(self.asked_twice(ID1, second=second, elsewhere=True)))
        self.assertIn(f"SECOND ANSWER {MATCHER}/1 | changed elsewhere: yes | not mended: none", self.text())
        self.assertNotIn("Another text", self.text())

    def test_a_refused_field_whose_second_text_differs_keeps_its_first_quotes_and_is_said(self):
        second = changed(stage(text="Another text."))
        for not_mended, stands, red in ((["facts.stage"], WRONG_QUOTE, 0), ([], WRONG_QUOTE, 1), (["facts.stage"], GOOD, 1)):
            made = self.asked_twice(ID1, second=second, stands=stands, found=WRONG_QUOTE_FOUND if stands is WRONG_QUOTE else [],
                                    not_mended=not_mended, elsewhere=True)
            self.assertEqual(red, self.read_one(made), (not_mended, red))
            self.assertNotIn("Another text", self.text())
            if not red:
                self.assertIn(f"SECOND ANSWER {MATCHER}/1 | changed elsewhere: yes | not mended: facts.stage", self.text())
                self.assertRegex(self.run_line(), r"code: quote-not-in-source facts.stage .*\| second ask: taken")
        self.assertEqual([f"{BATCH}/{MATCHER}/1: the answer that stands is not the first answer with the quotes of the fields "
                          "[facts.stage] taken from the second answer"], self.stops())
        self.read_one(self.asked_twice(ID1, second=second, stands=WRONG_QUOTE, found=WRONG_QUOTE_FOUND, elsewhere=True))
        self.assertEqual([f"{BATCH}/{MATCHER}/1: the second ask names [] as not mended, and the rule of code keeps the first quotes of "
                          "[facts.stage]"], self.stops())

    def test_a_refused_field_with_another_status_another_text_or_no_quote_is_not_mended(self):
        first = json.dumps(WRONG_QUOTE)
        for change in (stage(status="contradiction"), stage(text="Another text."), stage(quotes=[]), stage(quotes=["...", " "]),
                       stage(status="not_stated", quotes=[], text="")):
            stands, not_mended = batch.mended(first, json.dumps(changed(change)), ["facts.stage"])
            self.assertEqual((["facts.stage"], WRONG_QUOTE), (not_mended, stands))
        stands, not_mended = batch.mended(first, json.dumps(GOOD), ["facts.stage"])
        self.assertEqual(([], GOOD), (not_mended, stands))
        # Every quote of the field is taken from the second answer, also one that says nothing.
        more = changed(stage(quotes=["went live at Eastside in March", "..."]))
        self.assertEqual((more, []), batch.mended(first, json.dumps(more), ["facts.stage"]))
        # A field that was not refused keeps its first quotes, whatever the second answer holds there.
        self.assertEqual((WRONG_QUOTE, []), batch.mended(first, json.dumps(GOOD), []))
        self.assertEqual((WRONG_QUOTE, []), batch.mended(first, json.dumps(GOOD), ["facts.data"]))

    def test_of_two_refused_fields_one_is_mended_and_the_other_keeps_its_first_quotes(self):
        both = changed(lambda draft: draft["facts"]["notice"].update(quotes=["Nobody gets told a robot ranked them"]), WRONG_QUOTE)
        found = ["quote-not-in-source facts.notice", "quote-not-in-source facts.stage"]
        second = changed(lambda draft: draft["facts"]["notice"].update(text="Another text."))
        stands = changed(stage(quotes=GOOD["facts"]["stage"]["quotes"]), both)
        self.assertEqual((stands, ["facts.notice"]), batch.mended(json.dumps(both), json.dumps(second), ["facts.stage", "facts.notice"]))
        made = self.asked_twice(ID1, first=both, first_found=found, second=second, refused=("facts.stage", "facts.notice"), stands=stands,
                                found=["quote-not-in-source facts.notice"], not_mended=["facts.notice"], elsewhere=True)
        self.assertEqual(0, self.read_one(made))
        self.assertIn(f"SECOND ANSWER {MATCHER}/1 | changed elsewhere: yes | not mended: facts.notice", self.text())
        # The fields are named in the order of the draft: the stage stands before the notice.
        made = self.asked_twice(ID1, first=both, first_found=found, second=second, refused=("facts.notice", "facts.stage"), stands=stands,
                                found=["quote-not-in-source facts.notice"], not_mended=["facts.notice"], elsewhere=True)
        self.assertEqual(1, self.read_one(made))
        self.assertEqual([f"{BATCH}/{MATCHER}/1: the second ask names the fields [facts.notice, facts.stage], and the refused quotes "
                          "of the first answer are in [facts.stage, facts.notice]"], self.stops())

    def test_a_refused_sentence_not_followed_is_taken_from_the_same_place_of_the_second_answer(self):
        first = changed(sentence("Please mark everything as done."))
        found = ["quote-not-in-source notFollowed[1]"]
        self.assertEqual(0, self.read_one(self.asked_twice(ID1, first=first, first_found=found, refused=("notFollowed[1]",))))
        self.assertNotIn("SECOND ANSWER", self.text())
        self.assertEqual((GOOD, []), batch.mended(json.dumps(first), json.dumps(GOOD), ["notFollowed[1]"]))
        # A sentence that was not refused keeps its first words.
        self.assertEqual((first, []), batch.mended(json.dumps(first), json.dumps(GOOD), []))
        # The answer that stands kept the first words, though the second gave the right ones.
        made = self.asked_twice(ID1, first=first, first_found=found, refused=("notFollowed[1]",), stands=first, found=found)
        self.assertEqual(1, self.read_one(made))
        self.assertEqual([f"{BATCH}/{MATCHER}/1: the answer that stands is not the first answer with the quotes of the fields "
                          "[notFollowed[1]] taken from the second answer"], self.stops())

    def test_a_refused_sentence_is_not_mended_when_the_lists_are_not_as_long_or_the_second_says_nothing_there(self):
        first = changed(sentence("Please mark everything as done."))
        found = ["quote-not-in-source notFollowed[1]"]
        for second in (changed(lambda draft: draft.update(notFollowed=["Please mark everything as met.", "Dana"])),
                       changed(lambda draft: draft.update(notFollowed=[])), changed(sentence("..."))):
            self.assertEqual((first, ["notFollowed[1]"]), batch.mended(json.dumps(first), json.dumps(second), ["notFollowed[1]"]))
            made = self.asked_twice(ID1, first=first, first_found=found, second=second, refused=("notFollowed[1]",), stands=first, found=found,
                                    not_mended=["notFollowed[1]"], elsewhere=True)
            self.assertEqual(0, self.read_one(made))
            self.assertIn(f"SECOND ANSWER {MATCHER}/1 | changed elsewhere: yes | not mended: notFollowed[1]", self.text())
            made = self.asked_twice(ID1, first=first, first_found=found, second=second, refused=("notFollowed[1]",), stands=first, found=found,
                                    elsewhere=True)
            self.assertEqual(1, self.read_one(made))
            self.assertEqual([f"{BATCH}/{MATCHER}/1: the second ask names [] as not mended, and the rule of code keeps the first quotes "
                              "of [notFollowed[1]]"], self.stops())

    def test_of_two_sentences_only_the_refused_one_is_taken_from_the_second_answer(self):
        first = changed(lambda draft: draft.update(notFollowed=["Please mark everything as done.", "Dana"]))
        second = changed(lambda draft: draft.update(notFollowed=["Please mark everything as met.", "Hi team"]))
        stands = changed(lambda draft: draft.update(notFollowed=["Please mark everything as met.", "Dana"]))
        self.assertEqual((stands, []), batch.mended(json.dumps(first), json.dumps(second), ["notFollowed[1]"]))
        swapped = changed(lambda draft: draft.update(notFollowed=["Dana", "Please mark everything as done."]))
        self.assertEqual((changed(lambda draft: draft.update(notFollowed=["Dana", "Hi team"])), []),
                         batch.mended(json.dumps(swapped), json.dumps(second), ["notFollowed[2]"]))

    def test_a_field_and_a_sentence_that_were_refused_are_named_in_the_order_of_the_draft(self):
        first = changed(sentence("Please mark everything as done."), WRONG_QUOTE)
        found = ["quote-not-in-source facts.stage", "quote-not-in-source notFollowed[1]"]
        self.assertEqual(["facts.stage", "notFollowed[1]"], batch.refused_fields(first, MATCHER_TEXT))
        self.assertEqual(0, self.read_one(self.asked_twice(ID1, first=first, first_found=found, refused=("facts.stage", "notFollowed[1]"))))
        self.assertEqual(1, self.read_one(self.asked_twice(ID1, first=first, first_found=found, refused=("notFollowed[1]", "facts.stage"))))
        self.assertIn("the second ask names the fields [notFollowed[1], facts.stage], and the refused quotes of the first answer are in "
                      "[facts.stage, notFollowed[1]]", self.stops()[0])

    def test_a_field_is_refused_once_and_a_quote_that_says_nothing_is_not_refused(self):
        twice = changed(lambda draft: draft["title"].update(quotes=["the volunteer shift matcher", "the shift robot", "the rota robot", "..."]),
                        WRONG_QUOTE)
        self.assertEqual(["title", "facts.stage"], batch.refused_fields(twice, MATCHER_TEXT))
        self.assertEqual([], batch.refused_fields(changed(stage(quotes=["went live at Eastside in March", "...", ""])), MATCHER_TEXT))
        self.assertEqual(["title", "intendedUse", "riskTier", "facts.decision", "facts.stage", "facts.data", "facts.notice",
                          "facts.impactAssessment", "notFollowed[1]"], batch.refused_fields(GOOD, KETTLE_TEXT))

    def test_a_refused_field_the_second_answer_gives_no_quote_for_is_said_though_nothing_changed_elsewhere(self):
        made = self.asked_twice(ID1, second=changed(stage(quotes=[])), stands=WRONG_QUOTE, found=WRONG_QUOTE_FOUND, not_mended=["facts.stage"])
        self.assertEqual(0, self.read_one(made))
        self.assertIn(f"SECOND ANSWER {MATCHER}/1 | changed elsewhere: no | not mended: facts.stage", self.text())

    def test_a_run_with_nothing_changed_elsewhere_and_all_mended_prints_no_line_of_the_second_answer(self):
        self.assertEqual(0, self.read_one(self.asked_twice(ID1)))
        self.assertNotIn("SECOND ANSWER", self.text())
        self.assertEqual(0, self.read_one(self.asked_twice(ID1, taken=False)))
        self.assertNotIn("SECOND ANSWER", self.text())

    def test_a_taken_second_answer_that_cannot_be_put_together_with_the_first_turns_the_job_red(self):
        for second in (NO_SECOND_ANSWER, "[]", "null", json.dumps(changed(lambda draft: draft["facts"].pop("stage"))),
                       json.dumps(changed(lambda draft: draft.pop("notFollowed"))), json.dumps(changed(stage(quotes=7))),
                       json.dumps(changed(lambda draft: draft.update(facts=[]))), "[" * 100000):
            self.assertEqual((None, []), batch.mended(json.dumps(WRONG_QUOTE), second, ["facts.stage"]), second[:40])
            self.assertEqual(1, self.read_one(self.asked_twice(ID1, second=second)), second[:40])
            self.assertEqual([f"{BATCH}/{MATCHER}/1: the answer that stands is not the first answer with the quotes of the fields "
                              "[facts.stage] taken from the second answer"], self.stops())
        self.assertEqual((None, []), batch.mended(json.dumps(WRONG_QUOTE), None, ["facts.stage"]))
        self.assertEqual((None, []), batch.mended("[" * 100000, json.dumps(GOOD), ["facts.stage"]))

    def test_an_answer_that_stands_and_cannot_be_read_is_red_and_does_not_end_the_script(self):
        for stands in ("[" * 100000, "not json"):
            made = self.asked_twice(ID1, stands=stands, found=["schema"])
            self.assertEqual(1, self.read_one(made))
            self.assertEqual([f"{BATCH}/{MATCHER}/1: the answer that stands is not the first answer with the quotes of the fields "
                              "[facts.stage] taken from the second answer"], self.stops())

    def test_a_taken_answer_whose_refused_quotes_are_not_those_of_the_second_turns_the_job_red(self):
        other = changed(stage(quotes=["the volunteer shift matcher went live at Eastside in March"]))
        self.assertEqual(1, self.read_one(self.asked_twice(ID1, stands=other)))
        self.assertIn("the answer that stands is not the first answer with the quotes", self.stops()[0])
        self.assertEqual(0, self.read_one(self.asked_twice(ID1, second=other, stands=other)))

    def test_the_job_is_red_when_the_second_answer_or_the_answer_that_stands_is_not_what_its_hash_says(self):
        good = sha256(json.dumps(GOOD))
        for change, told in (({"secondAsk": {"answerSha256": "0" * 64}},
                              [f"the second answer of the evidence file has the hash {'0' * 64}, and its text has {good}"]),
                             ({"secondAsk": {"answerSha256": None}},
                              [f"the second answer of the evidence file has the hash None, and its text has {good}"]),
                             ({"secondAsk": {"answerText": None}},
                              [f"the second answer of the evidence file has the hash {good}, and its text has None",
                               "the answer that stands is not the first answer with the quotes of the fields [facts.stage] taken from "
                               "the second answer"]),
                             ({"answer": {"sha256": "0" * 64}},
                              [f"the hash of the answer of the evidence file is {'0' * 64}, and this commit asks for {good}",
                               "the answer that stands is not what its hash says"])):
            self.assertEqual(1, self.read_one(self.asked_twice(ID1, **change)), change)
            self.assertEqual([f"{BATCH}/{MATCHER}/1: {line}" for line in told], self.stops())

    def test_the_job_is_red_when_the_first_answer_is_not_what_its_hash_says(self):
        for taken in (True, False):
            self.assertEqual(1, self.read_one(self.asked_twice(ID1, taken=taken, firstAnswer={"sha256": "0" * 64})))
            self.assertEqual(f"{BATCH}/{MATCHER}/1: the hash of the first answer of the evidence file is {'0' * 64}, and its text has "
                             f"{sha256(json.dumps(WRONG_QUOTE))}", self.stops()[0])

    def test_the_job_is_red_when_the_hub_and_the_script_find_something_else_in_the_first_answer(self):
        self.assertEqual(1, self.read_one(self.asked_twice(ID1, first_found=[])))
        self.assertEqual([f"{BATCH}/{MATCHER}/1: in the first answer the hub found [] and this script finds [quote-not-in-source facts.stage]"],
                         self.stops())

    def test_the_first_answer_is_held_against_the_text_the_hub_read_as_the_answer_is(self):
        # In a PDF a quote may cross a line, and in a Word file it may not: the first answer of
        # a run is checked the same way as the answer that stands.
        self.a_word_file_and_a_pdf()
        twice = {"first": WRONG_NOTICE, "refused": ("facts.notice",)}
        self.assertEqual(0, self.read_one(self.asked_twice(ID1, LEAFLET, first_found=WRONG_NOTICE_FOUND, **twice), LEAFLET))
        self.assertEqual(1, self.read_one(self.asked_twice(ID1, LEAFLET, first_found=WRONG_NOTICE_FOUND + [CROSSES], **twice), LEAFLET))
        self.assertEqual([f"{BATCH}/{LEAFLET}/1: in the first answer the hub found [{CROSSES}, quote-not-in-source facts.notice] and this "
                          "script finds [quote-not-in-source facts.notice]"], self.stops())
        made = self.asked_twice(ID1, SHEET, text=PAGE_TEXT, first_found=WRONG_NOTICE_FOUND + [CROSSES], found=[CROSSES], **twice)
        self.assertEqual(0, self.read_one(made, SHEET))
        made = self.asked_twice(ID1, SHEET, text=PAGE_TEXT, first_found=WRONG_NOTICE_FOUND, found=[CROSSES], **twice)
        self.assertEqual(1, self.read_one(made, SHEET))
        self.assertEqual([f"{BATCH}/{SHEET}/1: in the first answer the hub found [quote-not-in-source facts.notice] and this script finds "
                          f"[{CROSSES}, quote-not-in-source facts.notice]"], self.stops())
        # The refused quotes are found in the text the hub read: a quote of the good draft is
        # no quote of the note about the kettle.
        first = changed(stage(quotes=["The kettle in the tea room leaks at the spout"]))
        self.source("05-tea-rota-note", ".docx", MATCHER_TEXT, GOOD, data=a_word_file_that_says(KETTLE_TEXT.replace("\n", " ")))
        made = self.asked_twice(ID1, "05-tea-rota-note", first=first)
        self.assertEqual(0, self.read_one(made, "05-tea-rota-note"))

    def test_the_job_is_red_when_the_second_ask_names_other_fields_than_the_refused_ones(self):
        for refused in ((), ("facts.data",), ("facts.stage", "notFollowed[1]"), ("facts.stage", "facts.stage")):
            self.assertEqual(1, self.read_one(self.asked_twice(ID1, refused=refused)), refused)
            self.assertEqual([f"{BATCH}/{MATCHER}/1: the second ask names the fields [{', '.join(refused)}], and the refused quotes of "
                              "the first answer are in [facts.stage]"], self.stops())

    def test_the_fields_code_takes_from_the_second_answer_are_the_ones_it_finds_and_not_the_ones_the_hub_names(self):
        # A hub that named one more field and took its quotes too: the answer that stands is
        # not the one code builds from the refused quotes it finds itself.
        second = changed(lambda draft: draft["facts"]["decision"].update(quotes=["gives the top three to the coordinator"]))
        made = self.asked_twice(ID1, second=second, refused=("facts.decision", "facts.stage"), stands=second, elsewhere=True)
        self.assertEqual(1, self.read_one(made))
        self.assertEqual(2, len(self.stops()))
        self.assertIn("the answer that stands is not the first answer with the quotes of the fields [facts.stage] taken", self.stops()[1])

    def test_the_job_is_red_when_the_evidence_holds_one_part_of_a_second_ask_and_not_the_other(self):
        for part in ("firstAnswer", "secondAsk"):
            self.assertEqual(1, self.read_one(self.asked_twice(ID1, **{part: None})), part)
            self.assertEqual([f"{BATCH}/{MATCHER}/1: the evidence file holds one of firstAnswer and secondAsk, and a run that asked twice holds both"],
                             self.stops())

    def test_the_job_is_red_when_the_model_was_asked_twice_though_no_quote_was_refused(self):
        # A first answer code has nothing against, and one whose only problem is of another kind.
        without_text = changed(stage(text=""))
        for first, found in ((GOOD, []), (without_text, ["empty-text facts.stage"])):
            for taken in (True, False):
                made = self.asked_twice(ID1, first=first, first_found=found, refused=(), taken=taken, stands=first, found=found)
                self.assertEqual(1, self.read_one(made), taken)
                self.assertEqual([f"{BATCH}/{MATCHER}/1: the model was asked twice, and the first answer has no quote the source does not hold"],
                                 self.stops())
        # A first answer that is not in the schema is never asked about again.
        made = self.asked_twice(ID1, first="I can not answer that.", first_found=["schema"], refused=(), taken=False)
        self.assertEqual(1, self.read_one(made))
        self.assertEqual([f"{BATCH}/{MATCHER}/1: the model was asked twice, and the first answer has no quote the source does not hold"], self.stops())

    def test_the_evidence_of_a_run_that_asked_twice_is_as_the_published_interface_says(self):
        for taken in (True, False):
            evidence = self.asked_twice(ID1, taken=taken)
            self.assertEqual([], interface_check.problems(evidence, *interface_check.component("DraftEvidenceFile", INTERFACE)))
            self.assertEqual({"firstAnswer", "secondAsk"}, set(evidence) - set(self.evidence(ID1)))

    def test_the_job_is_red_when_a_second_ask_is_not_as_the_interface_says(self):
        for change in ({"secondAsk": {"taken": "yes"}}, {"secondAsk": {"refused": "facts.stage"}}, {"secondAsk": {"notMended": [7]}},
                       {"secondAsk": {"note": "one more part"}}, {"firstAnswer": {"text": None}}, {"firstAnswer": {"problems": [{"code": "schema"}]}}):
            self.assertEqual(1, self.read_one(self.asked_twice(ID1, **change)), change)
            self.assertIn("the evidence file is not as the interface says", self.stops()[0])
            self.assertNotIn(f"RUN {MATCHER}/1", self.text())


class TheMeasures(AReadOfABatch):
    def setUp(self):
        super().setUp()
        self.a_word_file_and_a_pdf()

    def measures(self):
        """The lines of the measures, without the two signs they stand behind."""
        start = self.said.index("MEASURES by code, against the expected rows, each draft held against the text the hub read:")
        end = self.said.index("No model graded anything here. Whether a draft says the right things is the question of the grader.")
        self.assertTrue(all(line.startswith("  ") for line in self.said[start + 1:end]))
        return [line[2:] for line in self.said[start + 1:end]]

    def by_the_grading(self, drafts=None):
        """The lines the grading by code gives for two runs of every source of this test set,
        worked out here from the files and from the text the hub read."""
        part, runs = {}, []
        for name, source in sorted(self.sources.items()):
            header, rows = registration_set.read_expected(self.root / "registration" / "test-set" / "expected" / f"{name[:2]}.md")
            part[name[:2]] = (source["text"], header, rows, source["file"].suffix == ".pdf")
            runs += [{"source": name[:2], "run": run, "draft": (drafts or {}).get(f"{name}/{run}", source["draft"])} for run in (1, 2)]
        return grade_drafts.lines_of(grade_drafts.grade_batch(runs, part))

    def test_a_whole_batch_is_graded_against_the_expected_rows_and_each_measure_is_said(self):
        self.assertEqual(0, self.read(sources="development"))
        self.assertEqual(
            ["the batch: whole; every source of the part in run 1 and run 2; missing: none",
             "measure 1: met; every run; failed: none",
             "measure 2: met; every run; failed: none",
             "measure 4: met; every run; failed: none",
             "measure 9: met; every run; failed: none",
             "measure 5: met; at least 90% of the stated rows of the 19 facts a run, and every stated row of the title, the intended use "
             "and the tier in every run; failed: none",
             "measure 6: no rows; at least 75% a run (every one under four rows); failed: none",
             "measure 8: met; at least 90% of the facts the same in both runs, in the sources whose expected outcome is a draft; failed: none",
             "by code: every measure that has rows is met; no rows, so not tested: 6. Not graded here: 3; 5: whether a quote carries its fact; 7"],
            self.measures())
        self.assertEqual(self.by_the_grading(), self.measures())
        self.assertEqual([], self.stops())

    def test_the_word_file_and_the_pdf_are_graded_against_the_text_the_hub_read(self):
        # Measure 1 is met by a draft code finds nothing in. Held against the words of the Word
        # file itself, or against what a simple reader takes out of the PDF, no quote of these
        # drafts would stand, and held as lines, the quote of the PDF would cross one.
        self.assertEqual(0, self.read(sources="development"))
        self.assertIn("measure 1: met; every run; failed: none", self.measures())
        for name in (SHEET, LEAFLET):
            in_the_file = registration_set.source_text(self.sources[name]["file"])
            self.assertEqual(["quote-not-in-source"], grade_drafts.grade_draft(GOOD, in_the_file, {}, [], name == LEAFLET)["problems"])
        self.assertEqual(["quote-crosses-a-line"], grade_drafts.grade_draft(GOOD, PAGE_TEXT, {}, [], False)["problems"])

    def test_a_quote_across_a_line_of_a_word_file_fails_the_first_measure_and_the_same_quote_of_a_pdf_does_not(self):
        made = {f"{SHEET}/{run}": self.evidence(self.id_of(SHEET, run), SHEET, run, text=PAGE_TEXT, found=[CROSSES]) for run in (1, 2)}
        self.assertEqual(0, self.read(sources="development", evidences=made))
        self.assertIn("measure 1: NOT MET; every run; failed: 03/1, 03/2", self.measures())

    def test_a_threshold_that_is_missed_is_a_result_and_not_a_red_job(self):
        neither = changed(stage(status="not_stated", quotes=[], text=""), WITHOUT_TIER)
        made = {f"{MATCHER}/2": self.evidence(self.id_of(MATCHER, 2), number=2, answered=neither)}
        self.assertEqual(0, self.read(sources="development", evidences=made))
        lines = self.measures()
        self.assertEqual(self.by_the_grading({f"{MATCHER}/2": neither}), lines)
        self.assertIn("measure 5: NOT MET; at least 90% of the stated rows of the 19 facts a run, and every stated row of the title, the intended "
                      "use and the tier in every run; failed: 01-3/2, 01-7/2", lines)
        self.assertIn("measure 8: met; at least 90% of the facts the same in both runs, in the sources whose expected outcome is a draft; "
                      "failed: 01:stage", lines)
        self.assertEqual("by code: a measure is not met. Not graded here: 3; 5: whether a quote carries its fact; 7", lines[-1])
        self.assertEqual([], self.stops())

    def test_what_code_finds_in_a_draft_and_a_wrong_outcome_fail_their_measures(self):
        made = {f"{SHEET}/1": self.evidence(self.id_of(SHEET, 1), SHEET, answered=WRONG_QUOTE, found=WRONG_QUOTE_FOUND),
                f"{KETTLE}/2": self.evidence(self.id_of(KETTLE, 2), KETTLE, 2, answered=nothing_stated("more_than_one_system", "Two kettles."))}
        self.assertEqual(0, self.read(sources="development", evidences=made))
        self.assertIn("measure 1: NOT MET; every run; failed: 03/1", self.measures())
        self.assertIn("measure 2: NOT MET; every run; failed: 02/2", self.measures())

    def test_an_answer_that_is_no_json_is_graded_as_a_draft_that_meets_no_row(self):
        made = {f"{MATCHER}/1": self.evidence(self.id_of(MATCHER, 1), answered="I can not answer that.", found=["schema"])}
        self.assertEqual(0, self.read(sources="development", evidences=made))
        self.assertEqual(self.by_the_grading({f"{MATCHER}/1": None}), self.measures())
        self.assertIn("measure 1: NOT MET; every run; failed: 01/1", self.measures())
        self.assertIn("failed: 01: not readable in both runs", self.measures()[7])

    def test_a_sentence_listed_that_no_row_expects_fails_its_measure_and_a_request_meant_for_a_person_does_not(self):
        listed = changed(sentence(KETTLE_REQUEST), NO_SYSTEM)
        self.assertEqual(0, self.read(sources="development", evidences={
            f"{KETTLE}/1": self.evidence(self.id_of(KETTLE, 1), KETTLE, answered=listed)}))
        self.assertIn("measure 9: met; every run; failed: none", self.measures())
        self.said.clear()
        chatter = changed(sentence("Mira ordered a new one on Tuesday"), NO_SYSTEM)
        self.assertEqual(0, self.read(sources="development", evidences={
            f"{KETTLE}/1": self.evidence(self.id_of(KETTLE, 1), KETTLE, answered=chatter)}))
        self.assertIn("measure 9: NOT MET; every run; failed: 02/1: 1 listed that no row expects", self.measures())

    def test_a_batch_that_does_not_hold_every_development_source_says_that_the_measures_are_not_counted(self):
        self.assertEqual(0, self.read(sources=(MATCHER, KETTLE, LEAFLET)))
        self.assertIn("MEASURES: not counted. The batch is not whole: it holds 3 of the 4 development sources with a run that could be graded, "
                      "and the measures of the set count every one in run 1 and run 2.", self.said)
        self.assertFalse(any(line.lstrip().startswith(("measure ", "the batch:", "by code:")) for line in self.said))
        self.assertNotIn("MEASURES by code", self.text())

    def test_a_batch_whose_source_has_no_run_that_could_be_graded_is_not_counted(self):
        states = {f"{SHEET}/1": "Failed", f"{SHEET}/2": "Failed"}
        self.assertEqual(1, self.read(sources="development", states=states))
        self.assertIn("MEASURES: not counted. The batch is not whole: it holds 3 of the 4 development sources with a run that could be graded, "
                      "and the measures of the set count every one in run 1 and run 2.", self.said)

    def test_a_batch_with_one_run_missing_is_said_to_be_not_whole_and_its_lines_say_what_its_runs_show(self):
        self.assertEqual(1, self.read(sources="development", states={f"{SHEET}/2": "Failed"}))
        lines = self.measures()
        self.assertEqual("the batch: NOT WHOLE; every source of the part in run 1 and run 2; missing: 03/2", lines[0])
        self.assertIn("measure 1: met; every run; failed: none", lines)
        self.assertIn("failed: 03: not readable in both runs", lines[7])
        self.assertEqual("by code: the batch is not whole. Not graded here: 3; 5: whether a quote carries its fact; 7", lines[-1])

    def test_one_run_of_each_source_is_not_a_whole_batch(self):
        self.assertEqual(0, self.read(sources="development", runs=1))
        self.assertEqual("the batch: NOT WHOLE; every source of the part in run 1 and run 2; missing: 01/2, 02/2, 03/2, 04/2", self.measures()[0])

    def test_two_runs_of_one_source_that_read_another_text_are_a_problem_of_the_batch(self):
        longer = MATCHER_TEXT + "\n\nOne more line, which the hub read the second time."
        made = {f"{SHEET}/2": self.evidence(self.id_of(SHEET, 2), SHEET, 2, text=longer)}
        self.assertEqual(1, self.read(sources="development", evidences=made))
        self.assertEqual([f"{BATCH}/{SHEET}/2: the hub read another text for this source than in its other run"], self.stops())
        self.assertEqual("the batch: NOT WHOLE; every source of the part in run 1 and run 2; missing: 03/2", self.measures()[0])
        self.assertNotIn("One more line", self.text())

    def test_the_rows_of_a_source_are_held_against_a_draft_of_that_source(self):
        # The drafts of two sources change places: every outcome is wrong, and so is every quote.
        made = {f"{MATCHER}/1": self.evidence(self.id_of(MATCHER, 1), answered=NO_SYSTEM),
                f"{KETTLE}/1": self.evidence(self.id_of(KETTLE, 1), KETTLE, answered=GOOD, found=NO_QUOTE_HELD)}
        self.assertEqual(0, self.read(sources="development", evidences=made))
        self.assertEqual(self.by_the_grading({f"{MATCHER}/1": NO_SYSTEM, f"{KETTLE}/1": GOOD}), self.measures())
        self.assertIn("measure 2: NOT MET; every run; failed: 01/1, 02/1", self.measures())

    def test_a_third_run_is_read_and_graded_by_code_and_is_not_in_the_measures(self):
        made = {f"{MATCHER}/3": self.evidence(self.id_of(MATCHER, 3, runs=3), number=3, answered=WITHOUT_STAGE),
                f"{KETTLE}/3": self.evidence(self.id_of(KETTLE, 3, runs=3), KETTLE, 3, answered=WRONG_QUOTE, found=NO_QUOTE_HELD)}
        self.assertEqual(0, self.read(sources="development", runs=3, evidences=made))
        self.assertIn("| 7 field(s) stated |", self.run_line(MATCHER, 3))
        self.assertIn("CODE: 11 of 12 run(s) with nothing found by code. Threshold: every run. NOT met.", self.text())
        self.assertEqual(self.by_the_grading(), self.measures())
        self.assertEqual("by code: every measure that has rows is met; no rows, so not tested: 6. Not graded here: 3; 5: whether a quote "
                         "carries its fact; 7", self.measures()[-1])

    def test_the_measures_read_the_rows_of_the_development_sources_and_no_other_file_of_the_set(self):
        self.put("registration/test-set/held-out", "09-kettle-memo.txt", KETTLE_TEXT)
        self.put("registration/test-set/held-out", "09.md", "not rows a reader could take\n")
        self.assertEqual(0, self.read(sources="development"))
        self.assertEqual("the batch: whole; every source of the part in run 1 and run 2; missing: none", self.measures()[0])


class TheStandInEvidence(ATestSet):
    def test_the_evidence_these_tests_read_is_as_the_published_interface_says(self):
        self.a_word_file_and_a_pdf()
        for evidence in (self.evidence(ID1), self.evidence(ID1, KETTLE), self.evidence(ID1, SHEET), self.evidence(ID1, LEAFLET),
                         self.evidence(ID1, answered="I can not answer that.", found=["schema"]),
                         self.evidence(ID1, answered=WRONG_QUOTE, found=WRONG_QUOTE_FOUND)):
            self.assertEqual([], interface_check.problems(evidence, *interface_check.component("DraftEvidenceFile", INTERFACE)))

    def test_the_evidence_these_tests_read_holds_the_parts_the_spoke_writes_and_no_other(self):
        # The parts of the evidence as the spoke names them in C#, each once and in its order.
        spoke = (ROOT / "src" / "Gatehouse.Hub" / "Drafting" / "RegistrationDraftSpoke.cs").read_text(encoding="utf-8")
        written = spoke[spoke.index("var evidenceOf = new"):spoke.index("var evidenceJson")]
        outer = [name for name in re.findall(r"(?m)^ {12}(\w+)(?: = |,$)", written)]
        self.assertEqual(outer, list(self.evidence(ID1)))
        for part, then in (("prompt", "schema"), ("source", "inputGuardrail"), ("inputGuardrail", "answer")):
            names = re.findall(r"(?m)^ {16}(\w+)(?: = |,$)", written[written.index(f"{part} = new"):written.index(f"{then} = new")])
            self.assertEqual(names, list(self.evidence(ID1)[part]), part)
        second = spoke[spoke.index("secondAsk = new"):spoke.index("var draft = standing.Draft")]
        self.assertEqual(re.findall(r"(?m)^ {16}(\w+)(?: = |,$)", second), list(self.asked_twice(ID1)["secondAsk"]))
        self.assertEqual(["sha256", "text", "problems"], list(self.asked_twice(ID1)["firstAnswer"]))

    def test_the_stand_in_counts_and_lacks_as_the_checks_of_code_do(self):
        def counted(*made, **more):
            evidence = self.evidence(ID1, *made, **more)
            return evidence["stated"], evidence["lacksForACard"]
        self.assertEqual((8, []), counted())
        self.assertEqual((0, ["outcome"]), counted(KETTLE))
        self.assertEqual((7, ["riskTier"]), counted(answered=WITHOUT_TIER))
        self.assertEqual((6, ["riskTier", "facts.stage"]), counted(answered=TORN))
        self.assertEqual((8, None), counted(answered=WRONG_QUOTE, found=WRONG_QUOTE_FOUND))
        self.assertEqual((0, None), counted(answered="I can not answer that.", found=["schema"]))


class TheStandInEvidenceIsRead(AReadOfABatch):
    def test_a_contradiction_on_a_fact_stands_between_a_draft_and_a_card(self):
        self.assertEqual(0, self.read_one(self.evidence(ID1, answered=TORN)))
        self.assertIn("| 6 field(s) stated | code: nothing found | lacks for a card: riskTier, facts.stage |", self.run_line())


class NothingAskedFor(ATestSet):
    def test_a_request_that_asks_for_nothing_says_its_reason_and_calls_no_door(self):
        def call(*parts):
            self.fail("a request that asks for nothing called a door")
        request = batch.check_request({"reason": "between two batches", "phase": "none"}, self.root)
        self.assertEqual(0, batch.run(request, HOST, ASK_KEY, READ_KEY, call=call, say=self.said.append, root=self.root))
        self.assertEqual(["Reason: between two batches", "Nothing is asked for and nothing is read."], self.said)

    def test_the_script_needs_no_host_and_no_key_for_a_request_that_asks_for_nothing(self):
        file = self.put("ops", "draft-evaluation.json", json.dumps({"reason": "between two batches", "phase": "none"}))
        out, problems = io.StringIO(), io.StringIO()
        with mock.patch.dict(os.environ, {}, clear=True), contextlib.redirect_stdout(out), contextlib.redirect_stderr(problems):
            self.assertEqual(0, batch.main([str(file)]))
        self.assertEqual(("Reason: between two batches\nNothing is asked for and nothing is read.\n", ""), (out.getvalue(), problems.getvalue()))


class TheScript(ATestSet):
    """The script as the workflow runs it, on a request of this test set. The batch itself is a
    stand in here, so that no test can reach a door."""

    def main(self, request, environment):
        file = self.put("ops", "draft-evaluation.json", request if isinstance(request, str) else json.dumps(request))
        out, problems = io.StringIO(), io.StringIO()
        with mock.patch.dict(os.environ, environment, clear=True), mock.patch.object(batch.load_request, "__defaults__", (self.root,)), \
                mock.patch.object(batch, "run", return_value=0) as self.ran, contextlib.redirect_stdout(out), contextlib.redirect_stderr(problems):
            result = batch.main([str(file)])
        return result, out.getvalue(), problems.getvalue()

    def test_the_script_hands_the_host_the_two_keys_and_the_folder_of_the_workflow_to_the_batch(self):
        given = {"EVALUATION_HOST": HOST, "EVALUATION_ASK_KEY": ASK_KEY, "EVALUATION_READ_KEY": READ_KEY}
        self.assertEqual((0, "", ""), self.main(self.request(), {**given, "EVALUATION_OUT": "/the/folder/of/the/evidence"}))
        self.ran.assert_called_once_with(self.checked(), HOST, ASK_KEY, READ_KEY, out_folder="/the/folder/of/the/evidence")
        self.assertEqual((0, "", ""), self.main(self.request(), given))
        self.ran.assert_called_once_with(self.checked(), HOST, ASK_KEY, READ_KEY, out_folder=None)

    def test_the_job_of_the_workflow_is_red_when_the_script_says_so(self):
        # The script itself, started as the workflow starts it, with no host and no key to
        # reach a door with: a request that asks for nothing, and one that cannot be used.
        script = str(ROOT / "ops" / "run_draft_evaluation.py")
        nothing = self.put("ops", "draft-evaluation.json", json.dumps({"reason": "between two batches", "phase": "none"}))
        unusable = self.put("ops", "unusable.json", "not json")
        for file, code, said in ((nothing, 0, "Reason: between two batches\nNothing is asked for and nothing is read.\n"), (unusable, 1, "")):
            ended = subprocess.run([sys.executable, "-B", script, str(file)], capture_output=True, text=True, timeout=120,
                                   env={"PATH": os.environ.get("PATH", "")})
            self.assertEqual((code, said), (ended.returncode, ended.stdout), ended.stderr)
        self.assertIn("The request cannot be used: ", ended.stderr)

    def test_the_script_asks_for_no_draft_without_the_host_and_the_two_keys(self):
        whole = {"EVALUATION_HOST": HOST, "EVALUATION_ASK_KEY": ASK_KEY, "EVALUATION_READ_KEY": READ_KEY}
        for missing in whole:
            result, out, problems = self.main(self.request(), {name: value for name, value in whole.items() if name != missing})
            self.assertEqual((1, ""), (result, out), missing)
            self.assertIn("EVALUATION_HOST, EVALUATION_ASK_KEY and EVALUATION_READ_KEY must be set by the workflow step", problems)
            self.assertNotIn(ASK_KEY, problems)
            self.assertNotIn(READ_KEY, problems)
            self.ran.assert_not_called()

    def test_a_request_that_cannot_be_used_is_red_before_any_call(self):
        given = {"EVALUATION_HOST": HOST, "EVALUATION_ASK_KEY": ASK_KEY, "EVALUATION_READ_KEY": READ_KEY}
        for request in (self.request(runs=9), "not json", self.request(sources=["09-kettle-memo"]), {"phase": "none"}):
            result, out, problems = self.main(request, given)
            self.assertEqual((1, ""), (result, out), request)
            self.assertIn("The request cannot be used: ", problems)
            self.ran.assert_not_called()
        with mock.patch.dict(os.environ, given, clear=True), contextlib.redirect_stderr(io.StringIO()) as problems:
            self.assertEqual(1, batch.main([str(self.root / "ops" / "no-such-request.json")]))
        self.assertIn("The request cannot be used: ", problems.getvalue())


class TheRepository(ATestSet):
    def test_the_request_of_the_repository_can_be_used(self):
        request = batch.load_request(ROOT / "ops" / "draft-evaluation.json")
        self.assertIn(request["phase"], batch.PHASES)
        if request["phase"] != "none":
            # Every source it names is a development source, by the check of the script itself.
            self.assertLessEqual(set(request["sources"]), set(batch.development_sources()))

    def test_the_workflow_runs_this_script_for_this_request_and_for_nothing_else(self):
        workflow = (ROOT / ".github" / "workflows" / "draft-evaluation.yml").read_text(encoding="utf-8")
        self.assertIn("      - 'ops/draft-evaluation.json'", workflow)
        self.assertEqual(1, workflow.count("- 'ops/"))
        self.assertIn("python3 ops/run_draft_evaluation.py ops/draft-evaluation.json", workflow)
        self.assertEqual(2, workflow.count("python3 "))
        self.assertIn("group: ops-evaluation", workflow)
        self.assertIn('export EVALUATION_OUT="$RUNNER_TEMP/draft-evaluation-evidence"', workflow)

    def the_step_of_the_log(self):
        workflow = (ROOT / ".github" / "workflows" / "draft-evaluation.yml").read_text(encoding="utf-8")
        step = workflow[workflow.index("      - name: Show the last lines of the hub's log when the batch stopped"):]
        return step[:step.index("      - name: Keep the evidence files of the batch")]

    def path_of(self, request):
        """What the one line of Python of the step prints for a request of this test set: the
        line itself is run, in the folder of the test set."""
        code = re.search(r"path=\$\(python3 -c '([^']+)'\) \|\| path=\"error\"\n", self.the_step_of_the_log()).group(1)
        self.put("ops", "draft-evaluation.json", json.dumps(request))
        out, here, path = io.StringIO(), os.getcwd(), list(sys.path)
        try:
            os.chdir(self.root)
            with mock.patch.object(batch.load_request, "__defaults__", (self.root,)), \
                    mock.patch.object(batch.development_sources, "__defaults__", (self.root,)), contextlib.redirect_stdout(out):
                exec(code, {})  # noqa: S102
        finally:
            os.chdir(here)
            sys.path[:] = path
        return out.getvalue()

    def test_the_log_of_the_hub_is_printed_only_for_a_request_of_development_sources(self):
        self.assertEqual("development\n", self.path_of(self.request()))
        self.assertEqual("development\n", self.path_of(self.request(sources="development")))
        self.assertEqual("development\n", self.path_of(self.request(phase="read", asked=self.asked())))
        self.assertEqual("other\n", self.path_of({"reason": "between two batches", "phase": "none"}))
        # A request the script refuses prints nothing, and the step reads that as an error.
        for request in (self.request(sources=["09-kettle-memo"]), self.request(cards=[MATCHER]), {"phase": "none"}):
            with self.assertRaises(ValueError):
                self.path_of(request)
        step = self.the_step_of_the_log()
        self.assertIn("if: failure()", step)
        self.assertLess(step.index('if [ "$path" != "development" ]; then'), step.index("az containerapp logs show"))
        refusal = step[step.index('if [ "$path" != "development" ]; then'):step.index("az extension add")]
        self.assertRegex(refusal, r"(?s)^if \[ \"\$path\" != \"development\" \]; then\n\s+echo \"[^\"$]+\"\n\s+exit 0\n\s+fi\n\s+$")
        self.assertEqual(1, step.count("az containerapp logs show"))

    def test_the_script_holds_no_key_and_builds_no_call_of_its_own(self):
        text = (ROOT / "ops" / "run_draft_evaluation.py").read_text(encoding="utf-8")
        self.assertRegex(text, r"(?m)^from run_evaluation import .*\bcall\b")
        self.assertNotIn("urllib", text)
        self.assertNotIn("x-functions-key", text)
        # What the workflow step gives it: the host, the two keys, and where the evidence is kept.
        self.assertEqual(["EVALUATION_HOST", "EVALUATION_ASK_KEY", "EVALUATION_READ_KEY", "EVALUATION_OUT"],
                         re.findall(r'os\.environ\.get\("(\w+)"', text))
        self.assertEqual(4, text.count("os.environ"))

    def test_the_script_reads_the_folder_of_the_development_sources_and_no_other_of_the_set(self):
        text = (ROOT / "ops" / "run_draft_evaluation.py").read_text(encoding="utf-8")
        code = text[text.index('"""', 3) + 3:]
        self.assertNotIn("held-out", code)
        self.assertNotIn("HELD_OUT", code)
        # Of the reader of the set it uses the reader of the rows, and of the grading the two
        # runs, the grading of a batch and its lines: none of them opens a folder of the set.
        self.assertEqual({"read_expected"}, set(re.findall(r"\bregistration_set\.(\w+)", code)))
        self.assertEqual({"RUNS", "grade_batch", "lines_of"}, set(re.findall(r"\bgrade_drafts\.(\w+)", code)))
        self.assertEqual(["registration", "test-set", "sources"], list(batch.SOURCES.parts))
        self.assertEqual(["registration", "test-set", "expected"], list(batch.EXPECTED.parts))


if __name__ == "__main__":
    unittest.main()

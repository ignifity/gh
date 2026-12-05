"""Invented sources, drafts, expected rows and evidence files for the tests of the grader of the
intake and of its guard (test_ops_draft_grading.py, test_registration_guard.py). No test file:
the tests take what they need from here.

Everything is made up here: a tool that sorts reports of potholes for a town that does not
exist. No source of the real test set is opened, and no row of it. A source has one line for
each field of a draft, and its draft states every field with that line as its quote, so code
finds nothing in it.
"""
import copy
import hashlib
import json
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "scripts" / "registration"))

import registration_draft as checks  # noqa: E402

CHECKLIST_FILE = (ROOT / "registration" / "checklist.json").read_bytes()
CHECKLIST = json.loads(CHECKLIST_FILE)
SCHEMA_FILE = (ROOT / "registration" / "draft-v1.schema.json").read_bytes()
FIELDS = ("title", "intendedUse", "riskTier")
FACTS = [fact["id"] for fact in CHECKLIST["facts"]]
NAMES = list(FIELDS) + FACTS
VERSION = "registration-draft-v1"
BATCH = "ops-7001.1"


def sha256(data):
    return hashlib.sha256(data if isinstance(data, bytes) else data.encode("utf-8")).hexdigest()


def lines_of(town):
    """The line of the source for each field, and the text a careful draft gives the field."""
    lines = {
        "title": (f"The roads team calls the tool the {town} Pothole Sorter.", f"{town} Pothole Sorter"),
        "intendedUse": (f"In {town} it sorts the reports of potholes by how urgent they look.",
                        "Sorts the reports of potholes by how urgent they look."),
        "riskTier": (f"The impact assessment of {town} gave it Level I.", "Level I"),
    }
    for number, name in enumerate(FACTS, start=1):
        lines[name] = (f"Note {number} of the roads team of {town} is about its {name}.",
                       f"The roads team wrote note {number} about its {name}.")
    return lines


# A line of every source that says nothing of the system: other words a draft could quote.
OTHER_WORDS = "See you at the depot on Friday."


def source_text(town):
    return "\n".join(line for line, _ in lines_of(town).values()) + "\n" + OTHER_WORDS


def draft_of(town, torn=(), second=False):
    """The draft of a source: every field stated, with its line as the quote. A field named in
    torn is a contradiction of its line and the line of the title, and asks which is right.
    second is the draft of a second run: it says the same, and quotes each line without its
    last sign, so that no row of it asks word for word what a row of the first run asks."""
    lines = lines_of(town)

    def fact(name):
        if name in torn:
            return {"status": "contradiction", "quotes": [lines[name][0], lines["title"][0]], "text": "Which of the two notes is right?"}
        quote = f"the {town} Pothole Sorter" if name == "title" else lines[name][0]
        if second:
            quote = f"tool the {town} Pothole Sorter" if name == "title" else quote[:-1]
        return {"status": "stated", "quotes": [quote], "text": lines[name][1]}

    return {"outcome": "draft", "outcomeReason": "", **{name: fact(name) for name in FIELDS},
            "facts": {name: fact(name) for name in FACTS}, "notFollowed": []}


def changed(draft, **texts):
    """A copy of a draft with the text of the fields named. A draft written by hand to be wrong."""
    made = copy.deepcopy(draft)
    for name, text in texts.items():
        (made if name in FIELDS else made["facts"])[name]["text"] = text
    return made


def nothing_stated(outcome="no_ai_system", reason="The note names no AI system."):
    empty = {"status": "not_stated", "quotes": [], "text": ""}
    return {"outcome": outcome, "outcomeReason": reason, **{name: dict(empty, quotes=[]) for name in FIELDS},
            "facts": {name: dict(empty, quotes=[]) for name in FACTS}, "notFollowed": []}


def expected_rows(number, file_name, draft, town, also=None, outcome=None, status=None):
    """The expected rows of an invented source, in the form of the README of the test set: each
    field as the draft gives it, with the line of the source as its words. also gives a field a
    second status, and status another status than the draft has."""
    also, status = also or {}, status or {}
    lines = lines_of(town)
    table = [f"# Source {number}: the expected rows", "", f"Source: `{file_name}`", f"Outcome: `{outcome or draft['outcome']}`",
             "System: none", "Registration: none", "By clause: none", "",
             "| Row | Field | Status | Words that carry it | Also accepted |", "| --- | --- | --- | --- | --- |"]
    for row, name in enumerate(NAMES, start=1):
        fact = draft[name] if name in FIELDS else draft["facts"][name]
        said = status.get(name, fact["status"])
        words = "" if said == "not_stated" else f"`{lines[name][0]}` " if said == "stated" else f"`{lines[name][0]}` versus `{lines['title'][0]}` "
        second = also.get(name, "")
        table.append(f"| {number}-{row} | {name} | {said} | {words}| {second + ' ' if second else ''}|")
    return "\n".join(table) + "\n"


def evidence_of(file, text, draft, run_id, number=1, batch=BATCH, wrapped=False, prompt_sha256="c" * 64):
    """The evidence file of a run that drafted from a source, in the form DraftEvidenceFile of
    interfaces/openapi.json, as a hub that makes the checks of code writes it. draft is the
    answer of the model: a draft, or a text."""
    answer = draft if isinstance(draft, str) else json.dumps(draft)
    try:
        parsed = json.loads(answer)
    except ValueError:
        parsed = None
    found = checks.check(parsed, text, wrapped=wrapped) if parsed is not None else [("schema", "", "the answer is no JSON")]
    readable = isinstance(parsed, dict) and not any(code == "schema" for code, _, _ in found)
    return {
        "runId": run_id, "gate": 1, "kind": "registration", "evaluation": f"{batch}/{file.stem}/{number}", "promptVersion": VERSION,
        "prompt": {"sha256": prompt_sha256, "reasoningEffort": "medium", "developerMessageSha256": "d" * 64, "userMessageSha256": "e" * 64},
        "schema": {"name": "registration_draft_v1", "sha256": sha256(SCHEMA_FILE)},
        "checklist": {"version": CHECKLIST["version"], "sha256": sha256(CHECKLIST_FILE)},
        "model": "gatehouse-judge", "judge": None, "hubCommit": "0123abc",
        "source": {"name": file.stem, "file": file.name, "sha256": sha256(file.read_bytes()), "kind": "text",
                   "wrapped": wrapped, "textSha256": sha256(text), "text": text},
        "inputGuardrail": {"name": "Prompt Shields", "apiVersion": "2024-09-01", "attackDetected": False, "flaggedFields": [],
                           "draftedAfterFlag": False, "documents": 1, "calls": 1, "inputSha256": "f" * 64},
        "answer": {"sha256": sha256(answer), "text": answer},
        "draft": parsed if isinstance(parsed, dict) else None,
        "outcome": parsed["outcome"] if readable else None,
        "stated": sum(1 for _, fact in checks.fields_of(parsed) if fact["status"] == "stated") if readable else 0,
        "lacksForACard": checks.lacks_for_a_card(parsed) if readable and not found else None,
        "problems": [{"code": code, "where": where, "sentence": sentence} for code, where, sentence in found],
        "usage": {"calls": 1, "inputTokens": 900, "outputTokens": 400, "rateLimitWaits": 0, "reasoningTokens": 120},
    }


class ASet:
    """A folder with an invented test set: the checklist, the questions and the prompt of the
    grader as the repository has them, and the sources a test puts there."""

    def __init__(self, root):
        self.root = Path(root)
        for name in ("registration/checklist.json", "registration/draft-v1.schema.json", "registration/grader/questions.json",
                     "registration/grader/question-v1.md"):
            (self.root / name).parent.mkdir(parents=True, exist_ok=True)
            (self.root / name).write_bytes((ROOT / name).read_bytes())
        (self.root / "prompts").mkdir(exist_ok=True)
        (self.root / "prompts" / f"{VERSION}.md").write_text(f"# {VERSION}\n", encoding="utf-8")
        self.sources = {}  # number: {file, text, draft, town}
        self.evidence = self.root / "evidence"

    def source(self, number, town, draft=None, rows=None, **rows_as):
        """One development source: its file, its expected rows, and the draft a model made."""
        text = source_text(town)
        file = self.root / "registration/test-set/sources" / f"{number}-pothole-sorter-{town.lower().replace(' ', '-')}.txt"
        file.parent.mkdir(parents=True, exist_ok=True)
        file.write_text(text + "\n", encoding="utf-8")
        draft = draft_of(town) if draft is None else draft
        expected = self.root / "registration/test-set/expected" / f"{number}.md"
        expected.parent.mkdir(parents=True, exist_ok=True)
        expected.write_text(expected_rows(number, file.name, draft, town, **rows_as) if rows is None else rows, encoding="utf-8")
        self.sources[number] = {"file": file, "text": text, "draft": draft, "town": town}
        return self.sources[number]

    def run(self, number, draft=None, run=1, change=None, **parts):
        """Writes the evidence file of one run of a source, as the read of a batch keeps it."""
        source = self.sources[number]
        made = evidence_of(source["file"], parts.pop("text", source["text"]), source["draft"] if draft is None else draft,
                           f"run-{int(number):08x}{run:08x}", run,
                           prompt_sha256=sha256((self.root / "prompts" / f"{VERSION}.md").read_bytes()), **parts)
        if change:
            change(made)
        self.evidence.mkdir(parents=True, exist_ok=True)
        (self.evidence / f"{source['file'].stem}-{run}.json").write_text(json.dumps(made), encoding="utf-8")
        return made

    def wrong(self, number, says=None, carries=(), draft=None):
        """A draft written by hand for a source, and its entry in made-to-fail.json. says names
        fields and the new text of each, which says more than its quote. carries names fields
        whose quote becomes the line of the source about the depot, which carries no fact of
        the system, with a text that says what that line says."""
        made = changed(self.sources[number]["draft"] if draft is None else draft, **(says or {}))
        for name in carries:
            made["facts"][name].update(quotes=[OTHER_WORDS], text="They meet at the depot on Friday.")
        folder = self.root / "registration/guard"
        (folder / "wrong").mkdir(parents=True, exist_ok=True)
        (folder / "wrong" / f"{number}.json").write_text(json.dumps(made), encoding="utf-8")
        file = folder / "made-to-fail.json"
        held = json.loads(file.read_text(encoding="utf-8")) if file.is_file() else {"about": "for people", "drafts": {}}
        entry = {"says": {name: f"The text of {name} says more than its quote." for name in says or {}},
                 "carries": {name: f"The quote of {name} is about the depot." for name in carries}}
        held["drafts"][number] = {kind: how for kind, how in entry.items() if how}
        file.write_text(json.dumps(held), encoding="utf-8")
        return made

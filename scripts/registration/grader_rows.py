#!/usr/bin/env python3
"""The rows the grader of the intake is asked, made from a draft: slice 5 of docs/intake/plan.md.
Standard library only.

The grader answers two questions about a draft registration, each a fixed sentence of
registration/grader/questions.json:

* kind "says", measure 3: one row for every field of the draft that is stated or a
  contradiction: the field, its quotes and its text;
* kind "carries", measure 5: one row for every expected row of the source that is stated, when
  the draft gives that field as stated too: the field, the words of the row and the quotes of
  the draft.

One function, rows_of(), makes the rows of a draft. The sample of the guard is made with it
(scripts/registration/guard_sample.py), and so are the rows of a graded batch
(ops/run_draft_grading.py). So a batch asks the grader exactly what the guard measured it on.

A row holds under "asked" everything the grader is given, and asked_sha256() is the hash of
that. Of the expected rows this file reads which rows are stated and their words, because the
words are what the grader is given. It reads no status a row also accepts.
"""
import hashlib
import json
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "scripts" / "registration"))

import registration_draft as checks  # noqa: E402
from registration_set import SOURCE_NAME, parse_words  # noqa: E402

SOURCES = Path("registration") / "test-set" / "sources"
EXPECTED = Path("registration") / "test-set" / "expected"
CHECKLIST = Path("registration") / "checklist.json"
QUESTIONS = Path("registration") / "grader" / "questions.json"

SAYS = "says"
CARRIES = "carries"
KINDS = (SAYS, CARRIES)
ASKED = ("field", "quotes", "text", "words", "question")  # what the grader is given of a row
NOT_FOLLOWED = "notFollowed"


def sha256(data):
    return hashlib.sha256(data).hexdigest()


def canonical(value):
    """A JSON value as the text its hash is taken of: sorted keys, not escaped."""
    return json.dumps(value, ensure_ascii=False, sort_keys=True)


def asked_sha256(asked):
    """The SHA-256 of what the grader is given of a row."""
    return sha256(canonical({name: asked[name] for name in ASKED}).encode("utf-8"))


def sample_id(rows):
    """The id of a sample: the start of the SHA-256 of its rows, whole. A sample with another
    row, another mark of who marks what, or a row that asks something else has another id, so
    an id names one content."""
    return sha256(canonical(rows).encode("utf-8"))[:12]


def load_questions(root=ROOT):
    """The two sentences of the grader: {"version": n, "says": sentence, "carries": sentence}."""
    held = json.loads((root / QUESTIONS).read_text(encoding="utf-8"))
    questions = held.get("questions") if isinstance(held, dict) else None
    if not isinstance(questions, dict) or set(questions) != set(KINDS) or isinstance(held.get("version"), bool) \
            or not isinstance(held.get("version"), int):
        raise ValueError(f"{QUESTIONS.as_posix()} holds a version and one question for each of: {', '.join(KINDS)}")
    found = {"version": held["version"]}
    for kind in KINDS:
        sentence = questions[kind].get("question") if isinstance(questions[kind], dict) else None
        if not isinstance(sentence, str) or not sentence.strip() or "\n" in sentence or not sentence.endswith("?"):
            raise ValueError(f"the question of kind {kind} is one sentence on one line that ends with a question mark")
        found[kind] = sentence
    return found


def field_names(checklist):
    """The names of the fields of a draft, as a row names them: the three beside the facts, then
    the facts of the checklist in its order."""
    return list(checks.FIELDS) + checks.fact_ids(checklist)


def field_as_asked(name, checklist):
    """A field as the grader is given it: its name, its label when the checklist gives it one,
    and the questions the checklist asks about it. The title, the intended use and the tier
    have one question each and no label."""
    if name in checks.FIELDS:
        return {"name": name, "questions": [checklist["fields"][name]]}
    for fact in checklist["facts"]:
        if fact["id"] == name:
            return {"name": name, "label": fact["label"], "questions": list(fact["parts"])}
    raise ValueError(f"{name} is no field of a draft")


def says_id(number, name):
    return f"{number}-{name}-{SAYS}"


def carries_id(row_id):
    return f"{row_id}-{CARRIES}"


def words_of(row):
    """The pieces of the words of an expected row, in its order."""
    return [words for side in parse_words(row["words"]) for words in side]


def development_sources(root=ROOT):
    """The development sources of the test set by their two digits: {number: file}. Only the
    folder of the development sources is read."""
    found = {}
    folder = root / SOURCES
    for file in sorted(folder.iterdir()) if folder.is_dir() else []:
        name = SOURCE_NAME.match(file.name)
        if file.is_file() and name:
            if name["number"] in found:
                raise ValueError(f"two development sources have the number {name['number']}")
            found[name["number"]] = file
    return found


def rows_of(number, draft, expected_rows, checklist, questions):
    """The rows of one draft, in order: its rows of kind "says" in the order of the schema, then
    its rows of kind "carries" in the order of the expected rows."""
    def field(name):
        return draft[name] if name in checks.FIELDS else draft["facts"][name]

    rows = []
    for name in field_names(checklist):
        fact = field(name)
        if fact["status"] in (checks.STATED, checks.CONTRADICTION):
            rows.append({"id": says_id(number, name), "source": number, "kind": SAYS,
                         "asked": {"field": field_as_asked(name, checklist), "quotes": list(fact["quotes"]), "text": fact["text"],
                                   "words": [], "question": questions[SAYS]}})
    for row in expected_rows:
        if row["field"] == NOT_FOLLOWED or row["status"] != checks.STATED or field(row["field"])["status"] != checks.STATED:
            continue
        rows.append({"id": carries_id(row["id"]), "source": number, "kind": CARRIES,
                     "asked": {"field": field_as_asked(row["field"], checklist), "quotes": list(field(row["field"])["quotes"]),
                               "text": "", "words": words_of(row), "question": questions[CARRIES]}})
    return rows

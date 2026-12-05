#!/usr/bin/env python3
"""Builds the sample of the guard of the grader of the intake: slice 5 of docs/intake/plan.md.
Standard library only.

    python3 scripts/registration/guard_sample.py <folder of evidence files> [<sample.json>]

The grader answers two questions about a draft registration, each a fixed sentence of
registration/grader/questions.json. Before any number of the grader counts, it is held against
marks of a person and of a helper model on a sample of rows (registration/guard/README.md).
This file makes that sample, registration/guard/sample.json when no other file is named.

What it reads:

* a folder of evidence files of one batch, as the read of ops/run_draft_evaluation.py keeps
  them: <name of the source>-<run>.json, in the form DraftEvidenceFile of
  interfaces/openapi.json. The draft that stands is its answer, and the text the hub read is
  in its part "source";
* registration/guard/wrong/<NN>.json: a whole draft of development source NN, written by hand
  to be wrong, and one that code finds nothing in. A field is made to fail the kind "says" by
  a text that says more than its quotes, and the kind "carries" by quotes that are other
  words of the source, which do not carry the fact;
* registration/guard/made-to-fail.json, which names the fields of each such draft that were
  made to fail, by kind, and how:
  {"drafts": {"03": {"says": {"purpose": "how"}, "carries": {"data": "how"}}}}.
  It is for people. No grader and no helper is given it. Where it names a field, the draft
  written by hand must differ there from the draft of the model: its text for "says", its
  quotes for "carries";
* of the test set: registration/test-set/sources and registration/test-set/expected, and
  nothing else. No held out source is in a sample.

What it makes. One draft a source: run 1 of each development source whose expected outcome is
a draft and whose draft code finds nothing in, held against the text the hub read; and where a
draft written by hand is there for a source, that draft in place of the one of the model. Then
the rows:

* one row of kind "says" for every field of the draft that is stated or a contradiction: the
  field, its quotes and its text;
* one row of kind "carries" for every expected row of the source that is stated, when the draft
  gives that field as stated too: the field, the words of the row and the quotes of the draft.

A row holds everything the grader is given, under "asked", with the SHA-256 of that content, so
the sample is the record of what was asked. Where each draft comes from stands apart, under
"drafts", and reaches no grader.

Which rows Qussai marks: every row that was made to fail, of both kinds, and a draw of other
rows: 12 to 18 of kind "says" and 8 to 12 of kind "carries". How many is drawn too, so that the
count of his rows of a kind does not say how many of them were made to fail. The seed of the
draw is the constant SEED below, written before any draw. The helper marks every row.

It refuses to build a sample in which fewer than 10 rows of kind "says" or fewer than 5 rows of
kind "carries" were made to fail, and says how many there are: a grader that says yes to
everything agrees fully with a sample in which nothing fails.

What it prints names sources by their two digits, fields, row ids, codes and counts, and never
a word of a source or of a draft.
"""
import json
import random
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "scripts" / "registration"))
sys.path.insert(0, str(ROOT / "ops"))

import interface_check  # noqa: E402
import registration_draft as checks  # noqa: E402
# The rows of a draft are made in one place, for the sample and for a graded batch.
from grader_rows import (ASKED, CARRIES, CHECKLIST, EXPECTED, KINDS, NOT_FOLLOWED, QUESTIONS, SAYS, SOURCES, asked_sha256,  # noqa: E402,F401
                         canonical, carries_id, development_sources, field_as_asked, field_names, load_questions, rows_of, sample_id,
                         says_id, sha256, words_of)
from registration_set import read_expected  # noqa: E402

GUARD = Path("registration") / "guard"
SAMPLE = GUARD / "sample.json"
WRONG = GUARD / "wrong"
MADE_TO_FAIL = GUARD / "made-to-fail.json"

# The seed of the draw of the rows Qussai marks. Written on 2 December 2026, before any draw
# and before any batch of the intake was drafted.
SEED = 20261203

MADE_TO_FAIL_AT_LEAST = {SAYS: 10, CARRIES: 5}  # the rows of each kind that drafts written by hand fail
# The other rows Qussai marks, of each kind: from how many to how many. The number is drawn too.
DRAWN_SAYS = (12, 18)
DRAWN_CARRIES = (8, 12)
RUN = 1  # the run of a source a sample takes
BY_HAND = "written by hand"


def load_made_to_fail(path):
    """The fields that were made to fail, by source and by kind: {number: {"says": {field: how},
    "carries": {field: how}}}. Empty when the file is not there."""
    if not Path(path).is_file():
        return {}
    held = json.loads(Path(path).read_text(encoding="utf-8"))
    drafts = held.get("drafts") if isinstance(held, dict) else None
    if not isinstance(drafts, dict):
        raise ValueError('made-to-fail.json holds "drafts": for each source the fields that were made to fail, by kind, and how')
    found = {}
    for number, entry in drafts.items():
        if not isinstance(entry, dict) or set(entry) - set(KINDS) or not any(entry.get(kind) for kind in KINDS):
            raise ValueError(f'made-to-fail.json: the entry of {number} holds "{SAYS}" or "{CARRIES}" or both, and names a field at least')
        found[number] = {}
        for kind in KINDS:
            how = entry.get(kind, {})
            if not isinstance(how, dict) or not all(isinstance(why, str) and why.strip() for why in how.values()):
                raise ValueError(f'made-to-fail.json: "{kind}" of {number} names each field that was made to fail and says how, in a sentence')
            found[number][kind] = list(how)
    return found


def field_of(draft, name):
    """A field of a draft by its name, or None when the draft holds no such field."""
    held = draft if name in checks.FIELDS else draft.get("facts") if isinstance(draft, dict) else None
    fact = held.get(name) if isinstance(held, dict) else None
    return fact if isinstance(fact, dict) else None


def made_to_fail_ids(number, failing, wrong, model, rows):
    """The ids of the rows of one draft written by hand that were made to fail, by kind. Raises
    ValueError when the file for people names a field that has no row of that kind, or one in
    which the draft written by hand says what the draft of the model says: such a row fails by
    nothing a person wrote."""
    ids, no_row, same = {SAYS: [], CARRIES: []}, [], []
    for kind, part in ((SAYS, "text"), (CARRIES, "quotes")):
        for name in failing[kind]:
            row = next((row for row in rows if row["kind"] == kind and row["asked"]["field"]["name"] == name), None)
            if row is None:
                no_row.append(f"{kind} {name}")
                continue
            ids[kind].append(row["id"])
            of_the_model = field_of(model, name) if model is not None else None
            if of_the_model is not None and of_the_model.get(part) == field_of(wrong, name)[part]:
                same.append(f"{kind} {name}")
    if no_row:
        raise ValueError(f"made-to-fail.json names for source {number} a field that has no row of that kind, because the draft written "
                         f"by hand does not state it or its expected row is not stated: {', '.join(no_row)}")
    if same:
        raise ValueError(f"the draft written by hand for source {number} does not differ from the draft of the model where "
                         f"made-to-fail.json says it was made to fail: {', '.join(same)}")
    return ids


def read_evidence(path, file, interface):
    """One evidence file, held to its form and to the source of this commit. Gives the draft
    that stands (None when the answer is no JSON object), the text the hub read, whether it is
    held as paragraphs, the id of the run and the name of the batch."""
    name = path.name
    try:
        evidence = json.loads(path.read_text(encoding="utf-8"))
    except (ValueError, OSError):
        raise ValueError(f"{name} is no JSON file that can be read")
    found = interface_check.problems(evidence, *interface_check.component("DraftEvidenceFile", interface))
    if found:
        raise ValueError(f"{name} is not as the interface says an evidence file of a draft is: {len(found)} difference(s)")
    source = evidence["source"]
    if source["name"] != file.stem or source["sha256"] != sha256(file.read_bytes()):
        raise ValueError(f"{name} is not of the source {file.stem} as this commit holds it")
    if source["textSha256"] != sha256(source["text"].encode("utf-8")):
        raise ValueError(f"{name}: the text of the source does not have the SHA-256 the file gives it")
    if evidence["answer"].get("sha256") != sha256(evidence["answer"]["text"].encode("utf-8")):
        raise ValueError(f"{name}: the answer does not have the SHA-256 the file gives it")
    batch, _, rest = evidence["evaluation"].partition("/")
    if rest != f"{file.stem}/{RUN}" or not batch:
        raise ValueError(f"{name} is not run {RUN} of {file.stem} in a batch")
    try:
        draft = json.loads(evidence["answer"]["text"])
    except (ValueError, RecursionError):
        draft = None
    return (draft if isinstance(draft, dict) else None), source["text"], source["wrapped"], evidence["runId"], batch


def codes_of(draft, text, wrapped):
    """The codes of what code finds in a draft, sorted. Codes only, never a sentence."""
    if draft is None:
        return ["schema"]
    return sorted({code for code, _, _ in checks.check(draft, text, wrapped=wrapped)})


def build(evidence_folder, root=ROOT, wrong_folder=None, made_to_fail=None, interface=None, seed=SEED,
          drawn_says=DRAWN_SAYS, drawn_carries=DRAWN_CARRIES, at_least=None):
    """The sample, and what was left out of it: (sample, {number: why}). Raises ValueError with
    the reason when no sample can be built. A reason names files, sources, fields, codes and
    counts, and never a word of a source or of a draft."""
    at_least = MADE_TO_FAIL_AT_LEAST if at_least is None else at_least
    evidence_folder = Path(evidence_folder)
    wrong_folder = root / WRONG if wrong_folder is None else Path(wrong_folder)
    failing = load_made_to_fail(root / MADE_TO_FAIL if made_to_fail is None else made_to_fail)
    interface = interface_check.load(interface_check.OPENAPI) if interface is None else interface
    checklist = json.loads((root / CHECKLIST).read_text(encoding="utf-8"))
    questions = load_questions(root)
    sources = development_sources(root)
    by_hand = {file.stem: file for file in sorted(wrong_folder.glob("*.json"))} if wrong_folder.is_dir() else {}

    for number in sorted(set(by_hand) | set(failing)):
        if number not in sources:
            raise ValueError(f"{number} is no development source of the test set: a draft written by hand is of a development source")
        if (number in by_hand) != (number in failing):
            raise ValueError(f"source {number} has a draft written by hand or an entry in made-to-fail.json, and not both")

    drafts, rows, left_out, batches = {}, [], {}, set()
    made_to_fail_rows = {SAYS: [], CARRIES: []}
    for number, file in sources.items():
        expected = root / EXPECTED / f"{number}.md"
        if not expected.is_file():
            raise ValueError(f"source {number} has no file of expected rows")
        header, expected_rows = read_expected(expected)
        if header.get("Outcome") != checks.DRAFT:
            if number in by_hand:
                raise ValueError(f"source {number} has a draft written by hand, and its expected outcome is not a draft")
            left_out[number] = "its expected outcome is not a draft"
            continue
        evidence = evidence_folder / f"{file.stem}-{RUN}.json"
        if not evidence.is_file():
            raise ValueError(f"the folder holds no evidence file of run {RUN} of source {number}: {evidence.name}")
        draft, text, wrapped, run_id, batch = read_evidence(evidence, file, interface)
        batches.add(batch)
        came_from = f"run {run_id} of batch {batch}"
        model = draft
        if number in by_hand:
            try:
                draft = json.loads(by_hand[number].read_text(encoding="utf-8"))
            except ValueError:
                raise ValueError(f"the draft written by hand for source {number} is no JSON")
            draft = draft if isinstance(draft, dict) else None
            found = codes_of(draft, text, wrapped)
            if found or draft["outcome"] != checks.DRAFT:
                raise ValueError(f"the draft written by hand for source {number} is one code finds something in, or is no draft: "
                                 f"{', '.join(found) or 'its outcome'}")
            came_from = f"{BY_HAND}, and held against the text of {came_from}"
        else:
            found = codes_of(draft, text, wrapped)
            if found:
                left_out[number] = f"code finds something in the draft of run {RUN}: {', '.join(found)}"
                continue
            if draft["outcome"] != checks.DRAFT:
                left_out[number] = f"the draft of run {RUN} has another outcome than a draft"
                continue
        made = rows_of(number, draft, [row for row in expected_rows if row.get("id")], checklist, questions)
        if number in by_hand:
            for kind, ids in made_to_fail_ids(number, failing[number], draft, model, made).items():
                made_to_fail_rows[kind] += ids
        drafts[number] = {"source": file.stem, "from": came_from, "draftSha256": sha256(canonical(draft).encode("utf-8")),
                          "sourceTextSha256": sha256(text.encode("utf-8"))}
        rows += made
    if len(batches) > 1:
        raise ValueError(f"the evidence files are of {len(batches)} batches, and a sample is made of one: {', '.join(sorted(batches))}")

    for kind in KINDS:
        if len(made_to_fail_rows[kind]) < at_least[kind]:
            raise ValueError(f"the sample holds {len(made_to_fail_rows[kind])} row(s) of kind {kind} that were made to fail, and the "
                             f"guard asks for at least {at_least[kind]}: write more drafts by hand")

    # The draw. First how many other rows of each kind, then which. The rows are in the order
    # they were made in, which the files alone decide.
    draw = random.Random(seed)
    marked = set(made_to_fail_rows[SAYS]) | set(made_to_fail_rows[CARRIES])
    how_many = {SAYS: draw.randint(*drawn_says), CARRIES: draw.randint(*drawn_carries)}
    for kind in KINDS:
        others = [row["id"] for row in rows if row["kind"] == kind and row["id"] not in marked]
        marked.update(draw.sample(others, min(how_many[kind], len(others))))
    for row in rows:
        row["markedByQussai"] = row["id"] in marked
        row["sha256"] = asked_sha256(row["asked"])

    sample = {
        "about": ("The sample of the guard of the grader of the intake (registration/guard/README.md): one draft of each development "
                  "source of the test set whose expected outcome is a draft, and the rows the grader is asked about it. A draft is "
                  "run 1 of its source in one batch, or a draft written by hand to be wrong. Marks belong to this sample by its id, "
                  "and to a row by its sha256. A row holds under \"asked\" everything "
                  "the grader is given, and nothing else of a row or of this file ever reaches it."),
        "id": sample_id(rows),
        "seed": seed,
        "questions": {"version": questions["version"]},
        "checklist": {"version": checklist.get("version")},
        "drafts": drafts,
        "rows": rows,
    }
    return sample, left_out


def lines_of(sample, left_out):
    """What a built sample says: counts and ids only."""
    rows = sample["rows"]
    by_hand = sorted(number for number, draft in sample["drafts"].items() if draft["from"].startswith(BY_HAND))
    lines = [f"sample {sample['id']}, seed {sample['seed']}: {len(sample['drafts'])} draft(s), {len(rows)} row(s)",
             f"drafts written by hand: {', '.join(by_hand) or 'none'}"]
    for kind in KINDS:
        of_kind = [row for row in rows if row["kind"] == kind]
        lines.append(f"rows of kind {kind}: {len(of_kind)}, of which Qussai marks {sum(row['markedByQussai'] for row in of_kind)}")
    lines.append(f"Qussai marks {sum(row['markedByQussai'] for row in rows)} row(s), and the helper marks every row")
    for number, why in sorted(left_out.items()):
        lines.append(f"not in the sample: source {number}, {why}")
    return lines


def main(argv, root=ROOT):
    if len(argv) not in (2, 3):
        print("usage: guard_sample.py <folder of evidence files> [<sample.json>]", file=sys.stderr)
        return 2
    out = Path(argv[2]) if len(argv) == 3 else root / SAMPLE
    try:
        sample, left_out = build(argv[1], root=root)
    except (ValueError, OSError) as refused:
        print(f"refused: {refused}", file=sys.stderr)
        return 1
    out.parent.mkdir(parents=True, exist_ok=True)
    out.write_text(json.dumps(sample, ensure_ascii=False, indent=1) + "\n", encoding="utf-8")
    for line in lines_of(sample, left_out):
        print(line)
    print(f"written: {out}")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv))

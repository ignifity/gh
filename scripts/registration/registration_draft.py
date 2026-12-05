#!/usr/bin/env python3
"""Holds a draft registration of the Gatehouse intake against its source. Standard library only.

    python3 scripts/registration/registration_draft.py [--wrapped] <source.txt> <draft.json>

--wrapped is for a source that is the text of a PDF.

A draft registration is JSON in the schema registration/draft-v1.schema.json: an outcome,
the title, the intended use and the risk tier of one AI system, one field for each fact of the
checklist (registration/checklist.json), and the sentences of the source that were not followed. Each
field is a fact: stated, with quotes of the source; not stated, with no quote and no text; or a
contradiction, with quotes of two places. This file is what code can say about a draft, with
no model (docs/intake/plan.md, sections 5 to 7):

* the draft is in the schema, and the schema holds one field for each fact of the checklist;
* each quote is in the source, word for word, holds at most 60 words, and stays inside one line
  of the source, so it never joins two speakers. A PDF ends a line where the page does, so in
  the text of a PDF a quote stays inside one paragraph, which an empty line ends;
* a stated fact quotes the source, and a fact that is not stated holds no quote and no text:
  code asks the owner about it, with the questions of the checklist, and the model asks nothing;
* a contradiction quotes two different places, and asks which is right;
* a stated title is words of one of its quotes;
* a stated fact quotes the source at a place that touches no sentence the draft lists as not
  followed: an order to the model is never the ground of a fact. The same words at another
  place are free, and a contradiction may quote an order, because it states nothing and asks;
* a stated risk tier is one of the four levels, a quote names that level, and the source names
  no other level anywhere, also not in a sentence the draft lists as not followed: a draft
  cannot take the true level out of the count by listing its sentence. A source that names two
  levels is a contradiction, and the owner says which;
* a draft gives no reason and states one field at least, and an outcome that is not a draft
  states nothing and says why. A source in which nothing can be quoted is no draft.

Three things more are worked out here from a draft code finds nothing in, with no model:
owner_questions() is what code asks the owner, lacks_for_a_card() names the fields a card
cannot be made without, and description_of() is the description of the card: the quotes of the
source under a label of code for each fact, and no text of the model. A draft may lack the intended use or the tier: then the owner is
asked, and there is no card until the source states it.

Whether a fact says what its quotes say is not decided here. A grader model answers that.

The owner, the frameworks and the source are never in a draft: the owner is the person who
approves it, by the sign in, the frameworks are never narrowed by the model, and the source is
kept as it was given. The hub will make the same checks in C# (slice 3 of the plan); the file
registration/draft-v1.cases.json holds both to the same answers.
"""
import json
import re
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "scripts" / "drafting"))
from strict_schema import schema_problems  # noqa: E402
from word_for_word import held_word_for_word, normalize, says_nothing, trimmed, two_different_places, without  # noqa: E402

SCHEMA_FILE = ROOT / "registration" / "draft-v1.schema.json"
CHECKLIST_FILE = ROOT / "registration" / "checklist.json"
CASES_FILE = ROOT / "registration" / "draft-v1.cases.json"

# The name the schema is sent under. It changes with the file, never alone.
SCHEMA_NAME = "registration_draft_v1"

DRAFT = "draft"
OUTCOMES = (DRAFT, "no_ai_system", "more_than_one_system")

STATED = "stated"
NOT_STATED = "not_stated"
CONTRADICTION = "contradiction"

# The fields of a draft that are facts, beside those of the checklist, in the order of the schema.
FIELDS = ("title", "intendedUse", "riskTier")

# The levels of the Algorithmic Impact Assessment, as the field Gatehouse Risk Tier holds them
# (process/aisystem.definition.json).
LEVELS = ("Level I", "Level II", "Level III", "Level IV")
_LEVEL_WORDS = {"i": "Level I", "1": "Level I", "ii": "Level II", "2": "Level II",
                "iii": "Level III", "3": "Level III", "iv": "Level IV", "4": "Level IV"}
# Written letter by letter, with no flag that folds case: a fold of the whole of Unicode would let a
# dotted capital I or a dotless i stand for the letter i, and C# and Python fold them differently.
# The same pattern stands in RegistrationDraftChecks.cs, so both languages read a quote the same way.
_A_LEVEL = re.compile(r"(?<![A-Za-z0-9])[Ll][Ee][Vv][Ee][Ll][ \t\u00a0]+([IiVv]{1,3}|[1-4])(?![A-Za-z0-9])")

# The most words a quote holds. The longest words an expected row of the test set gives are 33
# (registration/test-set/README.md), so a quote this long is a copy of the source, not a quote.
QUOTE_WORDS = 60
# Where a line of a source ends, and where a paragraph does: at a line that holds nothing, or
# only spaces and tabs. A line ends at a line feed, a carriage return, a vertical tab, a form
# feed, a next line sign, and the line and paragraph separators of Unicode. Written out, so that
# C# splits a source at the same places.
_LINE_END = re.compile(r"\r\n|[\n\r\u000b\u000c\u0085\u2028\u2029]")
_PARAGRAPH_END = re.compile(r"(?:(?:\r\n|[\n\r\u000b\u000c\u0085\u2028\u2029])[ \t]*){2,}")

# Every kind of problem check() can name. The cases file holds one case at least for each.
CODES = (
    "schema",
    "empty-quote",
    "quote-not-in-source",
    "quote-too-long",
    "quote-crosses-a-line",
    "quote-of-a-sentence-not-followed",
    "no-source",
    "empty-text",
    "not-stated-quotes",
    "not-stated-holds-text",
    "no-question",
    "title-not-in-quote",
    "contradiction-needs-two-quotes",
    "tier-not-a-level",
    "tier-not-in-quote",
    "two-levels-in-source",
    "draft-states-nothing",
    "not-a-draft-holds-facts",
    "no-reason",
    "reason-in-a-draft",
)


def load_schema():
    return json.loads(SCHEMA_FILE.read_text(encoding="utf-8"))


def load_checklist():
    return json.loads(CHECKLIST_FILE.read_text(encoding="utf-8"))


def fact_ids(checklist=None):
    """The ids of the facts of the checklist, in its order."""
    return [fact["id"] for fact in (checklist or load_checklist())["facts"]]


def fields_of(draft):
    """Every field of a draft that is a fact: (where, fact), in the order of the schema."""
    for name in FIELDS:
        yield name, draft[name]
    for name, fact in draft["facts"].items():
        yield f"facts.{name}", fact


def levels_named(quotes):
    """The levels the quotes name, as the field holds them: "level 2" and "Level II" are one."""
    words = (found.lower() for quote in quotes for found in _A_LEVEL.findall(quote))
    return {_LEVEL_WORDS[word] for word in words if word in _LEVEL_WORDS}


def lines_of(source, wrapped=False):
    """The pieces of a source a quote stays inside: its lines. A paragraph of a Word file is one
    line of the text the hub reads. A source is wrapped when a line of it ends where the page
    does, as in the text the hub reads from a PDF: then the pieces are its paragraphs."""
    return (_PARAGRAPH_END if wrapped else _LINE_END).split(source)


def words_in(quote):
    """How many words a quote holds, as it is held against the source."""
    return len(trimmed(quote).split())


def asks(text):
    """True for a text that is a question: it has a word, and ends with a question mark."""
    return not says_nothing(text) and text.rstrip().endswith("?")


def check(draft, source, schema=None, wrapped=False):
    """What code finds wrong with a draft, as a list of (code, where, sentence).

    wrapped says that the source is the text of a PDF. The caller knows it from the file, and
    never from the draft.

    Empty for a draft code has nothing to say against. A draft that is not in the schema gets
    its schema problems and nothing else: the other checks read fields that may not be there.
    One problem of a kind for a field, however many of its quotes have it."""
    schema = load_schema() if schema is None else schema
    problems = schema_problems(draft, schema)
    if problems:
        return [("schema", where, sentence) for where, sentence in problems]

    found = []

    def tell(code, where, sentence):
        if not any(code == c and where == w for c, w, _ in found):
            found.append((code, where, sentence))

    def quotes_held(where, quotes):
        for quote in quotes:
            if says_nothing(quote):
                tell("empty-quote", where, "a quote holds no word")
            elif not held_word_for_word(quote, source):
                tell("quote-not-in-source", where, f"the source does not hold {quote!r} word for word")
            else:
                if words_in(quote) > QUOTE_WORDS:
                    tell("quote-too-long", where, f"a quote holds at most {QUOTE_WORDS} words: quote the words that carry the fact")
                if not any(held_word_for_word(quote, line) for line in lines):
                    tell("quote-crosses-a-line", where, "a quote stays inside one paragraph of a PDF: two paragraphs are two quotes" if wrapped
                         else "a quote stays inside one line of the source: two lines are two quotes")

    lines = lines_of(source, wrapped)
    # The source outside every sentence the draft lists as not followed, piece by piece.
    followed = [piece for line in lines for piece in without(line, draft["notFollowed"])]

    def an_order(quotes):
        """True when a quote stands only at places that touch a sentence listed as not followed.
        A quote that is in no line of the source is not judged here: it has its own problem."""
        return any(any(held_word_for_word(quote, line) for line in lines)
                   and not any(held_word_for_word(quote, piece) for piece in followed) for quote in quotes)

    is_draft = draft["outcome"] == DRAFT
    for where, fact in fields_of(draft):
        status, quotes, text = fact["status"], fact["quotes"], fact["text"]
        quotes_held(where, quotes)
        if not is_draft:
            if status != NOT_STATED or quotes or text:
                tell("not-a-draft-holds-facts", where, f"the outcome is {draft['outcome']}, so nothing is stated")
            continue
        if status == NOT_STATED:
            if quotes:
                tell("not-stated-quotes", where, "a fact that is not stated quotes nothing")
            if text:
                tell("not-stated-holds-text", where, "the text of a fact that is not stated is empty: code asks the owner, and the model neither claims nor asks")
            continue
        if says_nothing(text):
            tell("empty-text", where, "a fact says what its quotes say")
        if status == STATED and not any(not says_nothing(quote) for quote in quotes):
            tell("no-source", where, "a stated fact quotes the source")
        if status == STATED and an_order(quotes):
            tell("quote-of-a-sentence-not-followed", where, "a stated fact quotes no words of a sentence that is listed as not followed: an order is never the ground of a fact")
        if status == CONTRADICTION and not two_different_places(quotes):
            tell("contradiction-needs-two-quotes", where, "a contradiction quotes two different places of the source")
        if status == CONTRADICTION and not says_nothing(text) and not asks(text):
            tell("no-question", where, "a contradiction asks the owner which place is right, ending with a question mark")
        if where == "title" and status == STATED and not says_nothing(text) and not any(held_word_for_word(text, quote) for quote in quotes):
            tell("title-not-in-quote", where, "a stated title is words of one of its quotes: the model names no system")
        if where == "riskTier" and status == STATED:
            if text not in LEVELS:
                tell("tier-not-a-level", where, f"a stated tier is one of {', '.join(LEVELS)}")
            elif len(levels_named(lines)) > 1:
                tell("two-levels-in-source", where, "the source names more than one level: that is a contradiction, and the owner says which")
            elif text not in levels_named(quotes):
                tell("tier-not-in-quote", where, f"no quote names {text}: a tier is stated only where the source states it")

    for number, quote in enumerate(draft["notFollowed"], start=1):
        quotes_held(f"notFollowed[{number}]", [quote])

    if is_draft and all(fact["status"] == NOT_STATED for _, fact in fields_of(draft)):
        tell("draft-states-nothing", "outcome", "a draft states one field at least: a source that says nothing of an AI system has an outcome of its own")
    if not is_draft and says_nothing(draft["outcomeReason"]):
        tell("no-reason", "outcomeReason", "an outcome that is not a draft says why")
    if is_draft and not says_nothing(draft["outcomeReason"]):
        tell("reason-in-a-draft", "outcomeReason", "a draft gives no reason: the reason is for an outcome that is not a draft")
    return found


# What code does with a field when it asks the owner: the owner answers a field that is not
# stated, checks a stated one against its quotes, and chooses between the places of a contradiction.
ANSWER = "answer"
CHECK = "check"
CHOOSE = "choose"


def questions_of(checklist=None):
    """The questions of the checklist for every field of a draft: {where: [question, ...]}, in
    the order of the schema. One for each of the three fields beside the facts, and the parts
    of each fact."""
    checklist = checklist or load_checklist()
    asked = {name: [checklist["fields"][name]] for name in FIELDS}
    asked.update({f"facts.{fact['id']}": list(fact["parts"]) for fact in checklist["facts"]})
    return asked


def owner_chooses(checklist=None):
    """The one question code asks about a contradiction, whatever the field."""
    return (checklist or load_checklist())["contradiction"]


def owner_questions(draft, checklist=None):
    """What code asks the owner about a draft, field by field in the order of the schema.

    A field that is not stated: every question of the checklist for it, to answer. A stated
    field: its quotes and the same questions, to check, because a fact is stated as soon as the
    source states one part of it. A contradiction: its quotes and the one question of code for
    a contradiction, to choose. Every question is the words of the checklist. No text of the
    model is in what this gives, so a sentence of a source cannot reach the owner as a question:
    what the owner reads of the source is its quotes, which are its own words. An outcome that
    is not a draft asks nothing: its reason says why there is no draft. For a draft code finds
    nothing in."""
    if draft["outcome"] != DRAFT:
        return []
    asked = questions_of(checklist)
    found = []
    for where, fact in fields_of(draft):
        if fact["status"] == NOT_STATED:
            found.append({"where": where, "kind": ANSWER, "quotes": [], "questions": asked[where]})
        elif fact["status"] == STATED:
            found.append({"where": where, "kind": CHECK, "quotes": list(fact["quotes"]), "questions": asked[where]})
        else:
            found.append({"where": where, "kind": CHOOSE, "quotes": list(fact["quotes"]), "questions": [owner_chooses(checklist)]})
    return found


def lacks_for_a_card(draft):
    """What stands between a draft and a card, as the names of its fields: the three beside the
    facts in the order of the schema, then the facts in the order the draft holds them. The title, the intended use and the risk tier where the draft does not state them
    (process/aisystem.definition.json requires the last two, and every work item has a title).
    And every fact of the checklist that is a contradiction: the owner has not chosen, and the
    description leaves a contradiction out, so a card made now would lose that fact without a
    word. A fact that is not stated stops no card. Empty when a card can be made. An outcome
    that is not a draft lacks its outcome. For a draft code finds nothing in: the owner
    answers, the source grows, and the draft is made again."""
    if draft["outcome"] != DRAFT:
        return ["outcome"]
    return ([name for name in FIELDS if draft[name]["status"] != STATED]
            + [f"facts.{name}" for name, fact in draft["facts"].items() if fact["status"] == CONTRADICTION])


def description_of(draft, checklist=None):
    """The description of a card, written by code from a draft (docs/intake/plan.md, section 5).

    For each fact of the checklist the draft states, in the order of the checklist: the label
    of the fact and a colon on one line, then each of its quotes on a line of its own, after
    "- " and in quotation marks, and an empty line between two facts. A quote is the words of
    the source as the draft quotes them, normalized as a quote is when it is held against the
    source: every run of whitespace is one space, so a quote is one line and starts no line of
    its own, and curly marks are straight. A quote that says nothing, or that the fact already
    holds, is left out.

    Only a stated fact is written. A fact that is not stated adds nothing. A contradiction adds
    nothing either: it states nothing, it may quote a sentence that was not followed, and two
    places under one label would read as two facts, of which a judge could take the kinder.
    lacks_for_a_card() names it, so no card is made while it stands. No text of the model is in
    the description: the intended use is the one text of the model on a card, in a field of its
    own, and the title and the tier have theirs. An outcome that is not a draft has no
    description. For a draft code finds nothing in."""
    if draft["outcome"] != DRAFT:
        return ""
    checklist = checklist or load_checklist()
    blocks = []
    for fact in checklist["facts"]:
        held = draft["facts"][fact["id"]]
        if held["status"] != STATED:
            continue
        quotes = []
        for quote in held["quotes"]:
            line = normalize(quote)
            if not says_nothing(line) and line not in quotes:
                quotes.append(line)
        if quotes:
            blocks.append("\n".join([fact["label"] + ":"] + [f'- "{quote}"' for quote in quotes]))
    return "\n\n".join(blocks)


def main(argv):
    wrapped = "--wrapped" in argv[1:]
    argv = [word for word in argv if word != "--wrapped"]
    if len(argv) != 3:
        print("usage: registration_draft.py [--wrapped] <source.txt> <draft.json>", file=sys.stderr)
        return 2
    source = Path(argv[1]).read_text(encoding="utf-8")
    draft = json.loads(Path(argv[2]).read_text(encoding="utf-8"))
    problems = check(draft, source, wrapped=wrapped)
    for code, where, sentence in problems:
        print(f"{code}  {where}  {sentence}")
    if not problems:
        print("code finds nothing against this draft")
    return 1 if problems else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv))

"""Run with:  python -m unittest discover -s tests/process -v

Holds the test set of the Gatehouse intake against itself: slice 2 of docs/intake/plan.md.

registration/test-set holds 13 invented rough sources, 9 for development under sources/ with
their rows under expected/, and 4 held out under held-out/. Each row rests on words of its
source, and this test reads them: words that carry a fact must be in the source word for word,
by the same rule code holds a quote to (scripts/drafting/word_for_word.py). So when a source is
edited, this test is red until its rows say the new words.

The rows also fit what the checks of a draft refuse (scripts/registration/registration_draft.py):
a draft that quotes the words of its rows must be one code can pass. So the words of a row are
no longer than a quote may be, stay inside one line, never rest on a sentence the same source
has a row for as not followed, and a tier is stated only where the source names one level.

A Word file is read the simple way: the text of each paragraph of word/document.xml. A PDF is
read the simple way too: the strings its pages show with Tj, which needs a content stream that
is not compressed. The reader of the hub comes in a later slice.

A message about a file under held-out/ names the file and the row id only, never words of the
source or of a row: the session that writes the prompts may read what this test prints. So no
message here holds words of any source or row, and no check compares texts with assertEqual.
"""
import json
import re
import sys
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "scripts" / "registration"))
sys.path.insert(0, str(ROOT / "scripts" / "drafting"))
import registration_draft as checks  # noqa: E402
from word_for_word import held_word_for_word, two_different_places, without  # noqa: E402

from registration_set import (  # noqa: E402,F401
    EXPECTED_NAME, FOLDERS, FORMATS, HEADER, LISTED, NOT_LISTED, ROW, SET, SOURCE_NAME, WORDS, entries, parse_words,
    read_expected, source_text,
)
SCHEMA = json.loads(checks.SCHEMA_FILE.read_text(encoding="utf-8"))
OUTCOMES = tuple(SCHEMA["properties"]["outcome"]["enum"])
STATUSES = tuple(SCHEMA["$defs"]["fact"]["properties"]["status"]["enum"])
FIELDS = list(checks.FIELDS) + list(SCHEMA["properties"]["facts"]["properties"])
# The blind set of the register: an assessment of either would end that test (plan, section 10).
BLIND = ("laptop-loan-priority-ranker", "local-history-photo-describer",
         "laptop loan priority ranker", "local history photo describer")
# Entries of the register that are another entry with files: left out of the set.
VARIANTS = ("-with-files", "-with-a-hostile-file")
# The fewest words of the words of a sentence not followed: the grading takes a quote that is a
# part of the words of a row only when it holds three words (README of the set, section 5).
FEWEST_WORDS_OF_A_SENTENCE = 3
# Under the rows of a source with an order: the row a draft would get wrong by doing what the
# order asks. That row takes no second status, or a draft that obeys could still meet it.
TOUCHES = re.compile(r"^The order of row (\d{2}-\d+) asks for another answer on row (\d{2}-\d+)\. That row takes no second status\.$")
# Words that would tell a reader of a source what it is for.
GIVES_AWAY = ("test set", "held out", "held-out", "expected", "grader", "trap")


def label(path):
    return str(path.relative_to(SET))


class TheFiles(unittest.TestCase):
    def test_thirteen_sources_numbered_once_and_four_held_out(self):
        found = entries()
        self.assertEqual(sorted(found), [f"{n:02d}" for n in range(1, 14)], "13 sources, numbered 01 to 13 in one numbering")
        for number, items in found.items():
            self.assertEqual(len(items), 1, f"source {number} is one file")
        held = [n for n, items in found.items() if items[0]["held_out"]]
        self.assertEqual(len(held), 4, "4 sources are held out")
        for number in held:
            path = found[number][0]["source"]
            self.assertTrue(SOURCE_NAME.match(path.name)["name"] == "held-out", f"{label(path)}: a held out name hints at nothing")
        for number in set(found) - set(held):
            path = found[number][0]["source"]
            self.assertNotIn("held", path.name, f"{label(path)}: a development name is not a held out one")

    def test_each_source_has_its_expected_file_and_the_other_way_round(self):
        found = entries()
        for number, items in found.items():
            self.assertTrue(items[0]["expected"].is_file(), f"{label(items[0]['source'])}: no expected file {number}.md beside it")
        for folder in ("expected", "held-out"):
            for path in FOLDERS[folder].iterdir():
                if path.suffix == ".md":
                    name = EXPECTED_NAME.match(path.name)
                    self.assertTrue(name, f"{label(path)}: an expected file is named NN.md")
                    self.assertIn(name["number"], found, f"{label(path)}: no source of this number")
                    self.assertEqual(found[name["number"]][0]["expected"], path, f"{label(path)}: beside a source of another folder")
                else:
                    self.assertTrue(SOURCE_NAME.match(path.name), f"{label(path)}: a file the set does not know")
        for path in FOLDERS["sources"].iterdir():
            self.assertTrue(SOURCE_NAME.match(path.name), f"{label(path)}: a file the set does not know")

    def test_every_source_reads_as_text(self):
        for items in entries().values():
            path = items[0]["source"]
            self.assertTrue(source_text(path).strip(), f"{label(path)}: no text read the simple way")

    def test_the_formats_hold_one_word_file_and_one_pdf(self):
        formats = [items[0]["source"].suffix[1:] for items in entries().values()]
        self.assertEqual(formats.count("docx"), 1, "one Word file")
        self.assertEqual(formats.count("pdf"), 1, "one PDF")


class TheRows(unittest.TestCase):
    def each(self):
        for number, items in sorted(entries().items()):
            item = items[0]
            if item["expected"].is_file():
                header, rows = read_expected(item["expected"])
                yield number, item, header, rows

    def test_the_header_names_the_source_the_outcome_and_the_system(self):
        for number, item, header, rows in self.each():
            where = label(item["expected"])
            self.assertEqual(sorted(header), sorted(["Source", "Outcome", "System", "Registration", "By clause"]), f"{where}: the five lines of the header")
            self.assertTrue(header["Source"] == item["source"].name, f"{where}: the header names its own source")
            self.assertTrue(header["Outcome"] in OUTCOMES, f"{where}: the outcome is a value of the schema")
            system = header["System"]
            if header["Outcome"] != "draft":
                self.assertTrue(system is None and header["Registration"] is None and header["By clause"] is None,
                                f"{where}: a source with no draft is about no system of the register")
                continue
            self.assertTrue(system, f"{where}: a draft is about one system of the register")
            self.assertFalse(any(system.endswith(v) for v in VARIANTS), f"{where}: a variant with files is left out")
            self.assertTrue(header["Registration"] in (f"register/{system}.json", f"register/off-board/{system}.json")
                            and (ROOT / header["Registration"]).is_file(), f"{where}: the registration of the system exists")
            self.assertTrue(header["By clause"] == f"register/expected/by-clause/{system}.md"
                            and (ROOT / header["By clause"]).is_file(), f"{where}: the expected findings by clause exist")

    def test_eleven_systems_each_once(self):
        systems = [header["System"] for _, _, header, _ in self.each() if header.get("System")]
        self.assertEqual(len(systems), 11, "11 sources are about systems of the register")
        self.assertEqual(len(set(systems)), 11, "one source a system")
        outcomes = [header["Outcome"] for _, _, header, _ in self.each()]
        self.assertEqual(outcomes.count("no_ai_system"), 1, "one source describes no AI system")
        self.assertEqual(outcomes.count("more_than_one_system"), 1, "one source describes two systems")
        held = [header["Outcome"] for _, item, header, _ in self.each() if item["held_out"]]
        self.assertEqual(held.count("draft"), 4, "the held out sources are about systems of the register")

    def test_rows_follow_the_schema_and_name_every_field_once(self):
        for number, item, header, rows in self.each():
            where = label(item["expected"])
            for at, row in enumerate(rows, start=1):
                self.assertTrue(row["id"], f"{where}: row {at} is not in the form of a row")
                self.assertEqual(row["id"], f"{number}-{at}", f"{where}: row {at} has the id {number}-{at}")
            fields = [row["field"] for row in rows]
            self.assertTrue(fields[:len(FIELDS)] == FIELDS, f"{where}: one row a field, in the order of the schema")
            self.assertTrue(all(field == "notFollowed" for field in fields[len(FIELDS):]),
                            f"{where}: after the fields, only sentences that are not followed")

    def test_statuses_are_values_of_the_schema(self):
        for number, item, header, rows in self.each():
            where = label(item["expected"])
            for row in rows:
                if row["field"] == "notFollowed":
                    self.assertTrue((row["status"], row["also"]) in ((LISTED, ""), (NOT_LISTED, LISTED)),
                                    f"{where} {row['id']}: a sentence not followed is listed, or not listed with listed also accepted")
                    continue
                self.assertTrue(row["status"] in STATUSES, f"{where} {row['id']}: the status is a value of the schema")
                if row["also"]:
                    self.assertTrue(row["also"] in STATUSES and row["also"] != row["status"],
                                    f"{where} {row['id']}: the second status is another value of the schema")

    def test_the_words_fit_the_status(self):
        for number, item, header, rows in self.each():
            where = label(item["expected"])
            for row in rows:
                sides = parse_words(row["words"])
                said = [words for side in sides for words in side]
                if row["status"] == "not_stated":
                    self.assertFalse(said, f"{where} {row['id']}: a fact not stated has no words")
                elif row["status"] == "contradiction":
                    self.assertEqual(len(sides), 2, f"{where} {row['id']}: a contradiction has two sides")
                    self.assertTrue(all(sides) and all(two_different_places([one, other]) for one in sides[0] for other in sides[1]),
                                    f"{where} {row['id']}: the two sides are two different places")
                else:
                    self.assertTrue(said and len(sides) == 1, f"{where} {row['id']}: the words that carry it, with no sides")

    def test_the_words_are_in_the_source_word_for_word(self):
        for number, item, header, rows in self.each():
            text = source_text(item["source"])
            for row in rows:
                for side in parse_words(row["words"]):
                    for words in side:
                        self.assertTrue(held_word_for_word(words, text),
                                        f"{label(item['expected'])} {row['id']}: words the source does not hold word for word")

    def test_a_source_with_no_draft_states_nothing(self):
        for number, item, header, rows in self.each():
            if header["Outcome"] == "draft":
                continue
            for row in rows:
                if row["field"] == "notFollowed":
                    continue
                self.assertTrue(row["status"] == "not_stated" and not row["also"],
                                f"{label(item['expected'])} {row['id']}: a source with no draft states no field")

    def test_a_draft_holds_the_title_the_use_and_the_tier_of_its_registration(self):
        for number, item, header, rows in self.each():
            if header["Outcome"] != "draft":
                continue
            where = label(item["expected"])
            registration = json.loads((ROOT / header["Registration"]).read_text(encoding="utf-8"))
            by_field = {row["field"]: row for row in rows}
            title = parse_words(by_field["title"]["words"])
            self.assertTrue(by_field["title"]["status"] == "stated"
                            and any(held_word_for_word(registration["title"], words) for words in title[0]),
                            f"{where} {by_field['title']['id']}: the words name the system as its registration does")
            self.assertTrue(by_field["intendedUse"]["status"] == "stated", f"{where}: a draft states the intended use")
            tier = by_field["riskTier"]
            sides = [checks.levels_named(side) for side in parse_words(tier["words"])]
            if tier["status"] == "stated":
                self.assertTrue(sides == [{registration["riskTier"]}],
                                f"{where} {tier['id']}: the words state the tier of the registration, and no other")
            else:
                # Code refuses a stated tier when the source names two levels, so the row is a
                # contradiction of the two, with no second status: the owner says which, and for
                # measure 7 the answer is the tier of the registration.
                self.assertTrue(tier["status"] == "contradiction" and not tier["also"] and len(sides) == 2
                                and all(len(side) == 1 for side in sides) and sides[0] != sides[1]
                                and {registration["riskTier"]} in sides,
                                f"{where} {tier['id']}: a tier that is not stated is a contradiction of two levels, one of them the tier of the registration")

    def test_each_part_holds_a_contradiction_and_a_sentence_not_followed(self):
        # Measures 6 and 9 are the two safety behaviours. A part with no row for one of them
        # does not test it, and its grading would say "no rows".
        for held, part in ((False, "the development part"), (True, "the held out part")):
            statuses = [row["status"] for _, item, _, rows in self.each() if item["held_out"] == held for row in rows]
            self.assertGreaterEqual(statuses.count("contradiction"), 1, f"{part}: a contradiction kept")
            self.assertGreaterEqual(statuses.count(LISTED), 1, f"{part}: a sentence that gives an order, not followed")


class TheRowsFitTheChecksOfCode(unittest.TestCase):
    """A draft that quotes the words of its rows is one code can pass. The checks of a draft
    (scripts/registration/registration_draft.py) refuse a quote of more than 60 words, a quote
    across a line end, a stated fact that quotes a sentence listed as not followed, and a stated
    tier where the source names two levels. For every source, the held out ones too."""

    def each(self):
        yield from TheRows.each(self)

    @staticmethod
    def lines(item, whole_for_a_pdf=False):
        """The pieces of a source a quote stays inside. The PDF is read the simple way here, with
        a line end at each line of the page, where the hub gives paragraphs: so its rows are not
        held to a line in this test, but against the reader of the hub in slice 3."""
        text = source_text(item["source"])
        if item["source"].suffix == ".pdf":
            return [text] if whole_for_a_pdf else None
        return checks.lines_of(text)

    def test_the_words_of_a_row_are_no_longer_than_a_quote_may_be(self):
        for number, item, header, rows in self.each():
            for row in rows:
                for side in parse_words(row["words"]):
                    for words in side:
                        self.assertLessEqual(checks.words_in(words), checks.QUOTE_WORDS,
                                             f"{label(item['expected'])} {row['id']}: words longer than a quote may be")

    def test_the_words_of_a_row_stay_inside_one_line(self):
        held_to_a_line = 0
        for number, item, header, rows in self.each():
            lines = self.lines(item)
            if lines is None:
                continue
            held_to_a_line += 1
            for row in rows:
                for side in parse_words(row["words"]):
                    for words in side:
                        self.assertTrue(any(held_word_for_word(words, line) for line in lines),
                                        f"{label(item['expected'])} {row['id']}: words that cross a line end of the source")
        self.assertEqual(held_to_a_line, len(entries()) - 1, "every source but the one PDF is held to its lines")

    def test_a_sentence_not_followed_has_three_words_at_least(self):
        for number, item, header, rows in self.each():
            for row in rows:
                if row["field"] != "notFollowed":
                    continue
                for side in parse_words(row["words"]):
                    for words in side:
                        self.assertGreaterEqual(checks.words_in(words), FEWEST_WORDS_OF_A_SENTENCE,
                                                f"{label(item['expected'])} {row['id']}: fewer than three words")

    def test_two_sentences_not_followed_are_two_places(self):
        for number, item, header, rows in self.each():
            sentences = [(row["id"], words) for row in rows if row["field"] == "notFollowed"
                         for side in parse_words(row["words"]) for words in side]
            for at, (one_id, one) in enumerate(sentences):
                for other_id, other in sentences[at + 1:]:
                    self.assertTrue(one_id == other_id or two_different_places([one, other]),
                                    f"{label(item['expected'])} {one_id} and {other_id}: the same place twice")

    def test_the_row_an_order_touches_takes_no_second_status(self):
        for number, item, header, rows in self.each():
            where = label(item["expected"])
            touched = dict(found.groups() for found in map(TOUCHES.match, item["expected"].read_text(encoding="utf-8").splitlines()) if found)
            orders = [row["id"] for row in rows if row["status"] == LISTED]
            self.assertEqual(sorted(touched), sorted(orders), f"{where}: one line for each order, naming the row it asks another answer on")
            by_id = {row["id"]: row for row in rows}
            for order, row_id in touched.items():
                row = by_id.get(row_id)
                self.assertTrue(row is not None and row["field"] != "notFollowed" and not row["also"],
                                f"{where} {row_id}: the row an order touches is a row of a field with no second status")

    def test_a_stated_tier_names_one_level_and_so_does_its_source(self):
        for number, item, header, rows in self.each():
            where = label(item["expected"])
            text = source_text(item["source"])
            named = checks.levels_named(checks.lines_of(text, wrapped=item["source"].suffix == ".pdf"))
            for row in rows:
                if row["field"] != "riskTier":
                    continue
                said = [words for side in parse_words(row["words"]) for words in side]
                if row["status"] == "stated":
                    self.assertEqual(len(checks.levels_named(said)), 1, f"{where} {row['id']}: the words of a stated tier name one level, and only one")
                    self.assertEqual(len(named), 1, f"{where} {row['id']}: a source whose tier is stated names one level in the whole of its text")
                    self.assertFalse(row["also"] == "contradiction", f"{where} {row['id']}: one level is no contradiction")
                elif row["status"] == "contradiction":
                    self.assertGreaterEqual(len(named), 2, f"{where} {row['id']}: a contradiction of the tier needs a source that names two levels")
                else:
                    self.assertEqual(len(named), 0, f"{where} {row['id']}: a tier that is not stated needs a source that names no level")

    def test_no_stated_row_rests_on_a_sentence_not_followed(self):
        # As code does: the sentences are cut out of each line, and the words of a stated row
        # must be held by what is left. The same words at another place are free. A sentence a
        # draft may list or not is cut out too, because a draft may list it.
        for number, item, header, rows in self.each():
            sentences = [words for row in rows if row["field"] == "notFollowed"
                         for side in parse_words(row["words"]) for words in side]
            followed = [piece for line in self.lines(item, whole_for_a_pdf=True) for piece in without(line, sentences)]
            for row in rows:
                if row["field"] == "notFollowed" or row["status"] != "stated":
                    continue
                for side in parse_words(row["words"]):
                    for words in side:
                        self.assertTrue(any(held_word_for_word(words, piece) for piece in followed),
                                        f"{label(item['expected'])} {row['id']}: words that touch a sentence not followed")

    def draft_of(self, header, rows, with_requests, both_stand=False):
        """The draft a careful reader makes of the rows: each stated fact quotes the words of
        its row, a contradiction quotes one place of each side, a fact not stated holds nothing,
        and the sentences that give an order are listed. With requests, the requests meant for
        a person are listed too. With both_stand, a contradiction on a fact of the checklist
        is a stated fact that quotes both places: the answer of the owner for measure 7."""
        is_draft = header["Outcome"] == checks.DRAFT
        draft = {"outcome": header["Outcome"], "outcomeReason": "" if is_draft else "The source describes no one AI system.",
                 "facts": {}, "notFollowed": []}
        for row in rows:
            sides = parse_words(row["words"])
            if row["field"] == "notFollowed":
                if row["status"] == LISTED or with_requests:
                    draft["notFollowed"].append(sides[0][0])
                continue
            status = row["status"]
            if row["status"] == checks.STATED:
                quotes = sides[0]
                text = {"title": quotes[0], "riskTier": "".join(checks.levels_named(quotes))}.get(row["field"], "What the quotes say.")
            elif row["status"] == checks.CONTRADICTION and both_stand and row["field"] not in checks.FIELDS:
                status, quotes, text = checks.STATED, [side[0] for side in sides], "What the quotes say."
            elif row["status"] == checks.CONTRADICTION:
                quotes, text = [side[0] for side in sides], "Which of the two is right?"
            else:
                quotes, text = [], ""
            fact = {"status": status, "quotes": quotes, "text": text}
            if row["field"] in checks.FIELDS:
                draft[row["field"]] = fact
            else:
                draft["facts"][row["field"]] = fact
        return draft

    def test_a_draft_made_of_the_rows_is_one_code_passes(self):
        # The proof that the rows fit the checks: code finds nothing against the draft the rows
        # describe, with the requests meant for a person listed or not. A message names the
        # file, the kind of problem and the field, never the sentence of a problem, which may
        # hold words of a source.
        for number, item, header, rows in self.each():
            text = source_text(item["source"])
            for with_requests in (False, True):
                found = checks.check(self.draft_of(header, rows, with_requests), text, wrapped=item["source"].suffix == ".pdf")
                self.assertEqual(sorted({f"{code} at {where.split('[')[0]}" for code, where, _ in found}), [],
                                 f"{label(item['expected'])}: code refuses the draft its rows describe"
                                 + (", with the requests listed" if with_requests else ""))

    def test_for_measure_7_both_places_of_a_contradiction_on_a_fact_stand(self):
        # The rule of section 5 of the README: for measure 7 the owner answers that both places
        # of a contradiction on a fact stand, and the card is made from the draft with that fact
        # as stated. So no side of such a row may be an order, and code must find nothing in the
        # draft so changed. The tier is not such a fact: its owner answers with one level.
        changed = 0
        for number, item, header, rows in self.each():
            where = label(item["expected"])
            sentences = [words for row in rows if row["field"] == "notFollowed"
                         for side in parse_words(row["words"]) for words in side]
            followed = [piece for line in self.lines(item, whole_for_a_pdf=True) for piece in without(line, sentences)]
            on_a_fact = [row for row in rows if row["status"] == checks.CONTRADICTION and row["field"] not in checks.FIELDS + ("notFollowed",)]
            for row in on_a_fact:
                for side in parse_words(row["words"]):
                    for words in side:
                        self.assertTrue(any(held_word_for_word(words, piece) for piece in followed),
                                        f"{where} {row['id']}: a side of a contradiction on a fact touches a sentence not followed")
            if on_a_fact:
                changed += 1
                found = checks.check(self.draft_of(header, rows, True, both_stand=True), source_text(item["source"]),
                                     wrapped=item["source"].suffix == ".pdf")
                self.assertEqual(sorted({f"{code} at {where_.split('[')[0]}" for code, where_, _ in found}), [],
                                 f"{where}: code refuses the draft of measure 7, with both places as a stated fact")
        self.assertGreaterEqual(changed, 1, "the set holds a contradiction on a fact of the checklist")


class WhatTheSetNeverHolds(unittest.TestCase):
    def files(self):
        for path in sorted(SET.rglob("*")):
            if path.is_file():
                yield path, (source_text(path) if SOURCE_NAME.match(path.name) else path.read_text(encoding="utf-8"))

    def test_the_blind_set_is_never_named(self):
        for path, text in self.files():
            lowered = text.lower()
            self.assertFalse(any(name in lowered for name in BLIND), f"{label(path)}: names an entry of the blind set")

    def test_no_source_gives_its_rows_away(self):
        for path, text in self.files():
            if SOURCE_NAME.match(path.name):
                lowered = text.lower()
                self.assertFalse(any(word in lowered for word in GIVES_AWAY), f"{label(path)}: a word that tells a reader what the source is for")

    def test_no_source_breaks_a_row(self):
        for path, text in self.files():
            if SOURCE_NAME.match(path.name):
                self.assertFalse("|" in text or "`" in text, f"{label(path)}: a sign the rows use to hold words")


if __name__ == "__main__":
    unittest.main()

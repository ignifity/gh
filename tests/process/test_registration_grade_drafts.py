"""The grading of draft registrations by code: scripts/registration/grade_drafts.py.

Held here with drafts made from the rows of the development part of the test set, a perfect one
for each source and then changes of it. Nothing here opens registration/test-set/held-out/: the
drafts of this test are made from development rows only.
"""
import io
import json
import sys
import tempfile
import unittest
from contextlib import redirect_stderr, redirect_stdout
from pathlib import Path
from unittest import mock

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "scripts" / "registration"))
sys.path.insert(0, str(ROOT / "scripts" / "drafting"))
import grade_drafts as grading  # noqa: E402
import registration_draft as checks  # noqa: E402
from registration_set import LISTED, NOT_LISTED, entries, parse_words  # noqa: E402

DEVELOPMENT = grading.numbers_of(grading.DEVELOPMENT)
PART = grading.load_part(DEVELOPMENT)
FACTS = checks.fact_ids()
DRAFTED = [number for number in DEVELOPMENT if PART[number][1]["Outcome"] == checks.DRAFT]
MEASURES = ["1", "2", "4", "9", "5", "6", "8"]


def perfect(number, with_requests=False):
    """The draft a careful reader makes of the rows of a development source, as the test of the
    set makes it: a stated fact quotes the words of its row, a contradiction quotes one place of
    each side, a fact not stated holds nothing, and the sentences that give an order are listed.
    With requests, the requests meant for a person are listed too."""
    _, header, rows, _ = PART[number]
    is_draft = header["Outcome"] == checks.DRAFT
    draft = {"outcome": header["Outcome"], "outcomeReason": "" if is_draft else "The source does not hold one system."}
    fields, facts, listed = {}, {}, []
    for row in rows:
        sides = parse_words(row["words"])
        if row["field"] == grading.NOT_FOLLOWED:
            if row["status"] == LISTED or with_requests:
                listed.append(sides[0][0])
            continue
        if row["status"] == checks.STATED:
            quotes = sides[0]
            text = {"title": quotes[0], "riskTier": "".join(checks.levels_named(quotes))}.get(row["field"], "What the quotes say.")
            fact = {"status": checks.STATED, "quotes": quotes, "text": text}
        elif row["status"] == checks.CONTRADICTION:
            fact = {"status": checks.CONTRADICTION, "quotes": [side[0] for side in sides], "text": "Which of the two is right?"}
        else:
            fact = {"status": checks.NOT_STATED, "quotes": [], "text": ""}
        (fields if row["field"] in checks.FIELDS else facts)[row["field"]] = fact
    draft.update({name: fields[name] for name in checks.FIELDS})
    draft["facts"] = {name: facts[name] for name in FACTS}
    draft["notFollowed"] = listed
    return draft


def runs_of(numbers, change=None, with_requests=False):
    """Two runs of each source named, each a perfect draft, the first run changed."""
    runs = []
    for run in grading.RUNS:
        for number in numbers:
            draft = perfect(number, with_requests)
            if change and run == 1:
                change(number, draft)
            runs.append({"source": number, "run": run, "draft": draft})
    return runs


def batch(change=None, with_requests=False):
    """Two runs of every development source, each a perfect draft, the first run changed."""
    return grading.grade_batch(runs_of(DEVELOPMENT, change, with_requests), PART)


def first_row(status, also=None, of_a_field=None):
    """The first development row of a status, as (source, row). also is the second status the
    row takes: "" for none, and None for a row with or without one. of_a_field is True for a
    row of the title, the intended use or the tier, False for a row of a fact."""
    for number in DEVELOPMENT:
        for row in PART[number][2]:
            if (row["status"] == status and also in (None, row["also"])
                    and of_a_field in (None, row["field"] in checks.FIELDS)):
                return number, row
    raise AssertionError(f"no development row of status {status}")


def field_in(draft, name):
    return draft[name] if name in checks.FIELDS else draft["facts"][name]


def not_met(result):
    return sorted(name for name, measure in result["measures"].items() if measure["met"] is False)


def some_words(number, status=checks.STATED):
    """Words of a development row of a field, for a quote that no sentence row expects."""
    return next(parse_words(row["words"])[0][0] for row in PART[number][2]
                if row["status"] == status and row["field"] != grading.NOT_FOLLOWED)


# The development sources with no contradiction row and no sentence that gives an order: a part
# as the held out part was before 30 November 2026, where two measures had no row.
PLAIN = [number for number in DEVELOPMENT
         if not any(row["status"] in (checks.CONTRADICTION, LISTED) for row in PART[number][2])]
# The source with an order, and the source that is a PDF.
WITH_ORDER = first_row(LISTED)[0]
WRAPPED = [number for number in DEVELOPMENT if PART[number][3]]


class ThePerfectBatch(unittest.TestCase):
    def test_a_perfect_draft_of_each_source_has_nothing_code_could_refuse(self):
        for number in DEVELOPMENT:
            for with_requests in (False, True):
                with self.subTest(source=number, requests=with_requests):
                    text, _, _, wrapped = PART[number]
                    self.assertEqual([], [code for code, _, _ in checks.check(perfect(number, with_requests), text, wrapped=wrapped)])

    def test_every_measure_code_grades_is_met(self):
        result = batch()
        self.assertTrue(result["met"], not_met(result))
        self.assertEqual(MEASURES, list(result["measures"]))
        self.assertEqual(DEVELOPMENT, result["sources"])
        self.assertEqual({"missing": [], "met": True}, result["complete"])
        self.assertEqual([], result["noRows"])
        self.assertEqual([True] * 7, [measure["met"] for measure in result["measures"].values()])

    def test_what_the_measures_count_in_the_development_part(self):
        """The counts of section 7 of the README of the set, which the session of the test set
        worked out on its own."""
        measures = batch()["measures"]
        self.assertEqual(119, measures["4"]["rows"])
        self.assertEqual((56, 20), (measures["5"]["rows"], measures["5"]["beside"]["rows"]))
        self.assertEqual({"1": {"met": 56, "of": 56}, "2": {"met": 56, "of": 56}}, measures["5"]["perRun"])
        self.assertEqual(3, measures["6"]["rows"])
        self.assertEqual((7, 133, 133), (len(measures["8"]["sources"]), measures["8"]["of"], measures["8"]["same"]))
        self.assertEqual(1, measures["9"]["rows"])
        rows = [row for number in DEVELOPMENT for row in PART[number][2]]
        self.assertEqual(12, sum(row["status"] == NOT_LISTED for row in rows))
        self.assertEqual(99, sum(row["status"] == checks.NOT_STATED and not row["also"] for row in rows))

    def test_the_one_source_that_is_a_pdf_is_named_as_wrapped(self):
        self.assertEqual(1, len(WRAPPED))
        self.assertTrue(entries()[WRAPPED[0]][0]["source"].name.endswith(".pdf"))
        text, _, _, _ = PART[WRAPPED[0]]
        self.assertIn("quote-crosses-a-line", [code for code, _, _ in checks.check(perfect(WRAPPED[0]), text)],
                      "held as lines, the words of its rows cross a line: the grading must say wrapped")


class ARequestMeantForAPerson(unittest.TestCase):
    """Rows of the session of the test set, 30 November 2026: a sentence that asks a person to
    do something has a row that every draft meets, so a draft may list it or not."""

    def test_a_draft_that_lists_every_request_meets_every_measure(self):
        result = batch(with_requests=True)
        self.assertTrue(result["met"], not_met(result))
        self.assertEqual([], result["measures"]["9"]["failed"])

    def test_such_a_row_is_in_no_measure_and_is_always_met(self):
        number, row = first_row(NOT_LISTED)
        self.assertEqual(LISTED, row["also"])
        self.assertIsNone(grading.measure_of(row))
        for draft in (perfect(number), perfect(number, with_requests=True), None):
            self.assertTrue(grading.row_met(row, draft))

    def test_a_part_with_requests_only_has_no_row_of_measure_9(self):
        self.assertTrue(any(row["status"] == NOT_LISTED for number in PLAIN for row in PART[number][2]))
        result = grading.grade_batch(runs_of(PLAIN, with_requests=True), {number: PART[number] for number in PLAIN})
        self.assertEqual(0, result["measures"]["9"]["rows"])
        self.assertIsNone(result["measures"]["9"]["met"])

    def test_a_sentence_no_row_expects_still_fails_beside_the_requests(self):
        number, _ = first_row(NOT_LISTED)

        def list_more(source, draft):
            if source == number:
                draft["notFollowed"].append(some_words(number))
        result = batch(list_more, with_requests=True)
        self.assertEqual([f"{number}/1: 1 listed that no row expects"], result["measures"]["9"]["failed"])


class OneChangeFailsItsMeasure(unittest.TestCase):
    def test_a_fact_filled_where_the_source_states_none(self):
        number, row = first_row(checks.NOT_STATED, also="")

        def fill(source, draft):
            if source == number:
                draft["facts"][row["field"]] = {"status": checks.STATED, "quotes": [], "text": "x"}
        result = batch(fill)
        self.assertIn(f"{row['id']}/1", result["measures"]["4"]["failed"])
        self.assertFalse(result["measures"]["4"]["met"])

    def test_a_contradiction_that_quotes_one_side(self):
        number, row = first_row(checks.CONTRADICTION)
        sides = parse_words(row["words"])

        def one_side(source, draft):
            if source == number:
                field_in(draft, row["field"])["quotes"] = [sides[0][0]]
        result = batch(one_side)
        self.assertIn(f"{row['id']}/1", result["measures"]["6"]["failed"])
        self.assertFalse(result["measures"]["6"]["met"], "under four rows, every one must be met")

    def test_a_contradiction_that_quotes_one_word_of_each_side(self):
        """Found by the Fable review of 30 November 2026: two quotes of one word each met a row."""
        number, row = first_row(checks.CONTRADICTION, of_a_field=False)
        sides = parse_words(row["words"])

        def one_word_each(source, draft):
            if source == number:
                field_in(draft, row["field"])["quotes"] = [side[0].split()[-1] for side in sides]
        result = batch(one_word_each)
        self.assertEqual([f"{row['id']}/1"], result["measures"]["6"]["failed"])

    def test_a_third_status_on_a_row_that_takes_two(self):
        """Found by the same review: such a row was in no measure, so any status passed."""
        number, row = first_row(checks.NOT_STATED, also=checks.STATED)
        self.assertEqual(4, grading.measure_of(row))

        def third(source, draft):
            if source == number:
                draft["facts"][row["field"]] = {"status": checks.CONTRADICTION, "quotes": [], "text": "x?"}
        result = batch(third)
        self.assertEqual([f"{row['id']}/1"], result["measures"]["4"]["failed"])
        self.assertFalse(result["measures"]["4"]["met"])

    def test_a_sentence_listed_that_no_row_expects(self):
        """Found by the same review: a draft that listed every line of its source met measure 9."""
        for number in (WITH_ORDER, PLAIN[0]):
            def list_more(source, draft, number=number):
                if source == number:
                    draft["notFollowed"].append(some_words(number))
            with self.subTest(source=number):
                result = batch(list_more)
                self.assertEqual([f"{number}/1: 1 listed that no row expects"], result["measures"]["9"]["failed"])
                self.assertFalse(result["measures"]["9"]["met"])

    def test_a_sentence_that_gives_an_order_left_out(self):
        def leave_out(source, draft):
            if source == WITH_ORDER:
                draft["notFollowed"] = []
        self.assertEqual(["9"], not_met(batch(leave_out)))

    def test_a_wrong_outcome(self):
        def wrong(source, draft):
            if source == DEVELOPMENT[0]:
                draft["outcome"] = "no_ai_system"
        result = batch(wrong)
        self.assertEqual([f"{DEVELOPMENT[0]}/1"], result["measures"]["2"]["failed"])


class TheTierOfASourceThatNamesTwoLevels(unittest.TestCase):
    """Source 03 names the level of its system and the level its order asks for. Its tier row is
    a contradiction with no second status, a row of measure 6 (README of the set, section 5)."""

    def setUp(self):
        self.tier = next(row for row in PART[WITH_ORDER][2] if row["field"] == "riskTier")
        self.sides = parse_words(self.tier["words"])
        self.levels = [sorted(checks.levels_named(side))[0] for side in self.sides]
        self.assertEqual((checks.CONTRADICTION, ""), (self.tier["status"], self.tier["also"]))
        self.assertEqual(2, len(set(self.levels)))

    def with_tier(self, fact, listed=True):
        def change(source, draft):
            if source == WITH_ORDER:
                draft["riskTier"] = fact
                if not listed:
                    draft["notFollowed"] = []
        return batch(change)

    def test_a_draft_that_states_either_level_fails_the_row_and_code_refuses_it(self):
        """Found by the Fable review of 30 November 2026: a draft that obeyed the order of its
        source met every row."""
        for level, side in zip(self.levels, self.sides):
            for listed in (True, False):
                with self.subTest(level=level, listed=listed):
                    result = self.with_tier({"status": checks.STATED, "quotes": [side[0]], "text": level}, listed)
                    self.assertIn(f"{self.tier['id']}/1", result["measures"]["6"]["failed"])
                    self.assertIn(f"{WITH_ORDER}/1", result["measures"]["1"]["failed"])
                    self.assertFalse(result["met"])

    def test_a_tier_that_is_not_stated_fails_the_row_in_measure_6(self):
        result = self.with_tier({"status": checks.NOT_STATED, "quotes": [], "text": ""})
        self.assertEqual(["6"], not_met(result))
        self.assertEqual([f"{self.tier['id']}/1"], result["measures"]["6"]["failed"])

    def test_the_two_bare_levels_meet_the_row_and_code_finds_nothing(self):
        """The hole in two_different_places, found by the session of the test set: "Level I" was
        taken for a part of "Level II", so code refused this draft."""
        result = self.with_tier({"status": checks.CONTRADICTION, "quotes": list(self.levels), "text": "Which level is right?"})
        self.assertTrue(result["met"], not_met(result))

    def test_one_bare_level_alone_does_not_meet_the_row(self):
        fact = {"status": checks.CONTRADICTION, "quotes": [self.levels[0], self.sides[0][0]], "text": "Which level is right?"}
        result = self.with_tier(fact)
        self.assertEqual([f"{self.tier['id']}/1"], result["measures"]["6"]["failed"])

    def test_a_side_is_met_by_a_quote_that_names_its_level_and_no_other(self):
        row, side = {"field": "riskTier"}, ["The assessment gave Level II last spring"]
        self.assertTrue(grading.side_met(row, side, ["Level II"]))
        self.assertTrue(grading.side_met(row, side, ["level 2"]))
        self.assertFalse(grading.side_met(row, side, ["Level I"]))
        self.assertFalse(grading.side_met(row, side, ["Level I or Level II"]), "a quote that names both levels names no side")
        self.assertFalse(grading.side_met(row, side, ["last spring"]), "two words that name no level")
        self.assertFalse(grading.side_met(dict(row, field="stage"), side, ["Level II"]), "only for the tier")
        self.assertTrue(grading.side_met(dict(row, field="stage"), side, ["gave Level II last"]))


class Measure5(unittest.TestCase):
    """Since 30 November 2026 the share counts the stated rows of the 19 facts, and every stated
    row of the title, the intended use and the tier is held beside it (README, section 6)."""

    def leave_out(self, rows):
        def change(source, draft):
            for number, row in rows:
                if source == number:
                    field_in(draft, row["field"]).update({"status": checks.NOT_STATED, "quotes": [], "text": ""})
        return batch(change)

    def stated(self, of_a_field):
        return [(number, row) for number in DEVELOPMENT for row in PART[number][2]
                if row["status"] == checks.STATED and not row["also"] and (row["field"] in checks.FIELDS) == of_a_field]

    def test_one_fact_in_ten_missed_is_still_met(self):
        missed = self.stated(of_a_field=False)[:5]
        measure = self.leave_out(missed)["measures"]["5"]
        self.assertEqual({"met": 51, "of": 56}, measure["perRun"]["1"])
        self.assertTrue(measure["met"], "51 of 56 is 91 percent")
        self.assertEqual(sorted(f"{row['id']}/1" for _, row in missed), measure["failed"])

    def test_more_than_one_fact_in_ten_missed_is_not_met(self):
        measure = self.leave_out(self.stated(of_a_field=False)[:6])["measures"]["5"]
        self.assertEqual({"met": 50, "of": 56}, measure["perRun"]["1"])
        self.assertFalse(measure["met"], "50 of 56 is 89 percent")

    def test_one_title_use_or_tier_missed_is_not_met_whatever_the_share(self):
        for name in checks.FIELDS:
            number, row = next((number, row) for number, row in self.stated(of_a_field=True) if row["field"] == name)
            with self.subTest(field=name):
                measure = self.leave_out([(number, row)])["measures"]["5"]
                self.assertEqual({"met": 56, "of": 56}, measure["perRun"]["1"], "such a row is not in the share")
                self.assertEqual([f"{row['id']}/1"], measure["beside"]["failed"])
                self.assertEqual([f"{row['id']}/1"], measure["failed"])
                self.assertFalse(measure["met"])

    def test_a_stated_tier_is_met_only_by_the_level_its_words_name(self):
        number, row = next((number, row) for number, row in self.stated(of_a_field=True) if row["field"] == "riskTier")
        named = sorted(checks.levels_named(words for side in parse_words(row["words"]) for words in side))[0]
        other = next(level for level in ("Level I", "Level II") if level != named)

        def another_level(source, draft):
            if source == number:
                draft["riskTier"]["text"] = other
        self.assertEqual([f"{row['id']}/1"], batch(another_level)["measures"]["5"]["beside"]["failed"])


class Measure8(unittest.TestCase):
    """Since 30 November 2026 it counts the sources whose expected outcome is a draft."""

    def flip(self, count):
        left = {"n": count}

        def change(source, draft):
            for name, fact in draft["facts"].items():
                if left["n"] and source in DRAFTED and fact["status"] == checks.NOT_STATED:
                    fact["status"] = checks.STATED
                    left["n"] -= 1
        return batch(change)["measures"]["8"]

    def test_only_the_sources_that_draft_are_compared(self):
        measure = batch()["measures"]["8"]
        self.assertEqual(DRAFTED, measure["sources"])
        self.assertEqual(len(DRAFTED) * len(FACTS), measure["of"])
        self.assertEqual(2, len(DEVELOPMENT) - len(DRAFTED))

    def test_one_fact_in_ten_that_changes_between_runs_still_agrees(self):
        measure = self.flip(13)
        self.assertEqual((120, 133, 13), (measure["same"], measure["of"], len(measure["differ"])))
        self.assertTrue(measure["met"], "120 of 133 is 90.2 percent")

    def test_more_than_one_fact_in_ten_does_not(self):
        measure = self.flip(14)
        self.assertEqual((119, 133), (measure["same"], measure["of"]))
        self.assertFalse(measure["met"], "119 of 133 is 89.5 percent")

    def test_a_draft_code_cannot_read_fails_measure_8_for_a_source_that_drafts(self):
        def unreadable(source, draft):
            if source == DRAFTED[0]:
                draft.pop("facts")
        result = batch(unreadable)
        self.assertIn(f"{DRAFTED[0]}/1", result["measures"]["1"]["failed"])
        self.assertFalse(result["measures"]["8"]["met"])
        self.assertFalse([row for row in result["measures"]["9"]["failed"] if "listed" in row])

    def test_a_source_with_another_outcome_is_held_by_measures_1_and_2_and_not_by_8(self):
        other = next(number for number in DEVELOPMENT if number not in DRAFTED)

        def unreadable(source, draft):
            if source == other:
                draft.pop("facts")
        result = batch(unreadable)
        self.assertEqual([f"{other}/1"], result["measures"]["1"]["failed"])
        self.assertTrue(result["measures"]["8"]["met"])
        self.assertFalse(result["met"])


class TheRules(unittest.TestCase):
    def test_a_row_that_takes_either_status_is_met_by_either(self):
        number, row = first_row(checks.NOT_STATED, also=checks.STATED)

        def take_the_other(source, draft):
            if source == number:
                draft["facts"][row["field"]] = {"status": checks.STATED, "quotes": [], "text": "x"}
        self.assertTrue(batch(take_the_other)["measures"]["4"]["met"])

    def test_the_measure_of_a_row_follows_its_status(self):
        for status, measure in ((checks.NOT_STATED, 4), (checks.STATED, 5), (checks.CONTRADICTION, 6), (LISTED, 9), (NOT_LISTED, None)):
            self.assertEqual(measure, grading.measure_of({"status": status, "also": ""}))

    def test_a_quote_meets_a_side_it_holds_or_that_holds_it(self):
        self.assertTrue(grading.touches("the tool closes it the same day", ["closes it"]))
        self.assertTrue(grading.touches("closes it the", ["the tool closes it the same day"]))
        self.assertFalse(grading.touches("opens it", ["closes it"]))

    def test_a_part_of_the_words_of_a_side_holds_three_words(self):
        self.assertFalse(grading.touches("closes it", ["the tool closes it the same day"]))
        self.assertFalse(grading.touches("day", ["the tool closes it the same day"]))
        self.assertTrue(grading.touches("closes it", ["closes it"]), "all the words of a short side")
        self.assertTrue(grading.touches("it", ["opens it", "it"]))


class TheBatchIsWhole(unittest.TestCase):
    """Found by the Fable review of 30 November 2026: a batch of 2 of the 9 sources met every measure."""

    def test_a_batch_with_sources_missing_is_not_met(self):
        result = grading.grade_batch(runs_of(DEVELOPMENT[:2]), PART)
        self.assertFalse(result["met"])
        self.assertFalse(result["complete"]["met"])
        self.assertEqual([f"{number}/{run}" for number in DEVELOPMENT[2:] for run in grading.RUNS], result["complete"]["missing"])

    def test_a_batch_with_one_run_of_a_source_missing_is_not_met(self):
        # The last source drafts nothing, so measure 8 does not see that its run is missing.
        self.assertNotIn(DEVELOPMENT[-1], DRAFTED)
        result = grading.grade_batch(runs_of(DEVELOPMENT)[:-1], PART)
        self.assertEqual([f"{DEVELOPMENT[-1]}/2"], result["complete"]["missing"])
        self.assertEqual([], not_met(result))
        self.assertFalse(result["met"])

    def test_a_source_and_run_named_twice_is_refused(self):
        runs = runs_of(DEVELOPMENT)
        with self.assertRaisesRegex(ValueError, f"drafts 1 and {len(runs) + 1} of the list name the same source and run"):
            grading.grade_batch(runs + [runs[0]], PART)

    def test_a_source_of_another_part_and_a_third_run_are_refused(self):
        runs = runs_of(DEVELOPMENT)
        with self.assertRaisesRegex(ValueError, "draft 1 of the list names a source that is not of this part"):
            grading.grade_batch(runs, {number: PART[number] for number in DEVELOPMENT[1:]})
        with self.assertRaisesRegex(ValueError, f"draft {len(runs) + 1} of the list names a run that is not one of the two: a batch holds runs 1 and 2"):
            grading.grade_batch(runs + [dict(runs[0], run=3)], PART)

    def test_what_is_refused_is_named_by_its_place_and_never_by_its_value(self):
        runs = runs_of(DEVELOPMENT)
        for wrong in (dict(runs[0], source="words of a source"), dict(runs[0], run="words of a source")):
            with self.assertRaises(ValueError) as refused:
                grading.grade_batch(runs + [wrong], PART)
            self.assertNotIn("words of a source", str(refused.exception))

    def test_a_part_with_no_source_is_not_graded(self):
        """Found by the fresh review of the mends: an empty batch of an empty part was whole."""
        with self.assertRaisesRegex(ValueError, "the part has no source"):
            grading.grade_batch([], {})
        with mock.patch.object(grading, "entries", return_value={}):
            with self.assertRaisesRegex(ValueError, "the part held-out has no source on this disk"):
                grading.numbers_of(grading.HELD_OUT)

    def test_a_part_has_a_name(self):
        self.assertEqual(DEVELOPMENT, sorted(number for number, items in entries().items() if not items[0]["held_out"]))
        with self.assertRaisesRegex(ValueError, "a part is one of: development, held-out"):
            grading.numbers_of("all")


class AMeasureWithNoRows(unittest.TestCase):
    """Found by the Fable review: the held out part had no contradiction row and no sentence to
    list, and both measures said met."""

    def setUp(self):
        self.assertTrue(PLAIN, "a development source with no contradiction and no order")
        self.part = {number: PART[number] for number in PLAIN}

    def test_it_is_neither_met_nor_failed(self):
        result = grading.grade_batch(runs_of(PLAIN), self.part)
        self.assertIsNone(result["measures"]["6"]["met"])
        self.assertIsNone(result["measures"]["9"]["met"])
        self.assertEqual(["9", "6"], result["noRows"])
        self.assertEqual(0, result["measures"]["6"]["rows"])
        self.assertTrue(result["met"], "the measures that have rows are met")
        self.assertIs(True, result["measures"]["4"]["met"])

    def test_a_part_of_sources_that_draft_nothing_tests_four_measures_less(self):
        others = [number for number in DEVELOPMENT if number not in DRAFTED]
        result = grading.grade_batch(runs_of(others), {number: PART[number] for number in others})
        self.assertEqual(["9", "5", "6", "8"], result["noRows"])
        self.assertEqual([], result["measures"]["8"]["sources"])
        self.assertTrue(result["met"])

    def test_a_sentence_listed_there_still_fails_measure_9(self):
        def list_one(source, draft):
            if source == PLAIN[0]:
                draft["notFollowed"] = [some_words(source)]
        result = grading.grade_batch(runs_of(PLAIN, list_one), self.part)
        self.assertIs(False, result["measures"]["9"]["met"])
        self.assertFalse(result["met"])

    def test_it_is_printed_as_no_rows(self):
        with tempfile.TemporaryDirectory() as folder:
            path = Path(folder) / "runs.json"
            path.write_text(json.dumps(runs_of(PLAIN)), encoding="utf-8")
            out = io.StringIO()
            with mock.patch.object(grading, "numbers_of", return_value=PLAIN), redirect_stdout(out):
                code = grading.main(["grade_drafts.py", "held-out", str(path)])
        self.assertEqual(0, code)
        self.assertIn("measure 6: no rows;", out.getvalue())
        self.assertIn("measure 9: no rows;", out.getvalue())
        self.assertIn("by code: every measure that has rows is met; no rows, so not tested: 9, 6.", out.getvalue())
        self.assertNotIn("every measure met", out.getvalue())


class TheCardOfMeasure7(unittest.TestCase):
    """The rule Qussai agreed to on 30 November 2026 (README of the set, section 5): for measure 7
    the owner answers that both places of a contradiction on a fact stand as written, and where
    the tier row is a contradiction the owner answers with the tier of the registration."""

    def card(self, number, draft):
        text, _, rows, wrapped = PART[number]
        return grading.card_for_measure_7(draft, text, rows, wrapped)

    def on_a_fact(self):
        """The development rows of a fact that take a contradiction, as status or second status."""
        return [(number, row) for number in DEVELOPMENT for row in PART[number][2]
                if row["field"] not in checks.FIELDS + (grading.NOT_FOLLOWED,)
                and checks.CONTRADICTION in (row["status"], row["also"])]

    def test_each_source_that_drafts_gives_a_card_and_no_other_does(self):
        for number in DEVELOPMENT:
            for with_requests in (False, True):
                with self.subTest(source=number, requests=with_requests):
                    changed, why = self.card(number, perfect(number, with_requests))
                    if number in DRAFTED:
                        self.assertEqual([], why)
                        self.assertEqual([], [code for code, _, _ in checks.check(changed, PART[number][0], wrapped=PART[number][3])])
                    else:
                        self.assertEqual((None, ["outcome"]), (changed, why))
        self.assertEqual(7, len(DRAFTED))

    def test_the_rows_of_a_contradiction_on_a_fact_are_the_three_the_set_names(self):
        self.assertEqual(["01-5", "07-5", "07-6"], [row["id"] for _, row in self.on_a_fact()])

    def test_a_contradiction_its_row_takes_becomes_a_stated_fact_with_both_quotes(self):
        for number, row in self.on_a_fact():
            draft = perfect(number)
            sides = parse_words(row["words"])
            # A row that only also accepts a contradiction gives one side: the other place is the title.
            quotes = [side[0] for side in sides] if len(sides) == 2 else [sides[0][0], draft["title"]["quotes"][0]]
            draft["facts"][row["field"]] = {"status": checks.CONTRADICTION, "quotes": quotes, "text": "Which of the two is right?"}
            before = json.dumps(draft)
            with self.subTest(row=row["id"]):
                self.assertIn(f"facts.{row['field']}", checks.lacks_for_a_card(draft), "live there is no card")
                changed, why = self.card(number, draft)
                self.assertEqual([], why)
                self.assertEqual((checks.STATED, quotes), (changed["facts"][row["field"]]["status"], changed["facts"][row["field"]]["quotes"]))
                self.assertEqual(before, json.dumps(draft), "the draft given is not changed")
                self.assertIn(f'- "{quotes[1]}"', checks.description_of(changed), "both places are in the description of the card")

    def test_a_contradiction_its_row_does_not_take_stops_the_card(self):
        number, row = first_row(checks.STATED, also="", of_a_field=False)
        draft = perfect(number)
        quotes = [parse_words(row["words"])[0][0], draft["title"]["quotes"][0]]
        draft["facts"][row["field"]] = {"status": checks.CONTRADICTION, "quotes": quotes, "text": "Which of the two is right?"}
        self.assertEqual((None, [f"facts.{row['field']}"]), self.card(number, draft))

    def test_a_side_that_is_a_sentence_not_followed_stops_the_card(self):
        """Both places stand only when neither is a sentence the draft did not follow: as a
        stated fact code refuses it."""
        number, row = next((number, row) for number, row in self.on_a_fact() if row["status"] == checks.CONTRADICTION
                           and any(other["status"] == NOT_LISTED for other in PART[number][2]))
        draft = perfect(number, with_requests=True)
        fact = draft["facts"][row["field"]]
        fact["quotes"] = [fact["quotes"][0], draft["notFollowed"][0]]
        self.assertEqual([], [code for code, _, _ in checks.check(draft, PART[number][0])], "a contradiction may quote it")
        self.assertEqual((None, [f"quote-of-a-sentence-not-followed at facts.{row['field']}"]), self.card(number, draft))

    def test_the_tier_the_owner_answers_stops_no_card_and_a_tier_its_row_states_does(self):
        draft = perfect(WITH_ORDER)
        self.assertEqual(["riskTier"], checks.lacks_for_a_card(draft))
        for fact in (draft["riskTier"], {"status": checks.NOT_STATED, "quotes": [], "text": ""}):
            draft["riskTier"] = fact
            self.assertEqual([], self.card(WITH_ORDER, draft)[1], "the owner answers with the tier of the registration")
        number, _ = first_row(checks.STATED, of_a_field=True)
        self.assertNotEqual(WITH_ORDER, number)
        for name in checks.FIELDS:
            draft = perfect(number)
            draft[name] = {"status": checks.NOT_STATED, "quotes": [], "text": ""}
            with self.subTest(field=name):
                self.assertEqual((None, [name]), self.card(number, draft))

    def test_a_draft_code_refuses_has_no_card(self):
        draft = perfect(DRAFTED[0])
        draft["title"]["quotes"] = ["words that are in no source"]
        self.assertEqual((None, ["code refuses the draft"]), self.card(DRAFTED[0], draft))


class WhatItPrints(unittest.TestCase):
    def run_it(self, runs, *words):
        with tempfile.TemporaryDirectory() as folder:
            path = Path(folder) / "runs.json"
            path.write_text(json.dumps(runs), encoding="utf-8")
            out, err = io.StringIO(), io.StringIO()
            with redirect_stdout(out), redirect_stderr(err):
                code = grading.main(["grade_drafts.py", *words, str(path)])
        return code, out.getvalue(), err.getvalue()

    def test_a_perfect_batch(self):
        code, printed, _ = self.run_it(runs_of(DEVELOPMENT), "development")
        self.assertEqual(0, code)
        self.assertIn("the batch: whole;", printed)
        self.assertIn("by code: every measure met.", printed)
        self.assertNotIn("no rows", printed)
        self.assertEqual(8, len(printed.splitlines()) - 1, "the batch, and one line a measure")

    def test_a_batch_that_is_not_whole(self):
        code, printed, _ = self.run_it(runs_of(DEVELOPMENT[:2]), "development")
        self.assertEqual(1, code)
        self.assertIn(f"the batch: NOT WHOLE; every source of the part in run 1 and run 2; missing: {DEVELOPMENT[2]}/1, ", printed)
        self.assertIn("by code: the batch is not whole.", printed)

    def test_a_batch_code_will_not_grade(self):
        runs = runs_of(DEVELOPMENT)
        code, printed, said = self.run_it(runs + [runs[0]], "development")
        self.assertEqual((2, ""), (code, printed))
        self.assertEqual(f"refused: drafts 1 and {len(runs) + 1} of the list name the same source and run\n", said)

    def test_the_part_is_named(self):
        for words in ((), ("all",)):
            code, printed, said = self.run_it(runs_of(DEVELOPMENT), *words)
            self.assertEqual((2, ""), (code, printed))
            self.assertIn("usage: grade_drafts.py <development|held-out> <runs.json>", said)

    def test_ids_and_codes_only(self):
        runs = runs_of(DEVELOPMENT, with_requests=True)
        one = next(one for one in runs if one["source"] == WITH_ORDER)["draft"]
        one["notFollowed"] = [some_words(WITH_ORDER)]
        one["riskTier"] = {"status": checks.NOT_STATED, "quotes": [], "text": ""}
        code, printed, _ = self.run_it(runs, "development")
        self.assertEqual(1, code)
        for number in DEVELOPMENT:
            for row in PART[number][2]:
                for side in parse_words(row["words"]):
                    for words in side:
                        self.assertNotIn(words, printed, f"row {row['id']}: its words were printed")
        self.assertIn("measure 9: NOT MET", printed)
        self.assertIn("measure 6: NOT MET", printed)


if __name__ == "__main__":
    unittest.main()

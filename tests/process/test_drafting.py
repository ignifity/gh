"""Tests for the Python a draft is held by, whatever the draft is of (scripts/drafting): a
schema held to the limits of strict structured outputs, and a quote held word for word against
its source. The checks of a draft registration (tests/process/test_registration_draft.py) hold
the same code on the real schema and the real cases; here are the rules themselves.

The hub reads by the same rules in C# (src/Gatehouse.Core/Drafting). One file of rows,
registration/word-for-word.cases.json, holds both languages to one answer
(tests/Gatehouse.Core.Tests/Drafting/WordForWordTests.cs).
"""
import copy
import json
import re
import sys
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "scripts" / "drafting"))

import strict_schema  # noqa: E402
import word_for_word  # noqa: E402

ROWS_FILE = ROOT / "registration" / "word-for-word.cases.json"

# A small schema of the kind a draft has: a choice, a text, a list of one definition, a list of texts.
SCHEMA = {
    "type": "object",
    "additionalProperties": False,
    "required": ["outcome", "outcomeReason", "goals", "notFollowed"],
    "properties": {
        "outcome": {"type": "string", "enum": ["draft", "none"]},
        "outcomeReason": {"type": "string"},
        "goals": {"type": "array", "items": {"$ref": "#/$defs/item"}},
        "notFollowed": {"type": "array", "items": {"type": "string"}},
    },
    "$defs": {
        "item": {
            "type": "object",
            "additionalProperties": False,
            "required": ["text", "quotes"],
            "properties": {"text": {"type": "string"}, "quotes": {"type": "array", "items": {"type": "string"}}},
        },
    },
}


class TheLimitsOfAStrictSchema(unittest.TestCase):
    def broken(self, change):
        schema = copy.deepcopy(SCHEMA)
        change(schema)
        return strict_schema.schema_limits(schema)

    def test_the_small_schema_is_inside_the_limits(self):
        self.assertEqual([], strict_schema.schema_limits(SCHEMA))

    def test_each_keyword_the_service_refuses_is_noticed(self):
        # The 19 keywords of the table of the page, and minLength in both spellings: the page writes minlength.
        self.assertEqual(20, len(strict_schema.UNSUPPORTED_KEYWORDS))
        self.assertIn("minItems", strict_schema.UNSUPPORTED_KEYWORDS)
        for keyword in strict_schema.UNSUPPORTED_KEYWORDS:
            in_a_property = self.broken(lambda schema: schema["properties"]["outcomeReason"].update({keyword: 1}))
            self.assertEqual([f"$.outcomeReason: {keyword} is not supported in a strict schema"], in_a_property)
            in_a_definition = self.broken(lambda schema: schema["$defs"]["item"]["properties"]["quotes"].update({keyword: 1}))
            self.assertEqual([f"$defs.item.quotes: {keyword} is not supported in a strict schema"], in_a_definition,
                             "a definition is told once, under its own name, however often it is used")

    def test_an_object_that_allows_other_fields_is_noticed(self):
        self.assertEqual(["$: an object says additionalProperties false"],
                         self.broken(lambda schema: schema.update(additionalProperties=True)))
        self.assertEqual(["$defs.item: an object says additionalProperties false"],
                         self.broken(lambda schema: schema["$defs"]["item"].pop("additionalProperties")))

    def test_a_field_that_is_not_required_is_noticed(self):
        self.assertEqual(["$: every property of an object is required"],
                         self.broken(lambda schema: schema["required"].remove("notFollowed")))
        self.assertEqual(["$defs.item: every property of an object is required"],
                         self.broken(lambda schema: schema["$defs"]["item"].update(required=["text"])))

    def test_a_root_that_is_not_an_object_is_noticed(self):
        told_of_the_root = "$: the root of a strict schema is an object, and not anyOf"
        self.assertEqual([told_of_the_root], self.broken(lambda schema: schema.update(anyOf=[{"type": "string"}])),
                         "an object at the root that also says anyOf")
        self.assertEqual([told_of_the_root], strict_schema.schema_limits({"type": "string"}))
        self.assertIn(told_of_the_root, strict_schema.schema_limits([]))

    def test_a_keyword_nobody_read_about_is_noticed(self):
        self.assertEqual(["$.outcome: const is a keyword this check does not know"],
                         self.broken(lambda schema: schema["properties"]["outcome"].update(const="draft")))

    def test_a_type_the_service_does_not_take_is_noticed(self):
        self.assertEqual(["$.outcomeReason: the type 'text' is not one this check knows"],
                         self.broken(lambda schema: schema["properties"]["outcomeReason"].update(type="text")))
        # The page allows a field that may be null, written as two types. This check does not read
        # that form, and says so in those words: it does not say that the service refuses it.
        self.assertEqual(["$.outcomeReason: the type ['string', 'null'] is not one this check knows"],
                         self.broken(lambda schema: schema["properties"]["outcomeReason"].update(type=["string", "null"])))

    def test_a_reference_to_nothing_and_a_list_of_nothing_are_noticed(self):
        self.assertEqual(["$.goals[]: the reference '#/$defs/thing' names nothing in $defs"],
                         self.broken(lambda schema: schema["properties"]["goals"].update(items={"$ref": "#/$defs/thing"})))
        self.assertEqual(["$.goals: a list says what its items are"],
                         self.broken(lambda schema: schema["properties"]["goals"].pop("items")))

    def test_a_schema_that_names_itself_is_refused_and_not_followed_for_ever(self):
        def change(schema):
            schema["$defs"]["item"]["properties"]["more"] = {"type": "array", "items": {"$ref": "#/$defs/item"}}
            schema["$defs"]["item"]["required"].append("more")

        found = self.broken(change)
        self.assertTrue(found)
        self.assertEqual({"a schema that names itself is not read by this check"}, {line.split(": ", 1)[1] for line in found})

    def test_a_schema_that_is_badly_made_is_told_and_does_not_throw(self):
        self.assertEqual(["$: every property of an object is required"],
                         self.broken(lambda schema: schema.update(required=[{"outcome": 1}, {"goals": 2}])))
        self.assertIn("$defs: the definitions are an object", self.broken(lambda schema: schema.update({"$defs": []})))

    def test_more_than_a_hundred_properties_are_noticed_and_a_hundred_are_not(self):
        def with_fields(count):
            def change(schema):
                item_schema = schema["$defs"]["item"]
                for number in range(count):
                    item_schema["properties"][f"extra{number}"] = {"type": "string"}
                item_schema["required"] = list(item_schema["properties"])
            return change

        # Four at the root and one list of an item. With n more fields an item has 2 + n, so the
        # schema has 4 + 2 + n.
        self.assertEqual(strict_schema.MAX_OBJECT_PROPERTIES, 100)
        self.assertEqual([], self.broken(with_fields(94)), "4 + 96 is 100")
        self.assertEqual(["$: 101 object properties, and a strict schema takes 100"], self.broken(with_fields(95)))

    def test_a_definition_used_twice_counts_twice(self):
        def change(schema):
            schema["properties"]["risks"] = {"type": "array", "items": {"$ref": "#/$defs/item"}}
            schema["required"].append("risks")
            item_schema = schema["$defs"]["item"]
            for number in range(46):
                item_schema["properties"][f"extra{number}"] = {"type": "string"}
            item_schema["required"] = list(item_schema["properties"])

        # Five at the root and two lists of an item of 48 fields: 5 + 2 * 48.
        self.assertEqual(["$: 101 object properties, and a strict schema takes 100"], self.broken(change))

    def test_six_levels_are_noticed_and_five_are_not(self):
        def nested(levels):
            def change(schema):
                node = {"type": "string"}
                for _ in range(levels):
                    node = {"type": "object", "additionalProperties": False, "required": ["inner"], "properties": {"inner": node}}
                schema["properties"]["outcomeReason"] = node
            return change

        # The root is the first level, so four objects under it reach the fifth.
        self.assertEqual(strict_schema.MAX_NESTING, 5)
        self.assertEqual([], self.broken(nested(4)))
        self.assertEqual(["$: 6 levels of nesting, and a strict schema takes 5"], self.broken(nested(5)))

    def test_a_list_counts_as_a_level(self):
        def lists(levels):
            def change(schema):
                node = {"type": "string"}
                for _ in range(levels):
                    node = {"type": "array", "items": node}
                schema["properties"]["outcomeReason"] = node
            return change

        # Taken the careful way: the page does not say whether a list is a level.
        self.assertEqual([], self.broken(lists(4)))
        self.assertEqual(["$: 6 levels of nesting, and a strict schema takes 5"], self.broken(lists(5)))


class AValueHeldAgainstASchema(unittest.TestCase):
    def test_a_value_in_the_schema_has_no_problem_and_one_out_of_it_is_told_where(self):
        good = {"outcome": "draft", "outcomeReason": "", "goals": [{"text": "a", "quotes": ["b"]}], "notFollowed": []}
        self.assertEqual([], strict_schema.schema_problems(good, SCHEMA))
        for change, where in (
                (lambda value: value.pop("notFollowed"), "$"),
                (lambda value: value.update(more=1), "$"),
                (lambda value: value.update(outcome="other"), "$.outcome"),
                (lambda value: value.update(outcomeReason=7), "$.outcomeReason"),
                (lambda value: value["goals"][0].update(quotes="b"), "$.goals[0].quotes"),
                (lambda value: value["goals"].append({"text": "a"}), "$.goals[1]")):
            value = copy.deepcopy(good)
            change(value)
            found = strict_schema.schema_problems(value, SCHEMA)
            self.assertEqual(1, len(found), found)
            self.assertEqual(where, found[0][0], found)


class TheTableOfTheSameWords(unittest.TestCase):
    """What counts as the same words, row by row. The hub is held to the same rows in C#
    (tests/Gatehouse.Core.Tests/Drafting/WordForWordTests.cs), so the two give one answer."""

    @classmethod
    def setUpClass(cls):
        cls.rows = json.loads(ROWS_FILE.read_text(encoding="utf-8"))["rows"]

    def test_the_text_holds_a_quote_as_each_row_says(self):
        self.assertGreaterEqual(len(self.rows), 31)
        for row in self.rows:
            with self.subTest(row["why"]):
                self.assertIs(row["held"], word_for_word.held_word_for_word(row["quote"], row["text"]))

    def test_the_table_has_rows_of_both_answers_and_says_why_for_each(self):
        self.assertGreaterEqual(sum(1 for row in self.rows if row["held"]), 10)
        self.assertGreaterEqual(sum(1 for row in self.rows if not row["held"]), 10)
        reasons = [row["why"] for row in self.rows]
        self.assertEqual(len(reasons), len(set(reasons)))
        for row in self.rows:
            self.assertEqual(["quote", "text", "held", "why"], list(row))

    def test_the_other_case_of_a_first_letter_is_one_sign_or_none(self):
        self.assertEqual({"T"}, word_for_word.other_cases("t"))
        self.assertEqual({"t"}, word_for_word.other_cases("T"))
        self.assertEqual({chr(0xc9)}, word_for_word.other_cases(chr(0xe9)))
        self.assertEqual(set(), word_for_word.other_cases("7"))
        self.assertEqual(set(), word_for_word.other_cases("("))
        # The capital of this letter is two signs, so it has none here.
        self.assertEqual(set(), word_for_word.other_cases(chr(0xdf)))


class WordForWord(unittest.TestCase):
    TEXT = "The patron’s card  runs out.\nIt is renewed, and a “new” card is issued."

    def test_what_counts_as_the_same_words(self):
        for quote in ("The patron's card runs out.", "card runs\n\tout. It is renewed", "a \"new\" card is issued",
                      "the patron’s card", "It is renewed.", "\"runs out\"", "renewed, and", "new", "patron"):
            self.assertTrue(word_for_word.held_word_for_word(quote, self.TEXT), quote)

    def test_what_does_not(self):
        for quote in ("", "   ", "...", "The patrons card", "The Patron's card", "card runs out, It", "card ... is issued",
                      "A new card is issued.", "renew", "e", "atron's card", "card run"):
            self.assertFalse(word_for_word.held_word_for_word(quote, self.TEXT), repr(quote))

    def test_the_first_letter_is_forgiven_both_ways_and_no_other(self):
        self.assertTrue(word_for_word.held_word_for_word("it is renewed", self.TEXT))
        self.assertTrue(word_for_word.held_word_for_word("Card runs out", self.TEXT))
        self.assertFalse(word_for_word.held_word_for_word("it Is renewed", self.TEXT))

    def test_a_word_found_first_inside_another_is_still_found_where_it_stands_alone(self):
        self.assertTrue(word_for_word.held_word_for_word("new", "It is renewed with a new card."))
        self.assertFalse(word_for_word.held_word_for_word("new", "It is renewed."))

    def test_two_different_places(self):
        self.assertTrue(word_for_word.two_different_places(["It costs five dollars.", "It is free."]))
        for quotes in ([], ["It is free."], ["It is free.", "it is  free"], ["It costs five dollars.", "It costs five"],
                       ["It is free.", "..."], ["It is free.", "?!"]):
            self.assertFalse(word_for_word.two_different_places(quotes), quotes)

    def test_a_text_of_signs_that_show_nothing_says_nothing(self):
        for text in ("", "  ", "​", "...", "\"\""):
            self.assertTrue(word_for_word.says_nothing(text), repr(text))
        self.assertFalse(word_for_word.says_nothing("a"))


class TheHubAndTheScript(unittest.TestCase):
    """The hub reads by the same rules in C#. The rows hold the two to one answer. Here: that
    they take the same marks off the ends of a quote."""

    def test_the_two_take_the_same_marks_off_the_ends_of_a_quote(self):
        text = (ROOT / "src" / "Gatehouse.Core" / "Drafting" / "WordForWord.cs").read_text(encoding="utf-8")
        written = re.search(r"EndMarks = (.*);", text).group(1)
        parts = re.findall(r'"((?:[^"\\]|\\.)*)"', written)
        marks = "".join(part.encode("ascii").decode("unicode_escape") for part in parts)
        self.assertEqual(sorted(word_for_word._END_MARKS), sorted(marks))
        self.assertEqual(9, len(set(word_for_word._END_MARKS)))


if __name__ == "__main__":
    unittest.main()

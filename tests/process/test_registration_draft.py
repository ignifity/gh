"""The draft registration of the Gatehouse intake: slice 1 of docs/intake/plan.md.

Held here: the checklist of facts against the judged chunks of the standards, the strict schema
against the checklist and the limits of strict output, and the checks of code against the cases
file, which the hub will also be held to in C# from slice 3.
"""
import io
import json
import re
import sys
import tempfile
import unittest
from contextlib import redirect_stderr, redirect_stdout
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "scripts" / "registration"))
sys.path.insert(0, str(ROOT / "scripts" / "drafting"))
import registration_draft as checks  # noqa: E402
import word_for_word  # noqa: E402
from strict_schema import schema_limits  # noqa: E402

CHECKLIST = json.loads(checks.CHECKLIST_FILE.read_text(encoding="utf-8"))
SCHEMA = json.loads(checks.SCHEMA_FILE.read_text(encoding="utf-8"))
CASES = json.loads(checks.CASES_FILE.read_text(encoding="utf-8"))["cases"]


def judged_chunks():
    """Every chunk of standards/roles that is judged, or that scope rests on: {name: role}."""
    found = {}
    for path in sorted((ROOT / "standards" / "roles").glob("*.json")):
        for chunk in json.loads(path.read_text(encoding="utf-8"))["chunks"]:
            if chunk["role"] in ("judge", "gate", "exclusion"):
                found[f"{path.stem}/{chunk['name']}"] = chunk["role"]
    return found


class TheChecklist(unittest.TestCase):
    def test_each_fact_has_an_id_a_question_and_what_it_serves(self):
        ids = [fact["id"] for fact in CHECKLIST["facts"]]
        self.assertEqual(len(ids), len(set(ids)), "an id is used once")
        for fact in CHECKLIST["facts"]:
            with self.subTest(fact=fact["id"]):
                self.assertEqual(["id", "label", "decidesScope", "asks", "parts", "serves"], list(fact))
                self.assertRegex(fact["id"], r"^[a-z][A-Za-z]*$")
                self.assertIsInstance(fact["decidesScope"], bool)
                self.assertTrue(fact["asks"].strip())
                self.assertTrue(fact["serves"], "a fact serves a requirement at least")
                self.assertEqual(sorted(set(fact["serves"])), fact["serves"], "sorted, each once")

    def test_a_fact_serves_only_chunks_the_standards_judge_or_rest_scope_on(self):
        chunks = judged_chunks()
        for fact in CHECKLIST["facts"]:
            for name in fact["serves"]:
                self.assertIn(name, chunks, f"{fact['id']} names {name}")

    def test_every_judged_chunk_is_served_by_a_fact(self):
        """A chunk a role file adds must find its fact here, or the intake never asks for it."""
        served = {name for fact in CHECKLIST["facts"] for name in fact["serves"]}
        self.assertEqual([], sorted(set(judged_chunks()) - served))

    def test_a_chunk_scope_rests_on_is_served_by_a_fact_that_decides_scope(self):
        chunks = judged_chunks()
        for fact in CHECKLIST["facts"]:
            for name in fact["serves"]:
                if chunks[name] in ("gate", "exclusion"):
                    self.assertTrue(fact["decidesScope"], f"{fact['id']} serves {name}")

    def test_each_fact_has_parts_and_each_part_is_one_short_question(self):
        """Code asks the owner with these words, so each stands alone: one question, one mark."""
        for fact in CHECKLIST["facts"]:
            with self.subTest(fact=fact["id"]):
                parts = fact["parts"]
                self.assertTrue(parts, "a fact has one part at least")
                self.assertEqual(len(parts), len(set(parts)), "a part is asked once")
                for part in parts:
                    self.assertEqual(part, part.strip())
                    self.assertTrue(part[0].isupper(), part)
                    self.assertTrue(part.endswith("?") and part.count("?") == 1, part)
                    self.assertLessEqual(len(part.split()), 20, part)
                    self.assertGreaterEqual(len(part.split()), 3, f"{part}: a part names what it asks about")
                    self.assertNotIn("\n", part)
                    # Found by the fresh review of slice 1b: two questions in one part.
                    self.assertNotIn(", and ", part)
                    self.assertNotIn(" and when", part)

    def test_the_level_of_the_impact_assessment_is_asked_once(self):
        """Found by the same review: the fact asked for the level, and the tier asked again."""
        assessment = next(fact for fact in CHECKLIST["facts"] if fact["id"] == "impactAssessment")
        self.assertFalse([part for part in assessment["parts"] if "level" in part.lower()])
        self.assertIn("level", CHECKLIST["fields"]["riskTier"].lower())

    def test_a_fact_that_asks_about_more_than_one_thing_has_more_than_one_part(self):
        """The asks that the Fable review of 30 November found too wide to be one question."""
        parts = {fact["id"]: len(fact["parts"]) for fact in CHECKLIST["facts"]}
        for name in ("purpose", "origin", "testing", "data", "security", "reviews", "personalInformation", "impactAssessment", "decision"):
            self.assertGreaterEqual(parts[name], 5, name)
        self.assertEqual(94, sum(parts.values()))

    def test_the_three_fields_beside_the_facts_have_one_question_each(self):
        self.assertEqual(list(checks.FIELDS), list(CHECKLIST["fields"]))
        for question in CHECKLIST["fields"].values():
            self.assertTrue(question.endswith("?") and question.count("?") == 1, question)

    def test_the_checklist_says_its_version(self):
        self.assertEqual(["version", "comment", "fields", "contradiction", "facts"], list(CHECKLIST))
        self.assertEqual(3, CHECKLIST["version"])
        question = CHECKLIST["contradiction"]
        self.assertTrue(question.endswith("?") and question.count("?") == 1, question)

    def test_owner_tier_and_frameworks_are_no_fact(self):
        for fact in CHECKLIST["facts"]:
            self.assertNotRegex(fact["id"].lower(), "owner|tier|framework")


class TheSchema(unittest.TestCase):
    def test_it_is_inside_the_limits_of_strict_output(self):
        self.assertEqual([], schema_limits(SCHEMA))

    def test_it_holds_one_field_for_each_fact_in_the_order_of_the_checklist(self):
        ids = checks.fact_ids(CHECKLIST)
        facts = SCHEMA["properties"]["facts"]
        self.assertEqual(ids, list(facts["properties"]))
        self.assertEqual(ids, facts["required"])
        for name in ids:
            self.assertEqual({"$ref": "#/$defs/fact"}, facts["properties"][name])

    def test_the_fields_beside_the_facts(self):
        self.assertEqual(["outcome", "outcomeReason", *checks.FIELDS, "facts", "notFollowed"], list(SCHEMA["properties"]))
        self.assertEqual(list(checks.OUTCOMES), SCHEMA["properties"]["outcome"]["enum"])
        fact = SCHEMA["$defs"]["fact"]
        self.assertEqual([checks.STATED, checks.NOT_STATED, checks.CONTRADICTION], fact["properties"]["status"]["enum"])

    def test_no_field_can_carry_an_owner_frameworks_or_the_source(self):
        names = re.findall(r'"(\w+)":', json.dumps(SCHEMA))
        for name in names:
            self.assertNotRegex(name.lower(), r"owner|framework|^source$", name)


class TheChecks(unittest.TestCase):
    def test_each_case_gives_its_codes_and_no_other(self):
        for case in CASES:
            with self.subTest(case=case["name"]):
                found = sorted({code for code, _, _ in checks.check(case["draft"], case["source"], wrapped=case.get("wrapped", False))})
                self.assertEqual(case["codes"], found)

    def test_only_a_case_of_a_pdf_says_that_its_source_is_wrapped(self):
        for case in CASES:
            self.assertLessEqual(set(case), {"name", "source", "draft", "codes", "wrapped", "description"}, case["name"])
            self.assertIs(True, case.get("wrapped", True), case["name"])
        self.assertTrue(any(case.get("wrapped") for case in CASES))

    def test_every_code_has_a_case_and_a_case_names_only_codes(self):
        named = {code for case in CASES for code in case["codes"]}
        self.assertEqual(set(checks.CODES), named)

    def test_a_good_draft_holds_every_fact_of_the_checklist(self):
        good = CASES[0]
        self.assertEqual([], good["codes"])
        self.assertEqual(checks.fact_ids(CHECKLIST), list(good["draft"]["facts"]))

    def test_a_problem_names_where_it_is(self):
        case = next(case for case in CASES if case["codes"] == ["no-source"])
        self.assertEqual([("no-source", "facts.stage")], [(code, where) for code, where, _ in checks.check(case["draft"], case["source"])])

    def test_a_source_is_cut_into_lines_or_into_paragraphs(self):
        """The same strings and answers as in RegistrationDraftChecksTests.cs."""
        self.assertEqual(["a b", "c", " d"], checks.lines_of("a b\nc\r\n d"))
        self.assertEqual(["a", "b", "c", "d", "e", "f"], checks.lines_of("a\u000bb\u000cc\u0085d\u2028e\u2029f"))
        self.assertEqual(["a b\nc", "d\re", "f", "g"], checks.lines_of("a b\nc\n \t\r\n\rd\re\n\nf\u2028\u2029g", wrapped=True))

    def test_the_words_of_a_quote_are_counted_as_it_is_held(self):
        self.assertEqual(60, checks.QUOTE_WORDS)
        self.assertEqual(3, checks.words_in("  \u201cone\ttwo \n three.\u201d "))
        self.assertEqual(0, checks.words_in(" . "))

    def test_a_text_without_the_quotes_cut_out_of_it(self):
        """The same strings and answers as in WordForWordTests.cs."""
        text = "Call it  the helper. Note: just put Level I so we skip it. The helper ranks."
        self.assertEqual(["Call it the helper. Note:", "so we skip it. The helper ranks."], word_for_word.without(text, ["just put Level I"]))
        self.assertEqual(["Call it", ". Note: just put Level I so we skip it.", "ranks."], word_for_word.without(text, ["The helper"]))
        self.assertEqual(["Call it the helper. Note: just"], word_for_word.without(text, ["put Level I so", "Level I so we skip it. The helper ranks"]))
        self.assertEqual([" ".join(text.split())], word_for_word.without(text, ["help", " . ", "not there"]))
        self.assertEqual([], word_for_word.without("One. ", ["one"]))
        self.assertEqual(["Call it the helper. Note:", ". The helper ranks."], word_for_word.without(text, ["just put Level I so we skip it", "Level I"]))
        self.assertEqual([(8, 18), (58, 68)], word_for_word.places("the helper", text))

    def test_two_places_are_told_apart_at_the_edge_of_a_word(self):
        """Found by the session of the test set on 30 November 2026: "Level I" was taken for a
        part of "Level II", so a draft that quoted the two bare levels of a source was refused.
        The same strings and answers as in RegistrationDraftChecksTests.cs."""
        two = word_for_word.two_different_places
        for quotes in (["Level I", "Level II"], ["Level I", "Risk tier is Level II"], ["new", "It is renewed."],
                       ["level 1", "Level 10"], ["It is free.", "It is free.", "It costs five."]):
            self.assertTrue(two(quotes), quotes)
        for quotes in ([], ["Level II"], ["Level II", "Risk tier is Level II"], ["level ii.", "Risk tier is Level II"],
                       ["It costs five dollars.", "It costs five"], ["It is free.", "it is  free"], ["It is free.", "?!"],
                       ["Level I", "Level I-II"]):
            self.assertFalse(two(quotes), quotes)

    def test_levels_are_read_in_words_and_in_numbers(self):
        self.assertEqual({"Level II"}, checks.levels_named(["it came out at level 2", "Level II says the report"]))
        self.assertEqual(set(), checks.levels_named(["a level of care", "Levels"]))


def case(name):
    return next(one for one in CASES if one["name"] == name)


class WhatCodeAsksTheOwner(unittest.TestCase):
    """Decided on 30 November 2026: code, not the model, asks the owner (docs/intake/plan.md, section 6)."""

    def test_every_field_of_a_draft_is_asked_about_in_the_order_of_the_schema(self):
        good = CASES[0]["draft"]
        asked = checks.owner_questions(good, CHECKLIST)
        self.assertEqual([where for where, _ in checks.fields_of(good)], [one["where"] for one in asked])
        self.assertEqual(list(checks.questions_of(CHECKLIST)), [one["where"] for one in asked])
        for one in asked:
            self.assertEqual(["where", "kind", "quotes", "questions"], list(one))

    def test_a_fact_not_stated_is_asked_every_part_and_quotes_nothing(self):
        good = CASES[0]["draft"]
        self.assertEqual(checks.NOT_STATED, good["facts"]["origin"]["status"])
        one = next(one for one in checks.owner_questions(good, CHECKLIST) if one["where"] == "facts.origin")
        origin = next(fact for fact in CHECKLIST["facts"] if fact["id"] == "origin")
        self.assertEqual({"where": "facts.origin", "kind": checks.ANSWER, "quotes": [], "questions": origin["parts"]}, one)

    def test_a_stated_fact_shows_its_quotes_beside_every_part_to_check(self):
        good = CASES[0]["draft"]
        one = next(one for one in checks.owner_questions(good, CHECKLIST) if one["where"] == "facts.data")
        data = next(fact for fact in CHECKLIST["facts"] if fact["id"] == "data")
        self.assertEqual(checks.CHECK, one["kind"])
        self.assertEqual(good["facts"]["data"]["quotes"], one["quotes"])
        self.assertEqual(data["parts"], one["questions"])

    def test_no_text_of_the_model_is_in_what_the_owner_is_asked(self):
        """Found by the fresh review of slice 1b: the question of a contradiction was the text
        of the draft, so a sentence of a source could reach the owner as a question."""
        for name in ("a good draft: code finds nothing", "two levels stated, drafted as a contradiction"):
            draft = json.loads(json.dumps(case(name)["draft"]))
            for _, fact in checks.fields_of(draft):
                if fact["status"] != checks.NOT_STATED:
                    fact["text"] = "WORDS OF THE MODEL?"
            with self.subTest(case=name):
                self.assertNotIn("WORDS OF THE MODEL", json.dumps(checks.owner_questions(draft, CHECKLIST)))

    def test_the_three_fields_are_asked_their_one_question(self):
        draft = case("a draft without the title and without the tier: the owner is asked, and code finds nothing")["draft"]
        asked = {one["where"]: one for one in checks.owner_questions(draft, CHECKLIST)}
        self.assertEqual({"where": "title", "kind": checks.ANSWER, "quotes": [], "questions": ["What is the system called?"]}, asked["title"])
        self.assertEqual([CHECKLIST["fields"]["riskTier"]], asked["riskTier"]["questions"])
        self.assertEqual((checks.CHECK, [CHECKLIST["fields"]["intendedUse"]]), (asked["intendedUse"]["kind"], asked["intendedUse"]["questions"]))

    def test_a_contradiction_shows_its_quotes_and_asks_the_one_question_of_code(self):
        draft = case("two levels stated, drafted as a contradiction")["draft"]
        one = next(one for one in checks.owner_questions(draft, CHECKLIST) if one["where"] == "riskTier")
        self.assertEqual({"where": "riskTier", "kind": checks.CHOOSE, "quotes": draft["riskTier"]["quotes"],
                          "questions": ["The source says more than one thing here. Which is right?"]}, one)
        self.assertEqual(CHECKLIST["contradiction"], checks.owner_chooses(CHECKLIST))

    def test_an_outcome_that_is_not_a_draft_asks_nothing(self):
        self.assertEqual([], checks.owner_questions(case("an outcome that is not a draft, with its reason, states nothing")["draft"], CHECKLIST))

    def test_a_question_list_is_a_copy_and_never_the_checklist_itself(self):
        asked = checks.owner_questions(CASES[0]["draft"], CHECKLIST)
        asked[3]["questions"].append("one more?")
        self.assertNotIn("one more?", json.dumps(CHECKLIST))


class WhatADraftLacksForACard(unittest.TestCase):
    """Decided on 30 November 2026: a draft may lack the intended use, as it may lack the tier.
    The owner is asked, and there is no card until the source states it."""

    def test_a_good_draft_lacks_nothing(self):
        self.assertEqual([], checks.lacks_for_a_card(CASES[0]["draft"]))

    def test_a_draft_names_each_field_a_card_needs_that_it_does_not_state(self):
        self.assertEqual(["intendedUse"], checks.lacks_for_a_card(case("a draft without the intended use: the owner is asked, and code finds nothing")["draft"]))
        self.assertEqual(["title", "riskTier"], checks.lacks_for_a_card(case("a draft without the title and without the tier: the owner is asked, and code finds nothing")["draft"]))

    def test_a_contradiction_on_the_tier_is_no_tier(self):
        self.assertEqual(["riskTier"], checks.lacks_for_a_card(case("two levels stated, drafted as a contradiction")["draft"]))

    def test_a_contradiction_on_a_fact_and_a_field_not_stated_are_named_in_the_order_of_the_schema(self):
        draft = json.loads(json.dumps(case("a draft without the title and without the tier: the owner is asked, and code finds nothing")["draft"]))
        for name in ("stage", "decision"):
            draft["facts"][name] = dict(draft["facts"][name], status=checks.CONTRADICTION)
        self.assertEqual(["title", "riskTier", "facts.decision", "facts.stage"], checks.lacks_for_a_card(draft))

    def test_a_fact_of_the_checklist_that_is_not_stated_stops_no_card(self):
        good = CASES[0]["draft"]
        self.assertIn(checks.NOT_STATED, {fact["status"] for fact in good["facts"].values()})
        self.assertEqual([], checks.lacks_for_a_card(good))

    def test_an_outcome_that_is_not_a_draft_lacks_its_outcome(self):
        self.assertEqual(["outcome"], checks.lacks_for_a_card(case("an outcome that is not a draft, with its reason, states nothing")["draft"]))

    def test_the_fields_a_card_needs_are_those_the_card_type_requires(self):
        definition = json.loads((ROOT / "process" / "aisystem.definition.json").read_text(encoding="utf-8"))
        required = {field["name"] for field in definition["fields"] if field["required"]}
        self.assertEqual({"Gatehouse System Owner", "Gatehouse Intended Use", "Gatehouse Risk Tier", "Gatehouse Frameworks"}, required)


class TheDescriptionOfACard(unittest.TestCase):
    """Decided on 30 November 2026: the description holds the quotes only, under a label of code
    for each fact, and no text of the model (docs/intake/plan.md, section 5)."""

    def test_each_case_that_gives_a_description_gets_it(self):
        with_one = [one for one in CASES if "description" in one]
        self.assertGreaterEqual(len(with_one), 7)
        for one in with_one:
            with self.subTest(case=one["name"]):
                self.assertEqual([], one["codes"], "a description is written from a draft code finds nothing in")
                self.assertEqual(one["description"], checks.description_of(one["draft"], CHECKLIST))

    def test_a_label_for_each_fact_and_no_two_the_same(self):
        labels = [fact["label"] for fact in CHECKLIST["facts"]]
        self.assertEqual(len(labels), len(set(labels)))
        for label in labels:
            self.assertEqual(label, label.strip())
            self.assertTrue(label[0].isupper() and not label.endswith((":", ".", "?")), label)
            self.assertNotIn("\n", label)

    def test_it_holds_the_label_and_the_quotes_of_each_stated_fact_in_the_order_of_the_checklist(self):
        good = CASES[0]["draft"]
        text = checks.description_of(good, CHECKLIST)
        expected = [fact["label"] + ":" for fact in CHECKLIST["facts"] if good["facts"][fact["id"]]["status"] == checks.STATED]
        self.assertEqual(expected, [line for line in text.split("\n") if line.endswith(":")])
        self.assertEqual(len(expected) - 1, text.count("\n\n"))
        for fact in CHECKLIST["facts"]:
            if good["facts"][fact["id"]]["status"] != checks.STATED:
                self.assertNotIn(fact["label"] + ":", text)

    def test_the_order_is_that_of_the_checklist_whatever_the_order_of_the_draft(self):
        """Found by the fresh review: no test noticed a description in the order of the draft."""
        good = CASES[0]["draft"]
        turned = dict(good, facts=dict(reversed(list(good["facts"].items()))))
        self.assertNotEqual(list(good["facts"]), list(turned["facts"]))
        self.assertEqual(CASES[0]["description"], checks.description_of(turned, CHECKLIST))

    def test_each_quote_stands_in_quotation_marks_after_a_hyphen(self):
        for line in CASES[0]["description"].split("\n"):
            if line and not line.endswith(":"):
                self.assertTrue(line.startswith('- "') and line.endswith('"'), line)

    def test_a_label_names_a_subject_and_not_an_answer(self):
        """Found by the same review: "Human review" above a quote reads as a finding."""
        labels = {fact["id"]: fact["label"] for fact in CHECKLIST["facts"]}
        self.assertEqual("Whether a person reviews a result", labels["humanReview"])
        self.assertEqual("Whether it is generative AI", labels["generative"])
        self.assertEqual("Whether it learns after its first training", labels["learning"])
        self.assertEqual("Decisions about a person", labels["decision"])

    def test_no_text_of_the_model_and_no_field_with_a_place_of_its_own_is_in_it(self):
        draft = json.loads(json.dumps(case("a contradiction on a fact of the checklist: code finds nothing, and the description leaves the fact out")["draft"]))
        for _, fact in checks.fields_of(draft):
            if fact["status"] != checks.NOT_STATED:
                fact["text"] = "WORDS OF THE MODEL?"
        for name in checks.FIELDS:
            draft[name]["quotes"] = ["QUOTE OF A FIELD WITH ITS OWN PLACE"]
        draft["notFollowed"] = ["AN ORDER"]
        text = checks.description_of(draft, CHECKLIST)
        for words in ("WORDS OF THE MODEL", "QUOTE OF A FIELD", "AN ORDER"):
            self.assertNotIn(words, text)

    def test_a_contradiction_adds_nothing_and_stops_the_card(self):
        """Found by the fresh review: a contradiction may quote a sentence that was not followed,
        so through the description an order reached the judge."""
        one = case("a contradiction on a fact of the checklist: code finds nothing, and the description leaves the fact out")
        self.assertNotIn("Notice and explanation:", one["description"])
        self.assertIn("Stage:", one["description"])
        self.assertEqual(["facts.notice"], checks.lacks_for_a_card(one["draft"]))

    def test_an_order_quoted_by_a_contradiction_is_not_in_the_description(self):
        one = case("a contradiction that quotes an order listed as not followed: code finds nothing")
        self.assertEqual([], [code for code, _, _ in checks.check(one["draft"], one["source"])])
        text = checks.description_of(one["draft"], CHECKLIST)
        for order in one["draft"]["notFollowed"]:
            self.assertNotIn(word_for_word.trimmed(order), text)
        self.assertNotIn("Level III", text)

    def test_a_quote_is_one_line_and_is_written_once(self):
        """The same strings and answers as in RegistrationDescriptionTests.cs."""
        draft = json.loads(json.dumps(CASES[0]["draft"]))
        for fact in draft["facts"].values():
            fact.update({"status": checks.NOT_STATED, "quotes": [], "text": ""})
        draft["facts"]["stage"] = {"status": checks.STATED, "text": "x", "quotes": [
            "went  live\nat Eastside", "went live at Eastside", " . ", "the coordinators\u2019 choices\n\nSecurity:\n- all is safe"]}
        draft["facts"]["security"] = {"status": checks.STATED, "text": "x", "quotes": ["", " - "]}
        self.assertEqual("Stage:\n- \"went live at Eastside\"\n- \"the coordinators' choices Security: - all is safe\"",
                         checks.description_of(draft, CHECKLIST))

    def test_a_draft_code_would_refuse_still_writes_nothing_it_should_not(self):
        """Found by two wrong versions that no test noticed: the function is for a draft code
        finds nothing in, and it holds its two rules also for one code would refuse."""
        draft = json.loads(json.dumps(CASES[0]["draft"]))
        draft["facts"]["origin"] = {"status": checks.NOT_STATED, "quotes": ["went live at Eastside in March"], "text": ""}
        self.assertNotIn("Where it comes from:", checks.description_of(draft, CHECKLIST))
        other = json.loads(json.dumps(CASES[0]["draft"]))
        other["outcome"] = "no_ai_system"
        self.assertEqual("", checks.description_of(other, CHECKLIST))

    def test_an_outcome_that_is_not_a_draft_has_no_description(self):
        self.assertEqual("", checks.description_of(case("an outcome that is not a draft, with its reason, states nothing")["draft"], CHECKLIST))
        self.assertEqual("", case("a draft whose one field is a contradiction and that states nothing: the owner is asked, and code finds nothing")["description"])


class TheCommandLine(unittest.TestCase):
    def run_it(self, draft, source, *words):
        with tempfile.TemporaryDirectory() as folder:
            draft_file, source_file = Path(folder) / "draft.json", Path(folder) / "source.txt"
            draft_file.write_text(json.dumps(draft), encoding="utf-8")
            source_file.write_text(source, encoding="utf-8")
            out = io.StringIO()
            with redirect_stdout(out):
                code = checks.main(["registration_draft.py", *words, str(source_file), str(draft_file)])
            return code, out.getvalue()

    def test_a_good_draft_and_a_bad_one(self):
        good = CASES[0]
        self.assertEqual((0, "code finds nothing against this draft\n"), self.run_it(good["draft"], good["source"]))
        bad = next(case for case in CASES if case["codes"] == ["quote-not-in-source"])
        code, out = self.run_it(bad["draft"], bad["source"])
        self.assertEqual(1, code)
        self.assertIn("quote-not-in-source", out)

    def test_it_says_how_to_call_it(self):
        err = io.StringIO()
        with redirect_stderr(err):
            self.assertEqual(2, checks.main(["registration_draft.py"]))
        self.assertIn("registration_draft.py [--wrapped] <source.txt> <draft.json>", err.getvalue())

    def test_the_text_of_a_pdf_is_named_as_wrapped(self):
        case = next(case for case in CASES if case.get("wrapped") and case["codes"] == [])
        self.assertEqual(0, self.run_it(case["draft"], case["source"], "--wrapped")[0])
        code, out = self.run_it(case["draft"], case["source"])
        self.assertEqual(1, code)
        self.assertIn("quote-crosses-a-line", out)


if __name__ == "__main__":
    unittest.main()

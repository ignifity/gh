"""Run with:  python -m unittest discover -s tests/process -v

Holds the draft of Question 2 of the proposal against the repository.

Question 2 asks for the technology readiness level and for the research that brought the
solution there. It is pass or fail, and it fails on a level whose definition is paraphrased
and on thin evidence (docs/solicitation.md). So this test holds two things. The words of the
level in the answer are the words of the scale as docs/solicitation.md keeps them, letter by
letter. And every claim of the answer points at a file: Part 3 of docs/proposal-question-2.md
has one row for each claim, with the file that proves it and the words of that file it rests
on. A file that is named must exist, and a phrase that is quoted must be in its file word for
word. When a number of the test report changes, this test is red until the claim, and with it
the answer, says the new number.
"""
import re
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
DRAFT = ROOT / "docs" / "proposal-question-2.md"
SCALE = ROOT / "docs" / "solicitation.md"
FIRST = ROOT / "docs" / "proposal-question-1a.md"
CLAIM = re.compile(r"^(?P<about>[LMRDEW])\.(?P<number>\d+)$")
NUMBER = re.compile(r"\d+(?:[.,]\d+)*")
# Numbers of the answer that are no claim: the levels of the scale the answer names, the phase
# of the Call, the days of November 2026 on which things were done, and the year.
NO_CLAIM = {"6", "7", "2", "1", "3", "4", "5", "10", "13", "2026"}
# What the question asks for, each with the word its paragraph of the long form begins with and
# the word that names it in the short form.
ASKED = (("The level.", "TRL"), ("Objectives.", "Objectives:"), ("Method.", "Method:"), ("Results.", "Results:"),
         ("Data.", "Data:"), ("Environments.", "Environments:"), ("Who did it.", "Who:"))
# What the Call says the section must include, in its order: words of each thing as docs/solicitation.md
# keeps it, and where the long form has it.
MUST = (("method of research", ("Method. ",)),
        ("objectives and an analysis of the results", ("Objectives. ", "Results. ")),
        ("Data proving", ("Data. The data that prove the feasibility are ",)),
        ("highest level of validation", ("the highest level of validation that was conducted",)),
        ("by whom, including title", ("Environments. ", "Who did it. ", ", the founder, ")))
# What Part 4 says the answer does not say.
# An operational environment is level 7: the answer names it only as what the scale says of
# its own level, "a simulated operational environment".
NOT_SAID = (r"(?i)reviewed pull request", r"(?i)reviewed by a person", r"(?i)approved the expected findings",
            r"(?i)in production", r"(?i)(?<!simulated )operational environment", r"(?i)real users?\b")


def parts(text):
    """The parts of the draft by their number: what stands between "## Part n." and the next."""
    found = {}
    pieces = re.split(r"(?m)^## Part (\d)\. .*$", text)
    for number, body in zip(pieces[1::2], pieces[2::2]):
        found[int(number)] = body.strip()
    return found


def claims(part):
    """The rows of Part 3: (id, what the answer says, the files, the quoted phrases)."""
    rows = []
    for line in part.splitlines():
        cells = [cell.strip() for cell in line.strip().strip("|").split("|")]
        if len(cells) != 4 or not CLAIM.match(cells[0]):
            continue
        rows.append((cells[0], cells[1], re.findall(r"`([^`]+)`", cells[2]), re.findall(r'"([^"]+)"', cells[3])))
    return rows


def scale(text):
    """The levels of the scale as docs/solicitation.md keeps them: number -> (title, what the page says)."""
    levels = {}
    for line in text.splitlines():
        cells = [cell.strip() for cell in line.strip().strip("|").split("|")]
        found = re.match(r"^TRL (\d)$", cells[0]) if len(cells) == 3 else None
        if found:
            levels[found.group(1)] = (cells[1], cells[2])
    return levels


class TheDraftOfQuestionTwo(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.text = DRAFT.read_text(encoding="utf-8")
        cls.parts = parts(cls.text)
        cls.claims = claims(cls.parts[3])
        cls.scale = scale(SCALE.read_text(encoding="utf-8"))

    def test_the_draft_has_its_five_parts(self):
        self.assertEqual(sorted(self.parts), [1, 2, 3, 4, 5])

    def test_part_three_has_rows_and_each_is_read(self):
        self.assertGreaterEqual(len(self.claims), 25)
        table_rows = [line for line in self.parts[3].splitlines() if re.match(r"^\| [A-Z]\.\d", line)]
        self.assertEqual(len(table_rows), len(self.claims), "a row of Part 3 looks like a claim and is not read as one")
        ids = [claim for claim, _, _, _ in self.claims]
        self.assertEqual(len(ids), len(set(ids)), "two claims have one id")

    def test_every_thing_the_question_asks_for_has_a_claim_but_the_objectives(self):
        have = {CLAIM.match(claim).group("about") for claim, _, _, _ in self.claims}
        self.assertEqual(have, set("LMRDEW"), "the level, the method, the results, the data, the environments and who did it")

    def test_every_thing_the_call_says_the_section_must_include_has_its_place_in_the_long_form(self):
        kept = SCALE.read_text(encoding="utf-8")
        for heading in ("### Question 2", "### Question 1b"):
            self.assertIn(heading, kept, f"docs/solicitation.md no longer has the heading \"{heading}\"")
        asked = re.findall(r"(?m)^\d\. (.+)$", kept[kept.index("### Question 2"):kept.index("### Question 1b")])
        self.assertEqual(len(asked), len(MUST), "docs/solicitation.md keeps the things the Call says the section must include")
        for words, (thing, places) in zip(asked, MUST):
            self.assertIn(thing, words, f"the Call asks for \"{thing}\" at this place of its list")
            for place in places:
                self.assertIn(place, self.parts[1], f"the Call asks for \"{thing}\", and the long form no longer has \"{place.strip()}\"")

    def test_every_claim_names_one_file_and_the_file_exists(self):
        for claim, _, files, _ in self.claims:
            self.assertEqual(len(files), 1, f"{claim} names {len(files)} files: one file holds its words")
            self.assertTrue((ROOT / files[0]).is_file(), f"{claim}: {files[0]} is not a file of the repository")

    def test_every_claim_quotes_words_and_they_are_in_its_file(self):
        cache = {}
        for claim, _, files, phrases in self.claims:
            self.assertTrue(phrases, f"{claim} quotes no words")
            text = cache.setdefault(files[0], (ROOT / files[0]).read_text(encoding="utf-8"))
            for phrase in phrases:
                self.assertGreaterEqual(len(phrase), 8, f"{claim}: \"{phrase}\" is too short to prove a thing")
                self.assertIn(phrase, text, f"{claim}: {files[0]} does not say \"{phrase}\". When the file changed on purpose, "
                                            f"the claim and the answer in Parts 1 and 2 must follow")

    def test_the_scale_is_kept_with_the_levels_the_answer_may_name(self):
        for level in ("5", "6", "7"):
            self.assertIn(level, self.scale, f"docs/solicitation.md does not keep the words of TRL {level}")
            title, says = self.scale[level]
            self.assertTrue(title and says)

    def test_the_answer_names_one_level_and_its_title_is_the_one_of_the_scale_letter_by_letter(self):
        named = []
        for number in (1, 2):
            found = re.findall(r'is at TRL (\d), "([^"]+)"', self.parts[number])
            self.assertEqual(len(found), 1, f"Part {number} says its level once, as: is at TRL n, and the title in quotation marks")
            level, title = found[0]
            self.assertEqual(title, self.scale[level][0], f"Part {number} gives TRL {level} a title that is not the one of the scale")
            named.append(level)
        self.assertEqual(named[0], named[1], "the long form and the short form name the same level")
        self.assertIn(named[0], ("5", "6", "7", "8", "9"), "the Call takes levels 5 to 9")

    def test_every_other_quotation_of_the_answer_is_in_the_words_of_its_level(self):
        level = re.search(r"is at TRL (\d)", self.parts[1]).group(1)
        title, says = self.scale[level]
        for number in (1, 2):
            for quoted in re.findall(r'"([^"]+)"', self.parts[number]):
                self.assertTrue(quoted == title or quoted in says,
                                f"Part {number} quotes \"{quoted}\", which is not in the words of TRL {level} in docs/solicitation.md")

    def test_the_level_is_proved_by_a_claim_that_quotes_the_scale(self):
        level = re.search(r"is at TRL (\d)", self.parts[1]).group(1)
        title = self.scale[level][0]
        quoting = [claim for claim, _, files, phrases in self.claims if files == ["docs/solicitation.md"] and title in phrases]
        self.assertTrue(quoting, f"no claim quotes the title of TRL {level} from docs/solicitation.md")

    def test_every_thing_the_question_asks_for_has_its_place_in_both_forms(self):
        for long_word, short_word in ASKED:
            self.assertRegex(self.parts[1], rf"(?m)^{re.escape(long_word)} ", f"the long form has no paragraph that begins with {long_word}")
            self.assertIn(short_word, self.parts[2], f"the short form does not name {short_word}")

    def test_every_number_of_the_answer_is_in_a_claim(self):
        proof = " ".join(said + " " + " ".join(phrases) for _, said, _, phrases in self.claims)
        proved = set(NUMBER.findall(proof))
        for number, part in ((1, self.parts[1]), (2, self.parts[2])):
            for found in sorted(set(NUMBER.findall(part)) - NO_CLAIM):
                self.assertIn(found, proved, f"Part {number} says {found}, and no claim of Part 3 holds that number")

    def test_the_error_the_answer_says_is_the_sum_of_the_two_tests_it_quotes(self):
        (_, said, _, phrases), = [row for row in self.claims if row[0] == "R.7"]
        tests = [re.match(r"([\d,]+) findings graded, (\d+) wrong", phrase) for phrase in phrases]
        self.assertTrue(all(tests) and len(tests) == 2, "R.7 quotes the two tests the sum is made of")
        graded = sum(int(found.group(1).replace(",", "")) for found in tests)
        wrong = sum(int(found.group(2)) for found in tests)
        whole = f"{wrong} of {graded} findings"
        share = f"{100.0 * wrong / graded:.1f} percent"
        self.assertIn(whole, said)
        self.assertIn(share, said)
        for number in (1, 2):
            self.assertIn(whole, self.parts[number], f"Part {number} does not say {whole}")
            self.assertIn(share, self.parts[number], f"Part {number} does not say {share}")

    def test_the_error_is_the_one_the_answer_to_question_1a_says(self):
        """Two answers of one proposal say one number. The draft of Question 1a is held to the
        test report by its own test, and this one is held to it here."""
        first = parts(FIRST.read_text(encoding="utf-8"))[1]
        said = re.search(r"\d+ of \d+ findings differed from the expected findings[^.]*, [\d.]+ percent", self.parts[1])
        self.assertIsNotNone(said, "the long form says the error on the systems the prompt had never seen")
        numbers = NUMBER.findall(said.group(0))
        self.assertEqual(len(numbers), 3)
        self.assertIn(f"{numbers[0]} of {numbers[1]} findings", first)
        self.assertIn(f"{numbers[2]} percent", first)

    def test_the_short_form_says_no_number_the_long_form_does_not(self):
        long_form = set(NUMBER.findall(self.parts[1]))
        for found in sorted(set(NUMBER.findall(self.parts[2]))):
            self.assertIn(found, long_form, f"the short form says {found} and the long form does not")

    def test_the_answer_is_plain_text(self):
        for number in (1, 2):
            part = self.parts[number]
            for mark in ("`", "http", "|", "#", "*", "—", "–", "[", "]"):
                self.assertNotIn(mark, part, f"Part {number} is the text for the form: it holds no {mark!r}")
            self.assertNotRegex(part, r"\b(docs|src|tests|ops|rules|evaluation|interfaces|standards|register|measures|prompts|infra|scripts)/",
                                f"Part {number} names a file")
            self.assertNotRegex(part, r"run-[0-9a-f]{16}|\b4[23]\d{9}\b", f"Part {number} names a record or a workflow run")

    def test_the_answer_does_not_say_what_part_four_says_it_does_not(self):
        for number in (1, 2):
            for phrase in NOT_SAID:
                self.assertNotRegex(self.parts[number], phrase, f"Part {number} says what Part 4 says the answer does not")

    def test_the_answer_says_that_the_errors_are_against_a_draft_until_the_review_is_merged(self):
        # Until 18 November 2026 the sentence said "her review": the review was Kawtar's. Since that day it is
        # the owner's until he says otherwise (docs/decisions.md), so the answer names no reviewer.
        self.assertRegex(self.parts[1], r"Until a review by a person is merged, every measured error is stated as measured against a draft\.",
                         "the long form says what the errors are measured against. The sentence goes when the review is merged")
        self.assertIn("Every error is measured against a draft", self.parts[2], "the short form says it too")

    def test_the_draft_says_how_long_the_two_forms_are(self):
        said = re.search(r"Part 1 has about ([\d,]+) characters and Part 2 about ([\d,]+)", self.text)
        self.assertIsNotNone(said, "the draft does not say the length of its two forms")
        for number, group in ((1, 1), (2, 2)):
            stated = int(said.group(group).replace(",", ""))
            real = len(self.parts[number])
            self.assertLessEqual(abs(real - stated), 150, f"Part {number} has {real} characters and the draft says about {stated}")


if __name__ == "__main__":
    unittest.main()

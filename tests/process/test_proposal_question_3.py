"""Run with:  python -m unittest discover -s tests/process -v

Holds the draft of Questions 3a and 3b of the proposal against the repository.

Question 3b asks for the advance on the state of the art. It fails on claims in general terms,
and its risk runs the other way too: a sentence about another product that no page says. So the
test holds three things. Every claim points at a file: Part 3 of docs/proposal-question-3.md has
one row for each claim, with the file that proves it and the words of that file it rests on.
What the answer says of the existing approaches rests on docs/state-of-the-art.md, which keeps
the words of their public pages with the day they were read. And the answer does not say what
those notes say cannot be said.

Question 3a is held against a definition of innovation. Part 6 of the draft has a paragraph to
start from, and the definition it quotes is one that docs/solicitation.md keeps, letter by letter.
"""
import re
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
DRAFT = ROOT / "docs" / "proposal-question-3.md"
NOTES = ROOT / "docs" / "state-of-the-art.md"
KEPT = ROOT / "docs" / "solicitation.md"
FIRST = ROOT / "docs" / "proposal-question-1a.md"
FOURTH = ROOT / "docs" / "proposal-question-4.md"
CLAIM = re.compile(r"^(?P<about>[SECFN])\.(?P<number>\d+)$")
NUMBER = re.compile(r"\d+(?:[.,]\d+)*")
# Numbers of the answer that are no claim: the numbers of its six improvements, and of the question.
NO_CLAIM = {"1", "2", "3", "4", "5", "6"}
# The existing approaches the answer names, each with the place of its page in the sources of the notes.
APPROACHES = {"Algorithmic Impact Assessment": "open.canada.ca/", "Microsoft Purview Compliance Manager": "learn.microsoft.com/purview/",
              "Credo AI": "credo.ai/", "IBM watsonx.governance": "ibm.com/", "OneTrust AI Governance": "onetrust.com/",
              "ServiceNow AI Control Tower": "servicenow.com/", "Trustible": "trustible.ai/", "Saidot": "saidot.ai/",
              "Collibra": "collibra.com/", "Monitaur": "monitaur.ai/", "Holistic AI": "holisticai.com/",
              "Asenion": "asenion.ai/", "Modulos": "modulos.ai/"}
# Asenion was named Fairly AI here until 18 November 2026, by a page of the United Kingdom's portfolio. Its own
# pages were read that day: the answer names a maker by the name its own page gives.
FORMER = {"Asenion": "Fairly AI"}
# The two makers whose pages come nearest to the second improvement. The answer names them where it speaks of a change of a rule.
NEAREST = ("Trustible", "Saidot")
# What Part 3 of the notes says cannot be said, and what Part 4 of the draft says the answer does not say.
# "We do not say that no product can do these things" is the answer's own sentence and stays.
NOT_SAID = (r"(?i)(?<!do not say that )\bno (other )?(product|tool|platform|vendor|competitor|solution)s? "
            r"(can|could|does|do|offers?|has|have|states?|says?|gives?|judges?|measures?|names?|is|are)\b",
            r"(?i)\bthe only\b", r"(?i)\bunique(ly)?\b", r"(?i)\bthe first (product|tool|platform|solution|system)\b",
            r"(?i)more accurate", r"(?i)\bbetter than\b", r"(?i)\bexperts?\b", r"(?i)clearly ahead", r"(?i)new benchmark",
            r"(?i)(?<!does not )\breplaces? the Algorithmic", r"(?i)reviewed pull request", r"(?i)best in class|world.class",
            # What the first pass let the answer say, and the second pass took back.
            r"(?i)none says which (approved )?systems", r"(?i)none says that a result cites",
            # What the own page of one maker took back on 18 November 2026: it names a Canadian guideline.
            r"(?i)pages name are from outside Canada",
            # Makers whose pages were not read.
            r"ModelOp|Lumenova|Securiti|Enzai|FairNow")
ORDINALS = {"first": "1", "second": "2", "third": "3"}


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


def definitions(text):
    """The definitions of innovation as docs/solicitation.md keeps them: number -> the words."""
    kept = {}
    for line in text.splitlines():
        cells = [cell.strip() for cell in line.strip().strip("|").split("|")]
        found = re.match(r"^Innovation (\d)$", cells[0]) if len(cells) == 2 else None
        if found:
            kept[found.group(1)] = cells[1]
    return kept


def the_paragraph(part):
    """The paragraph of Part 6 that is text for the form: what follows "The paragraph:"."""
    pieces = part.split("The paragraph:\n\n")
    return pieces[1].strip() if len(pieces) == 2 else ""


class TheDraftOfQuestionThree(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.text = DRAFT.read_text(encoding="utf-8")
        cls.parts = parts(cls.text)
        cls.claims = claims(cls.parts[3])
        cls.notes = NOTES.read_text(encoding="utf-8")
        cls.definitions = definitions(KEPT.read_text(encoding="utf-8"))
        cls.paragraph = the_paragraph(cls.parts[6])
        # The texts that go into the form: the two forms of 3b, and the paragraph for 3a.
        cls.forms = (("Part 1", cls.parts[1]), ("Part 2", cls.parts[2]), ("the paragraph of Part 6", cls.paragraph))
        cls.improvements = {}
        for paragraph in cls.parts[1].split("\n\n"):
            begins = re.match(r"^Significant improvement (\d), ", paragraph)
            if begins:
                cls.improvements.setdefault(begins.group(1), []).append(paragraph)

    def test_the_draft_has_its_six_parts(self):
        self.assertEqual(sorted(self.parts), [1, 2, 3, 4, 5, 6])

    def test_part_three_has_rows_and_each_is_read(self):
        self.assertGreaterEqual(len(self.claims), 28)
        table_rows = [line for line in self.parts[3].splitlines() if re.match(r"^\| [A-Z]\.\d", line)]
        self.assertEqual(len(table_rows), len(self.claims), "a row of Part 3 looks like a claim and is not read as one")
        ids = [claim for claim, _, _, _ in self.claims]
        self.assertEqual(len(ids), len(set(ids)), "two claims have one id")

    def test_the_pages_of_the_others_the_error_the_change_and_the_rest_each_have_claims(self):
        have = {CLAIM.match(claim).group("about") for claim, _, _, _ in self.claims}
        # N is for the market niche: the second thing the question says the proposal must include.
        self.assertEqual(have, set("SECFN"))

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

    def test_what_the_answer_says_of_the_others_rests_on_the_notes_and_nothing_else_does(self):
        for claim, _, files, _ in self.claims:
            about = CLAIM.match(claim).group("about")
            if about == "S":
                self.assertEqual(files, ["docs/state-of-the-art.md"], f"{claim} is about a page of another product: the notes keep its words")
            else:
                self.assertNotEqual(files, ["docs/state-of-the-art.md"], f"{claim} is about Gatehouse: its proof is not in the notes")

    def test_every_approach_the_answer_names_is_in_the_notes_with_the_place_of_its_page(self):
        sources = self.notes.split("## Sources")[-1]
        for name, place in APPROACHES.items():
            self.assertIn(name, self.parts[1], f"the long form does not name {name}")
            self.assertIn(name, self.notes, f"the notes do not name {name}")
            self.assertIn(place, sources, f"the sources of the notes have no page of {name}")
        for name, former in FORMER.items():
            self.assertNotIn(former, self.parts[2], f"the short form names {name} by its former name")
            self.assertRegex(self.parts[1], rf"{name}, which was {former}", f"the long form says once what {name} was named")
            self.assertEqual(self.parts[1].count(former), 1, f"the long form names {name} by its former name more than once")

    def test_both_forms_say_whose_words_they_compare_with_and_of_which_day(self):
        day = re.search(r"The pages were read on (\d+ \w+ \d{4}) through a tool", self.notes)
        self.assertIsNotNone(day, "the notes say on which day the pages were read")
        for number in (1, 2):
            self.assertIn("public pages", self.parts[number], f"Part {number} does not say that it compares with public pages")
            self.assertIn(day.group(1), self.parts[number], f"Part {number} does not say the day the notes give: {day.group(1)}")
        self.assertIn("A product may do more than its public page tells.", self.parts[1])

    def test_both_forms_begin_with_what_the_top_of_the_scale_asks_for(self):
        for number in (1, 2):
            self.assertTrue(self.parts[number].startswith("Gatehouse offers two significant improvements over the existing approaches"),
                            f"Part {number} begins with what the scale counts: two significant improvements")

    def test_the_long_form_has_its_two_significant_improvements_one_paragraph_each(self):
        self.assertEqual(list(self.improvements), ["1", "2"], "the significant improvements of the long form are 1 and 2, in order")
        for number, paragraphs in self.improvements.items():
            self.assertEqual(len(paragraphs), 1, f"improvement {number} has {len(paragraphs)} paragraphs")

    def test_each_significant_improvement_has_a_number_what_the_pages_say_and_why_it_matters_in_that_order(self):
        for number, (paragraph,) in self.improvements.items():
            measured = re.search(r"\d+ (of \d+ findings|new requirements)", paragraph)
            self.assertIsNotNone(measured, f"improvement {number} gives no number of the prototype: the scale fails claims in general terms")
            for words in ("pages we read", "This matters because"):
                self.assertIn(words, paragraph, f"improvement {number} does not say: {words}")
            self.assertLess(measured.start(), paragraph.index("pages we read"), f"improvement {number}: what was measured comes first")
            self.assertLess(paragraph.index("pages we read"), paragraph.index("This matters because"),
                            f"improvement {number}: why it matters comes after what the pages say")

    def test_the_first_improvement_says_that_others_automate_too_and_claims_the_measurement(self):
        (paragraph,) = self.improvements["1"]
        # Three until 18 November 2026. The second read of the pages gave a fourth: the agent of Fairly AI.
        others = "four products use AI agents that assess, draft, inspect or check"
        claim = "None of the pages states how often such a judgement is right."
        for words in (others, claim):
            self.assertIn(words, paragraph, f"improvement 1 does not say: {words}")
        self.assertLess(paragraph.index(others), paragraph.index(claim), "what the others do comes before what none of them states")

    def test_the_second_improvement_names_the_two_nearest_pages_and_says_what_is_left(self):
        (paragraph,) = self.improvements["2"]
        for maker in NEAREST:
            self.assertIn(f"({maker})", paragraph, f"improvement 2 passes over {maker}, whose page comes nearest to it")
        self.assertIn("None of the pages says that an approval already given is held against the change", paragraph)
        self.assertLess(paragraph.index(f"({NEAREST[-1]})"), paragraph.index("None of the pages says"),
                        "what the nearest pages say comes before what none of them says")

    def test_the_answer_does_not_pass_over_what_the_nearest_product_in_the_same_cloud_can_do(self):
        self.assertIn("Microsoft Purview Compliance Manager can make a template from a document", self.parts[1])

    def test_the_short_form_names_both_significant_improvements(self):
        for number in ("1", "2"):
            self.assertRegex(self.parts[2], rf"(?<![0-9A-Za-z.]){number}\. [A-Z]", f"the short form does not name improvement {number}")
        for words in ("The judgement has a measured error.", "A change of the rules names the systems it touches."):
            self.assertIn(words, self.parts[2])

    def test_every_number_of_the_answer_is_in_a_claim(self):
        proof = " ".join(said + " " + " ".join(phrases) for _, said, _, phrases in self.claims)
        proved = set(NUMBER.findall(proof))
        for name, part in self.forms:
            for found in sorted(set(NUMBER.findall(part)) - NO_CLAIM):
                self.assertIn(found, proved, f"{name} says {found}, and no claim of Part 3 holds that number")

    def test_the_error_the_answer_says_is_the_sum_of_the_two_tests_it_quotes(self):
        (_, said, _, phrases), = [row for row in self.claims if row[0] == "E.4"]
        tests = [re.match(r"([\d,]+) findings graded, (\d+) wrong", phrase) for phrase in phrases]
        self.assertTrue(all(tests) and len(tests) == 2, "E.4 quotes the two tests the sum is made of")
        graded = sum(int(found.group(1).replace(",", "")) for found in tests)
        wrong = sum(int(found.group(2)) for found in tests)
        whole = f"{wrong} of {graded} findings"
        share = f"{100.0 * wrong / graded:.1f} percent"
        self.assertIn(whole, said)
        self.assertIn(share, said)
        for name, part in self.forms:
            self.assertIn(whole, part, f"{name} does not say {whole}")
            self.assertIn(share, part, f"{name} does not say {share}")

    def test_the_error_is_the_one_the_answer_to_question_1a_says(self):
        """The answers of one proposal say one number. The draft of Question 1a is held to the test
        report by its own test, and this one is held to it here."""
        first = parts(FIRST.read_text(encoding="utf-8"))[1]
        said = re.search(r"(\d+ of \d+ findings) differed from the expected findings, ([\d.]+ percent)", self.parts[1])
        self.assertIsNotNone(said, "the long form says the error on the systems the prompt had never seen")
        self.assertIn(said.group(1), first)
        self.assertIn(said.group(2), first)

    def test_the_agreement_between_two_assessments_is_the_one_the_answer_to_question_4_says(self):
        fourth = parts(FOURTH.read_text(encoding="utf-8"))[1]
        said = re.search(r"the same result on (about \d+ of \d+ requirements)", self.parts[1])
        self.assertIsNotNone(said, "the long form says how far two assessments of one system agree")
        self.assertIn(said.group(1), fourth)

    def test_the_short_form_says_no_number_the_long_form_does_not(self):
        long_form = set(NUMBER.findall(self.parts[1]))
        for found in sorted(set(NUMBER.findall(self.parts[2]))):
            self.assertIn(found, long_form, f"the short form says {found} and the long form does not")

    def test_the_answer_is_plain_text(self):
        for name, part in self.forms:
            self.assertTrue(part, f"{name} is empty")
            for mark in ("`", "http", "|", "#", "*", "—", "–", "[", "]"):
                self.assertNotIn(mark, part, f"{name} is text for the form: it holds no {mark!r}")
            self.assertNotRegex(part, r"\b(docs|src|tests|ops|rules|evaluation|interfaces|standards|register|measures|prompts|infra|scripts)/",
                                f"{name} names a file")
            self.assertNotRegex(part, r"run-[0-9a-f]{16}|\b4[23]\d{9}\b", f"{name} names a record or a workflow run")

    def test_the_answer_does_not_say_what_the_notes_say_cannot_be_said(self):
        for name, part in self.forms:
            for phrase in NOT_SAID:
                self.assertNotRegex(part, phrase, f"{name} says what the notes say cannot be said")
        for number in (1, 2):
            self.assertNotRegex(self.parts[number], r"(?i)patent", f"Part {number} speaks of a patent, and none was looked for")

    def test_both_forms_say_that_the_error_is_measured_against_a_draft_until_the_review_is_merged(self):
        for number in (1, 2):
            self.assertRegex(self.parts[number], r"Until a reviewer [^.]*has approved the expected findings, the error is measured against a draft\.",
                             f"Part {number} says what the error is measured against. The sentence goes when the review is merged")

    def test_the_long_form_ends_with_what_it_does_not_claim(self):
        last = self.parts[1].split("\n\n")[-1]
        self.assertTrue(last.startswith("What we do not claim. "), "the last paragraph of the long form says what is not claimed")
        for words in ("We do not say that no product can do these things", "We ran no other product",
                      "Gatehouse does not replace the Algorithmic Impact Assessment"):
            self.assertIn(words, last)

    def test_the_definitions_of_innovation_are_kept(self):
        self.assertEqual(sorted(self.definitions), ["1", "2", "3"], "docs/solicitation.md keeps the three definitions of the Call")
        for number, words in self.definitions.items():
            self.assertGreaterEqual(len(words), 60, f"definition {number} is kept whole")

    def test_the_paragraph_for_3a_names_one_definition_and_quotes_it_as_it_is_kept_letter_by_letter(self):
        named = re.findall(r"meets the (first|second|third) definition of innovation of the program: \"([^\"]+)\"", self.paragraph)
        self.assertEqual(len(named), 1, "the paragraph names one definition, as: meets the n-th definition of innovation of the program, and its words")
        ordinal, words = named[0]
        self.assertEqual(words, self.definitions[ORDINALS[ordinal]],
                         f"the paragraph gives the {ordinal} definition other words than docs/solicitation.md keeps")
        self.assertEqual(re.findall(r'"([^"]+)"', self.paragraph), [words], "the paragraph quotes the definition and nothing else")

    def test_the_kept_definitions_are_the_ones_of_the_call_and_not_of_the_glossary(self):
        """The glossary of the program has words in its third definition that the Call does not have.
        The paragraph quoted them until the Call was read, on 14 November 2026."""
        for words in ("generally patentable", "significant"):
            self.assertNotIn(words, self.definitions["3"], f"the third definition of the Call does not say \"{words}\"")
            self.assertNotIn(words, self.paragraph.split('"')[1], f"the paragraph quotes a definition that says \"{words}\"")

    def test_what_the_question_says_the_proposal_must_include_is_in_both_forms_or_is_named_as_a_gap(self):
        """The Call says what the answer to 3b must include. Its second thing is how the innovation creates
        competitive advantages in market niches. Either both forms speak of it, or Part 4 names the gap."""
        kept = KEPT.read_text(encoding="utf-8")
        for heading in ("### Question 3b", "## Questions 5 and 6, word for word"):
            self.assertIn(heading, kept, f"docs/solicitation.md no longer has the heading \"{heading}\"")
        asked = re.findall(r"(?m)^\d\. (.+)$", kept[kept.index("### Question 3b"):kept.index("## Questions 5 and 6, word for word")])
        self.assertEqual(len(asked), 2, "docs/solicitation.md keeps the two things the proposal must include")
        self.assertIn("Use direct comparison.", asked[0])
        self.assertIn("competitive advantages in existing market niches", asked[1])
        said = all(re.search(r"(?i)market niche", self.parts[number]) for number in (1, 2))
        named = "This is a gap against the words of the question." in self.parts[4]
        self.assertNotEqual(said, named, "either both forms speak of a market niche, or Part 4 names the gap: one of the two, and not both")

    def test_the_paragraph_for_3a_answers_what_the_question_fails_on(self):
        self.assertIn("This is not the next version of an existing product.", self.paragraph)
        self.assertIn("shown on a running prototype", self.paragraph)
        # The Call fails an answer on three things, joined by "or". Until 18 November 2026 the paragraph
        # answered two of them by their name.
        kept = KEPT.read_text(encoding="utf-8")
        for heading in ("### Question 3a", "### Question 3b"):
            self.assertIn(heading, kept, f"docs/solicitation.md no longer has the heading \"{heading}\"")
        second = re.search(r"(?m)^\| Fail, second \| (.+) \|$", kept[kept.index("### Question 3a"):kept.index("### Question 3b")])
        self.assertIsNotNone(second, "docs/solicitation.md keeps the second way to fail Question 3a")
        for words in ("incremental", "good engineering", "next version"):
            self.assertIn(words, second.group(1), f"the Call no longer fails an answer on: {words}")
            self.assertIn(words, self.paragraph, f"the paragraph does not answer by its name: {words}")

    def test_the_draft_says_how_long_the_two_forms_are(self):
        said = re.search(r"Part 1 has about ([\d,]+) characters and Part 2 about ([\d,]+)", self.text)
        self.assertIsNotNone(said, "the draft does not say the length of its two forms")
        for number, group in ((1, 1), (2, 2)):
            stated = int(said.group(group).replace(",", ""))
            real = len(self.parts[number])
            self.assertLessEqual(abs(real - stated), 150, f"Part {number} has {real} characters and the draft says about {stated}")
        third = re.search(r"The paragraph for 3a has about ([\d,]+) characters", self.text)
        self.assertIsNotNone(third, "the draft does not say the length of the paragraph for 3a")
        self.assertLessEqual(abs(len(self.paragraph) - int(third.group(1).replace(",", ""))), 150,
                             f"the paragraph for 3a has {len(self.paragraph)} characters and the draft says about {third.group(1)}")


if __name__ == "__main__":
    unittest.main()

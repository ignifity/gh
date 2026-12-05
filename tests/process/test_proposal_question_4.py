"""Run with:  python -m unittest discover -s tests/process -v

Holds the draft of Question 4 of the proposal against the repository.

Question 4 asks for the scientific and technological risks and for how each is mitigated. The
draft answers with what the tests of the prototype showed, so most of its sentences are claims
with a number. Part 3 of docs/proposal-question-4.md has one row for each claim, with the file
that proves it and the words of that file it rests on. A file that is named must exist, and a
phrase that is quoted must be in its file word for word. When a number of the test report
changes, this test is red until the claim, and with it the answer, says the new number. The
test also holds the shape the question asks for: every risk says how likely it is, what it
would cost, what stands against it today and what Phase 2 adds.
"""
import re
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
DRAFT = ROOT / "docs" / "proposal-question-4.md"
SECOND = ROOT / "docs" / "proposal-question-2.md"
RISKS = tuple(str(number) for number in range(1, 10))
CLAIM = re.compile(r"^R(?P<risk>[1-9])\.(?P<number>\d+)$")
NUMBER = re.compile(r"\d+(?:[.,]\d+)*")
# Numbers of the answer that are no claim: the numbers of the risks, the phase of the Call, and
# the two days of November 2026 between which no page changed.
NO_CLAIM = set(RISKS) | {"11", "13"}
# What each risk says in the long form, in these words.
SAYS = ("Likelihood:", "Impact:", "Today", "Phase 2:")
# What Part 4 says the answer does not say: that a risk is gone, or that a step of Phase 2 is done.
NOT_SAID = (r"(?i)reviewed pull request", r"(?i)approved the expected findings", r"(?i)guarantee", r"(?i)eliminat",
            r"(?i)fully mitigated", r"(?i)\bsolved\b", r"(?i)works (on|with) any model", r"(?i)no risk\b")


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


def risks(long_form):
    """The paragraphs of the long form by the number of their risk."""
    found = {}
    for paragraph in long_form.split("\n\n"):
        begins = re.match(r"^Risk (\d), ", paragraph)
        if begins:
            found.setdefault(begins.group(1), []).append(paragraph)
    return found


class TheDraftOfQuestionFour(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.text = DRAFT.read_text(encoding="utf-8")
        cls.parts = parts(cls.text)
        cls.claims = claims(cls.parts[3])
        cls.risks = risks(cls.parts[1])

    def test_the_draft_has_its_five_parts(self):
        self.assertEqual(sorted(self.parts), [1, 2, 3, 4, 5])

    def test_part_three_has_rows_and_each_is_read(self):
        self.assertGreaterEqual(len(self.claims), 30)
        table_rows = [line for line in self.parts[3].splitlines() if re.match(r"^\| R\d", line)]
        self.assertEqual(len(table_rows), len(self.claims), "a row of Part 3 looks like a claim and is not read as one")
        ids = [claim for claim, _, _, _ in self.claims]
        self.assertEqual(len(ids), len(set(ids)), "two claims have one id")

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

    def test_the_long_form_has_one_paragraph_for_each_risk_in_order(self):
        self.assertEqual(list(self.risks), list(RISKS), "the risks of the long form are numbered from 1 to 9, in order")
        for risk, paragraphs in self.risks.items():
            self.assertEqual(len(paragraphs), 1, f"risk {risk} has {len(paragraphs)} paragraphs")

    def test_every_risk_says_how_likely_it_is_what_it_costs_what_stands_against_it_and_what_phase_two_adds(self):
        for risk, (paragraph,) in self.risks.items():
            for word in SAYS:
                self.assertIn(word, paragraph, f"risk {risk} does not say {word}")
            self.assertLess(paragraph.index("Today"), paragraph.index("Phase 2:"), f"risk {risk} says today before Phase 2")

    def test_every_risk_has_a_claim_and_its_place_in_the_short_form(self):
        have = {CLAIM.match(claim).group("risk") for claim, _, _, _ in self.claims}
        for risk in RISKS:
            self.assertIn(risk, have, f"no claim for risk {risk}")
            self.assertRegex(self.parts[2], rf"(?<![0-9A-Za-z.]){risk}\. [A-Z]", f"the short form does not name risk {risk}")

    def test_the_two_forms_count_the_same_risks(self):
        for number in (1, 2):
            self.assertRegex(self.parts[number], r"(?i)\bnine\b", f"Part {number} says how many risks there are")
        self.assertEqual(len(self.risks), 9)

    def test_the_two_forms_say_the_same_of_how_many_risks_were_seen_in_tests(self):
        """Seven until 18 November 2026. Since then the tests showed the fourth and the fifth too."""
        long_form = re.search(r"(\w+) of the nine w(?:as|ere) seen in those tests", self.parts[1])
        short_form = re.search(r"(\w+) w(?:as|ere) seen in tests of the prototype", self.parts[2])
        self.assertIsNotNone(long_form, "the long form says how many of the nine risks were seen in the tests")
        self.assertIsNotNone(short_form, "the short form says how many of the risks were seen in tests")
        self.assertEqual(long_form.group(1), short_form.group(1), "the two forms say another count of the risks that were seen")

    def test_the_short_form_says_for_each_risk_how_it_is_mitigated_in_phase_two(self):
        """The question asks how each risk will be mitigated in Phase 2. Until 18 November 2026 the
        short form had such a step for five of the nine risks."""
        pieces = re.split(r"(?<![0-9A-Za-z.])([1-9])\. (?=[A-Z])", self.parts[2])
        said = list(zip(pieces[1::2], pieces[2::2]))
        self.assertEqual([risk for risk, _ in said], list(RISKS), "the short form names the nine risks once each, in order")
        for risk, words in said:
            self.assertEqual(words.count("Phase 2: "), 1, f"the short form gives risk {risk} one step of Phase 2, and it has {words.count('Phase 2: ')}")

    def test_every_number_of_the_answer_is_in_a_claim(self):
        proof = " ".join(said + " " + " ".join(phrases) for _, said, _, phrases in self.claims)
        proved = set(NUMBER.findall(proof))
        for number, part in ((1, self.parts[1]), (2, self.parts[2])):
            for found in sorted(set(NUMBER.findall(part)) - NO_CLAIM):
                self.assertIn(found, proved, f"Part {number} says {found}, and no claim of Part 3 holds that number")

    def test_the_error_the_answer_says_is_the_sum_of_the_two_tests_it_quotes(self):
        (_, said, _, phrases), = [row for row in self.claims if row[0] == "R1.1"]
        tests = [re.match(r"([\d,]+) findings graded, (\d+) wrong", phrase) for phrase in phrases]
        self.assertTrue(all(tests) and len(tests) == 2, "R1.1 quotes the two tests the sum is made of")
        graded = sum(int(found.group(1).replace(",", "")) for found in tests)
        wrong = sum(int(found.group(2)) for found in tests)
        whole = f"{wrong} of {graded} findings"
        share = f"{100.0 * wrong / graded:.1f} percent"
        self.assertIn(whole, said)
        self.assertIn(share, said)
        for number in (1, 2):
            self.assertIn(whole, self.parts[number], f"Part {number} does not say {whole}")
            self.assertIn(share, self.parts[number], f"Part {number} does not say {share}")

    def test_the_wrong_findings_at_high_confidence_are_the_sum_of_the_two_tests(self):
        (_, said, _, phrases), = [row for row in self.claims if row[0] == "R1.2"]
        counts = [int(re.match(r"(\d+) ", phrase).group(1)) for phrase in phrases if "high confidence" in phrase]
        self.assertEqual(len(counts), 2, "R1.2 quotes the two tests")
        self.assertIn(f"{sum(counts)} of them at high confidence", said)
        self.assertIn(f"{sum(counts)} of them were given with high confidence", self.parts[1])

    def test_the_two_thresholds_the_answer_says_are_the_ones_of_the_rows_it_quotes(self):
        """A threshold is a small number, and a small number is easily in some other claim. So
        the two sentences that say a measure of Gatehouse with its threshold are held to the
        rows of the test report their claims quote."""
        (_, _, _, phrases), = [row for row in self.claims if row[0] == "R1.6"]
        wrong = re.search(r"says ([\d.]+) percent and that the measure asks for at most (\d+) percent", " ".join(phrases))
        self.assertIsNotNone(wrong, "R1.6 quotes the measure of wrong findings with its threshold")
        self.assertIn(f"at most {wrong.group(2)} percent in the prototype, where {wrong.group(1)} was measured", self.parts[1])
        (_, _, _, phrases), = [row for row in self.claims if row[0] == "R2.5"]
        apart = re.search(r"([\d.]+) points, at most (\d+)", " ".join(phrases))
        self.assertIsNotNone(apart, "R2.5 quotes the difference between two tests with its threshold")
        self.assertIn(f"{apart.group(1)} points were measured, and at most {apart.group(2)} are allowed", self.parts[1])

    def test_the_error_and_the_agreement_are_the_ones_the_answer_to_question_2_says(self):
        """Two answers of one proposal say one number. The draft of Question 2 is held to the
        test report by its own test, and this one is held to it here."""
        second = parts(SECOND.read_text(encoding="utf-8"))[1]
        said = re.search(r"(\d+ of \d+ findings) differed from the expected findings[^.]*, ([\d.]+ percent)", self.parts[1])
        self.assertIsNotNone(said, "the long form says the error on the systems the prompt had never seen")
        self.assertIn(said.group(1), second)
        self.assertIn(said.group(2), second)
        agree = re.search(r"about \d+ of \d+ requirements", self.parts[1])
        self.assertIsNotNone(agree, "the long form says how far two assessments agree")
        self.assertIn(agree.group(0), second)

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

    def test_the_answer_says_that_the_expected_findings_are_a_draft(self):
        (third,) = self.risks["3"]
        self.assertIn("Today the expected findings are a draft by the team that wrote the prompts.", third,
                      "risk 3 says what the expected findings are today. The sentence changes when the review is merged")

    def test_the_draft_says_how_long_the_two_forms_are(self):
        said = re.search(r"Part 1 has about ([\d,]+) characters and Part 2 about ([\d,]+)", self.text)
        self.assertIsNotNone(said, "the draft does not say the length of its two forms")
        for number, group in ((1, 1), (2, 2)):
            stated = int(said.group(group).replace(",", ""))
            real = len(self.parts[number])
            self.assertLessEqual(abs(real - stated), 150, f"Part {number} has {real} characters and the draft says about {stated}")


if __name__ == "__main__":
    unittest.main()

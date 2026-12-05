"""Run with:  python -m unittest discover -s tests/process -v

Holds the draft of Question 1a of the proposal against the repository.

Every claim in the proposal points at a file, a screenshot, the test report or the video
(docs/plan.md, rule 8). Part 3 of docs/proposal-question-1a.md does that for the answer to
Question 1a: one row for each claim, with the file that proves it and the words of that file it
rests on. This test reads that part. A file that is named must exist, and a phrase that is
quoted must be in its file word for word. So when a number of the test report changes, this
test is red until the claim, and with it the answer, says the new number.
"""
import re
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
DRAFT = ROOT / "docs" / "proposal-question-1a.md"
OUTCOMES = ("1", "2", "2A", "2B", "2C", "3", "3A", "4", "4A", "4B", "4C", "4D", "4E", "5", "6", "6A", "6B", "6C")
CLAIM = re.compile(r"^C(?P<outcome>0|[1-6][A-E]?)\.(?P<number>\d+)$")
NUMBER = re.compile(r"\d+(?:[.,]\d+)*")
# Numbers of the answer that are no claim: the numbers of the outcomes themselves, the days of
# November 2026 on which things were shown, and the versions of two open formats.
NO_CLAIM = {"1", "2", "3", "4", "5", "6", "10", "13", "2026", "3.1", "1.0"}
# What Part 4 says the answer does not say. A phrase leaves this list when its proof is on the
# test report, in the same pull request that puts it into the answer.
NOT_SAID = (r"(?i)authori[sz]ed reviewer", r"(?i)private network", r"(?i)private endpoint",
            r"(?i)approved the expected findings", r"(?i)reviewed pull request", r"\bNIST\b", r"\bISO\b", r"\bEU AI Act\b")


def parts(text):
    """The parts of the draft by their number: what stands between "## Part n." and the next."""
    found = {}
    pieces = re.split(r"(?m)^## Part (\d)\. .*$", text)
    for number, body in zip(pieces[1::2], pieces[2::2]):
        found[int(number)] = body.strip()
    return found


def claims(part):
    """The rows of Part 3: (id, what the answer says, the file, the quoted phrases)."""
    rows = []
    for line in part.splitlines():
        cells = [cell.strip() for cell in line.strip().strip("|").split("|")]
        if len(cells) != 4 or not CLAIM.match(cells[0]):
            continue
        files = re.findall(r"`([^`]+)`", cells[2])
        rows.append((cells[0], cells[1], files, re.findall(r'"([^"]+)"', cells[3])))
    return rows


class TheDraftOfQuestionOneA(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.text = DRAFT.read_text(encoding="utf-8")
        cls.parts = parts(cls.text)
        cls.claims = claims(cls.parts[3])

    def test_the_draft_has_its_five_parts(self):
        self.assertEqual(sorted(self.parts), [1, 2, 3, 4, 5])

    def test_part_three_has_rows_and_each_is_read(self):
        self.assertGreaterEqual(len(self.claims), 50)
        table_rows = [line for line in self.parts[3].splitlines() if re.match(r"^\| C\d", line)]
        self.assertEqual(len(table_rows), len(self.claims), "a row of Part 3 starts with | C and is not read as a claim")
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

    def test_every_essential_outcome_has_a_claim(self):
        have = {CLAIM.match(claim).group("outcome") for claim, _, _, _ in self.claims}
        for outcome in OUTCOMES:
            self.assertIn(outcome, have, f"no claim for essential outcome {outcome}")

    def test_every_essential_outcome_has_its_place_in_both_forms_of_the_answer(self):
        long_form, short_form = self.parts[1], self.parts[2]
        for outcome in OUTCOMES:
            if outcome.isdigit():
                self.assertRegex(long_form, rf"(?m)^Essential Outcome {outcome}, ", f"the long form has no paragraph for outcome {outcome}")
                self.assertRegex(short_form, rf"(?m)^{outcome}\. ", f"the short form has no paragraph for outcome {outcome}")
            else:
                self.assertRegex(long_form, rf"(?m)^{outcome}\. ", f"the long form has no paragraph for outcome {outcome}")
                self.assertRegex(short_form, rf"(?<![0-9A-Za-z]){outcome}\. ", f"the short form does not name outcome {outcome}")

    def test_every_number_of_the_answer_is_in_a_claim(self):
        proof = " ".join(said + " " + " ".join(phrases) for _, said, _, phrases in self.claims)
        proved = set(NUMBER.findall(proof))
        for number, part in ((1, self.parts[1]), (2, self.parts[2])):
            for found in sorted(set(NUMBER.findall(part)) - NO_CLAIM):
                self.assertIn(found, proved, f"Part {number} says {found}, and no claim of Part 3 holds that number")

    def test_the_error_the_answer_says_is_the_sum_of_the_two_tests_it_quotes(self):
        """The answer adds up two tests of the report. The sum is held here, so that a change of
        one of the two numbers cannot leave the sum behind."""
        (_, said, _, phrases), = [row for row in self.claims if row[0] == "C4.2"]
        tests = [re.match(r"([\d,]+) findings graded, (\d+) wrong", phrase) for phrase in phrases]
        self.assertTrue(all(tests) and len(tests) == 2, "C4.2 quotes the two tests the sum is made of")
        graded = sum(int(found.group(1).replace(",", "")) for found in tests)
        wrong = sum(int(found.group(2)) for found in tests)
        whole = f"{wrong} of {graded} findings"
        share = f"{100.0 * wrong / graded:.1f} percent"
        self.assertIn(whole, said)
        self.assertIn(share, said)
        for number in (1, 2):
            self.assertIn(whole, self.parts[number], f"Part {number} does not say {whole}")
            self.assertIn(share, self.parts[number], f"Part {number} does not say {share}")

    def test_the_seconds_after_the_time_of_the_timer_are_the_ones_of_the_rows_it_quotes(self):
        """A small number is easily in some other claim, and the test of the numbers then lets a wrong
        one through: 52 is also the count of the new requirements. So the mornings of the timer are
        held to the rows of the test report that their claim quotes."""
        (_, _, _, phrases), = [row for row in self.claims if row[0] == "C1.5"]
        seconds = re.findall(r"(\d+) seconds after", " ".join(phrases))
        self.assertEqual(len(seconds), 2, "C1.5 quotes the two mornings of the timer")
        said = re.findall(r"started (\d+) seconds after its time", self.parts[1])
        self.assertEqual(said, seconds, "the long form says the seconds of each morning as the rows give them")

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

    def test_the_draft_says_how_long_the_two_forms_are(self):
        said = re.search(r"Part 1 has about ([\d,]+) characters and Part 2 about ([\d,]+)", self.text)
        self.assertIsNotNone(said, "the draft does not say the length of its two forms")
        for number, group in ((1, 1), (2, 2)):
            stated = int(said.group(group).replace(",", ""))
            real = len(self.parts[number])
            self.assertLessEqual(abs(real - stated), 150, f"Part {number} has {real} characters and the draft says about {stated}")


if __name__ == "__main__":
    unittest.main()

"""Run with:  python -m unittest discover -s tests/process -v

Holds the draft of Question 1b of the proposal against the repository.

Question 1b asks how the solution addresses the four Additional Outcomes of the challenge. Three
of the four are met only in part, so the risk of this answer is that it says more than runs.
The test holds two things. Every claim points at a file: Part 3 of docs/proposal-question-1b.md
has one row for each claim, with the file that proves it and the words of that file it rests
on. And every outcome says, in its own paragraph, what runs today, what is not there, and what
Phase 2 adds, in that order.
"""
import re
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
DRAFT = ROOT / "docs" / "proposal-question-1b.md"
OUTCOMES = ("1", "2", "3", "4")
CLAIM = re.compile(r"^A(?P<outcome>[1-4])\.(?P<number>\d+)$")
NUMBER = re.compile(r"\d+(?:[.,]\d+)*")
# Numbers of the answer that are no claim: the numbers of the outcomes, and the phase of the Call.
NO_CLAIM = set(OUTCOMES)
# What each outcome says is not there today, in these words. The answer may not lose them
# before the thing is built and shown.
NOT_THERE = {"1": "On premises was not tried.", "2": "its findings and comments are in English",
             "3": "are not built.", "4": "Not built:"}
# What Part 4 says the answer does not say.
# Teams is the product, with its capital letter: the delivery teams of an organization are not meant.
NOT_SAID = (r"(?i)\bis bilingual\b", r"(?i)\bfully\b", r"(?i)runs on premises", r"(?i)supports? on.premises",
            r"(?i)multi.?tenant", r"\bTeams\b", r"(?i)\bFrench\b[^.]*\b(board|interface)\b", r"(?i)reviewed pull request",
            # The bus has no interface in front: two classes read it with the client of Service Bus. The first
            # draft said otherwise, in both forms (docs/on-premises-notes.md, Part 4).
            r"(?i)message bus[^.]*\binterfaces?\b", r"(?i)other services sit behind interfaces")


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


def outcomes(long_form):
    """The paragraphs of the long form by the number of their outcome."""
    found = {}
    for paragraph in long_form.split("\n\n"):
        begins = re.match(r"^Additional Outcome (\d), ", paragraph)
        if begins:
            found.setdefault(begins.group(1), []).append(paragraph)
    return found


class TheDraftOfQuestionOneB(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.text = DRAFT.read_text(encoding="utf-8")
        cls.parts = parts(cls.text)
        cls.claims = claims(cls.parts[3])
        cls.outcomes = outcomes(cls.parts[1])

    def test_the_draft_has_its_five_parts(self):
        self.assertEqual(sorted(self.parts), [1, 2, 3, 4, 5])

    def test_part_three_has_rows_and_each_is_read(self):
        self.assertGreaterEqual(len(self.claims), 12)
        table_rows = [line for line in self.parts[3].splitlines() if re.match(r"^\| A\d", line)]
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

    def test_the_long_form_has_one_paragraph_for_each_of_the_four_outcomes_in_order(self):
        self.assertEqual(list(self.outcomes), list(OUTCOMES), "the outcomes of the long form are numbered from 1 to 4, in order")
        for outcome, paragraphs in self.outcomes.items():
            self.assertEqual(len(paragraphs), 1, f"outcome {outcome} has {len(paragraphs)} paragraphs")

    def test_every_outcome_says_what_runs_today_what_is_not_there_and_what_phase_two_adds_in_that_order(self):
        for outcome, (paragraph,) in self.outcomes.items():
            for word in ("Today", NOT_THERE[outcome], "Phase 2:"):
                self.assertIn(word, paragraph, f"outcome {outcome} does not say: {word}")
            self.assertLess(paragraph.index("Today"), paragraph.index(NOT_THERE[outcome]), f"outcome {outcome}: today comes first")
            self.assertLess(paragraph.index(NOT_THERE[outcome]), paragraph.index("Phase 2:"), f"outcome {outcome}: Phase 2 comes last")

    def test_every_outcome_has_a_claim_and_its_place_in_the_short_form(self):
        have = {CLAIM.match(claim).group("outcome") for claim, _, _, _ in self.claims}
        for outcome in OUTCOMES:
            self.assertIn(outcome, have, f"no claim for outcome {outcome}")
            self.assertRegex(self.parts[2], rf"(?<![0-9A-Za-z.]){outcome}\. [A-Z]", f"the short form does not name outcome {outcome}")

    def test_both_forms_say_that_all_four_outcomes_are_addressed(self):
        for number in (1, 2):
            self.assertTrue(self.parts[number].startswith("Gatehouse addresses the four Additional Outcomes."),
                            f"Part {number} begins with what the scale asks for: all four addressed")

    def test_the_short_form_also_says_what_is_not_there(self):
        for words in ("On premises was not tried", "reads and writes English today", "one deployment serves one organization today"):
            self.assertIn(words, self.parts[2], f"the short form does not say: {words}")

    def test_every_number_of_the_answer_is_in_a_claim(self):
        proof = " ".join(said + " " + " ".join(phrases) for _, said, _, phrases in self.claims)
        proved = set(NUMBER.findall(proof))
        for number, part in ((1, self.parts[1]), (2, self.parts[2])):
            for found in sorted(set(NUMBER.findall(part)) - NO_CLAIM):
                self.assertIn(found, proved, f"Part {number} says {found}, and no claim of Part 3 holds that number")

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

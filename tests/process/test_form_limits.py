"""Run with:  python -m unittest discover -s tests/process -v

Holds the texts of the proposal under the limits of the form.

The online Proposal Submission Form gives each box of text a maximum number of characters. The
limits were read in the live draft of the form on 18 November 2026, and docs/proposal.md keeps
them in a table. This test holds that table to the numbers the form gave, holds each text of the
repository that a box takes under the limit of its box, and holds that each draft says the limit
of its question. A text is counted as plain text, with its spaces, and a line break as one
character.
"""
import re
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
DOCS = ROOT / "docs"
PLAN = DOCS / "proposal.md"

# The limits the live form gave on 18 November 2026, box by box.
FORM = {"Abstract": 500, "Background IP": 500, "1a": 6000, "1b": 3000, "2b": 2500, "3a": 2000,
        "3b": 2000, "4": 2000, "5": 2000, "8": 1000, "9": 2000, "10": 3000, "Line of business": 300}
# The box, and the draft whose Part 2 is the text for it.
TEXTS = (("1a", "proposal-question-1a.md"), ("1b", "proposal-question-1b.md"),
         ("2b", "proposal-question-2.md"), ("3b", "proposal-question-3.md"), ("4", "proposal-question-4.md"))


def parts(text):
    """The parts of a draft by their number: what stands between "## Part n." and the next."""
    found = {}
    pieces = re.split(r"(?m)^## Part (\d)\. .*$", text)
    for number, body in zip(pieces[1::2], pieces[2::2]):
        found[int(number)] = body.strip()
    return found


class FormLimitsTest(unittest.TestCase):

    def setUp(self):
        plan = PLAN.read_text(encoding="utf-8")
        start = "## The limits of the form, read on 18 November"
        self.assertIn(start, plan, "docs/proposal.md has no section on the limits of the form")
        self.limits = plan.split(start, 1)[1].split("\n## ", 1)[0]

    def table(self):
        found = {}
        for line in self.limits.splitlines():
            cells = [cell.strip() for cell in line.strip().strip("|").split("|")]
            if len(cells) == 3 and re.fullmatch(r"\d{1,2},\d{3}|\d{3}", cells[1]):
                found[cells[0]] = int(cells[1].replace(",", ""))
        return found

    def test_the_plan_keeps_the_limits_the_form_gave(self):
        self.assertEqual(self.table(), FORM, "the table of docs/proposal.md is not the limits the form gave on 18 November")

    def test_each_short_form_fits_its_box(self):
        for box, name in TEXTS:
            text = parts((DOCS / name).read_text(encoding="utf-8"))[2]
            self.assertLessEqual(len(text), FORM[box],
                                 f"Part 2 of docs/{name} has {len(text)} characters, and the box of {box} takes {FORM[box]}")

    def test_the_paragraph_for_3a_fits_its_box(self):
        part = parts((DOCS / "proposal-question-3.md").read_text(encoding="utf-8"))[6]
        paragraph = part.split("The paragraph:", 1)[1].strip()
        self.assertLessEqual(len(paragraph), FORM["3a"], f"the paragraph for 3a has {len(paragraph)} characters")

    def test_each_draft_says_the_limit_of_its_question(self):
        for box, name in TEXTS:
            text = (DOCS / name).read_text(encoding="utf-8")
            if box == "3b":
                self.assertEqual(FORM["3a"], FORM["3b"], "the draft of 3a and 3b says one limit for both")
                said = f"The limit of the form is {FORM['3b']:,} characters for each of the two questions"
            else:
                said = f"The limit of the form is {FORM[box]:,} characters"
            self.assertIn(said, text, f"docs/{name} does not say the limit of its question")
            self.assertNotIn("not known yet", text, f"docs/{name} still says that the limit is not known")


if __name__ == "__main__":
    unittest.main()

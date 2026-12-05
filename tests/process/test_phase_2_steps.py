"""Run with:  python -m unittest discover -s tests/process -v

Holds the list of what the draft answers promise for Phase 2 against the answers.

The project plan of Phase 2 is Question 6 of the proposal. The draft answers to Questions 4 and
1b each end every risk and every additional outcome with a promise for Phase 2. An evaluator
reads the answers together, so a promise that is no milestone of the plan is a hole. This test
keeps docs/phase-2-steps.md whole: each promise of an answer is in its table, word for word, and
each row of the table is a promise an answer still makes.
"""
import re
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
LIST = ROOT / "docs" / "phase-2-steps.md"
ANSWERS = (("4", "proposal-question-4.md", "Risk"), ("1b", "proposal-question-1b.md", "Additional Outcome"))


def promises():
    """Every promise of the long form of an answer: (answer, where, the words from Phase 2 on)."""
    found = []
    for answer, name, kind in ANSWERS:
        pieces = re.split(r"(?m)^## Part (\d)\. .*$", (ROOT / "docs" / name).read_text(encoding="utf-8"))
        long_form = pieces[2]
        for paragraph in long_form.split("\n\n"):
            head = re.match(rf"^({kind} \d), ", paragraph.strip())
            if head:
                at = paragraph.find("Phase 2:")
                found.append((answer, head.group(1), paragraph[at:].strip() if at >= 0 else ""))
    return found


def listed():
    """The rows of Part 1 of the list: (answer, where, the promise, the package)."""
    text = LIST.read_text(encoding="utf-8")
    part = text[text.index("## Part 1."):text.index("## Part 2.")]
    rows = []
    for line in part.splitlines():
        cells = [cell.strip() for cell in line.strip().strip("|").split("|")]
        if len(cells) == 5 and cells[0] in ("4", "1b"):
            rows.append((cells[0], cells[1].split(",")[0], cells[2], cells[3]))
    return rows


def packages():
    """The letters of Part 2 of the list."""
    text = LIST.read_text(encoding="utf-8")
    part = text[text.index("## Part 2."):text.index("## Part 3.")]
    return [line.strip().strip("|").split("|")[0].strip() for line in part.splitlines() if re.match(r"^\| [A-Z] \|", line)]


class ThePromisesOfPhaseTwo(unittest.TestCase):
    def test_every_risk_and_every_additional_outcome_ends_with_a_promise(self):
        found = promises()
        self.assertEqual(13, len(found), "nine risks and four additional outcomes")
        for answer, where, promise in found:
            self.assertTrue(promise.startswith("Phase 2: "), f"Question {answer}, {where} has no promise for Phase 2")
            self.assertTrue(promise.endswith("."), f"Question {answer}, {where}: the promise runs to the end of its paragraph")

    def test_every_promise_of_an_answer_is_in_the_list_word_for_word(self):
        rows = {(answer, where): promise for answer, where, promise, _ in listed()}
        for answer, where, promise in promises():
            self.assertIn((answer, where), rows, f"Question {answer}, {where} is not in docs/phase-2-steps.md")
            self.assertEqual(promise, rows[(answer, where)],
                             f"Question {answer}, {where}: the answer and the list say the promise in other words. "
                             "The plan of Question 6 is written from the list, so the list follows the answer")

    def test_every_row_of_the_list_is_a_promise_an_answer_still_makes(self):
        made = {(answer, where) for answer, where, _ in promises()}
        rows = listed()
        self.assertEqual(len(rows), len({(answer, where) for answer, where, _, _ in rows}), "a promise is listed twice")
        for answer, where, _, _ in rows:
            self.assertIn((answer, where), made, f"the list holds Question {answer}, {where}, which no answer promises")

    def test_every_promise_has_a_package_and_every_package_is_described(self):
        described = packages()
        self.assertEqual(len(described), len(set(described)), "a package is described twice")
        for answer, where, _, package in listed():
            self.assertIn(package, described, f"Question {answer}, {where} is in package {package}, which Part 2 does not describe")

    def test_the_list_says_that_it_is_no_plan(self):
        text = LIST.read_text(encoding="utf-8")
        self.assertIn("it has no dates, no effort and no money", text)


if __name__ == "__main__":
    unittest.main()

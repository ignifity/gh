"""Run with:  python -m unittest discover -s tests/process -v

Holds the notes on what Microsoft documents for an organization's own hardware.

docs/on-premises-notes.md is material for Question 1b of the proposal and for the plan of Phase 2.
The risk of such a page is the risk of every statement about a service: that it is said from
memory. A test cannot read a page of Microsoft. It can hold that every statement names the page
it was read on, that every page is listed with its address and the day it was last updated, that
what the notes say of the repository is in the repository, and that the draft of the answer points
at the notes and says the same count.
"""
import re
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
NOTES = ROOT / "docs" / "on-premises-notes.md"
DRAFT = ROOT / "docs" / "proposal-question-1b.md"
ROW = re.compile(r"^\| (\d+) \| (.+) \| (\S+) \| (\d{4}-\d{2}-\d{2}) \|$")
CITED = re.compile(r"\b[Pp]ages? (\d+)(?: and (\d+))?")
FIRST_CELLS_OF_PART_ONE = re.compile(r"^\|.*\| (\d+) \|$")


def section(text, start, end=None):
    """What stands between two headings of the notes."""
    begin = text.index(start)
    return text[begin:text.index(end, begin)] if end else text[begin:]


def pages(text):
    """The rows of the table of pages: (number, title, address, last updated)."""
    rows = []
    for line in section(text, "## The pages").splitlines():
        row = ROW.match(line.strip())
        if row:
            rows.append((int(row.group(1)), row.group(2), row.group(3), row.group(4)))
    return rows


def cited(text):
    """Every page number that a statement of the notes names."""
    body = text[:text.index("## The pages")]
    found = set()
    for first, second in CITED.findall(body):
        found.add(int(first))
        if second:
            found.add(int(second))
    for line in section(body, "## Part 1.", "## Part 2.").splitlines():
        cell = FIRST_CELLS_OF_PART_ONE.match(line.strip())
        if cell:
            found.add(int(cell.group(1)))
    return found


class TheNotesOnAnOrganizationsOwnHardware(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.text = NOTES.read_text(encoding="utf-8")
        cls.pages = pages(cls.text)

    def test_every_page_has_a_number_an_address_of_microsoft_learn_and_a_day(self):
        self.assertGreaterEqual(len(self.pages), 20)
        table = [line for line in section(self.text, "## The pages").splitlines() if re.match(r"^\| \d", line)]
        self.assertEqual(len(table), len(self.pages), "a row of the table of pages is not read as one")
        self.assertEqual([number for number, _, _, _ in self.pages], list(range(1, len(self.pages) + 1)),
                         "the pages are numbered from 1, with no gap")
        addresses = [address for _, _, address, _ in self.pages]
        self.assertEqual(len(addresses), len(set(addresses)), "one address is listed twice")
        for number, _, address, day in self.pages:
            self.assertTrue(address.startswith("https://learn.microsoft.com/"), f"page {number} is not a page of Microsoft Learn")
            self.assertLessEqual(day, "2026-11-13", f"page {number} was last updated after the day it was read")

    def test_the_notes_say_how_many_pages_were_read(self):
        said = re.search(r"(\d+) pages\. They are listed at the end", self.text)
        self.assertIsNotNone(said, "the notes do not say how many pages were read")
        self.assertEqual(int(said.group(1)), len(self.pages))

    def test_every_page_a_statement_names_is_listed_and_every_listed_page_is_named(self):
        numbers = {number for number, _, _, _ in self.pages}
        named = cited(self.text)
        self.assertFalse(named - numbers, f"a statement names a page that is not listed: {sorted(named - numbers)}")
        self.assertFalse(numbers - named, f"a page is listed and no statement rests on it: {sorted(numbers - named)}")

    def test_every_row_of_a_piece_names_a_page(self):
        rows = [line for line in section(self.text, "## Part 2.", "## Part 3.").splitlines()
                if line.startswith("| ") and not line.startswith(("| Piece", "|---"))]
        self.assertGreaterEqual(len(rows), 12)
        for row in rows:
            cells = [cell.strip() for cell in row.strip().strip("|").split("|")]
            self.assertEqual(len(cells), 5, f"the row of {cells[0]} has {len(cells)} cells")
            self.assertRegex(cells[2], CITED, f"{cells[0]}: what a page of Microsoft says is said without its page")
            self.assertTrue(cells[3] and cells[4], f"{cells[0]}: the status or what follows is empty")

    def test_what_the_notes_say_of_the_repository_is_in_the_repository(self):
        for path in sorted(set(re.findall(r"`([A-Za-z0-9_./-]+\.(?:md|cs|json|bicep))`", self.text))):
            self.assertTrue((ROOT / path).is_file(), f"the notes name {path}, which is not a file of the repository")
        for folder in sorted(set(re.findall(r"`([a-z]+/)`", self.text))):
            self.assertTrue((ROOT / folder).is_dir(), f"the notes name {folder}, which is not a folder of the repository")
        source = "\n".join(path.read_text(encoding="utf-8") for path in sorted((ROOT / "src").rglob("*.cs")))
        interfaces = sorted(set(re.findall(r"`(I[A-Z][A-Za-z]+)`", self.text)))
        self.assertGreaterEqual(len(interfaces), 8)
        for name in interfaces:
            self.assertIn(f"public interface {name}", source, f"the notes name the interface {name}, which the code does not declare")
        for name in ("WorkQueueWorker", "AuditQueueWorker"):
            self.assertIn(f"`{name}`", self.text)
            self.assertIn(f"public sealed class {name}(", source, f"the notes name the class {name}, which the code does not have")

    def test_the_bus_is_read_by_two_classes_with_no_interface_in_front(self):
        # What Part 4 of the notes corrects in the answer. The day an interface stands in front of
        # the bus, this test says so, and the notes and the answer follow.
        readers = [path.name for path in sorted((ROOT / "src").rglob("*.cs"))
                   if re.search(r"client\.Create(Session)?Processor\(", path.read_text(encoding="utf-8"))]
        self.assertEqual(readers, ["AuditQueueWorker.cs", "WorkQueueWorker.cs"])
        self.assertIn("**No interface stands in front of the bus.**", self.text)

    def test_the_notes_say_that_nothing_was_tried_and_who_reads_before_the_form(self):
        self.assertIn("nothing here was tried, and nothing here is decided", self.text)
        self.assertIn("Before a sentence of this page goes into the form, a person reads it on the page.", self.text)

    def test_the_draft_of_question_1b_points_at_the_notes_and_says_the_same_count(self):
        draft = DRAFT.read_text(encoding="utf-8")
        part_four = section(draft, "## Part 4.", "## Part 5.")
        self.assertIn("`docs/on-premises-notes.md`", part_four)
        said = re.search(r"(\d+) pages \(`docs/on-premises-notes\.md`\)", part_four)
        self.assertIsNotNone(said, "Part 4 of the draft does not say how many pages were read")
        self.assertEqual(int(said.group(1)), len(self.pages))


if __name__ == "__main__":
    unittest.main()

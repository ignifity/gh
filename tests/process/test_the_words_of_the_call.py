"""Run with:  python -m unittest discover -s tests/process -v

Holds what docs/solicitation.md keeps of the Call for Proposals, and what follows from it.

Until 14 November 2026 the words of the questions were kept from public pages of the program,
and several things were marked as to check in it. The Call itself is a file of the repository
proposal-ssc, which this repository does not hold, so no test can read it. On 14 November the
session read it and held every sentence that docs/solicitation.md gives as the words of the Call
against the text of the file: the entry of that day in docs/decisions.md has the count.

What a test can hold is the shape of what was kept, and that the other pages follow it. Each of
the ten questions is kept in a table of the words of the Call, with its title. No kept word is
the one of the page of the challenge where the Call differs. The pages named in the tables of the
evaluation are the Call's own. Nothing that the Call was read for is still marked to check in the
Call. The question for the contracting authority is the one that was given to Kawtar, and the
second question is withdrawn. And the financial proposal, which is no answer of the ten, has an
owner in the proposal plan.
"""
import re
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
KEPT = ROOT / "docs" / "solicitation.md"
PLAN = ROOT / "docs" / "proposal.md"
# Each question, with the heading that ends its section and the page of the Call the tables of the evaluation name.
QUESTIONS = (("1a", "### Question 2", "CFP page 47"),
             ("2", "### Question 1b", "CFP page 48"),
             ("1b", "### Question 4", "CFP page 52"),
             ("4", "## The definitions of innovation, and the scale of the advance", "CFP page 53"),
             ("3a", "### Question 3b", "CFP page 49"),
             ("3b", "## Questions 5 and 6, word for word", "CFP pages 50 to 51"),
             ("5", "### Question 6", "CFP page 53"),
             ("6", "## Questions 7 to 10, word for word", "CFP page 54"),
             ("7", "### Question 8", "CFP page 54"),
             ("8", "### Question 9", "CFP page 55"),
             ("9", "### Question 10", "CFP page 56"),
             ("10", "### The scoring plan of 4 November, held against these words", "CFP page 57"))
# The pages that follow the kept words: the drafts, the material and the notes.
FOLLOW = sorted((ROOT / "docs").glob("proposal*.md")) + [ROOT / "docs" / "state-of-the-art.md", KEPT]
# What a page said while the Call could not be read.
NOT_READ = (r"(?i)to check in the Call", r"Neither page is in this repository", r"(?i)are not in this repository",
            r"(?i)the Call may ask for another scale", r"(?i)if the Call has these words")


def section(text, start, end):
    """What a file holds from one heading to the next one named. Nothing, when a heading is gone."""
    if start not in text or end not in text[text.index(start):]:
        return ""
    begin = text.index(start)
    return text[begin:text.index(end, begin)]


def rows(part):
    """The rows of the tables of a part: the cells of each."""
    found = []
    for line in part.splitlines():
        if line.startswith("|"):
            cells = [cell.strip() for cell in line.strip().strip("|").split("|")]
            if not all(set(cell) <= set("-") for cell in cells):
                found.append(cells)
    return found


class TheWordsOfTheCall(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.kept = KEPT.read_text(encoding="utf-8")
        cls.questions = {name: section(cls.kept, f"### Question {name}\n", end) for name, end, _ in QUESTIONS}
        cls.evaluation = section(cls.kept, "## Evaluation, Phase 2 entry", "## The diff against plan.md section 5")

    def test_the_file_says_where_the_call_is_and_since_when_it_is_read(self):
        head = self.kept[:self.kept.index("## The two notices")]
        for words in ("Since 14 November 2026 the session reads the Call itself", "proposal-ssc", "pages 47 to 57",
                      "The file is not copied into this repository"):
            self.assertIn(words, head, f"the head of docs/solicitation.md no longer says \"{words}\"")

    def test_each_of_the_ten_questions_is_kept_in_a_table_of_the_words_of_the_call(self):
        for name, _, _ in QUESTIONS:
            part = self.questions[name]
            self.assertTrue(part, f"docs/solicitation.md has no section \"### Question {name}\", or the heading after it is gone")
            table = rows(part)
            self.assertIn(["What", "The words of the Call"], table, f"Question {name} has no table of the words of the Call")
            titles = [cells[1] for cells in table if cells[0] == "Title"]
            self.assertEqual(len(titles), 1, f"Question {name} has one row for its title")
            number = re.sub(r"(\d+)([ab])", r"\1 ?\2", name)
            self.assertRegex(titles[0], rf"^Question {number}: ", f"the title of Question {name} begins with its number")
            self.assertGreaterEqual(len([cells for cells in table if len(cells) == 2 and cells[0] not in ("What", "Definition")]), 5,
                                    f"Question {name} is kept with its question and its scale")

    def test_no_kept_word_is_the_one_of_the_page_of_the_challenge_where_the_call_differs(self):
        """The page of the challenge says Applicant (offeror) where the Call says Offeror."""
        for name, _, _ in QUESTIONS:
            for cells in rows(self.questions[name]):
                self.assertNotRegex(" ".join(cells), r"Applicants? \(offerors?\)", f"Question {name} keeps a word of the page and not of the Call")
            self.assertNotIn("The words of the page", self.questions[name])

    def test_the_tables_of_the_evaluation_name_the_pages_of_the_call(self):
        self.assertTrue(self.evaluation, "docs/solicitation.md no longer has the tables of the evaluation")
        table = rows(self.evaluation)
        for name, _, page in QUESTIONS:
            found = [cells for cells in table if re.match(rf"^{name} ", cells[0])]
            self.assertTrue(found, f"the tables of the evaluation have no row for Question {name}")
            for cells in found:
                self.assertEqual(cells[-1], page, f"Question {name} is on {page.replace('CFP ', '')} of the Call")

    def test_the_two_lists_the_call_gives_for_question_2_and_question_3b_are_kept_whole(self):
        second = re.findall(r"(?m)^\d\. (.+)$", self.questions["2"])
        self.assertEqual(len(second), 5, "Question 2: the five things the section must include")
        self.assertEqual(len(re.findall(r"(?m)^\* \((\d)\) ", self.questions["2"])), 6, "Question 2: the six ways to fail")
        third = re.findall(r"(?m)^\d\. (.+)$", self.questions["3b"])
        self.assertEqual(len(third), 2, "Question 3b: the two things the proposal must include")

    def test_the_scale_of_question_1a_is_kept_with_the_words_the_enquiry_rests_on(self):
        first = self.questions["1a"]
        for words in ("clearly addresses all Essential Outcomes identified in the challenge",
                      "little to no scientific and/or technological evidence that the proposed solution is likely to meet all Essential Outcomes"):
            self.assertIn(words, first, f"Question 1a no longer keeps \"{words}\"")
        asked = section(self.kept, "## The question for the contracting authority", "### A second question: not needed")
        self.assertTrue(asked, "docs/solicitation.md no longer has the question for the contracting authority")
        for words in ("not yet implemented, or only partly implemented, at the time of the proposal",
                      "as Qussai gave it to Kawtar by email on 10 November", "No record says that it was sent",
                      "To send the question or not is Kawtar's", "A second wording, which quotes the scale"):
            self.assertIn(words, asked, f"the question for the contracting authority no longer says \"{words}\"")
        for quoted in re.findall(r'"(clearly addresses[^"]+|little to no[^"]+)"', asked):
            self.assertIn(quoted, first, f"the question quotes \"{quoted}\", which Question 1a does not keep")

    def test_the_pathway_is_kept_in_the_words_of_the_call(self):
        pathway = section(self.kept, "### What the Call says of the Pathway", "## Evaluation, Phase 2 entry")
        self.assertTrue(pathway, "the section on the Pathway no longer keeps what the Call says")
        self.assertIn(["Where", "The words of the Call"], rows(pathway))
        for words in ("ISC Challenge Stream Phase 2 Contract or an ISC Testing Stream Contract", "has reached TRL 9",
                      "end 12 months later", "between TRL 7- 9", "No question to the contracting authority is needed"):
            self.assertIn(words, pathway, f"the section on the Pathway no longer says \"{words}\"")

    def test_nothing_the_call_was_read_for_is_still_marked_to_check_in_the_call(self):
        for page in FOLLOW:
            text = page.read_text(encoding="utf-8")
            for phrase in NOT_READ:
                self.assertNotRegex(text, phrase, f"docs/{page.name} still speaks as if the Call was not read")

    def test_the_financial_proposal_is_kept_and_has_an_owner(self):
        mechanics = section(self.kept, "## Submission mechanics", "## Contracting authority, two addresses")
        self.assertIn('"Offerors must complete the Financial Proposal set out in the Proposal Submission Form." (3.4.3)', mechanics)
        plan = PLAN.read_text(encoding="utf-8")
        paragraph = [line for line in plan.splitlines() if line.startswith("The financial proposal. ")]
        self.assertEqual(len(paragraph), 1, "docs/proposal.md has one paragraph on the financial proposal")
        for words in ("Since 14 November it is Kawtar's", "with the numbers from Qussai", "at or under one third"):
            self.assertIn(words, paragraph[0], f"the paragraph on the financial proposal no longer says \"{words}\"")

    def test_how_a_contract_pays_and_who_owns_what_is_made_are_kept_in_the_words_of_the_call(self):
        money = section(self.kept, "## Money and duration", "## Entry conditions")
        for words in ("no more than once a month, for costs incurred in the performance of the Work",
                      "Canada has accepted, all Work associated with the milestone"):
            self.assertIn(words, money, f"the section on money no longer says \"{words}\"")
        owns = section(self.kept, "## Who owns what the project makes", "## The Pathway to commercialization, as its pages give it")
        self.assertIn(["Clause", "The words of the Call"], rows(owns))
        for words in ("belong to the Contractor as soon as they come into existence",
                      "Canada has unrestricted ownership rights in any prototype",
                      "for a person who knows the law"):
            self.assertIn(words, owns, f"the section on who owns what is made no longer says \"{words}\"")


if __name__ == "__main__":
    unittest.main()

"""Run with:  python -m unittest discover -s tests/process -v

Holds the material for Question 10 of the proposal against the repository.

Question 10 asks for the plan to commercialize the solution after Phase 2, and names the
Pathway to commercialization of the program. The answer is written by a person.
docs/proposal-question-10-material.md is what public pages and the repository say that bears on
it. This test keeps the page true to its files. The words of the question that it quotes are the
ones docs/solicitation.md keeps. What it says of the Pathway rests on the words that
docs/solicitation.md keeps from the Call and from the pages of the program, in the section on
the Pathway and nowhere else, so a page that is read again and differs changes that file first. Every other
sentence with a proof names a file and words that are in it. And the page has no price and no
sum.
"""
import re
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
PAGE = ROOT / "docs" / "proposal-question-10-material.md"
KEPT = ROOT / "docs" / "solicitation.md"
STEPS = ROOT / "docs" / "phase-2-steps.md"
SIXTH = ROOT / "docs" / "proposal-question-6-material.md"
PROOF = re.compile(r"^[WR]\d+$")
USED = re.compile(r"\(([WR]\d+)\)")
WORDS = {2: "Two", 3: "Three", 4: "Four"}
# The words of the question and of its scale that Part 1 quotes.
QUOTED = ("Explain your plan to commercialize the solution after Phase 2 into the commercial marketplace and/or ISC's Pathway to commercialization.",
          "a clear, comprehensive and realistic strategy",
          "there are gaps and/or elements of the strategy is vague",
          "after Phase 2")
PATHWAY = "## The Pathway to commercialization, as its pages give it"
# The two files that name two models, and the word each uses.
MODELS = {"R7": "engagement", "R8": "licence"}


def parts(text):
    """The parts of the page by their number: what stands between "## Part n." and the next."""
    pieces = re.split(r"(?m)^## Part (\d)\. .*$", text)
    return {int(number): body.strip() for number, body in zip(pieces[1::2], pieces[2::2])}


def table(part, cells_in_a_row, first):
    """The rows of a table whose first cell matches: the cells of each."""
    found = []
    for line in part.splitlines():
        cells = [cell.strip() for cell in line.strip().strip("|").split("|")]
        if len(cells) == cells_in_a_row and re.match(first, cells[0]):
            found.append(cells)
    return found


def section(text, start, end):
    """What a file holds from one heading to the next one named. Nothing, when a heading is gone."""
    return text[text.index(start):text.index(end)] if start in text and end in text else ""


class TheMaterialForQuestionTen(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.text = PAGE.read_text(encoding="utf-8")
        cls.parts = parts(cls.text)
        cls.kept = KEPT.read_text(encoding="utf-8")
        cls.proofs = table(cls.parts.get(5, ""), 4, r"^[WR]\d+$")

    def test_the_page_has_its_six_parts(self):
        self.assertEqual(sorted(self.parts), [1, 2, 3, 4, 5, 6])

    def test_the_kept_words_have_the_headings_this_test_reads_between(self):
        for heading in ("### Question 10", "### The scoring plan of 4 November, held against these words", PATHWAY, "## Evaluation, Phase 2 entry"):
            self.assertIn(heading, self.kept, f"docs/solicitation.md no longer has the heading \"{heading}\"")

    def test_the_words_of_the_question_are_the_kept_ones(self):
        asked = section(self.kept, "### Question 10", "### The scoring plan of 4 November, held against these words")
        for words in QUOTED:
            self.assertIn(f'"{words}"', self.parts.get(1, ''), f"Part 1 quotes \"{words}\"")
            self.assertIn(words, asked, f"docs/solicitation.md does not keep \"{words}\" under Question 10")

    def test_the_things_to_address_are_as_many_as_the_question_names(self):
        asked = section(self.kept, "### Question 10", "### The scoring plan of 4 November, held against these words")
        things = re.findall(r"(?m)^\d\. (.+)$", asked)
        self.assertIn(len(things), WORDS, "docs/solicitation.md keeps the things Question 10 asks to address")
        self.assertIn(f"It then names {WORDS[len(things)].lower()} things to address", self.parts.get(1, ''))
        self.assertIn(f"Each of the {WORDS[len(things)].lower()} things needs its own sentence", self.parts.get(1, ''))
        self.assertIn(f"| The {WORDS[len(things)].lower()} things of the list |", self.parts.get(6, ''))

    def test_the_routes_need_no_question_and_the_kept_words_say_why(self):
        """The Call says what each route needs. A second question was drafted from the pages of the
        program before the Call could be read. It is withdrawn where it was kept, with the reason."""
        self.assertIn("no question to the contracting authority is needed", self.parts.get(2, ''))
        self.assertNotIn("### A second question, to decide", self.kept, "the second question is no longer to decide")
        heading = "### A second question: not needed"
        self.assertIn(heading, self.kept, "docs/solicitation.md no longer says that the second question is not needed")
        withdrawn = self.kept[self.kept.index(heading):]
        for words in ("The Call answers it", "the draft is withdrawn", "one question only"):
            self.assertIn(words, withdrawn, f"where the second question is withdrawn, docs/solicitation.md no longer says \"{words}\"")

    def test_the_route_straight_to_the_pathway_rests_on_the_words_of_the_call(self):
        pathway = section(self.kept, PATHWAY, "## Evaluation, Phase 2 entry")
        self.assertIn("### What the Call says of the Pathway", pathway, "the section on the Pathway keeps what the Call says")
        straight = [cells for cells in table(self.parts.get(2, ''), 3, r"^(?!Route$|-+$)") if cells[0] == "Straight to the Pathway"]
        self.assertEqual(len(straight), 1, "Part 2 has the route straight to the Pathway")
        self.assertIn("The Call opens the Pathway to a completed Phase 2 contract", straight[0][1])
        quoting = [words for proof, _, _, words in self.proofs
                   if "ISC Challenge Stream Phase 2 Contract or an ISC Testing Stream Contract" in words]
        self.assertTrue(quoting, "no proof quotes the sentence of the Call that opens the Pathway to a Phase 2 contract")

    def test_the_routes_are_as_many_as_part_two_says(self):
        routes = table(self.parts.get(2, ''), 3, r"^(?!Route$|-+$)")
        self.assertIn(len(routes), WORDS)
        self.assertIn(f"{WORDS[len(routes)]} routes after Phase 2.", self.parts.get(2, ''))
        self.assertIn(f"Part 2 has {WORDS[len(routes)].lower()}", self.parts.get(6, ''))
        for route, needs, check in routes:
            self.assertTrue(needs and check, f"the route \"{route}\" says what it needs and what is to check")

    def test_every_proof_is_used_and_every_use_has_a_proof(self):
        used = USED.findall(self.parts.get(2, '') + self.parts.get(4, ''))
        self.assertEqual(len(used), len(set(used)), "a proof is used twice")
        listed = [cells[0] for cells in self.proofs]
        self.assertEqual(len(listed), len(set(listed)), "two rows of Part 5 have one id")
        self.assertEqual(sorted(used), sorted(listed), "Parts 2 and 4 and Part 5 name the same proofs")
        rows = [line for line in self.parts.get(5, '').splitlines() if re.match(r"^\| [WR]\d", line)]
        self.assertEqual(len(rows), len(self.proofs), "a row of Part 5 looks like a proof and is not read as one")
        self.assertTrue(all(proof.startswith("W") for proof in USED.findall(self.parts.get(2, ''))), "Part 2 rests on the words kept from the pages of the program")
        self.assertTrue(all(proof.startswith("R") for proof in USED.findall(self.parts.get(4, ''))), "Part 4 rests on other files of the repository")

    def test_what_is_said_of_the_pathway_rests_on_the_kept_words_of_its_pages(self):
        pathway = section(self.kept, PATHWAY, "## Evaluation, Phase 2 entry")
        for proof, _, where, words in self.proofs:
            if not proof.startswith("W"):
                continue
            self.assertEqual(re.findall(r"`([^`]+)`", where), ["docs/solicitation.md"], f"{proof} rests on the kept words of the pages of the program")
            phrases = re.findall(r'"([^"]+)"', words)
            self.assertTrue(phrases, f"{proof} quotes no words")
            for phrase in phrases:
                self.assertGreaterEqual(len(phrase), 8)
                self.assertIn(phrase, pathway, f"{proof}: the section on the Pathway of docs/solicitation.md does not say \"{phrase}\"")

    def test_every_other_proof_names_one_file_and_quotes_words_that_are_in_it(self):
        for proof, _, where, words in self.proofs:
            if not proof.startswith("R"):
                continue
            files = re.findall(r"`([^`]+)`", where)
            self.assertEqual(len(files), 1, f"{proof} names {len(files)} files")
            self.assertTrue((ROOT / files[0]).is_file(), f"{proof}: {files[0]} is not a file of the repository")
            phrases = re.findall(r'"([^"]+)"', words)
            self.assertTrue(phrases, f"{proof} quotes no words")
            text = (ROOT / files[0]).read_text(encoding="utf-8")
            for phrase in phrases:
                self.assertGreaterEqual(len(phrase), 8)
                self.assertIn(phrase, text, f"{proof}: {files[0]} does not say \"{phrase}\". When the file changed on purpose, the row and its sentence must follow")

    def test_the_two_models_are_still_two(self):
        """The page says that two files name two models. When one of them is settled, the page follows."""
        rows = {cells[0]: cells for cells in self.proofs}
        named = set()
        for proof, word in MODELS.items():
            self.assertIn(proof, rows, f"Part 5 has no row {proof}")
            self.assertIn(word, rows[proof][3], f"{proof} no longer quotes the word {word}")
            named.update(re.findall(r"`([^`]+)`", rows[proof][2]))
        self.assertEqual(len(named), 2, "the two models are named by two files")
        self.assertIn("One model. Two files name two.", self.parts.get(4, ''))
        self.assertIn("| The model | Two files name two (Part 4) |", self.parts.get(6, ''))

    def test_the_public_pages_of_part_three_each_have_an_address_and_words(self):
        rows = table(self.parts.get(3, ''), 3, r"^(?!Page$|-+$)")
        self.assertGreaterEqual(len(rows), 4)
        self.assertIn("Read on 14 November 2026.", self.parts.get(3, ''))
        self.assertIn("a person reads it on the page", self.parts.get(3, ''))
        last = None
        for page, says, why in rows:
            if page != "The same page":
                self.assertRegex(page, r"\b[a-z.]+\.(ca|com)/\S+", f"a page of Part 3 has no address: {page[:60]}")
                last = page
            self.assertIsNotNone(last, "the first row of Part 3 names its page")
            self.assertTrue(re.findall(r'"([^"]{20,})"', says), f"a row of Part 3 quotes no words of its page: {page[:60]}")
            self.assertTrue(why, f"a row of Part 3 does not say why it matters: {page[:60]}")

    def test_the_packages_it_names_are_in_the_list(self):
        steps = STEPS.read_text(encoding="utf-8")
        second = steps[steps.index("## Part 2."):steps.index("## Part 3.")]
        packages = {cells[0]: cells[1] for cells in table(second, 4, r"^[A-Z]$")}
        found = re.search(r"packages ([A-Z]) and ([A-Z])\)", self.parts.get(4, ''))
        self.assertTrue(found, "Part 4 names the packages of the wider market")
        for letter in found.groups():
            self.assertIn(letter, packages, f"package {letter} is not in docs/phase-2-steps.md")
        self.assertIn("Where it runs, and for whom", packages[found.group(1)])
        self.assertIn("Both official languages", packages[found.group(2)])

    def test_the_material_for_question_6_ties_the_exit_level_to_the_pathway(self):
        sixth = SIXTH.read_text(encoding="utf-8")
        self.assertIn("`docs/proposal-question-10-material.md`, Part 2", sixth, "the material for Question 6 points at the routes")
        self.assertIn("`docs/proposal-question-6-material.md`, Part 5", self.parts.get(6, ''), "this page points at the exit level")

    def test_the_page_has_no_price_and_no_sum(self):
        self.assertIn("It has no price, no sum and no forecast of sales.", self.text)
        for mark in ("$", "CAD", "dollar"):
            self.assertNotIn(mark.lower(), self.text.lower(), f"the page says it has no sum, and it holds {mark!r}")

    def test_every_file_the_page_names_is_there(self):
        for named in sorted(set(re.findall(r"`([^`]+)`", self.text))):
            if "/" in named and " " not in named:
                self.assertTrue((ROOT / named).exists(), f"the page names {named}, which is not in the repository")

    def test_the_page_says_it_is_no_draft_of_the_answer(self):
        self.assertIn("This page is not a draft of it.", self.text)
        self.assertIn("Kawtar writes this answer", self.text)


if __name__ == "__main__":
    unittest.main()

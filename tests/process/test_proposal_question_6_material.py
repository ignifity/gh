"""Run with:  python -m unittest discover -s tests/process -v

Holds the material for Question 6 of the proposal against the repository.

Question 6 asks for the project plan of Phase 2 in a table of the form, and asks to indicate
what is completed concurrently and the exit level. The plan is written by people.
docs/proposal-question-6-material.md puts the packages of docs/phase-2-steps.md in a first
order: what each can start on and what it cannot end before. This test keeps the page whole.
The packages are those of the list, by letter and by name. A package that another one waits for
exists, and none waits for itself, also not through others. What the page says about the order
of the ends, about the longest chain and about what can run beside it is worked out here from
the table, so the sentences follow when a row changes. The words of the question and of the
scale of levels are the ones docs/solicitation.md keeps. And the page has no dates, no effort
and no money: its tables hold no figure at all.
"""
import re
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
PAGE = ROOT / "docs" / "proposal-question-6-material.md"
KEPT = ROOT / "docs" / "solicitation.md"
STEPS = ROOT / "docs" / "phase-2-steps.md"
WORDS = {1: "one", 2: "two", 3: "three", 4: "four", 5: "five", 6: "six", 7: "seven", 8: "eight", 9: "nine"}
ENDS = ("First", "Second", "Third", "Fourth", "Fifth", "Sixth")
# The words of the question and of its scale that Parts 1 and 5 quote.
QUOTED = ("Demonstrate a feasible Phase 2 project plan by completing the table in the Proposal Submission Form.",
          "Indicate if any milestones and activities will be completed concurrently;",
          "Indicate the estimated exit TRL at the completion of Phase 2.",
          "the project plan exceeds the maximum duration indicated in the Challenge Notice",
          "not clearly demonstrated and/or includes gaps",
          "a feasible project plan for Phase 2",
          "the estimated exit TRL at the completion of Phase 2")
# The things of the list that the page names as access and security, in the words of the list.
# Until 14 November 2026 there was a third, a separate identity for the door that faces the
# internet. It is done on the prototype since that day, so it left the list.
ACCESS = ("A sign in with Microsoft Entra ID on the doors", "A network of its own for each resource")
DONE_SINCE_14_NOVEMBER = "A separate identity for the door that faces the internet"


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


def of_the_list():
    """The packages of docs/phase-2-steps.md, Part 2: letter -> name. And the rows of its Part 3."""
    text = STEPS.read_text(encoding="utf-8")
    second = text[text.index("## Part 2."):text.index("## Part 3.")]
    third = text[text.index("## Part 3."):text.index("## What this page does not do")]
    packages = {cells[0]: cells[1].split(":")[0] for cells in table(second, 4, r"^[A-Z]$")}
    gaps = [cells for cells in table(third, 3, r"^(?!What$|-+$)")]
    return packages, gaps


def waits_for(cell):
    """The packages a cell of "Cannot end before" names: the letters before its first comma."""
    return re.findall(r"\b([A-Z])\b", cell.split(",")[0]) if not cell.startswith("Nothing of this list") else []


def order(waits):
    """How many packages end before each one at the least: 0 for a package that waits for none."""
    depth = {}

    def of(package, seen=()):
        if package in seen:
            raise ValueError(f"package {package} waits for itself through {', '.join(seen)}")
        if package not in depth:
            depth[package] = 1 + max((of(other, seen + (package,)) for other in waits[package]), default=-1)
        return depth[package]

    for package in waits:
        of(package)
    return depth


def chains(waits, depth):
    """Every longest chain of packages that cannot end side by side, first to last."""
    def back(package):
        before = [other for other in waits[package] if depth[other] == depth[package] - 1]
        return [[package]] if not before else [chain + [package] for other in before for chain in back(other)]

    last = max(depth.values())
    return [chain for package in sorted(waits) if depth[package] == last for chain in back(package)]


class TheMaterialForQuestionSix(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.text = PAGE.read_text(encoding="utf-8")
        cls.parts = parts(cls.text)
        cls.rows = table(cls.parts[2], 5, r"^[A-Z]$")
        cls.waits = {cells[0]: waits_for(cells[3]) for cells in cls.rows}
        cls.packages, cls.gaps = of_the_list()

    def depth(self):
        """The order of the ends that Part 2 gives. A package that waits for one that is not there,
        or for itself, is a failure with its reason and not an error of this test."""
        for package, others in self.waits.items():
            for other in others:
                self.assertIn(other, self.waits, f"package {package} waits for {other}, which Part 2 does not have")
        try:
            return order(self.waits)
        except ValueError as circle:
            self.fail(f"{circle}: no order of the ends can be given")

    def test_the_page_has_its_seven_parts(self):
        self.assertEqual(sorted(self.parts), [1, 2, 3, 4, 5, 6, 7])

    def test_the_packages_are_those_of_the_list_by_letter_and_by_name(self):
        self.assertEqual({cells[0]: cells[1] for cells in self.rows}, self.packages,
                         "Part 2 has the packages of docs/phase-2-steps.md, Part 2, each by its letter and its name")
        self.assertEqual([cells[0] for cells in self.rows], sorted(self.packages), "in the order of the letters, each once")
        count = WORDS[len(self.rows)]
        self.assertIn(f"sorts them into {count} packages of work", self.text)
        self.assertIn(f"## Part 2. The {count} packages, in a first order", self.text)

    def test_every_row_says_when_it_can_start_and_what_would_show_it_done(self):
        for package, _, start, _, done in self.rows:
            named = re.match(r"^When ([A-Z]) ", start)
            self.assertTrue(start.startswith("At the start") or named, f"package {package} does not say when it can start")
            if named:
                self.assertIn(named.group(1), self.packages, f"package {package} starts on a package that is not in the list")
                self.assertNotEqual(named.group(1), package)
            self.assertGreater(len(done), 40, f"package {package} does not say what would show it done")

    def test_a_package_waits_only_for_packages_that_exist_and_never_for_itself(self):
        for package, _, _, end, _ in self.rows:
            self.assertTrue(self.waits[package] or end.startswith("Nothing of this list"),
                            f"package {package} names no package it waits for, and does not say that it waits for none")
            for other in self.waits[package]:
                self.assertIn(other, self.packages, f"package {package} waits for {other}, which is not in the list")
        self.depth()

    def test_a_package_that_starts_on_another_also_ends_after_it(self):
        for package, _, start, _, _ in self.rows:
            named = re.match(r"^When ([A-Z]) ", start)
            if named:
                self.assertIn(named.group(1), self.waits[package],
                              f"package {package} starts when {named.group(1)} has done a step, so it cannot end before {named.group(1)}")

    def test_part_three_gives_the_order_of_the_ends_that_the_table_gives(self):
        depth = self.depth()
        said = {cells[0]: cells[1] for cells in table(self.parts[3], 3, r"^(" + "|".join(ENDS) + r")$")}
        worked_out = {}
        for package in sorted(depth):
            worked_out.setdefault(ENDS[depth[package]], []).append(package)
        self.assertEqual(said, {end: ", ".join(packages) for end, packages in worked_out.items()},
                         "the table of Part 3 is the order of the ends that Part 2 gives. A row of Part 2 changed: Part 3 follows")

    def test_part_three_names_the_longest_chain_and_what_runs_beside_it(self):
        depth = self.depth()
        longest = chains(self.waits, depth)
        self.assertEqual(len(longest), 1, f"Part 2 gives more than one longest chain: {longest}. Part 3 speaks of one")
        chain = longest[0]
        beside = sorted(set(self.waits) - set(chain))
        self.assertIn(f"The longest chain is {', then '.join(chain)}: {WORDS[len(chain)]} packages that cannot end side by side.", self.parts[3])
        self.assertIn(f"The other {WORDS[len(beside)]} can each run beside that chain.", self.parts[3])
        self.assertIn(f"that {', '.join(beside[:-1])} and {beside[-1]} run concurrently with the chain", self.parts[3])
        self.assertIn(f"the {WORDS[len(chain)]} packages of the chain", self.parts[3])

    def test_part_three_says_which_packages_can_start_at_the_start(self):
        later = [cells[0] for cells in self.rows if not cells[2].startswith("At the start")]
        self.assertEqual(len(later), 1, "Part 3 says that every package but one can start at the start")
        self.assertIn(f"Every package but {later[0]} can start at the start.", self.parts[3])

    def test_the_packages_built_on_the_invented_systems_first_are_the_ones_the_note_names(self):
        first = [cells[0] for cells in self.rows if "on the invented systems" in cells[2]]
        self.assertGreaterEqual(len(first), 2)
        named = f"{', '.join(first[:-1])} and {first[-1]}"
        self.assertIn(f"Packages {named} are built and graded on the invented systems first.", self.parts[2])
        self.assertIn(f"the last step of {named} waits", self.parts[2])
        for package in first:
            self.assertTrue(self.waits[package], f"package {package} is graded on the invented systems first, so it has a last step that waits")

    def test_part_four_counts_what_the_list_names_and_no_answer_promises(self):
        under_a = [cells for cells in self.gaps if cells[2] == "A"]
        self.assertTrue(len(self.gaps) in WORDS and len(under_a) in WORDS, "docs/phase-2-steps.md, Part 3, has rows, and some are under package A")
        self.assertIn(f"lists {WORDS[len(self.gaps)]} things that other pages name for Phase 2", self.parts[4])
        self.assertIn(f"{WORDS[len(under_a)].capitalize()} of the {WORDS[len(self.gaps)]} are sorted under package A in that list.", self.parts[4])
        named = [cells[0] for cells in under_a]
        for thing in ACCESS:
            self.assertTrue(any(name.startswith(thing) for name in named),
                            f"docs/phase-2-steps.md, Part 3, no longer names \"{thing}\" under package A")
            self.assertIn(thing[0].lower() + thing[1:], self.parts[4], f"Part 4 does not name \"{thing}\"")
        self.assertIn(f"{WORDS[len(ACCESS)].capitalize()} of those are about access and security", self.parts[4])
        # What is done on the prototype is no work of Phase 2: it is in neither list, and both pages say since when.
        self.assertFalse(any(cells[0].startswith(DONE_SINCE_14_NOVEMBER) for cells in self.gaps),
                         "docs/phase-2-steps.md, Part 3, still lists the identity of the door as work of Phase 2")
        self.assertIn("a separate identity for the door that faces the internet, was on the list until 14 November 2026 and is done on the prototype since",
                      self.parts[4])
        steps = (ROOT / "docs" / "phase-2-steps.md").read_text(encoding="utf-8")
        self.assertIn("It is done on the prototype since that day (`docs/test-report.md`, outcome 3), so it is no work of Phase 2.", steps)
        report = (ROOT / "docs" / "test-report.md").read_text(encoding="utf-8")
        self.assertIn("| The door that faces the internet signs in as an identity of its own.", report)

    def test_the_words_of_the_question_are_the_kept_ones(self):
        kept = KEPT.read_text(encoding="utf-8")
        for heading in ("### Question 6", "## Questions 7 to 10, word for word"):
            self.assertIn(heading, kept, f"docs/solicitation.md no longer has the heading \"{heading}\"")
        section = kept[kept.index("### Question 6"):kept.index("## Questions 7 to 10, word for word")]
        for words in QUOTED:
            self.assertIn(f'"{words}"', self.text, f"the page quotes \"{words}\"")
            self.assertIn(words, section, f"docs/solicitation.md does not keep \"{words}\" under Question 6")

    def test_the_words_of_the_three_levels_are_the_ones_of_the_scale(self):
        scale = {}
        for line in KEPT.read_text(encoding="utf-8").splitlines():
            cells = [cell.strip() for cell in line.strip().strip("|").split("|")]
            found = re.match(r"^TRL (\d)$", cells[0]) if len(cells) == 3 else None
            if found:
                scale[found.group(1)] = (cells[1], cells[2])
        levels = table(self.parts[5], 4, r"^[789]$")
        self.assertEqual([cells[0] for cells in levels], ["7", "8", "9"])
        for level, title, says, _ in levels:
            self.assertIn(level, scale, f"docs/solicitation.md does not keep the words of level {level}")
            self.assertEqual(title, f'"{scale[level][0]}"', f"the title of level {level} is the one docs/solicitation.md keeps, letter by letter")
            quoted = re.findall(r'"([^"]+)"', says)
            self.assertTrue(quoted, f"level {level} quotes no words of the page")
            for words in quoted:
                self.assertIn(words, scale[level][1], f"level {level}: \"{words}\" is not in the words docs/solicitation.md keeps")

    def test_every_row_of_part_six_names_one_file_and_quotes_words_that_are_in_it(self):
        rows = table(self.parts.get(6, ""), 4, r"^W\d+$")
        used = re.findall(r"\((W\d+)\)", self.parts.get(5, "") + self.parts.get(7, ""))
        self.assertEqual(sorted(set(used)), sorted(cells[0] for cells in rows), "Parts 5 and 7 and Part 6 name the same words")
        for words, _, where, quoted in rows:
            files = re.findall(r"`([^`]+)`", where)
            self.assertEqual(len(files), 1, f"{words} names {len(files)} files")
            self.assertTrue((ROOT / files[0]).is_file(), f"{words}: {files[0]} is not a file of the repository")
            phrases = re.findall(r'"([^"]+)"', quoted)
            self.assertTrue(phrases, f"{words} quotes no words")
            text = (ROOT / files[0]).read_text(encoding="utf-8")
            for phrase in phrases:
                self.assertGreaterEqual(len(phrase), 8)
                self.assertIn(phrase, text, f"{words}: {files[0]} does not say \"{phrase}\"")

    def test_the_page_has_no_dates_no_effort_and_no_money(self):
        self.assertIn("It has no dates, no effort and no money.", self.text)
        rows = self.rows + table(self.parts[3], 3, r"^(" + "|".join(ENDS) + r")$")
        for cells in rows:
            self.assertNotRegex(" ".join(cells), r"\d", f"the row of {cells[0]} holds a figure, and a plan without dates, effort and money has none")
        for mark in ("$", "CAD", "dollar"):
            self.assertNotIn(mark.lower(), self.text.lower(), f"the page holds {mark!r}")

    def test_every_file_the_page_names_is_there(self):
        for named in sorted(set(re.findall(r"`([^`]+)`", self.text))):
            if "/" in named and " " not in named:
                self.assertTrue((ROOT / named).exists(), f"the page names {named}, which is not in the repository")

    def test_the_page_says_it_is_no_plan(self):
        self.assertIn("This page is not a plan.", self.text)


if __name__ == "__main__":
    unittest.main()

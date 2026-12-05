"""Run with:  python -m unittest discover -s tests/process -v

Holds the material for Question 5 of the proposal against the repository.

Question 5 asks for the project risks of Phase 2 and names six kinds of them. The answer is
written by a person. docs/proposal-question-5-material.md is what the repository can prove for
each kind, so that a sentence can be taken as it is. This test keeps the page true. The six
kinds are the ones docs/solicitation.md keeps from the page of the challenge, in its order.
Every sentence that ends with a letter and a number has a row in Part 2, with a file that
exists and words that are in it. And what no file says, such as how many packages the product
is built from and whether a lock file is there, is counted here at every run: the page must
say the sentence this test works out, so the page follows when the repository changes.
"""
import os
import re
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
PAGE = ROOT / "docs" / "proposal-question-5-material.md"
KEPT = ROOT / "docs" / "solicitation.md"
STEPS = ROOT / "docs" / "phase-2-steps.md"
FOURTH = ROOT / "docs" / "proposal-question-4.md"
# The letter of a proof is the kind of risk it stands under, in the order of the question.
LETTERS = "HFPIMS"
PROOF = re.compile(r"^[HFPIMS]\d+$")
USED = re.compile(r"\(([HFPIMS]\d+)\)")
# What each kind says, in this order.
SAYS = ("**The risk.**", "**What stands against it today.**", "**What is not there.**",
        "**What only Kawtar and Qussai can say.**")
# The words of the question and of its scale that the page quotes.
QUOTED = ("the potential risks", "minor gaps", "will be mitigated in Phase 2")
# The risks of Question 4 that the page points at and does not repeat: number -> how the draft names it.
POINTED_AT = {"5": "the model changes", "8": "a prompt is processed outside Canada", "9": "the cost and the time of many systems"}
WORDS = {5: "five", 6: "six", 7: "seven", 12: "twelve", 13: "thirteen", 14: "fourteen"}
# Folders that hold no file of the product.
NOT_OURS = {".git", "bin", "obj", "graphify-out", ".hap", "node_modules", "__pycache__"}
REFERENCE = re.compile(r'<PackageReference\s+Include="([^"]+)"(?:\s+Version="([^"]*)")?')
EXACT = re.compile(r"^\d+(\.\d+){1,3}(-[0-9A-Za-z.]+)?$")


def parts(text):
    """The parts of the page by their number: what stands between "## Part n." and the next."""
    pieces = re.split(r"(?m)^## Part (\d)\. .*$", text)
    return {int(number): body.strip() for number, body in zip(pieces[1::2], pieces[2::2])}


def kinds_of_the_question():
    """The six kinds of risk as docs/solicitation.md keeps them, in the order of the page of the challenge."""
    text = KEPT.read_text(encoding="utf-8")
    section = text[text.index("### Question 5"):text.index("### Question 6")]
    return section, re.findall(r"(?m)^\d\. (.+)$", section)


def kinds(part):
    """The kinds of Part 1: (number, name, what stands under the heading)."""
    pieces = re.split(r"(?m)^### (\d)\. (.+)$", part)
    return list(zip(pieces[1::3], pieces[2::3], pieces[3::3]))


def rows(part, cells_in_a_row, first):
    """The rows of a table whose first cell is an id: the cells of each."""
    found = []
    for line in part.splitlines():
        cells = [cell.strip() for cell in line.strip().strip("|").split("|")]
        if len(cells) == cells_in_a_row and first.match(cells[0]):
            found.append(cells)
    return found


def our_files():
    """Every file of the repository, by its path from the root, without what is built or cloned."""
    for folder, folders, names in os.walk(ROOT):
        folders[:] = [name for name in folders if name not in NOT_OURS]
        for name in names:
            yield Path(folder, name).relative_to(ROOT)


def references(under):
    """The package references of the project files under a folder: (package, version, project)."""
    found = []
    for path in sorted(our_files()):
        if path.parts[0] == under and path.suffix == ".csproj":
            for package, version in REFERENCE.findall((ROOT / path).read_text(encoding="utf-8")):
                found.append((package, version, path.stem))
    return found


def some(count, one, many):
    return f"{count} {one if count == 1 else many}"


def counted():
    """What is true of the repository today, as the sentences Part 3 must say."""
    files = sorted(our_files())
    names = [path.name.lower() for path in files]
    runs, tests = references("src"), references("tests")
    said = {}

    loose = [f"{package} in {project}" for package, version, project in runs + tests if not EXACT.match(version)]
    said["N1"] = (f"{len({package for package, _, _ in runs})} packages in the code that runs and "
                  f"{len({package for package, _, _ in tests})} in the tests, "
                  + ("each named with one exact version." if not loose else f"and not named with one exact version: {', '.join(loose)}."))

    early = [f"{package} {version} in {project}" for package, version, project in runs if "-" in version]
    said["N2"] = ("No package of the code that runs is a version before a release." if not early else
                  f"{some(len(early), 'package of the code that runs is a version', 'packages of the code that runs are versions')} "
                  f"before a release: {', '.join(early)}.")

    versions = {}
    for package, version, _ in runs:
        versions.setdefault(package, set()).add(version)
    twice = sorted(package for package, seen in versions.items() if len(seen) > 1)
    said["N3"] = ("No package of the code that runs is used in more than one version." if not twice else
                  f"{some(len(twice), 'package of the code that runs is', 'packages of the code that runs are')} used in "
                  f"{max(len(versions[package]) for package in twice)} versions: {', '.join(twice)}.")

    locks = [str(path) for path in files if path.name == "packages.lock.json"]
    said["N4"] = "No lock file." if not locks else f"{some(len(locks), 'lock file', 'lock files')}: {', '.join(locks)}."

    robots = [str(path) for path in files if re.match(r"^(dependabot\.ya?ml|renovate\.json5?|\.renovaterc(\.json)?)$", path.name)]
    said["N5"] = "No file for a robot that proposes updates." if not robots else f"A robot that proposes updates has a file: {', '.join(robots)}."

    bills = [str(path) for path, name in zip(files, names) if re.search(r"sbom|spdx|cyclonedx", name)]
    said["N6"] = "No bill of materials." if not bills else f"A bill of materials: {', '.join(bills)}."

    rights = [str(path) for path in files if len(path.parts) == 1 and re.match(r"^(LICEN[SC]E|NOTICE|COPYING|THIRD-PARTY)", path.name, re.I)]
    said["N7"] = "No licence file and no notice file." if not rights else f"At the root: {', '.join(rights)}."

    images = []
    for path in files:
        if path.name.lower().startswith("dockerfile"):
            images += re.findall(r"(?m)^FROM\s+(\S+)", (ROOT / path).read_text(encoding="utf-8"))
    by_digest = [image for image in images if "@sha256:" in image]
    by_tag = [image for image in images if "@" not in image and ":" in image]
    said["N8"] = (f"{some(len(images), 'base image', 'base images')}, each named by a tag and none by a digest."
                  if len(by_tag) == len(images) else
                  f"{some(len(images), 'base image', 'base images')}, {len(by_digest)} named by a digest and {len(by_tag)} by a tag.")

    workflows = {path: (ROOT / path).read_text(encoding="utf-8") for path in files
                 if path.parts[:2] == (".github", "workflows") and path.suffix in (".yml", ".yaml")}
    steps = {}
    for text in workflows.values():
        for step, version in re.findall(r"(?m)^\s*-?\s*uses:\s*([^\s@]+)@(\S+)", text):
            steps.setdefault(step, set()).add(version)
    by_commit = sorted(step for step, seen in steps.items() if any(re.match(r"^[0-9a-f]{40}$", version) for version in seen))
    major = all(re.match(r"^v\d+$", version) for seen in steps.values() for version in seen)
    said["N9"] = (f"{some(len(steps), 'step', 'steps')} of others in the pipeline, each named by a major version and none by a commit."
                  if major else
                  f"{some(len(steps), 'step', 'steps')} of others in the pipeline, {len(by_commit)} named by a commit.")

    secret = sorted(path.name for path, text in workflows.items() if re.search(r"\bsecrets\.", text))
    stored = sorted({name for text in workflows.values() for name in re.findall(r"\bsecrets\.(\w+)", text)})
    login = sorted(path.name for path, text in workflows.items() if "azure/login@" in text)
    no_token = sorted(name for name in login if "id-token: write" not in workflows[Path(".github", "workflows", name)])
    said["N10"] = (f"No workflow names a stored secret, and the {len(login)} workflows that sign in to Azure ask for a token of their own run."
                   if not secret and not no_token else
                   f"{some(len(secret), 'workflow names', 'workflows name')} a stored secret. They name {some(len(stored), 'secret', 'secrets')}: "
                   f"{', '.join(stored)}. The {len(login)} workflows that sign in to Azure ask for a token of their own run."
                   if not no_token else
                   f"Workflows that name a stored secret: {', '.join(secret) or 'none'}. "
                   f"Workflows that sign in to Azure and ask for no token: {', '.join(no_token) or 'none'}.")

    budgets = sorted(str(path) for path in files if path.suffix == ".bicep"
                     and "Microsoft.Consumption/budgets" in (ROOT / path).read_text(encoding="utf-8"))
    said["N11"] = "No template sets a budget alert." if not budgets else f"A template sets a budget alert: {', '.join(budgets)}."
    return said


class TheMaterialForQuestionFive(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.text = PAGE.read_text(encoding="utf-8")
        cls.parts = parts(cls.text)
        cls.kinds = kinds(cls.parts[1])
        cls.proofs = rows(cls.parts[2], 4, PROOF)
        cls.counts = rows(cls.parts[3], 3, re.compile(r"^N\d+$"))

    def test_the_page_has_its_five_parts(self):
        self.assertEqual(sorted(self.parts), [1, 2, 3, 4, 5])

    def test_the_six_kinds_are_the_ones_of_the_question_in_its_order(self):
        _, asked = kinds_of_the_question()
        self.assertEqual(len(asked), 6, "docs/solicitation.md keeps the six kinds of risk of Question 5")
        self.assertEqual([name for _, name, _ in self.kinds], asked,
                         "Part 1 takes the kinds of risk by the words of the question, in its order")
        self.assertEqual([number for number, _, _ in self.kinds], [str(number) for number in range(1, 7)])

    def test_the_words_of_the_question_that_the_page_quotes_are_the_kept_ones(self):
        section, _ = kinds_of_the_question()
        for words in QUOTED:
            self.assertIn(f'"{words}"', self.text, f"the page quotes \"{words}\"")
            self.assertIn(words, section, f"docs/solicitation.md does not keep \"{words}\" under Question 5")

    def test_every_kind_says_the_four_things_in_order(self):
        for number, name, body in self.kinds:
            at = [body.find(words) for words in SAYS]
            self.assertTrue(all(place >= 0 for place in at), f"kind {number}, {name}, does not say all of: {', '.join(SAYS)}")
            self.assertEqual(at, sorted(at), f"kind {number}, {name}, says its four things in another order")

    def test_every_kind_has_a_proof_for_what_stands_against_it(self):
        for (number, name, body), letter in zip(self.kinds, LETTERS):
            self.assertTrue(SAYS[1] in body and SAYS[2] in body, f"kind {number}, {name}, does not say what stands against it and what is not there")
            stands = body[body.index(SAYS[1]):body.index(SAYS[2])]
            self.assertTrue(re.search(rf"\({letter}\d+\)", stands), f"kind {number}, {name}: nothing that stands against it has a proof")

    def test_a_proof_stands_under_the_kind_of_its_letter(self):
        for (number, name, body), letter in zip(self.kinds, LETTERS):
            for proof in USED.findall(body):
                self.assertEqual(proof[0], letter, f"kind {number}, {name}, uses {proof}, which is the letter of another kind")

    def test_every_proof_of_part_one_is_a_row_of_part_two_and_the_other_way(self):
        used = USED.findall(self.parts[1])
        self.assertEqual(len(used), len(set(used)), "a proof is used twice in Part 1")
        listed = [cells[0] for cells in self.proofs]
        self.assertEqual(len(listed), len(set(listed)), "two rows of Part 2 have one id")
        self.assertEqual(sorted(used), sorted(listed), "Part 1 and Part 2 name the same proofs")
        table_rows = [line for line in self.parts[2].splitlines() if re.match(r"^\| [HFPIMS]\d", line)]
        self.assertEqual(len(table_rows), len(self.proofs), "a row of Part 2 looks like a proof and is not read as one")

    def test_every_proof_names_one_file_and_quotes_words_that_are_in_it(self):
        cache = {}
        for proof, _, where, words in self.proofs:
            files = re.findall(r"`([^`]+)`", where)
            self.assertEqual(len(files), 1, f"{proof} names {len(files)} files: one file holds its words")
            self.assertTrue((ROOT / files[0]).is_file(), f"{proof}: {files[0]} is not a file of the repository")
            phrases = re.findall(r'"([^"]+)"', words)
            self.assertTrue(phrases, f"{proof} quotes no words")
            text = cache.setdefault(files[0], (ROOT / files[0]).read_text(encoding="utf-8"))
            for phrase in phrases:
                self.assertGreaterEqual(len(phrase), 8, f"{proof}: \"{phrase}\" is too short to prove a thing")
                self.assertIn(phrase, text, f"{proof}: {files[0]} does not say \"{phrase}\". When the file changed on purpose, "
                                            "the row and the sentence of Part 1 must follow")

    def test_part_three_says_what_is_counted_today(self):
        now = counted()
        said = {cells[0]: cells[1] for cells in self.counts}
        self.assertEqual(sorted(said), sorted(now), "Part 3 has one row for each thing this test counts")
        for count, sentence in now.items():
            self.assertEqual(said[count], sentence,
                             f"{count}: the repository changed. Part 3 must now say: {sentence} "
                             "Part 1 says the same thing in its own words, under the kind that points at Part 3")

    def test_the_counts_part_one_says_in_words_are_the_counted_ones(self):
        """Part 1 says four things of Part 3 in words: every package has one exact version, one
        package is a version before a release, one is used in two versions, and the one stored
        secret that workflows name is the name of a person and no key."""
        now = counted()
        self.assertTrue(now["N1"].endswith("each named with one exact version."),
                        "Part 1 says under kind 6 that every package is named with one exact version")
        self.assertTrue(now["N2"].startswith("1 package ") and now["N3"].startswith("1 package ") and " 2 versions" in now["N3"],
                        "Part 1 says under kind 6 that one package is a beta and one is used in two versions")
        self.assertIn("One package of the code that runs is a beta, and one package is used in two versions", self.parts[1])
        # Since 18 November 2026 the person a red daily check is told to is named in a secret, so that GitHub hides the
        # name in the log of a run. What the script does with that value, and that it goes into no header and no address,
        # is held by tests/process/test_tell_a_person.py.
        self.assertIn(" They name 1 secret: TELL_A_PERSON_WHO. ", now["N10"],
                      "Part 1 says under kind 6 that the one stored secret that workflows name is the name of an account")
        self.assertTrue(now["N10"].endswith("workflows that sign in to Azure ask for a token of their own run."),
                        "Part 1 says under kind 6 that the pipeline signs in to Azure with a token of its own run")
        self.assertIn("The pipeline signs in to Azure with a token of its own run. The one stored secret that workflows name is no key: "
                      "it is the name of the account that is told of a red daily check.", self.parts[1])
        self.assertNotIn("No workflow names a stored secret", self.parts[1])

    def test_the_promises_and_the_gaps_are_as_many_as_the_list_has(self):
        steps = STEPS.read_text(encoding="utf-8")
        first = steps[steps.index("## Part 1."):steps.index("## Part 2.")]
        third = steps[steps.index("## Part 3."):steps.index("## What this page does not do")]
        promises = [line for line in first.splitlines() if re.match(r"^\| (4|1b) \|", line)]
        gaps = [line for line in third.splitlines() if line.startswith("| ") and not line.startswith("| What |") and not line.startswith("|---")]
        self.assertIn(f"{WORDS.get(len(promises), len(promises))} promises for Phase 2", self.parts[1],
                      f"docs/phase-2-steps.md lists {len(promises)} promises, and Part 1 says another number")
        self.assertIn(f"{WORDS.get(len(gaps), len(gaps))} more things", self.parts[1],
                      f"docs/phase-2-steps.md names {len(gaps)} things no answer promises, and Part 1 says another number")

    def test_the_risks_of_question_4_it_points_at_are_still_those(self):
        """The page leaves the risks of science and technology to Question 4 and points at three of
        them by their number. The draft of Question 4 may be put in another order."""
        fourth = parts(FOURTH.read_text(encoding="utf-8"))[1]
        for number, named in POINTED_AT.items():
            self.assertIn(f"Risk {number}, {named}.", fourth, f"risk {number} of the draft of Question 4 is no longer \"{named}\"")
            self.assertRegex(self.text, rf"risk {number}\b", f"the page no longer points at risk {number} of Question 4")
        for found in re.findall(r"risk (\d) of Question 4", self.text):
            self.assertIn(found, POINTED_AT, f"the page points at risk {found} of Question 4, and this test does not hold that risk")

    def test_the_page_has_no_money(self):
        for mark in ("$", "CAD", "dollar"):
            self.assertNotIn(mark.lower(), self.text.lower(), f"the page says it has no money, and it holds {mark!r}")
        self.assertIn("It has no money and nothing about people.", self.text)

    def test_every_file_the_page_names_is_there(self):
        for named in sorted(set(re.findall(r"`([^`]+)`", self.text))):
            if "/" in named and " " not in named:
                self.assertTrue((ROOT / named).exists(), f"the page names {named}, which is not in the repository")

    def test_the_page_says_it_is_no_draft_of_the_answer(self):
        self.assertIn("This page is not a draft of it.", self.text)
        self.assertIn("Kawtar writes this answer", self.text)


if __name__ == "__main__":
    unittest.main()

"""Tests that hold the hub and the scripts of the intake together (slice 3 of
docs/intake/plan.md). The hub makes the checks of a draft registration in C#
(src/Gatehouse.Core/Registration), and the cases of registration/draft-v1.cases.json hold the
two languages to one answer. Here: that the two name the same things, what of registration/
reaches the hub, and which change of that folder deploys.

Nothing here opens a source of the test set.
"""
import json
import re
import sys
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "scripts" / "registration"))

import registration_draft as checks  # noqa: E402

CORE = ROOT / "src" / "Gatehouse.Core" / "Registration"
PROJECT = (ROOT / "src" / "Gatehouse.Hub" / "Gatehouse.Hub.csproj").read_text(encoding="utf-8")
DOCKERFILE = (ROOT / "src" / "Gatehouse.Hub" / "Dockerfile").read_text(encoding="utf-8")
DEPLOY = (ROOT / ".github" / "workflows" / "deploy.yml").read_text(encoding="utf-8")
DEPLOY_PATHS = DEPLOY[DEPLOY.index("paths:"):DEPLOY.index("permissions:")]

# What the project file of the hub takes of registration/: the pattern, and where it is copied to.
SHIPPED = re.findall(r'<Content Include="\.\./\.\./(registration/[^"]+)" Link="([^"]+)"', PROJECT)


def constants(name):
    text = (CORE / name).read_text(encoding="utf-8")
    return dict(re.findall(r'public const string (\w+) = "([^"]+)";', text)), text


def listed(text, name, known):
    """The words of a list of the code, in its order: a name of a constant or a text in quotes."""
    body = re.search(name + r"\s*=\s*\[(.*?)\];", text, re.S).group(1)
    return [word or known[constant] for word, constant in re.findall(r'"([^"]+)"|(\w+)', body)]


class TheHubAndTheScript(unittest.TestCase):
    def test_the_two_name_the_same_kinds_of_problem_in_the_same_order(self):
        known, text = constants("RegistrationDraftChecks.cs")
        self.assertEqual(list(checks.CODES), listed(text, "Codes", known))
        self.assertEqual(20, len(checks.CODES))

    def test_the_two_name_the_same_schema_outcomes_fields_and_levels(self):
        known, text = constants("RegistrationDraftChecks.cs")
        self.assertEqual(checks.SCHEMA_NAME, known["SchemaName"])
        self.assertEqual(list(checks.OUTCOMES), listed(text, "Outcomes", known))
        self.assertEqual(list(checks.FIELDS), listed(text, "Fields", known))
        self.assertEqual(list(checks.LEVELS), listed(text, "Levels", known))
        self.assertEqual((checks.STATED, checks.NOT_STATED, checks.CONTRADICTION),
                         (known["Stated"], known["NotStated"], known["Contradiction"]))

    def test_the_two_hold_a_quote_to_the_same_number_of_words(self):
        _, text = constants("RegistrationDraftChecks.cs")
        self.assertEqual(checks.QUOTE_WORDS, int(re.search(r"public const int QuoteWords = (\d+);", text).group(1)))

    def test_the_two_ask_the_owner_in_the_same_three_ways(self):
        known, _ = constants("RegistrationOwnerQuestions.cs")
        self.assertEqual((checks.ANSWER, checks.CHECK, checks.CHOOSE), (known["Answer"], known["Check"], known["Choose"]))

    def test_a_prompt_of_the_intake_is_named_the_same_way_at_the_door_in_the_hub_and_here(self):
        known, _ = constants("RegistrationPrompt.cs")
        self.assertEqual("registration-draft-v", known["VersionPrefix"])
        door = (ROOT / "src" / "Gatehouse.Intake" / "DraftEvaluations.cs").read_text(encoding="utf-8")
        self.assertIn("RegistrationPrompt.VersionPrefix", door)


class TheRowsOfTheSetInTheTestOfTheHub(unittest.TestCase):
    """A C# test holds the rows of the two sources that are no text against what the reader of
    the hub gives (TestSetRowsAgainstTheReaderTests.cs). It reads a row by two patterns of its
    own, and they are those of the reader of the set, but for how .NET writes the name of a group."""

    def test_the_csharp_test_reads_a_row_and_its_words_as_the_script_does(self):
        import registration_set
        test = (ROOT / "tests" / "Gatehouse.Hub.Tests" / "Drafting" / "TestSetRowsAgainstTheReaderTests.cs").read_text(encoding="utf-8")
        row = re.search(r'Regex Row = new\(\s*@"([^"]+)"', test).group(1)
        words = re.search(r'Regex Words = new\("([^"]+)"', test).group(1)
        self.assertEqual(registration_set.ROW.pattern, row.replace("(?<", "(?P<"))
        self.assertTrue(registration_set.WORDS.pattern.startswith(words + "|"), words)
        self.assertNotIn('"scripts"', test)


class WhatReachesTheHub(unittest.TestCase):
    def test_the_schema_the_checklist_and_the_sources_reach_the_hub(self):
        self.assertEqual(
            ["registration/draft-v1.schema.json", "registration/checklist.json",
             "registration/test-set/sources/*.txt", "registration/test-set/sources/*.docx", "registration/test-set/sources/*.pdf"],
            [pattern for pattern, _ in SHIPPED])
        self.assertTrue(checks.SCHEMA_FILE.match("registration/draft-v1.schema.json"))
        self.assertTrue(checks.CHECKLIST_FILE.match("registration/checklist.json"))

    def test_each_goes_where_the_hub_looks_for_it(self):
        # The schema and the checklist keep their place, and so does every development source.
        for pattern, link in SHIPPED:
            folder = "registration/test-set/sources" if "/test-set/" in pattern else "registration"
            self.assertEqual(f"{folder}/%(Filename)%(Extension)", link, pattern)
        files = (ROOT / "src" / "Gatehouse.Hub" / "Drafting" / "RegistrationFiles.cs").read_text(encoding="utf-8")
        self.assertIn('SourcesFolder = ["registration", "test-set", "sources"]', files)
        self.assertIn('Folder = ["registration"]', files)
        self.assertIn('SchemaFile = "draft-v1.schema.json"', files)
        self.assertIn('ChecklistFile = "checklist.json"', files)

    def test_the_build_of_the_image_has_the_folder_before_it_publishes(self):
        self.assertIn("\nCOPY registration/ registration/\n", DOCKERFILE)
        self.assertLess(DOCKERFILE.index("COPY registration/ registration/"), DOCKERFILE.index("RUN dotnet publish"))

    def test_no_expected_row_and_no_case_reaches_the_hub(self):
        # A row of the test set is a .md file, in expected/ and beside the held out sources.
        # The project names three endings and no other, and never a whole folder.
        for pattern, _ in SHIPPED:
            self.assertRegex(pattern, r"^registration/(draft-v1\.schema\.json|checklist\.json|test-set/sources/\*\.(txt|docx|pdf))$")
        self.assertNotRegex(PROJECT, r"registration/[^\"]*(expected|cases|\*\*|\*\.md|\*\.\*|/\*\")")
        self.assertTrue((ROOT / "registration" / "test-set" / "expected").is_dir())

    def test_no_held_out_source_reaches_the_hub(self):
        # The door and the hub draft from any source the image holds, and the evidence of a run
        # holds the text of its source. So a held out source stays out of the image until the
        # slice that reads it once (docs/intake/plan.md, section 17).
        self.assertNotIn("held-out", PROJECT)
        self.assertNotIn("held-out", DEPLOY_PATHS)
        sys.path.insert(0, str(ROOT / "ops"))
        import check_published_hub
        self.assertEqual([], [where for where in check_published_hub.registration_files(ROOT)[0] if "held-out" in where])

    def test_the_endings_of_a_source_are_the_same_everywhere(self):
        endings = sorted({pattern.rsplit(".", 1)[1] for pattern, _ in SHIPPED if "/test-set/" in pattern})
        self.assertEqual(["docx", "pdf", "txt"], endings)
        files = (ROOT / "src" / "Gatehouse.Hub" / "Drafting" / "RegistrationFiles.cs").read_text(encoding="utf-8")
        self.assertEqual(endings, sorted(re.findall(r'\["\.(\w+)"\] = ', files)))
        sys.path.insert(0, str(ROOT / "ops"))
        import check_published_hub
        self.assertEqual(endings, sorted(ending.lstrip(".") for ending in check_published_hub.SOURCE_ENDINGS))
        import registration_set
        self.assertEqual(endings, sorted(registration_set.FORMATS))


class WhatDeploys(unittest.TestCase):
    def test_a_change_of_what_the_hub_ships_deploys(self):
        self.assertEqual(sorted(pattern for pattern, _ in SHIPPED), sorted(re.findall(r"- '(registration/[^']+)'", DEPLOY_PATHS)))

    def test_a_change_of_a_row_a_case_or_the_readme_does_not(self):
        self.assertNotIn("registration/**", DEPLOY_PATHS)
        self.assertNotIn("cases", DEPLOY_PATHS)
        self.assertNotIn("expected", DEPLOY_PATHS)
        self.assertNotRegex(DEPLOY_PATHS, r"registration/[^'\n]*\.md")

    def test_the_csharp_tests_run_for_a_change_of_the_folder(self):
        # The C# tests read the schema, the checklist, the cases and two sources of the test set.
        workflow = (ROOT / ".github" / "workflows" / "ci-dotnet.yml").read_text(encoding="utf-8")
        self.assertNotIn("'!registration/**'", workflow)

    def test_nothing_of_the_kind_that_was_there_before_ships_or_deploys(self):
        self.assertNotIn("forebay", PROJECT.lower())
        self.assertNotIn("forebay", DOCKERFILE.lower())
        self.assertNotIn("forebay", DEPLOY_PATHS.lower())


if __name__ == "__main__":
    unittest.main()

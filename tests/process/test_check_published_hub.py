"""The check of a published hub: the prompts and the register entries are in it, each the file of
the repository, and the expected findings are not. Small folders stand in for the repository and
for what dotnet publish wrote."""
import contextlib
import io
import shutil
import sys
import tempfile
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "ops"))

import check_published_hub  # noqa: E402


MADE = []


def new_folder():
    """A folder of its own for a test, taken away again when the tests of this file have run."""
    MADE.append(tempfile.mkdtemp())
    return MADE[-1]


def tearDownModule():
    """A run of the suite leaves nothing behind. Until 15 November 2026 each run left a folder
    for every test that asked for one."""
    while MADE:
        shutil.rmtree(MADE.pop(), ignore_errors=True)


def put(folder, name, text="{}"):
    path = Path(folder) / name
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(text, encoding="utf-8")
    return path


def repository():
    """A small repository: two prompts, one entry of the board, one kept off it, their answers."""
    root = Path(new_folder())
    put(root, "prompts/assessment-v1.md", "# assessment-v1")
    put(root, "prompts/assessment-v2.md", "# assessment-v2")
    put(root, "register/tea-brewer.json", '{"title": "Tea Brewer"}')
    put(root, "register/off-board/kettle-watcher.json", '{"title": "Kettle Watcher"}')
    put(root, "register/README.md", "# register")
    put(root, "register/expected/tea-brewer.md", "answers")
    put(root, "register/expected/by-clause/kettle-watcher.md", "answers by clause")
    put(root, "measures/steeping-time.json", '{"title": "Steeping time"}')
    put(root, "measures/water-heat.json", '{"title": "Water heat"}')
    put(root, "measures/README.md", "# measures")
    # The intake: the schema, the checklist and the development sources ship; the cases, the
    # rows and a held out source do not.
    put(root, "registration/draft-v1.schema.json", '{"type": "object"}')
    put(root, "registration/checklist.json", '{"version": 1, "facts": []}')
    put(root, "registration/draft-v1.cases.json", '{"cases": []}')
    put(root, "registration/test-set/README.md", "# the test set")
    put(root, "registration/test-set/sources/01-tea-timer-chat.txt", "we want a tea timer")
    put(root, "registration/test-set/sources/02-kettle-queue-sheet.docx", "not a real Word file")
    put(root, "registration/test-set/expected/01.md", "# Expected rows of source 01")
    put(root, "registration/test-set/held-out/03-held-out.txt", "a source nobody who writes a prompt reads")
    put(root, "registration/test-set/held-out/03.md", "# Expected rows of source 03")
    return root


def published(root):
    """What a right publish of that repository holds."""
    out = Path(new_folder())
    put(out, "Gatehouse.Hub.dll", "binary")
    for prompt in (root / "prompts").glob("*.md"):
        put(out, f"prompts/{prompt.name}", prompt.read_text(encoding="utf-8"))
    for entry in list((root / "register").glob("*.json")) + list((root / "register" / "off-board").glob("*.json")):
        put(out, f"register/{entry.name}", entry.read_text(encoding="utf-8"))
    for measure in (root / "measures").glob("*.json"):
        put(out, f"measures/{measure.name}", measure.read_text(encoding="utf-8"))
    # Byte for byte, and by name only: nothing of a source is read as text here.
    for where, file in check_published_hub.registration_files(root)[0].items():
        (out / where).parent.mkdir(parents=True, exist_ok=True)
        (out / where).write_bytes(file.read_bytes())
    return out


class ThePublishedHub(unittest.TestCase):
    def setUp(self):
        self.root = repository()
        self.out = published(self.root)

    def problems(self):
        return check_published_hub.check(self.out, self.root)

    def test_a_right_publish_has_nothing_wrong(self):
        self.assertEqual([], self.problems())

    def test_a_prompt_that_is_missing_is_named(self):
        (self.out / "prompts" / "assessment-v2.md").unlink()
        self.assertEqual(["prompts/assessment-v2.md is not in the published hub"], self.problems())

    def test_a_prompt_that_is_not_the_file_of_the_repository_is_named(self):
        put(self.out, "prompts/assessment-v1.md", "# another text")
        self.assertEqual(["prompts/assessment-v1.md in the published hub is not the file of the repository"], self.problems())

    def test_the_files_of_the_intake_the_hub_ships_are_the_schema_the_checklist_and_the_sources(self):
        shipped, twice = check_published_hub.registration_files(self.root)
        self.assertEqual(
            ["registration/checklist.json", "registration/draft-v1.schema.json",
             "registration/test-set/sources/01-tea-timer-chat.txt", "registration/test-set/sources/02-kettle-queue-sheet.docx"],
            sorted(shipped))
        self.assertEqual([], twice)
        # No held out source ships: the door and the hub draft from any source the image holds.
        self.assertEqual({"registration", "sources"}, {file.parent.name for file in shipped.values()})

    def test_a_source_that_is_missing_is_named(self):
        (self.out / "registration" / "test-set" / "sources" / "02-kettle-queue-sheet.docx").unlink()
        self.assertEqual(["registration/test-set/sources/02-kettle-queue-sheet.docx is not in the published hub"], self.problems())

    def test_a_held_out_source_in_the_published_hub_is_named_and_nothing_of_it_is_said(self):
        self.assertEqual([], self.problems())
        for where in ("registration/test-set/sources/03-held-out.txt", "registration/test-set/held-out/03-held-out.txt"):
            put(self.out, where, "a source nobody who writes a prompt reads")
            self.assertEqual([f"{where} is in the published hub and is not a file the hub ships of the intake"], self.problems())
            (self.out / where).unlink()

    def test_a_source_in_another_place_is_named_twice(self):
        (self.out / "registration" / "test-set" / "sources" / "01-tea-timer-chat.txt").rename(self.out / "registration" / "01-tea-timer-chat.txt")
        self.assertEqual(
            ["registration/test-set/sources/01-tea-timer-chat.txt is not in the published hub",
             "registration/01-tea-timer-chat.txt is in the published hub and is not a file the hub ships of the intake"],
            self.problems())

    def test_a_source_that_is_not_the_file_of_the_repository_is_named(self):
        put(self.out, "registration/test-set/sources/01-tea-timer-chat.txt", "another text")
        self.assertEqual(
            ["registration/test-set/sources/01-tea-timer-chat.txt in the published hub is not the file of the repository"], self.problems())

    def test_the_schema_and_the_checklist_are_held_too(self):
        put(self.out, "registration/draft-v1.schema.json", '{"type": "array"}')
        self.assertEqual(["registration/draft-v1.schema.json in the published hub is not the file of the repository"], self.problems())
        (self.out / "registration" / "draft-v1.schema.json").unlink()
        self.assertEqual(["registration/draft-v1.schema.json is not in the published hub"], self.problems())
        put(self.out, "registration/draft-v1.schema.json", '{"type": "object"}')
        (self.out / "registration" / "checklist.json").unlink()
        self.assertEqual(["registration/checklist.json is not in the published hub"], self.problems())

    def test_the_rows_and_the_cases_never_ship(self):
        put(self.out, "registration/test-set/expected/01.md", "# Expected rows of source 01")
        put(self.out, "registration/test-set/sources/03.md", "# Expected rows of source 03")
        put(self.out, "registration/test-set/held-out/03.md", "# Expected rows of source 03")
        put(self.out, "registration/draft-v1.cases.json", '{"cases": []}')
        put(self.out, "registration/test-set/README.md", "# the test set")
        found = self.problems()
        for where in ("registration/test-set/expected/01.md", "registration/test-set/sources/03.md", "registration/test-set/held-out/03.md",
                      "registration/draft-v1.cases.json", "registration/test-set/README.md"):
            self.assertIn(f"{where} is in the published hub and is not a file the hub ships of the intake", found)
        self.assertIn("registration/test-set/expected is in the published hub: the expected findings must never ship", found)

    def test_a_held_out_source_with_the_name_of_a_development_source_is_named(self):
        put(self.root, "registration/test-set/held-out/01-tea-timer-chat.txt", "a twin")
        self.assertIn(
            "a held out source has the name of the development source registration/test-set/sources/01-tea-timer-chat.txt",
            self.problems())

    def test_a_file_that_is_no_source_by_its_ending_does_not_ship(self):
        put(self.root, "registration/test-set/sources/04-notes.md", "# notes")
        self.assertNotIn("registration/test-set/sources/04-notes.md", check_published_hub.registration_files(self.root)[0])

    def test_a_repository_without_the_intake_ships_nothing_of_it(self):
        import shutil
        shutil.rmtree(self.root / "registration")
        shutil.rmtree(self.out / "registration")
        self.assertEqual(({}, []), check_published_hub.registration_files(self.root))
        self.assertEqual([], self.problems())

    def test_an_entry_of_the_board_that_is_missing_is_named(self):
        (self.out / "register" / "tea-brewer.json").unlink()
        self.assertEqual(["register/tea-brewer.json is not in the published hub"], self.problems())

    def test_an_entry_kept_off_the_board_that_is_missing_is_named(self):
        (self.out / "register" / "kettle-watcher.json").unlink()
        self.assertEqual(["register/kettle-watcher.json is not in the published hub"], self.problems())

    def test_an_entry_that_is_not_the_file_of_the_repository_is_named(self):
        put(self.out, "register/kettle-watcher.json", '{"title": "Another"}')
        self.assertEqual(["register/kettle-watcher.json in the published hub is not the file of the repository"], self.problems())

    def test_no_register_folder_at_all_names_every_entry(self):
        for file in (self.out / "register").iterdir():
            file.unlink()
        (self.out / "register").rmdir()
        self.assertEqual(["register/tea-brewer.json is not in the published hub",
                          "register/kettle-watcher.json is not in the published hub"], self.problems())

    def test_the_entries_stand_in_one_flat_folder(self):
        (self.out / "register" / "kettle-watcher.json").unlink()
        put(self.out, "register/off-board/kettle-watcher.json", '{"title": "Kettle Watcher"}')
        problems = self.problems()
        self.assertIn("register/kettle-watcher.json is not in the published hub", problems)
        self.assertIn("register/off-board is a folder: the hub reads the entries from one flat folder", problems)
        self.assertIn("register/off-board/kettle-watcher.json is in the published hub and is not a register entry", problems)

    def test_the_expected_findings_in_the_published_hub_are_named(self):
        put(self.out, "register/expected/tea-brewer.md", "answers")
        problems = self.problems()
        self.assertIn("register/expected is in the published hub: the expected findings must never ship", problems)
        self.assertIn("register/expected/tea-brewer.md is in the published hub and is not a register entry", problems)

    def test_a_file_of_answers_beside_the_entries_is_named(self):
        put(self.out, "register/kettle-watcher.md", "answers by clause")
        problems = self.problems()
        self.assertIn("register/kettle-watcher.md is in the published hub and is not a register entry", problems)
        self.assertIn("register/kettle-watcher.md is in the published hub: it has the name of a file of expected findings", problems)

    def test_the_answers_are_found_wherever_the_build_put_them(self):
        put(self.out, "content/expected/by-clause/kettle-watcher.md", "answers by clause")
        problems = self.problems()
        self.assertIn("content/expected is in the published hub: the expected findings must never ship", problems)
        self.assertIn("content/expected/by-clause/kettle-watcher.md is in the published hub: it has the name of a file of expected findings", problems)

    def test_another_file_in_the_register_folder_is_named(self):
        put(self.out, "register/README.md", "# register")
        self.assertEqual(["register/README.md is in the published hub and is not a register entry"], self.problems())

    def test_two_entries_with_one_name_are_named(self):
        put(self.root, "register/off-board/tea-brewer.json", '{"title": "Tea Brewer, again"}')
        self.assertIn("two register entries are named tea-brewer.json: the hub holds them in one folder", self.problems())

    def test_a_repository_without_prompts_or_entries_is_wrong(self):
        empty = Path(new_folder())
        (empty / "register").mkdir()
        problems = check_published_hub.check(self.out, empty)
        self.assertIn("the repository has no prompt file under prompts/", problems)
        self.assertIn("the repository has no register entry", problems)

    def test_a_folder_that_is_not_there_is_wrong(self):
        self.assertEqual(1, len(check_published_hub.check(self.root / "no-such-folder", self.root)))

    # The measures of the organization (essential outcome 6): the thresholds the hub holds a
    # system against are the files of the repository, each one and no other.

    def test_a_measure_that_is_missing_is_named(self):
        (self.out / "measures" / "water-heat.json").unlink()
        self.assertEqual(["measures/water-heat.json is not in the published hub"], self.problems())

    def test_a_measure_that_is_not_the_file_of_the_repository_is_named(self):
        put(self.out, "measures/steeping-time.json", '{"title": "Steeping time", "atMost": 9}')
        self.assertEqual(["measures/steeping-time.json in the published hub is not the file of the repository"], self.problems())

    def test_no_measures_folder_at_all_names_every_measure(self):
        for file in (self.out / "measures").iterdir():
            file.unlink()
        (self.out / "measures").rmdir()
        self.assertEqual(
            ["measures/steeping-time.json is not in the published hub", "measures/water-heat.json is not in the published hub"],
            self.problems())

    def test_another_file_in_the_measures_folder_is_named(self):
        put(self.out, "measures/README.md", "# measures")
        put(self.out, "measures/old-rule.json", '{"title": "A rule nobody has in the repository"}')
        put(self.out, "measures/more/deep.json", "{}")
        self.assertEqual(
            ["measures/README.md is in the published hub and is not a measure of the repository",
             "measures/more is a folder: the hub reads the measures from one flat folder",
             "measures/more/deep.json is in the published hub and is not a measure of the repository",
             "measures/old-rule.json is in the published hub and is not a measure of the repository"],
            self.problems())

    def test_a_repository_without_measures_ships_none_and_that_is_right(self):
        for file in (self.root / "measures").iterdir():
            file.unlink()
        for file in (self.out / "measures").iterdir():
            file.unlink()
        self.assertEqual([], self.problems())


class TheCommand(unittest.TestCase):
    def run_main(self, arguments):
        said = io.StringIO()
        with contextlib.redirect_stdout(said):
            code = check_published_hub.main(arguments)
        return code, said.getvalue()

    def test_it_needs_one_folder(self):
        code, said = self.run_main([])
        self.assertEqual(1, code)
        self.assertIn("usage", said)

    def test_a_folder_without_the_files_ends_with_1_and_names_them(self):
        code, said = self.run_main([new_folder()])
        self.assertEqual(1, code)
        self.assertIn("WRONG: prompts/assessment-v10.md is not in the published hub", said)
        self.assertIn("WRONG: register/fee-exemption-screener.json is not in the published hub", said)

    def test_a_right_publish_of_this_repository_ends_with_0(self):
        code, said = self.run_main([str(published(ROOT))])
        self.assertEqual(0, code, said)
        self.assertIn("register entries, ", said)
        # The schema, the checklist and the 9 development sources. No held out source.
        shipped = check_published_hub.registration_files(ROOT)[0]
        self.assertEqual(11, len(shipped))
        self.assertEqual(9, sum(1 for file in shipped.values() if file.parent.name == "sources"))
        self.assertIn(f"measures and {len(shipped)} files of the intake, each the file of the repository, and none of the expected findings", said)

    def test_a_publish_of_this_repository_without_a_measure_ends_with_1(self):
        out = published(ROOT)
        missing = sorted((out / "measures").glob("*.json"))[0]
        missing.unlink()
        code, said = self.run_main([str(out)])
        self.assertEqual(1, code)
        self.assertIn(f"WRONG: measures/{missing.name} is not in the published hub", said)


class TheWorkflow(unittest.TestCase):
    """CI publishes the hub the way its Dockerfile does and runs the check on the result."""

    def test_ci_publishes_the_hub_and_checks_what_it_holds(self):
        ci = (ROOT / ".github" / "workflows" / "ci-dotnet.yml").read_text(encoding="utf-8")
        dockerfile = (ROOT / "src" / "Gatehouse.Hub" / "Dockerfile").read_text(encoding="utf-8")
        publish = "dotnet publish src/Gatehouse.Hub/Gatehouse.Hub.csproj -c Release -o"
        self.assertIn(publish, dockerfile)
        self.assertIn(publish + ' "$RUNNER_TEMP/hub"', ci)
        # The Dockerfile hands the build the measures, as it hands it the prompts and the register.
        for folder in ("prompts", "register", "measures"):
            self.assertIn(f"COPY {folder}/ {folder}/", dockerfile)
        self.assertIn('python3 ops/check_published_hub.py "$RUNNER_TEMP/hub"', ci)
        self.assertLess(ci.index(publish), ci.index("python3 ops/check_published_hub.py"))

    def test_the_image_of_the_hub_holds_the_commit_it_was_built_from(self):
        """The deploy hands the commit to the build, the last stage of the Dockerfile sets it in
        the environment of the image, and the hub reads that name. A record of a run then names
        the code that made it."""
        deploy = (ROOT / ".github" / "workflows" / "deploy.yml").read_text(encoding="utf-8")
        dockerfile = (ROOT / "src" / "Gatehouse.Hub" / "Dockerfile").read_text(encoding="utf-8")
        settings = (ROOT / "src" / "Gatehouse.Hub" / "HubSettings.cs").read_text(encoding="utf-8")
        # One line builds the image, tags it with the short commit and hands it the whole one.
        self.assertIn(
            'run: az acr build -r "$REGISTRY" -t "gatehouse-hub:${GITHUB_SHA::7}" --build-arg COMMIT="$GITHUB_SHA" '
            "-f src/Gatehouse.Hub/Dockerfile .\n", deploy)
        self.assertEqual(1, deploy.count("az acr build"))
        # An argument of a build is known only in the stage that names it: it must be the last one.
        last_stage = dockerfile[dockerfile.rindex("\nFROM "):]
        self.assertIn("\nARG COMMIT=unknown\nENV GATEHOUSE_COMMIT=$COMMIT\n", last_stage)
        self.assertLess(last_stage.index("ENV GATEHOUSE_COMMIT=$COMMIT"), last_stage.index("ENTRYPOINT"))
        self.assertEqual(1, dockerfile.count("ARG COMMIT"))
        self.assertIn('public const string CommitName = "GATEHOUSE_COMMIT";', settings)
        self.assertIn("CommitOf(configuration[CommitName])", settings)
        # A commit is not a secret. Nothing else goes into the build this way.
        self.assertEqual(1, deploy.count("--build-arg"))
        self.assertNotIn("--secret-build-arg", deploy)


if __name__ == "__main__":
    unittest.main()

"""Forebay stopped on 28 November 2026, and since slice 3 of the intake nothing of it runs.
What the log cites of it is in archive/forebay/. This test holds the live tree to that
(docs/intake/plan.md, section 15, step B):

* outside the archive nothing names Forebay, but for the files listed here, each with its reason;
* no code reads the archive: what runs, what builds and what a workflow starts holds no path
  into it, but for the lines listed here.

In a page, a path into archive/forebay/ is a pointer to history, and the model deployment
forebay-grader keeps its name, because a new name would be a change in Azure. Neither counts as
naming it there. In code neither is excused: a file of code that holds either is on a list.
"""
import os
import re
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]

# Files outside the archive that may name Forebay, and why.
ALLOWED = {
    "docs/decisions.md": "the log is history, and keeps its words",
    "docs/intake/plan.md": "the plan of the intake says what the intake took the place of",
    "CLAUDE.md": "it says that Forebay stopped and where its history is",
    "README.md": "it says that Forebay stopped and where its history is",
    "docs/Gatehouse_in_plain_words.md": "it says that Forebay stopped",
    "docs/Gatehouse_architecture.md": "it says that Forebay stopped",
    "docs/Gatehouse_charter_and_plan.md": "it says that Forebay stopped",
    "registration/test-set/README.md": "it says which record of a held out read the intake follows",
    "infra/22-forebay-grader.bicep": "the deployment of the grader, which keeps its name",
    "infra/deploy.md": "the step of the operator for the deployment of the grader",
    "rules/data-rules.json": "the data rule of the deployment of the grader",
    "process/README.md": "the Requirement type stays on the board until Qussai says it goes",
    "scripts/gatehouse_process/check_state_order.py": "the Requirement type, until it leaves the board",
    "scripts/gatehouse_process/ensure_aisystem.py": "the Requirement type, until it leaves the board",
    "tests/process/test_forebay_requirement_state_order.py": "the Requirement type, until it leaves the board",
    "tests/process/test_registration_hub.py": "it holds that nothing of the old kind ships or deploys",
    "tests/process/test_nothing_names_forebay.py": "this test",
}
# Names of files outside the archive that hold the word.
ALLOWED_NAMES = {"infra/22-forebay-grader.bicep", "tests/process/test_forebay_requirement_state_order.py",
                 "tests/process/test_nothing_names_forebay.py"}

# Where code lives: what runs, what builds, and what a workflow starts.
CODE_FOLDERS = ("src", "ops", "scripts", "tools", ".github", "interfaces", "prompts")
CODE_ENDINGS = (".cs", ".csproj", ".props", ".targets", ".py", ".yml", ".yaml", ".sh", ".bicep", ".json")
# Lines of code that hold a path into the archive, and why. Each is the whole line, without the
# space at its ends. No line of code reads a file there.
ARCHIVE_IN_CODE = {
    ".github/workflows/ci-dotnet.yml": ["- '!archive/**'"],  # the C# tests do not run for a change of the archive
    "scripts/drafting/strict_schema.py": [
        'outputs", read 26 November 2026; archive/forebay/gate-1-build.md, section 7, names the pages).'],  # a comment
}
# The request file between two batches says where the last request of the old kind is. Its
# reason is a sentence for a person, and it changes with every batch.
REASONS = ("ops/draft-evaluation.json",)
# Code that names the deployment of the grader, and why. The grader of the intake is asked on
# the deployment that was made for the grader of gate 1, and the deployment keeps its name.
DEPLOYMENT_IN_CODE = {
    "ops/run_draft_grading.py": "the runner of the grader takes that one deployment and refuses every other",
}
# A request that asks the grader something names the deployment in its part "deployment". The
# file changes with every request, and between two gradings it names nothing.
REQUESTS_OF_THE_GRADER = ("ops/draft-grading.json",)

ALWAYS_SKIPPED = {".git", "graphify-out", "__pycache__", "node_modules", ".hap", ".pdfpig"}
POINTERS = re.compile(r"archive/forebay|forebay-grader", re.IGNORECASE)
NAMED = re.compile(r"forebay", re.IGNORECASE)
NAMED_IN_BYTES = (b"forebay", "forebay".encode("utf-16-le"), "forebay".encode("utf-16-be"))


def files(root=ROOT):
    """Every file of the tree but the archive at its top, the folders of tools, and the output
    of a build: a folder bin or obj beside a project file."""
    for folder, folders, names in os.walk(root):
        here = Path(folder)
        built = any(name.endswith(".csproj") for name in names)
        folders[:] = sorted(name for name in folders if name not in ALWAYS_SKIPPED
                            and not (here == Path(root) and name == "archive")
                            and not (built and name in ("bin", "obj")))
        for name in sorted(names):
            yield here / name


def text_of(file):
    """The text of a file, or None for a file that is no text in UTF-8."""
    try:
        return file.read_text(encoding="utf-8")
    except (UnicodeDecodeError, OSError):
        return None


def names_it(file, pointers_count=False):
    """True when a file names Forebay. In a page a pointer to the archive and the name of the
    deployment of the grader do not count. A file that is no text in UTF-8 is searched as
    bytes, in the two ways a text is most often written otherwise."""
    text = text_of(file)
    if text is None:
        data = file.read_bytes().lower()
        return any(word in data or word.lower() in data for word in NAMED_IN_BYTES)
    return bool(NAMED.search(text if pointers_count else POINTERS.sub("", text)))


def is_code(name):
    return name.split("/")[0] in CODE_FOLDERS or name.endswith((".csproj", ".props", ".targets")) or name.rsplit("/", 1)[-1] == "Dockerfile"


class NothingNamesForebay(unittest.TestCase):
    def test_no_file_outside_the_archive_names_it_but_the_ones_listed(self):
        found = sorted(file.relative_to(ROOT).as_posix() for file in files() if names_it(file))
        self.assertEqual([], [name for name in found if name not in ALLOWED],
                         "a file outside archive/ names Forebay: say it another way, or move it to the archive")

    def test_every_file_listed_is_there_and_still_names_it(self):
        # A list that only grows hides what left: a file that no longer names it comes off the list.
        for name in ALLOWED:
            self.assertTrue((ROOT / name).is_file(), name)
            self.assertTrue(names_it(ROOT / name), f"{name} no longer names Forebay: take it off the list")

    def test_no_code_names_it_not_even_as_a_pointer_or_as_the_deployment(self):
        # In code the two excuses of a page do not hold: a path into the archive could be read,
        # and the name of the deployment is a setting. Each such line is on a list, whole.
        listed = {"scripts/gatehouse_process/check_state_order.py", "scripts/gatehouse_process/ensure_aisystem.py",
                  "infra/22-forebay-grader.bicep", *ARCHIVE_IN_CODE, *REASONS, *DEPLOYMENT_IN_CODE, *REQUESTS_OF_THE_GRADER}
        found = sorted(name for name in (file.relative_to(ROOT).as_posix() for file in files())
                       if is_code(name) and names_it(ROOT / name, pointers_count=True))
        self.assertEqual([], [name for name in found if name not in listed])
        self.assertEqual([], [name for name in ALLOWED if name.startswith(("src/", "ops/", "interfaces/", "prompts/", ".github/", "tools/", "tests/Gatehouse."))])

    def test_code_that_names_the_deployment_of_the_grader_names_nothing_else_of_it(self):
        # A list that only grows hides what left: a file that no longer names the deployment comes off it.
        for name in DEPLOYMENT_IN_CODE:
            text = (ROOT / name).read_text(encoding="utf-8")
            self.assertIn("forebay-grader", text, f"{name} no longer names the deployment: take it off the list")
            self.assertNotIn("archive/", text, name)
        for name in (*DEPLOYMENT_IN_CODE, *REQUESTS_OF_THE_GRADER):
            self.assertTrue((ROOT / name).is_file(), name)
            self.assertFalse(names_it(ROOT / name), f"{name} names more than the deployment")
            self.assertNotIn(name, ALLOWED)

    def test_no_code_reads_the_archive(self):
        found = []
        for file in files():
            name = file.relative_to(ROOT).as_posix()
            if not is_code(name) or name in REASONS:
                continue
            text = text_of(file)
            self.assertTrue(text is not None or not name.endswith(CODE_ENDINGS), f"{name} is code and is no text in UTF-8")
            for number, line in enumerate((text or "").splitlines(), 1):
                if "archive/" in line.replace("\\", "/") and line.strip() not in ARCHIVE_IN_CODE.get(name, []):
                    found.append(f"{name}:{number}")
        self.assertEqual([], found, "code holds a path into archive/: nothing that runs reads history")
        for name, lines in ARCHIVE_IN_CODE.items():
            text = (ROOT / name).read_text(encoding="utf-8")
            for line in lines:
                self.assertIn(line, text, f"{name} no longer holds this line: take it off the list")

    def test_the_request_between_two_batches_reads_nothing_of_the_archive(self):
        # The one file of ops/ that points there: a request, in the sentence of its reason.
        import json
        for name in REASONS:
            request = json.loads((ROOT / name).read_text(encoding="utf-8"))
            others = {part: value for part, value in request.items() if part != "reason"}
            self.assertNotIn("archive", json.dumps(others), name)

    def test_no_folder_and_no_file_outside_the_archive_is_named_after_it(self):
        named = sorted(file.relative_to(ROOT).as_posix() for file in files()
                       if NAMED.search(file.relative_to(ROOT).as_posix()))
        self.assertEqual(sorted(ALLOWED_NAMES), named)

    def test_the_search_skips_the_archive_at_the_top_only_and_a_build_folder_beside_a_project_only(self):
        import tempfile
        with tempfile.TemporaryDirectory() as folder:
            root = Path(folder)
            for where in ("archive/forebay/plan.md", "src/Hub/archive/Old.cs", "scripts/bin/tool.py", "src/Hub/Hub.csproj",
                          "src/Hub/bin/Release/Hub.dll", "src/Hub/obj/x.json", "docs/page.md", ".git/config"):
                (root / where).parent.mkdir(parents=True, exist_ok=True)
                (root / where).write_text("x", encoding="utf-8")
            seen = sorted(file.relative_to(root).as_posix() for file in files(root))
            self.assertEqual(["docs/page.md", "scripts/bin/tool.py", "src/Hub/Hub.csproj", "src/Hub/archive/Old.cs"], seen)

    def test_a_file_that_is_no_utf8_is_searched_too(self):
        import tempfile
        with tempfile.TemporaryDirectory() as folder:
            for name, data, named in (("latin.txt", "café of Forebay".encode("latin-1"), True),
                                      ("wide.txt", "the Forebay kind".encode("utf-16"), True),
                                      ("picture.bin", bytes(range(256)), False)):
                file = Path(folder) / name
                file.write_bytes(data)
                self.assertIsNone(text_of(file), name)
                self.assertEqual(named, names_it(file), name)

    def test_the_history_is_in_the_archive(self):
        archive = ROOT / "archive" / "forebay"
        for where in ("README.md", "plan.md", "gate-1-build.md", "gate-1/draft-v1.schema.json", "gate-1/held-out-reads.json",
                      "gate-1/test-set/README.md", "gate-1/grader", "gate-1/guard", "prompts/forebay-gate-1-v6.md",
                      "ops/run_draft_grading.py", "ops/draft-grading.workflow.yml"):
            self.assertTrue((archive / where).exists(), where)
        self.assertFalse((ROOT / "forebay").exists())

    def test_in_a_page_a_pointer_and_the_name_of_the_deployment_are_not_the_word(self):
        self.assertFalse(NAMED.search(POINTERS.sub("", "see archive/forebay/plan.md, and the deployment forebay-grader")))
        self.assertTrue(NAMED.search(POINTERS.sub("", "the prompts of Forebay")))
        self.assertTrue(NAMED.search(POINTERS.sub("", "forebay/gate-1/draft-v1.schema.json")))


if __name__ == "__main__":
    unittest.main()

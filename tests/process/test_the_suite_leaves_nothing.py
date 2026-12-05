"""Run with:  python -m unittest discover -s tests/process -v

A run of the script tests leaves nothing behind.

A test that needs a folder or a file of its own asks the system for a temporary one. Asked for
the plain way, it stays after the test. Until 15 November 2026 one run of this suite left
about 280 folders, some with a copy of the prompts and of the register, and a workspace that
ran the suite for five days held 148,000 of them, 3.9 GB. Nobody saw it, because a runner of
CI is thrown away after its run. A machine that is kept is not.

So a test file that makes a folder or a file that outlives its call gives it to a list of the
file, and the file clears that list when its tests have run. These tests hold that for every
test file, by its text.
"""
import re
import unittest
from pathlib import Path

TESTS = Path(__file__).resolve().parent
# The two ways a test asks for something that stays after the call that made it.
STAYS = re.compile(r"tempfile\.mkdtemp\(|delete=False")
GIVEN = re.compile(r"\b(MADE|WRITTEN)\.append\(")


class NothingIsLeftBehind(unittest.TestCase):
    def files(self):
        return [path for path in sorted(TESTS.glob("test_*.py")) if path.name != Path(__file__).name]

    def test_what_a_test_makes_to_stay_is_given_to_the_list_its_file_clears(self):
        found = 0
        for path in self.files():
            text = path.read_text(encoding="utf-8")
            lines = text.splitlines()
            for at, line in enumerate(lines):
                if not STAYS.search(line):
                    continue
                found += 1
                near = "\n".join(lines[at:at + 5])
                self.assertRegex(near, GIVEN, f"{path.name}, line {at + 1}: what is made here stays after the test, "
                                              "and is not given to the list MADE or WRITTEN of the file")
                self.assertIn("\ndef tearDownModule():\n", text, f"{path.name} makes something that stays and never clears it")
        self.assertGreaterEqual(found, 5, "the five places of 15 November 2026 are still there to be held")

    def test_a_file_that_keeps_such_a_list_clears_it_to_the_end(self):
        for path in self.files():
            text = path.read_text(encoding="utf-8")
            for name in ("MADE", "WRITTEN"):
                if re.search(rf"(?m)^{name} = \[\]$", text):
                    self.assertRegex(text, rf"(?s)def tearDownModule\(\):.*?while {name}:\n\s+(shutil\.rmtree\({name}\.pop\(\), ignore_errors=True\)"
                                           rf"|Path\({name}\.pop\(\)\)\.unlink\(missing_ok=True\))", f"{path.name}, {name}")

    def test_this_file_says_why(self):
        self.assertIn("148,000", __doc__)


ROOT = TESTS.parents[1]


class TheCSharpTests(unittest.TestCase):
    """The same for the C# tests. xUnit disposes a test class after each test, so a class that
    makes a folder takes it away there. Until 15 November 2026 two classes left one folder for
    each call, and the workspace held 31,000 of them."""

    def test_a_test_class_that_makes_a_folder_takes_it_away_when_the_test_has_run(self):
        found = 0
        for path in sorted((ROOT / "tests").glob("Gatehouse.*.Tests/*.cs")):
            text = path.read_text(encoding="utf-8")
            if "Directory.CreateDirectory(" not in text and "Path.GetTempFileName(" not in text:
                continue
            found += 1
            self.assertRegex(text, r"(?m)^public (sealed )?class \w+ : IDisposable$", path.name)
            self.assertIn("public void Dispose()", text, path.name)
            self.assertRegex(text, r"Directory\.Delete\(\w+, recursive: true\)", path.name)
            # Each folder that is made is given to the list the class clears. A folder inside such a folder goes with it.
            made = re.findall(r"Directory\.CreateDirectory\(([^;]*)\);", text)
            of_their_own = [one for one in made if not one.startswith("Path.Combine(folder,")]
            self.assertEqual(len(of_their_own), text.count("made.Add(folder);"), path.name)
        self.assertGreaterEqual(found, 2, "the two classes of 15 November 2026 are still there to be held")

    def test_the_local_runner_disposes_a_test_class_as_xunit_does(self):
        """The workspace of a session runs the C# tests with a runner of its own (tools/local).
        A class that is never disposed there would leave its folders in that workspace."""
        runner = (ROOT / "tools" / "local" / "tests" / "Runner.cs").read_text(encoding="utf-8")
        self.assertRegex(runner, r"(?s)try\s*\{[^}]*method\.Invoke\(instance, row\);[^}]*\}\s*finally\s*\{[^}]*\(instance as IDisposable\)\?\.Dispose\(\);")


if __name__ == "__main__":
    unittest.main()

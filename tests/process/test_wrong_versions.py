"""Run with:  python -m unittest discover -s tests/process -v

The harness of wrong versions (scripts/wrong_versions.py): it tries each wrong version of a
change in a copy of the tree and says whether a test noticed. These tests give it a small tree
of their own, with one file of code and one test, and real commands.
"""
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "scripts"))

import wrong_versions as harness  # noqa: E402

CODE = "def double(number):\n    return number * 2\n\n\ndef name():\n    return 'a name'\n"
# A test that holds the first function and not the second.
TEST = "import sys\nsys.path.insert(0, '.')\nimport code_of_the_tree as code\nif code.double(4) != 8:\n    print('FAIL: test_double (a test)')\n    sys.exit(1)\n"
TESTS = f"TESTS = [('.', [{sys.executable!r}, '-B', 'a_test.py'])]\n"


class ATree(unittest.TestCase):
    def setUp(self):
        self.folder = tempfile.TemporaryDirectory()
        self.root = Path(self.folder.name) / "tree"
        self.root.mkdir()
        (self.root / "code_of_the_tree.py").write_text(CODE, encoding="utf-8")
        (self.root / "a_test.py").write_text(TEST, encoding="utf-8")
        (self.root / "evaluation").mkdir()
        (self.root / "evaluation" / "a-kept-run.json").write_text("{}", encoding="utf-8")
        (self.root / "obj").mkdir()
        (self.root / "obj" / "what-a-build-made.dll").write_text("binary", encoding="utf-8")
        self.copy = Path(self.folder.name) / "copy"

    def tearDown(self):
        self.folder.cleanup()

    def cases(self, body, tests=TESTS):
        path = Path(self.folder.name) / "cases.py"
        path.write_text(tests + "CASES = [\n" + body + "]\n", encoding="utf-8")
        return str(path)

    def tried(self, body, *words, tests=TESTS):
        said = []
        code = harness.main([self.cases(body, tests), *words], root=self.root, say=said.append, copy=self.copy)
        return code, said


class WhatItSays(ATree):
    def test_a_wrong_version_a_test_notices_and_one_that_no_test_notices(self):
        code, said = self.tried(
            "    ('the number is tripled', 'code_of_the_tree.py', 'number * 2', 'number * 3'),\n"
            "    ('the name is another', 'code_of_the_tree.py', \"'a name'\", \"'another'\"),\n")
        self.assertEqual(1, code)
        self.assertEqual(f"The copy: {self.copy}", said[0])
        self.assertEqual("The copy is green before any change.", said[1])
        self.assertEqual("NOTICED    the number is tripled | FAIL: test_double", said[2])
        self.assertEqual("MISSED     the name is another", said[3])
        self.assertEqual("2 wrong version(s) tried, 1 not noticed: the name is another", said[4])

    def test_when_every_case_is_noticed_it_ends_with_0(self):
        code, said = self.tried("    ('the number is tripled', 'code_of_the_tree.py', 'number * 2', 'number * 3'),\n")
        self.assertEqual(0, code)
        self.assertEqual("1 wrong version(s) tried, 0 not noticed.", said[-1])

    def test_words_choose_the_cases_by_their_names(self):
        body = ("    ('the number is tripled', 'code_of_the_tree.py', 'number * 2', 'number * 3'),\n"
                "    ('the name is another', 'code_of_the_tree.py', \"'a name'\", \"'another'\"),\n")
        code, said = self.tried(body, "TRIPLED")
        self.assertEqual(0, code)
        self.assertEqual(["NOTICED    the number is tripled | FAIL: test_double"], [line for line in said if line.startswith(("NOTICED", "MISSED"))])
        with self.assertRaises(SystemExit) as stopped:
            self.tried(body, "no such word")
        self.assertIn("no case has a name that holds one of the words", str(stopped.exception))


class WhatItNeverDoes(ATree):
    def test_the_tree_itself_is_never_changed_and_the_copy_is_what_it_was_at_the_end(self):
        self.tried("    ('the number is tripled', 'code_of_the_tree.py', 'number * 2', 'number * 3'),\n"
                   "    ('the name is another', 'code_of_the_tree.py', \"'a name'\", \"'another'\"),\n")
        self.assertEqual(CODE, (self.root / "code_of_the_tree.py").read_text(encoding="utf-8"))
        self.assertEqual(CODE, (self.copy / "code_of_the_tree.py").read_text(encoding="utf-8"))

    def test_the_copy_is_left_when_a_case_was_missed_and_taken_away_when_none_was(self):
        self.tried("    ('the name is another', 'code_of_the_tree.py', \"'a name'\", \"'another'\"),\n")
        self.assertTrue(self.copy.is_dir(), "a case that no test noticed can be looked at in the copy")
        self.tried("    ('the number is tripled', 'code_of_the_tree.py', 'number * 2', 'number * 3'),\n")
        self.assertFalse(self.copy.exists())
        self.assertTrue(self.root.is_dir())

    def test_a_copy_that_is_red_before_any_change_stops_it(self):
        (self.root / "code_of_the_tree.py").write_text(CODE.replace("number * 2", "number * 5"), encoding="utf-8")
        with self.assertRaises(SystemExit) as stopped:
            self.tried("    ('the number is tripled', 'code_of_the_tree.py', 'number * 5', 'number * 3'),\n")
        self.assertIn("The copy is red before any change, so it would notice everything: FAIL: test_double", str(stopped.exception))

    def test_a_case_that_changes_no_place_or_two_is_not_tried_and_counts_as_not_noticed(self):
        code, said = self.tried(
            "    ('a text that is not there', 'code_of_the_tree.py', 'number * 7', 'number * 3'),\n"
            "    ('a text that is there twice', 'code_of_the_tree.py', 'return', 'yield'),\n")
        self.assertEqual(1, code)
        self.assertEqual("NOT TRIED  a text that is not there | the text to take out stands 0 time(s) in code_of_the_tree.py, and it must stand there once", said[2])
        self.assertTrue(said[3].startswith("NOT TRIED  a text that is there twice | the text to take out stands 2 time(s)"))
        self.assertEqual("2 wrong version(s) tried, 2 not noticed: a text that is not there; a text that is there twice", said[4])

    def test_a_wrong_version_that_does_not_build_is_not_taken_as_noticed(self):
        tests = f"TESTS = [('.', [{sys.executable!r}, '-B', '-c', \"import sys; t = open('code_of_the_tree.py').read(); print('x.cs(1,1): error CS1002: ; expected') if 'number * 3' in t else None; sys.exit(1 if 'number * 3' in t else 0)\"])]\n"
        code, said = self.tried("    ('the number is tripled', 'code_of_the_tree.py', 'number * 2', 'number * 3'),\n", tests=tests)
        self.assertEqual(1, code)
        self.assertEqual("NOT TRIED  the number is tripled | the wrong version does not build, so no test ran on it: write it again", said[2])

    def test_a_command_that_ends_red_and_names_no_test_is_said_as_it_is(self):
        tests = f"TESTS = [('.', [{sys.executable!r}, '-B', '-c', \"import sys; sys.exit(3 if 'number * 3' in open('code_of_the_tree.py').read() else 0)\"])]\n"
        code, said = self.tried("    ('the number is tripled', 'code_of_the_tree.py', 'number * 2', 'number * 3'),\n", tests=tests)
        self.assertEqual(0, code)
        self.assertIn("ended with 3 and named no test", said[2])

    def test_the_copy_leaves_out_what_a_build_made_and_nothing_that_is_in_the_repository(self):
        """Until 15 November 2026 the copy left the kept runs out too. A test that holds a page
        against the files it names was then red in the copy before any change."""
        self.tried("    ('the name is another', 'code_of_the_tree.py', \"'a name'\", \"'another'\"),\n")
        self.assertTrue((self.copy / "code_of_the_tree.py").is_file())
        self.assertTrue((self.copy / "evaluation" / "a-kept-run.json").is_file())
        self.assertFalse((self.copy / "obj").exists())
        self.assertEqual((".git", "graphify-out", "__pycache__", "bin", "obj"), harness.LEFT_OUT)

    def test_no_file_of_the_repository_lies_in_a_folder_the_copy_leaves_out(self):
        listed = subprocess.run(["git", "ls-files"], cwd=ROOT, capture_output=True, text=True)
        if listed.returncode != 0:
            self.skipTest("not a checkout of git")
        left_out = [name for name in listed.stdout.splitlines() if set(Path(name).parts[:-1]) & set(harness.LEFT_OUT)]
        self.assertEqual(left_out, [])

    def test_a_file_outside_the_tree_is_not_a_case(self):
        for file in ("../cases.py", "/etc/hostname", "no-such-file.py"):
            with self.assertRaises(SystemExit) as stopped:
                self.tried(f"    ('a case', {file!r}, 'a', 'b'),\n")
            self.assertIn("is not a file of the repository", str(stopped.exception))


class TheFileOfCases(ATree):
    def refused(self, text):
        path = Path(self.folder.name) / "cases.py"
        path.write_text(text, encoding="utf-8")
        with self.assertRaises(SystemExit) as stopped:
            harness.main([str(path)], root=self.root, say=lambda line: None, copy=self.copy)
        return str(stopped.exception)

    def test_its_form_is_held(self):
        case = "CASES = [('a case', 'code_of_the_tree.py', 'number * 2', 'number * 3')]\n"
        self.assertIn("TESTS must be a list of (folder, command)", self.refused(case))
        self.assertIn("TESTS must be a list of (folder, command)", self.refused("TESTS = [('.', 'python a_test.py')]\n" + case))
        self.assertIn("TESTS must be a list of (folder, command)", self.refused("TESTS = []\n" + case))
        self.assertIn("CASES must be a list of (name, file, text to take out, text to put in)", self.refused(TESTS))
        self.assertIn("CASES must be a list of", self.refused(TESTS + "CASES = [('a case', 'code_of_the_tree.py', 'number * 2')]\n"))
        self.assertIn("CASES must be a list of", self.refused(TESTS + "CASES = [('a case', 'code_of_the_tree.py', '', 'x')]\n"))
        self.assertIn("two cases have the same name", self.refused(TESTS + case.replace("]\n", ", ('a case', 'code_of_the_tree.py', 'a', 'b')]\n")))
        self.assertIn("changes nothing", self.refused(TESTS + "CASES = [('a case', 'code_of_the_tree.py', 'a', 'a')]\n"))
        with self.assertRaises(SystemExit) as stopped:
            harness.main([], root=self.root)
        self.assertIn("usage: wrong_versions.py <file of cases>", str(stopped.exception))

    def test_a_text_may_be_taken_out_with_nothing_put_in_its_place(self):
        code, said = self.tried("    ('the number is not doubled', 'code_of_the_tree.py', ' * 2', ''),\n")
        self.assertEqual(0, code)
        self.assertTrue(said[2].startswith("NOTICED    the number is not doubled"))


if __name__ == "__main__":
    unittest.main()

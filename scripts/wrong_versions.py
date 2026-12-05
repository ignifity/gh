#!/usr/bin/env python3
"""Tries wrong versions of a change, one place each, in a copy of the tree. Standard library only.

    python3 scripts/wrong_versions.py <file of cases> [word ...]

A test that passes shows that the code does what the test asks. It does not show that the test
would notice if the code did something else. So for each thing a change must do, the session
writes down one wrong version of it: a condition that is left out, a list that is not sorted,
an id that is printed. This script puts each wrong version into a copy of the tree, runs the
tests there, and says whether a test turned red. A wrong version that no test notices is a
hole in the tests, and the test is written before the change is merged.

The file of cases is a Python file that names two things:

    TESTS = [
        (".", ["python3", "-B", "-m", "unittest", "tests.process.test_ops_data_check"]),
        ("tools/local/tests", ["dotnet", "run", "-c", "Release"]),
    ]
    CASES = [
        ("an app the rules do not name is fine", "ops/run_data_check.py",
         'tally.differs(line, "the rules do not say")', "tally.as_the_rules_say(line)"),
    ]

Each test is a folder of the copy and a command to run there. Each case is a name, a file, the
text to take out and the text to put in its place. The text to take out must stand in the file
exactly once: a case that changes two places, or none, is not tried and is counted as not
noticed.

Three rules, each learned from a mistake of the session (docs/decisions.md, 14 and 15 November 2026):

* The copy is shown green before any change, by every test. A copy that is red before any
  change notices everything, and that says nothing. On 14 November a copy had left out two
  folders the tests read, and every case was noticed by the same two tests.
* A wrong version must leave the files what the code can still load. One that breaks a file
  so that every test is red for another reason is no wrong version: write it again.
* The wrong versions are never put into the tree that may be committed. The copy is a folder
  of its own, and it is shown green again after the last case.

With words after the file, only the cases whose name holds one of them are tried.

It ends with 0 when every case that was tried made a test red, and with 1 otherwise. It prints
one line for each case, with the first tests that turned red, and a last line with the count.
The copy is made beside the system's other temporary files, and its path is in the first line.
It is taken away at the end when every case was noticed, and left when one was not, so that
the case can be looked at.
"""
from __future__ import annotations

import os
import runpy
import shutil
import subprocess
import sys
import tempfile
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
# What a copy leaves out: the history, the knowledge graph and what a build made. Nothing that
# is in the repository is left out: until 15 November 2026 the kept runs were, and a test that
# holds a page against the files it names was red in the copy before any change.
LEFT_OUT = (".git", "graphify-out", "__pycache__", "bin", "obj")
RED = ("FAIL:", "ERROR:", "FAIL  ")
# What the C# compiler says of code it cannot build. A wrong version that does not build was
# noticed by no test: it is written again.
BUILD = ": error CS"
DOES_NOT_BUILD = "the code does not build"


def stop(message):
    raise SystemExit(message)


def load(path):
    """The tests and the cases a file names, held to their form."""
    held = runpy.run_path(str(path))
    tests, cases = held.get("TESTS"), held.get("CASES")
    if not isinstance(tests, list) or not tests or not all(
            isinstance(one, tuple) and len(one) == 2 and isinstance(one[0], str) and isinstance(one[1], list) and one[1]
            and all(isinstance(word, str) for word in one[1]) for one in tests):
        stop("TESTS must be a list of (folder, command), the command a list of words, and at least one.")
    if not isinstance(cases, list) or not cases or not all(
            isinstance(one, tuple) and len(one) == 4 and all(isinstance(part, str) and part for part in one[:3]) and isinstance(one[3], str)
            for one in cases):
        stop("CASES must be a list of (name, file, text to take out, text to put in), and at least one.")
    if len({one[0] for one in cases}) != len(cases):
        stop("two cases have the same name.")
    for name, _file, old, new in cases:
        if old == new:
            stop(f"the case {name!r} changes nothing.")
    return tests, cases


def run_tests(copy, tests, run=subprocess.run):
    """Runs each test in the copy. Returns the names of what turned red, and whether a command
    ended with another code than 0."""
    red, failed = [], False
    for folder, command in tests:
        done = run(command, cwd=str(copy / folder), capture_output=True, text=True, timeout=1800, env=os.environ)
        if done.returncode != 0:
            failed = True
            said = ((done.stderr or "") + "\n" + (done.stdout or "")).splitlines()
            lines = [line.strip() for line in said if line.startswith(RED)]
            if not lines and any(BUILD in line for line in said):
                red.append(DOES_NOT_BUILD)
            else:
                red += [line.split(" (")[0] for line in lines] or [f"{' '.join(command[:4])} ended with {done.returncode} and named no test"]
    return red, failed


def main(argv=None, root=ROOT, run=subprocess.run, say=print, copy=None):
    argv = sys.argv[1:] if argv is None else argv
    if not argv:
        stop("usage: wrong_versions.py <file of cases> [word ...]")
    tests, cases = load(argv[0])
    words = [word.lower() for word in argv[1:]]
    chosen = [case for case in cases if not words or any(word in case[0].lower() for word in words)]
    if not chosen:
        stop("no case has a name that holds one of the words.")
    for _name, file, _old, _new in chosen:
        if Path(file).is_absolute() or ".." in Path(file).parts or not (root / file).is_file():
            stop(f"{file} is not a file of the repository.")
    made = None if copy is not None else Path(tempfile.mkdtemp(prefix="wrong-versions-"))
    copy = made / "copy" if made is not None else Path(copy)
    if copy.exists():
        shutil.rmtree(copy)
    shutil.copytree(root, copy, ignore=shutil.ignore_patterns(*LEFT_OUT))
    say(f"The copy: {copy}")
    red, failed = run_tests(copy, tests, run)
    if failed:
        stop("The copy is red before any change, so it would notice everything: " + "; ".join(red[:5]))
    say("The copy is green before any change.")
    missed = []
    for name, file, old, new in chosen:
        target = copy / file
        before = target.read_text(encoding="utf-8")
        if before.count(old) != 1:
            say(f"NOT TRIED  {name} | the text to take out stands {before.count(old)} time(s) in {file}, and it must stand there once")
            missed.append(name)
            continue
        target.write_text(before.replace(old, new), encoding="utf-8")
        try:
            red, failed = run_tests(copy, tests, run)
        finally:
            target.write_text(before, encoding="utf-8")
        if failed and red == [DOES_NOT_BUILD]:
            say(f"NOT TRIED  {name} | the wrong version does not build, so no test ran on it: write it again")
            missed.append(name)
        elif failed:
            say(f"NOTICED    {name} | " + "; ".join(red[:2]) + (f" (+{len(red) - 2})" if len(red) > 2 else ""))
        else:
            say(f"MISSED     {name}")
            missed.append(name)
    red, failed = run_tests(copy, tests, run)
    if failed:
        stop("The copy is red after the last case was taken out again: " + "; ".join(red[:5]))
    say(f"{len(chosen)} wrong version(s) tried, {len(missed)} not noticed" + (": " + "; ".join(missed) if missed else "."))
    if missed:
        return 1
    # Nothing is left to look at: the copy goes, and the folder that was made for it.
    shutil.rmtree(copy if made is None else made, ignore_errors=True)
    return 0


if __name__ == "__main__":
    raise SystemExit(main())

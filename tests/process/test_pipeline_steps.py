"""Run with:  python -m unittest discover -s tests/process -v

Holds how the workflows name the steps they take from others.

A step that is named by a tag, as actions/checkout@v4, runs whatever that tag points at on the
day of the run. The owner of the step can move the tag, and so can somebody who took over the
account of the owner. The pipeline signs in to Azure as an identity that may change every
resource of the prototype, so what runs in it must not change without a pull request.

Since 14 November 2026 every step of others is named by the commit it was read at, forty
signs, with the version that commit stands for in a comment beside it. A step that is named
by a tag again, or a commit without its version, turns this test red. Raising a step is a pull
request that changes the commit and the comment together.
"""
import re
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
WORKFLOWS = sorted((ROOT / ".github" / "workflows").glob("*.yml"))
USES = re.compile(r"^\s*-?\s*uses:\s*(?P<what>\S+)(?P<rest>.*)$")
# The steps the pipeline takes from others, each with the one commit all workflows name and the
# version it stands for. Read from the public repository of each step on 14 November 2026: the
# commit its major tag pointed at on that day.
STEPS = {
    "actions/checkout": ("11d5960a326750d5838078e36cf38b85af677262", "v4.4.0"),
    "actions/setup-python": ("a26af69be951a213d495a4c3e4e4022e16d87065", "v5.6.0"),
    "actions/setup-dotnet": ("67a3573c9a986a3f9c594539f4ab511d57bb3ce9", "v4.3.1"),
    "actions/upload-artifact": ("ea165f8d65b6e75b540449e92b4886f43607fa02", "v4.6.2"),
    "azure/login": ("7184910d9eb2b1c5e48f7073824a90609bb9b6d6", "v2.3.1"),
}


def steps():
    """(workflow, step, what stands after the @, what stands after that on the line)."""
    found = []
    for path in WORKFLOWS:
        for line in path.read_text(encoding="utf-8").splitlines():
            used = USES.match(line)
            if used:
                step, _, version = used.group("what").partition("@")
                found.append((path.name, step, version, used.group("rest").strip()))
    return found


class TheStepsOfThePipeline(unittest.TestCase):
    def test_there_are_workflows_and_they_take_steps_from_others(self):
        self.assertGreaterEqual(len(WORKFLOWS), 12)
        self.assertGreaterEqual(len(steps()), 30)

    def test_every_step_of_others_is_named_by_a_commit_and_never_by_a_tag(self):
        for workflow, step, version, _ in steps():
            self.assertRegex(version, r"^[0-9a-f]{40}$", f"{workflow} names {step} by {version or 'nothing'}: a tag can be moved, a commit cannot")

    def test_every_step_says_the_version_its_commit_stands_for(self):
        for workflow, step, _, rest in steps():
            self.assertRegex(rest, r"^# v\d+\.\d+\.\d+$", f"{workflow}: the line of {step} does not say which version its commit is")

    def test_each_step_is_the_one_commit_that_was_read_and_no_other(self):
        for workflow, step, version, rest in steps():
            self.assertIn(step, STEPS, f"{workflow} takes a step this test does not know: {step}. Read its commit, and name it here")
            self.assertEqual(STEPS[step], (version, rest.removeprefix("# ")), f"{workflow}: {step}")
        self.assertEqual(sorted(STEPS), sorted({step for _, step, _, _ in steps()}), "a step this test names is taken by no workflow")

    def test_no_workflow_runs_a_step_from_a_folder_or_an_image_it_does_not_name_by_a_commit(self):
        for workflow, step, _, _ in steps():
            self.assertFalse(step.startswith(("./", "docker://")), f"{workflow}: {step}")


if __name__ == "__main__":
    unittest.main()

"""The gate of a merge: which checks a change needs, when a pull request may be merged, and
that it is merged at the commit that was checked. The repository is private on a plan with
no protected branches, so this script is what holds "CI must be green to merge". A fake
stands in for GitHub."""
import base64
import json
import re
import sys
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "scripts"))

import merge_when_green as gate  # noqa: E402

WORKFLOWS = ROOT / ".github" / "workflows"
CI = (WORKFLOWS / "ci.yml").read_text(encoding="utf-8")
CI_DOTNET = (WORKFLOWS / "ci-dotnet.yml").read_text(encoding="utf-8")
PATTERNS = gate.paths_of(CI_DOTNET)
SHA = "a" * 40
MERGED = "b" * 40


def run(name, status="completed", conclusion="success"):
    return {"name": name, "status": status, "conclusion": conclusion if status == "completed" else None}


GREEN = [run("dotnet"), run("python")]


class WhatTheDotnetJobIsFor(unittest.TestCase):
    """The path filter of ci-dotnet.yml, read the way GitHub reads it."""

    def test_the_patterns_are_read_from_the_workflow_in_their_order(self):
        self.assertEqual(
            ["**", "!docs/**", "!archive/**", "!rules/**", "!scripts/**", "!tests/process/**", "!ops/**", "ops/check_published_hub.py",
             "!.github/**", ".github/workflows/ci-dotnet.yml", ".github/workflows/deploy.yml", "!*.md"],
            PATTERNS)

    def test_a_workflow_without_a_path_filter_runs_for_every_change(self):
        self.assertEqual(["**"], gate.paths_of(CI))
        self.assertEqual(["**"], gate.paths_of("name: x\non:\n  pull_request:\njobs: {}\n"))

    def test_a_filter_this_script_cannot_read_stops_it(self):
        head = "name: x\non:\n  pull_request:\n"
        for workflow, words in (
                (head + "    paths-ignore:\n      - 'docs/**'\njobs: {}\n", "uses paths-ignore, which this script does not read"),
                (head + "    paths:\njobs: {}\n", "The path filter of the workflow is empty"),
                (head + "    paths:\n      # nothing\n\njobs: {}\n", "The path filter of the workflow is empty"),
                (head + "    paths:\n      - 'a' 'b'\njobs: {}\n", "holds a line this script does not read: - 'a' 'b'"),
                (head + "    paths:\n      - [a, b]\njobs: {}\n", "holds a line this script does not read")):
            with self.assertRaises(SystemExit) as stopped:
                gate.paths_of(workflow)
            self.assertIn(words, str(stopped.exception), workflow)

    def test_a_filter_is_read_with_its_quotes_its_comments_and_its_blank_lines(self):
        workflow = ("name: x\non:\n  pull_request:\n    branches: [main]\n    paths:\n      # why\n      - '**'\n\n"
                    "      - \"!docs/**\" # the documents\n      - src/**\n  push:\n    paths:\n      - 'other/**'\njobs: {}\n")
        self.assertEqual(["**", "!docs/**", "src/**"], gate.paths_of(workflow))
        # The filter of another event is not the filter of a pull request.
        self.assertEqual(["**"], gate.paths_of("name: x\non:\n  push:\n    paths:\n      - 'other/**'\n  pull_request:\njobs: {}\n"))
        self.assertEqual(["a/**"], gate.paths_of(
            "name: x\non:\n  push:\n    paths:\n      - 'other/**'\n  pull_request:\n    paths:\n      - 'a/**'\njobs: {}\n"))

    def test_a_pattern_matches_as_github_says(self):
        for pattern, path, held in (
                ("**", "all/the/files.md", True), ("**", "README.md", True),
                ("*.md", "README.md", True), ("*.md", "docs/hello.md", False),
                ("docs/**", "docs/README.md", True), ("docs/**", "docs/mona/octocat.txt", True),
                ("docs/**", "docs", False), ("docs/**", "src/docs/x.md", False), ("docs/**", "docsx/a.md", False),
                ("docs/*", "docs/file.txt", True), ("docs/*", "docs/a/file.txt", False),
                ("ops/check_published_hub.py", "ops/check_published_hub.py", True),
                ("ops/check_published_hub.py", "ops/check_published_hubxpy", False),
                ("**.js", "src/js/app.js", True), ("**.js", "index.js", True),
                ("**/README.md", "js/README.md", True), ("**/README.md", "README.md", True), ("**/docs/**", "dir/docs/my-file.txt", True)):
            self.assertEqual(held, gate.matches(pattern, path), (pattern, path))

    def test_a_pattern_this_script_cannot_read_stops_it(self):
        for pattern in ("docs/?.md", "docs/[ab].md", "docs/a+.md"):
            with self.assertRaises(SystemExit) as stopped:
                gate.matches(pattern, "docs/a.md")
            self.assertIn("a pattern this script does not read", str(stopped.exception))

    def test_the_last_pattern_that_matches_a_file_decides(self):
        self.assertTrue(gate.included(["sub/**", "!sub/docs/**"], "sub/a.txt"))
        self.assertFalse(gate.included(["sub/**", "!sub/docs/**"], "sub/docs/a.txt"))
        self.assertTrue(gate.included(["*.md", "!README.md", "README*"], "README.md"))
        self.assertFalse(gate.included(["*.md", "!README.md"], "README.md"))
        self.assertFalse(gate.included(["!docs/**"], "src/a.cs"))

    def test_a_change_to_documents_rules_or_requests_does_not_need_the_dotnet_job(self):
        for files in (["docs/decisions.md"], ["docs/evidence/2026-11-11-x/1.png", "docs/test-report.md"], ["rules/data-rules.json"],
                      ["ops/read.json"], ["ops/run_data_check.py", "tests/process/test_ops_data_check.py", "rules/data-rules.json"],
                      ["scripts/merge_when_green.py"], ["CLAUDE.md", "README.md"], ["ops/data-check.json", "docs/decisions.md"],
                      [".github/workflows/ci.yml"], [".github/workflows/data-check.yml", "ops/run_data_check.py"],
                      [".github/workflows/evaluation.yml"], [".github/dependabot.yml"]):
            self.assertEqual(("python",), gate.expected(files, PATTERNS), files)

    def test_a_change_the_dotnet_job_could_see_needs_it(self):
        for files in (["src/Gatehouse.Hub/Program.cs"], ["tests/Gatehouse.Core.Tests/X.cs"], ["prompts/assessment-v12.md"],
                      ["register/tamarack.json"], ["measures/accuracy.json"], ["standards/manifest.json"], ["infra/05-appconfig.bicep"],
                      ["interfaces/openapi.json"], ["process/process.json"], [".github/workflows/deploy.yml"],
                      [".github/workflows/ci-dotnet.yml"], [".github/workflows/ci.yml", "src/Gatehouse.Hub/Program.cs"],
                      ["ops/check_published_hub.py"], ["tools/local/tests/Program.cs"], ["db/standards-schema.sql"], ["Gatehouse.sln"],
                      ["a-new-folder/file.txt"], ["src/README.md"], ["docs/decisions.md", "src/Gatehouse.Core/Finding.cs"]):
            self.assertEqual(("dotnet", "python"), gate.expected(files, PATTERNS), files)

    def test_a_change_with_no_file_is_not_taken_as_one_that_needs_nothing(self):
        self.assertEqual(("dotnet", "python"), gate.expected([], PATTERNS))

    def test_the_python_job_runs_for_every_pull_request(self):
        self.assertEqual(("python",), gate.expected(["docs/x.md"], ["!**"])[-1:])
        self.assertIn("python", gate.expected(["src/x.cs"], PATTERNS))

    def test_nothing_the_dotnet_job_builds_or_tests_reads_the_folders_it_is_skipped_for(self):
        """The filter is true only as long as no C# code, test or project file reads a file
        from docs, rules, scripts or ops. The one script of ops the job runs is named."""
        named = re.compile(r"""["'/\\](docs|rules|scripts|ops)([/\\][\w.*-]|["'])""")
        found, looked = [], 0
        for folder in ("src", "tests", "tools"):
            for file in sorted((ROOT / folder).rglob("*")):
                if file.suffix not in (".cs", ".csproj", ".props", ".targets") or "process" in file.relative_to(ROOT).parts[:2]:
                    continue
                if any(part in ("bin", "obj") for part in file.parts):
                    continue
                looked += 1
                for number, text in enumerate(file.read_text(encoding="utf-8", errors="replace").splitlines(), 1):
                    # One test names the address of an item in Cosmos, which holds the word docs.
                    if named.search(text) and "colls/y/docs/z" not in text:
                        found.append(f"{file.relative_to(ROOT)}:{number}: {text.strip()[:120]}")
        self.assertEqual([], found)
        self.assertGreater(looked, 100)
        # The search finds such a line when there is one.
        for text in ('Path.Combine(root, "docs", "plan.md")', 'File.ReadAllText("../../rules/data-rules.json")',
                     "<Content Include=\"..\\..\\ops\\read.json\" />", "Path.Combine(root, 'scripts')"):
            self.assertTrue(named.search(text), text)
        for text in ('"ops workflow, run 7"', '"ops-7/1"', "// see docs/spoke-design.md", '"documents"'):
            self.assertFalse(named.search(text), text)
        # The workflows the C# tests read are the ones the filter puts back in.
        sources = "\n".join(file.read_text(encoding="utf-8", errors="replace") for folder in ("src", "tests", "tools")
                            for file in sorted((ROOT / folder).rglob("*.cs")) if not any(part in ("bin", "obj") for part in file.parts))
        workflows = sorted(set(re.findall(r'"([\w.-]+\.ya?ml)"', sources)))
        self.assertEqual(["deploy.yml"], workflows)
        for name in workflows + ["ci-dotnet.yml"]:
            self.assertTrue(gate.included(PATTERNS, f".github/workflows/{name}"), name)
        self.assertNotIn('".github"', re.sub(r'"\.github", "workflows", "deploy\.yml"', "", sources))
        self.assertIn('python3 ops/check_published_hub.py "$RUNNER_TEMP/hub"', CI_DOTNET)
        self.assertEqual(1, len(re.findall(r"\bops/[\w.]+", re.sub(r"(?m)^\s*#.*$|^\s*- '!?ops/[^']*'\s*$", "", CI_DOTNET))))

    def test_every_folder_of_the_repository_is_on_one_side_or_the_other(self):
        skipped = {"docs", "archive", "rules", "scripts", "ops", ".github"}
        seen = set()
        for entry in sorted(ROOT.iterdir()):
            if entry.name in (".git", "graphify-out") or not entry.is_dir():
                continue
            seen.add(entry.name)
            needs = gate.expected([f"{entry.name}/some/file.txt"], PATTERNS) == ("dotnet", "python")
            self.assertEqual(entry.name not in skipped, needs, entry.name)
        self.assertLessEqual(skipped, seen)
        # Two folders are on both sides: the script tests among the tests, and the one script
        # of ops the job runs.
        self.assertEqual(("python",), gate.expected(["tests/process/test_x.py"], PATTERNS))
        self.assertEqual(("dotnet", "python"), gate.expected(["tests/Gatehouse.Hub.Tests/X.cs"], PATTERNS))
        self.assertEqual(("dotnet", "python"), gate.expected(["ops/check_published_hub.py"], PATTERNS))


class TheWorkflowsOfCi(unittest.TestCase):
    def test_a_change_is_tested_once_as_a_pull_request_and_not_again_on_main(self):
        for name, text in (("ci.yml", CI), ("ci-dotnet.yml", CI_DOTNET)):
            triggers = re.search(r"(?ms)^on:\n(.*?)^\S", text).group(1)
            self.assertIn("  pull_request:", triggers, name)
            self.assertNotIn("push", triggers, name)
            self.assertNotIn("schedule", triggers, name)

    def test_a_newer_push_to_a_pull_request_replaces_the_run_of_the_older_one(self):
        for name, text in (("ci.yml", CI), ("ci-dotnet.yml", CI_DOTNET)):
            self.assertRegex(text, r"(?m)^concurrency:\n  group: \S*\$\{\{ github\.event\.pull_request\.number \}\}\n  cancel-in-progress: true", name)
        groups = re.findall(r"(?m)^  group: (\S+)", CI + CI_DOTNET)
        self.assertEqual(2, len(set(groups)))

    def test_each_workflow_has_its_one_job_and_reads_only(self):
        self.assertEqual(["python"], re.findall(r"(?m)^  (\w+):\n    runs-on:", CI))
        self.assertEqual(["dotnet"], re.findall(r"(?m)^  (\w+):\n    runs-on:", CI_DOTNET))
        for text in (CI, CI_DOTNET):
            self.assertRegex(text, r"(?m)^permissions:\n  contents: read\n")
            self.assertNotIn("id-token", text)

    def test_the_dotnet_job_still_runs_the_four_test_projects_and_the_python_job_the_script_tests(self):
        for project in ("Core", "Intake", "Hub", "Standards"):
            self.assertIn(f"dotnet test tests/Gatehouse.{project}.Tests --configuration Release", CI_DOTNET)
        self.assertIn("python -m unittest discover -s tests/process -v", CI)
        self.assertIn("az bicep build --file", CI)

    def test_the_deploy_still_tests_before_it_deploys(self):
        deploy = (WORKFLOWS / "deploy.yml").read_text(encoding="utf-8")
        self.assertRegex(deploy, r"(?m)^  test:\n")
        self.assertRegex(deploy, r"(?m)^    needs: test\b")


class WhenAPullRequestMayBeMerged(unittest.TestCase):
    def test_green_and_up_to_date_is_merged(self):
        self.assertEqual("merge", gate.decide(("dotnet", "python"), GREEN, 0)[0])
        self.assertEqual("merge", gate.decide(("python",), [run("python")], 0)[0])

    def test_a_branch_behind_main_is_refused_whatever_its_checks(self):
        verdict, words = gate.decide(("dotnet", "python"), GREEN, 2)
        self.assertEqual("refuse", verdict)
        self.assertIn("2 commit(s) behind main", words)
        self.assertIn("what was tested must be what lands", words)

    def test_a_check_the_change_needs_and_that_has_not_run_is_waited_for(self):
        for runs in ([], [run("python")], [run("python"), run("dotnet", "queued")], [run("python"), run("dotnet", "in_progress")]):
            verdict, words = gate.decide(("dotnet", "python"), runs, 0)
            self.assertEqual("wait", verdict, runs)
            self.assertIn("dotnet", words)

    def test_a_check_that_is_not_green_is_refused_and_never_waited_out(self):
        for conclusion in ("failure", "cancelled", "timed_out", "action_required", "skipped", "neutral", "stale", None):
            verdict, words = gate.decide(("dotnet", "python"), [run("dotnet", conclusion=conclusion), run("python")], 0)
            self.assertEqual("refuse", verdict, conclusion)
            self.assertIn(f"dotnet: {conclusion}", words)
        # A red check ends the wait even while another one still runs.
        self.assertEqual("refuse", gate.decide(("dotnet", "python"), [run("dotnet", conclusion="failure"), run("python", "in_progress")], 0)[0])

    def test_a_check_the_change_does_not_need_still_counts_when_it_ran(self):
        self.assertEqual("wait", gate.decide(("python",), [run("python"), run("dotnet", "in_progress")], 0)[0])
        self.assertEqual("refuse", gate.decide(("python",), [run("python"), run("dotnet", conclusion="failure")], 0)[0])
        self.assertEqual("merge", gate.decide(("python",), [run("python"), run("dotnet")], 0)[0])

    def test_two_runs_of_one_name_must_both_be_green(self):
        self.assertEqual("refuse", gate.decide(("python",), [run("python"), run("python", conclusion="failure")], 0)[0])
        self.assertEqual("wait", gate.decide(("python",), [run("python"), run("python", "queued")], 0)[0])

    def test_how_far_behind_must_be_a_number(self):
        for behind in (None, "0", -1, True, False, 0.0, [0]):
            verdict, words = gate.decide(("python",), [run("python")], behind)
            self.assertEqual("refuse", verdict, behind)
            self.assertEqual("GitHub did not say how far the branch is behind main.", words, behind)


class FakeGitHub:
    """GitHub as the script asks it: a pull request, its files, how far behind it is, the
    checks of its head, and the merge. Each call is kept."""

    def __init__(self, files=("docs/decisions.md",), behind=0, checks=None, workflow=CI_DOTNET):
        self.pull = {"number": 7, "state": "open", "draft": False, "head": {"sha": SHA, "ref": "a-branch"}, "base": {"ref": "main"}}
        self.files = [{"filename": name} for name in files]
        self.behind = behind
        self.checks = list(checks if checks is not None else [[run("python")]])
        self.workflow = workflow
        self.merge = {"merged": True, "sha": MERGED}
        self.asked = []

    def __call__(self, path, method="GET", fields=None):
        self.asked.append((method, path, dict(fields or {})))
        base = f"repos/{gate.REPOSITORY}"
        if method == "PUT":
            if path != f"{base}/pulls/7/merge":
                raise AssertionError(f"the fake does not know this change: {path}")
            return self.merge
        if method != "GET":
            raise AssertionError(f"the script may only read, and merge: {method} {path}")
        if path == f"{base}/pulls/7":
            return self.pull
        if path.startswith(f"{base}/pulls/7/files?per_page=100&page="):
            page = int(path.rsplit("=", 1)[1])
            return self.files[(page - 1) * 100:page * 100]
        if path == f"{base}/contents/.github/workflows/ci-dotnet.yml?ref={SHA}":
            if self.workflow is None:
                raise gate.NotFound(path)
            return {"encoding": "base64", "content": base64.encodebytes(self.workflow.encode("utf-8")).decode("ascii")}
        if path == f"{base}/compare/main...{SHA}":
            behind = self.behind if isinstance(self.behind, int) else (self.behind[0] if len(self.behind) == 1 else self.behind.pop(0))
            return {"behind_by": behind, "ahead_by": 1}
        if path == f"{base}/commits/{SHA}/check-runs?per_page=100&filter=latest":
            runs = self.checks[0] if len(self.checks) == 1 else self.checks.pop(0)
            return {"total_count": len(runs), "check_runs": runs}
        raise AssertionError(f"the fake does not know this read: {path}")

    def merges(self):
        return [call for call in self.asked if call[0] == "PUT"]


def ship(github, tries=5):
    said, slept = [], []
    code = gate.ship(7, "a title (#7)", "A message.", github, said.append, slept.append, tries=tries)
    return code, said, slept


class TheMerge(unittest.TestCase):
    def test_a_green_pull_request_is_squash_merged_at_the_commit_that_was_checked(self):
        github = FakeGitHub()
        code, said, _ = ship(github)
        self.assertEqual(0, code)
        self.assertEqual(
            [("PUT", f"repos/{gate.REPOSITORY}/pulls/7/merge",
              {"merge_method": "squash", "commit_title": "a title (#7)", "commit_message": "A message.", "sha": SHA})],
            github.merges())
        self.assertIn(f"MERGED: pull request 7 as {MERGED}", said)
        self.assertIn("NEEDS: python", said)

    def test_what_the_change_needs_is_read_from_the_workflow_at_the_head_of_the_pull_request(self):
        github = FakeGitHub(files=("src/Gatehouse.Core/Finding.cs",), checks=[GREEN])
        code, said, _ = ship(github)
        self.assertEqual(0, code)
        self.assertIn("NEEDS: dotnet, python", said)
        self.assertIn(("GET", f"repos/{gate.REPOSITORY}/contents/.github/workflows/ci-dotnet.yml?ref={SHA}", {}), github.asked)
        # A filter that names other folders is the one that counts, not the one on this disk.
        github = FakeGitHub(files=("docs/decisions.md",), workflow=CI_DOTNET.replace("- '!docs/**'\n", ""), checks=[[run("python")]])
        code, said, _ = ship(github, tries=2)
        self.assertEqual(1, code)
        self.assertIn("NEEDS: dotnet, python", said)
        self.assertEqual([], github.merges())

    def test_a_branch_from_before_the_filter_needs_both_jobs(self):
        github = FakeGitHub(workflow=None, checks=[[run("python")]])
        code, said, _ = ship(github, tries=2)
        self.assertEqual(1, code)
        self.assertIn("NEEDS: dotnet, python", said)
        self.assertEqual([], github.merges())
        self.assertEqual(0, ship(FakeGitHub(workflow=None, checks=[GREEN]))[0])

    def test_every_page_of_the_files_is_read(self):
        files = [f"docs/{number}.md" for number in range(150)] + ["src/a.cs"]
        github = FakeGitHub(files=files, checks=[GREEN])
        code, said, _ = ship(github)
        self.assertEqual(0, code)
        self.assertIn("NEEDS: dotnet, python", said)
        self.assertEqual(2, len([call for call in github.asked if "/files?" in call[1]]))

    def test_a_file_that_was_renamed_counts_under_both_names(self):
        github = FakeGitHub(checks=[[run("python")]])
        github.files = [{"filename": "docs/now.md", "previous_filename": "src/before.md"}]
        code, said, _ = ship(github, tries=2)
        self.assertEqual(1, code)
        self.assertIn("NEEDS: dotnet, python", said)

    def test_a_branch_behind_main_is_not_merged_and_no_check_is_waited_for(self):
        github = FakeGitHub(behind=1)
        code, said, slept = ship(github)
        self.assertEqual(1, code)
        self.assertEqual([], github.merges())
        self.assertEqual([], slept)
        self.assertTrue(said[-1].startswith("NOT MERGED: The branch is 1 commit(s) behind main."))

    def test_main_that_moves_while_the_checks_run_stops_the_merge(self):
        github = FakeGitHub(files=("src/a.cs",), behind=[0, 0, 1], checks=[[run("python")], [run("python"), run("dotnet", "in_progress")], GREEN])
        code, said, slept = ship(github)
        self.assertEqual(1, code)
        self.assertEqual([], github.merges())
        self.assertEqual(2, len(slept))
        self.assertTrue(said[-1].startswith("NOT MERGED: The branch is 1 commit(s) behind main."))

    def test_the_script_waits_for_the_checks_and_then_merges(self):
        github = FakeGitHub(files=("src/a.cs",), checks=[[], [run("python", "queued"), run("dotnet", "queued")],
                                                         [run("python"), run("dotnet", "in_progress")], GREEN])
        code, said, slept = ship(github)
        self.assertEqual(0, code)
        self.assertEqual(3, len(slept))
        self.assertEqual(1, len(github.merges()))

    def test_a_red_check_is_not_merged(self):
        github = FakeGitHub(files=("src/a.cs",), checks=[[run("python"), run("dotnet", conclusion="failure")]])
        code, said, slept = ship(github)
        self.assertEqual(1, code)
        self.assertEqual([], github.merges())
        self.assertEqual([], slept)
        self.assertEqual("NOT MERGED: A check is not green. dotnet: failure", said[-1])

    def test_checks_that_never_come_are_not_merged(self):
        github = FakeGitHub(files=("src/a.cs",), checks=[[run("python")]])
        code, said, slept = ship(github, tries=4)
        self.assertEqual(1, code)
        self.assertEqual([], github.merges())
        self.assertEqual(4, len(slept))
        self.assertIn("NOT MERGED: The checks did not finish in time. Still waiting for: dotnet", said[-1])

    def test_only_an_open_pull_request_into_main_is_merged(self):
        for change, words in (({"state": "closed"}, "is closed, not open"), ({"draft": True}, "is a draft"),
                              ({"base": {"ref": "another"}}, "goes into another, not into main")):
            github = FakeGitHub()
            github.pull.update(change)
            code, said, _ = ship(github)
            self.assertEqual(1, code, change)
            self.assertEqual([], github.merges())
            self.assertIn(words, said[-1])

    def test_a_merge_github_refuses_is_said_and_is_a_failure(self):
        github = FakeGitHub()
        github.merge = {"merged": False, "message": "Head branch was modified. Review and try the merge again."}
        code, said, _ = ship(github)
        self.assertEqual(1, code)
        self.assertEqual("NOT MERGED: GitHub refused: Head branch was modified. Review and try the merge again.", said[-1])

    def test_the_script_changes_nothing_but_the_merge(self):
        github = FakeGitHub(files=("src/a.cs",), checks=[GREEN])
        ship(github)
        self.assertEqual(["PUT"], [call[0] for call in github.asked if call[0] != "GET"])


class TheCommandLine(unittest.TestCase):
    def test_it_takes_a_number_a_title_and_a_message(self):
        for argv in (["x"], ["x", "7"], ["x", "7", "t"], ["x", "seven", "t", "m"], ["x", "7", "t", "m", "more"]):
            with self.assertRaises(SystemExit) as stopped:
                gate.arguments(argv)
            self.assertIn("usage: merge_when_green.py", str(stopped.exception))
        self.assertEqual((7, "t (#7)", "m"), gate.arguments(["x", "7", "t (#7)", "m"]))

    def test_the_title_names_the_pull_request_and_the_message_has_no_trailer(self):
        with self.assertRaises(SystemExit) as stopped:
            gate.arguments(["x", "7", "a title", "m"])
        self.assertIn("must end with (#7)", str(stopped.exception))
        for message in ("m\n\nCo-Authored-By: Someone <a@b.c>", "m\n\nClaude-Session: https://x", "m\nSigned-off-by: A"):
            with self.assertRaises(SystemExit) as stopped:
                gate.arguments(["x", "7", "t (#7)", message])
            self.assertIn("no trailers", str(stopped.exception))

    def test_claude_md_says_how_a_pull_request_is_merged(self):
        words = (ROOT / "CLAUDE.md").read_text(encoding="utf-8")
        self.assertIn("scripts/merge_when_green.py", words)
        self.assertNotIn("\npython -m unittest discover -s tests/process -v\n```\n\n.NET 10 and Python 3.12. A push to main that touches", words)


if __name__ == "__main__":
    unittest.main()

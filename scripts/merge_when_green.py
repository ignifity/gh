"""Merges a pull request when the checks its change needs are green, and only then.

    python3 scripts/merge_when_green.py <number> "<title> (#<number>)" "<message>"

The repository is private, on a plan that gives it no protected branch, so nothing at GitHub
holds the rule "CI must be green to merge". This script does. Whoever merges with it merges
under four conditions, and it merges under no other:

* The pull request is open, is not a draft, and goes into main.
* The branch is not behind main. GitHub tests a pull request as the merge of its branch into
  main at the time of the run. When main has moved since, the tree that was tested is not
  the tree that would land. So a branch that is behind is refused: bring it up to date, let
  the checks run again, then merge. That is also why there is no second run of CI on main.
* Every check the change needs has run on the head commit and is green. The python job runs
  for every pull request. The dotnet job runs unless every changed file is in a folder that
  job can not see: the script reads that from the path filter of
  .github/workflows/ci-dotnet.yml as it is at the head of the pull request, the way GitHub
  reads it, so the two can not drift apart. A check that ran without being needed counts too.
  A check that is red ends the wait. A check that never comes is not waited out for ever,
  and nothing is merged.
* The merge is a squash merge of the commit that was checked. GitHub refuses it when the
  head has moved in the meantime.

The script reads, and makes that one merge. It holds no token of its own: it calls the
GitHub CLI of whoever runs it.
"""
import base64
import json
import re
import subprocess
import sys
import time

REPOSITORY = "cloudagile-inc/gatehouse"
DOTNET_WORKFLOW = ".github/workflows/ci-dotnet.yml"
# How long the script waits for the checks: this many looks, this many seconds apart.
TRIES, PAUSE = 120, 10
# A trailer is a line such as "Co-Authored-By: ..." or "Claude-Session: ...". Commit messages
# of this repository are plain (CLAUDE.md, rule 4).
TRAILER = re.compile(r"(?m)^[A-Za-z][A-Za-z]*(?:-[A-Za-z]+)+: \S")


class NotFound(Exception):
    """GitHub has no such thing."""


def stop(words):
    raise SystemExit(words)


def paths_of(workflow):
    """The patterns of the path filter of a workflow for pull requests, in their order. A
    workflow without a filter runs for every change, which is the pattern that matches all."""
    block = re.search(r"(?m)^  pull_request:\n((?:    .*\n|\s*\n)*)", workflow)
    inside = block.group(1) if block else ""
    if re.search(r"(?m)^    paths-ignore:", inside):
        stop("The workflow uses paths-ignore, which this script does not read. Write the filter with paths and '!'.")
    listed = re.search(r"(?m)^    paths:\n((?:      .*\n|\s*\n)*)", inside)
    if not listed:
        return ["**"]
    patterns = []
    for line in listed.group(1).splitlines():
        line = line.strip()
        if not line or line.startswith("#"):
            continue
        item = re.fullmatch(r"- (?:'([^']+)'|\"([^\"]+)\"|([^'\"#\s]+))(?:\s+#.*)?", line)
        if not item:
            stop(f"The path filter holds a line this script does not read: {line}")
        patterns.append(next(text for text in item.groups() if text))
    if not patterns:
        stop("The path filter of the workflow is empty.")
    return patterns


def matches(pattern, path):
    """Whether a path matches a pattern, as GitHub reads the two wildcards: * is any run of
    characters without a slash, ** is any run of characters. Nothing else is read."""
    if re.search(r"[?+\[\]{}!\\]", pattern):
        stop(f"The path filter holds a pattern this script does not read: {pattern}")
    parts = re.split(r"(\*\*/|\*\*|\*)", pattern)
    built = "".join(
        "(?:.*/)?" if part == "**/" else ".*" if part == "**" else "[^/]*" if part == "*" else re.escape(part)
        for part in parts)
    return re.fullmatch(built, path) is not None


def included(patterns, path):
    """Whether a path is in a filter: the last pattern that matches it decides, and a pattern
    that starts with ! takes it out."""
    held = False
    for pattern in patterns:
        negative = pattern.startswith("!")
        if matches(pattern[1:] if negative else pattern, path):
            held = not negative
    return held


def expected(files, patterns):
    """The checks a change needs. The python job is for every change. The dotnet job is for a
    change with at least one file in its filter. A change with no file is not taken as one
    that needs nothing."""
    if not files or any(included(patterns, path) for path in files):
        return ("dotnet", "python")
    return ("python",)


def decide(needs, runs, behind):
    """Merge, wait or refuse, and the words for it. Refusing comes first: a branch behind
    main, then a check that is not green. Then waiting, for a check the change needs and for
    any other that still runs."""
    if isinstance(behind, bool) or not isinstance(behind, int) or behind < 0:
        return "refuse", "GitHub did not say how far the branch is behind main."
    if behind:
        return "refuse", (f"The branch is {behind} commit(s) behind main. Bring it up to date and let the checks "
                          "run again: what was tested must be what lands.")
    red = sorted(f"{run.get('name')}: {run.get('conclusion')}" for run in runs
                 if run.get("status") == "completed" and run.get("conclusion") != "success")
    if red:
        return "refuse", "A check is not green. " + ", ".join(red)
    done = {run.get("name") for run in runs}
    waiting = sorted({name for name in needs if name not in done}
                     | {str(run.get("name")) for run in runs if run.get("status") != "completed"})
    if waiting:
        return "wait", "Still waiting for: " + ", ".join(waiting)
    return "merge", "Every check the change needs is green: " + ", ".join(sorted(done))


def changed_files(number, gh):
    """Every file the pull request changes, page by page. A file that was renamed counts
    under both names."""
    files, page = [], 1
    while True:
        held = gh(f"repos/{REPOSITORY}/pulls/{number}/files?per_page=100&page={page}")
        if not isinstance(held, list):
            stop("GitHub did not give the files of the pull request as a list.")
        for one in held:
            files.append(one["filename"])
            if one.get("previous_filename"):
                files.append(one["previous_filename"])
        if len(held) < 100:
            return files
        page += 1


def filter_at(sha, gh):
    """The path filter of the dotnet workflow as it is at a commit. A commit from before the
    workflow had a file of its own ran the dotnet job for every change."""
    try:
        held = gh(f"repos/{REPOSITORY}/contents/{DOTNET_WORKFLOW}?ref={sha}")
    except NotFound:
        return ["**"]
    return paths_of(base64.b64decode(held["content"]).decode("utf-8"))


def ship(number, title, message, gh, say, sleep, tries=TRIES, pause=PAUSE):
    base = f"repos/{REPOSITORY}"
    pull = gh(f"{base}/pulls/{number}")
    if pull.get("state") != "open":
        say(f"NOT MERGED: Pull request {number} is {pull.get('state')}, not open.")
        return 1
    if pull.get("draft"):
        say(f"NOT MERGED: Pull request {number} is a draft.")
        return 1
    if pull["base"]["ref"] != "main":
        say(f"NOT MERGED: Pull request {number} goes into {pull['base']['ref']}, not into main.")
        return 1
    sha = pull["head"]["sha"]
    say(f"HEAD: {sha}")
    needs = expected(changed_files(number, gh), filter_at(sha, gh))
    say("NEEDS: " + ", ".join(needs))
    for attempt in range(tries + 1):
        # Asked at every look: main can move while the checks run.
        behind = gh(f"{base}/compare/main...{sha}").get("behind_by")
        runs = gh(f"{base}/commits/{sha}/check-runs?per_page=100&filter=latest").get("check_runs") or []
        verdict, words = decide(needs, runs, behind)
        if verdict == "merge":
            say(f"CHECKS: {words}")
            break
        if verdict == "refuse":
            say(f"NOT MERGED: {words}")
            return 1
        if attempt == tries:
            say(f"NOT MERGED: The checks did not finish in time. {words}")
            return 1
        sleep(pause)
    answer = gh(f"{base}/pulls/{number}/merge", "PUT",
                {"merge_method": "squash", "commit_title": title, "commit_message": message, "sha": sha})
    if not answer.get("merged"):
        say(f"NOT MERGED: GitHub refused: {answer.get('message')}")
        return 1
    say(f"MERGED: pull request {number} as {answer.get('sha')}")
    return 0


def github(path, method="GET", fields=None):
    """One call of the GitHub CLI, answered as JSON. A merge GitHub refuses is an answer and
    not an error: it says why."""
    command = ["gh", "api", path, "--method", method]
    for name, value in (fields or {}).items():
        command += ["-f", f"{name}={value}"]
    try:
        done = subprocess.run(command, capture_output=True, text=True, timeout=120)
    except (OSError, subprocess.TimeoutExpired) as error:
        stop(f"The GitHub CLI gave no answer ({type(error).__name__}).")
    try:
        held = json.loads(done.stdout) if done.stdout.strip() else None
    except json.JSONDecodeError:
        held = None
    if done.returncode != 0:
        if "HTTP 404" in done.stderr:
            raise NotFound(path)
        if method == "PUT" and isinstance(held, dict) and held.get("message"):
            return {"merged": False, "message": held["message"]}
        lines = [line.strip() for line in done.stderr.splitlines() if line.strip()]
        stop(f"GitHub did not answer {method} {path}: {lines[-1] if lines else 'no words'}")
    return held


def arguments(argv):
    usage = 'usage: merge_when_green.py <number> "<title> (#<number>)" "<message>"'
    if len(argv) != 4 or not argv[1].isdigit():
        stop(usage)
    number, title, message = int(argv[1]), argv[2], argv[3]
    if not title.endswith(f"(#{number})"):
        stop(f"The title of the merge commit must end with (#{number}), so that the log of main names the pull request.")
    if TRAILER.search(message) or TRAILER.search(title):
        stop("Commit messages of this repository are plain, with no trailers (CLAUDE.md, rule 4).")
    return number, title, message


def main(argv):
    number, title, message = arguments(argv)
    return ship(number, title, message, github, lambda words: print(words, flush=True), time.sleep)


if __name__ == "__main__":
    sys.exit(main(sys.argv))

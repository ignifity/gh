"""Adds up the minutes the pipeline used, from the runs of the repository.

    python3 scripts/pipeline_minutes.py 2026-11-01

The repository is private, so GitHub counts the minutes of every job against what the plan
includes in a month, and stops every job when they are used up. GitHub rounds each job up to
a whole minute (GitHub Docs, "Actions runner pricing", read 11 November 2026), and so does
this script. A job that never started, because GitHub refused it, counts for nothing.

The script reads the runs since the date it is given, and the jobs of each run, with the
GitHub CLI of whoever runs it. It prints the minutes by day, in the time of Ottawa, and by
workflow. It changes nothing. What it prints is a count from the repository, not the bill:
the bill is on the billing page of the organization, which only its owner sees.
"""
import json
import math
import subprocess
import sys
from collections import Counter
from concurrent.futures import ThreadPoolExecutor
from datetime import datetime
from zoneinfo import ZoneInfo

REPOSITORY = "cloudagile-inc/gatehouse"
OTTAWA = ZoneInfo("America/Toronto")


def moment(text):
    return datetime.fromisoformat(text.replace("Z", "+00:00"))


def minutes_of(job):
    """The minutes GitHub counts for one job: its time from start to end, rounded up to a
    whole minute, and at least one. A job without a step never got a runner: nothing."""
    if not job.get("steps") or not job.get("started_at") or not job.get("completed_at"):
        return 0
    seconds = (moment(job["completed_at"]) - moment(job["started_at"])).total_seconds()
    return max(1, math.ceil(seconds / 60))


def add_up(runs):
    """The minutes of every job, by day in Ottawa and by workflow. A run is its name, its
    event and its jobs."""
    days, workflows, jobs, total = Counter(), Counter(), 0, 0
    for run in runs:
        for job in run["jobs"]:
            minutes = minutes_of(job)
            if not minutes:
                continue
            jobs += 1
            total += minutes
            days[moment(job["started_at"]).astimezone(OTTAWA).strftime("%Y-%m-%d")] += minutes
            workflows[f"{run['name']} ({run['event']})"] += minutes
    return {"total": total, "jobs": jobs, "days": dict(sorted(days.items())),
            "workflows": dict(sorted(workflows.items(), key=lambda one: (-one[1], one[0])))}


def report(since, runs, say):
    held = add_up(runs)
    say(f"PIPELINE MINUTES since {since}: {held['total']} in {held['jobs']} job(s) of {len(runs)} run(s). "
        "Each job is rounded up to a whole minute, as GitHub counts it.")
    say("BY DAY, in the time of Ottawa:")
    for day, minutes in held["days"].items():
        say(f"  {day} | {minutes}")
    say("BY WORKFLOW:")
    for workflow, minutes in held["workflows"].items():
        say(f"  {workflow} | {minutes}")
    say("This is a count from the runs of the repository, not the bill.")
    return held


def github(path):
    done = subprocess.run(["gh", "api", path], capture_output=True, text=True, timeout=120)
    if done.returncode != 0:
        lines = [line.strip() for line in done.stderr.splitlines() if line.strip()]
        raise SystemExit(f"GitHub did not answer {path}: {lines[-1] if lines else 'no words'}")
    return json.loads(done.stdout)


def read_runs(since, gh):
    """Every run since a date, with its jobs. GitHub gives at most 1,000 runs for one
    question, so a month with more is asked for week by week by whoever needs it."""
    runs, page = [], 1
    while True:
        held = gh(f"repos/{REPOSITORY}/actions/runs?per_page=100&page={page}&created=%3E%3D{since}")
        runs.extend(held["workflow_runs"])
        if len(held["workflow_runs"]) < 100:
            break
        page += 1
    if len(runs) >= 1000:
        raise SystemExit("More than 1,000 runs since that date: GitHub gives no more for one question. Ask for a later date.")

    def with_jobs(run):
        jobs = gh(f"repos/{REPOSITORY}/actions/runs/{run['id']}/jobs?per_page=100&filter=all")["jobs"]
        return {"name": run["name"], "event": run["event"], "jobs": jobs}

    with ThreadPoolExecutor(max_workers=8) as pool:
        return list(pool.map(with_jobs, runs))


def main(argv):
    if len(argv) != 2:
        raise SystemExit("usage: pipeline_minutes.py <first day, as 2026-11-01>")
    try:
        datetime.strptime(argv[1], "%Y-%m-%d")
    except ValueError:
        raise SystemExit("The first day must be written as 2026-11-01.") from None
    report(argv[1], read_runs(argv[1], github), lambda words: print(words, flush=True))
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv))

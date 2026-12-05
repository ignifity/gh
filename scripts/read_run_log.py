#!/usr/bin/env python3
"""Reads the log of a run of the pipeline as text that can be read and pasted. Standard library only.

    python3 scripts/read_run_log.py <run id>                the steps of the run, each with its number of lines
    python3 scripts/read_run_log.py <run id> "<words>"      the lines of each step whose name holds these words
    python3 scripts/read_run_log.py <run id> --all          the lines of every step

The id of a run is the number at the end of its address. The runs a merge started are found
with:

    gh api "repos/cloudagile-inc/gatehouse/actions/runs?per_page=6&head_sha=<commit>" --jq '.workflow_runs[] | [.name, .status, .conclusion, .id] | @tsv'

GitHub gives the log of a run as a zip of text files, one for each step of each job. Each line
begins with the time GitHub wrote it, and a line of Azure can hold the id of a subscription, a
tenant or an identity. This script prints each line without that time, and with every id
replaced by the words (an id): an id is no secret, and still it has no place in a file of the
repository or in a chat. What it prints can go into an evidence file as it is.

For some runs the zip holds no file of a step: only the whole job as one file, <index>_<job>.txt.
Seen on 18 November 2026, runs 44376491646 and 44383932528. Then the script asks GitHub for the
jobs of the run, which name each step with the second it started and the second it ended, and
cuts the file of the job into those steps. A step starts at the first line, after the start of
the step before it, that begins as the runner begins a step of its kind and whose time is in
the seconds of the step: "##[group]Run " for a step of the workflow, "Post job cleanup." for
a step named Post, "Cleaning up orphan processes" for Complete job. The first step starts at
the first line. A line is given to the step it stands in only when its time is in the seconds
of that step. Otherwise it is printed as given to no step, and a step whose start is not found
is said so: the script does not guess. One limit: a step that writes a line that begins with
"##[group]Run " in the very second the next step starts would be cut there. A job that has
the files of its steps is read from them, as before.

It reads with the GitHub CLI of whoever runs it, keeps the zip in memory, writes nothing and
changes nothing. A log is kept by GitHub for a time only: what must last is kept in the
repository, as an evidence file or as a kept run (evaluation/README.md).
"""
from __future__ import annotations

import io
import json
import re
import subprocess
import sys
import zipfile

REPOSITORY = "cloudagile-inc/gatehouse"
AN_ID = re.compile(r"[0-9a-fA-F]{8}-(?:[0-9a-fA-F]{4}-){3}[0-9a-fA-F]{12}")
TIME = re.compile(r"^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}(?:\.\d+)?Z ?")
# A step of a job: the folder is the job, the file is the number of the step and its name.
STEP = re.compile(r"^(?P<job>[^/]+)/(?P<number>\d+)_(?P<name>.+)\.txt$")
# A whole job as one file: it stands in no folder.
JOB = re.compile(r"^\d+_(?P<job>[^/]+)\.txt$")
MOST = 64 * 1024 * 1024
NO_STEP = "given to no step"
NO_START = "no line of the file starts it"


def stop(message):
    raise SystemExit(message)


def ask(run_id, what, run):
    """What GitHub answers about a run: its log or its jobs. None when it refuses, with its last words."""
    done = run(["gh", "api", f"repos/{REPOSITORY}/actions/runs/{run_id}/{what}"], capture_output=True, timeout=300)
    if done.returncode != 0:
        said = (done.stderr or b"").decode("utf-8", "replace").strip().splitlines()
        return None, AN_ID.sub("(an id)", said[-1] if said else "no words")[:300]
    return done.stdout, ""


def fetch(run_id, run=subprocess.run):
    """The zip of the log of a run, as GitHub gives it."""
    data, said = ask(run_id, "logs", run)
    if data is None:
        stop(f"GitHub gave no log for run {run_id}: {said}. "
             "A run that is still going has none yet, and a log is kept for a time only.")
    return data


def jobs_of(run_id, run=subprocess.run):
    """The jobs of a run as GitHub names them, each with its steps and their times."""
    data, said = ask(run_id, "jobs?per_page=100", run)
    if data is None:
        stop(f"GitHub gave no jobs for run {run_id}: {said}. The log holds a job as one file, and its steps are not known without them.")
    try:
        return list(json.loads(data)["jobs"])
    except (ValueError, KeyError, TypeError):
        stop(f"what GitHub gave for the jobs of run {run_id} is not a list of jobs.")


def clean(line):
    """One line of a log: without the mark of the file, without its time, without an id."""
    return AN_ID.sub("(an id)", TIME.sub("", line.lstrip("\ufeff")))


def files_of(data):
    """What the zip holds: the steps that have a file, and the jobs that are one file.

    The steps are (job, number, name, lines), cleaned. A job is its name, the name of its file
    and its lines as GitHub wrote them: the time before a line is what cuts it into steps.
    """
    try:
        archive = zipfile.ZipFile(io.BytesIO(data))
    except zipfile.BadZipFile:
        stop("what GitHub gave is not the zip of a log.")
    steps, whole = [], {}
    with archive:
        for info in archive.infolist():
            if info.is_dir() or info.file_size > MOST:
                continue
            step, job = STEP.match(info.filename), JOB.match(info.filename)
            if step is None and job is None:
                continue
            lines = archive.read(info).decode("utf-8", "replace").splitlines()
            if step is not None:
                steps.append((step["job"], int(step["number"]), step["name"], [clean(line) for line in lines]))
            else:
                whole[job["job"]] = (info.filename, lines)
    return steps, whole


def starts_with(name):
    """How the runner begins the lines of a step of this name."""
    if name == "Complete job":
        return "Cleaning up orphan processes"
    if name.startswith("Post "):
        return "Post job cleanup."
    return "##[group]Run "


def in_the_seconds_of(step, second):
    """Whether a second, as the log writes it, is one in which the step ran. A line with no time is in."""
    return not second or str(step["started_at"])[:19] <= second <= str(step.get("completed_at") or "9")[:19]


def cut(job, raw, steps):
    """The file of a whole job, cut into the steps GitHub names: (job, number, name, lines).

    The lines no step can be given follow the step they stand in, with no name. A step whose
    start is not found has no lines at all: None.
    """
    lines = [line.lstrip("\ufeff") for line in raw]
    seconds, last = [], ""
    for line in lines:
        last = line[:19] if TIME.match(line) else last
        seconds.append(last)
    ran = sorted((step for step in steps if step.get("conclusion") != "skipped" and step.get("started_at")),
                 key=lambda step: step["number"])
    begins, at = [], -1
    for step in ran:
        word = starts_with(str(step["name"]))
        found = 0 if not begins else next(
            (index for index in range(at + 1, len(lines))
             if TIME.sub("", lines[index]).startswith(word) and in_the_seconds_of(step, seconds[index])), None)
        begins.append(found)
        at = at if found is None else found
    ends = [index for index in begins if index is not None][1:] + [len(lines)]
    found = []
    for step, begin in zip(ran, begins):
        if begin is None:
            found.append((job, step["number"], str(step["name"]), None))
            continue
        end = ends.pop(0)
        own = [clean(lines[index]) for index in range(begin, end) if in_the_seconds_of(step, seconds[index])]
        lost = [clean(lines[index]) for index in range(begin, end) if not in_the_seconds_of(step, seconds[index])]
        found.append((job, step["number"], str(step["name"]), own))
        if lost:
            found.append((job, step["number"], None, lost))
    return found


def steps_of(data, jobs=lambda: []):
    """Each step of the run, in the order of the job and of the step, and what to say of a job that is one file."""
    steps, whole = files_of(data)
    steps.sort(key=lambda step: (step[0], step[1]))
    one_file = sorted(job for job in whole if all(step[0] != job for step in steps))
    notes = {}
    named = jobs() if one_file else []
    for job in one_file:
        name, lines = whole[job]
        same = [each for each in named if str(each.get("name", "")).replace("/", "_") == job]
        if len(same) != 1:
            notes[job] = f"{job} | its one file, {name}, was not cut: the jobs of the run name {len(same)} job(s) of that name"
            continue
        notes[job] = f"{job} | the steps of this job were cut from its one file, {name}"
        steps.extend(cut(job, lines, same[0].get("steps") or []))
    steps.sort(key=lambda step: step[0])
    return steps, notes


def title(step):
    job, number, name, lines = step
    if name is None:
        return f"{job} | after the start of step {number} | {NO_STEP}"
    return f"{job} | step {number} | {name}" + (f" | {NO_START}" if lines is None else "")


def main(argv=None, run=subprocess.run, say=print):
    argv = sys.argv[1:] if argv is None else argv
    if not 1 <= len(argv) <= 2 or not argv[0].isdigit():
        stop('usage: read_run_log.py <run id> ["<words of the name of a step>" | --all]')
    steps, notes = steps_of(fetch(argv[0], run), lambda: jobs_of(argv[0], run))
    if not steps:
        stop(f"the log of run {argv[0]} holds no step." + "".join(f" {note}." for note in notes.values()))
    if len(argv) == 1:
        for job in sorted(set(notes) - {step[0] for step in steps}):
            say(notes[job])
        for step in steps:
            if step[0] in notes:
                say(notes.pop(step[0]))
            say(title(step) + ("" if step[3] is None else f" | {len(step[3])} line(s)"))
        return 0
    words = argv[1].lower()
    # The lines no step can be given are printed with the step they stand in.
    names = {(step[0], step[1]): step[2] for step in steps if step[2] is not None}
    chosen = steps if argv[1] == "--all" else [step for step in steps if words in names.get((step[0], step[1]), "").lower()]
    if not chosen:
        stop(f"no step of run {argv[0]} has a name that holds {argv[1]!r}. Run the script with the id alone to see the names.")
    for step in chosen:
        if step[0] in notes:
            say(notes.pop(step[0]))
        say(f"== {title(step)}")
        for line in step[3] or []:
            say(line)
    return 0


if __name__ == "__main__":
    raise SystemExit(main())

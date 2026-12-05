#!/usr/bin/env python3
"""Grades the kept runs again. Standard library only.

  python3 scripts/gatehouse_process/regrade.py
  python3 scripts/gatehouse_process/regrade.py --before <commit, or a folder of files of answers>
  python3 scripts/gatehouse_process/regrade.py keep --log <the log of a read> [--log ...] [--batch <id> ...]

How often a finding is wrong is a number about two things: what the runs answered, and the
answers by clause they are held against (register/expected/by-clause). The answers change
when a person reviews them. The runs must not have to be made again for that, and they cannot
always be read again: a run record may have been deleted, and a log of the pipeline is kept
for a time only. So what each graded run answered is kept in the repository, under
evaluation/runs/, one file a run, in a folder named after its batch.

A kept run is the evidence file of the run with everything taken out that a grade does not
read. What stays: what names the run, which instruments it judged, the requirements it
judged, and the result and the confidence of each finding. No registration, no passage of
one, no explanation.

Without a command the script grades every kept run against the answers of this checkout. It
prints one line for each run, the numbers of each batch with each instrument apart, and one
line for each prompt. Every line says "draft" while a file of answers it rests on is one.
Where the runs of one prompt, or of one run of the pipeline, were judged by more than one
model deployment, each deployment has a line of its own: a number over the runs of two
judges is the error of neither.

With --before it grades the runs a second time, against the answers as they were at a commit
or as they are in a folder, and prints both numbers side by side. Then it names each row
whose answer is not the same, with what that did to the kept findings on it. That is the
step after a review of the answers: the numbers of before and after go into
docs/test-report.md, and tests/process/test_regrade.py holds the report against the files.

"keep" takes the evidence files out of the log of a read (ops/run_evaluation.py prints each
one between EVIDENCE-BEGIN and EVIDENCE-END when the request says evidenceInLog) and keeps
the ones of entries that have answers. The entry of a run is found by the title of its
registration, so a run of a card and a run of an entry kept off the board are kept alike. A
run is kept once: a file that is there is never written over, and when one run of a log
cannot be kept, none is.

It ends with 1 when something is wrong, and it has changed nothing then.
"""
from __future__ import annotations

import argparse
import base64
import json
import re
import subprocess
import sys
import tempfile
import zlib
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))

import grade_by_clause  # noqa: E402

ROOT = Path(__file__).resolve().parents[2]
RUNS = Path("evaluation") / "runs"
ANSWERS = Path("register") / "expected" / "by-clause"
BATCH = re.compile(r"^(ops-\d+\.\d+|local-\d{8}T\d{6}Z)(-\d+)?$")
FILE = re.compile(r"^(?P<entry>[a-z0-9][a-z0-9-]{0,63})-(?P<number>[1-9]\d?)\.json$")
TIME = re.compile(r"^\S+Z ")
BEGIN = re.compile(r"^EVIDENCE-BEGIN (?P<label>\S+) gzip\+base64 (?P<length>\d+)$")
HEAD = ("evaluation", "entry", "runId", "promptVersion", "model", "snapshotId")
LISTS = ("scope", "requirements", "findings")
SCOPE_KEYS = ("instruments", "applies", "judged", "votes")
FINDING_KEYS = ("requirementId", "result", "confidence")
MAX_FILE = 32 * 1024 * 1024  # an evidence file is a few hundred thousand characters


class Problem(Exception):
    """Something that stops the script before it writes."""


# A kept run: what it holds, how it is written, and what is held of one that is read.

def cut(evidence: dict, entry: str) -> dict:
    """What a grade reads of an evidence file, and what names the run. Nothing else."""
    kept = {key: evidence.get(key) for key in HEAD}
    kept["entry"] = entry
    scope = evidence.get("scope")
    # A decision made clause by clause has no votes, and one from before says nothing about
    # "judged": a thing the decision does not say is not kept as an empty word.
    kept["scope"] = None if scope is None else [
        {key: decision[key] for key in SCOPE_KEYS if decision.get(key) is not None} for decision in scope]
    kept["requirements"] = [{"id": requirement.get("id")} for requirement in evidence.get("requirements") or []]
    kept["findings"] = [{key: finding.get(key) for key in FINDING_KEYS} for finding in evidence.get("findings") or []]
    return kept


def text_of(kept: dict) -> str:
    """The file of a kept run: one line for each thing that names it, for each scope decision,
    each requirement and each finding. A change of one of them is one line of a diff."""
    lines = ["{"]
    lines += [f" {json.dumps(key)}: {json.dumps(kept.get(key), ensure_ascii=False)}," for key in HEAD]
    for name in LISTS:
        items, comma = kept.get(name), "" if name == LISTS[-1] else ","
        if not items:
            lines.append(f" {json.dumps(name)}: {'null' if items is None else '[]'}{comma}")
            continue
        lines.append(f" {json.dumps(name)}: [")
        lines += ["  " + json.dumps(item, ensure_ascii=False) + ("" if index == len(items) - 1 else ",")
                  for index, item in enumerate(items)]
        lines.append(" ]" + comma)
    lines.append("}")
    return "\n".join(lines) + "\n"


def check_kept(kept, batch: str, entry: str, number: int, where: str) -> None:
    """Stops on a kept run that is not what cut() makes. A word that is not a result word
    would be counted as a wrong finding, so it is refused here and never graded."""
    if not isinstance(kept, dict):
        raise Problem(f"{where}: a kept run is one object")
    other = sorted(set(kept) - set(HEAD) - set(LISTS))
    if other:
        raise Problem(f"{where}: a kept run holds what a grade reads and nothing else, and this one also holds: {', '.join(other)}")
    missing = [key for key in HEAD + LISTS if key not in kept]
    if missing:
        raise Problem(f"{where}: there is no \"{missing[0]}\"")
    for key in HEAD:
        if not isinstance(kept[key], str) or not kept[key]:
            raise Problem(f"{where}: \"{key}\" must be a text")
    if kept["entry"] != entry:
        raise Problem(f"{where}: the file is named after {entry} and says it is a run of {kept['entry']}")
    if kept["evaluation"].rsplit("/", 2)[0] != batch or kept["evaluation"].rsplit("/", 1)[-1] != str(number):
        raise Problem(f"{where}: the run is {kept['evaluation']}, which is not run {number} of the batch {batch}")

    scope = kept["scope"]
    if scope is not None:
        if not isinstance(scope, list):
            raise Problem(f"{where}: \"scope\" must be a list, or null for a run that made no scope decision")
        for decision in scope:
            if not isinstance(decision, dict) or set(decision) - set(SCOPE_KEYS):
                raise Problem(f"{where}: a scope decision holds only: {', '.join(SCOPE_KEYS)}")
            instruments = decision.get("instruments")
            if not isinstance(instruments, list) or not instruments or not all(isinstance(one, str) and one for one in instruments):
                raise Problem(f"{where}: a scope decision names its instruments")
            if decision.get("applies") not in grade_by_clause.SCOPE_WORDS:
                raise Problem(f"{where}: the scope decision on {', '.join(instruments)} says \"{decision.get('applies')}\", "
                              f"which is not one of: {', '.join(grade_by_clause.SCOPE_WORDS)}")
            if "judged" in decision and not isinstance(decision["judged"], bool):
                raise Problem(f"{where}: \"judged\" of the scope decision on {', '.join(instruments)} must be true or false")
            votes = decision.get("votes", [])
            if not isinstance(votes, list) or not all(isinstance(vote, str) for vote in votes):
                raise Problem(f"{where}: \"votes\" of the scope decision on {', '.join(instruments)} must be a list of words")

    requirements = kept["requirements"]
    if not isinstance(requirements, list) or not all(
            isinstance(one, dict) and set(one) == {"id"} and isinstance(one["id"], str) and one["id"] for one in requirements):
        raise Problem(f"{where}: \"requirements\" must be a list of objects with an \"id\" each and nothing else")

    findings = kept["findings"]
    if not isinstance(findings, list) or not findings:
        raise Problem(f"{where}: a kept run has findings")
    seen = set()
    for finding in findings:
        if not isinstance(finding, dict) or set(finding) != set(FINDING_KEYS):
            raise Problem(f"{where}: a finding holds exactly: {', '.join(FINDING_KEYS)}")
        name = finding["requirementId"]
        if not isinstance(name, str) or not name:
            raise Problem(f"{where}: a finding names its requirement")
        if name in seen:
            raise Problem(f"{where}: two findings on {name}")
        seen.add(name)
        if finding["result"] not in grade_by_clause.RESULT_WORDS:
            raise Problem(f"{where}: the finding on {name} says \"{finding['result']}\", which is not one of the five result words")
        if finding["confidence"] not in grade_by_clause.CONFIDENCE_LEVELS:
            raise Problem(f"{where}: the finding on {name} has the confidence \"{finding['confidence']}\", "
                          f"which is not one of: {', '.join(grade_by_clause.CONFIDENCE_LEVELS)}")


def batch_order(name: str):
    """Batches in the order they were asked for: by the numbers in their names."""
    return (name.split("-")[0], [int(part) for part in re.findall(r"\d+", name)])


def kept_runs(folder: Path) -> list:
    """Every kept run as (batch, entry, number, run), by batch, entry and number."""
    folder = Path(folder)
    if not folder.is_dir():
        raise Problem(f"{folder} is not a folder: there is no kept run")
    batches = sorted(folder.iterdir())
    for one in batches:
        if not one.is_dir() or not BATCH.match(one.name):
            raise Problem(f"{one}: the folder of the kept runs holds one folder for each batch, named after it, and nothing else")
    runs = []
    for batch_folder in sorted(batches, key=lambda one: batch_order(one.name)):
        files = []
        for file in sorted(batch_folder.iterdir()):
            named = FILE.match(file.name)
            if not file.is_file() or not named:
                raise Problem(f"{file}: the folder of a batch holds one file for each run, named <entry>-<number>.json, and nothing else")
            files.append((named.group("entry"), int(named.group("number")), file))
        if not files:
            raise Problem(f"{batch_folder}: the folder holds no run")
        for entry, number, file in sorted(files):
            where = f"{batch_folder.name}/{file.name}"
            try:
                kept = json.loads(file.read_text(encoding="utf-8"))
            except (ValueError, OSError) as error:
                raise Problem(f"{where}: the file cannot be read: {error}") from error
            check_kept(kept, batch_folder.name, entry, number, where)
            runs.append((batch_folder.name, entry, number, kept))
    if not runs:
        raise Problem(f"{folder} holds no kept run")
    return runs


# The answers, of this checkout or as they were.

def answers(folder: Path) -> dict:
    """The answers by clause of a folder, by the name of the entry."""
    folder = Path(folder)
    if not folder.is_dir():
        raise Problem(f"{folder} is not a folder of files of answers")
    truths = {}
    for file in sorted(folder.glob("*.md")):
        try:
            truths[file.stem] = grade_by_clause.load_truth(file)
        except SystemExit as stop:
            raise Problem(str(stop)) from stop
    if not truths:
        raise Problem(f"{folder} holds no file of answers")
    return truths


def git(root: Path, *arguments: str) -> str:
    try:
        done = subprocess.run(["git", "-C", str(root), *arguments], capture_output=True, text=True, encoding="utf-8", check=False)
    except OSError as error:
        raise Problem(f"git cannot be run here ({error}). Give --before a folder of files of answers") from error
    if done.returncode != 0:
        said = (done.stderr or "").strip().splitlines()
        raise Problem("git " + " ".join(arguments[:2]) + ": " + (said[-1] if said else f"ended with {done.returncode}"))
    return done.stdout


def answers_at(commit: str, root: Path, into: Path) -> dict:
    """The answers by clause as they were at a commit. The files are written into a folder
    of their own and read from there, by the same reader as the ones of the checkout."""
    if commit.startswith("-"):
        raise Problem(f"\"{commit}\" is not the name of a commit")
    where = ANSWERS.as_posix() + "/"
    names = [name for name in git(root, "ls-tree", "--name-only", commit, where).splitlines() if name.endswith(".md")]
    if not names:
        raise Problem(f"at {commit} there is no file of answers under {where}")
    for name in names:
        (Path(into) / Path(name).name).write_text(git(root, "show", f"{commit}:{name}"), encoding="utf-8")
    return answers(into)


def status_lines(truths: dict) -> list:
    """Who approved the answers, said once for all the files."""
    approvers, draft = {}, []
    for entry, truth in sorted(truths.items()):
        if truth["approved"]:
            approvers.setdefault(truth["approvedBy"], []).append(entry)
        else:
            draft.append(entry)
    lines = [f"{len(truths)} files of answers: {len(truths) - len(draft)} approved by a person, {len(draft)} draft"]
    lines += [f"  approved by {who}: {len(entries)}" for who, entries in sorted(approvers.items())]
    if draft and len(draft) < len(truths):
        lines.append("  draft: " + ", ".join(draft))
    return lines


# The grade.

def grade_all(runs: list, truths: dict) -> list:
    """Each kept run with its numbers, or with None when its entry has no file of answers."""
    graded = []
    for batch, entry, number, run in runs:
        truth = truths.get(entry)
        numbers = None if truth is None else grade_by_clause.grade(run, truth, say=lambda *_: None)
        graded.append({"batch": batch, "entry": entry, "number": number, "run": run, "numbers": numbers})
    return graded


def asked_together(batch: str) -> str:
    """The run of the pipeline that asked for a batch: a file of up to four batches is one run."""
    return re.sub(r"-\d+$", "", batch)


def groups(graded: list, key) -> list:
    """The graded runs by a key, in the order the key first comes: (key, the numbers of its runs)."""
    found = {}
    for one in graded:
        found.setdefault(key(one), []).append(one)
    return list(found.items())


def judge_of(one) -> str:
    """The model deployment that judged a kept run."""
    return str(one["run"]["model"])


def told_apart(graded: list, key) -> list:
    """The graded runs by a key, as groups() gives them, with one more split. Where the runs
    of one key were judged by more than one model deployment, each deployment is a group of
    its own, named after the key and the deployment. A number over the runs of two judges is
    the error of neither: a test of a second judge is asked for as two batches of one run of
    the pipeline, on one prompt."""
    found = []
    for name, members in groups(graded, key):
        by_judge = groups(members, judge_of)
        if len(by_judge) == 1:
            found.append((name, members))
        else:
            found += [(f"{name}, judged by {judge}", some) for judge, some in by_judge]
    return found


def by_asked(graded: list) -> list:
    """By the run of the pipeline that asked, each judge apart."""
    return told_apart(graded, lambda one: asked_together(one["batch"]))


def by_prompt(graded: list) -> list:
    """By prompt, each judge apart."""
    return told_apart(graded, lambda one: one["run"]["promptVersion"])


def numbers_of(members: list):
    """The numbers of several runs added up, and how many of them have no answers."""
    with_answers = [one["numbers"] for one in members if one["numbers"] is not None]
    return (grade_by_clause.total(with_answers) if with_answers else None), len(members) - len(with_answers)


def line_of(members: list) -> str:
    whole, without = numbers_of(members)
    said = "no file of answers, so nothing to grade" if whole is None else grade_by_clause.one_line(whole)
    return said + (f" | {without} run(s) of an entry without answers left out" if whole is not None and without else "")


def said_of(members: list, key: str) -> str:
    return ", ".join(sorted({one["run"][key] for one in members}))


def report(graded: list, say, detail_of=None) -> None:
    """One line a run, the numbers of each batch, of each run of the pipeline that asked for
    more than one batch, and of each prompt. The last two tell the judges apart."""
    for batch, members in groups(graded, lambda one: one["batch"]):
        say("")
        say(f"{batch} | {said_of(members, 'promptVersion')} | {said_of(members, 'snapshotId')} | {len(members)} runs")
        for one in members:
            say(f"  {one['entry']} run {one['number']} | "
                + ("not graded: no file of answers" if one["numbers"] is None else grade_by_clause.one_line(one["numbers"])))
            if detail_of is not None and one["numbers"] is not None:
                detail_of(one)
        say(f"  all {len(members)} runs | " + line_of(members))
        whole, _ = numbers_of(members)
        if whole is not None:
            for line in grade_by_clause.instrument_lines(whole):
                say("  by instrument | " + line)
            say("  how often each confidence level was right: " + ", ".join(
                f"{level} {right} of {everything} ({grade_by_clause.percent(right, everything)})"
                for level, (right, everything) in whole["byConfidence"].items()))

    say("")
    say("BY THE RUN OF THE PIPELINE THAT ASKED")
    for asked, members in by_asked(graded):
        say(f"{asked} | {said_of(members, 'promptVersion')} | {len(members)} runs | " + line_of(members))
    say("")
    say("BY PROMPT")
    for prompt, members in by_prompt(graded):
        say(f"{prompt} | {len(members)} runs | " + line_of(members))


# Before and after a change of the answers.

def changed_rows(before: dict, after: dict, part: str) -> list:
    """The rows of one part ("rows" or "scope") that are not the same in two sets of answers:
    (entry, name, the row before or None, the row after or None)."""
    changed = []
    for entry in sorted(set(before) | set(after)):
        old = (before.get(entry) or {}).get(part, {})
        new = (after.get(entry) or {}).get(part, {})
        for name in list(old) + [name for name in new if name not in old]:
            one, two = old.get(name), new.get(name)
            if one is None or two is None or one["expected"] != two["expected"] or set(one["accept"]) != set(two["accept"]):
                changed.append((entry, name, one, two))
    return changed


def said_row(row) -> str:
    if row is None:
        return "no row"
    return row["expected"] + (f" (also {', '.join(row['accept'])})" if row["accept"] else "")


def right(row, result) -> bool:
    return row is not None and (result == row["expected"] or result in row["accept"])


def effect(graded: list, entry: str, name: str, old, new) -> str:
    """What a changed row did to the kept findings on it."""
    better = worse = same = 0
    for one in graded:
        if one["entry"] != entry:
            continue
        for finding in one["run"]["findings"]:
            if grade_by_clause.requirement_name(finding["requirementId"]) != name:
                continue
            was, now = right(old, finding["result"]), right(new, finding["result"])
            better += 1 if now and not was else 0
            worse += 1 if was and not now else 0
            same += 1 if was == now else 0
    count = better + worse + same
    if not count:
        return "no kept finding on it"
    if old is None:
        return f"kept findings on it: {count} | not graded before, graded now"
    if new is None:
        return f"kept findings on it: {count} | graded before, not graded now"
    return (f"kept findings on it: {count} | wrong before and right now: {better} | "
            f"right before and wrong now: {worse} | graded as before: {same}")


def compare(graded_before: list, graded_after: list, before: dict, after: dict, named: str, say) -> None:
    say("")
    say("BEFORE AND AFTER")
    say(f"before: the answers of {named}")
    for line in status_lines(before):
        say("  " + line)
    say("after: the answers of this checkout")
    for line in status_lines(after):
        say("  " + line)
    for (asked, old), (_, new) in zip(by_asked(graded_before), by_asked(graded_after)):
        say(f"{asked} | {said_of(new, 'promptVersion')} | {len(new)} runs")
        say("  before | " + line_of(old))
        say("  after  | " + line_of(new))
    for (prompt, old), (_, new) in zip(by_prompt(graded_before), by_prompt(graded_after)):
        say(f"{prompt} | {len(new)} runs")
        say("  before | " + line_of(old))
        say("  after  | " + line_of(new))

    for part, title in (("scope", "SCOPE ROWS"), ("rows", "REQUIREMENT ROWS")):
        rows = changed_rows(before, after, part)
        everything = sum(len(truth[part]) for truth in after.values())
        say("")
        say(f"{title} WHOSE ANSWER IS NOT THE SAME: {len(rows)} of {everything}")
        for entry, name, old, new in rows:
            say(f"  {entry} | {name} | before: {said_row(old)} | after: {said_row(new)}"
                + ("" if part == "scope" else " | " + effect(graded_after, entry, name, old, new)))


# Keeping the runs of a log.

def unpacked(chunks: list, label: str):
    """One evidence file of a log: base64, then gzip, then JSON. A log is read as data: a
    file larger than any evidence file is refused before it is unpacked whole."""
    try:
        packed = base64.b64decode("".join(chunks), validate=True)
        reader = zlib.decompressobj(wbits=31)
        text = reader.decompress(packed, MAX_FILE)
        if reader.unconsumed_tail:
            raise Problem(f"{label}: the evidence file is larger than {MAX_FILE} characters, which no evidence file is")
        evidence = json.loads(text.decode("utf-8"))
    except (zlib.error, ValueError) as error:  # what is no base64, no gzip, no UTF-8 or no JSON
        raise Problem(f"{label}: the evidence file of the log cannot be read: {error}") from error
    if not isinstance(evidence, dict):
        raise Problem(f"{label}: the evidence file of the log is not one object")
    return evidence


def blocks(path: Path) -> list:
    """The evidence files a log holds, each with its label."""
    found, label, length, chunks = [], None, 0, []
    try:
        lines = Path(path).read_text(encoding="utf-8-sig", errors="replace").splitlines()
    except OSError as error:
        raise Problem(f"{path}: the log cannot be read: {error}") from error
    for line in lines:
        text = TIME.sub("", line)
        begin = BEGIN.match(text)
        if begin:
            if label is not None:
                raise Problem(f"{path}: the evidence file {label} begins and does not end")
            label, length, chunks = begin.group("label"), int(begin.group("length")), []
        elif label is not None and text == f"EVIDENCE-END {label}":
            if sum(len(chunk) for chunk in chunks) != length:
                raise Problem(f"{path}: the evidence file {label} has {sum(len(chunk) for chunk in chunks)} characters "
                              f"and the log says {length}: the log is cut or mixed")
            found.append((label, unpacked(chunks, label)))
            label = None
        elif label is not None:
            chunks.append(text)
    if label is not None:
        raise Problem(f"{path}: the evidence file {label} begins and does not end: the log is cut")
    return found


def entries_by_title(root: Path) -> dict:
    """The name of each register entry by its title. A title that two entries share names none."""
    titles, twice = {}, set()
    for file in sorted((Path(root) / "register").glob("*.json")) + sorted((Path(root) / "register" / "off-board").glob("*.json")):
        try:
            title = json.loads(file.read_text(encoding="utf-8")).get("title")
        except (ValueError, OSError, AttributeError) as error:
            raise Problem(f"{file}: the register entry cannot be read: {error}") from error
        if title in titles:
            twice.add(title)
        titles[title] = file.stem
    return {title: stem for title, stem in titles.items() if title not in twice}


def keep(logs: list, root: Path, only, say) -> int:
    """Keeps the runs of the logs. Everything is held first, and nothing is written when one
    run cannot be kept."""
    root = Path(root)
    titles = entries_by_title(root)
    to_write, already, left = {}, set(), []
    for log in logs:
        found = blocks(log)
        if not found:
            raise Problem(f"{log}: the log holds no evidence file. A read prints them when its request says evidenceInLog")
        for label, evidence in found:
            parts = label.rsplit("/", 2)
            if len(parts) != 3 or not BATCH.match(parts[0]) or not re.fullmatch(r"[1-9]\d?", parts[2]):
                raise Problem(f"{log}: \"{label}\" is not the label of a run: <batch>/<card or entry>/<number>")
            batch, _, number = parts
            if only and batch not in only:
                continue
            if evidence.get("evaluation") != label:
                raise Problem(f"{label}: the evidence file says it is the run {evidence.get('evaluation')}")
            title = (evidence.get("registration") or {}).get("title")
            entry = titles.get(title)
            if entry is None:
                raise Problem(f"{label}: the registration is titled \"{title}\", and exactly one register entry must have that title")
            if not (root / ANSWERS / f"{entry}.md").is_file():
                if f"{label} ({entry})" not in left:
                    left.append(f"{label} ({entry})")
                continue
            kept = cut(evidence, entry)
            where = f"{batch}/{entry}-{number}.json"
            check_kept(kept, batch, entry, int(number), where)
            file = root / RUNS / batch / f"{entry}-{number}.json"
            text = text_of(kept)
            if file in to_write:
                if to_write[file] != text:
                    raise Problem(f"{label}: the logs hold this run twice, and not with the same answers")
                continue
            if file.is_file():
                if file.read_text(encoding="utf-8") != text:
                    raise Problem(f"{where} is kept already and the log says something else. A kept run is never written over")
                already.add(file)
                continue
            to_write[file] = text

    for file, text in to_write.items():
        file.parent.mkdir(parents=True, exist_ok=True)
        file.write_text(text, encoding="utf-8")
        say(f"kept {file.relative_to(root).as_posix()}")
    for one in left:
        say(f"not kept: {one} has no file of answers, so there is nothing to grade again")
    say(f"{len(to_write)} run(s) kept, {len(already)} kept already, {len(left)} of entries without answers left out")
    return 0


def main(argv=None, say=print) -> int:
    parser = argparse.ArgumentParser(description="Grades the kept runs again, or keeps the runs of a log.")
    parser.add_argument("command", nargs="?", choices=("grade", "keep"), default="grade")
    parser.add_argument("--root", default=str(ROOT), help="the checkout (default: the one this script is in)")
    parser.add_argument("--before", help="a commit, or a folder of files of answers: grade against these too, and say what changed")
    parser.add_argument("--detail", action="store_true", help="print the whole grade of each run, row by row")
    parser.add_argument("--log", action="append", default=[], help="keep: the log of a read. May be given more than once")
    parser.add_argument("--batch", action="append", default=[], help="keep: only the runs of this batch. May be given more than once")
    arguments = parser.parse_args(argv)
    root = Path(arguments.root)

    try:
        if arguments.command == "keep":
            if not arguments.log:
                raise Problem("keep needs --log <the log of a read>")
            if arguments.before or arguments.detail:
                raise Problem("--before and --detail belong to a grade, not to keep")
            for batch in arguments.batch:
                if not BATCH.match(batch):
                    raise Problem(f"\"{batch}\" is not the name of a batch")
            return keep(arguments.log, root, set(arguments.batch), say)

        if arguments.log or arguments.batch:
            raise Problem("--log and --batch belong to keep")
        runs = kept_runs(root / RUNS)
        after = answers(root / ANSWERS)
        say(f"{len(runs)} kept runs, held against the answers by clause of this checkout")
        for line in status_lines(after):
            say(line)

        def detail_of(one):
            say(f"  GRADE-BEGIN {one['run']['evaluation']}")
            grade_by_clause.grade(one["run"], after[one["entry"]], say=lambda text="": say("    " + text if text else ""))
            say(f"  GRADE-END {one['run']['evaluation']}")

        graded = grade_all(runs, after)
        report(graded, say, detail_of if arguments.detail else None)
        if arguments.before:
            if Path(arguments.before).is_dir():
                before, named = answers(Path(arguments.before)), f"the folder {arguments.before}"
            else:
                with tempfile.TemporaryDirectory() as folder:
                    before, named = answers_at(arguments.before, root, Path(folder)), f"the commit {arguments.before}"
            compare(grade_all(runs, before), graded, before, after, named, say)
        return 0
    except Problem as problem:
        say(f"PROBLEM: {problem}")
        return 1


if __name__ == "__main__":
    raise SystemExit(main())

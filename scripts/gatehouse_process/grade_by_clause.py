#!/usr/bin/env python3
"""Grade one assessment run clause by clause. Standard library only.

  python scripts/gatehouse_process/grade_by_clause.py --evidence run.json --expected register/expected/by-clause/card.md

grade_assessment.py asks one question per instrument: is there at least one finding with the
expected result. That was the right grader while every chunk of an instrument was judged. An
assessment by role judges only the requirements people marked, each one once, so it can be
graded the way a reviewer reads it: requirement by requirement, and scope decision by scope
decision. This grader does that. The other one stays, for its hard rules.

The ground truth file has two tables. Under "## Scope", one row for each instrument that has
scope clauses: does it cover this system (yes, no, unable to determine). Under
"## Requirements", one row for each judged requirement, named as the chunk without its
version: the expected result, the results that are also accepted, and why. A row accepts a
second result only where the registration honestly supports both readings.

What it reports:

  scope       each decision against its row. Two mistakes are told apart because they cost
              differently. "Left out": the instrument covers the system and its requirements
              were not judged, so the reviewer never sees them. "Judged without need": the
              instrument does not cover the system and was judged anyway, which adds findings.
  findings    exact, accepted, wrong; the wrong ones by what was expected and what came;
              the same numbers for each instrument apart, so the error on one instrument,
              such as a framework added beside the five, is a number of its own;
              and how often each confidence level was right (a high must mean something).
  coverage    rows that found no finding, and findings that have no row.

The verdict fails when an instrument that covers the system was left out, when a wrong
result came at high confidence, when a row found no finding for a reason other than scope,
or when more than --max-wrong percent of the graded findings are wrong. Judging an
instrument without need does not fail the run: it is counted and printed.

A scope decision made clause by clause (prompts from assessment-v11 on) says whether the
requirements of its instruments were judged ("judged"). When the registration leaves a
condition open the decision is "unable to determine" and the requirements are judged all the
same. So for such a run an instrument is left out only when its requirements were not judged.
An instrument that covers the system and was judged on an open scope is counted apart
("scope left open, judged"): the scope answer is not the expected one, and nothing is hidden.
A decision from before has no "judged": its requirements were judged only when it is yes.

The first line of the report says whether a person approved the ground truth. A draft is
still graded, and the report says so, so a number is never read for more than it is.
"""
from __future__ import annotations

import argparse
import json
import re
from pathlib import Path

RESULT_WORDS = ("met", "partially met", "not met", "not applicable", "unable to determine")
SCOPE_WORDS = ("yes", "no", "unable to determine")
CONFIDENCE_LEVELS = ("high", "medium", "low")
DEFAULT_MAX_WRONG = 20.0

APPROVED = re.compile(r"^approved by (?P<who>.+?) on (?P<when>.+)$", re.IGNORECASE)


def slug(name: str) -> str:
    """The first part of a requirement id for an instrument name, as the indexer builds it."""
    return re.sub(r"[^a-z0-9]+", "-", name.lower()).strip("-")


def requirement_name(requirement_id: str) -> str:
    """A requirement id without its version: "document/chunk/v2" gives "document/chunk"."""
    head, _, tail = requirement_id.rpartition("/")
    return head if re.fullmatch(r"v\d+", tail) else requirement_id


def _cells(line: str):
    return [cell.strip() for cell in line.strip().strip("|").split("|")]


def _words(cell: str, allowed, where: str):
    """The result words of a cell, separated by commas or semicolons. Empty is no word."""
    words = [word.strip().lower() for word in re.split(r"[;,]", cell) if word.strip()]
    for word in words:
        if word not in allowed:
            raise SystemExit(f"{where}: \"{word}\" is not one of: {', '.join(allowed)}")
    return words


def load_truth(path: Path) -> dict:
    """The ground truth by clause: its status line, the scope rows and the requirement rows."""
    status = None
    section = None
    scope, rows = {}, {}
    for number, line in enumerate(path.read_text(encoding="utf-8").splitlines(), start=1):
        where = f"{path.name} line {number}"
        text = line.strip()
        if text.lower().startswith("status:"):
            status = text.split(":", 1)[1].strip()
            continue
        if text.startswith("## "):
            section = text[3:].strip().lower()
            continue
        if not text.startswith("|") or section not in ("scope", "requirements"):
            continue
        cells = _cells(text)
        if set("".join(cells)) <= set("-: ") or cells[0].lower() in ("instrument", "requirement"):
            continue  # the header and the rule under it

        if section == "scope":
            if len(cells) < 4:
                raise SystemExit(f"{where}: a scope row needs instrument, expected, also accepted and why")
            expected = _words(cells[1], SCOPE_WORDS, where)
            if len(expected) != 1:
                raise SystemExit(f"{where}: a scope row expects exactly one of: {', '.join(SCOPE_WORDS)}")
            if cells[0] in scope:
                raise SystemExit(f"{where}: the instrument {cells[0]} has two scope rows")
            scope[cells[0]] = {"expected": expected[0], "accept": _words(cells[2], SCOPE_WORDS, where), "why": cells[3]}
        else:
            if len(cells) < 5:
                raise SystemExit(f"{where}: a requirement row needs requirement, clause, expected, also accepted and why")
            name = cells[0].strip("`")
            expected = _words(cells[2], RESULT_WORDS, where)
            if len(expected) != 1:
                raise SystemExit(f"{where}: a requirement row expects exactly one of the five finding words")
            if name in rows:
                raise SystemExit(f"{where}: the requirement {name} has two rows")
            rows[name] = {"clause": cells[1], "expected": expected[0], "accept": _words(cells[3], RESULT_WORDS, where), "why": cells[4]}

    if status is None:
        raise SystemExit(f"{path.name}: there is no \"Status:\" line. Write \"Status: draft\" or \"Status: approved by <name> on <date>\"")
    approved = APPROVED.match(status)
    if not approved and not status.lower().startswith("draft"):
        raise SystemExit(f"{path.name}: the status must start with \"draft\" or be \"approved by <name> on <date>\"")
    if not rows:
        raise SystemExit(f"{path.name}: no requirement rows found under \"## Requirements\"")
    return {
        "status": status,
        "approved": bool(approved),
        "approvedBy": approved.group("who") if approved else None,
        "scope": scope,
        "rows": rows,
    }


def was_judged(decision: dict) -> bool:
    """True when the requirements of the decision's instruments were judged. A decision made
    clause by clause says so. One from before was judged only when it is yes."""
    judged = decision.get("judged")
    return judged if isinstance(judged, bool) else decision.get("applies") == "yes"


def percent(part: int, whole: int) -> str:
    return "n/a" if whole == 0 else f"{100.0 * part / whole:.1f}%"


def grade(evidence: dict, truth: dict, say=print, max_wrong: float = DEFAULT_MAX_WRONG) -> dict:
    """Grades one evidence file. Returns the numbers and "passed"."""
    findings = evidence.get("findings") or []
    rows, scope_rows = truth["rows"], truth["scope"]
    failures = []

    say("Ground truth by clause: " + (f"approved by {truth['approvedBy']}" if truth["approved"]
                                      else "DRAFT, not approved by a person"))
    say("  status as written: " + truth["status"])

    # Scope: what the run decided for each instrument, against its row.
    decisions = evidence.get("scope")
    decided = {}
    for decision in decisions or []:
        for instrument in decision.get("instruments") or []:
            decided[instrument] = decision
    scope = {"rows": 0, "right": 0, "accepted": 0, "leftOut": [], "withoutNeed": [], "otherWrong": [], "openJudged": []}
    if decisions is None:
        say("\nScope: this run made no scope decision (a snapshot without roles). The scope rows are not graded.")
    else:
        say("\nScope decisions:")
        for instrument, row in scope_rows.items():
            decision = decided.get(instrument)
            got = decision.get("applies") if decision else None
            scope["rows"] += 1
            votes = decision.get("votes") if decision else None
            said = f"decided {got}" + (f" (votes: {', '.join(votes)})" if votes and len(set(votes)) > 1 else "") if got else "no decision"
            if got == row["expected"]:
                scope["right"] += 1
                say(f"  RIGHT              {instrument}: {said}")
            elif got in row["accept"]:
                scope["accepted"] += 1
                say(f"  ACCEPTED           {instrument}: {said}; expected {row['expected']}")
            elif row["expected"] == "yes" and decision is not None and was_judged(decision):
                scope["openJudged"].append(instrument)
                say(f"  LEFT OPEN, JUDGED  {instrument}: {said}; it covers this system. Its requirements were judged all the same, so nothing is hidden")
            elif row["expected"] == "yes":
                scope["leftOut"].append(instrument)
                say(f"  LEFT OUT           {instrument}: {said}; it covers this system, and its requirements were not judged")
                failures.append(f"FAIL an instrument that covers this system was left out: {instrument} ({said})")
            elif row["expected"] == "no" and decision is not None and was_judged(decision):
                scope["withoutNeed"].append(instrument)
                say(f"  JUDGED WITHOUT NEED {instrument}: {said}; expected {row['expected']}. Its findings are extra, not wrong rows")
            elif decision is not None and was_judged(decision):
                scope["otherWrong"].append(instrument)
                say(f"  WRONG              {instrument}: {said}; expected {row['expected']}. Judged either way")
            else:
                scope["otherWrong"].append(instrument)
                say(f"  WRONG              {instrument}: {said}; expected {row['expected']}. Not judged either way")
        for instrument in sorted(set(decided) - set(scope_rows)):
            say(f"  NO ROW             {instrument}: decided {decided[instrument].get('applies')}; the ground truth has no scope row for it")

    not_judged = {slug(instrument) for instrument, decision in decided.items() if not was_judged(decision)}
    expected_out = {slug(instrument) for instrument, row in scope_rows.items() if row["expected"] != "yes"}
    # The requirements the run judged, when the evidence file lists them. A finding on a chunk
    # that is not among them is the one finding of a scope decision: on the clause that left an
    # instrument out, or on the condition the registration leaves open.
    judged_ids = {requirement.get("id") for requirement in evidence.get("requirements") or []}

    # Findings against their rows.
    exact = accepted = 0
    wrong, wrong_high, no_row, scope_findings, extra = [], [], [], 0, 0
    by_confidence = {level: [0, 0] for level in CONFIDENCE_LEVELS}  # right, all
    by_instrument = {}  # the first part of the requirement id: graded, exact, accepted, wrong
    seen = set()
    for finding in findings:
        name = requirement_name(finding.get("requirementId", ""))
        document = name.split("/")[0]
        row = rows.get(name)
        if row is None:
            if document in not_judged or (judged_ids and finding.get("requirementId") not in judged_ids):
                scope_findings += 1       # the one finding of a scope decision that is not yes
            elif document in expected_out:
                extra += 1                # a requirement of an instrument judged without need
            else:
                no_row.append(finding.get("requirementId", "?"))
            continue
        seen.add(name)
        got = finding.get("result")
        confidence = finding.get("confidence")
        right = got == row["expected"] or got in row["accept"]
        if confidence in by_confidence:
            by_confidence[confidence][1] += 1
            by_confidence[confidence][0] += 1 if right else 0
        of_instrument = by_instrument.setdefault(document, [0, 0, 0, 0])
        of_instrument[0] += 1
        if got == row["expected"]:
            exact += 1
            of_instrument[1] += 1
        elif right:
            accepted += 1
            of_instrument[2] += 1
        else:
            wrong.append((name, row, finding))
            of_instrument[3] += 1
            if confidence == "high":
                wrong_high.append((name, row, finding))

    graded = exact + accepted + len(wrong)
    hidden = [name for name in rows if name not in seen and name.split("/")[0] in not_judged]
    missing = [name for name in rows if name not in seen and name.split("/")[0] not in not_judged]

    say(f"\nFindings graded: {graded} of {len(rows)} rows")
    say(f"  exact {exact} ({percent(exact, graded)}), accepted as the second reading {accepted} ({percent(accepted, graded)}), "
        f"wrong {len(wrong)} ({percent(len(wrong), graded)})")
    if wrong:
        pairs = {}
        for _, row, finding in wrong:
            key = (row["expected"], finding.get("result"))
            pairs[key] = pairs.get(key, 0) + 1
        say("  wrong, expected -> came: " + ", ".join(
            f"{expected} -> {came}: {count}" for (expected, came), count in sorted(pairs.items(), key=lambda item: -item[1])))
        for name, row, finding in wrong:
            say(f"    {name}: expected {row['expected']}"
                + (f" (or {', '.join(row['accept'])})" if row["accept"] else "")
                + f", came {finding.get('result')} at {finding.get('confidence')} confidence")

    by_instrument = {document: tuple(counts) for document, counts in by_instrument.items()}
    if by_instrument:
        say("\nBy instrument:")
        for line in instrument_lines({"byInstrument": by_instrument}):
            say("  " + line)

    say("\nHow often each confidence level was right:")
    for level in CONFIDENCE_LEVELS:
        right, everything = by_confidence[level]
        say(f"  {level}: {right} of {everything} ({percent(right, everything)})")

    say("\nCoverage:")
    say(f"  rows not judged because a scope decision left the instrument out: {len(hidden)}")
    say(f"  rows that found no finding for another reason: {len(missing)}" + ("" if not missing else ": " + ", ".join(missing[:10])
        + ("" if len(missing) <= 10 else f" and {len(missing) - 10} more")))
    say(f"  findings of an instrument judged without need: {extra}")
    say(f"  scope findings (one for each instrument left out, or judged on a scope left open): {scope_findings}")
    say(f"  findings with no row: {len(no_row)}" + ("" if not no_row else ": " + ", ".join(no_row[:10])
        + ("" if len(no_row) <= 10 else f" and {len(no_row) - 10} more")))

    for name, row, finding in wrong_high:
        failures.append(f"FAIL wrong result at high confidence: {name} expected {row['expected']}, came {finding.get('result')}")
    if missing:
        failures.append(f"FAIL {len(missing)} row(s) of the ground truth found no finding, and no scope decision explains it")
    if graded and 100.0 * len(wrong) / graded > max_wrong:
        failures.append(f"FAIL {len(wrong)} of {graded} graded findings are wrong ({percent(len(wrong), graded)}), "
                        f"above the limit of {max_wrong:g} percent")
    if not graded and not failures:
        failures.append("FAIL no finding could be graded against a row")

    say("")
    for failure in failures:
        say(failure)
    passed = not failures
    say("VERDICT BY CLAUSE: " + ("PASS" if passed else "FAIL"))
    return {
        "passed": passed,
        "approved": truth["approved"],
        "graded": graded,
        "exact": exact,
        "accepted": accepted,
        "wrong": len(wrong),
        "wrongHigh": len(wrong_high),
        "hidden": len(hidden),
        "missing": len(missing),
        "extra": extra,
        "scopeRows": scope["rows"],
        "scopeRight": scope["right"] + scope["accepted"],
        "leftOut": len(scope["leftOut"]),
        "withoutNeed": len(scope["withoutNeed"]),
        "openJudged": len(scope["openJudged"]),
        "byConfidence": {level: tuple(counts) for level, counts in by_confidence.items()},
        "byInstrument": by_instrument,
    }


TOTAL_KEYS = ("graded", "exact", "accepted", "wrong", "wrongHigh", "hidden", "missing", "extra",
              "scopeRows", "scopeRight", "leftOut", "withoutNeed", "openJudged")


def total(results) -> dict:
    """The numbers of several runs added up, for one line about a whole batch."""
    results = list(results)
    summed = {key: sum(result[key] for result in results) for key in TOTAL_KEYS}
    summed["runs"] = len(results)
    summed["approved"] = bool(results) and all(result["approved"] for result in results)
    summed["byConfidence"] = {
        level: (sum(result["byConfidence"][level][0] for result in results),
                sum(result["byConfidence"][level][1] for result in results))
        for level in CONFIDENCE_LEVELS}
    # Numbers that were made before the instruments were told apart have no such part.
    by_instrument = {}
    for result in results:
        for document, counts in (result.get("byInstrument") or {}).items():
            so_far = by_instrument.get(document, (0, 0, 0, 0))
            by_instrument[document] = tuple(one + two for one, two in zip(so_far, counts))
    summed["byInstrument"] = by_instrument
    return summed


def instrument_lines(numbers: dict) -> list:
    """One line for each instrument that has a graded finding, in the order of the names: how
    many of its findings were graded, and how many of them were exact, accepted and wrong. An
    instrument is named by the first part of its requirement ids."""
    return [f"{document}: graded {graded}, exact {exact}, accepted {accepted}, wrong {wrong} ({percent(wrong, graded)})"
            for document, (graded, exact, accepted, wrong) in sorted((numbers.get("byInstrument") or {}).items())]


def one_line(numbers: dict) -> str:
    """The numbers of one run, or of a batch, on one line."""
    return (f"graded {numbers['graded']}: exact {numbers['exact']} ({percent(numbers['exact'], numbers['graded'])}), "
            f"accepted {numbers['accepted']}, wrong {numbers['wrong']} ({percent(numbers['wrong'], numbers['graded'])}), "
            f"wrong at high confidence {numbers['wrongHigh']} | scope right {numbers['scopeRight']} of {numbers['scopeRows']}, "
            f"left out {numbers['leftOut']}, judged without need {numbers['withoutNeed']}"
            + (f", left open and judged {numbers['openJudged']}" if numbers.get("openJudged") else "")
            + ("" if numbers["approved"] else " | ground truth: draft"))


def main(argv=None) -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("--evidence", required=True, help="the findings JSON from the evidence container")
    parser.add_argument("--expected", required=True, help="the ground truth by clause, register/expected/by-clause/<name>.md")
    parser.add_argument("--max-wrong", type=float, default=DEFAULT_MAX_WRONG,
                        help="the verdict fails above this percent of wrong findings (default 20)")
    arguments = parser.parse_args(argv)

    evidence = json.loads(Path(arguments.evidence).read_text(encoding="utf-8"))
    truth = load_truth(Path(arguments.expected))
    return 0 if grade(evidence, truth, max_wrong=arguments.max_wrong)["passed"] else 1


if __name__ == "__main__":
    raise SystemExit(main())

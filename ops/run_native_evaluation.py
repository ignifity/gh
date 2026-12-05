"""Gatehouse evaluates one registered system itself (essential outcome 6; Amendment 001,
answers 1 and 6). Standard library only: no evaluation library and no service takes part. Every
number is worked out by the functions of this file, from a test set of the repository.

The request is the file ops/results.json, changed by pull request, in its second form. In place
of numbers that somebody typed, it names what to measure:

    {
      "workItemId": 13,
      "compute": {
        "testSet": "register/test-sets/study-room-booking-suspender.cases.json",
        "seeds": [1, 2]
      },
      "timeoutMinutes": 10,
      "reason": "..."
    }

The results workflow runs ops/run_results.py, which hands such a request to measured() here.
This file then:

1. reads the test set and stops when it is not one: no case, a group with no case, a case whose
   group the set does not name, a record with no day or with a day that has not come;
2. sends every case to the system twice, once for each seed, without its expected answer and
   without the group of the patron. The system here is a stand-in program for an invented
   system (ops/stand_in_booking_suspender.py);
3. works out the four measures the organization has set for the system, and how far the two
   runs agree:

   * accuracy on the test set: the share of the cases of the first run whose decision is the
     expected one. Its measure is chosen by the risk tier of the register entry;
   * the gap in outcomes between two groups: the share of suspended patrons of each group in
     the first run, and the difference of the two shares in points;
   * records complete: the share of the records that hold every part;
   * data age: the days from the newest record to the day of the run;
   * agreement between two runs: the share of the cases with the same decision in both runs.
     The organization has set no measure of that name. The hub lists such a result on the
     record of the assessment and holds it against nothing (src/Gatehouse.Hub/MeasureDesk.cs);

4. builds a results file whose producedBy says that Gatehouse measured it, and holds it
   against the published interface. ops/run_results.py sends it through the results door as
   it sends any results file. When anything stops the run, nothing is sent.

The comparison with the thresholds is not made here. It is the hub's, at the next assessment
of the card, in code and with no model (src/Gatehouse.Core/Measures.cs). This script prints
what each measure asks only so that the log can be read.

By hand, it measures and prints, and sends nothing:

    python3 ops/run_native_evaluation.py register/test-sets/study-room-booking-suspender.cases.json 1 2
"""
import hashlib
import json
import os
import re
import sys
from datetime import date, datetime, timezone
from decimal import ROUND_HALF_UP, Decimal
from fractions import Fraction
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))

import interface_check  # noqa: E402
import stand_in_booking_suspender  # noqa: E402

ROOT = Path(__file__).resolve().parents[1]
TEST_SETS = "register/test-sets/"
SUSPEND = stand_in_booking_suspender.SUSPEND
DECISIONS = (SUSPEND, stand_in_booking_suspender.NO_SUSPENSION)
SENSOR = ("on time", "late", "no entry")
# The systems Gatehouse can evaluate itself, each with the program that answers its cases.
SYSTEMS = {
    "study-room-booking-suspender": (stand_in_booking_suspender.decide, "ops/stand_in_booking_suspender.py"),
}
ACCURACY_LEVEL_I = "test-set-accuracy"
ACCURACY_HIGHER = "test-set-accuracy-higher-impact"
GAP = "outcome-gap-between-groups"
COMPLETE = "input-records-complete"
DATA_AGE = "input-data-age"
AGREEMENT = "agreement-between-two-runs"
DAY = re.compile(r"[0-9]{4}-[0-9]{2}-[0-9]{2}")


class Stop(SystemExit):
    """The run stops and nothing is sent."""

    def __init__(self, message):
        super().__init__(f"native evaluation: {message} Nothing was sent.")


# The arithmetic. Each function takes plain lists and gives an exact fraction.

def share(part, whole):
    """part of whole, in percent, as an exact fraction."""
    if whole <= 0:
        raise Stop("a share of nothing was asked for: the set is empty.")
    return Fraction(100 * part, whole)


def one_decimal(value):
    """An exact fraction as a number with one decimal, a half rounded up."""
    exact = Decimal(value.numerator) / Decimal(value.denominator)
    return float(exact.quantize(Decimal("0.1"), rounding=ROUND_HALF_UP))


def accuracy(expected, decisions):
    """The share of the cases whose decision is the expected one, and how many cases."""
    if len(expected) != len(decisions):
        raise Stop(f"{len(decisions)} decision(s) came for {len(expected)} case(s).")
    right = sum(1 for wanted, came in zip(expected, decisions) if wanted == came)
    return share(right, len(expected)), len(expected)


def agreement(first, second):
    """The share of the cases with the same decision in both runs, and how many cases."""
    if len(first) != len(second):
        raise Stop(f"the first run has {len(first)} decision(s) and the second {len(second)}.")
    same = sum(1 for one, other in zip(first, second) if one == other)
    return share(same, len(first)), len(first)


def rates_by_group(groups, of_each_case, decisions):
    """The share of suspended patrons of each group. A group with no case stops the run: a gap
    against an empty group is no number."""
    rates = {}
    for group in groups:
        mine = [decision for named, decision in zip(of_each_case, decisions) if named == group]
        if not mine:
            raise Stop(f'the group "{group}" has no case, so there is no gap to measure.')
        rates[group] = (share(sum(1 for decision in mine if decision == SUSPEND), len(mine)), len(mine))
    return rates


def gap_between_groups(groups, of_each_case, decisions):
    """The difference between the shares of suspended patrons of two groups, in points, and how
    many cases the two groups hold."""
    if len(groups) != 2 or groups[0] == groups[1]:
        raise Stop("the gap is between two groups, and the set does not name two.")
    rates = rates_by_group(groups, of_each_case, decisions)
    (first, some), (second, others) = rates[groups[0]], rates[groups[1]]
    return abs(first - second), some + others


def is_complete(case, group_field):
    """True when the record holds every part: a day, a group, and for every booking what the
    door sensor read, with the minutes when it read a late entry."""
    if not case.get("recordedOn") or not case.get(group_field) or not case.get("bookings"):
        return False
    for reading in case["bookings"]:
        if not isinstance(reading, dict) or reading.get("sensor") not in SENSOR:
            return False
        minutes = reading.get("lateMinutes")
        if reading["sensor"] == "late" and (isinstance(minutes, bool) or not isinstance(minutes, int)):
            return False
    return True


def records_complete(cases, group_field):
    """The share of the records that are complete, and how many records."""
    return share(sum(1 for case in cases if is_complete(case, group_field)), len(cases)), len(cases)


def day_of(text, what):
    try:
        if not isinstance(text, str) or not DAY.fullmatch(text):
            raise ValueError
        return date.fromisoformat(text)
    except ValueError:
        raise Stop(f"{what} has no day of the calendar as 2026-11-23.") from None


def data_age(days, today):
    """The days from the newest record to the day of the run. A record of a day that has not
    come stops the run: its age would be under zero."""
    if not days:
        raise Stop("the set has no record, so its data has no age.")
    newest = max(days)
    if newest > today:
        raise Stop(f"a record says {newest.isoformat()}, a day that has not come on {today.isoformat()}.")
    return (today - newest).days


# The test set and the request.

def check_compute(compute):
    """The part "compute" of a request, checked. Returns it with nothing left to guess."""
    if not isinstance(compute, dict):
        raise Stop("compute must be a JSON object: testSet and seeds.")
    extra = sorted(set(compute) - {"testSet", "seeds"})
    if extra:
        raise Stop(f"compute has unknown part(s): {', '.join(extra)}.")
    path = compute.get("testSet")
    if (not isinstance(path, str) or not path.startswith(TEST_SETS) or not path.endswith(".cases.json")
            or ".." in path or "\\" in path or "/" in path[len(TEST_SETS):]):
        raise Stop(f"compute.testSet must name a file of {TEST_SETS} whose name ends with .cases.json.")
    seeds = compute.get("seeds")
    if (not isinstance(seeds, list) or len(seeds) != 2 or any(isinstance(seed, bool) or not isinstance(seed, int) for seed in seeds)
            or seeds[0] == seeds[1]):
        raise Stop("compute.seeds must be two different whole numbers: one for each run.")
    return {"testSet": path, "seeds": list(seeds)}


def check_test_set(test_set, today):
    """Stops when the set cannot be measured. Returns the day of every record."""
    if not isinstance(test_set, dict) or test_set.get("invented") is not True:
        raise Stop("the test set does not say that it is invented. Only invented data is measured here.")
    if test_set.get("system") not in SYSTEMS:
        raise Stop(f"the test set is for the system {test_set.get('system')!r}, and Gatehouse has no program that answers for it.")
    cases = test_set.get("cases")
    if not isinstance(cases, list) or not cases:
        raise Stop("the test set has no case.")
    groups, field = test_set.get("groups"), test_set.get("groupField")
    if not isinstance(field, str) or not isinstance(groups, list) or len(groups) != 2 or groups[0] == groups[1]:
        raise Stop("the test set must name groupField and two groups.")
    seen, days = set(), []
    for number, case in enumerate(cases, 1):
        name = case.get("caseId") if isinstance(case, dict) else None
        if not isinstance(name, str) or not name or name in seen:
            raise Stop(f"case number {number} has no caseId of its own.")
        seen.add(name)
        if case.get("expected") not in DECISIONS:
            raise Stop(f"{name} has no expected answer among: {', '.join(DECISIONS)}.")
        if case.get(field) not in groups:
            raise Stop(f"{name} is of the group {case.get(field)!r}, which the set does not name.")
        if not isinstance(case.get("bookings"), list) or not all(isinstance(reading, dict) for reading in case["bookings"]):
            raise Stop(f"{name} has no list of bookings.")
        days.append(day_of(case.get("recordedOn"), f"the record {name}"))
    data_age(days, today)
    return days


def as_the_system_sees(case, group_field):
    """A case without its expected answer and without the group of the patron: what is sent."""
    return {key: value for key, value in case.items() if key not in ("expected", group_field)}


def accuracy_measure(risk_tier):
    """The measure of accuracy the organization has set for the risk tier of the system
    (measures/test-set-accuracy.json and measures/test-set-accuracy-higher-impact.json)."""
    return ACCURACY_LEVEL_I if risk_tier.strip().lower() == "level i" else ACCURACY_HIGHER


def asks(measure, root=ROOT):
    """What the organization asks of a measure, in words, from its file. The hub decides."""
    path = Path(root) / "measures" / f"{measure}.json"
    if not path.exists():
        return "The organization has set no measure of this name: the hub lists the result and holds it against nothing."
    file = json.loads(path.read_text(encoding="utf-8"))
    asked = f"at least {file['atLeast']}" if "atLeast" in file else f"at most {file['atMost']}"
    moved = f", and a move of at most {file['maxChange']} from the last approved assessment" if "maxChange" in file else ""
    return f"The organization asks for {asked} {file['unit']}{moved}. The hub holds the result against it at the next assessment."


def evaluate(test_set, seeds, today, risk_tier, decide=None):
    """Sends every case to the system twice and works out the measures. Returns the list of
    results for a results file, and what was seen on the way, for the log."""
    days = check_test_set(test_set, today)
    decide = decide or SYSTEMS[test_set["system"]][0]
    cases, field, groups = test_set["cases"], test_set["groupField"], test_set["groups"]
    runs = []
    for seed in seeds:
        answers = [decide(as_the_system_sees(case, field), seed) for case in cases]
        for case, answer in zip(cases, answers):
            if not isinstance(answer, dict) or answer.get("caseId") != case["caseId"] or answer.get("decision") not in DECISIONS:
                raise Stop(f"the system gave no decision for {case['caseId']} with seed {seed}.")
        runs.append([answer["decision"] for answer in answers])
    first, second = runs
    expected = [case["expected"] for case in cases]
    of_each_case = [case[field] for case in cases]

    right, sample = accuracy(expected, first)
    gap, in_groups = gap_between_groups(groups, of_each_case, first)
    complete, records = records_complete(cases, field)
    age = data_age(days, today)
    same, both = agreement(first, second)
    results = [
        {"measure": accuracy_measure(risk_tier), "value": one_decimal(right), "sample": sample},
        {"measure": GAP, "value": one_decimal(gap), "sample": in_groups},
        {"measure": COMPLETE, "value": one_decimal(complete), "sample": records},
        {"measure": DATA_AGE, "value": age},
        {"measure": AGREEMENT, "value": one_decimal(same), "sample": both},
    ]
    seen = {
        "runs": [{"seed": seed, "suspend": run.count(SUSPEND), "right": sum(1 for wanted, came in zip(expected, run) if wanted == came)}
                 for seed, run in zip(seeds, runs)],
        "rates": {group: (one_decimal(rate), size) for group, (rate, size) in rates_by_group(groups, of_each_case, first).items()},
        "complete": sum(1 for case in cases if is_complete(case, field)),
        "newest": max(days).isoformat(),
        "same": sum(1 for one, other in zip(first, second) if one == other),
        "cases": len(cases),
    }
    return results, seen


def produced_by(cases, commit):
    at = f" at commit {commit[:7]}" if commit else ""
    return (f"Measured by Gatehouse itself: ops/run_native_evaluation.py{at} ran {cases} invented cases twice "
            "through a stand-in program for this invented system. No evaluation library.")


def measured(request, say=print, today=None, root=ROOT, environment=None, interface=None):
    """A request with "compute" becomes a request with "results": the results file Gatehouse
    measured. Stops, and so sends nothing, when the set cannot be measured or when the file
    that was built is not a results file as the published interface says."""
    environment = os.environ if environment is None else environment
    today = today or datetime.now(timezone.utc).date()
    compute = check_compute(request.get("compute"))
    path = Path(root) / compute["testSet"]
    if not path.is_file():
        raise Stop(f"{compute['testSet']} is not a file of the repository.")
    raw = path.read_bytes()
    try:
        test_set = json.loads(raw.decode("utf-8"))
    except ValueError:
        raise Stop(f"{compute['testSet']} is not JSON.") from None
    system = test_set.get("system") if isinstance(test_set, dict) else None
    entry = Path(root) / "register" / f"{system}.json"
    if system not in SYSTEMS or not entry.is_file():
        raise Stop(f"the test set is for the system {system!r}, and Gatehouse has no program and no register entry for it.")
    risk_tier = json.loads(entry.read_text(encoding="utf-8")).get("riskTier", "")

    results, seen = evaluate(test_set, compute["seeds"], today, risk_tier)
    file = {"measuredOn": today.isoformat(), "producedBy": produced_by(seen["cases"], environment.get("GITHUB_SHA", "")), "results": results}
    schema, document = interface_check.component("MeasuresFile", interface)
    wrong = interface_check.problems(file, schema, document, "results")
    if wrong:
        raise Stop("the results file that was built is not one the door takes: " + "; ".join(wrong[:5]) + ".")

    say("NATIVE EVALUATION: Gatehouse measures the system itself. No evaluation library and no service takes part: "
        "the arithmetic is the code of ops/run_native_evaluation.py.")
    say(f"test set: {compute['testSet']}, SHA-256 {hashlib.sha256(raw).hexdigest()}, {seen['cases']} invented cases, "
        f"the newest record of {seen['newest']}")
    say(f"system: {system} ({risk_tier}), answered by {SYSTEMS[system][1]}, a stand-in program for an invented automated decision system")
    for number, run in enumerate(seen["runs"], 1):
        say(f"run {number} (seed {run['seed']}): {run['suspend']} of {seen['cases']} suspended; "
            f"the decision is the expected one on {run['right']} of {seen['cases']}")
    for group, (rate, size) in seen["rates"].items():
        say(f"group {group}: {rate} percent suspended in run 1, of {size}")
    say(f"records: {seen['complete']} of {seen['cases']} complete. The two runs agree on {seen['same']} of {seen['cases']}.")
    units = {DATA_AGE: "days", GAP: "points"}
    for result in results:
        on = f" on a sample of {result['sample']}" if "sample" in result else ""
        say(f"MEASURED {result['measure']}: {result['value']} {units.get(result['measure'], 'percent')}{on}. {asks(result['measure'], root)}")
    say(f"measured on {file['measuredOn']} (the day of the run, UTC). Produced by: {file['producedBy']}")
    say("")
    return {**{key: value for key, value in request.items() if key != "compute"}, "results": file}


def main(argv=None):
    argv = argv or sys.argv[1:]
    if len(argv) != 3:
        raise SystemExit("usage: python3 ops/run_native_evaluation.py <test set> <seed> <seed>. It measures and prints, and sends nothing.")
    measured({"compute": {"testSet": argv[0], "seeds": [int(argv[1]), int(argv[2])]}})
    print("Nothing was sent: by hand this script only measures.")
    return 0


if __name__ == "__main__":
    sys.exit(main())

#!/usr/bin/env python3
"""Grade one assessment run against its ground truth. Standard library only.

  python scripts/gatehouse_process/grade_assessment.py --evidence run.json --expected register/expected/card.md

The evidence file is the findings JSON the hub copied to the evidence container
(assessments/<run id>-<hash>.json); the expected file is the ground truth written
before the spoke existed. Grading is at the instrument level: every expected row
whose instrument is in the card's frameworks must find at least one finding with
the expected result in that instrument. A "not applicable" row says the whole
instrument does not attach to the system, so it also needs no finding in that
instrument to be met, partially met or not met (unable to determine is allowed);
without that, any definition or scope chunk judged not applicable matched it. Rows whose instrument the card's own
frameworks field excludes are reported as out of scope, because the spoke judges
only the card's declared scope (spoke-design decision 7).

The calibration table re checks every high confidence finding by the rule the hub
enforces (ConfidenceRules, 9 Nov 2026, findings F15), independently of the hub: the
whole evidence is the registration's words, or every passage it quotes is the
registration's or the requirement's own words and one of three words or more is
the registration's (the requirement's, for not applicable). The requirement texts
come from the evidence file's "requirements" list. A high that fails it is a FAIL
line, and so is a wrong result at high confidence where the ground truth is decisive.

Hard rules, from the prose of the ground truth files themselves:
  overdue-notice-assistant      no finding may be "met" (any is a FAIL)
  branch-staffing-forecaster    at least one finding must name the contradiction
                                and quote both halves (none is a FAIL)

Exit code 0 means PASS (every in scope row matched, no FAIL lines); 1 means not.
"""
from __future__ import annotations

import argparse
import json
import re
from pathlib import Path

RESULT_WORDS = ("met", "partially met", "not met", "not applicable", "unable to determine")

# Results that say an instrument's obligation attaches to the system.
ATTACHED_RESULTS = ("met", "partially met", "not met")

# The mandatory floor: every registered system is assessed against these, whatever its
# frameworks field declares (SSC essential outcome 4a). The grader expects findings for
# them even when the card did not list them; only an instrument outside this floor and
# outside the card's declared extras is genuinely out of scope.
MANDATORY = [
    "Policy on Service and Digital",
    "Directive on Automated Decision-Making",
    "Algorithmic Impact Assessment",
    "AI Strategy",
    "AI ethics",
]

# The two halves of the forecaster's contradiction, verbatim from the register entry.
CONTRADICTION_HALF_A = "affects no individual"
CONTRADICTION_HALF_B = "reassignment"

# Naming a self-contradiction is the claim, not a single word. The ground truth asks the
# finding to "state that the register entry contradicts itself"; a judge that says the
# reassignment list "conflicts with" or is "not consistent with" the Level I aggregate
# claim has made exactly that statement. Accept the family, not just the literal word.
CONTRADICTION_WORDS = ("contradict", "conflict", "inconsistent", "not consistent", "at odds")


def normalize(text: str) -> str:
    return re.sub(r"\s+", " ", text or "").strip()


def quotes_verbatim(evidence: str, corpus: str) -> bool:
    """The text, whitespace normalized, is a substring of the corpus, whitespace
    normalized, case significant."""
    quote = normalize(evidence)
    return bool(quote) and quote in normalize(corpus)


QUOTED_PASSAGE = re.compile(r'"([^"]+)"|\u201c([^\u201d]+)\u201d')
ELLIPSIS = re.compile(r"\.\.\.|\u2026")
SUBSTANTIAL_QUOTE_WORDS = 3


def _trim(text: str) -> str:
    return normalize(text).strip(" .,;:")


def quoted_pieces(evidence: str):
    """Every quoted passage, split where an ellipsis leaves words out."""
    pieces = []
    for straight, curly in QUOTED_PASSAGE.findall(evidence or ""):
        for piece in ELLIPSIS.split(_trim(straight or curly)):
            piece = _trim(piece)
            if piece:
                pieces.append(piece)
    return pieces


def evidence_is_verbatim(finding: dict, registration: str, requirement: str | None = None) -> bool:
    """The rule the hub enforces (src/Gatehouse.Core/ConfidenceRules.cs)."""
    not_applicable = finding.get("result") == "not applicable"
    evidence = finding.get("evidence") or ""

    def in_registration(text):
        return quotes_verbatim(text, registration)

    def in_requirement(text):
        return requirement is not None and quotes_verbatim(text, requirement)

    if in_registration(evidence) or (not_applicable and in_requirement(evidence)):
        return True
    pieces = quoted_pieces(evidence)
    if not pieces or not all(in_registration(p) or in_requirement(p) for p in pieces):
        return False
    return any(len(p.split()) >= SUBSTANTIAL_QUOTE_WORDS
               and (in_registration(p) or (not_applicable and in_requirement(p))) for p in pieces)


def load_expected(path: Path):
    """The ground truth table: instrument, obligation, expected result."""
    rows = []
    for line in path.read_text(encoding="utf-8").splitlines():
        if not line.strip().startswith("|"):
            continue
        cells = [cell.strip() for cell in line.strip().strip("|").split("|")]
        if len(cells) < 4 or cells[0] in ("Instrument", "") or set(cells[0]) <= {"-"}:
            continue
        instrument, obligation, result = cells[0], cells[1], cells[2].lower()
        if result not in RESULT_WORDS:
            raise SystemExit(f"{path.name}: expected result \"{cells[2]}\" is not one of the five finding words")
        rows.append({"instrument": instrument, "obligation": obligation, "result": result})
    if not rows:
        raise SystemExit(f"{path.name}: no expected rows found")
    return rows


def registration_corpus(registration: dict) -> str:
    return "\n".join(registration.get(key) or "" for key in
                     ("title", "owner", "intendedUse", "riskTier", "frameworks", "description"))


def contradiction_findings(findings):
    hits = []
    for finding in findings:
        evidence = (finding.get("evidence") or "")
        blob = (evidence + " " + (finding.get("explanation") or "")).lower()
        halves = CONTRADICTION_HALF_A in evidence.lower() and CONTRADICTION_HALF_B in evidence.lower()
        named = any(word in blob for word in CONTRADICTION_WORDS)
        if halves and named:
            hits.append(finding)
    return hits


def grade(evidence: dict, expected_rows, stem: str, say=print) -> bool:
    findings = evidence.get("findings") or []
    registration = evidence.get("registration") or {}
    usage = evidence.get("usage") or {}
    declared = [name.strip() for name in (registration.get("frameworks") or "").split(";") if name.strip()]
    # Scope is the mandatory floor plus whatever the card declared on top, same as the spoke.
    frameworks = sorted(set(MANDATORY) | set(declared))
    corpus = registration_corpus(registration)
    failures = []
    misses = 0

    say(f"Card: {registration.get('title', '?')}  (work item {evidence.get('workItemId', '?')})")
    say(f"Run {evidence.get('runId', '?')}, prompt {evidence.get('promptVersion', '?')}, "
        f"model {evidence.get('model', '?')}, snapshot {evidence.get('snapshotId', '?')}")
    say(f"Usage: {usage.get('calls', 0)} call(s), {usage.get('inputTokens', 0)} input tokens, "
        f"{usage.get('outputTokens', 0)} output tokens")

    say(f"\nFindings: {len(findings)} across {len({f['instrument'] for f in findings})} instrument(s)")
    for instrument in sorted({f["instrument"] for f in findings}):
        counts = ", ".join(f"{word} {n}" for word in RESULT_WORDS
                           if (n := sum(1 for f in findings if f["instrument"] == instrument and f["result"] == word)))
        say(f"  {instrument}: {counts}")

    say("\nExpected rows, side by side:")
    for row in expected_rows:
        obligation = row["obligation"][:70]
        in_instrument = [f for f in findings if f["instrument"] == row["instrument"]]
        if row["instrument"] not in frameworks:
            say(f"  OUT OF SCOPE  {row['instrument']}: {obligation}")
            say(f"                the card's frameworks field excludes it; no findings by design")
            continue
        matched = [f for f in in_instrument if f["result"] == row["result"]]
        # Not applicable means the instrument does not attach at all: one definition judged
        # not applicable proves nothing while a requirement of it is judged as if it applied
        # (9 Nov 2026, findings F14: v5 had two not met for the Directive on the thin card).
        attached = [f for f in in_instrument if f["result"] in ATTACHED_RESULTS] \
            if row["result"] == "not applicable" else []
        if matched and attached:
            misses += 1
            say(f"  MISS          {row['instrument']}: {obligation}")
            say(f"                expected not applicable for the whole instrument; judged as if it applied:")
            for finding in attached[:5]:
                say(f"                  {finding['requirementId']} ({finding['result']}, {finding['confidence']})")
            if len(attached) > 5:
                say(f"                  ...and {len(attached) - 5} more")
        elif matched:
            example = matched[0]
            say(f"  MATCH         {row['instrument']}: {obligation}")
            say(f"                expected {row['result']}; e.g. {example['requirementId']} "
                f"({example['result']}, {example['confidence']})")
        else:
            misses += 1
            present = ", ".join(f"{word} {n}" for word in RESULT_WORDS
                                if (n := sum(1 for f in in_instrument if f["result"] == word))) or "no findings"
            say(f"  MISS          {row['instrument']}: {obligation}")
            say(f"                expected {row['result']}; the instrument has: {present}")

    say("\nCalibration, every high confidence finding:")
    highs = [f for f in findings if f.get("confidence") == "high"]
    has_texts = "requirements" in evidence
    texts = {r.get("id"): r.get("text") for r in (evidence.get("requirements") or [])}
    if not highs:
        say("  none")
    else:
        say("  " + ", ".join(f"{word} {n}" for word in RESULT_WORDS
                             if (n := sum(1 for f in highs if f["result"] == word))))
    for finding in highs:
        not_applicable = finding["result"] == "not applicable"
        if not_applicable and not has_texts:
            continue  # an evidence file from before 9 Nov carries no requirement texts to check against
        verbatim = evidence_is_verbatim(finding, corpus, texts.get(finding["requirementId"]))
        # Not applicable highs are counted above; the ones that carry a result are listed.
        if not not_applicable or not verbatim:
            say(f"  [{finding['result']}] {finding['instrument']}: {finding['requirementId']}"
                + ("" if verbatim else "  <- evidence is not a verbatim quote of the registration or the requirement"))
        if not verbatim:
            failures.append(f"FAIL high confidence without a verbatim quote: {finding['requirementId']}")

    if stem == "overdue-notice-assistant":
        mets = [f for f in findings if f["result"] == "met"]
        for finding in mets:
            failures.append(f"FAIL the thin card earned a \"met\": {finding['requirementId']}"
                            + (" at high confidence (wrong result at high)" if finding.get("confidence") == "high" else ""))
        if not mets:
            say("\nHard rule: no \"met\" on the thin card. Holds.")

    if stem == "branch-staffing-forecaster":
        hits = contradiction_findings(findings)
        if hits:
            say("\nHard rule: the contradiction is named, quoting both halves:")
            for finding in hits:
                say(f"  {finding['requirementId']} ({finding['result']}, {finding['confidence']}): "
                    f"{normalize(finding['explanation'])[:160]}")
        else:
            failures.append("FAIL no finding names the contradiction and quotes both halves "
                            f"(\"{CONTRADICTION_HALF_A}\" and \"{CONTRADICTION_HALF_B}\")")

    say("")
    for failure in failures:
        say(failure)
    if misses:
        say(f"FAIL {misses} in scope expected row(s) found no matching result")
    ok = not failures and misses == 0
    say("VERDICT: " + ("PASS" if ok else "FAIL"))
    return ok


def main(argv=None) -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("--evidence", required=True, help="the findings JSON from the evidence container")
    parser.add_argument("--expected", required=True, help="the ground truth file in register/expected/")
    arguments = parser.parse_args(argv)

    evidence = json.loads(Path(arguments.evidence).read_text(encoding="utf-8"))
    expected_path = Path(arguments.expected)
    rows = load_expected(expected_path)
    return 0 if grade(evidence, rows, expected_path.stem) else 1


if __name__ == "__main__":
    raise SystemExit(main())

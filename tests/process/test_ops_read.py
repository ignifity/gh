"""The read workflow's script: the request file, what is asked of the door, what is printed
of a record, and when the job is red. A fake stands in for the door of the Intake."""
import hashlib
import json
import re
import sys
import tempfile
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "ops"))

import run_read  # noqa: E402

KEY = "not-a-real-read-key-2222"
RUN_KEY = "not-a-real-run-door-key-3333"
HOST = "gatehousefn.example.invalid"
REASON = "a test"


def finding(number, result, confidence):
    """One finding with every name the record of a run holds for it."""
    return {
        "findingId": f"f{number}", "requirementId": f"r{number}", "instrument": "Directive on Automated Decision-Making",
        "title": f"Directive > 6.2.{number}", "citation": "https://www.tbs-sct.canada.ca/pol/doc-eng.aspx?id=32592",
        "result": result, "evidence": "The registration says so.", "confidence": confidence,
        "explanation": "A reason in plain words.", "adjustedBecause": None,
    }


def scope_decision(instruments, applies, **more):
    """One scope decision with every name a record has held for it since the first one."""
    held = {
        "id": "s1", "instruments": instruments, "gateIds": ["directive/5-1/v1"], "applies": applies, "decidedBy": None,
        "evidence": "", "confidence": "medium", "explanation": "A reason in plain words.", "adjustedBecause": None,
    }
    held.update(more)
    return held


def record(work_item=4, state="Approved", **more):
    """A run record as the door answers it: what the published interface says a record is."""
    held = {
        "id": "run-0123456789abcdef", "workItemId": work_item, "revision": 21, "phase": 1,
        "promptVersion": "assessment-v4", "state": state, "eventId": "evt-0",
        "requestedBy": {"id": "id-owner", "name": "O. Owner"},
        "createdAt": "2026-11-11T07:40:00+00:00", "updatedAt": "2026-11-11T07:52:00+00:00",
        "model": "gatehouse-judge", "snapshotId": "snap-dfeb22fd3bcf34d3", "evaluation": None,
        "evidenceBlob": "https://gatehouseevidence.blob.core.windows.net/evidence/assessments/run-0123456789abcdef-aaaaaaaaaaaa.json",
        "findings": [
            finding(1, "met", "high"), finding(2, "not met", "medium"), finding(3, "not met", "low"),
            finding(4, "unable to determine", "low"),
        ],
    }
    held.update(more)
    return held


DECISION = {
    "kind": "approved", "by": {"id": "id-reviewer", "name": "R. Reviewer"}, "at": "2026-11-11T08:00:00+00:00",
    "eventId": "evt-1", "revision": 23, "approvalHash": "0123456789abcdef0123456789abcdef", "identityKind": "aad", "onCard": True,
    "overrides": [{
        "findingId": "f2", "requirementId": "r2", "title": "Directive > 6.2.2", "workItemId": 500, "itemRevision": 3,
        "from": "not met", "to": "met", "by": {"id": "id-specialist", "name": "S. Specialist"}, "at": "2026-11-11T07:55:00+00:00",
        "reasonSha256": "feedfacefeedfacefeedfacefeedface", "byKind": "aad", "reasonBy": {"id": "id-specialist", "name": "S. Specialist"},
    }],
}


def evidence_file(name, read=None, not_read=None):
    """A file of a card as a record holds it. From assessment-v15 on the record also says
    whether the judge read it as evidence, and why not."""
    sha = "4229e7ab7694c185d9b6a7fb23972d691da6f5ceaf2838ba96537d34f661562d"
    held = {"attachmentId": "098a279a-60b9-40a8-868b-b7fd00c0a439", "name": name, "size": 135, "sha256": sha,
            "copy": "https://gatehouseevidence.blob.core.windows.net/evidence/artefacts/" + sha,
            "attachedBy": {"id": "id-owner", "name": "O. Owner"}, "attachedByKind": "aad",
            "attachedAt": "2026-11-11T18:20:00+00:00", "attachedAtRevision": 45, "comment": "", "notCollected": None}
    if read is not None:
        held.update(read=read, notRead=not_read)
    return held


class Door:
    """Stands in for the door: a fixed answer for each work item, and what it was asked."""

    def __init__(self, answers, evidence=None):
        self.answers, self.asked, self.evidence = answers, [], evidence or {}

    def __call__(self, method, url, key, body=None, timeout=60):
        self.asked.append((method, url, key, body))
        # With evidence=true a door answers the evidence file of the run in place of its record.
        evidence = re.search(r"[?&]evidence=true$", url)
        if evidence:
            url = url[:evidence.start()]
        answers = self.evidence if evidence else self.answers
        match = re.fullmatch(rf"https://{re.escape(HOST)}/api/systems/(\d+)/assessment(\?approved=true)?", url)
        if match:
            answer = answers[(int(match.group(1)), bool(match.group(2)))]
        else:
            # The door of one run: the work item and the id of the run, and nothing else.
            one = re.fullmatch(rf"https://{re.escape(HOST)}/api/runs/(\d+)/(run-[0-9a-f]{{16}})", url)
            assert one, url
            answer = answers.get((int(one.group(1)), one.group(2)), (404, "No run with that id is on record for that work item."))
        return answer if isinstance(answer, tuple) else (200, json.dumps(answer))


def read(request, door, knock=lambda url: 401, run_key=RUN_KEY):
    """Runs the script against a fake door. The line about the knock without a key is kept
    apart in door.knocked, so the tests of a read stay about the read."""
    said = []
    code = run_read.run(
        run_read.check_request(request), HOST, KEY, call=door, say=said.append, sleep=lambda seconds: None, knock=knock,
        run_key=run_key)
    door.knocked = [line for line in said if line.startswith("DOOR: ")]
    return code, [line for line in said if not line.startswith("DOOR: ")]


class RequestFile(unittest.TestCase):
    def refuse(self, request, words):
        with self.assertRaises(SystemExit) as stopped:
            run_read.check_request(request)
        self.assertIn(words, str(stopped.exception))

    def test_the_request_in_the_repository_is_a_valid_request(self):
        request = run_read.load_request(ROOT / "ops" / "read.json")
        self.assertTrue(request["reason"].strip())
        self.assertTrue(request["systems"])

    def test_a_request_names_its_systems_and_says_why(self):
        self.refuse({"systems": [{"workItemId": 4}]}, "give a reason")
        self.refuse({"systems": [{"workItemId": 4}], "reason": "  "}, "give a reason")
        self.refuse({"reason": REASON}, "at least one system")
        self.refuse({"reason": REASON, "systems": []}, "at least one system")
        self.refuse([], "must be an object")

    def test_a_system_is_a_work_item_above_0(self):
        for number in (0, -1, "4", 4.0, True, None):
            self.refuse({"reason": REASON, "systems": [{"workItemId": number}]}, "whole number above 0")
        self.refuse({"reason": REASON, "systems": [4]}, "an object with a workItemId")

    def test_a_name_the_script_does_not_know_stops_the_request(self):
        self.refuse({"reason": REASON, "systems": [{"workItemId": 4}], "write": True}, "unknown name(s): write")
        self.refuse({"reason": REASON, "systems": [{"workItemId": 4, "runId": "run-x"}]}, "unknown name(s) in a system: runId")

    def test_the_switches_are_true_or_false(self):
        self.refuse({"reason": REASON, "systems": [{"workItemId": 4}], "full": "yes"}, "\"full\" must be true or false")
        self.refuse({"reason": REASON, "systems": [{"workItemId": 4, "approved": 1}]}, "\"approved\" must be true or false")
        self.refuse({"reason": REASON, "systems": [{"workItemId": 4, "expectState": ""}]}, "the name of a state")

    def test_the_number_of_files_a_request_expects_as_evidence_is_a_whole_number_from_0_up(self):
        for wrong in (-1, "1", 1.0, True, None):
            self.refuse({"reason": REASON, "systems": [{"workItemId": 4, "expectFilesRead": wrong}]},
                        "\"expectFilesRead\" must be a whole number from 0 up")
        for right in (0, 1, 7):
            run_read.check_request({"reason": REASON, "systems": [{"workItemId": 4, "expectFilesRead": right}]})

    def test_one_system_is_not_asked_twice_the_same_way(self):
        self.refuse({"reason": REASON, "systems": [{"workItemId": 4}, {"workItemId": 4}]}, "asked for twice")
        run_read.check_request({"reason": REASON, "systems": [{"workItemId": 4}, {"workItemId": 4, "approved": True}]})

    def test_a_request_is_not_a_list_of_the_whole_board(self):
        many = [{"workItemId": number} for number in range(1, run_read.MAX_SYSTEMS + 2)]
        self.refuse({"reason": REASON, "systems": many}, f"at most {run_read.MAX_SYSTEMS} systems")

    def test_a_request_file_is_read_from_disk(self):
        with tempfile.TemporaryDirectory() as folder:
            path = Path(folder) / "read.json"
            path.write_text(json.dumps({"reason": REASON, "systems": [{"workItemId": 7}]}), encoding="utf-8")
            self.assertEqual(run_read.load_request(path)["systems"], [{"workItemId": 7}])


class Reading(unittest.TestCase):
    def test_each_system_is_asked_at_the_door_with_the_key_and_nothing_is_sent(self):
        door = Door({(4, False): record(4), (5, True): record(5)})
        code, _ = read({"reason": REASON, "systems": [{"workItemId": 4}, {"workItemId": 5, "approved": True}]}, door)
        self.assertEqual(code, 0)
        self.assertEqual(door.asked, [
            ("GET", f"https://{HOST}/api/systems/4/assessment", KEY, None),
            ("GET", f"https://{HOST}/api/systems/5/assessment?approved=true", KEY, None),
        ])

    def test_the_key_is_never_printed(self):
        door = Door({(4, False): record(4, decision=DECISION), (5, False): (404, "No assessment"), (6, False): (401, "no")})
        _, said = read({"reason": REASON, "full": True, "systems": [{"workItemId": 4}, {"workItemId": 5}, {"workItemId": 6}]}, door)
        self.assertNotIn(KEY, "\n".join(said))

    def test_a_record_is_printed_as_what_it_holds(self):
        scope = [scope_decision(
            ["Directive on Automated Decision-Making", "Algorithmic Impact Assessment"], "unable to determine", judged=True)]
        items = {"onBoard": True, "items": [{"findingId": "f2", "workItemId": 500}, {"findingId": "f3", "workItemId": 501}], "closed": [480, 481]}
        door = Door({(4, False): record(4, scope=scope, findingItems=items, decision=DECISION)})
        code, said = read({"reason": REASON, "systems": [{"workItemId": 4}]}, door)
        self.assertEqual(code, 0)
        self.assertEqual(said, [
            "SYSTEM 4: latest assessment",
            "  run run-0123456789abcdef | state Approved | prompt assessment-v4 | snapshot snap-dfeb22fd3bcf34d3 | revision 21 | made 2026-11-11T07:40:00+00:00",
            "  code: no commit on this record",
            "  findings 4: met 1, partially met 0, not met 2, not applicable 0, unable to determine 1",
            "  scope: Directive on Automated Decision-Making, Algorithmic Impact Assessment: applies unable to determine, requirements judged yes",
            "  files: none on this record",
            "  attestations: none on this record",
            "  measures: none on this record",
            "  finding work items: 2 (500, 501); closed of earlier assessments: 480, 481",
            "  decision: approved by R. Reviewer at 2026-11-11T08:00:00+00:00, revision 23, approval hash 0123456789ab, written on the card yes, overrides 1",
            "    override: Directive > 6.2.2: not met became met, by S. Specialist at 2026-11-11T07:55:00+00:00 "
            "(work item 500 revision 3), reason fingerprint feedfacefeed",
            "  evidence: https://gatehouseevidence.blob.core.windows.net/evidence/assessments/run-0123456789abcdef-aaaaaaaaaaaa.json",
            "  interface: the record is what interfaces/openapi.json says a run record is",
            "READ: 1 system(s), 0 not as expected.",
        ])

    def test_the_files_of_the_card_are_printed_with_who_attached_each_and_the_whole_hash(self):
        sha = "4229e7ab7694c185d9b6a7fb23972d691da6f5ceaf2838ba96537d34f661562d"
        files = [
            {"attachmentId": "098a279a-60b9-40a8-868b-b7fd00c0a439", "name": "review-note.txt", "size": 135, "sha256": sha,
             "copy": "https://gatehouseevidence.blob.core.windows.net/evidence/artefacts/" + sha,
             "attachedBy": {"id": "id-owner", "name": "O. Owner"}, "attachedByKind": "aad",
             "attachedAt": "2026-11-11T18:20:00+00:00", "attachedAtRevision": 45, "comment": "a note", "notCollected": None},
            {"attachmentId": "d3cbc148-a333-487c-91f7-16b0a75f6407", "name": "big.zip", "size": 70000000, "sha256": None, "copy": None,
             "attachedBy": None, "attachedByKind": None, "attachedAt": None, "attachedAtRevision": None, "comment": None,
             "notCollected": "The file is larger than the limit for one file (10485760 bytes)."},
        ]
        binding = {"registrationSha256": "a" * 64, "evidenceSha256": "b" * 64, "approvalHash": "c" * 64, "artefactsSha256": "d" * 64}
        door = Door({(4, False): record(4, artefacts=files, binding=binding)})
        code, said = read({"reason": REASON, "systems": [{"workItemId": 4}]}, door)
        self.assertEqual(code, 0, said)
        at = said.index("  files: 2 attached to the card when it was assessed, 1 kept by the hub; the approval is bound to them (fingerprint dddddddddddd)")
        self.assertEqual(said[at + 1:at + 3], [
            f"    file: review-note.txt | 135 bytes | SHA-256 {sha} | attached by O. Owner at 2026-11-11T18:20:00+00:00, revision 45 | "
            f"copy https://gatehouseevidence.blob.core.windows.net/evidence/artefacts/{sha}",
            "    file: big.zip | 70000000 bytes | no copy: The file is larger than the limit for one file (10485760 bytes). | "
            "attached by nobody named at None, revision None",
        ])
        # What a person wrote beside a file is on the record and is not printed.
        self.assertNotIn("a note", "\n".join(said))

    def test_a_name_is_printed_without_what_stands_in_brackets_after_it(self):
        # A record made before 12 November 2026 can hold the hub's own identity as its name and
        # an id in angle brackets. The id is not printed: a log holds no id of an identity.
        an_id = "00000000-0000-6000-8000-00000000000c"
        self.assertEqual("gatehouseid", run_read.name_of({"id": "id-of-the-hub", "name": f"gatehouseid <{an_id}>"}))
        self.assertEqual("O. Owner", run_read.name_of({"id": None, "name": "O. Owner <o.owner@tamarack.invalid>"}))
        self.assertEqual("O. Owner", run_read.name_of({"id": "x", "name": "O. Owner"}))
        # A name that is only brackets is no name. The id the board gave does not stand for it:
        # an id of a person or of an identity has no place in a log either.
        self.assertEqual("somebody the record names by an id only", run_read.name_of({"id": "id-of-the-hub", "name": f"<{an_id}>"}))
        self.assertEqual("somebody the record names by an id only", run_read.name_of({"id": "id-of-the-hub", "name": None}))
        self.assertEqual("nobody named", run_read.name_of({"id": None, "name": f" <{an_id}>"}))
        self.assertEqual("nobody named", run_read.name_of({}))
        self.assertEqual("nobody named", run_read.name_of(None))

        sha = "4229e7ab7694c185d9b6a7fb23972d691da6f5ceaf2838ba96537d34f661562d"
        files = [{"attachmentId": "a", "name": "door-2026-11-11-ca1e6c2453e9.measures.json", "size": 458, "sha256": sha,
                  "copy": "https://gatehouseevidence.blob.core.windows.net/evidence/artefacts/" + sha,
                  "attachedBy": {"id": "id-of-the-hub", "name": f"gatehouseid <{an_id}>"}, "attachedByKind": "svc",
                  "attachedAt": "2026-11-12T15:11:34.2+00:00", "attachedAtRevision": 5, "comment": None, "notCollected": None}]
        door = Door({(3, False): record(3, state="DecisionRequired", artefacts=files)})
        _, said = read({"reason": REASON, "systems": [{"workItemId": 3}]}, door)
        self.assertIn("attached by gatehouseid at 2026-11-12T15:11:34.2+00:00, revision 5", "\n".join(said))
        self.assertNotIn(an_id, "\n".join(said))
        self.assertNotIn("<", "\n".join(line for line in said if "attached by" in line))

    def test_a_card_without_files_and_a_record_from_before_files_are_told_apart(self):
        door = Door({(4, False): record(4, artefacts=[]), (5, False): record(5)})
        _, said = read({"reason": REASON, "systems": [{"workItemId": 4}, {"workItemId": 5}]}, door)
        self.assertEqual(
            [line for line in said if line.startswith("  files:")],
            ["  files: none was attached to the card when it was assessed", "  files: none on this record"])

    def test_files_on_a_record_that_is_not_bound_to_them_are_said_as_such(self):
        files = [{"attachmentId": "", "name": "a.txt", "size": None, "sha256": None, "copy": None, "attachedBy": None, "attachedByKind": None,
                  "attachedAt": None, "attachedAtRevision": None, "comment": None, "notCollected": "The card gives no address the hub can read this file from."}]
        door = Door({(4, False): record(4, artefacts=files)})
        _, said = read({"reason": REASON, "systems": [{"workItemId": 4}]}, door)
        self.assertIn("  files: 1 attached to the card when it was assessed, 0 kept by the hub; no approval is bound to them on this record", said)

    def test_a_file_the_judge_read_as_evidence_says_so_and_one_it_did_not_read_says_why(self):
        # From assessment-v15 on the record says of each file of the card whether the judge read it.
        door = Door({(4, False): record(4, artefacts=[evidence_file("peer-review.md", read=True),
                                                    evidence_file("assessment.pdf", read=False,
                                                                  not_read="Only a text file is read as evidence: a name that ends in .md or .txt.")])})
        code, said = read({"reason": REASON, "systems": [{"workItemId": 4}]}, door)

        self.assertEqual(code, 0, said)
        at = said.index("  files: 2 attached to the card when it was assessed, 2 kept by the hub; the judge read 1 of them as evidence; "
                        "no approval is bound to them on this record")
        self.assertTrue(said[at + 1].startswith("    file: peer-review.md | 135 bytes | SHA-256 "), said[at + 1])
        self.assertTrue(said[at + 1].endswith(" | read as evidence"), said[at + 1])
        self.assertTrue(said[at + 2].endswith(
            " | not read as evidence: Only a text file is read as evidence: a name that ends in .md or .txt."), said[at + 2])

    def test_a_record_of_a_prompt_that_reads_no_file_says_nothing_of_evidence(self):
        door = Door({(4, False): record(4, artefacts=[evidence_file("peer-review.md")])})
        _, said = read({"reason": REASON, "systems": [{"workItemId": 4}]}, door)

        self.assertIn("  files: 1 attached to the card when it was assessed, 1 kept by the hub; no approval is bound to them on this record", said)
        self.assertFalse([line for line in said if "as evidence" in line], said)
        self.assertFalse([line for line in said if line.startswith("  quotes:")])

    def test_the_findings_that_quote_a_file_are_named_with_the_file(self):
        review = "file peer-review.md (SHA-256 4229e7ab7694)"
        findings = [
            dict(finding(1, "met", "high"), quotedFrom=[review]),
            dict(finding(2, "partially met", "medium"), quotedFrom=["the registration", review]),
            dict(finding(3, "not met", "high"), quotedFrom=["the registration"]),
            dict(finding(4, "unable to determine", "low"), quotedFrom=[]),
        ]
        door = Door({(4, False): record(4, findings=findings, artefacts=[evidence_file("peer-review.md", read=True)])})
        code, said = read({"reason": REASON, "systems": [{"workItemId": 4}]}, door)

        self.assertEqual(code, 0, said)
        at = said.index(f"  quotes: 2 of 4 finding(s) quote a file | by source: the registration 2, {review} 2")
        self.assertEqual(said[at + 1:at + 3], [
            f"    finding Directive > 6.2.1: met, high confidence | quoted from {review}",
            f"    finding Directive > 6.2.2: partially met, medium confidence | quoted from the registration, {review}",
        ])
        self.assertTrue(said[at + 3].startswith("  attestations:"))

    def test_a_long_list_of_findings_that_quote_a_file_is_cut_and_says_how_many_more(self):
        review = "file peer-review.md (SHA-256 4229e7ab7694)"
        findings = [dict(finding(number, "met", "high"), quotedFrom=[review]) for number in range(1, run_read.QUOTING_SHOWN + 4)]
        door = Door({(4, False): record(4, findings=findings, artefacts=[evidence_file("peer-review.md", read=True)])})
        _, said = read({"reason": REASON, "systems": [{"workItemId": 4}]}, door)

        at = said.index(f"  quotes: {run_read.QUOTING_SHOWN + 3} of {run_read.QUOTING_SHOWN + 3} finding(s) quote a file | by source: {review} {run_read.QUOTING_SHOWN + 3}")
        self.assertEqual("    and 3 more", said[at + run_read.QUOTING_SHOWN + 1])

    def test_the_quotes_that_are_the_words_of_no_source_are_named_with_their_finding(self):
        # Finding F32: the hub names each quoted passage that no source holds, at every confidence.
        review = "file peer-review.md (SHA-256 4229e7ab7694)"
        findings = [
            dict(finding(1, "met", "medium"), quotedFrom=[review], notWordForWord=["Three experts reviewed the system", "the board agreed"]),
            dict(finding(2, "partially met", "medium"), quotedFrom=["the registration"], notWordForWord=[]),
            dict(finding(3, "not met", "low"), quotedFrom=[], notWordForWord=["a second review was made"]),
            dict(finding(4, "not applicable", "medium"), notWordForWord=None),     # a scope finding says nothing of it
        ]
        door = Door({(4, False): record(4, findings=findings, artefacts=[evidence_file("peer-review.md", read=True)])})
        code, said = read({"reason": REASON, "systems": [{"workItemId": 4}]}, door)

        self.assertEqual(code, 0, said)     # it is said, and the read is not red for it
        at = said.index("  quotes not word for word: 3 passage(s) in 2 of 4 finding(s) are the words of no source. The hub lowered no finding for it")
        self.assertEqual(said[at + 1:at + 3], [
            '    finding Directive > 6.2.1: met, medium confidence | "Three experts reviewed the system"; "the board agreed"',
            '    finding Directive > 6.2.3: not met, low confidence | "a second review was made"',
        ])
        self.assertTrue(said[at + 3].startswith("  attestations:"))
        # It stands after the line of the files a quote comes from.
        self.assertLess(next(n for n, line in enumerate(said) if line.startswith("  quotes: ")), at)

    def test_a_run_whose_quotes_are_all_word_for_word_says_so(self):
        findings = [dict(finding(1, "met", "high"), notWordForWord=[]), dict(finding(2, "not met", "medium"), notWordForWord=[])]
        _, said = read({"reason": REASON, "systems": [{"workItemId": 4}]}, Door({(4, False): record(4, findings=findings)}))

        self.assertIn("  quotes not word for word: none. Every quoted passage is the words of the registration, of a file that was read "
                      "or of the requirement", said)

    def test_a_record_of_a_hub_from_before_says_nothing_of_quotes_that_are_not_word_for_word(self):
        _, said = read({"reason": REASON, "systems": [{"workItemId": 4}]}, Door({(4, False): record(4, findings=[finding(1, "met", "high")])}))

        self.assertFalse([line for line in said if "word for word" in line], said)

    def test_a_long_passage_and_a_long_list_are_cut(self):
        long_one = "The board agreed with the plan of the team " * 6
        findings = [dict(finding(number, "met", "medium"), notWordForWord=[long_one.strip()]) for number in range(1, run_read.QUOTING_SHOWN + 3)]
        _, said = read({"reason": REASON, "systems": [{"workItemId": 4}]}, Door({(4, False): record(4, findings=findings)}))

        at = next(n for n, line in enumerate(said) if line.startswith("  quotes not word for word: "))
        self.assertTrue(said[at + 1].endswith(' ..."'), said[at + 1])
        self.assertLessEqual(len(said[at + 1]), 80 + run_read.PASSAGE_SHOWN + 10)
        self.assertEqual("    and 2 more", said[at + run_read.QUOTING_SHOWN + 1])

    def test_the_measures_are_printed_with_their_numbers_and_the_file_they_came_from(self):
        def outcome(measure, result, why, **more):
            held = {"findingId": "f-" + measure, "measureId": measure, "definitionSha256": "1" * 64, "title": "The title of " + measure,
                    "kind": "output", "criterion": "accuracy", "unit": "percent", "atLeast": None, "atMost": 20, "maxAgeDays": 30,
                    "maxChange": None, "supports": None, "result": result, "why": why, "value": None, "sample": None, "measuredOn": None,
                    "producedBy": None, "fileName": None, "fileSha256": None, "providedBy": None, "providedAt": None}
            held.update(more)
            return held
        measures = {
            "catalogId": "measures-0123456789abcdef",
            "outcomes": [
                outcome("wrong-findings", "met", "10.1 percent, measured on 2026-11-11 on a sample of 525. The measure asks for at most 20 percent.",
                        value=10.1, sample=525, measuredOn="2026-11-11", producedBy="The test batch", fileName="gatehouse.measures.json",
                        fileSha256="f" * 64, providedBy={"id": "id-owner", "name": "O. Owner"}, providedAt="2026-11-11T19:00:00+00:00"),
                outcome("outcome-gap", "not met", "7 points, measured on 2026-11-10. The measure asks for at most 5 points.",
                        value=7, measuredOn="2026-11-10", producedBy="p", fileName="gatehouse.measures.json", fileSha256="f" * 64),
                outcome("input-data-age", "unable to determine", "No results file on the card gives a value for this measure."),
                outcome("for-another-system", "not applicable", "This measure is for the systems 9. This system is work item 4."),
            ],
            "files": [
                {"attachmentId": "a", "name": "gatehouse.measures.json", "sha256": "f" * 64, "measuredOn": "2026-11-11", "producedBy": "The test batch",
                 "results": [{"measure": "wrong-findings", "value": 10.1, "sample": 525}, {"measure": "made-up", "value": 1, "sample": None}],
                 "unknown": ["made-up"], "notRead": None},
                {"attachmentId": "b", "name": "broken.measures.json", "sha256": "e" * 64, "measuredOn": None, "producedBy": None,
                 "results": None, "unknown": None, "notRead": "It is not valid JSON, or it is nested deeper than a results file is."},
            ],
            "unreadable": ["Bad Name.json: it is not valid JSON."],
        }
        door = Door({(4, False): record(4, measures=measures)})
        code, said = read({"reason": REASON, "systems": [{"workItemId": 4}]}, door)
        self.assertEqual(code, 0, said)
        at = said.index("  measures: catalog measures-0123456789abcdef; 3 of 4 are for this system: 1 met, 1 not met, 1 unable to determine")
        self.assertEqual(said[at + 1:at + 8], [
            "    measure wrong-findings: met | 10.1 percent, measured on 2026-11-11 on a sample of 525. The measure asks for at most 20 percent. | "
            "from gatehouse.measures.json (SHA-256 ffffffffffff), attached by O. Owner at 2026-11-11T19:00:00+00:00",
            "    measure outcome-gap: not met | 7 points, measured on 2026-11-10. The measure asks for at most 5 points. | "
            "from gatehouse.measures.json (SHA-256 ffffffffffff), attached by nobody named at None",
            "    measure input-data-age: unable to determine | No results file on the card gives a value for this measure.",
            "    measure for-another-system: not applicable | This measure is for the systems 9. This system is work item 4.",
            "    results file gatehouse.measures.json: read, 2 result(s), measured on 2026-11-11; not defined by the organization: made-up",
            "    results file broken.measures.json: not read. It is not valid JSON, or it is nested deeper than a results file is.",
            "    not a measure: Bad Name.json: it is not valid JSON.",
        ])

    def test_a_record_without_measures_and_a_catalog_without_a_measure_are_told_apart(self):
        none = {"catalogId": "measures-0000000000000000", "outcomes": [], "files": [], "unreadable": None}
        door = Door({(4, False): record(4, measures=none), (5, False): record(5)})
        _, said = read({"reason": REASON, "systems": [{"workItemId": 4}, {"workItemId": 5}]}, door)
        self.assertEqual(
            [line for line in said if line.startswith("  measures:")],
            ["  measures: catalog measures-0000000000000000; the organization has defined no measure", "  measures: none on this record"])

    def test_the_attestations_are_printed_with_who_attests_and_whether_each_counts(self):
        def attestation(name, **more):
            held = {"attachmentId": "a-" + name, "name": name, "sha256": "f" * 64,
                    "requirement": "directive-on-automated-decision-making/6-3-12/v1",
                    "statement": "Legal services were consulted from the concept stage.", "validUntil": "2027-05-12",
                    "by": {"id": "id-owner", "name": "O. Owner"}, "byKind": "aad", "at": "2026-11-12T14:05:00+00:00", "atRevision": 46,
                    "findingId": "0123456789abcdef0123", "notCounted": None}
            held.update(more)
            return held
        attestations = [
            attestation("legal.attestation.json"),
            attestation("old.attestation.json", notCounted="It held until 2026-01-01, and the system was assessed on 2026-11-12."),
            attestation("broken.attestation.json", requirement=None, statement=None, validUntil=None, by=None, byKind=None, at=None,
                        atRevision=None, findingId=None, notCounted="It is not a JSON object."),
        ]
        door = Door({(4, False): record(4, attestations=attestations)})
        code, said = read({"reason": REASON, "systems": [{"workItemId": 4}]}, door)
        self.assertEqual(code, 0, said)
        at = said.index("  attestations: 3 on the card when it was assessed, 1 counted")
        self.assertEqual(said[at + 1:at + 4], [
            "    attestation legal.attestation.json: counts | directive-on-automated-decision-making/6-3-12/v1 | "
            "attested by O. Owner at 2026-11-12T14:05:00+00:00, revision 46 | holds until 2027-05-12 | finding 0123456789ab | "
            "\"Legal services were consulted from the concept stage.\"",
            "    attestation old.attestation.json: does not count. It held until 2026-01-01, and the system was assessed on 2026-11-12.",
            "    attestation broken.attestation.json: does not count. It is not a JSON object.",
        ])
        self.assertIn("  interface: the record is what interfaces/openapi.json says a run record is", said)

    def test_a_card_without_attestations_and_a_record_from_before_them_are_told_apart(self):
        door = Door({(4, False): record(4, attestations=[]), (5, False): record(5)})
        _, said = read({"reason": REASON, "systems": [{"workItemId": 4}, {"workItemId": 5}]}, door)
        self.assertEqual(
            [line for line in said if line.startswith("  attestations:")],
            ["  attestations: none was on the card when it was assessed", "  attestations: none on this record"])

    def test_a_record_names_the_commit_of_the_hub_that_made_it(self):
        commit = "21bb858f3a0c9d4e5f60718293a4b5c6d7e8f901"
        door = Door({(4, False): record(4, hubCommit=commit)})
        code, said = read({"reason": REASON, "systems": [{"workItemId": 4}]}, door)
        self.assertEqual(code, 0)
        self.assertEqual(f"  code: the hub at commit {commit}", said[2])
        self.assertIn("  interface: the record is what interfaces/openapi.json says a run record is", said)
        # A word that is not a commit is not what the interface says, and the read is red.
        door = Door({(4, False): record(4, hubCommit="unknown")})
        code, said = read({"reason": REASON, "systems": [{"workItemId": 4}]}, door)
        self.assertEqual(code, 1)
        self.assertTrue(any("hubCommit" in text and "does not match" in text for text in said), said)
        # A record from before the hub wrote its commit says none, and that is what the interface says too.
        door = Door({(4, False): record(4, hubCommit=None)})
        code, said = read({"reason": REASON, "systems": [{"workItemId": 4}]}, door)
        self.assertEqual(code, 0)
        self.assertEqual("  code: no commit on this record", said[2])

    def test_a_run_that_stopped_says_why_right_under_its_state(self):
        # 12 November: a read expected an assessment and found a run that waited for a person.
        # The record did not say what for. It does now, and the read prints it where it is seen.
        why = "Prompt Shields flagged Description; no model call was made and a person must check the text."
        door = Door({(4, False): record(4, state="DecisionRequired", findings=[], stopped=why)})
        code, said = read({"reason": REASON, "systems": [{"workItemId": 4, "expectState": "Approved"}]}, door)
        self.assertEqual(code, 1)
        self.assertTrue(said[1].startswith("  run run-0123456789abcdef | state DecisionRequired"), said[1])
        self.assertEqual(f"  stopped: {why}", said[2])
        self.assertEqual("  code: no commit on this record", said[3])
        self.assertIn("  interface: the record is what interfaces/openapi.json says a run record is", said)
        self.assertIn("  FAILED: the request expects state Approved, and the run is DecisionRequired.", said)

    def test_a_run_that_went_its_whole_way_has_no_line_about_a_stop(self):
        for held in ({}, {"stopped": None}, {"stopped": ""}):
            with self.subTest(held=held):
                door = Door({(4, False): record(4, **held)})
                code, said = read({"reason": REASON, "systems": [{"workItemId": 4}]}, door)
                self.assertEqual(code, 0)
                self.assertFalse(any(line.startswith("  stopped:") for line in said), said)
                self.assertTrue(said[2].startswith("  code:"), said[2])

    def test_a_reason_that_is_not_a_text_is_not_what_the_interface_says(self):
        door = Door({(4, False): record(4, stopped=7)})
        code, said = read({"reason": REASON, "systems": [{"workItemId": 4}]}, door)
        self.assertEqual(code, 1)
        self.assertTrue(any("stopped" in text and "the interface says" in text for text in said), said)

    def test_a_record_from_before_says_what_it_does_not_hold(self):
        scope = [scope_decision(["Policy on Service and Digital"], "yes")]
        door = Door({(4, False): record(4, state="DraftPendingApproval", evidenceBlob=None, scope=scope)})
        _, said = read({"reason": REASON, "systems": [{"workItemId": 4}]}, door)
        # A scope decision from before the word "judged" says only what it decided.
        self.assertIn("  scope: Policy on Service and Digital: applies yes", said)
        self.assertIn("  finding work items: none on this record", said)
        self.assertIn("  decision: none on this record", said)
        self.assertIn("  evidence: none saved", said)

    def test_a_board_without_the_finding_type_is_said(self):
        door = Door({(4, False): record(4, findingItems={"onBoard": False, "items": [], "closed": []})})
        _, said = read({"reason": REASON, "systems": [{"workItemId": 4}]}, door)
        self.assertIn("  finding work items: the board had no Finding type", said)

    def test_a_result_that_is_not_one_of_the_five_is_counted_apart(self):
        findings = [finding(1, "met", "high"), dict(finding(2, "met", "high"), result="fine")]
        door = Door({(4, False): record(4, findings=findings)})
        _, said = read({"reason": REASON, "systems": [{"workItemId": 4}]}, door)
        self.assertIn("  findings 2: met 1, partially met 0, not met 0, not applicable 0, unable to determine 0, another word 1", said)

    def test_a_decision_that_names_nobody_says_so(self):
        decision = dict(DECISION, by=None, overrides=None, onCard=False)
        door = Door({(4, False): record(4, decision=decision)})
        _, said = read({"reason": REASON, "systems": [{"workItemId": 4}]}, door)
        self.assertIn(
            "  decision: approved by nobody named at 2026-11-11T08:00:00+00:00, revision 23, approval hash 0123456789ab, "
            "written on the card no, overrides 0", said)

    def test_full_prints_the_record_whole_between_two_marks_and_each_person_by_name_alone(self):
        held = record(4, decision=DECISION)
        door = Door({(4, False): held})
        _, said = read({"reason": REASON, "full": True, "systems": [{"workItemId": 4}]}, door)
        start, end = said.index("RECORD-BEGIN"), said.index("RECORD-END")
        self.assertEqual(end, start + 2)
        printed = json.loads(said[start + 1])
        # Everything of the record is there but the id of each person: who asked, who decided,
        # who gave a finding another result.
        self.assertEqual({"name": "O. Owner"}, printed["requestedBy"])
        self.assertEqual({"name": "R. Reviewer"}, printed["decision"]["by"])
        self.assertEqual({"name": "S. Specialist"}, printed["decision"]["overrides"][0]["by"])
        self.assertEqual({"name": "S. Specialist"}, printed["decision"]["overrides"][0]["reasonBy"])
        for an_id in ("id-owner", "id-reviewer", "id-specialist"):
            self.assertIn(an_id, json.dumps(held))
            self.assertNotIn(an_id, said[start + 1])
        self.assertEqual(run_read.without_ids(held), printed)
        # The id of the run and of a finding are no ids of a person: they stay, like everything else.
        self.assertEqual(held["id"], printed["id"])
        self.assertEqual(held["findings"], printed["findings"])
        self.assertEqual(sorted(held), sorted(printed))
        scope = scope_decision(["Directive on Automated Decision-Making"], "no")
        self.assertEqual(scope, run_read.without_ids(scope))
        self.assertEqual("  the record whole, each person by name alone: 4 id(s) of a person and 0 word(s) in angle brackets are not printed", said[start - 1])
        # The record the door gave is not changed by the print, and it is the one held against the interface.
        self.assertEqual("id-owner", held["requestedBy"]["id"])

    def test_full_prints_no_id_and_no_address_that_stands_in_angle_brackets(self):
        # A record from before 12 November 2026 holds the hub's identity as a name and an id in
        # angle brackets, and an older one could hold a name with an address after it.
        an_id, address = "00000000-0000-6000-8000-00000000000c", "o.owner@tamarack.invalid"
        sha = "4229e7ab7694c185d9b6a7fb23972d691da6f5ceaf2838ba96537d34f661562d"
        files = [{"attachmentId": "a", "name": "door.measures.json", "size": 458, "sha256": sha, "copy": None,
                  "attachedBy": {"id": "id-of-the-hub", "name": f"gatehouseid <{an_id}>"}, "attachedByKind": "svc",
                  "attachedAt": "2026-11-12T15:11:34.2+00:00", "attachedAtRevision": 5, "comment": f"sent by gatehouseid <{an_id}>",
                  "notCollected": None}]
        held = record(3, state="DraftPendingApproval", artefacts=files, requestedBy={"id": "id-owner", "name": f"O. Owner <{address}>"})
        _, said = read({"reason": REASON, "full": True, "systems": [{"workItemId": 3}]}, Door({(3, False): held}))
        whole = "\n".join(said)
        for word in (an_id, address, "id-of-the-hub", "id-owner"):
            self.assertIn(word, json.dumps(held))
            self.assertNotIn(word, whole)
        printed = json.loads(said[said.index("RECORD-BEGIN") + 1])
        self.assertEqual({"name": "gatehouseid"}, printed["artefacts"][0]["attachedBy"])
        self.assertEqual({"name": "O. Owner"}, printed["requestedBy"])
        # A sentence that is no name keeps its words and loses the brackets with what stands in them.
        self.assertEqual("sent by gatehouseid", printed["artefacts"][0]["comment"])
        self.assertIn("2 id(s) of a person and 1 word(s) in angle brackets are not printed", whole)
        # Angle brackets around something that is no id and no address stay: a finding may quote them.
        self.assertEqual({"text": "a value <unknown> stays"}, run_read.without_ids({"text": "a value <unknown> stays"}))
        self.assertEqual(["x < 3 and y > 2"], run_read.without_ids(["x < 3 and y > 2"]))

    def test_a_thing_with_a_name_that_is_no_person_keeps_its_id(self):
        # Only a thing that holds nothing but a name and an id is a person of a record.
        measure = {"id": "gatehouse-wrong-findings", "name": "Wrong findings", "threshold": 20}
        self.assertEqual(measure, run_read.without_ids(measure))
        self.assertEqual({"name": "nobody named"}, run_read.without_ids({"id": None, "name": None}))
        self.assertEqual({"by": None}, run_read.without_ids({"by": None}))
        # A thing with an id and no name is no person either: a scope decision, a finding.
        self.assertEqual({"id": "s1"}, run_read.without_ids({"id": "s1"}))
        # An address in angle brackets goes like an id, wherever it stands, and is counted.
        left_out = [0, 0]
        self.assertEqual(
            ["seen by O. Owner", {"name": "R. Reviewer"}],
            run_read.without_ids(["seen by O. Owner <o.owner@tamarack.invalid>", {"id": "id-reviewer", "name": "R. Reviewer"}], left_out))
        self.assertEqual([1, 1], left_out)
        # A person the record names without an id has no id to leave out.
        left_out = [0, 0]
        self.assertEqual([{"name": "N. Named"}], run_read.without_ids([{"id": None, "name": "N. Named"}], left_out))
        self.assertEqual([0, 0], left_out)

    def test_without_full_the_record_is_not_printed_whole(self):
        door = Door({(4, False): record(4)})
        _, said = read({"reason": REASON, "systems": [{"workItemId": 4}]}, door)
        self.assertNotIn("RECORD-BEGIN", said)


class ARunByTheRevisionItWasStartedAt(unittest.TestCase):
    """The door of the latest assessment gives one run of a card. A run that was replaced, or
    that ended and is in front of nobody, is not the latest: on 12 November card 3 was sent twice
    and the older of its two runs could not be read. The id of a run is made from the work item,
    the revision the run was started at, the phase and the prompt version, so a reader that
    knows them asks the door of one run for it."""

    OLDER = "run-fc151f0d35920d43"  # card 3, revision 23, assessment-v11

    def ask(self, **more):
        system = {"workItemId": 3, "revision": 23, "promptVersion": "assessment-v11"}
        system.update(more)
        return {"reason": REASON, "systems": [system]}

    def test_the_id_of_a_run_is_worked_out_as_the_hub_works_it_out(self):
        # Two runs of the live prototype, with the ids the hub gave them (reads of 12 November).
        self.assertEqual("run-5190155c589a0637", run_read.run_id_of(3, 25, "assessment-v11"))
        self.assertEqual("run-39f50b23cbc92f37", run_read.run_id_of(5, 19, "assessment-v5"))
        self.assertEqual(self.OLDER, run_read.run_id_of(3, 23, "assessment-v11"))
        # And the code of the hub still makes an id of these four parts in this order.
        source = (ROOT / "src" / "Gatehouse.Core" / "RunIdentity.cs").read_text(encoding="utf-8")
        self.assertIn('$"{workItemId}|{revision}|{phase}|{promptVersion}"', source)
        self.assertIn('return "run-" + Hex(text)[..16];', source)
        self.assertIn("Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant()", source)

    def test_the_run_is_asked_at_the_door_of_one_run_with_the_key_of_that_door(self):
        why = "A newer assessment of this card exists (run run-5190155c589a0637)."
        door = Door({(3, self.OLDER): record(3, state="Superseded", id=self.OLDER, revision=23, promptVersion="assessment-v11", stopped=why)})
        code, said = read(self.ask(expectState="Superseded"), door)
        self.assertEqual(code, 0, said)
        self.assertEqual(door.asked, [("GET", f"https://{HOST}/api/runs/3/{self.OLDER}", RUN_KEY, None)])
        self.assertEqual(f"SYSTEM 3: the assessment that was started at revision 23 with assessment-v11 (run {self.OLDER})", said[0])
        self.assertTrue(said[1].startswith(f"  run {self.OLDER} | state Superseded | prompt assessment-v11 |"), said[1])
        self.assertEqual(f"  stopped: {why}", said[2])
        self.assertIn("  interface: the record is what interfaces/openapi.json says a run record is", said)
        self.assertEqual("READ: 1 system(s), 0 not as expected.", said[-1])
        self.assertNotIn(RUN_KEY, "\n".join(said + door.knocked))

    def test_the_door_of_one_run_is_knocked_at_without_a_key_too(self):
        asked = []

        def knock(url):
            asked.append(url)
            return 401

        door = Door({(4, False): record(4), (3, self.OLDER): record(3, id=self.OLDER, revision=23, promptVersion="assessment-v11")})
        request = self.ask()
        request["systems"].insert(0, {"workItemId": 4})
        code, _ = read(request, door, knock)
        self.assertEqual(code, 0)
        self.assertEqual(asked, [f"https://{HOST}/api/systems/4/assessment", f"https://{HOST}/api/runs/3/{self.OLDER}"])
        self.assertEqual(door.knocked, ["DOOR: a call without a key is refused (401).",
                                        "DOOR: a call without a key is refused at the door of one run too (401)."])

    def test_a_door_of_one_run_that_answers_without_a_key_is_a_failure(self):
        door = Door({(3, self.OLDER): record(3, id=self.OLDER, revision=23, promptVersion="assessment-v11")})
        code, said = read(self.ask(), door, knock=lambda url: 200 if "/api/runs/" in url else 401)
        self.assertEqual(code, 1)
        self.assertIn("FAILED: the door of one run answered 200 to a call without a key. It must refuse it.", said)
        self.assertEqual("READ: 1 system(s), 0 not as expected.", said[-1])

    def test_a_request_for_the_latest_assessment_alone_never_goes_to_the_door_of_one_run(self):
        asked = []
        door = Door({(4, False): record(4)})
        code, _ = read({"reason": REASON, "systems": [{"workItemId": 4}]}, door, knock=lambda url: asked.append(url) or 401, run_key=None)
        self.assertEqual(code, 0)
        self.assertEqual(asked, [f"https://{HOST}/api/systems/4/assessment"])
        self.assertEqual([url for _, url, _, _ in door.asked], [f"https://{HOST}/api/systems/4/assessment"])

    def test_no_run_at_that_revision_is_said_and_is_a_failure_only_when_a_state_is_expected(self):
        code, said = read(self.ask(), Door({}))
        self.assertEqual(code, 0)
        self.assertIn("  nothing on record: No run with that id is on record for that work item.", said)
        code, said = read(self.ask(expectState="Superseded"), Door({}))
        self.assertEqual(code, 1)
        self.assertIn("  FAILED: the request expects a run in state Superseded.", said)

    def test_an_answer_that_is_not_the_run_that_was_asked_for_is_a_failure(self):
        for wrong in (dict(id="run-0123456789abcdef"), dict(workItemId=4), dict(revision=25), dict(evaluation={"label": "ops-1/3/1"})):
            with self.subTest(wrong=wrong):
                held = dict(id=self.OLDER, revision=23, promptVersion="assessment-v11")
                held.update(wrong)
                work_item = held.pop("workItemId", 3)
                code, said = read(self.ask(), Door({(3, self.OLDER): record(work_item, **held)}))
                self.assertEqual(code, 1)
                self.assertIn("  FAILED: the answer is not the record of the run that was asked for.", said)

    def test_another_state_than_the_expected_one_is_a_failure(self):
        door = Door({(3, self.OLDER): record(3, state="DraftPendingApproval", id=self.OLDER, revision=23, promptVersion="assessment-v11")})
        code, said = read(self.ask(expectState="Superseded"), door)
        self.assertEqual(code, 1)
        self.assertIn("  FAILED: the request expects state Superseded, and the run is DraftPendingApproval.", said)

    def test_without_the_key_of_the_door_of_one_run_nothing_is_asked_there(self):
        door = Door({})
        code, said = read(self.ask(), door, run_key=None)
        self.assertEqual(code, 1)
        self.assertEqual(door.asked, [])
        self.assertIn("  FAILED: a run is asked for by its revision, and the workflow gave no key for the door of one run.", said)

    def test_what_such_an_entry_of_a_request_may_not_say(self):
        for change, word in (
                (dict(revision=0), "revision"), (dict(revision="23"), "revision"), (dict(revision=True), "revision"), (dict(revision=2.5), "revision"),
                (dict(promptVersion=""), "promptVersion"), (dict(promptVersion="assessment v11"), "promptVersion"),
                (dict(promptVersion="../x"), "promptVersion"), (dict(promptVersion=11), "promptVersion"),
                (dict(approved=True), "approved"), (dict(approved=False), "approved")):
            with self.subTest(change=change), self.assertRaises(SystemExit) as stopped:
                run_read.check_request(self.ask(**change))
            self.assertIn(word, str(stopped.exception))
        # The two come together: a revision without a prompt version names no run, and the other way round.
        for system in ({"workItemId": 3, "revision": 23}, {"workItemId": 3, "promptVersion": "assessment-v11"}):
            with self.subTest(system=system), self.assertRaises(SystemExit) as stopped:
                run_read.check_request({"reason": REASON, "systems": [system]})
            self.assertIn("come together", str(stopped.exception))

    def test_the_latest_assessment_and_a_run_by_its_revision_of_one_card_are_two_reads(self):
        request = self.ask()
        request["systems"] += [{"workItemId": 3}, {"workItemId": 3, "revision": 25, "promptVersion": "assessment-v11"}]
        run_read.check_request(request)
        request["systems"].append({"workItemId": 3, "revision": 23, "promptVersion": "assessment-v11"})
        with self.assertRaises(SystemExit) as stopped:
            run_read.check_request(request)
        self.assertIn("twice the same way", str(stopped.exception))


class WhenTheJobIsRed(unittest.TestCase):
    def test_a_system_without_an_assessment_is_said_and_is_not_a_failure(self):
        door = Door({(9, False): (404, "No assessment of work item 9 is on record.\n")})
        code, said = read({"reason": REASON, "systems": [{"workItemId": 9}]}, door)
        self.assertEqual(code, 0)
        self.assertIn("  nothing on record: No assessment of work item 9 is on record.", said)
        self.assertEqual(said[-1], "READ: 1 system(s), 0 not as expected.")

    def test_a_system_without_an_assessment_is_a_failure_when_a_state_is_expected(self):
        door = Door({(9, True): (404, "No approved assessment of work item 9 is on record.")})
        code, said = read({"reason": REASON, "systems": [{"workItemId": 9, "approved": True, "expectState": "Approved"}]}, door)
        self.assertEqual(code, 1)
        self.assertIn("  FAILED: the request expects a run in state Approved.", said)

    def test_another_state_than_the_expected_one_is_a_failure_after_the_record_is_shown(self):
        door = Door({(4, False): record(4, state="DraftPendingApproval")})
        code, said = read({"reason": REASON, "systems": [{"workItemId": 4, "expectState": "Approved"}]}, door)
        self.assertEqual(code, 1)
        self.assertTrue(any(line.startswith("  run run-0123456789abcdef | state DraftPendingApproval") for line in said))
        self.assertIn("  FAILED: the request expects state Approved, and the run is DraftPendingApproval.", said)

    def test_the_expected_state_holds(self):
        door = Door({(4, False): record(4)})
        code, said = read({"reason": REASON, "systems": [{"workItemId": 4, "expectState": "Approved"}]}, door)
        self.assertEqual(code, 0)
        self.assertFalse(any("FAILED" in line for line in said))

    def test_the_number_of_files_read_as_evidence_that_the_request_expects_holds_or_the_job_is_red(self):
        files = [evidence_file("peer-review.md", read=True), evidence_file("notes.txt", read=False, not_read="It holds no text.")]
        door = Door({(4, False): record(4, artefacts=files)})
        code, said = read({"reason": REASON, "systems": [{"workItemId": 4, "expectFilesRead": 1}]}, door)
        self.assertEqual(code, 0, said)
        self.assertFalse(any("FAILED" in line for line in said))

        code, said = read({"reason": REASON, "systems": [{"workItemId": 4, "expectFilesRead": 2}]}, door)
        self.assertEqual(code, 1)
        self.assertIn("  FAILED: the request expects 2 file(s) read as evidence, and the judge read 1.", said)
        self.assertEqual(said[-1], "READ: 1 system(s), 1 not as expected.")

    def test_files_expected_as_evidence_on_a_run_of_a_prompt_that_reads_none_is_a_failure_that_says_so(self):
        door = Door({(4, False): record(4, artefacts=[evidence_file("peer-review.md")])})
        code, said = read({"reason": REASON, "systems": [{"workItemId": 4, "expectFilesRead": 1}]}, door)
        self.assertEqual(code, 1)
        self.assertIn("  FAILED: the request expects 1 file(s) read as evidence, and the record does not say that the judge read files: "
                      "the run is of a prompt that reads none, or the card had no file.", said)

    def test_a_card_whose_files_were_all_left_unread_holds_an_expectation_of_none(self):
        door = Door({(4, False): record(4, artefacts=[evidence_file("assessment.pdf", read=False, not_read="Only a text file is read.")])})
        code, said = read({"reason": REASON, "systems": [{"workItemId": 4, "expectFilesRead": 0}]}, door)
        self.assertEqual(code, 0, said)

    def test_a_record_that_differs_from_the_published_interface_is_a_failure_and_says_where(self):
        held = record(4, decision=dict(DECISION, kind="Approved"), surprise=1)
        del held["eventId"]
        door = Door({(4, False): held})
        code, said = read({"reason": REASON, "systems": [{"workItemId": 4}]}, door)
        self.assertEqual(code, 1)
        # The record is shown first, then each place it differs.
        self.assertTrue(any(line.startswith("  run run-0123456789abcdef") for line in said))
        at = said.index("  FAILED: the record differs from the published interface (interfaces/openapi.json, RunRecord) in 3 place(s):")
        self.assertEqual(sorted(said[at + 1: at + 4]), [
            '    $.decision.kind: "Approved" is not one of "approved", "rejected"',
            '    $: has no "eventId"',
            '    $: holds "surprise", which the interface does not name',
        ])
        self.assertNotIn("  interface: the record is what interfaces/openapi.json says a run record is", said)
        self.assertEqual(said[-1], "READ: 1 system(s), 1 not as expected.")

    def test_a_system_that_fails_twice_is_counted_once(self):
        held = record(4, state="DraftPendingApproval", surprise=1)
        door = Door({(4, False): held, (5, False): record(5)})
        code, said = read({"reason": REASON, "systems": [{"workItemId": 4, "expectState": "Approved"}, {"workItemId": 5}]}, door)
        self.assertEqual(code, 1)
        self.assertEqual(sum(1 for line in said if line.startswith("  FAILED: ")), 2)
        self.assertEqual(said[-1], "READ: 2 system(s), 1 not as expected.")

    def test_a_long_list_of_differences_is_cut_and_says_how_many_more(self):
        held = record(4, findings=[dict(finding(number, "met", "high"), result="fine") for number in range(1, 16)])
        door = Door({(4, False): held})
        _, said = read({"reason": REASON, "systems": [{"workItemId": 4}]}, door)
        at = said.index("  FAILED: the record differs from the published interface (interfaces/openapi.json, RunRecord) in 15 place(s):")
        self.assertEqual(said[at + 1], '    $.findings[0].result: "fine" is not one of "met", "partially met", "not met", "not applicable", "unable to determine"')
        self.assertEqual(said[at + run_read.MAX_DIFFERENCES + 1], "    and 3 more")
        self.assertFalse(said[at + run_read.MAX_DIFFERENCES + 2].startswith("    $"))

    def test_a_record_from_before_with_only_its_first_names_is_still_what_the_interface_says(self):
        # The names a record had from the start. The later ones are absent on a record of an earlier build.
        held = {name: value for name, value in record(4).items() if name in (
            "id", "workItemId", "revision", "phase", "promptVersion", "state", "eventId", "requestedBy", "createdAt", "updatedAt")}
        door = Door({(4, False): held})
        code, said = read({"reason": REASON, "systems": [{"workItemId": 4}]}, door)
        self.assertEqual(code, 0)
        self.assertIn("  interface: the record is what interfaces/openapi.json says a run record is", said)

    def test_the_interface_can_be_handed_in_and_is_the_one_used(self):
        closed = {"components": {"schemas": {"RunRecord": {"type": "object", "properties": {}, "additionalProperties": False}}}}
        said = []
        code = run_read.run(
            run_read.check_request({"reason": REASON, "systems": [{"workItemId": 4}]}), HOST, KEY,
            call=Door({(4, False): record(4)}), say=said.append, sleep=lambda seconds: None, interface=closed,
            knock=lambda url: 401)
        self.assertEqual(code, 1)
        self.assertTrue(any(line.startswith("  FAILED: the record differs from the published interface") for line in said))

    def test_a_door_that_refuses_is_a_failure_and_the_other_systems_are_still_read(self):
        door = Door({(4, False): (401, "Unauthorized"), (5, False): record(5)})
        code, said = read({"reason": REASON, "systems": [{"workItemId": 4}, {"workItemId": 5}]}, door)
        self.assertEqual(code, 1)
        self.assertIn("  FAILED: the door answered 401: Unauthorized", said)
        self.assertIn("SYSTEM 5: latest assessment", said)
        self.assertEqual(said[-1], "READ: 2 system(s), 1 not as expected.")

    def test_a_door_that_does_not_answer_is_asked_again_and_then_is_a_failure(self):
        door = Door({(4, False): (503, "busy")})
        code, said = read({"reason": REASON, "systems": [{"workItemId": 4}]}, door)
        self.assertEqual(code, 1)
        self.assertEqual(len(door.asked), 3)
        self.assertIn("  FAILED: the door answered 503: busy", said)

    def test_an_answer_that_is_not_a_record_of_this_system_is_a_failure(self):
        for answer in (record(5), record(4, evaluation={"label": "ops-1/4/1"}), ["not", "a", "record"], (200, "<html>")):
            door = Door({(4, False): answer})
            code, said = read({"reason": REASON, "systems": [{"workItemId": 4}]}, door)
            self.assertEqual(code, 1, answer)
            self.assertTrue(any(line.startswith("  FAILED: ") for line in said), answer)


REVIEW = "study-room-booking-suspender-with-files/review-of-suspensions-2026-third-quarter.md"
CONSULTATIONS = "study-room-booking-suspender-with-files/record-of-consultations.txt"


def file_text(name, text, **changed):
    """The text of one file as the evidence file keeps it (the schema FileText of the interface)."""
    held = {"file": f"file {name} (SHA-256 4229e7ab7694)", "characters": len(text),
            "sha256": hashlib.sha256(text.encode("utf-8")).hexdigest(), "text": text}
    held.update(changed)
    return held


def evidence_of(run, *texts, **changed):
    held = {"runId": run["id"], "workItemId": run["workItemId"], "revision": run["revision"],
            "filesRead": [text["file"] for text in texts], "fileTexts": list(texts)}
    held.update(changed)
    return held


class TheWordsOfAFileTheJudgeWasGiven(unittest.TestCase):
    """From version 0.16.0 of the interface the evidence file keeps the text of each file the
    judge was given. For a Word file or a PDF that is the text the hub took out of it. A read
    holds its words against a file of the register."""

    REGISTER_REVIEW = run_read.register_text(REVIEW)
    REGISTER_CONSULTATIONS = run_read.register_text(CONSULTATIONS)

    def as_a_document_gives_it(self, text):
        """The same words as a document gives them: no sign of a heading, and other line ends."""
        return " \n".join(re.sub(r"^# ", "", line) for line in text.split("\n") if line.strip())

    def read_with(self, expected, *texts, run=None, **changed):
        run = run or record(work_item=14)
        door = Door({(14, False): run}, {(14, False): evidence_of(run, *texts, **changed)})
        return (*read({"reason": REASON, "systems": [{"workItemId": 14, "expectWordsOf": expected}]}, door), door)

    def test_the_register_text_of_the_tests_is_a_document_with_a_heading(self):
        self.assertTrue(self.REGISTER_REVIEW.startswith("# Review of study room suspensions"))
        self.assertGreater(len(run_read.words_of(self.REGISTER_REVIEW)), 150)
        self.assertNotIn("#", self.as_a_document_gives_it(self.REGISTER_REVIEW))

    def test_the_request_names_files_of_the_card_and_files_of_the_register(self):
        def refuse(words):
            with self.assertRaises(SystemExit) as stopped:
                run_read.check_request({"reason": REASON, "systems": [{"workItemId": 14, "expectWordsOf": words}]})
            return str(stopped.exception)

        for wrong in ({}, [], "review.pdf", {"review.pdf": 7}, {" ": REVIEW}, {str(n): REVIEW for n in range(11)}):
            self.assertIn("\"expectWordsOf\" must name 1 to 10 files of the card", refuse(wrong), wrong)
        for wrong in ("review.md", "no-such-entry/review.md", "study-room-booking-suspender-with-files/no-such-file.md",
                      "study-room-booking-suspender/anything.md", "../register/x", "study-room-booking-suspender-with-files/a/b"):
            self.assertIn("the register has no such file of an entry", refuse({"review.pdf": wrong}), wrong)
        run_read.check_request({"reason": REASON, "systems": [{"workItemId": 14, "expectWordsOf": {"review.pdf": REVIEW, "c.docx": CONSULTATIONS}}]})

    def test_a_file_of_the_register_is_found_in_either_folder_and_only_as_a_file_an_entry_carries(self):
        with tempfile.TemporaryDirectory() as folder:
            register = Path(folder)
            (register / "off-board").mkdir()
            (register / "off-board" / "an-entry.json").write_text(json.dumps({"files": [{"name": "a.md", "text": "Off the board."}]}), encoding="utf-8")
            (register / "on-the-board.json").write_text(json.dumps({"files": [{"name": "b.txt", "text": "On the board."}]}), encoding="utf-8")
            (register / "no-files.json").write_text(json.dumps({"title": "T"}), encoding="utf-8")
            (register / "broken.json").write_text("{", encoding="utf-8")
            self.assertEqual("Off the board.", run_read.register_text("an-entry/a.md", register))
            self.assertEqual("On the board.", run_read.register_text("on-the-board/b.txt", register))
            for missing in ("an-entry/b.txt", "no-files/a.md", "broken/a.md", "nothing/a.md", "an-entry", 7, None):
                self.assertIsNone(run_read.register_text(missing, register), missing)

    def test_the_words_of_a_document_are_the_words_of_the_register_whatever_its_lines_and_headings(self):
        review = self.as_a_document_gives_it(self.REGISTER_REVIEW)
        consultations = self.as_a_document_gives_it(self.REGISTER_CONSULTATIONS)
        code, said, door = self.read_with(
            {"review.pdf": REVIEW, "record of consultations.docx": CONSULTATIONS},
            file_text("review.pdf", review), file_text("record of consultations.docx", consultations))
        self.assertEqual(0, code, said)
        words = len(run_read.words_of(review))
        self.assertIn(
            f"  the text the judge was given of review.pdf: {len(review)} characters, {words} words, "
            f"SHA-256 {hashlib.sha256(review.encode('utf-8')).hexdigest()[:12]}. Word for word the words of {REVIEW} of the register.", said)
        self.assertEqual(1, sum("of record of consultations.docx" in line and "Word for word" in line for line in said))
        self.assertEqual("READ: 1 system(s), 0 not as expected.", said[-1])
        # The evidence file is asked of the same door with the same key, after the record. No word of a text is printed.
        self.assertEqual(
            [("GET", f"https://{HOST}/api/systems/14/assessment", KEY, None), ("GET", f"https://{HOST}/api/systems/14/assessment?evidence=true", KEY, None)],
            door.asked)
        self.assertFalse([line for line in said if "Northgate" in line])

    def test_the_evidence_file_of_an_approved_run_and_of_a_run_by_its_revision_is_asked_at_its_own_door(self):
        review = self.as_a_document_gives_it(self.REGISTER_REVIEW)
        approved = record(work_item=14)
        door = Door({(14, True): approved}, {(14, True): evidence_of(approved, file_text("review.pdf", review))})
        code, said = read({"reason": REASON, "systems": [{"workItemId": 14, "approved": True, "expectWordsOf": {"review.pdf": REVIEW}}]}, door)
        self.assertEqual(0, code, said)
        self.assertEqual(f"https://{HOST}/api/systems/14/assessment?approved=true&evidence=true", door.asked[-1][1])

        named = run_read.run_id_of(14, 3, "assessment-v15")
        older = record(work_item=14, id=named, revision=3, promptVersion="assessment-v15")
        door = Door({(14, named): older}, {(14, named): evidence_of(older, file_text("review.pdf", review))})
        code, said = read({"reason": REASON, "systems": [
            {"workItemId": 14, "revision": 3, "promptVersion": "assessment-v15", "expectWordsOf": {"review.pdf": REVIEW}}]}, door)
        self.assertEqual(0, code, said)
        self.assertEqual(("GET", f"https://{HOST}/api/runs/14/{named}?evidence=true", RUN_KEY, None), door.asked[-1])

    def test_a_word_that_differs_is_a_failure_that_says_where_and_no_more_of_the_text(self):
        review = self.as_a_document_gives_it(self.REGISTER_REVIEW)
        words = review.split(" ")
        at = next(index for index, word in enumerate(words) if word == "212")
        changed = " ".join(words[:at] + ["221"] + words[at + 1:])
        code, said, _ = self.read_with({"review.pdf": REVIEW}, file_text("review.pdf", changed))
        self.assertEqual(1, code)
        place = run_read.words_of(changed).index("221") + 1
        self.assertIn(
            f"  FAILED: the text the judge was given of review.pdf is not the words of {REVIEW}: word {place} is "
            "\"221\" in the evidence file and \"212\" in the register.", said)
        self.assertEqual("READ: 1 system(s), 1 not as expected.", said[-1])
        self.assertFalse([line for line in said if "suspender made" in line])

    def test_a_text_that_ends_early_or_goes_on_is_a_failure_that_says_how_far_the_two_are_the_same(self):
        review = self.as_a_document_gives_it(self.REGISTER_REVIEW)
        whole = len(run_read.words_of(review))
        cut = " ".join(run_read.words_of(review)[:40])
        code, said, _ = self.read_with({"review.pdf": REVIEW}, file_text("review.pdf", cut))
        self.assertEqual(1, code)
        self.assertIn(
            f"  FAILED: the text the judge was given of review.pdf is not the words of {REVIEW}: it has 40 words and the register "
            f"has {whole}. They are the same up to word 40.", said)
        code, said, _ = self.read_with({"review.pdf": REVIEW}, file_text("review.pdf", review + " One more."))
        self.assertEqual(1, code)
        self.assertIn(f"it has {whole + 2} words and the register has {whole}. They are the same up to word {whole}.", " ".join(said))

    def test_a_file_the_evidence_file_keeps_no_text_of_is_a_failure_that_names_the_ones_it_keeps(self):
        review = self.as_a_document_gives_it(self.REGISTER_REVIEW)
        code, said, _ = self.read_with({"review.docx": REVIEW}, file_text("review.pdf", review), file_text("another.md", "Another."))
        self.assertEqual(1, code)
        self.assertIn("  FAILED: the evidence file keeps no text of review.docx. It keeps the text of: another.md, review.pdf.", said)
        code, said, _ = self.read_with({"review.docx": REVIEW})
        self.assertIn("  FAILED: the evidence file keeps no text of review.docx. It keeps the text of: no file.", said)

    def test_an_evidence_file_without_the_texts_is_a_failure_that_says_what_it_can_mean(self):
        for texts in (None, "none"):
            code, said, _ = self.read_with({"review.pdf": REVIEW}, fileTexts=texts)
            self.assertEqual(1, code)
            self.assertIn(
                "  FAILED: the evidence file keeps no text of a file. The run is of a prompt that reads no file, or of a hub "
                "from before version 0.16.0 of the interface.", said)

    def test_a_length_or_a_hash_that_is_not_the_one_of_the_text_is_a_failure(self):
        review = self.as_a_document_gives_it(self.REGISTER_REVIEW)
        for changed in ({"characters": len(review) + 1}, {"sha256": "0" * 64}, {"text": 7}):
            code, said, _ = self.read_with({"review.pdf": REVIEW}, {**file_text("review.pdf", review), **changed})
            self.assertEqual(1, code, changed)
            self.assertIn("  FAILED: the evidence file gives of review.pdf another length or another hash than the text it keeps has.", said)

    def test_an_answer_that_is_not_the_evidence_file_of_the_run_is_a_failure(self):
        review = self.as_a_document_gives_it(self.REGISTER_REVIEW)
        code, said, _ = self.read_with({"review.pdf": REVIEW}, file_text("review.pdf", review), runId="run-ffffffffffffffff")
        self.assertEqual(1, code)
        self.assertIn("  FAILED: the answer is not the evidence file of this run.", said)

        run = record(work_item=14)
        for answer, line in (((404, "No evidence file."), "  FAILED: the door answered 404 for the evidence file: No evidence file."),
                             ((200, "not json"), "  FAILED: the answer is not the evidence file of this run."),
                             ((200, "[1]"), "  FAILED: the answer is not the evidence file of this run.")):
            door = Door({(14, False): run}, {(14, False): answer})
            code, said = read({"reason": REASON, "systems": [{"workItemId": 14, "expectWordsOf": {"review.pdf": REVIEW}}]}, door)
            self.assertEqual(1, code, answer)
            self.assertIn(line, said)

    def test_a_read_that_names_no_file_asks_for_no_evidence_file(self):
        door = Door({(14, False): record(work_item=14)})
        code, said = read({"reason": REASON, "systems": [{"workItemId": 14}]}, door)
        self.assertEqual(0, code, said)
        self.assertEqual(1, len(door.asked))


class TheKnockWithoutAKey(unittest.TestCase):
    """Before it reads, the script asks the door once with no key at all. The door must refuse."""

    def knocking(self, status, systems=({"workItemId": 6}, {"workItemId": 4})):
        asked = []

        def knock(url):
            asked.append(url)
            return status

        door = Door({(6, False): record(6), (4, False): record(4)})
        code, said = read({"reason": REASON, "systems": list(systems)}, door, knock)
        return code, said, door, asked

    def test_the_door_is_asked_once_without_a_key_before_any_read(self):
        code, said, door, asked = self.knocking(401)
        self.assertEqual(code, 0)
        # Once, at the door of the first system the request names, and not through the call that holds the key.
        self.assertEqual(asked, [f"https://{HOST}/api/systems/6/assessment"])
        self.assertEqual(door.knocked, ["DOOR: a call without a key is refused (401)."])
        self.assertEqual(len(door.asked), 2)

    def test_the_line_about_the_knock_comes_first(self):
        said = []
        run_read.run(
            run_read.check_request({"reason": REASON, "systems": [{"workItemId": 4}]}), HOST, KEY,
            call=Door({(4, False): record(4)}), say=said.append, sleep=lambda seconds: None, knock=lambda url: 401)
        self.assertEqual(said[0], "DOOR: a call without a key is refused (401).")
        self.assertEqual(said[1], "SYSTEM 4: latest assessment")

    def test_a_refusal_as_forbidden_is_a_refusal(self):
        code, _, door, _ = self.knocking(403)
        self.assertEqual(code, 0)
        self.assertEqual(door.knocked, ["DOOR: a call without a key is refused (403)."])

    def test_a_door_that_answers_without_a_key_is_a_failure_even_when_every_read_is_fine(self):
        for status in (200, 404, 400, 302):
            code, said, door, _ = self.knocking(status)
            self.assertEqual(code, 1, status)
            self.assertEqual(said[0], f"FAILED: the door answered {status} to a call without a key. It must refuse it.")
            # The reads still happen, so the log shows what the open door holds.
            self.assertEqual(said[-1], "READ: 2 system(s), 0 not as expected.")
            self.assertEqual(door.knocked, [])

    def test_a_knock_that_gets_no_answer_shows_nothing_and_is_said(self):
        for status in (0, 500, 503):
            code, _, door, _ = self.knocking(status)
            self.assertEqual(code, 0, status)
            self.assertEqual(door.knocked, [
                f"DOOR: the call without a key got no answer from the door ({status}), so this read does not show that it is refused."])

    def test_the_knock_sends_no_key_and_no_header_of_its_own(self):
        sent = []

        class Answer:
            status = 204

            def __enter__(self):
                return self

            def __exit__(self, *details):
                return False

        def opened(request, timeout):
            sent.append((request.get_method(), request.full_url, dict(request.header_items()), request.data, timeout))
            return Answer()

        original = run_read.urllib.request.urlopen
        run_read.urllib.request.urlopen = opened
        try:
            self.assertEqual(run_read.knock(f"https://{HOST}/api/systems/6/assessment"), 204)
        finally:
            run_read.urllib.request.urlopen = original
        self.assertEqual(sent, [("GET", f"https://{HOST}/api/systems/6/assessment", {}, None, 60)])

    def test_the_knock_gives_the_status_of_a_refusal_and_0_when_nothing_answers(self):
        import urllib.error

        def refused(request, timeout):
            raise urllib.error.HTTPError(request.full_url, 401, "Unauthorized", {}, None)

        def silent(request, timeout):
            raise urllib.error.URLError("no route")

        def slow(request, timeout):
            raise TimeoutError("timed out")

        original = run_read.urllib.request.urlopen
        try:
            for stand_in, status in ((refused, 401), (silent, 0), (slow, 0)):
                run_read.urllib.request.urlopen = stand_in
                self.assertEqual(run_read.knock(f"https://{HOST}/api/systems/6/assessment"), status)
        finally:
            run_read.urllib.request.urlopen = original


class TheWorkflow(unittest.TestCase):
    WORKFLOW = (ROOT / ".github" / "workflows" / "read.yml").read_text(encoding="utf-8")

    def test_it_runs_on_a_change_of_the_request_file_and_on_nothing_else(self):
        self.assertIn("    paths:\n      - 'ops/read.json'\n", self.WORKFLOW)
        self.assertEqual(self.WORKFLOW.count("      - '"), 1)

    def test_it_reads_the_key_of_the_door_it_calls_masks_it_and_runs_the_script(self):
        self.assertIn("--function-name ReadLatestAssessment --query default -o tsv", self.WORKFLOW)
        self.assertIn('echo "::add-mask::$READ_KEY"', self.WORKFLOW)
        self.assertIn("python3 ops/run_read.py ops/read.json", self.WORKFLOW)
        self.assertLess(self.WORKFLOW.index("::add-mask::"), self.WORKFLOW.index("python3 ops/run_read.py"))

    def test_it_reads_the_key_of_the_door_of_one_run_too_and_masks_it_before_the_script(self):
        # Each door has a key of its own. A run that is asked for by its revision is read at
        # the door of one run, so the step holds that key too, and neither is ever printed.
        self.assertIn("--function-name ReadRun --query default -o tsv", self.WORKFLOW)
        self.assertIn('echo "::add-mask::$READ_RUN_KEY"', self.WORKFLOW)
        self.assertLess(self.WORKFLOW.index('echo "::add-mask::$READ_RUN_KEY"'), self.WORKFLOW.index("python3 ops/run_read.py"))
        self.assertIn("export READ_HOST READ_KEY READ_RUN_KEY", self.WORKFLOW)
        self.assertEqual(2, self.WORKFLOW.count("::add-mask::"))
        source = (ROOT / "src" / "Gatehouse.Intake" / "ReadRunFunction.cs").read_text(encoding="utf-8")
        self.assertIn('[Function("ReadRun")]', source)
        self.assertIn('Route = "runs/{workItemId:long}/{runId}"', source)

    def test_it_waits_for_a_running_deploy_and_holds_no_secret(self):
        self.assertIn("Wait until no deploy is running", self.WORKFLOW)
        self.assertNotIn("secrets.", self.WORKFLOW)
        self.assertIn("contents: read", self.WORKFLOW)

    def test_the_door_the_workflow_names_is_a_function_of_the_intake(self):
        source = (ROOT / "src" / "Gatehouse.Intake" / "ReadRunFunction.cs").read_text(encoding="utf-8")
        self.assertIn('[Function("ReadLatestAssessment")]', source)
        self.assertIn('Route = "systems/{workItemId:long}/assessment"', source)
        self.assertIn("AuthorizationLevel.Function", source)


if __name__ == "__main__":
    unittest.main()

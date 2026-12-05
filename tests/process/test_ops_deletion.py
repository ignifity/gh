"""The deletion workflow's script: the request file, the preview, the delete that is locked to
it, the read back, and when the job is red. A fake stands in for the doors of the Intake and
for the hub: it holds the run records of one system and deletes them only as the hub would."""
import hashlib
import json
import sys
import tempfile
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "ops"))

import interface_check  # noqa: E402
import run_deletion  # noqa: E402

ASK_KEY = "not-a-real-ask-key-0000"
READ_KEY = "not-a-real-read-key-1111"
LATEST_KEY = "not-a-real-latest-key-2222"
CARD = 14
EVIDENCE = "https://gatehouseevidence.blob.core.windows.net/evidence/"
PREVIEW = {"workItemId": CARD, "mode": "preview", "reason": "a test"}


def held(run_id, state, minute, evaluation=None, decision=None):
    """One run record of the system, as the fake hub holds it."""
    return {"id": run_id, "state": state, "createdAt": f"2026-11-11T15:{minute:02d}:00+00:00",
            "updatedAt": f"2026-11-11T15:{minute + 4:02d}:00+00:00", "evaluation": evaluation, "decision": decision}


RECORDS = [
    held("run-000000000000000a", "Rejected", 0, decision="rejected"),
    held("run-000000000000000b", "Approved", 30, decision="approved"),
    held("run-000000000000000c", "Evaluated", 50, evaluation="ops-43044521233-1/run 1"),
]


def fingerprint_of(records):
    """The fake's own fingerprint. The script never makes one: it only holds two against each other."""
    text = "|".join(f"{one['id']}/{one['state']}/{one['updatedAt']}" for one in sorted(records, key=lambda one: one["id"]))
    return "del-" + hashlib.sha256(f"{CARD}|{text}".encode()).hexdigest()[:16]


class Doors:
    """Stands in for the Intake and the hub. A request walks: not there (404), Drafting, then its
    end. A delete whose fingerprint is the one the records give deletes them, apart from the ones
    in `stays`. `added` is a run that appears after the first preview was asked for."""

    def __init__(self, records=RECORDS, ask_status=202, never_ends=False, stays=(), added=None, stopped=None,
                 still_readable=(), read_back=404, latest=404, extra=None, another_list=False, unmarked=()):
        self.another_list, self.unmarked = another_list, unmarked
        self.records = [dict(one) for one in records]
        self.ask_status, self.never_ends, self.stays, self.added = ask_status, never_ends, stays, added
        self.stopped, self.still_readable, self.read_back, self.latest, self.extra = stopped, still_readable, read_back, latest, extra
        self.asked, self.reads, self.keys_seen, self.requests, self.docs = [], {}, set(), {}, {}

    def __call__(self, method, url, key, body=None, timeout=60):
        door = url.rsplit("/api/", 1)[1].split("/")[0]
        self.keys_seen.add((method, door, key))
        if method == "POST":
            assert door == "deletions", url
            self.asked.append(body)
            if self.ask_status != 202:
                return self.ask_status, "mode must be preview or delete"
            run_id = "run-" + hashlib.sha256((body["mode"] + body["label"]).encode()).hexdigest()[:16]
            self.requests[run_id] = body
            return 202, json.dumps({"runId": run_id, "read": f"/api/runs/0/{run_id}"})

        if door == "systems":
            assert url.endswith(f"/api/systems/{CARD}/assessment"), url
            return self.latest, ("{}" if self.latest == 200 else "No assessment of work item 14 is on record.")

        assert door == "runs", url
        work_item, run_id = url.rsplit("/api/runs/", 1)[1].split("/")
        if work_item == str(CARD):
            # A read back of one run of the system, after a delete.
            if run_id in self.still_readable or any(one["id"] == run_id for one in self.records):
                return 200, json.dumps({"id": run_id})
            return self.read_back, "No run"

        assert work_item == "0", url  # the record of a deletion is under work item id 0
        seen = self.reads.get(run_id, 0)
        self.reads[run_id] = seen + 1
        if seen == 0:
            return 404, "No run"
        if seen == 1 or self.never_ends:
            return 200, json.dumps(self.record(run_id, "Drafting"))
        return 200, json.dumps(self.end(run_id))

    def record(self, run_id, state, listed=(), fingerprint=None, stopped=None):
        asked = self.requests[run_id]
        doc = {
            "id": run_id, "workItemId": 0, "revision": 0, "phase": 0, "promptVersion": "deletion", "state": state,
            "eventId": "deletion-" + run_id, "requestedBy": {"id": None, "name": asked["requestedBy"]},
            "createdAt": "2026-11-12T02:00:00+00:00", "updatedAt": "2026-11-12T02:00:01+00:00",
            "hubCommit": "21bb858f3a0c9d4e5f60718293a4b5c6d7e8f901",
            "deletion": {
                "workItemId": asked["workItemId"], "mode": asked["mode"], "label": asked["label"],
                "fingerprint": fingerprint, "expected": asked.get("expect"), "records": list(listed),
                "kept": [f"{EVIDENCE}assessments/{one['id']}-0123456789ab.json" for one in listed], "stopped": stopped},
        }
        if self.extra:
            doc.update(self.extra)
        return doc

    def end(self, run_id):
        """What the hub does with the request, once, and the record it leaves."""
        if run_id in self.docs:
            return self.docs[run_id]
        asked = self.requests[run_id]
        listed = [dict(one, deleted=False) for one in sorted(self.records, key=lambda one: one["createdAt"])]
        fingerprint = fingerprint_of(self.records)
        if asked["mode"] == "preview":
            doc = self.record(run_id, "Checked", listed, fingerprint)
            if self.added:
                self.records.append(dict(self.added))
                self.added = None
        elif self.stopped or asked.get("expect") != fingerprint:
            doc = self.record(run_id, "Failed", listed, fingerprint,
                              self.stopped or f"The run records give {fingerprint} now, and the request expects {asked.get('expect')}. Nothing was deleted.")
        else:
            for one in listed:
                one["deleted"] = one["id"] not in self.stays and one["id"] not in self.unmarked
            if self.another_list:
                listed[-1]["id"] = "run-00000000000000ee"
            self.records = [one for one in self.records if one["id"] in self.stays]
            doc = self.record(run_id, "Checked", listed, fingerprint)
        self.docs[run_id] = doc
        return doc


class Clock:
    """Time that moves only when the script sleeps."""

    def __init__(self):
        self.now = 0.0

    def __call__(self):
        return self.now

    def sleep(self, seconds):
        self.now += seconds


def go(request, doors, knocked=401, environment=None):
    lines, clock, knocks = [], Clock(), []

    def knock(url):
        knocks.append(url)
        return knocked

    code = run_deletion.run(
        run_deletion.check_request(dict(request)), "intake.invalid", ASK_KEY, READ_KEY, LATEST_KEY,
        call=doors, say=lines.append, sleep=clock.sleep, clock=clock, knock=knock,
        environment={"GITHUB_RUN_ID": "77", "GITHUB_RUN_ATTEMPT": "2"} if environment is None else environment)
    return code, lines, knocks


def delete(expect=None, **more):
    return {**PREVIEW, "mode": "delete", "expect": expect or fingerprint_of(RECORDS), **more}


class Request(unittest.TestCase):
    def test_a_preview_and_a_delete_are_read_with_their_defaults(self):
        self.assertEqual(
            run_deletion.check_request(dict(PREVIEW)),
            {"workItemId": CARD, "mode": "preview", "expect": None, "timeoutMinutes": 10, "reason": "a test"})
        asked = run_deletion.check_request(delete("del-0123456789abcdef", timeoutMinutes=5, reason="  why  "))
        self.assertEqual(
            asked, {"workItemId": CARD, "mode": "delete", "expect": "del-0123456789abcdef", "timeoutMinutes": 5, "reason": "why"})

    def test_a_request_with_a_wrong_part_stops_with_the_part(self):
        for change, named in [
            ({"workItemId": 0}, "workItemId"),
            ({"workItemId": -4}, "workItemId"),
            ({"workItemId": "14"}, "workItemId"),
            ({"workItemId": True}, "workItemId"),
            ({"workItemId": 1.5}, "workItemId"),
            ({"workItemId": None}, "workItemId"),
            ({"mode": "purge"}, "mode"),
            ({"mode": None}, "mode"),
            ({"reason": "  "}, "reason"),
            ({"reason": None}, "reason"),
            ({"timeoutMinutes": 0}, "timeoutMinutes"),
            ({"timeoutMinutes": True}, "timeoutMinutes"),
            ({"timeoutMinutes": 61}, "timeoutMinutes"),
            ({"expect": "del-0123456789abcdef"}, "expect belongs to a delete"),
            ({"mode": "delete"}, "a delete needs expect"),
            ({"mode": "delete", "expect": None}, "a delete needs expect"),
            ({"mode": "delete", "expect": "del-0123"}, "a delete needs expect"),
            ({"mode": "delete", "expect": "del-0123456789ABCDEF"}, "a delete needs expect"),
            ({"mode": "delete", "expect": "del-0123456789abcdef\n"}, "a delete needs expect"),
            ({"mode": "delete", "expect": "run-0123456789abcdef"}, "a delete needs expect"),
            ({"mode": "delete", "expect": 7}, "a delete needs expect"),
            ({"force": True}, "unknown field"),
            ({"workItemIds": [14]}, "unknown field"),
        ]:
            with self.subTest(change=change), self.assertRaises(SystemExit) as stopped:
                run_deletion.check_request({**PREVIEW, **change})
            self.assertIn(named, str(stopped.exception))
        for missing in ("workItemId", "mode", "reason"):
            with self.subTest(missing=missing), self.assertRaises(SystemExit) as stopped:
                run_deletion.check_request({name: value for name, value in PREVIEW.items() if name != missing})
            self.assertIn(missing, str(stopped.exception))
        with self.assertRaises(SystemExit):
            run_deletion.check_request([PREVIEW])

    def test_the_file_is_read_from_its_path(self):
        with tempfile.TemporaryDirectory() as folder:
            path = Path(folder) / "deletion.json"
            path.write_text(json.dumps(PREVIEW), encoding="utf-8")
            self.assertEqual(run_deletion.load_request(path)["workItemId"], CARD)


class Preview(unittest.TestCase):
    def test_a_preview_names_the_records_and_asks_for_no_delete(self):
        doors = Doors()
        code, lines, knocks = go(PREVIEW, doors)

        self.assertEqual(code, 0, lines)
        self.assertEqual(
            doors.asked,
            [{"workItemId": CARD, "mode": "preview", "label": "ops-77.2/preview", "requestedBy": "deletion workflow, run 77"}])
        said = "\n".join(lines)
        self.assertIn("reason: a test", said)
        for one in RECORDS:
            self.assertIn(one["id"], said)
        self.assertIn(f"fingerprint: {fingerprint_of(RECORDS)}", said)
        self.assertIn("  run-000000000000000a | made 2026-11-11 15:00 UTC | last written 2026-11-11 15:04 UTC | Rejected | an assessment of the card | a person rejected it", lines)
        self.assertIn("  run-000000000000000b | made 2026-11-11 15:30 UTC | last written 2026-11-11 15:34 UTC | Approved | an assessment of the card | a person approved it", lines)
        self.assertIn("  run-000000000000000c | made 2026-11-11 15:50 UTC | last written 2026-11-11 15:54 UTC | Evaluated | an evaluation run (ops-43044521233-1/run 1) | no decision", lines)
        self.assertIn(f"PREVIEW: 3 record(s) of work item {CARD}, fingerprint {fingerprint_of(RECORDS)}. Nothing was deleted.", lines)
        self.assertIn("  asked by: deletion workflow, run 77", lines)
        self.assertIn("  code: the hub at commit 21bb858f3a0c9d4e5f60718293a4b5c6d7e8f901", lines)
        self.assertIn("  stays: 3 evidence file(s), written once. The hub does not delete them:", lines)
        self.assertIn(f"      {EVIDENCE}assessments/run-000000000000000a-0123456789ab.json", lines)
        self.assertIn("  interface: the record is what interfaces/openapi.json says a run record is", lines)
        self.assertEqual(lines[-1], "done")
        self.assertNotIn("DELETED", said)
        self.assertNotIn("READ BACK", said)
        self.assertEqual(len(doors.records), 3)
        self.assertEqual(knocks, ["https://intake.invalid/api/deletions"])

    def test_the_first_record_line_is_indented_like_the_others(self):
        _, lines, _ = go(PREVIEW, Doors())
        self.assertEqual(3, len([line for line in lines if line.startswith("  run-00000000000000")]))

    def test_each_key_goes_to_its_own_door_and_no_key_is_printed(self):
        doors = Doors()
        code, lines, _ = go(delete(), doors)

        self.assertEqual(code, 0, lines)
        self.assertEqual(
            doors.keys_seen,
            {("POST", "deletions", ASK_KEY), ("GET", "runs", READ_KEY), ("GET", "systems", LATEST_KEY)})
        said = "\n".join(lines)
        for key in (ASK_KEY, READ_KEY, LATEST_KEY):
            self.assertNotIn(key, said)

    def test_a_system_without_a_record_is_previewed_as_such(self):
        doors = Doors(records=[])
        code, lines, _ = go(PREVIEW, doors)

        self.assertEqual(code, 0, lines)
        self.assertIn(f"PREVIEW: 0 record(s) of work item {CARD}, fingerprint {fingerprint_of([])}. Nothing was deleted.", lines)
        self.assertIn("  stays: no evidence file", lines)

    def test_by_hand_the_request_says_so_and_the_label_is_of_the_moment(self):
        doors = Doors()
        code, _, _ = go(PREVIEW, doors, environment={})

        self.assertEqual(code, 0)
        self.assertEqual(doors.asked[0]["requestedBy"], "run_deletion.py, by hand")
        self.assertRegex(doors.asked[0]["label"], r"^local-\d{8}T\d{6}Z/preview$")


class Delete(unittest.TestCase):
    def test_a_delete_runs_a_preview_first_and_asks_only_for_the_list_it_expects(self):
        doors = Doors()
        code, lines, _ = go(delete(), doors)

        self.assertEqual(code, 0, lines)
        self.assertEqual([asked["mode"] for asked in doors.asked], ["preview", "delete"])
        self.assertEqual(
            doors.asked[1],
            {"workItemId": CARD, "mode": "delete", "label": "ops-77.2/delete", "expect": fingerprint_of(RECORDS),
             "requestedBy": "deletion workflow, run 77"})
        self.assertNotIn("expect", doors.asked[0])
        self.assertEqual(doors.records, [])
        self.assertIn(f"DELETED: 3 record(s) of work item {CARD}.", lines)
        for one in RECORDS:
            self.assertIn(f"READ BACK: {one['id']} is not on record (404).", lines)
        self.assertIn(f"READ BACK: the read door has no assessment of work item {CARD} on record (404).", lines)
        self.assertIn("  run-000000000000000b | made 2026-11-11 15:30 UTC | last written 2026-11-11 15:34 UTC | Approved | an assessment of the card | a person approved it | deleted", lines)
        self.assertTrue(any(line.startswith("STAYS: ") and "3 evidence file(s)" in line and "timeline" in line and "board" in line for line in lines), lines)
        self.assertEqual(lines[-1], "done")
        # The list was in the log before anything went.
        self.assertLess(lines.index(f"PREVIEW: 3 record(s) of work item {CARD}, fingerprint {fingerprint_of(RECORDS)}. Nothing was deleted."),
                        lines.index(f"DELETED: 3 record(s) of work item {CARD}."))

    def test_a_delete_is_not_asked_for_when_the_preview_gives_another_fingerprint(self):
        doors = Doors()
        code, lines, _ = go(delete("del-0000000000000000"), doors)

        self.assertEqual(code, 1)
        self.assertEqual([asked["mode"] for asked in doors.asked], ["preview"])
        self.assertEqual(len(doors.records), 3)
        said = "\n".join(lines)
        self.assertIn(f"STOP: the preview gives {fingerprint_of(RECORDS)}, and the request expects del-0000000000000000.", said)
        self.assertIn("No delete was asked for and nothing was deleted.", said)
        self.assertNotIn("DELETED", said)
        self.assertEqual(lines[-1], "done, with something a person must look at")

    def test_a_run_that_appears_after_the_preview_stops_the_delete_at_the_hub(self):
        # The script saw the expected fingerprint. The hub reads the records again and refuses.
        doors = Doors(added=held("run-000000000000000d", "DraftPendingApproval", 55))
        code, lines, _ = go(delete(), doors)

        self.assertEqual(code, 1)
        self.assertEqual([asked["mode"] for asked in doors.asked], ["preview", "delete"])
        self.assertEqual(len(doors.records), 4)
        said = "\n".join(lines)
        self.assertIn("STOP: the delete ended as Failed, not Checked.", said)
        self.assertIn("  stopped: The run records give", said)
        self.assertNotIn("DELETED", said)
        self.assertNotIn("READ BACK", said)

    def test_a_deletion_the_hub_stopped_half_way_is_red_and_says_what_went(self):
        doors = Doors(stopped="Run record run-000000000000000b changed while the deletion ran. 1 of 3 record(s) were deleted before that.")
        code, lines, _ = go(delete(), doors)

        self.assertEqual(code, 1)
        said = "\n".join(lines)
        self.assertIn("  stopped: Run record run-000000000000000b changed while the deletion ran.", said)
        self.assertNotIn("DELETED", said)

    def test_a_record_the_hub_did_not_delete_is_red(self):
        doors = Doors(stays=("run-000000000000000b",))
        code, lines, _ = go(delete(), doors)

        self.assertEqual(code, 1)
        said = "\n".join(lines)
        self.assertIn("STOP: not marked as deleted: run-000000000000000b.", said)
        self.assertIn("READ BACK: run-000000000000000b is still on record (200).", said)
        self.assertNotIn(f"DELETED: 3 record(s) of work item {CARD}.", said)

    def test_a_record_that_is_gone_and_not_marked_as_deleted_is_red_too(self):
        # The store no longer holds it, and the record of the deletion does not say that it went.
        doors = Doors(unmarked=("run-000000000000000b",))
        code, lines, _ = go(delete(), doors)

        self.assertEqual(code, 1)
        self.assertEqual(doors.records, [])
        self.assertIn("STOP: not marked as deleted: run-000000000000000b.", lines)
        self.assertIn("READ BACK: run-000000000000000b is not on record (404).", lines)
        self.assertEqual(lines[-1], "done, with something a person must look at")

    def test_a_delete_whose_list_is_not_the_list_of_the_preview_is_red(self):
        code, lines, _ = go(delete(), Doors(another_list=True))

        self.assertEqual(code, 1)
        self.assertIn("STOP: the list of the delete is not the list of the preview. Look at both lists above.", lines)
        self.assertFalse(any(line.startswith("DELETED") for line in lines), lines)

    def test_a_record_that_is_still_read_after_the_delete_is_red(self):
        doors = Doors(still_readable=("run-000000000000000c",))
        code, lines, _ = go(delete(), doors)

        self.assertEqual(code, 1)
        self.assertIn("READ BACK: run-000000000000000c is still on record (200).", lines)
        self.assertIn("READ BACK: run-000000000000000a is not on record (404).", lines)

    def test_a_read_back_that_gets_no_answer_is_not_a_proof(self):
        for status in (0, 500, 401):
            with self.subTest(status=status):
                code, lines, _ = go(delete(), Doors(read_back=status))
                self.assertEqual(code, 1)
                self.assertIn(f"NOT READ: the read door answered {status} for run-000000000000000a, so this run does not show that it is gone.", lines)

    def test_an_assessment_that_is_still_on_record_after_the_delete_is_red(self):
        for status, line in ((200, f"READ BACK: the read door still answers an assessment of work item {CARD} (200)."),
                             (503, f"NOT READ: the read door answered 503 for the latest assessment of work item {CARD}.")):
            with self.subTest(status=status):
                code, lines, _ = go(delete(), Doors(latest=status))
                self.assertEqual(code, 1)
                self.assertTrue(any(said.startswith(line) for said in lines), lines)


class WhenTheJobIsRed(unittest.TestCase):
    def test_a_door_that_answers_without_a_key_stops_everything(self):
        for status in (400, 202, 200):
            with self.subTest(status=status):
                doors = Doors()
                code, lines, _ = go(delete(), doors, knocked=status)
                self.assertEqual(code, 1)
                self.assertEqual(doors.asked, [])
                self.assertIn(f"FAILED: the door answered {status} to a request without a key. It must refuse it. Nothing was asked for.", lines)

    def test_a_door_that_refuses_a_call_without_a_key_is_said(self):
        for status in (401, 403):
            with self.subTest(status=status):
                code, lines, _ = go(PREVIEW, Doors(), knocked=status)
                self.assertEqual(code, 0)
                self.assertIn(f"DOOR: a request without a key is refused ({status}).", lines)

    def test_a_knock_that_gets_no_answer_is_said_and_the_request_goes_on(self):
        for status in (0, 503):
            with self.subTest(status=status):
                code, lines, _ = go(PREVIEW, Doors(), knocked=status)
                self.assertEqual(code, 0)
                self.assertIn(f"DOOR: the request without a key got no answer from the door ({status}), so this run does not show that it is refused.", lines)

    def test_a_request_the_door_refuses_is_red(self):
        doors = Doors(ask_status=400)
        code, lines, _ = go(PREVIEW, doors)

        self.assertEqual(code, 1)
        self.assertIn("STOP: the request for the preview was answered HTTP 400: mode must be preview or delete", lines)

    def test_a_request_that_never_ends_is_red_after_its_time(self):
        code, lines, _ = go({**PREVIEW, "timeoutMinutes": 2}, Doors(never_ends=True))

        self.assertEqual(code, 1)
        self.assertTrue(any(line.startswith("STOP: the preview") and "did not end in 2 minute(s)" in line for line in lines), lines)
        self.assertTrue(any("worker-sub" in line for line in lines), lines)

    def test_a_record_that_differs_from_the_interface_is_red(self):
        code, lines, _ = go(PREVIEW, Doors(extra={"titleOfTheSystem": "Tamarack Fine Relief Triage"}))

        self.assertEqual(code, 1)
        said = "\n".join(lines)
        self.assertIn("FAILED: the record differs from the published interface", said)
        self.assertIn("titleOfTheSystem", said)

    def test_the_fake_record_is_what_the_interface_says(self):
        # Otherwise the tests above would pass on a record the live read would call red.
        doors = Doors()
        go(delete(), doors)
        self.assertEqual(2, len(doors.docs))
        for doc in doors.docs.values():
            self.assertEqual([], interface_check.record_problems(doc))


class TheKnock(unittest.TestCase):
    URL = "https://intake.invalid/api/deletions"

    def test_the_knock_is_a_post_that_asks_for_nothing_and_carries_no_key(self):
        sent = []

        class Answer:
            status = 202

            def __enter__(self):
                return self

            def __exit__(self, *details):
                return False

        def opened(request, timeout):
            sent.append((request.get_method(), request.full_url, dict(request.header_items()), request.data, timeout))
            return Answer()

        original = run_deletion.urllib.request.urlopen
        run_deletion.urllib.request.urlopen = opened
        try:
            self.assertEqual(run_deletion.knock_without_a_key(self.URL), 202)
        finally:
            run_deletion.urllib.request.urlopen = original
        # The body is an empty object: a door that ran without a key would refuse it and publish nothing.
        self.assertEqual(sent, [("POST", self.URL, {"Content-type": "application/json"}, b"{}", 60)])

    def test_the_knock_gives_the_status_of_a_refusal_and_0_when_nothing_answers(self):
        import urllib.error

        def refused(request, timeout):
            raise urllib.error.HTTPError(request.full_url, 401, "Unauthorized", {}, None)

        def ran(request, timeout):
            raise urllib.error.HTTPError(request.full_url, 400, "Bad Request", {}, None)

        def silent(request, timeout):
            raise urllib.error.URLError("no route")

        def slow(request, timeout):
            raise TimeoutError("timed out")

        original = run_deletion.urllib.request.urlopen
        try:
            for stand_in, status in ((refused, 401), (ran, 400), (silent, 0), (slow, 0)):
                run_deletion.urllib.request.urlopen = stand_in
                self.assertEqual(run_deletion.knock_without_a_key(self.URL), status)
        finally:
            run_deletion.urllib.request.urlopen = original


class Moments(unittest.TestCase):
    def test_a_moment_is_shown_in_utc_whatever_offset_the_record_wrote(self):
        for text, shown in [
            ("2026-11-11T15:00:00+00:00", "2026-11-11 15:00 UTC"),
            ("2026-11-11T15:00:00.1234567+00:00", "2026-11-11 15:00 UTC"),
            ("2026-11-11T15:00:00Z", "2026-11-11 15:00 UTC"),
            ("2026-11-11T10:00:00-05:00", "2026-11-11 15:00 UTC"),
            ("2026-11-11T23:30:00-05:00", "2026-11-12 04:30 UTC"),
            ("yesterday", "yesterday"),
            (None, "None"),
        ]:
            with self.subTest(text=text):
                self.assertEqual(shown, run_deletion.moment(text))


class Main(unittest.TestCase):
    def test_the_host_and_the_three_keys_must_be_set(self):
        import os
        kept = {name: os.environ.pop(name, None) for name in ("DELETION_HOST", "DELETION_ASK_KEY", "DELETION_READ_KEY", "DELETION_LATEST_KEY")}
        try:
            with tempfile.TemporaryDirectory() as folder:
                path = Path(folder) / "deletion.json"
                path.write_text(json.dumps(PREVIEW), encoding="utf-8")
                with self.assertRaises(SystemExit) as stopped:
                    run_deletion.main([str(path)])
            self.assertIn("DELETION_HOST", str(stopped.exception))
        finally:
            for name, value in kept.items():
                if value is not None:
                    os.environ[name] = value

    def test_the_workflow_runs_this_script_with_the_keys_of_three_doors(self):
        workflow = (ROOT / ".github" / "workflows" / "deletion.yml").read_text(encoding="utf-8")
        self.assertIn("paths:\n      - 'ops/deletion.json'", workflow)
        self.assertIn("python3 ops/run_deletion.py ops/deletion.json", workflow)
        for function, variable in (("RequestDeletion", "DELETION_ASK_KEY"), ("ReadRun", "DELETION_READ_KEY"),
                                   ("ReadLatestAssessment", "DELETION_LATEST_KEY")):
            self.assertIn(f"{variable}=$(az functionapp function keys list -g \"$RESOURCE_GROUP\" -n \"$FUNCTION_APP\" --function-name {function} --query default -o tsv)", workflow)
            self.assertIn(f'echo "::add-mask::${variable}"', workflow)
        self.assertNotIn("pull_request", workflow)
        self.assertIn("group: ops-deletion", workflow)
        self.assertIn("cancel-in-progress: false", workflow)

    def test_no_request_is_in_the_repository_until_a_person_asks_for_one(self):
        # A merge that adds ops/deletion.json starts the workflow. The file comes with the first request.
        request = ROOT / "ops" / "deletion.json"
        if request.exists():
            run_deletion.load_request(request)


if __name__ == "__main__":
    unittest.main()

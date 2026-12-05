"""The reassessment workflow's script: the request file, the preview, the flag that is locked to
it, and when the job is red. A fake stands in for the two doors of the Intake and for the hub."""
import hashlib
import json
import re
import sys
import tempfile
import unittest
from datetime import date, datetime, timezone
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "ops"))

import run_reassessment  # noqa: E402

ASK_KEY = "not-a-real-ask-key-0000"
READ_KEY = "not-a-real-read-key-1111"
SNAPSHOT = "snap-9f210ede3e89db07"
PREVIEW = {"snapshotId": SNAPSHOT, "mode": "preview", "reason": "a test"}


def system(work_item, outcome, flagged=False, changes=None):
    return {"workItemId": work_item, "title": f"System {work_item}", "state": "Approved", "revision": 23,
            "outcome": outcome, "why": f"why {work_item}", "flagged": flagged, "changes": changes}


CHANGE = [{"document": "Directive on Automated Decision-Making", "added": 0, "changed": 3, "retired": 0,
           "items": [{"kind": "changed", "part": "requirement", "name": "directive/6-3-1", "title": "6.3.1",
                      "citation": "https://standards.invalid/directive#6.3.1", "before": "The text as it was.",
                      "after": "The text as it is.", "what": "its text"}]}]


def stored(record, asked_by=None, made="2026-11-14T11:47:02.1180000+00:00"):
    """A record of a check as the hub stores it (ReassessmentDesk.CheckAsync): the parts every run
    record has, around what a test says. The script holds each record it reads against the
    published interface, so a fake that left a part out would not be a record."""
    return {"workItemId": 0, "revision": 0, "phase": 0, "promptVersion": "reassessment", "eventId": "reassessment-" + record["id"],
            "requestedBy": None if asked_by is None else {"id": None, "name": asked_by}, "createdAt": made, "updatedAt": made, **record}
FOUND = [system(4, "affected", changes=CHANGE), system(5, "current"), system(6, "not approved"), system(7, "no approval on record")]

# The moment every test reads the record of the timer at, and the day whose record that is.
NOW = datetime(2026, 11, 14, 11, 47, tzinfo=timezone.utc)
DAY = date(2026, 11, 14)
STANDING = [system(5, "current"), system(6, "not approved")]


def watch(documents=(), not_done=None, predicted=SNAPSHOT, chunks=381):
    """What the timer saw, as the record keeps it."""
    if not_done is not None:
        return {"asPublished": False, "predictedSnapshotId": None, "chunks": 0, "documents": [], "notDone": not_done}
    return {"asPublished": not documents, "predictedSnapshotId": predicted, "chunks": chunks,
            "documents": list(documents), "notDone": None}


def timer_record(pinned=SNAPSHOT, day=DAY, state="Checked", by=run_reassessment.TIMER, seen="as published", found=None,
                 made="2026-11-14T09:31:12.4051234+00:00", stopped=None, mode="preview", label=None):
    """The record of the check the timer of the Intake asked for on one day, as the read door gives it."""
    label = f"timer/{day.isoformat()}" if label is None else label
    check = {"mode": mode, "label": label, "pinnedSnapshotId": pinned,
             "systems": STANDING if found is None else found, "stopped": stopped}
    if seen is not None:
        check["watch"] = watch(predicted=pinned) if seen == "as published" else seen
    return stored({"id": run_reassessment.check_id(pinned, "preview", f"timer/{day.isoformat()}"), "state": state, "snapshotId": pinned,
                   "reassessment": check}, asked_by=by, made=made)


class Doors:
    """Stands in for the Intake and the hub. Each check walks: not there (404), Drafting, then
    its end. A flag sends back the systems a preview names, apart from the ones in `stays`."""

    def __init__(self, found=FOUND, end_state="Checked", ask_status=202, never_ends=False, stays=(), stopped=None, pinned=SNAPSHOT,
                 commit=None, timer="as it should be", timer_status=200, beside=None, lacks=(), only=None):
        self.pinned, self.commit = pinned, commit
        # What a record of this run holds beside what a check holds, and what it lacks: for a
        # record that is not what the interface says. With `only`, the record of that mode alone.
        self.beside, self.lacks, self.only = beside or {}, lacks, only
        # The record of the timer of the day: by default one that is as it should be, under the
        # snapshot the hub is pinned to. None is a day without a record.
        self.timer = timer_record(pinned=pinned) if timer == "as it should be" else timer
        self.timer_status, self.timer_reads = timer_status, []
        self.found, self.end_state, self.ask_status = found, end_state, ask_status
        self.never_ends, self.stays, self.stopped = never_ends, stays, stopped
        self.asked, self.reads, self.keys_seen, self.modes = [], {}, set(), {}

    def __call__(self, method, url, key, body=None, timeout=60):
        self.keys_seen.add((method, url.rsplit("/api/", 1)[1].split("/")[0], key))
        if method == "POST":
            self.asked.append(body)
            if self.ask_status != 202:
                return self.ask_status, "mode must be preview or flag"
            run_id = "run-" + hashlib.sha256((body["mode"] + body["label"]).encode()).hexdigest()[:16]
            self.modes[run_id] = body["mode"]
            return 202, json.dumps({"runId": run_id})

        assert "/api/runs/0/" in url, url  # the record of a check is under work item id 0
        run_id = url.rsplit("/", 1)[1]
        if run_id not in self.modes:
            # Not a check this run asked for: the script reads the record of the timer by the id it works out.
            self.timer_reads.append(run_id)
            if self.timer_status != 200:
                return self.timer_status, "the read door is not well"
            if self.timer is None or run_id != self.timer["id"]:
                return 404, "No run"
            return 200, json.dumps(self.timer)
        mode = self.modes[run_id]
        seen = self.reads.get(run_id, 0)
        self.reads[run_id] = seen + 1
        if seen == 0:
            return 404, "No run"
        systems = [dict(found, flagged=(mode == "flag" and found["outcome"] in run_reassessment.SENT_BACK
                                        and found["workItemId"] not in self.stays)) for found in self.found]
        if seen == 1 or self.never_ends:
            return 200, json.dumps({"id": run_id, "state": "Drafting", "snapshotId": SNAPSHOT,
                                    "reassessment": {"mode": mode, "systems": systems[:1]}})
        record = stored({"id": run_id, "state": self.end_state, "snapshotId": SNAPSHOT,
                         "reassessment": {"mode": mode, "label": "x", "pinnedSnapshotId": self.pinned,
                                          "systems": systems if self.stopped is None else [], "stopped": self.stopped}},
                        asked_by="reassessment workflow, run 77")
        if self.commit is not None:
            record["hubCommit"] = self.commit
        if self.only not in (None, mode):
            return 200, json.dumps(record)
        return 200, json.dumps({name: part for name, part in {**record, **self.beside}.items() if name not in self.lacks})


class Clock:
    """Time that moves only when the script sleeps."""

    def __init__(self):
        self.now = 0.0

    def __call__(self):
        return self.now

    def sleep(self, seconds):
        self.now += seconds


def go(request, doors, now=NOW):
    lines, clock = [], Clock()
    code = run_reassessment.run(
        run_reassessment.check_request(dict(request)), "intake.invalid", ASK_KEY, READ_KEY,
        call=doors, say=lines.append, sleep=clock.sleep, clock=clock,
        environment={"GITHUB_RUN_ID": "77", "GITHUB_RUN_ATTEMPT": "2"}, now=lambda: now)
    return code, lines


class Request(unittest.TestCase):
    def test_a_preview_and_a_flag_are_read_with_their_defaults(self):
        self.assertEqual(
            run_reassessment.check_request(dict(PREVIEW)),
            {"snapshotId": SNAPSHOT, "mode": "preview", "expectFlagged": [], "timeoutMinutes": 15, "reason": "a test"})
        flag = run_reassessment.check_request({**PREVIEW, "mode": "flag", "expectFlagged": [7, 4], "timeoutMinutes": 5})
        self.assertEqual((flag["mode"], flag["expectFlagged"], flag["timeoutMinutes"]), ("flag", [4, 7], 5))

    def test_a_request_with_a_wrong_part_stops_with_the_part(self):
        for change, named in [
            ({"snapshotId": "latest"}, "snapshotId"),
            ({"snapshotId": None}, "snapshotId"),
            ({"mode": "apply"}, "mode"),
            ({"reason": "  "}, "reason"),
            ({"timeoutMinutes": 0}, "timeoutMinutes"),
            ({"timeoutMinutes": True}, "timeoutMinutes"),
            ({"timeoutMinutes": 61}, "timeoutMinutes"),
            ({"expectFlagged": [4]}, "expectFlagged belongs to a flag"),
            ({"mode": "flag"}, "a flag needs expectFlagged"),
            ({"mode": "flag", "expectFlagged": [4, 4]}, "a flag needs expectFlagged"),
            ({"mode": "flag", "expectFlagged": ["4"]}, "a flag needs expectFlagged"),
            ({"mode": "flag", "expectFlagged": [0]}, "a flag needs expectFlagged"),
            ({"cards": [4]}, "unknown field"),
        ]:
            with self.subTest(change=change), self.assertRaises(SystemExit) as stopped:
                run_reassessment.check_request({**PREVIEW, **change})
            self.assertIn(named, str(stopped.exception))
        with self.assertRaises(SystemExit):
            run_reassessment.check_request([PREVIEW])

    def test_the_file_is_read_from_its_path(self):
        with tempfile.TemporaryDirectory() as folder:
            path = Path(folder) / "reassessment.json"
            path.write_text(json.dumps(PREVIEW), encoding="utf-8")
            self.assertEqual(run_reassessment.load_request(path)["mode"], "preview")


class Preview(unittest.TestCase):
    def test_a_preview_asks_once_names_every_system_and_writes_nothing(self):
        doors = Doors()
        code, lines = go(PREVIEW, doors)
        text = "\n".join(lines)

        self.assertEqual(code, 0)
        self.assertEqual(len(doors.asked), 1)
        self.assertEqual(doors.asked[0], {"snapshotId": SNAPSHOT, "mode": "preview", "label": "ops-77.2/preview",
                                          "requestedBy": "reassessment workflow, run 77"})
        self.assertIn("reason: a test", text)
        self.assertIn("work item 4 | System 4 | Approved at revision 23 | affected", text)
        self.assertIn("Directive on Automated Decision-Making: 0 new, 3 changed, 0 retired", text)
        self.assertIn("changed requirement: directive/6-3-1 (its text)", text)
        self.assertIn("...and 2 more", text)  # three changed, one line kept
        self.assertIn("work item 6 | System 6 | Approved at revision 23 | not approved", text)
        self.assertIn("4 system(s): affected 1, current 1, no approval on record 1, not approved 1", text)
        self.assertIn("PREVIEW: would send back to New: [4, 7]; could not be compared: no system", text)
        self.assertNotIn("sent back to New:", text.replace("would send back to New:", ""))
        self.assertEqual(lines[-1], "done")

    def test_a_check_says_the_commit_of_the_hub_that_made_it(self):
        # After a deploy the print shows which image answered: the record of a check names
        # the commit of the repository the hub was built from.
        commit = "7a826d8f7a452bced08181f67fa9d240f410a53e"
        code, lines = go(PREVIEW, Doors(commit=commit))

        self.assertEqual(code, 0)
        self.assertIn(f"  code: the hub at commit {commit}", lines)
        self.assertEqual(lines.index(f"  code: the hub at commit {commit}"),
                         next(index for index, line in enumerate(lines) if line.startswith("CHECK ")) + 1)

    def test_a_check_whose_record_names_no_commit_says_so(self):
        code, lines = go(PREVIEW, Doors(commit=None))
        self.assertEqual(code, 0)
        self.assertIn("  code: no commit on this record", lines)
        self.assertFalse(any("the hub at commit" in line for line in lines))

    def test_a_commit_that_is_an_empty_text_is_no_commit_and_not_what_the_interface_says(self):
        # The interface says a commit is 7 to 40 hexadecimal signs, or it is not there.
        code, lines = go(PREVIEW, Doors(commit=""))
        self.assertEqual(code, 1)
        self.assertIn("  code: no commit on this record", lines)
        self.assertTrue(any(line.startswith("    ") and "hubCommit" in line for line in lines), lines)

    def test_each_door_gets_its_own_key_and_no_key_is_printed(self):
        doors = Doors()
        code, lines = go(PREVIEW, doors)

        self.assertEqual(doors.keys_seen, {("POST", "reassessments", ASK_KEY), ("GET", "runs", READ_KEY)})
        self.assertNotIn(ASK_KEY, "\n".join(lines))
        self.assertNotIn(READ_KEY, "\n".join(lines))

    def test_a_request_the_door_refuses_stops_the_job(self):
        code, lines = go(PREVIEW, Doors(ask_status=400))

        self.assertEqual(code, 1)
        self.assertIn("STOP: the request for the preview was answered HTTP 400", "\n".join(lines))

    def test_a_check_that_never_ends_stops_the_job_and_says_where_to_look(self):
        code, lines = go({**PREVIEW, "timeoutMinutes": 1}, Doors(never_ends=True))

        self.assertEqual(code, 1)
        self.assertIn("did not end in 1 minute(s)", "\n".join(lines))
        self.assertIn("gatehouse-work", "\n".join(lines))

    def test_a_check_the_hub_stopped_is_red_with_its_reason(self):
        code, lines = go(PREVIEW, Doors(end_state="Failed", stopped="The snapshot is not in the standards database."))
        text = "\n".join(lines)

        self.assertEqual(code, 1)
        self.assertIn("stopped: The snapshot is not in the standards database.", text)
        self.assertIn("STOP: the preview ended as Failed, not Checked.", text)

    def test_a_system_that_could_not_be_compared_makes_the_job_red(self):
        code, lines = go(PREVIEW, Doors(found=FOUND + [system(9, "cannot compare")]))
        text = "\n".join(lines)

        self.assertEqual(code, 1)
        self.assertIn("could not be compared: [9]", text)
        self.assertEqual(lines[-1], "done, with something a person must look at")

    def test_an_empty_register_is_a_green_preview(self):
        code, lines = go(PREVIEW, Doors(found=[]))

        self.assertEqual(code, 0)
        self.assertIn("0 system(s): none", "\n".join(lines))


class Flag(unittest.TestCase):
    FLAG = {**PREVIEW, "mode": "flag", "expectFlagged": [4, 7]}

    def test_a_flag_runs_a_preview_first_and_flags_when_it_names_the_expected_systems(self):
        doors = Doors()
        code, lines = go(self.FLAG, doors)
        text = "\n".join(lines)

        self.assertEqual(code, 0)
        self.assertEqual([asked["mode"] for asked in doors.asked], ["preview", "flag"])
        self.assertEqual([asked["label"] for asked in doors.asked], ["ops-77.2/preview", "ops-77.2/flag"])
        self.assertIn("FLAG: sent back to New: [4, 7]", text)
        self.assertIn("work item 4 | System 4 | Approved at revision 23 | affected | sent back to New", text)

    def test_a_flag_whose_preview_names_other_systems_asks_for_no_flag(self):
        for expected in ([4], [4, 7, 8], []):
            with self.subTest(expected=expected):
                doors = Doors()
                code, lines = go({**self.FLAG, "expectFlagged": expected}, doors)

                self.assertEqual(code, 1)
                self.assertEqual([asked["mode"] for asked in doors.asked], ["preview"])
                self.assertIn("No flag was asked for and nothing was written on a card.", "\n".join(lines))

    def test_a_flag_that_expects_no_system_and_finds_none_is_green(self):
        doors = Doors(found=[system(5, "current"), system(6, "not approved")])
        code, lines = go({**self.FLAG, "expectFlagged": []}, doors)

        self.assertEqual(code, 0)
        self.assertIn("FLAG: sent back to New: no system", "\n".join(lines))

    def test_each_outcome_that_voids_an_approval_is_a_system_the_flag_must_name(self):
        for outcome in ("affected", "registration changed", "files changed", "measures changed", "attestation ended", "no approval on record"):
            with self.subTest(outcome=outcome):
                found = [system(5, "current"), system(9, outcome), system(6, "not approved"), system(8, "not affected")]
                self.assertEqual(run_reassessment.would_send_back(found), [9])

                # A flag that does not expect it asks for no flag, and one that does is green.
                code, _ = go({**self.FLAG, "expectFlagged": []}, Doors(found=found))
                self.assertEqual(code, 1)
                code, lines = go({**self.FLAG, "expectFlagged": [9]}, Doors(found=found))
                self.assertEqual(code, 0)
                self.assertIn("FLAG: sent back to New: [9]", "\n".join(lines))

    def test_a_system_that_was_not_sent_back_makes_the_job_red(self):
        code, lines = go(self.FLAG, Doors(stays=(7,)))
        text = "\n".join(lines)

        self.assertEqual(code, 1)
        self.assertIn("FLAG: sent back to New: [4]", text)
        self.assertIn("STOP: not sent back: [7]", text)

    def test_a_preview_that_fails_asks_for_no_flag(self):
        doors = Doors(end_state="Failed", stopped="stopped")
        code, _ = go(self.FLAG, doors)

        self.assertEqual(code, 1)
        self.assertEqual([asked["mode"] for asked in doors.asked], ["preview"])


SIGNS = "0bfc761d32b9"


def signed(signs=SIGNS, note="reassessment workflow, run 77"):
    """Who asked, as a record holds it when the door read who signed in: twelve signs in the place of an id, and the note beside them."""
    return {"requestedBy": {"id": f"principal {signs}", "name": note}}


class WhoSignedInAtTheDoor(unittest.TestCase):
    """A request can say who is expected to sign in at the door for its check, by the twelve
    signs the rules name a caller with. The record must name that identity, or the job is red
    and a flag is not asked for (docs/data-control-design.md, decision 19)."""

    EXPECTING = {**PREVIEW, "expectSignedIn": SIGNS}

    def test_a_record_that_names_the_expected_identity_is_as_expected(self):
        code, lines = go(self.EXPECTING, Doors(found=STANDING, beside=signed()))
        self.assertEqual(code, 0)
        self.assertIn(f"  asked by: reassessment workflow, run 77 (signed in as principal {SIGNS})", lines)
        self.assertIn(f"  signed in: as the request expects, principal {SIGNS}", lines)
        self.assertEqual(lines[-1], "done")

    def test_a_record_that_names_nobody_who_signed_in_is_red(self):
        code, lines = go(self.EXPECTING, Doors(found=STANDING))
        self.assertEqual(code, 1)
        self.assertIn(f"  NOT AS EXPECTED: the request expects that the identity with the signs {SIGNS} signed in at the door for this check, "
                      "and the record names nobody who signed in.", lines)
        self.assertIn("STOP: the record of the preview does not name the identity the request expects as signed in at the door. "
                      "The door asks for no sign in, or the platform did not tell the code of the door who called, or another identity called. "
                      "The line of the data check on what the door asks of a caller says which identities may call.", lines)
        self.assertEqual(lines[-1], "done, with something a person must look at")

    def test_a_record_that_names_another_identity_is_red_and_says_which(self):
        code, lines = go(self.EXPECTING, Doors(found=STANDING, beside=signed("aaaaaaaaaaaa")))
        self.assertEqual(code, 1)
        self.assertIn(f"  NOT AS EXPECTED: the request expects that the identity with the signs {SIGNS} signed in at the door for this check, "
                      "and the record names principal aaaaaaaaaaaa.", lines)

    def test_an_id_in_the_place_of_the_signs_is_nobody_who_signed_in(self):
        """What the board gives as the id of a person is no sign in at a door."""
        beside = {"requestedBy": {"id": "0a1b2c3d-1111-2222-3333-444455556666", "name": "reassessment workflow, run 77"}}
        code, lines = go(self.EXPECTING, Doors(found=STANDING, beside=beside))
        self.assertEqual(code, 1)
        self.assertNotIn("0a1b2c3d-1111-2222-3333-444455556666", "\n".join(lines))

    def test_a_request_that_expects_nobody_is_held_to_nothing(self):
        for beside in (None, signed(), signed("aaaaaaaaaaaa")):
            code, lines = go(PREVIEW, Doors(found=STANDING, beside=beside))
            self.assertEqual(code, 0, beside)
            self.assertEqual([line for line in lines if "expects" in line and "signed in" in line], [])

    def test_a_flag_is_not_asked_for_when_the_preview_names_another_identity(self):
        request = {**PREVIEW, "mode": "flag", "expectFlagged": [4, 7], "expectSignedIn": SIGNS}
        doors = Doors(beside=signed("aaaaaaaaaaaa"))
        code, lines = go(request, doors)
        self.assertEqual(code, 1)
        self.assertEqual([body["mode"] for body in doors.asked], ["preview"])
        self.assertIn("STOP: the record of the preview does not name the identity the request expects as signed in at the door. "
                      "No flag was asked for and nothing was written on a card.", lines)

    def test_a_flag_goes_on_when_the_preview_names_the_expected_identity(self):
        request = {**PREVIEW, "mode": "flag", "expectFlagged": [4, 7], "expectSignedIn": SIGNS}
        doors = Doors(beside=signed())
        code, lines = go(request, doors)
        self.assertEqual([body["mode"] for body in doors.asked], ["preview", "flag"])
        self.assertEqual(code, 0)
        self.assertEqual(len([line for line in lines if line == f"  signed in: as the request expects, principal {SIGNS}"]), 2)

    def test_the_signs_are_twelve_and_never_an_id(self):
        self.assertEqual(run_reassessment.check_request(dict(self.EXPECTING))["expectSignedIn"], SIGNS)
        self.assertNotIn("expectSignedIn", run_reassessment.check_request(dict(PREVIEW)))
        for wrong in ("0bfc761d32b", "0bfc761d32b90", "0BFC761D32B9", "principal 0bfc761d32b9", "0a1b2c3d-1111-2222-3333-444455556666",
                      "gatehouse-deploy", "", None, 12, True, [SIGNS]):
            with self.subTest(wrong=wrong), self.assertRaises(SystemExit) as stopped:
                run_reassessment.check_request({**PREVIEW, "expectSignedIn": wrong})
            self.assertIn("expectSignedIn must be the twelve signs", str(stopped.exception))
            self.assertIn("It is never an id", str(stopped.exception))

    def test_the_daily_check_expects_nobody(self):
        self.assertNotIn("expectSignedIn", run_reassessment.request_of("--daily", ROOT / "infra" / "05-appconfig.bicep"))

    def test_the_signs_are_made_the_way_the_data_check_makes_them(self):
        sys.path.insert(0, str(ROOT / "ops"))
        import run_data_check
        self.assertIsNotNone(run_reassessment.SIGNS.match(run_data_check.fingerprint("22222222-aaaa-4bbb-8ccc-000000000002")))
        self.assertEqual(run_data_check.fingerprint("22222222-aaaa-4bbb-8ccc-000000000002"), SIGNS)


class TheWorkflow(unittest.TestCase):
    def test_the_workflow_runs_this_script_on_a_change_of_the_request_and_waits_for_a_deploy(self):
        workflow = (ROOT / ".github" / "workflows" / "reassessment.yml").read_text(encoding="utf-8")

        self.assertIn("- 'ops/reassessment.json'", workflow)
        self.assertIn("python3 ops/run_reassessment.py ops/reassessment.json", workflow)
        self.assertIn("--function-name RequestReassessment", workflow)
        self.assertIn("--function-name ReadRun", workflow)
        self.assertIn("deploy.yml/runs", workflow)
        self.assertLess(workflow.index("Wait until no deploy is running"), workflow.index("Run the check"))
        self.assertEqual(workflow.count("::add-mask::"), 2)

    def test_the_door_the_script_calls_is_the_route_of_the_function(self):
        function = (ROOT / "src" / "Gatehouse.Intake" / "RequestReassessmentFunction.cs").read_text(encoding="utf-8")
        script = (ROOT / "ops" / "run_reassessment.py").read_text(encoding="utf-8")

        self.assertIn('[Function("RequestReassessment")]', function)
        self.assertIn('Route = "reassessments"', function)
        self.assertIn("/api/reassessments", script)

    def test_the_outcomes_that_send_a_card_back_are_the_hubs(self):
        record = (ROOT / "src" / "Gatehouse.Hub" / "RunRecord.cs").read_text(encoding="utf-8")

        for outcome in run_reassessment.SENT_BACK + (run_reassessment.CANNOT,):
            self.assertIn(f'= "{outcome}";', record)
        self.assertIn("new HashSet<string> { Affected, RegistrationChanged, FilesChanged, MeasuresChanged, AttestationEnded, NoApproval }", record)
        # The two lists are the same set: the script names every outcome the hub sends back, and no other.
        self.assertEqual(len(run_reassessment.SENT_BACK), 6)


SEED = ROOT / "infra" / "05-appconfig.bicep"


WRITTEN = []


def seed_file(text):
    handle = tempfile.NamedTemporaryFile("w", suffix=".bicep", delete=False, encoding="utf-8")
    handle.write(text)
    handle.close()
    WRITTEN.append(handle.name)
    return handle.name


def tearDownModule():
    """The files the tests wrote are taken away again, so that a run of the suite leaves nothing
    behind. Until 15 November 2026 each run left one file for each daily check it tried."""
    while WRITTEN:
        Path(WRITTEN.pop()).unlink(missing_ok=True)


def go_daily(doors, snapshot=SNAPSHOT, now=NOW):
    lines, clock = [], Clock()
    request = run_reassessment.request_of("--daily", seed_file(
        f"  {{ key: 'Gatehouse:Assessment:SnapshotId', value: '{snapshot}' }} // the pinned snapshot\n"))
    code = run_reassessment.run(
        request, "intake.invalid", ASK_KEY, READ_KEY, call=doors, say=lines.append, sleep=clock.sleep, clock=clock,
        environment={"GITHUB_RUN_ID": "88", "GITHUB_RUN_ATTEMPT": "1"}, now=lambda: now)
    return code, lines


class TheDailyCheck(unittest.TestCase):
    """The check of the register that starts by itself (essential outcome 1, the word continuous;
    12 Nov 2026). It is a preview against the snapshot the repository seeds as the pin, so it
    writes nothing on a card. It is red when a system must be assessed again: a red run is how
    a person learns of it. Sending a system back stays a flag that a person asks for."""

    WORKFLOW = (ROOT / ".github" / "workflows" / "reassessment.yml").read_text(encoding="utf-8")

    def test_the_request_of_the_schedule_is_a_preview_against_the_seed_of_the_pin(self):
        request = run_reassessment.request_of("--daily", str(SEED))
        seeded = re.findall(r"key: 'Gatehouse:Assessment:SnapshotId', value: '(snap-[0-9a-f]{16})'", SEED.read_text(encoding="utf-8"))
        self.assertEqual(1, len(seeded))
        self.assertEqual(
            {"snapshotId": seeded[0], "mode": "preview", "expectFlagged": [], "timeoutMinutes": 15,
             "reason": run_reassessment.DAILY, "daily": True},
            request)
        self.assertIn("the schedule", run_reassessment.DAILY)
        self.assertIn("Nobody asked for it", run_reassessment.DAILY)

    def test_a_request_by_pull_request_is_read_from_its_file_and_is_not_daily(self):
        request = run_reassessment.request_of(str(ROOT / "ops" / "reassessment.json"), str(SEED))
        self.assertNotIn("daily", request)
        self.assertNotEqual(run_reassessment.DAILY, request["reason"])

    def test_a_seed_file_that_does_not_name_one_snapshot_stops(self):
        line = "  { key: 'Gatehouse:Assessment:SnapshotId', value: 'snap-0dc5fea249299ab9' }\n"
        for text, said in [
            ("  { key: 'Gatehouse:Assessment:PromptVersion', value: 'assessment-v11' }\n", "names no pinned snapshot"),
            (line + line, "names the pinned snapshot 2 times"),
            ("  { key: 'Gatehouse:Assessment:SnapshotId', value: 'latest' }\n", "names no pinned snapshot"),
            ("  { key: 'Gatehouse:Assessment:SnapshotId', value: 'snap-0dc5fea249299ab9x' }\n", "names no pinned snapshot"),
        ]:
            with self.subTest(text=text):
                with self.assertRaises(SystemExit) as stopped:
                    run_reassessment.request_of("--daily", seed_file(text))
                self.assertIn(said, str(stopped.exception))

    def test_a_daily_check_that_finds_every_system_standing_is_green_and_asks_for_no_flag(self):
        doors = Doors(found=[system(5, "current"), system(6, "not approved"), system(8, "not affected")])
        code, lines = go_daily(doors)

        self.assertEqual(0, code)
        self.assertEqual(f"reason: {run_reassessment.DAILY}", lines[0])
        self.assertEqual(["preview"], [asked["mode"] for asked in doors.asked])
        self.assertEqual(SNAPSHOT, doors.asked[0]["snapshotId"])
        self.assertEqual("ops-88.1/preview", doors.asked[0]["label"])
        self.assertIn("DAILY: every approved system stands as it was approved. No reassessment is required.", lines)
        self.assertEqual("done", lines[-1])

    def test_a_daily_check_is_red_when_a_reassessment_is_required_and_says_how_to_ask_for_the_flag(self):
        for outcome in run_reassessment.SENT_BACK:
            with self.subTest(outcome=outcome):
                doors = Doors(found=[system(5, "current"), system(9, outcome), system(4, outcome)])
                code, lines = go_daily(doors)

                self.assertEqual(1, code)
                # It is a preview and stays one: nothing is written on a card.
                self.assertEqual(["preview"], [asked["mode"] for asked in doors.asked])
                self.assertIn(
                    "DAILY: a reassessment is required for [4, 9]. Each one is named above with the reason. "
                    "To send them back to New, ask for a flag by pull request, with \"expectFlagged\": [4, 9].", lines)
                # One verdict, not two: it does not also say that every system stands.
                self.assertEqual(1, len([line for line in lines if line.startswith("DAILY:")]))
                self.assertEqual("done, with something a person must look at", lines[-1])

    def test_a_daily_check_is_red_when_the_hub_assesses_against_another_snapshot_than_the_seed(self):
        doors = Doors(found=[system(5, "current")], pinned="snap-aaaaaaaaaaaaaaaa")
        code, lines = go_daily(doors)

        self.assertEqual(1, code)
        self.assertIn(
            f"STOP: the hub assesses against snap-aaaaaaaaaaaaaaaa, and the repository seeds {SNAPSHOT} as the pin. "
            "The check was made against the seed. Was the pin moved without the seed, or the seed without the pin?", lines)

    def test_the_daily_form_needs_the_file_that_seeds_the_pin(self):
        with self.assertRaises(SystemExit) as stopped:
            run_reassessment.main(["--daily"])
        self.assertIn("--daily infra/05-appconfig.bicep", str(stopped.exception))

    def test_a_daily_check_that_could_not_compare_a_system_does_not_say_that_all_stand(self):
        code, lines = go_daily(Doors(found=[system(5, "current"), system(7, "cannot compare")]))

        self.assertEqual(1, code)
        self.assertFalse([line for line in lines if line.startswith("DAILY:")])
        self.assertIn("STOP: could not be compared: [7]. Nothing is flagged on a guess. The reason is beside each one above.", lines)

    def test_a_check_by_pull_request_is_not_red_for_what_a_preview_names(self):
        code, lines = go(PREVIEW, Doors())

        self.assertEqual(0, code)
        self.assertFalse([line for line in lines if line.startswith("DAILY:")])

    def test_the_check_also_starts_by_itself_once_a_day(self):
        crons = re.findall(r"- cron: '([^']+)'", self.WORKFLOW)
        self.assertEqual(1, len(crons), crons)
        minute, hour, day, month, weekday = crons[0].split()
        self.assertTrue(minute.isdigit() and hour.isdigit(), crons[0])
        self.assertEqual(("*", "*", "*"), (day, month, weekday))
        # GitHub starts scheduled runs late at the top of an hour, when most schedules fire.
        self.assertNotIn(int(minute), (0, 30))
        # After the daily data check, so the two do not sign in at the same moment.
        data_check = re.findall(r"- cron: '([^']+)'", (ROOT / ".github" / "workflows" / "data-check.yml").read_text(encoding="utf-8"))
        self.assertNotEqual(data_check[0].split()[:2], [minute, hour])

    def test_the_workflow_runs_the_daily_form_for_the_schedule_and_the_request_for_a_merge(self):
        daily = "python3 ops/run_reassessment.py --daily infra/05-appconfig.bicep"
        asked = "python3 ops/run_reassessment.py ops/reassessment.json"
        self.assertEqual(1, self.WORKFLOW.count(daily))
        self.assertEqual(1, self.WORKFLOW.count(asked))
        step = self.WORKFLOW[self.WORKFLOW.index("          export REASSESSMENT_HOST"):]
        self.assertIn('if [ "$GITHUB_EVENT_NAME" = "schedule" ]; then\n            ' + daily + "\n          else\n", step)
        self.assertIn("            cat ops/reassessment.json\n            " + asked + "\n          fi", step)

    def test_nothing_else_starts_the_check(self):
        on = self.WORKFLOW[self.WORKFLOW.index("\non:\n"):self.WORKFLOW.index("\npermissions:")]
        self.assertEqual(["push", "schedule"], re.findall(r"^  (\w+):", on, flags=re.M))


DIFFERS_DOCUMENTS = [{"name": "Directive on Automated Decision-Making", "added": 2, "retire": 1, "changed": 1},
                     {"name": "Guide on the use of generative artificial intelligence", "added": 0, "retire": 4, "changed": 0}]


def timer_lines(lines):
    """The lines about the record of the timer: from the line that names it to its verdict."""
    start = next(index for index, line in enumerate(lines) if line.startswith("TIMER"))
    return lines[start:next(index for index, line in enumerate(lines) if index >= start and line.startswith("TIMER:")) + 1]


class TheRecordOfTheTimer(unittest.TestCase):
    """The check the Intake starts by itself once a day, by a timer of its host (essential
    outcome 1, the word continuous; docs/spoke-design.md, decision 47). The pipeline reads its
    record: it asks for nothing and writes nothing. The daily check is red when the record is
    not there, is not the timer's, or says that a person must look."""

    INTAKE = ROOT / "src" / "Gatehouse.Intake"

    def test_the_id_of_the_record_is_the_one_the_hub_works_out(self):
        # The same two ids are held by a C# test against RunIdentity.ComputeReassessmentRunId.
        self.assertEqual("run-bd3f1bec244112f3", run_reassessment.check_id("snap-0dc5fea249299ab9", "preview", "timer/2026-11-14"))
        self.assertEqual("run-31c29179913b061c", run_reassessment.check_id("snap-aaaaaaaaaaaaaaaa", "preview", "nightly/1"))
        held = (ROOT / "tests" / "Gatehouse.Intake.Tests" / "DailyWatchTests.cs").read_text(encoding="utf-8")
        self.assertIn('Assert.Equal("run-bd3f1bec244112f3", RunIdentity.ComputeReassessmentRunId("snap-0dc5fea249299ab9", "preview", "timer/2026-11-14"));', held)
        self.assertIn('Assert.Equal("run-31c29179913b061c", RunIdentity.ComputeReassessmentRunId("snap-aaaaaaaaaaaaaaaa", "preview", "nightly/1"));', held)
        identity = (ROOT / "src" / "Gatehouse.Core" / "RunIdentity.cs").read_text(encoding="utf-8")
        self.assertIn('return "run-" + Hex("reassessment|" + Fingerprint(snapshotId, mode, label))[..16];', identity)
        self.assertIn("builder.Append(part.Length.ToString(CultureInfo.InvariantCulture)).Append(':').Append(part).Append('\\n');", identity)

    def test_two_parts_that_join_to_the_same_text_are_two_ids(self):
        self.assertNotEqual(run_reassessment.fingerprint("ab", "c"), run_reassessment.fingerprint("a", "bc"))
        self.assertNotEqual(run_reassessment.check_id(SNAPSHOT, "preview", "timer/2026-11-14"),
                            run_reassessment.check_id(SNAPSHOT, "preview", "timer/2026-11-15"))
        self.assertNotEqual(run_reassessment.check_id(SNAPSHOT, "preview", "timer/2026-11-14"),
                            run_reassessment.check_id(SNAPSHOT, "flag", "timer/2026-11-14"))

    def test_who_asks_when_and_under_which_label_are_the_words_of_the_intake(self):
        timer = (self.INTAKE / "DailyWatch.cs").read_text(encoding="utf-8")
        hour, minute = run_reassessment.TIMER_AT

        self.assertIn(f'public const string RequestedBy = "{run_reassessment.TIMER}";', timer)
        self.assertIn(f'public const string LabelPrefix = "{run_reassessment.TIMER_LABEL}";', timer)
        # Six fields, the first is seconds: second 0, the minute, the hour, every day.
        self.assertIn(f'public const string Schedule = "0 {minute} {hour} * * *";', timer)
        self.assertIn('LabelPrefix + day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)', timer)
        self.assertEqual("timer/2026-11-14", run_reassessment.timer_label(DAY))
        self.assertEqual("timer/2027-01-05", run_reassessment.timer_label(date(2027, 1, 5)))

    def test_the_record_of_a_day_is_read_from_half_an_hour_after_the_time_of_the_timer(self):
        from datetime import timedelta
        for now, day in [
            (datetime(2026, 11, 14, 9, 29, tzinfo=timezone.utc), date(2026, 11, 13)),
            (datetime(2026, 11, 14, 9, 59, 59, tzinfo=timezone.utc), date(2026, 11, 13)),
            (datetime(2026, 11, 14, 10, 0, tzinfo=timezone.utc), DAY),
            (datetime(2026, 11, 14, 23, 59, tzinfo=timezone.utc), DAY),
            (datetime(2026, 11, 15, 0, 0, tzinfo=timezone.utc), DAY),
            # The same moment said in the time of Ottawa is the same day of the timer.
            (datetime(2026, 11, 14, 5, 0, tzinfo=timezone(timedelta(hours=-5))), DAY),
            (datetime(2026, 11, 14, 4, 59, tzinfo=timezone(timedelta(hours=-5))), date(2026, 11, 13)),
            (datetime(2027, 1, 1, 9, 0, tzinfo=timezone.utc), date(2026, 12, 31)),
        ]:
            with self.subTest(now=now):
                self.assertEqual(day, run_reassessment.timer_day(now))

    def test_how_long_after_its_time_a_record_was_made(self):
        for made, minutes in [
            ("2026-11-14T09:30:04.1234567+00:00", 0),
            ("2026-11-14T09:31:12.4051234+00:00", 1),
            ("2026-11-14T04:35:00-05:00", 5),
            ("2026-11-14T16:40:00Z", 430),
            ("2026-11-14T09:29:59+00:00", -1),
            ("2026-11-14T09:31:12", None),  # no zone: not a moment
            ("soon", None),
            (None, None),
        ]:
            with self.subTest(made=made):
                self.assertEqual(minutes, run_reassessment.minutes_after(made, DAY))

    def test_a_daily_check_reads_the_record_of_the_timer_and_says_what_it_holds(self):
        doors = Doors(found=STANDING)
        code, lines = go_daily(doors)
        run_id = run_reassessment.check_id(SNAPSHOT, "preview", "timer/2026-11-14")

        self.assertEqual(0, code)
        self.assertEqual([
            f"TIMER {run_id}: the check of 2026-11-14 (timer/2026-11-14) against {SNAPSHOT}; Checked",
            "  made at 2026-11-14T09:31:12.4051234+00:00, 1 minute(s) after 09:30 UTC; asked by the timer of the Intake",
            "  interface: the record is what interfaces/openapi.json says a run record is",
            f"  pages: the official pages give what is published: 381 chunks, snapshot {SNAPSHOT}",
            "  register: 2 system(s): current 1, not approved 1; would send back to New: no system; could not be compared: no system",
            "TIMER: the pages give what is published, and every approved system stands as it was approved.",
        ], timer_lines(lines))
        self.assertEqual("done", lines[-1])

    def test_the_read_of_the_record_asks_for_nothing_and_uses_the_key_of_the_read_door(self):
        doors = Doors(found=STANDING)
        go_daily(doors)

        # One request, the preview of the pipeline itself. The record of the timer is read once, by its id.
        self.assertEqual(["preview"], [asked["mode"] for asked in doors.asked])
        self.assertEqual([run_reassessment.check_id(SNAPSHOT, "preview", "timer/2026-11-14")], doors.timer_reads)
        self.assertEqual({("POST", "reassessments", ASK_KEY), ("GET", "runs", READ_KEY)}, doors.keys_seen)

    def test_the_record_is_looked_for_under_the_snapshot_the_hub_is_pinned_to(self):
        # The timer asks against the pin. A check by pull request may be against any snapshot:
        # the id of the record of the timer follows from what the hub says it is pinned to.
        other = "snap-aaaaaaaaaaaaaaaa"
        doors = Doors(found=STANDING, pinned=other)
        code, lines = go(PREVIEW, doors)

        self.assertEqual(0, code)
        self.assertNotEqual(other, PREVIEW["snapshotId"])
        self.assertEqual([run_reassessment.check_id(other, "preview", "timer/2026-11-14")], doors.timer_reads)
        self.assertIn(f"  pages: the official pages give what is published: 381 chunks, snapshot {other}", lines)

    def test_before_the_record_of_today_is_due_the_record_of_the_day_before_is_read(self):
        yesterday = date(2026, 11, 13)
        doors = Doors(found=STANDING, timer=timer_record(day=yesterday, made="2026-11-13T09:30:41+00:00"))
        code, lines = go_daily(doors, now=datetime(2026, 11, 14, 9, 45, tzinfo=timezone.utc))

        self.assertEqual(0, code)
        self.assertEqual([run_reassessment.check_id(SNAPSHOT, "preview", "timer/2026-11-13")], doors.timer_reads)
        self.assertIn("  made at 2026-11-13T09:30:41+00:00, 0 minute(s) after 09:30 UTC; asked by the timer of the Intake", lines)

    def test_a_day_without_a_record_of_the_timer_makes_the_daily_check_red(self):
        doors = Doors(found=STANDING, timer=None)
        code, lines = go_daily(doors)
        run_id = run_reassessment.check_id(SNAPSHOT, "preview", "timer/2026-11-14")

        self.assertEqual(1, code)
        self.assertIn(
            f"TIMER: no record of the timer of the Intake for 2026-11-14 ({run_id}: timer/2026-11-14 against {SNAPSHOT}). "
            "The timer asks for its check every day at 09:30 UTC. Did it start? The log of the Intake says. "
            "The Intake reads the pin when an instance starts: a pin that was moved since then gives a record under the older snapshot.", lines)
        self.assertEqual("done, with something a person must look at", lines[-1])
        # The check of the pipeline itself still says what it found.
        self.assertIn("DAILY: every approved system stands as it was approved. No reassessment is required.", lines)

    def test_a_record_of_yesterday_is_not_taken_for_the_record_of_today(self):
        doors = Doors(found=STANDING, timer=timer_record(day=date(2026, 11, 13)))
        code, lines = go_daily(doors)

        self.assertEqual(1, code)
        self.assertTrue(any(line.startswith("TIMER: no record of the timer of the Intake for 2026-11-14") for line in lines))

    def test_a_read_of_the_record_that_fails_makes_the_daily_check_red(self):
        code, lines = go_daily(Doors(found=STANDING, timer_status=500))

        self.assertEqual(1, code)
        self.assertTrue(any(line.startswith("TIMER: the read of the record of the timer of 2026-11-14 (run-") and
                            line.endswith("was answered HTTP 500: the read door is not well") for line in lines), lines)

    def test_pages_that_differ_make_the_daily_check_red_and_each_document_is_named(self):
        seen = watch(documents=DIFFERS_DOCUMENTS, predicted="snap-1111222233334444", chunks=380)
        code, lines = go_daily(Doors(found=STANDING, timer=timer_record(seen=seen)))

        self.assertEqual(1, code)
        self.assertEqual([
            "  pages: DIFFER: Directive on Automated Decision-Making: 2 to add, 1 to retire, 1 of them changed",
            "  pages: DIFFER: Guide on the use of generative artificial intelligence: 0 to add, 4 to retire, 0 of them changed",
            "  pages: the official pages no longer give what is published. A publish would make snap-1111222233334444. "
            "Nothing was published. To read the new texts and to publish, ask for a dry run and then a publish by pull request (ops/indexer.json).",
        ], [line for line in lines if line.startswith("  pages:")])
        self.assertEqual("TIMER: something in the record of the timer is for a person to look at. It is said above.", timer_lines(lines)[-1])

    def test_a_watch_that_was_not_done_makes_the_daily_check_red_with_its_reason(self):
        why = "The standards database refused the run with the code 57P03. The log of the Intake holds the reason."
        code, lines = go_daily(Doors(found=STANDING, timer=timer_record(seen=watch(not_done=why))))

        self.assertEqual(1, code)
        self.assertIn(f"  pages: NOT DONE: the official pages could not be held against what is published: {why}", lines)
        # The register was still held against the pin, and the record says what was found.
        self.assertIn("  register: 2 system(s): current 1, not approved 1; would send back to New: no system; could not be compared: no system", lines)

    def test_a_record_without_a_watch_makes_the_daily_check_red(self):
        code, lines = go_daily(Doors(found=STANDING, timer=timer_record(seen=None)))

        self.assertEqual(1, code)
        self.assertIn("  pages: NOT SAID: the record holds no watch of the official pages.", lines)

    def test_a_watch_that_says_two_things_at_once_is_not_taken_as_unchanged(self):
        for seen in (
            {**watch(documents=DIFFERS_DOCUMENTS), "asPublished": True},       # says as published, and names documents
            {**watch(), "asPublished": False},                       # names no document, and does not say as published
            {**watch(), "asPublished": "true"},                      # a text is not a yes
            {"predictedSnapshotId": SNAPSHOT, "chunks": 381, "documents": []},
        ):
            with self.subTest(seen=seen):
                code, lines = go_daily(Doors(found=STANDING, timer=timer_record(seen=seen)))
                self.assertEqual(1, code)
                self.assertTrue(any(line.startswith("  pages: the official pages no longer give what is published.") for line in lines), lines)

    def test_pages_that_give_another_snapshot_than_the_hub_is_pinned_to_make_the_daily_check_red(self):
        # A publish was made and the pin did not follow: nothing differs at the source, and the
        # hub still judges against the older snapshot.
        seen = watch(predicted="snap-1111222233334444")
        code, lines = go_daily(Doors(found=STANDING, timer=timer_record(seen=seen)))

        self.assertEqual(1, code)
        self.assertIn("  pages: the official pages give what is published: 381 chunks, snapshot snap-1111222233334444", lines)
        self.assertIn(f"  STOP: the pages give snap-1111222233334444, and the hub assesses against {SNAPSHOT}. "
                      "What is published is not what the hub is pinned to.", lines)

    def test_a_record_under_the_label_of_the_timer_that_the_timer_did_not_ask_for_makes_the_daily_check_red(self):
        for change, said in [
            ({"by": "reassessment workflow, run 7"}, "asked for by 'reassessment workflow, run 7'"),
            ({"by": None}, "asked for by None"),
            ({"label": "timer/2026-11-13"}, "labelled 'timer/2026-11-13'"),
            ({"mode": "flag"}, "it is a flag labelled"),
        ]:
            with self.subTest(change=change):
                code, lines = go_daily(Doors(found=STANDING, timer=timer_record(**change)))
                stop = [line for line in lines if line.startswith("  STOP: this is not the record of the timer:")]
                self.assertEqual(1, code)
                self.assertEqual(1, len(stop), lines)
                self.assertIn(said, stop[0])
                self.assertTrue(stop[0].endswith("The timer asks for a preview labelled 'timer/2026-11-14' as 'the timer of the Intake'."))

    def test_a_check_of_the_timer_that_did_not_end_as_checked_makes_the_daily_check_red(self):
        for state, stopped, said in [
            ("Drafting", None, "  register: the check of the timer is Drafting, not Checked."),
            ("Failed", "The snapshot is not in the standards database.",
             "  register: the check of the timer is Failed, not Checked: The snapshot is not in the standards database."),
        ]:
            with self.subTest(state=state):
                code, lines = go_daily(Doors(found=STANDING, timer=timer_record(state=state, stopped=stopped)))
                self.assertEqual(1, code)
                self.assertIn(said, lines)

    def test_a_system_the_record_of_the_timer_would_send_back_makes_the_daily_check_red(self):
        for outcome in run_reassessment.SENT_BACK + (run_reassessment.CANNOT,):
            with self.subTest(outcome=outcome):
                found = [system(5, "current"), system(9, outcome)]
                code, lines = go_daily(Doors(found=STANDING, timer=timer_record(found=found)))
                self.assertEqual(1, code)
                expected = ("would send back to New: no system; could not be compared: [9]" if outcome == run_reassessment.CANNOT
                            else "would send back to New: [9]; could not be compared: no system")
                self.assertTrue(any(line.startswith("  register: 2 system(s): ") and line.endswith(expected) for line in lines), lines)

    def test_a_hub_that_names_no_pin_gives_no_id_to_read_and_the_daily_check_is_red(self):
        for pinned in (None, "", "latest"):
            with self.subTest(pinned=pinned):
                doors = Doors(found=STANDING, pinned=pinned, timer=None)
                code, lines = go_daily(doors)
                self.assertEqual(1, code)
                self.assertEqual([], doors.timer_reads)
                self.assertIn(f"TIMER: the hub names no pinned snapshot ({pinned!r}), so the record of the timer of 2026-11-14 cannot be found.", lines)
                # The daily check is red for the pin as well. The read alone says it too.
                self.assertEqual(1, run_reassessment.read_timer(pinned, "intake.invalid", READ_KEY, doors, [].append, NOW))
                self.assertEqual([], doors.timer_reads)

    def test_a_check_by_pull_request_prints_the_record_of_the_timer_and_is_not_red_for_it(self):
        for timer in (None, timer_record(seen=watch(documents=DIFFERS_DOCUMENTS)), timer_record(by="someone"), timer_record(state="Failed")):
            with self.subTest(timer=timer):
                doors = Doors(found=STANDING, timer=timer)
                code, lines = go(PREVIEW, doors)
                self.assertEqual(0, code)
                self.assertEqual(1, len(doors.timer_reads))
                self.assertTrue(any(line.startswith("TIMER") for line in lines))
                self.assertEqual("done", lines[-1])

    def test_a_flag_by_pull_request_reads_the_record_once_and_is_asked_for_as_before(self):
        doors = Doors(timer=None)
        code, lines = go({**PREVIEW, "mode": "flag", "expectFlagged": [4, 7]}, doors)

        self.assertEqual(0, code)
        self.assertEqual(["preview", "flag"], [asked["mode"] for asked in doors.asked])
        self.assertEqual(1, len(doors.timer_reads))
        self.assertLess(next(index for index, line in enumerate(lines) if line.startswith("TIMER")),
                        next(index for index, line in enumerate(lines) if line.startswith("FLAG:")))

    def test_a_preview_that_did_not_end_reads_no_record_of_the_timer(self):
        doors = Doors(end_state="Failed", stopped="stopped")
        code, lines = go_daily(doors)

        self.assertEqual(1, code)
        self.assertEqual([], doors.timer_reads)

    def test_nothing_of_the_record_is_printed_but_names_counts_and_times(self):
        # The record of a check holds no registration text, and the watch holds no text of a page.
        record = timer_record(seen=watch(documents=DIFFERS_DOCUMENTS))
        record["reassessment"]["systems"] = [dict(system(5, "current"), why="a reason that stays in the record")]
        code, lines = go_daily(Doors(found=STANDING, timer=record))

        self.assertNotIn("a reason that stays in the record", "\n".join(timer_lines(lines)))
        self.assertNotIn(READ_KEY, "\n".join(lines))


AS_THE_INTERFACE_SAYS = "  interface: the record is what interfaces/openapi.json says a run record is"
DIFFERS = "  STOP: the record differs from the published interface (interfaces/openapi.json, RunRecord) in {count} place(s):"


class TheRecordsAgainstTheInterface(unittest.TestCase):
    """Each record the script reads is held against the published interface, the way a read of
    a card is (essential outcome 2C). A system that reads the record of a check builds on
    interfaces/openapi.json: the check says on every run whether the record is what that file
    says. A record of the run that differs is red. The record of the timer that differs is red
    for the daily check, and a check by pull request says it and stays what it is."""

    def test_a_preview_says_that_its_record_is_what_the_interface_says(self):
        code, lines = go(PREVIEW, Doors())

        self.assertEqual(0, code)
        # Once for the record of the preview and once for the record of the timer.
        self.assertEqual(2, lines.count(AS_THE_INTERFACE_SAYS))
        check = next(index for index, line in enumerate(lines) if line.startswith("CHECK "))
        counts = next(index for index, line in enumerate(lines) if line.startswith("  4 system(s):"))
        self.assertEqual(AS_THE_INTERFACE_SAYS, lines[counts + 1])
        self.assertLess(check, counts)

    def test_a_flag_says_it_for_the_preview_for_the_flag_and_for_the_timer(self):
        code, lines = go({**PREVIEW, "mode": "flag", "expectFlagged": [4, 7]}, Doors())

        self.assertEqual(0, code)
        self.assertEqual(3, lines.count(AS_THE_INTERFACE_SAYS))

    def test_the_fake_of_these_tests_is_a_record_as_the_file_says_and_the_file_is_the_published_one(self):
        # The script is given no interface here, so it reads interfaces/openapi.json itself.
        import interface_check
        record = timer_record(seen=watch(documents=DIFFERS_DOCUMENTS))
        self.assertEqual([], interface_check.record_problems(record))
        self.assertEqual([], interface_check.record_problems(timer_record(seen=watch(not_done="a reason"))))
        self.assertEqual("reassessment", record["promptVersion"])
        desk = (ROOT / "src" / "Gatehouse.Hub" / "ReassessmentDesk.cs").read_text(encoding="utf-8")
        self.assertIn("runId, Register, 0, 0, Kind, RunState.Preparing.ToString(), asked.Id,", desk)
        self.assertIn('public const string Kind = "reassessment";', desk)

    def test_a_record_of_the_run_that_holds_a_name_the_interface_does_not_know_is_red_in_every_mode(self):
        for request, daily in ((PREVIEW, False), (None, True)):
            with self.subTest(daily=daily):
                doors = Doors(found=STANDING, beside={"surprise": 1})
                code, lines = go_daily(doors) if daily else go(request, doors)

                self.assertEqual(1, code)
                self.assertIn(DIFFERS.format(count=1), lines)
                self.assertTrue(any(line.startswith("    ") and "surprise" in line for line in lines), lines)
                self.assertIn(
                    "STOP: the record of the preview differs from the published interface. The places are said above. "
                    "The interface file or the hub is wrong: a system that reads the record builds on that file.", lines)
                self.assertEqual("done, with something a person must look at", lines[-1])
                # The record of the timer is still read, and it is as the file says.
                self.assertEqual(1, lines.count(AS_THE_INTERFACE_SAYS))

    def test_a_flag_is_not_asked_for_when_the_record_of_its_preview_differs(self):
        # A flag writes on cards, and it rests on what the script read in the preview. The
        # preview names the expected systems here, and still no flag is asked for.
        doors = Doors(beside={"surprise": 1})
        code, lines = go({**PREVIEW, "mode": "flag", "expectFlagged": [4, 7]}, doors)

        self.assertEqual(1, code)
        self.assertEqual(["preview"], [asked["mode"] for asked in doors.asked])
        self.assertIn("PREVIEW: would send back to New: [4, 7]; could not be compared: no system", lines)
        self.assertIn(
            "STOP: the record of the preview differs from the published interface, so what it says may have been read wrong. "
            "The places are said above. No flag was asked for and nothing was written on a card.", lines)
        self.assertFalse(any(line.startswith("FLAG:") for line in lines))

    def test_a_flag_whose_own_record_differs_is_red_and_says_which_record(self):
        doors = Doors(beside={"surprise": 1}, only="flag")
        code, lines = go({**PREVIEW, "mode": "flag", "expectFlagged": [4, 7]}, doors)

        self.assertEqual(1, code)
        self.assertEqual(["preview", "flag"], [asked["mode"] for asked in doors.asked])
        self.assertIn("FLAG: sent back to New: [4, 7]", lines)
        self.assertIn(
            "STOP: the record of the flag differs from the published interface. The places are said above. "
            "The interface file or the hub is wrong: a system that reads the record builds on that file.", lines)
        self.assertEqual("done, with something a person must look at", lines[-1])

    def test_a_record_that_lacks_a_part_or_holds_a_wrong_kind_is_named_place_by_place(self):
        for doors, named in (
            (Doors(found=STANDING, beside={"workItemId": "0"}), "workItemId"),
            (Doors(found=STANDING, beside={"createdAt": None}), "createdAt"),
            # A person is an id and a name. A record never holds an email.
            (Doors(found=STANDING, beside={"requestedBy": {"id": None, "name": "x", "email": "someone@example.invalid"}}), "email"),
            (Doors(found=STANDING, lacks=("eventId",)), "eventId"),
            (Doors(found=STANDING, lacks=("requestedBy", "updatedAt")), "updatedAt"),
        ):
            with self.subTest(named=named):
                code, lines = go(PREVIEW, doors)
                self.assertEqual(1, code)
                self.assertTrue(any(line.startswith("    ") and named in line for line in lines), lines)
                self.assertTrue(any(line.startswith("STOP: the record of the preview differs") for line in lines))

    def test_no_more_than_ten_places_are_printed_and_the_rest_are_counted(self):
        beside = {f"surprise{number}": number for number in range(13)}
        code, lines = go(PREVIEW, Doors(found=STANDING, beside=beside))

        self.assertEqual(1, code)
        self.assertIn(DIFFERS.format(count=13), lines)
        self.assertEqual(10, len([line for line in lines if line.startswith("    ") and "surprise" in line]))
        self.assertIn("    and 3 more", lines)

    def test_a_record_of_the_timer_that_differs_makes_the_daily_check_red(self):
        record = {**timer_record(), "surprise": 1}
        code, lines = go_daily(Doors(found=STANDING, timer=record))

        self.assertEqual(1, code)
        said = timer_lines(lines)
        self.assertIn(DIFFERS.format(count=1), said)
        self.assertEqual("TIMER: something in the record of the timer is for a person to look at. It is said above.", said[-1])
        # What the record holds is still said: the pages and the register.
        self.assertIn(f"  pages: the official pages give what is published: 381 chunks, snapshot {SNAPSHOT}", said)
        # The record of the run itself is as the file says, so the run names no record of its own.
        self.assertFalse(any(line.startswith("STOP: the record of the") for line in lines))

    def test_a_record_of_the_timer_that_differs_is_said_by_a_check_by_pull_request_and_is_not_red(self):
        record = {**timer_record(), "surprise": 1}
        code, lines = go(PREVIEW, Doors(found=STANDING, timer=record))

        self.assertEqual(0, code)
        self.assertIn(DIFFERS.format(count=1), timer_lines(lines))
        self.assertEqual("done", lines[-1])

    def test_a_watch_that_is_not_what_the_interface_says_is_named(self):
        # The watch is new in version 0.13.0 of the interface: a record of the timer whose watch
        # holds another name, or lacks one, is not the document a reader was told to expect.
        for seen, named in (
            ({**watch(), "pages": 6}, "pages"),
            ({"predictedSnapshotId": SNAPSHOT, "chunks": 381, "documents": []}, "asPublished"),
            ({**watch(documents=[{"name": "Directive", "new": 1, "retire": 0, "changed": 0}])}, "added"),
        ):
            with self.subTest(seen=seen):
                code, lines = go_daily(Doors(found=STANDING, timer=timer_record(seen=seen)))
                self.assertEqual(1, code)
                self.assertTrue(any(line.startswith("    ") and named in line for line in timer_lines(lines)), timer_lines(lines))

    def test_the_script_holds_a_record_against_the_file_it_is_given(self):
        # A file that asks for a name no record has makes every record differ: the check reads the file.
        import copy
        import interface_check
        asks_more = copy.deepcopy(interface_check.load(interface_check.OPENAPI))
        asks_more["components"]["schemas"]["RunRecord"]["required"].append("region")
        lines, clock = [], Clock()
        code = run_reassessment.run(
            run_reassessment.check_request(dict(PREVIEW)), "intake.invalid", ASK_KEY, READ_KEY, call=Doors(found=STANDING),
            say=lines.append, sleep=clock.sleep, clock=clock, environment={"GITHUB_RUN_ID": "77", "GITHUB_RUN_ATTEMPT": "2"},
            now=lambda: NOW, interface=asks_more)

        self.assertEqual(1, code)
        self.assertEqual(2, lines.count(DIFFERS.format(count=1)))
        self.assertEqual(0, lines.count(AS_THE_INTERFACE_SAYS))


if __name__ == "__main__":
    unittest.main()

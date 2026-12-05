"""The results workflow's script: the request file, the knock, the delivery, the three hashes it
holds against each other, and when the job is red. A fake stands in for the door of the Intake
and for the hub: it names a file as the door does, and attaches it to the card of a system once."""
import hashlib
import json
import sys
import tempfile
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "ops"))

import interface_check  # noqa: E402
import run_evaluation  # noqa: E402
import run_results  # noqa: E402

ASK_KEY = "not-a-real-ask-key-0000"
READ_KEY = "not-a-real-read-key-1111"
CARD = 3
FILE = {"measuredOn": "2026-11-11", "producedBy": "The evaluation batches of 11 November",
        "results": [{"measure": "gatehouse-wrong-findings", "value": 10.1, "sample": 525}]}
REQUEST = {"workItemId": CARD, "results": FILE, "reason": "a test"}
FULL = "The card of work item 3 holds 20 results files from the door, and 20 is the most. A person takes old ones away first. Nothing was attached."


def part_as_sent(body):
    """The text of the part "results" in a body as the real call writes it on the wire. The door
    hashes that text, so the fake must: a hash of the parsed file would prove nothing."""
    wire = json.dumps(body)
    start = wire.index('"results": ') + len('"results": ')
    _, end = json.JSONDecoder().raw_decode(wire, start)
    return wire[start:end]


class Doors:
    """Stands in for the Intake and the hub. The door hashes the file as it arrived and names it by
    its day and that hash. The hub attaches a file the card does not hold, and says so when the
    card holds it. A delivery walks: not there (404), Drafting, then its end."""

    def __init__(self, ask_status=202, never_ends=False, on_card=(), refuses=None, extra=None, door_changes=False,
                 another=None, names_nothing=False):
        self.ask_status, self.never_ends, self.refuses, self.extra = ask_status, never_ends, refuses, extra
        self.door_changes, self.another, self.names_nothing = door_changes, another, names_nothing
        self.card = list(on_card)
        self.asked, self.reads, self.keys_seen, self.deliveries, self.docs = [], {}, set(), {}, {}

    def __call__(self, method, url, key, body=None, timeout=60):
        door = url.rsplit("/api/", 1)[1].split("/")[0]
        self.keys_seen.add((method, door, key))
        if method == "POST":
            assert door == "results", url
            self.asked.append(body)
            if self.ask_status != 202:
                return self.ask_status, "results is not a results file: it has no measuredOn"
            text = part_as_sent(body) + (" " if self.door_changes else "")
            sha = hashlib.sha256(text.encode("utf-8")).hexdigest()
            name = f"door-{body['results']['measuredOn']}-{sha[:12]}.measures.json"
            run_id = "run-" + hashlib.sha256(f"results|{body['workItemId']}|{sha}|{body['label']}".encode()).hexdigest()[:16]
            self.deliveries[run_id] = {"workItemId": body["workItemId"], "label": body["label"], "name": name, "sha256": sha,
                                       "bytes": len(text.encode("utf-8")), "requestedBy": body.get("requestedBy")}
            return 202, json.dumps({"runId": run_id, "workItemId": body["workItemId"], "label": body["label"], "name": name,
                                    "sha256": sha, "read": f"/api/runs/0/{run_id}", "note": "Taken."})

        assert door == "runs", url
        work_item, run_id = url.rsplit("/api/runs/", 1)[1].split("/")
        assert work_item == "0", url  # the record of a delivery is under work item id 0
        seen = self.reads.get(run_id, 0)
        self.reads[run_id] = seen + 1
        if seen == 0:
            return 404, "No run"
        if seen == 1 or self.never_ends:
            return 200, json.dumps(self.record(run_id, "Drafting"))
        return 200, json.dumps(self.end(run_id))

    def record(self, run_id, state, attachment=None, already=False, refused=None):
        asked = self.deliveries[run_id]
        doc = {
            "id": run_id, "workItemId": 0, "revision": 0, "phase": 0, "promptVersion": "results", "state": state,
            "eventId": "results-" + run_id,
            "requestedBy": {"id": None, "name": asked["requestedBy"]} if asked["requestedBy"] else None,
            "createdAt": "2026-11-12T07:00:00+00:00", "updatedAt": "2026-11-12T07:00:01+00:00",
            "hubCommit": "21bb858f3a0c9d4e5f60718293a4b5c6d7e8f901",
            "provided": {"workItemId": asked["workItemId"], "label": asked["label"], "name": asked["name"], "sha256": asked["sha256"],
                         "bytes": asked["bytes"], "attachmentId": attachment, "onCardAlready": already, "refused": refused},
        }
        if self.another:
            doc["provided"].update(self.another)
        if self.extra:
            doc.update(self.extra)
        return doc

    def end(self, run_id):
        """What the hub does with the delivery, once, and the record it leaves."""
        if run_id in self.docs:
            return self.docs[run_id]
        name = self.deliveries[run_id]["name"]
        if self.refuses:
            doc = self.record(run_id, "Failed", refused=self.refuses)
        elif self.names_nothing:
            doc = self.record(run_id, "Checked")
        elif name in self.card:
            doc = self.record(run_id, "Checked", already=True)
        else:
            self.card.append(name)
            doc = self.record(run_id, "Checked", attachment="00000000-0000-4000-8000-000000000001")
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

    code = run_results.run(
        run_results.check_request(dict(request)), "intake.invalid", ASK_KEY, READ_KEY,
        call=doors, say=lines.append, sleep=clock.sleep, clock=clock, knock=knock,
        environment={"GITHUB_RUN_ID": "77", "GITHUB_RUN_ATTEMPT": "2"} if environment is None else environment)
    return code, lines, knocks


def sha_of(results=FILE):
    """The fake's own hash of the file as it goes on the wire."""
    return hashlib.sha256(json.dumps(results).encode("utf-8")).hexdigest()


class Request(unittest.TestCase):
    def test_a_request_is_read_with_its_defaults(self):
        self.assertEqual(
            run_results.check_request({**REQUEST, "reason": "  the measures of 11 November  "}),
            {"workItemId": CARD, "results": FILE, "timeoutMinutes": 10, "reason": "the measures of 11 November"})
        self.assertEqual(run_results.check_request({**REQUEST, "timeoutMinutes": 20})["timeoutMinutes"], 20)

    def test_a_request_with_a_wrong_part_stops_with_the_part(self):
        wrong = [
            ([REQUEST], "the file must hold one JSON object"),
            ({**REQUEST, "label": "mine"}, "unknown field(s): label"),
            ({**REQUEST, "workItemId": 0}, "workItemId must be"),
            ({**REQUEST, "workItemId": "3"}, "workItemId must be"),
            ({**REQUEST, "workItemId": True}, "workItemId must be"),
            ({"results": FILE, "reason": "a test"}, "workItemId must be"),
            ({"workItemId": CARD, "reason": "a test"}, "results must be"),
            ({**REQUEST, "results": [FILE]}, "results must be"),
            ({**REQUEST, "results": {}}, "results must be"),
            ({**REQUEST, "results": json.dumps(FILE)}, "results must be"),
            ({**REQUEST, "reason": " "}, "reason cannot be empty"),
            ({"workItemId": CARD, "results": FILE}, "reason cannot be empty"),
            ({**REQUEST, "timeoutMinutes": 0}, "timeoutMinutes must be"),
            ({**REQUEST, "timeoutMinutes": 21}, "timeoutMinutes must be"),
            ({**REQUEST, "timeoutMinutes": True}, "timeoutMinutes must be"),
            ({**REQUEST, "timeoutMinutes": "5"}, "timeoutMinutes must be"),
        ]
        for request, named in wrong:
            with self.subTest(named=named, request=request):
                with self.assertRaises(SystemExit) as stopped:
                    run_results.check_request(request)
                self.assertTrue(str(stopped.exception).startswith("ops/results.json: " + named), str(stopped.exception))

    def test_a_file_the_published_interface_refuses_stops_the_request_before_anything_is_sent(self):
        # The door refused a delivery on 13 November 2026: what produced the numbers was said in
        # 207 characters, and the interface allows 200. The request had passed every test.
        wrong = [
            ({**FILE, "producedBy": "x" * 201}, "results.producedBy"),
            ({**FILE, "producedBy": ""}, "results.producedBy"),
            ({**FILE, "measuredOn": "12 November"}, "results.measuredOn"),
            ({**FILE, "results": []}, "results.results"),
            ({**FILE, "note": "a part the interface does not name"}, "note"),
            ({"measuredOn": FILE["measuredOn"], "results": FILE["results"]}, "producedBy"),
            ({**FILE, "results": [{"measure": "gatehouse-wrong-findings"}]}, "value"),
        ]
        for file, named in wrong:
            with self.subTest(named=named, file=file):
                with self.assertRaises(SystemExit) as stopped:
                    run_results.check_request({**REQUEST, "results": file})
                said = str(stopped.exception)
                self.assertTrue(said.startswith("ops/results.json: results is not a results file as interfaces/openapi.json says"), said)
                self.assertIn(named, said)
        self.assertEqual(run_results.not_a_results_file({**FILE, "producedBy": "x" * 200}), [])
        self.assertEqual(run_results.check_request(REQUEST)["results"], FILE)

    def test_a_refused_file_is_never_sent(self):
        doors = Doors()
        with tempfile.TemporaryDirectory() as folder:
            path = Path(folder) / "results.json"
            path.write_text(json.dumps({**REQUEST, "results": {**FILE, "producedBy": "x" * 201}}), encoding="utf-8")
            with self.assertRaises(SystemExit):
                run_results.load_request(path)
        self.assertEqual(doors.asked, [])

    def test_the_file_is_read_from_its_path(self):
        with tempfile.TemporaryDirectory() as folder:
            path = Path(folder) / "results.json"
            path.write_text(json.dumps(REQUEST), encoding="utf-8")
            self.assertEqual(run_results.load_request(path)["workItemId"], CARD)


class Delivery(unittest.TestCase):
    def test_a_file_is_sent_once_and_the_log_says_what_the_hub_did_with_it(self):
        doors = Doors()
        code, lines, knocks = go(REQUEST, doors)

        self.assertEqual(code, 0, lines)
        sha = sha_of()
        name = f"door-2026-11-11-{sha[:12]}.measures.json"
        run_id = next(iter(doors.deliveries))
        size = len(json.dumps(FILE).encode("utf-8"))
        self.assertEqual(lines, [
            "reason: a test",
            "DOOR: a request without a key is refused (401).",
            f"sent: results for work item 3 are delivery {run_id} (ops-77.2); the door named the file {name}, SHA-256 {sha}",
            "[0s] not started",
            "[10s] Drafting",
            "[20s] Checked",
            "",
            f"DELIVERY {run_id}: Checked; sent by results workflow, run 77; the hub at commit 21bb858f3a0c9d4e5f60718293a4b5c6d7e8f901",
            "  interface: the record is what interfaces/openapi.json says a run record is",
            f"ATTACHED: {name} to the card of work item 3, {size} bytes, SHA-256 {sha}.",
            "NEXT: the next assessment of the card holds the file against the measures of the organization. "
            "An approval of the card made before no longer covers it: a check of the register names the card.",
            "done",
        ])
        # One knock at the door itself, and one delivery: the file, a label of this run, and who sends it.
        self.assertEqual(knocks, ["https://intake.invalid/api/results"])
        self.assertEqual(doors.asked, [{"workItemId": CARD, "label": "ops-77.2", "results": FILE, "requestedBy": "results workflow, run 77"}])
        self.assertEqual(doors.card, [name])

    def test_the_same_file_sent_by_a_later_run_is_attached_once_and_that_is_not_red(self):
        doors = Doors()
        go(REQUEST, doors)

        code, lines, _ = go(REQUEST, doors, environment={"GITHUB_RUN_ID": "78", "GITHUB_RUN_ATTEMPT": "1"})

        self.assertEqual(code, 0, lines)
        name = f"door-2026-11-11-{sha_of()[:12]}.measures.json"
        self.assertIn(f"ALREADY: {name} was on the card of work item 3 before this delivery. The same file is attached once.", lines)
        self.assertFalse(any(line.startswith("ATTACHED") for line in lines), lines)
        self.assertEqual(lines[-1], "done")
        # Two deliveries, each with its own record, and one file on the card.
        self.assertEqual([one["label"] for one in doors.asked], ["ops-77.2", "ops-78.1"])
        self.assertEqual(len(doors.docs), 2)
        self.assertEqual(doors.card, [name])

    def test_each_key_goes_to_its_own_door_and_no_key_is_printed(self):
        doors = Doors()
        _, lines, _ = go(REQUEST, doors)

        self.assertEqual(doors.keys_seen, {("POST", "results", ASK_KEY), ("GET", "runs", READ_KEY)})
        said = "\n".join(lines)
        self.assertNotIn(ASK_KEY, said)
        self.assertNotIn(READ_KEY, said)

    def test_no_number_of_the_file_is_in_the_log_of_the_script(self):
        _, lines, _ = go(REQUEST, Doors())

        self.assertNotIn("10.1", "\n".join(lines))

    def test_by_hand_the_delivery_says_so_and_the_label_is_of_the_moment(self):
        doors = Doors()
        code, lines, _ = go(REQUEST, doors, environment={})

        self.assertEqual(code, 0, lines)
        self.assertEqual(doors.asked[0]["requestedBy"], "run_results.py, by hand")
        self.assertRegex(doors.asked[0]["label"], r"^local-[0-9]{8}T[0-9]{6}Z$")


class TheHash(unittest.TestCase):
    """The door hashes the text of the part "results" as it arrived. The script holds the hash of
    what it sent against it, so the two must be the hash of the same text, for any file."""

    FILES = [
        FILE,
        # Signs outside ASCII, a number with an exponent, and a negative one.
        {"measuredOn": "2026-11-11", "producedBy": "Évaluation de novembre ☃",
         "results": [{"measure": "a", "value": 1e-07}, {"measure": "b", "value": -3, "sample": 12}]},
    ]

    def test_the_hash_the_script_holds_is_the_hash_of_the_part_as_the_real_call_puts_it_on_the_wire(self):
        sent = []

        class Answer:
            status = 202

            def __enter__(self):
                return self

            def __exit__(self, *details):
                return False

            def read(self):
                return b"{}"

        def opened(request, timeout):
            sent.append(request.data)
            return Answer()

        original = run_evaluation.urllib.request.urlopen
        run_evaluation.urllib.request.urlopen = opened
        try:
            for file in self.FILES:
                run_evaluation.call("POST", "https://intake.invalid/api/results", ASK_KEY,
                                    {"workItemId": CARD, "label": "ops-77.2", "results": file, "requestedBy": "a test"})
        finally:
            run_evaluation.urllib.request.urlopen = original

        self.assertEqual(len(sent), len(self.FILES))
        for file, wire in zip(self.FILES, sent):
            with self.subTest(file=file["producedBy"]):
                text = wire.decode("utf-8")
                start = text.index('"results": ') + len('"results": ')
                parsed, end = json.JSONDecoder().raw_decode(text, start)
                # The part on the wire is the file, and its text has the hash the script holds.
                self.assertEqual(parsed, file)
                self.assertEqual(hashlib.sha256(text[start:end].encode("utf-8")).hexdigest(), run_results.sha256_of(file))
                # The fake of the door reads the same text.
                self.assertEqual(part_as_sent(json.loads(text)), text[start:end])

    def test_a_door_that_took_another_text_is_red_and_both_hashes_are_named(self):
        doors = Doors(door_changes=True)
        code, lines, _ = go(REQUEST, doors)

        self.assertEqual(code, 1)
        taken = next(iter(doors.deliveries.values()))["sha256"]
        self.assertNotEqual(taken, sha_of())
        stop = [line for line in lines if line.startswith("STOP")]
        self.assertEqual(len(stop), 1, lines)
        self.assertIn(f"this script sent a file with SHA-256 {sha_of()}, and the door took one with {taken}.", stop[0])
        self.assertIn(f"look at the record of the delivery {next(iter(doors.deliveries))} before anything else.", stop[0])
        # It does not wait for a record it would then call good.
        self.assertEqual(doors.reads, {})
        self.assertEqual(lines[-1], "done, with something a person must look at")


class WhenTheJobIsRed(unittest.TestCase):
    def test_a_door_that_answers_without_a_key_stops_everything(self):
        # 404 too: a door that is not there is not a door that refuses.
        for status in (400, 404, 202, 200):
            with self.subTest(status=status):
                doors = Doors()
                code, lines, _ = go(REQUEST, doors, knocked=status)
                self.assertEqual(code, 1)
                self.assertEqual(doors.asked, [])
                self.assertIn(f"FAILED: the door answered {status} to a request without a key. It must refuse it. Nothing was sent.", lines)
                self.assertEqual(lines[-1], "done, with something a person must look at")

    def test_a_door_that_refuses_a_call_without_a_key_is_said(self):
        for status in (401, 403):
            with self.subTest(status=status):
                code, lines, _ = go(REQUEST, Doors(), knocked=status)
                self.assertEqual(code, 0)
                self.assertIn(f"DOOR: a request without a key is refused ({status}).", lines)

    def test_a_knock_that_gets_no_answer_is_said_and_the_delivery_goes_on(self):
        for status in (0, 503):
            with self.subTest(status=status):
                code, lines, _ = go(REQUEST, Doors(), knocked=status)
                self.assertEqual(code, 0)
                self.assertIn(f"DOOR: the request without a key got no answer from the door ({status}), so this run does not show that it is refused.", lines)

    def test_a_file_the_door_refuses_is_red_with_the_words_of_the_door(self):
        doors = Doors(ask_status=400)
        code, lines, _ = go(REQUEST, doors)

        self.assertEqual(code, 1)
        self.assertIn("STOP: the door answered HTTP 400: results is not a results file: it has no measuredOn", lines)
        self.assertEqual(doors.reads, {})

    def test_a_delivery_that_never_ends_is_red_after_its_time(self):
        code, lines, _ = go({**REQUEST, "timeoutMinutes": 2}, Doors(never_ends=True))

        self.assertEqual(code, 1)
        self.assertTrue(any(line.startswith("STOP: the delivery run-") and "did not end in 2 minute(s)" in line for line in lines), lines)
        self.assertTrue(any("worker-sub" in line and "ResultsProvided" in line for line in lines), lines)

    def test_a_delivery_the_hub_refused_is_red_with_its_reason(self):
        doors = Doors(refuses=FULL)
        code, lines, _ = go(REQUEST, doors)

        self.assertEqual(code, 1)
        self.assertIn(f"REFUSED: {FULL}", lines)
        self.assertFalse(any(line.startswith(("ATTACHED", "ALREADY")) for line in lines), lines)
        self.assertEqual(doors.card, [])
        self.assertEqual(lines[-1], "done, with something a person must look at")

    def test_a_record_about_another_file_system_or_delivery_is_red(self):
        for another in ({"sha256": "0" * 64}, {"workItemId": 4}, {"label": "ops-76.1"}):
            with self.subTest(another=another):
                code, lines, _ = go(REQUEST, Doors(another=another))

                self.assertEqual(code, 1)
                self.assertTrue(any(line.startswith("STOP: the record is about work item") for line in lines), lines)
                self.assertFalse(any(line.startswith(("ATTACHED", "ALREADY")) for line in lines), lines)

    def test_a_delivery_that_ended_well_and_names_no_file_on_the_card_is_red(self):
        code, lines, _ = go(REQUEST, Doors(names_nothing=True))

        self.assertEqual(code, 1)
        self.assertIn("STOP: the delivery ended as Checked, and the record names no attachment and does not say that the file was on the card.", lines)

    def test_a_record_that_differs_from_the_interface_is_red(self):
        code, lines, _ = go(REQUEST, Doors(extra={"titleOfTheSystem": "Gatehouse"}))

        self.assertEqual(code, 1)
        said = "\n".join(lines)
        self.assertIn("FAILED: the record differs from the published interface", said)
        self.assertIn("titleOfTheSystem", said)
        self.assertEqual(lines[-1], "done, with something a person must look at")

    def test_the_fake_records_are_what_the_interface_says(self):
        # Otherwise the tests above would pass on a record the live read would call red.
        attached, already, refused = Doors(), Doors(on_card=[f"door-2026-11-11-{sha_of()[:12]}.measures.json"]), Doors(refuses=FULL)
        for doors in (attached, already, refused):
            go(REQUEST, doors)
            doc = next(iter(doors.docs.values()))
            self.assertEqual([], interface_check.record_problems(doc))
        self.assertTrue(next(iter(already.docs.values()))["provided"]["onCardAlready"])
        self.assertEqual(next(iter(refused.docs.values()))["state"], "Failed")

    def test_what_the_fake_door_answers_is_what_the_interface_says_the_door_answers(self):
        doors = Doors()
        _, text = doors("POST", "https://intake.invalid/api/results", ASK_KEY,
                        {"workItemId": CARD, "label": "ops-77.2", "results": FILE, "requestedBy": "a test"})
        answer = json.loads(text)
        schema = interface_check.load(interface_check.OPENAPI)["components"]["schemas"]["ResultsAsked"]

        self.assertEqual(sorted(answer), sorted(schema["properties"]))
        self.assertEqual(sorted(schema["required"]), sorted(schema["properties"]))
        # And what the script sends is what the interface says the door takes.
        ask = interface_check.load(interface_check.OPENAPI)["components"]["schemas"]["ResultsAsk"]
        self.assertEqual(sorted(doors.asked[0]), sorted(ask["properties"]))


class TheStoreOfTheDoor(unittest.TestCase):
    """The door keeps a file for the hub in the container of deliveries, and the words of the
    code say how many days. That number is a rule of the organization, in one file. These tests
    run for every pull request, also for one that only changes the rules."""

    def test_a_file_waits_as_long_as_the_rule_of_the_store_says(self):
        import re
        rules = json.loads((ROOT / "rules" / "data-rules.json").read_text(encoding="utf-8"))
        source = (ROOT / "src" / "Gatehouse.Core" / "StagedResults.cs").read_text(encoding="utf-8")
        days = re.findall(r"public const int DaysKept = ([0-9]+);", source)
        self.assertEqual(len(days), 1, "StagedResults.cs must say once how many days a file is kept")
        self.assertEqual(int(days[0]), rules["retentionDays"]["deliveryIds"])
        # 0 days means "kept until a person deletes it". A file that waits for the hub must not stay.
        self.assertGreater(rules["retentionDays"]["deliveryIds"], 0)

    def test_the_event_of_a_delivery_has_no_place_for_the_file(self):
        event = json.loads((ROOT / "interfaces" / "events" / "gatehouse-event.schema.json").read_text(encoding="utf-8"))
        named = event["properties"]["data"]["properties"]["results"]
        self.assertEqual(sorted(named["properties"]), ["bytes", "label", "name", "sha256"])
        self.assertIs(named["additionalProperties"], False)
        self.assertEqual(sorted(named["required"]), ["bytes", "label", "name", "sha256"])

    def test_the_guide_gives_a_sender_the_limits_of_the_code(self):
        import re
        guide = (ROOT / "interfaces" / "README.md").read_text(encoding="utf-8")
        measures = (ROOT / "src" / "Gatehouse.Core" / "Measures.cs").read_text(encoding="utf-8")
        desk = (ROOT / "src" / "Gatehouse.Hub" / "ResultsDesk.cs").read_text(encoding="utf-8")
        self.assertEqual(re.findall(r"public const int DoorCharsAtMost = ([0-9]+) \* ([0-9]+);", measures), [("32", "1024")])
        self.assertIn("The file may be 32,768 characters long.", guide)
        self.assertEqual(re.findall(r"public const int DoorFilesAtMost = ([0-9]+);", desk), ["20"])
        self.assertIn("A card holds at most 20 files from this door.", guide)
        self.assertIn("for 7 days at most", guide)

    def test_the_work_queue_lets_the_type_of_a_delivery_through(self):
        messaging = (ROOT / "infra" / "07-messaging.bicep").read_text(encoding="utf-8")
        self.assertIn("'ResultsProvided'", messaging)


class Main(unittest.TestCase):
    NAMES = ("RESULTS_HOST", "RESULTS_ASK_KEY", "RESULTS_READ_KEY")

    def with_environment(self, values, act):
        """Runs act with exactly these three variables set, and puts back what was there."""
        import os
        kept = {name: os.environ.pop(name, None) for name in self.NAMES}
        try:
            os.environ.update(values)
            with tempfile.TemporaryDirectory() as folder:
                path = Path(folder) / "results.json"
                path.write_text(json.dumps(REQUEST), encoding="utf-8")
                return act(str(path))
        finally:
            for name in self.NAMES:
                os.environ.pop(name, None)
                if kept[name] is not None:
                    os.environ[name] = kept[name]

    def test_the_host_and_the_two_keys_must_be_set(self):
        whole = {"RESULTS_HOST": "intake.invalid", "RESULTS_ASK_KEY": ASK_KEY, "RESULTS_READ_KEY": READ_KEY}
        for missing in (*self.NAMES, None):
            with self.subTest(missing=missing or "all three"):
                values = {} if missing is None else {name: value for name, value in whole.items() if name != missing}

                def act(path):
                    with self.assertRaises(SystemExit) as stopped:
                        run_results.main([path])
                    return str(stopped.exception)

                said = self.with_environment(values, act)
                self.assertEqual(said, "RESULTS_HOST, RESULTS_ASK_KEY and RESULTS_READ_KEY must be set by the workflow step")
                # The message names the variables and never what one of them holds.
                self.assertNotIn(ASK_KEY, said)

    def test_main_hands_each_key_to_its_own_place(self):
        seen = []
        original = run_results.run
        run_results.run = lambda request, host, ask_key, read_key: seen.append((request["workItemId"], host, ask_key, read_key)) or 0
        try:
            code = self.with_environment(
                {"RESULTS_HOST": "intake.invalid", "RESULTS_ASK_KEY": ASK_KEY, "RESULTS_READ_KEY": READ_KEY},
                lambda path: run_results.main([path]))
        finally:
            run_results.run = original
        self.assertEqual(code, 0)
        self.assertEqual(seen, [(CARD, "intake.invalid", ASK_KEY, READ_KEY)])

    def test_the_workflow_runs_this_script_with_the_keys_of_two_doors(self):
        workflow = (ROOT / ".github" / "workflows" / "results.yml").read_text(encoding="utf-8")
        self.assertIn("paths:\n      - 'ops/results.json'", workflow)
        self.assertIn("python3 ops/run_results.py ops/results.json", workflow)
        for function, variable in (("ProvideResults", "RESULTS_ASK_KEY"), ("ReadRun", "RESULTS_READ_KEY")):
            self.assertIn(f"{variable}=$(az functionapp function keys list -g \"$RESOURCE_GROUP\" -n \"$FUNCTION_APP\" --function-name {function} --query default -o tsv)", workflow)
            self.assertIn(f'echo "::add-mask::${variable}"', workflow)
        self.assertNotIn("pull_request", workflow)
        self.assertNotIn("schedule", workflow)
        self.assertNotIn("workflow_dispatch", workflow)
        self.assertIn("group: ops-results", workflow)
        self.assertIn("cancel-in-progress: false", workflow)
        # It reads the repository and signs in. It writes nothing back.
        self.assertIn("permissions:\n  contents: read\n  id-token: write", workflow)
        self.assertNotIn("contents: write", workflow)

    def test_the_workflow_waits_for_a_running_deploy_as_the_deletion_workflow_does(self):
        def wait_step(name):
            text = (ROOT / ".github" / "workflows" / name).read_text(encoding="utf-8")
            start = text.index("      - name: Wait until no deploy is running")
            return text[start:text.index("      - uses: azure/login@", start)]

        self.assertEqual(wait_step("results.yml").replace("The delivery waits", "The request waits"), wait_step("deletion.yml"))

    def test_the_job_has_time_for_the_wait_and_the_longest_delivery(self):
        workflow = (ROOT / ".github" / "workflows" / "results.yml").read_text(encoding="utf-8")
        # 90 looks of 20 seconds for a deploy, and at most 20 minutes for the delivery.
        self.assertIn("for attempt in $(seq 1 90); do", workflow)
        self.assertIn("sleep 20", workflow)
        self.assertIn("timeout-minutes: 60", workflow)
        with self.assertRaises(SystemExit):
            run_results.check_request({**REQUEST, "timeoutMinutes": 21})

    def test_the_request_of_the_repository_is_one_the_door_takes(self):
        # A merge that changes ops/results.json starts the workflow. So the request is held here,
        # at its pull request: its results are a results file as the published interface says.
        request = ROOT / "ops" / "results.json"
        if request.exists():
            loaded = run_results.load_request(request)
            if "compute" in loaded:
                # The second form: the file is the one Gatehouse measures from the test set it names.
                import run_native_evaluation
                loaded = run_native_evaluation.measured(loaded, say=lambda line: None, environment={"GITHUB_SHA": "f" * 40})
            self.assertEqual(run_results.not_a_results_file(loaded["results"]), [])
            self.assertLessEqual(len(loaded["results"]["producedBy"]), 200)


if __name__ == "__main__":
    unittest.main()

"""The events one system is told about, read the way that system would (ops/run_events.py and
.github/workflows/events.yml; essential outcome 2A; docs/outcomes-audit.md, gap 3).

A listener has a queue of its own (infra/16-listener.bicep). The pipeline stands for such a
system: it signs in, takes each event that waits, holds it against the published schema of an
event, says it in one line without an id of a person, and takes it off the queue.

The queue here is a fake. It proves the logic of the script, not the REST interface of Service
Bus: the first real run does that.
"""
import io
import json
import sys
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "ops"))

import interface_check  # noqa: E402
import run_events  # noqa: E402

REASON = "A test."
AN_ID = "00000000-0000-6000-8000-00000000000c"


def event(kind="GateApproved", work_item=3, revision=14, **data):
    """One event as the topic delivers it. Its id is its own: another revision, another event."""
    held = {"workItemId": work_item, "revision": revision, "phase": 1,
            "requested_by": {"id": AN_ID, "name": "R. Reviewer"}, "fromState": "Awaiting approval", "toState": "Approved"}
    held.update(data)
    return {
        "specversion": "1.0", "id": f"5f0c1d2e-aaaa-4bbb-8ccc-{work_item:04d}{revision:08d}", "type": kind,
        "source": "/azuredevops/cloudagile-inc/Gatehouse", "subject": f"workitems/{work_item}/revisions/{revision}",
        "time": "2026-11-12T18:00:00Z", "data": {key: value for key, value in held.items() if value is not None}}


class FakeBus:
    """A queue as the script sees it: a knock, a take that locks, and a done that takes off."""

    def __init__(self, bodies=(), knock=401, done=200):
        self.waiting = [body if isinstance(body, str) else json.dumps(body) for body in bodies]
        self.knock_status, self.done_status = knock, done
        self.locked, self.taken_off, self.takes = {}, [], 0

    def knock(self):
        return self.knock_status

    def take(self):
        self.takes += 1
        if not self.waiting:
            return None
        where = f"https://bus.invalid/queue/messages/{self.takes}/lock-{self.takes}"
        self.locked[where] = self.waiting.pop(0)
        return self.locked[where], where

    def done(self, where):
        if self.done_status == 200:
            self.taken_off.append(self.locked.pop(where))
        return self.done_status


def read(request, bus):
    said = []
    code = run_events.run(run_events.check_request(request), bus, said.append)
    return code, said


class TheRequest(unittest.TestCase):
    def good(self, **more):
        request = {"listener": "pipeline", "reason": REASON}
        request.update(more)
        return request

    def test_a_request_names_who_listens_and_why(self):
        checked = run_events.check_request(self.good())
        self.assertEqual("pipeline", checked["listener"])
        self.assertEqual(10, checked["take"])
        self.assertEqual([], checked["expect"])

    def test_the_queue_of_a_listener_is_the_one_the_template_makes(self):
        self.assertEqual("gatehouse-listener-pipeline", run_events.queue_of("pipeline"))
        template = (ROOT / "infra" / "16-listener.bicep").read_text(encoding="utf-8")
        self.assertIn("name: 'gatehouse-listener-${listenerName}'", template)

    def test_what_a_request_may_not_say(self):
        for change, word in (
                (dict(listener="Pipeline"), "listener"), (dict(listener="a"), "listener"), (dict(listener="x; rm"), "listener"),
                (dict(listener="a" * 21), "listener"), (dict(listener=None), "listener"), (dict(listener="-ab"), "listener"),
                (dict(take=0), "take"), (dict(take=51), "take"), (dict(take="3"), "take"), (dict(take=True), "take"),
                (dict(reason=" "), "reason"), (dict(reason=None), "reason"),
                (dict(expect="GateApproved"), "expect"), (dict(expect=[{"type": "Approved", "workItemId": 3}]), "Approved"),
                (dict(expect=[{"type": "GateApproved"}]), "workItemId"), (dict(expect=[{"type": "GateApproved", "workItemId": "3"}]), "workItemId"),
                (dict(expect=[{"type": "GateApproved", "workItemId": 3, "by": "x"}]), "by"),
                (dict(expect=[{"type": "GateApproved", "workItemId": 3, "workItemType": ""}]), "workItemType"),
                (dict(expect=[{"type": "GateApproved", "workItemId": 3, "workItemType": 7}]), "workItemType"),
                (dict(expect=[{"type": "GateApproved", "workItemId": 3, "workItemType": "AI\nSystem"}]), "workItemType"),
                (dict(queue="gatehouse-work"), "queue")):
            with self.subTest(change=change), self.assertRaises(SystemExit) as stopped:
                run_events.check_request(self.good(**change))
            self.assertIn(word, str(stopped.exception))

    def test_a_type_that_is_expected_is_a_type_of_the_published_interface(self):
        kinds = interface_check.load(interface_check.EVENT)["properties"]["type"]["enum"]
        for kind in kinds:
            run_events.check_request(self.good(expect=[{"type": kind, "workItemId": 3}]))
        self.assertEqual(sorted(kinds), sorted(run_events.kinds()))

    def test_the_request_of_the_repository_is_one_the_script_takes(self):
        path = ROOT / "ops" / "events.json"
        if path.exists():
            run_events.check_request(run_events.load_request(path))


class Reading(unittest.TestCase):
    def test_an_event_is_said_in_one_line_held_against_the_interface_and_taken_off_the_queue(self):
        bus = FakeBus([event()])
        code, said = read({"listener": "pipeline", "reason": REASON}, bus)
        self.assertEqual(0, code, said)
        self.assertEqual("QUEUE: a call without a token is refused (401).", said[0])
        self.assertIn("EVENT 1: GateApproved | workitems/3/revisions/14 | work item 3, revision 14 | from Awaiting approval to Approved | "
                      "by R. Reviewer | at 2026-11-12T18:00:00Z | event 5f0c1d2e-aaa", said)
        self.assertIn("  interface: the event is what interfaces/events/gatehouse-event.schema.json says an event is", said)
        self.assertIn("  taken off the queue", said)
        self.assertEqual([], bus.waiting)
        self.assertEqual(1, len(bus.taken_off))
        self.assertEqual("EVENTS: 1 read from the queue of pipeline, 1 as the interface says, 1 taken off the queue. Nothing was expected by name.", said[-1])

    def test_no_id_of_a_person_is_printed(self):
        bus = FakeBus([event(requested_by={"id": AN_ID, "name": f"gatehouseid <{AN_ID}>"}),
                       event(revision=15, requested_by={"id": AN_ID, "name": None})])
        _, said = read({"listener": "pipeline", "reason": REASON}, bus)
        whole = "\n".join(said)
        self.assertNotIn(AN_ID, whole)
        self.assertIn("by gatehouseid | at", whole)
        self.assertIn("by somebody the record names by an id only | at", whole)

    def test_an_id_that_stands_where_no_id_belongs_is_not_printed_either(self):
        # The line of an event and the lines on the interface print values of the event. An id
        # in one of them, which the interface does not allow there, is said as "(an id)".
        wrong = event()
        wrong["subject"] = f"workitems/3/revisions/14/{AN_ID}"
        wrong["data"]["toState"] = f"Approved by {AN_ID}"
        code, said = read({"listener": "pipeline", "reason": REASON}, FakeBus([wrong]))
        self.assertEqual(1, code, said)
        whole = "\n".join(said)
        self.assertNotIn(AN_ID, whole)
        self.assertIn("workitems/3/revisions/14/(an id)", whole)
        self.assertIn("to Approved by (an id)", whole)
        self.assertIn("  interface: NOT what the interface says: ", whole)

    def test_every_event_that_waits_is_read_in_the_order_it_came_up_to_what_the_request_takes(self):
        bus = FakeBus([event("StateChanged", 3, 12, fromState="New", toState="Drafting"), event("StateChanged", 3, 13, fromState="Drafting", toState="Awaiting approval"),
                       event("GateApproved", 3, 14)])
        code, said = read({"listener": "pipeline", "take": 2, "reason": REASON}, bus)
        self.assertEqual(0, code, said)
        self.assertEqual(2, len([line for line in said if line.startswith("EVENT ")]))
        self.assertIn("EVENT 1: StateChanged | workitems/3/revisions/12 | work item 3, revision 12 | from New to Drafting | by R. Reviewer", "\n".join(said))
        self.assertEqual(1, len(bus.waiting))
        self.assertIn("2 event(s) were read, which is the most this request takes. More may wait.", said)
        # The script asked twice and no third time.
        self.assertEqual(2, bus.takes)

    def test_an_empty_queue_is_said_and_is_not_a_failure_when_nothing_was_expected(self):
        bus = FakeBus([])
        code, said = read({"listener": "pipeline", "reason": REASON}, bus)
        self.assertEqual(0, code, said)
        self.assertIn("No event waits on the queue of pipeline.", said)
        self.assertEqual("EVENTS: 0 read from the queue of pipeline, 0 as the interface says, 0 taken off the queue. Nothing was expected by name.", said[-1])

    def test_an_expected_event_that_came_is_found_and_one_that_did_not_is_a_failure(self):
        bus = FakeBus([event("StateChanged", 3, 13, fromState="Drafting", toState="Awaiting approval"), event("GateApproved", 3, 14)])
        code, said = read({"listener": "pipeline", "reason": REASON,
                           "expect": [{"type": "GateApproved", "workItemId": 3}, {"type": "DraftRejected", "workItemId": 3},
                                      {"type": "GateApproved", "workItemId": 4}]}, bus)
        self.assertEqual(1, code, said)
        self.assertIn("EXPECTED: GateApproved of work item 3: found, event 2", said)
        self.assertIn("EXPECTED: DraftRejected of work item 3: NOT FOUND among the events read", said)
        self.assertIn("EXPECTED: GateApproved of work item 4: NOT FOUND among the events read", said)
        self.assertEqual("EVENTS: 2 read from the queue of pipeline, 2 as the interface says, 2 taken off the queue. 1 of 3 expected found.", said[-1])

    def test_an_event_says_the_type_of_its_work_item_when_it_names_one(self):
        # 12 November: 91 of the 99 events the listener was told of were closes of Finding work
        # items, and a line named a work item by its number alone (finding F26).
        bus = FakeBus([event("StateChanged", 440, 2, fromState="New", toState="Closed", workItemType="Finding",
                             requested_by={"id": AN_ID, "name": "gatehouseid"}),
                       event(workItemType="AISystem")])
        code, said = read({"listener": "pipeline", "reason": REASON}, bus)
        self.assertEqual(0, code, said)
        self.assertIn("EVENT 1: StateChanged | workitems/440/revisions/2 | work item 440 (Finding), revision 2 | from New to Closed | "
                      "by gatehouseid | at 2026-11-12T18:00:00Z | event 5f0c1d2e-aaa", said)
        self.assertIn("EVENT 2: GateApproved | workitems/3/revisions/14 | work item 3 (AISystem), revision 14 | from Awaiting approval to Approved | "
                      "by R. Reviewer | at 2026-11-12T18:00:00Z | event 5f0c1d2e-aaa", said)
        # Both are what the published schema says: the schema names the type.
        self.assertEqual(2, said.count("  interface: the event is what interfaces/events/gatehouse-event.schema.json says an event is"))

    def test_the_events_are_counted_by_the_type_of_their_work_item(self):
        bus = FakeBus([event("StateChanged", 440, 2, fromState="New", toState="Closed", workItemType="Finding"),
                       event(workItemType="AISystem"),
                       event("StateChanged", 441, 2, fromState="New", toState="Closed", workItemType="Finding"),
                       event("ReassessmentRequired", 0, 0, fromState=None, toState=None, phase=None,
                             reassessment={"snapshotId": "snap-0123456789abcdef", "mode": "preview", "label": "ops-1/preview"})])
        code, said = read({"listener": "pipeline", "reason": REASON}, bus)
        self.assertEqual(0, code, said)
        self.assertEqual("KINDS: 1 of the type AISystem, 2 of the type Finding, 1 that names no type.", said[-2])
        self.assertTrue(said[-1].startswith("EVENTS: 4 read"))

    def test_an_event_that_came_twice_is_counted_once_by_its_type(self):
        twice = event(workItemType="AISystem")
        _, said = read({"listener": "pipeline", "reason": REASON}, FakeBus([twice, twice]))
        self.assertIn("KINDS: 1 of the type AISystem.", said)

    def test_events_from_before_the_type_are_counted_as_naming_none_and_an_empty_queue_has_no_such_line(self):
        _, said = read({"listener": "pipeline", "reason": REASON}, FakeBus([event(), event(revision=15)]))
        self.assertIn("KINDS: 2 that name no type.", said)
        _, said = read({"listener": "pipeline", "reason": REASON}, FakeBus([]))
        self.assertFalse(any(line.startswith("KINDS:") for line in said), said)

    def test_a_type_is_printed_as_one_plain_word_without_an_id(self):
        # The schema takes any text as a type. What is printed is one line, with no id in it.
        odd = event(workItemType=f"Finding\n{AN_ID}")
        _, said = read({"listener": "pipeline", "reason": REASON}, FakeBus([odd]))
        whole = "\n".join(said)
        self.assertNotIn(AN_ID, whole)
        self.assertIn("work item 3 (Finding (an id)), revision 14", whole)
        self.assertIn("KINDS: 1 of the type Finding (an id).", said)

    def test_an_expected_event_can_be_asked_for_with_the_type_of_its_work_item(self):
        request = {"listener": "pipeline", "reason": REASON,
                   "expect": [{"type": "GateApproved", "workItemId": 3, "workItemType": "AISystem"}]}
        code, said = read(request, FakeBus([event(workItemType="AISystem")]))
        self.assertEqual(0, code, said)
        self.assertIn("EXPECTED: GateApproved of work item 3 (AISystem): found, event 1", said)
        # The same event without the type, or with another one, is not the event that was asked for.
        for held in ({}, {"workItemType": "Finding"}):
            with self.subTest(held=held):
                code, said = read(request, FakeBus([event(**held)]))
                self.assertEqual(1, code, said)
                self.assertIn("EXPECTED: GateApproved of work item 3 (AISystem): NOT FOUND among the events read", said)
        # An entry that names no type takes the event whatever type it says, as before.
        code, said = read({"listener": "pipeline", "reason": REASON, "expect": [{"type": "GateApproved", "workItemId": 3}]},
                          FakeBus([event(workItemType="AISystem")]))
        self.assertEqual(0, code, said)
        self.assertIn("EXPECTED: GateApproved of work item 3: found, event 1", said)

    def test_an_event_that_is_not_what_the_interface_says_is_a_failure_and_is_still_taken_off(self):
        wrong = event()
        wrong["specversion"] = "0.3"
        wrong["subject"] = "cards/3"
        bus = FakeBus([wrong])
        code, said = read({"listener": "pipeline", "reason": REASON}, bus)
        self.assertEqual(1, code, said)
        self.assertEqual(2, len([line for line in said if line.startswith("  interface: NOT what the interface says: ")]))
        self.assertEqual("EVENTS: 1 read from the queue of pipeline, 0 as the interface says, 1 taken off the queue. Nothing was expected by name.", said[-1])

    def test_a_message_that_is_no_event_is_said_without_its_words(self):
        for body in ("not json at all, with a secret word", json.dumps(["a", "list"]), json.dumps("a text")):
            with self.subTest(body=body):
                bus = FakeBus([body])
                code, said = read({"listener": "pipeline", "reason": REASON}, bus)
                self.assertEqual(1, code, said)
                self.assertIn(f"EVENT 1: not an event: the message is {len(body)} sign(s) long and is not a JSON object", said)
                self.assertNotIn("secret", "\n".join(said))
                self.assertEqual(1, len(bus.taken_off))

    def test_a_queue_that_answers_without_a_token_stops_the_run_before_anything_is_read(self):
        for status in (200, 201, 204):
            with self.subTest(status=status):
                bus = FakeBus([event()], knock=status)
                code, said = read({"listener": "pipeline", "reason": REASON}, bus)
                self.assertEqual(1, code, said)
                self.assertIn(f"QUEUE: a call without a token was ANSWERED ({status}). The queue is open, and nothing is read through it.", said)
                self.assertEqual(0, bus.takes)

    def test_a_queue_that_does_not_answer_the_knock_is_said_and_the_read_goes_on(self):
        bus = FakeBus([event()], knock=0)
        code, said = read({"listener": "pipeline", "reason": REASON}, bus)
        self.assertEqual(0, code, said)
        self.assertIn("QUEUE: the call without a token got no answer (0), so this run does not show that it is refused.", said)

    def test_an_event_that_cannot_be_taken_off_is_said_and_is_a_failure(self):
        bus = FakeBus([event()], done=404)
        code, said = read({"listener": "pipeline", "reason": REASON}, bus)
        self.assertEqual(1, code, said)
        self.assertIn("  NOT taken off the queue: the queue answered 404. The event comes again when its lock ends.", said)
        self.assertEqual("EVENTS: 1 read from the queue of pipeline, 1 as the interface says, 0 taken off the queue. Nothing was expected by name.", said[-1])

    def test_the_same_event_delivered_twice_is_said_as_such(self):
        bus = FakeBus([event(), event()])
        code, said = read({"listener": "pipeline", "reason": REASON, "expect": [{"type": "GateApproved", "workItemId": 3}]}, bus)
        self.assertEqual(0, code, said)
        self.assertIn("  note: the same event as event 1. A delivery can come twice, and a listener counts an event by its id.", said)
        self.assertIn("EXPECTED: GateApproved of work item 3: found, event 1", said)


class TheQueueOverHttp(unittest.TestCase):
    """The three calls, as Microsoft Learn gives them for a queue (Service Bus REST, Peek-Lock
    Message and Delete Message, read 12 November 2026), against a stand in for urlopen."""

    class Answer:
        def __init__(self, status, body=b"", headers=None):
            self.status, self.body, self.headers = status, body, headers or {}

        def read(self):
            return self.body

        def __enter__(self):
            return self

        def __exit__(self, *args):
            return False

    def bus(self, answers):
        self.calls = []

        def opener(request, timeout=None):
            self.calls.append((request.get_method(), request.full_url, dict(request.header_items())))
            answer = answers.pop(0)
            if isinstance(answer, Exception):
                raise answer
            return answer
        return run_events.Bus("gatehousesb.servicebus.windows.net", "gatehouse-listener-pipeline", "a-token", opener=opener)

    def test_a_take_locks_the_first_message_and_gives_its_words_and_where_to_take_it_off(self):
        where = "https://gatehousesb.servicebus.windows.net/gatehouse-listener-pipeline/messages/7/lock-token"
        bus = self.bus([self.Answer(201, b'{"a": 1}', {"Location": where})])
        self.assertEqual(('{"a": 1}', where), bus.take())
        method, url, headers = self.calls[0]
        self.assertEqual("POST", method)
        self.assertEqual("https://gatehousesb.servicebus.windows.net/gatehouse-listener-pipeline/messages/head?timeout=5", url)
        self.assertEqual("Bearer a-token", headers["Authorization"])

    def test_no_message_within_the_time_is_none(self):
        self.assertIsNone(self.bus([self.Answer(204)]).take())

    def test_a_lock_without_a_place_to_take_it_off_stops_the_run(self):
        with self.assertRaises(SystemExit) as stopped:
            self.bus([self.Answer(201, b"{}", {})]).take()
        self.assertIn("Location", str(stopped.exception))
        self.assertNotIn("a-token", str(stopped.exception))

    def test_a_refusal_stops_the_run_with_the_status_and_without_the_token(self):
        import urllib.error
        for status, word in ((401, "Azure Service Bus Data Receiver"), (410, "infra/16-listener.bicep"), (500, "500")):
            with self.subTest(status=status), self.assertRaises(SystemExit) as stopped:
                self.bus([urllib.error.HTTPError("https://x.invalid", status, "refused", {}, io.BytesIO(b"words of the service"))]).take()
            self.assertIn(str(status), str(stopped.exception))
            self.assertIn(word, str(stopped.exception))
            self.assertNotIn("a-token", str(stopped.exception))

    def test_done_deletes_at_the_place_the_lock_gave_and_at_no_other(self):
        where = "https://gatehousesb.servicebus.windows.net/gatehouse-listener-pipeline/messages/7/lock-token"
        bus = self.bus([self.Answer(200)])
        self.assertEqual(200, bus.done(where))
        self.assertEqual(("DELETE", where), self.calls[0][:2])
        self.assertEqual("Bearer a-token", self.calls[0][2]["Authorization"])
        # A place on another host, or on another queue, is not called: the token would go with it.
        for elsewhere in ("https://elsewhere.invalid/gatehouse-listener-pipeline/messages/7/lock",
                          "https://gatehousesb.servicebus.windows.net/gatehouse-work/messages/7/lock",
                          "http://gatehousesb.servicebus.windows.net/gatehouse-listener-pipeline/messages/7/lock"):
            with self.subTest(elsewhere=elsewhere), self.assertRaises(SystemExit):
                self.bus([self.Answer(200)]).done(elsewhere)
            self.assertEqual([], self.calls)

    def test_the_knock_carries_no_token(self):
        import urllib.error
        bus = self.bus([urllib.error.HTTPError("https://x.invalid", 401, "refused", {}, io.BytesIO(b""))])
        self.assertEqual(401, bus.knock())
        method, url, headers = self.calls[0]
        self.assertEqual(("POST", "https://gatehousesb.servicebus.windows.net/gatehouse-listener-pipeline/messages/head?timeout=1"), (method, url))
        self.assertNotIn("Authorization", headers)

    def test_the_host_and_the_queue_are_plain_names(self):
        for host, queue in (("gatehousesb.servicebus.windows.net/x", "gatehouse-listener-pipeline"), ("evil.invalid", "gatehouse-listener-pipeline"),
                            ("gatehousesb.servicebus.windows.net", "gatehouse-work"), ("", "gatehouse-listener-pipeline")):
            with self.subTest(host=host, queue=queue), self.assertRaises(SystemExit):
                run_events.Bus(host, queue, "a-token")


class TheWorkflow(unittest.TestCase):
    WORKFLOW = (ROOT / ".github" / "workflows" / "events.yml").read_text(encoding="utf-8") \
        if (ROOT / ".github" / "workflows" / "events.yml").exists() else ""

    def test_it_starts_on_a_merge_that_changes_the_request_and_on_nothing_else(self):
        self.assertIn("on:\n  push:\n    branches: [main]\n    paths:\n      - 'ops/events.json'\n", self.WORKFLOW)
        self.assertNotIn("schedule:", self.WORKFLOW)
        self.assertNotIn("pull_request", self.WORKFLOW)

    def test_the_token_is_for_service_bus_is_masked_and_is_never_printed(self):
        self.assertIn("az account get-access-token --resource https://servicebus.azure.net --query accessToken -o tsv", self.WORKFLOW)
        self.assertIn('echo "::add-mask::$EVENTS_TOKEN"', self.WORKFLOW)
        self.assertLess(self.WORKFLOW.index('echo "::add-mask::$EVENTS_TOKEN"'), self.WORKFLOW.index("python3 ops/run_events.py ops/events.json"))
        self.assertNotIn("echo $EVENTS_TOKEN", self.WORKFLOW)
        self.assertNotIn('echo "$EVENTS_TOKEN"', self.WORKFLOW)

    def test_it_reads_no_function_key_and_writes_nothing(self):
        for word in ("function keys list", "contents: write", "git push", "az deployment"):
            self.assertNotIn(word, self.WORKFLOW)
        self.assertIn("permissions:\n  contents: read\n  id-token: write", self.WORKFLOW)

    def test_claude_md_and_the_interface_notes_name_the_operation(self):
        self.assertIn("the events a system that listens is told about", (ROOT / "CLAUDE.md").read_text(encoding="utf-8"))
        self.assertIn("ops/run_events.py", (ROOT / "interfaces" / "README.md").read_text(encoding="utf-8"))


if __name__ == "__main__":
    unittest.main()

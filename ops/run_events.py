"""Reads the events one system is told about, the way that system would, for the events
workflow (.github/workflows/events.yml).

The request is the file ops/events.json, changed by pull request:

    {
      "listener": "pipeline",
      "take": 10,
      "expect": [{"type": "GateApproved", "workItemId": 3, "workItemType": "AISystem"}],
      "reason": "..."
    }

Gatehouse publishes one event for each step in the life of a governed work item. A system that
wants to follow along is given a subscription of its own by the organization that runs
Gatehouse: a queue, the events of the types it asked for on that queue as CloudEvents 1.0, and
one role, to receive from that queue and from nothing else (infra/16-listener.bicep; essential
outcome 2A; interfaces/README.md, "Follow what happens").

The pipeline stands for such a system here, as it does at the doors. It signs in as its own
identity, and for each event that waits on the queue of the listener it:

* holds the event against the published schema of an event
  (interfaces/events/gatehouse-event.schema.json) and says whether it is what the schema says;
* says it in one line: what happened, to which work item and of which type, at which
  revision, from which state to which, by whom and when. A person is said by name. An id of a
  person is never printed;
* takes it off the queue.

An event of a change on the board names the type of its work item: AISystem for the card of a
system, Finding for a finding under it. At the end the script counts the events by that type,
so the print shows how many were about systems.

An event carries no content. A system that wants the record of a decision asks a read door for
it (ops/run_read.py does, in the read workflow).

"expect" names events that must be among the ones read, each by its type and its work item,
and by the type of that work item when the entry names one.
The job is red when one is missing, when an event is not what the schema says, when an event
cannot be taken off the queue, or when the queue answers a call that carries no token.

The calls are the ones Microsoft Learn gives for a queue of Service Bus over HTTP (Service Bus
REST, Peek-Lock Message and Delete Message, read 12 November 2026): a lock on the first message
that waits, and a delete at the place the lock names. The token comes from the workflow step
as an environment variable and is never printed. To check at the first real run: that a lock
answers 201 with the place in the header Location, as the script expects.
"""
import json
import os
import re
import sys
import urllib.error
import urllib.request
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))

import interface_check  # noqa: E402
from run_read import asked_by  # noqa: E402

REQUEST = Path(__file__).resolve().parent / "events.json"
LISTENER = re.compile(r"^[a-z0-9][a-z0-9-]{2,19}$")
HOST = re.compile(r"^[a-z0-9][a-z0-9-]{4,48}[a-z0-9]\.servicebus\.windows\.net$")
QUEUE = re.compile(r"^gatehouse-listener-[a-z0-9][a-z0-9-]{2,19}$")
AN_ID = re.compile(r"[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}")
WORK_ITEM_TYPE = re.compile(r"^[^\s](?:[^\r\n]{0,62}[^\s])?$")
MOST = 50
REFUSED = (400, 401, 403)
NOT_THERE = (404, 410)


def stop(message):
    raise SystemExit(f"ops/events.json: {message}")


def kinds():
    """The types of event the published interface names."""
    return list(interface_check.load(interface_check.EVENT)["properties"]["type"]["enum"])


def queue_of(listener):
    """The queue infra/16-listener.bicep makes for a listener."""
    return f"gatehouse-listener-{listener}"


def load_request(path):
    return json.loads(Path(path).read_text(encoding="utf-8"))


def whole_number(value, least):
    return isinstance(value, int) and not isinstance(value, bool) and value >= least


def check_request(request):
    """The request as the script reads it, or a stop that says what is wrong with it."""
    if not isinstance(request, dict):
        stop("the request must be one object")
    unknown = sorted(set(request) - {"listener", "take", "expect", "reason"})
    if unknown:
        stop(f'the request holds {", ".join(unknown)}, which this script does not know. It reads the queue of a listener and no other')
    listener = request.get("listener")
    if not isinstance(listener, str) or not LISTENER.match(listener):
        stop('"listener" must be the short name of a system that listens: 3 to 20 small letters, digits and hyphens')
    take = request.get("take", 10)
    if not whole_number(take, 1) or take > MOST:
        stop(f'"take" must be a whole number from 1 to {MOST}: how many events the run reads at most')
    reason = request.get("reason")
    if not isinstance(reason, str) or not reason.strip():
        stop('"reason" must say why the events are read')
    expect = request.get("expect", [])
    if not isinstance(expect, list):
        stop('"expect" must be a list of events that must be among the ones read')
    known = kinds()
    for one in expect:
        if not isinstance(one, dict):
            stop('each entry of "expect" must be an object with "type" and "workItemId"')
        more = sorted(set(one) - {"type", "workItemId", "workItemType"})
        if more:
            stop(f'an entry of "expect" holds {", ".join(more)}. An event is expected by its type, its work item '
                 'and the type of that work item, and by nothing else')
        if one.get("type") not in known:
            stop(f'"expect" names the type {one.get("type")!r}, which is not a type of the published interface')
        if not whole_number(one.get("workItemId"), 0):
            stop('an entry of "expect" needs "workItemId", a whole number')
        if "workItemType" in one and not (isinstance(one["workItemType"], str) and WORK_ITEM_TYPE.match(one["workItemType"])):
            stop('"workItemType" in an entry of "expect" must be the type the board gives the work item, as one line: AISystem, Finding')
    return {"listener": listener, "take": take, "expect": [dict(one) for one in expect], "reason": reason.strip()}


class Bus:
    """The queue of one listener, over HTTP. Three calls: a knock without a token, a lock on
    the first message that waits, and a delete at the place the lock named."""

    def __init__(self, host, queue, token, opener=urllib.request.urlopen):
        if not isinstance(host, str) or not HOST.match(host):
            raise SystemExit("The host must be a Service Bus namespace: <name>.servicebus.windows.net.")
        if not isinstance(queue, str) or not QUEUE.match(queue):
            raise SystemExit("The queue must be the queue of a listener: gatehouse-listener-<name>.")
        self.queue = queue
        self.base = f"https://{host}/{queue}/messages/"
        self.token = token
        self.opener = opener

    def ask(self, method, url, with_token=True, timeout=60):
        headers = {"Authorization": f"Bearer {self.token}"} if with_token else {}
        return self.opener(urllib.request.Request(url, data=b"" if method == "POST" else None, method=method, headers=headers), timeout=timeout)

    def knock(self):
        """One call with no token at all. The status the queue answered, or 0 when it did not answer."""
        try:
            with self.ask("POST", self.base + "head?timeout=1", with_token=False) as answer:
                return answer.status
        except urllib.error.HTTPError as error:
            return error.code
        except (urllib.error.URLError, TimeoutError):
            return 0

    def take(self):
        """Locks the first message that waits. None when none does. Else its words and the
        place to take it off the queue at."""
        try:
            with self.ask("POST", self.base + "head?timeout=5") as answer:
                if answer.status == 204:
                    return None
                body = answer.read().decode("utf-8", errors="replace")
                where = answer.headers.get("Location")
        except urllib.error.HTTPError as error:
            if error.code in (401, 403):
                raise SystemExit(f"The queue {self.queue} refused the read ({error.code}). The identity that reads needs the role "
                                 "Azure Service Bus Data Receiver on that queue, which infra/16-listener.bicep gives.") from None
            if error.code in NOT_THERE:
                raise SystemExit(f"The queue {self.queue} is not there ({error.code}). infra/16-listener.bicep makes it, and the operator deploys that file.") from None
            raise SystemExit(f"The queue {self.queue} answered {error.code} to a read.") from None
        except (urllib.error.URLError, TimeoutError) as error:
            raise SystemExit(f"The queue {self.queue} did not answer a read: {type(error).__name__}.") from None
        if not isinstance(where, str) or not where.startswith(self.base):
            raise SystemExit(f"The queue {self.queue} gave a message without the place to take it off at (the header Location). Nothing was taken off.")
        return body, where

    def done(self, where):
        """Takes a locked message off the queue, at the place its lock named. The status."""
        if not isinstance(where, str) or not where.startswith(self.base):
            # The token goes with the call: only to this queue of this namespace, over https.
            raise SystemExit("A message can be taken off only at a place of the queue it was read from.")
        try:
            with self.ask("DELETE", where) as answer:
                return answer.status
        except urllib.error.HTTPError as error:
            return error.code
        except (urllib.error.URLError, TimeoutError):
            return 0


def plain(value, most=120):
    """A value of an event for one line of a log: no line break, no id, not too long."""
    return AN_ID.sub("(an id)", " ".join(str(value).split()))[:most]


def said_of(number, event):
    """One event in one line, without an id of a person."""
    data = event.get("data") if isinstance(event.get("data"), dict) else {}
    moved = ""
    if isinstance(data.get("fromState"), str) and isinstance(data.get("toState"), str):
        moved = f" | from {plain(data['fromState'])} to {plain(data['toState'])}"
    kind = f" ({type_of(event)})" if type_of(event) else ""
    return (f"EVENT {number}: {plain(event.get('type'))} | {plain(event.get('subject'))} | "
            f"work item {plain(data.get('workItemId'))}{kind}, revision {plain(data.get('revision'))}{moved} | "
            f"by {plain(asked_by(data.get('requested_by')))} | at {plain(event.get('time'))} | event {str(event.get('id'))[:12]}")


def type_of(event):
    """The type of the work item an event is about, as one plain word for a line, or nothing
    when the event names none: an event from a door, or one from before events said it."""
    data = event.get("data") if isinstance(event.get("data"), dict) else {}
    named = data.get("workItemType")
    return plain(named, 60) if isinstance(named, str) and named.strip() else ""


def kinds_line(events):
    """How many of the events are about a work item of each type, and how many name none."""
    counts = {}
    for _, event in events:
        counts[type_of(event)] = counts.get(type_of(event), 0) + 1
    parts = [f"{count} of the type {name}" for name, count in sorted(counts.items()) if name]
    if counts.get(""):
        parts.append(f"{counts['']} that name{'s' if counts[''] == 1 else ''} no type")
    return "KINDS: " + ", ".join(parts) + "."


def as_event(body):
    try:
        event = json.loads(body)
    except ValueError:
        return None
    return event if isinstance(event, dict) else None


def run(request, bus, say=print):
    """Reads the events that wait, says each, and takes it off. Returns the exit code."""
    listener, take, expect = request["listener"], request["take"], request["expect"]
    status = bus.knock()
    if status in REFUSED:
        say(f"QUEUE: a call without a token is refused ({status}).")
    elif status == 0 or status >= 500:
        say(f"QUEUE: the call without a token got no answer ({status}), so this run does not show that it is refused.")
    elif status in NOT_THERE:
        say(f"QUEUE: the call without a token was answered {status}: the queue is not there.")
    else:
        say(f"QUEUE: a call without a token was ANSWERED ({status}). The queue is open, and nothing is read through it.")
        return 1

    read = fine = off = 0
    first_with_id, events = {}, []
    for number in range(1, take + 1):
        got = bus.take()
        if got is None:
            break
        body, where = got
        read += 1
        event = as_event(body)
        if event is None:
            # The words of a message that is no event are not printed: nobody knows what they hold.
            say(f"EVENT {number}: not an event: the message is {len(body)} sign(s) long and is not a JSON object")
        else:
            say(said_of(number, event))
            problems = interface_check.event_problems(event)
            for problem in problems:
                say(f"  interface: NOT what the interface says: {plain(problem, 300)}")
            if not problems:
                say("  interface: the event is what interfaces/events/gatehouse-event.schema.json says an event is")
                fine += 1
            if event.get("id") in first_with_id:
                say(f"  note: the same event as event {first_with_id[event.get('id')]}. A delivery can come twice, and a listener counts an event by its id.")
            else:
                first_with_id[event.get("id")] = number
                events.append((number, event))
        answered = bus.done(where)
        if answered == 200:
            say("  taken off the queue")
            off += 1
        else:
            say(f"  NOT taken off the queue: the queue answered {answered}. The event comes again when its lock ends.")

    if read == 0:
        say(f"No event waits on the queue of {listener}.")
    elif read == take:
        say(f"{read} event(s) were read, which is the most this request takes. More may wait.")

    found = 0
    for want in expect:
        # An entry that names the type of the work item takes only an event that says that type.
        named = f" ({want['workItemType']})" if "workItemType" in want else ""
        hit = next((number for number, event in events
                    if event.get("type") == want["type"] and isinstance(event.get("data"), dict)
                    and event["data"].get("workItemId") == want["workItemId"]
                    and ("workItemType" not in want or event["data"].get("workItemType") == want["workItemType"])), None)
        if hit is None:
            say(f"EXPECTED: {want['type']} of work item {want['workItemId']}{named}: NOT FOUND among the events read")
        else:
            say(f"EXPECTED: {want['type']} of work item {want['workItemId']}{named}: found, event {hit}")
            found += 1
    if events:
        say(kinds_line(events))
    tail = f"{found} of {len(expect)} expected found." if expect else "Nothing was expected by name."
    say(f"EVENTS: {read} read from the queue of {listener}, {fine} as the interface says, {off} taken off the queue. {tail}")
    return 0 if fine == read and off == read and found == len(expect) else 1


def main(argv=None):
    argv = sys.argv if argv is None else argv
    request = check_request(load_request(argv[1] if len(argv) > 1 else REQUEST))
    host, token = os.environ.get("EVENTS_HOST"), os.environ.get("EVENTS_TOKEN")
    if not host or not token:
        raise SystemExit("EVENTS_HOST and EVENTS_TOKEN must be set by the workflow step.")
    print(f"EVENTS of the listener {request['listener']}. Why: {request['reason']}")
    return run(request, Bus(host, queue_of(request["listener"]), token))


if __name__ == "__main__":
    sys.exit(main())

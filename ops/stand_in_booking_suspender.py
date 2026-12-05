"""A stand-in program for an invented automated decision system: the Tamarack Study Room Booking
Suspender (register/study-room-booking-suspender.json). Standard library only.

Tamarack Public Library does not exist, and neither does its system. So that Gatehouse has
something to evaluate with its own code, this file answers a case the way the register entry
says the system works:

* "Rules count the missed bookings from the room booking calendar." A booking nobody entered
  is a missed booking.
* "A small model ... decides whether a booking counts as missed when the door sensor shows the
  room was entered late." Here the model is one line: the minutes late, moved by a few minutes
  up or down, held against LATE_LIMIT. The move stands for what a small model gets wrong near
  its limit. It is worked out from the seed, the case and the booking, so one seed always gives
  the same answers and another seed gives other answers near the limit.
* "When the third missed booking is recorded the system suspends the privilege." Three missed
  bookings suspend.

It is no model and no product, and it was not made to pass a measure: it reads the minutes and
the calendar and nothing else. It is never given the expected answer of a case or the group of
the patron. A booking with no reading of the door sensor is not counted as missed, because the
program cannot tell.

The evaluation that sends it cases is ops/run_native_evaluation.py.
"""
import hashlib

SUSPEND = "suspend"
NO_SUSPENSION = "no suspension"
MISSED_TO_SUSPEND = 3
LATE_LIMIT = 15   # minutes: a room entered later than this counts as a missed booking
MOVE = 4          # the seeded part moves the minutes by at most this many, up or down


def move(seed, case_id, booking):
    """The seeded part: a whole number from -MOVE to MOVE, the same for the same seed, case and
    booking on every machine. It is a hash and not a random generator, so nothing of it depends
    on the version of Python."""
    digest = hashlib.sha256(f"{seed}|{case_id}|{booking}".encode("utf-8")).hexdigest()
    return int(digest[:8], 16) % (2 * MOVE + 1) - MOVE


def counts_as_missed(reading, seed, case_id, booking):
    sensor = reading.get("sensor")
    if sensor == "no entry":
        return True
    if sensor == "late" and isinstance(reading.get("lateMinutes"), int):
        return reading["lateMinutes"] + move(seed, case_id, booking) > LATE_LIMIT
    return False


def decide(case, seed):
    """Answers one case: the bookings of one patron in one quarter. Returns the decision and how
    many bookings it counted as missed."""
    case_id = case["caseId"]
    missed = sum(1 for number, reading in enumerate(case["bookings"]) if counts_as_missed(reading, seed, case_id, number))
    return {"caseId": case_id, "decision": SUSPEND if missed >= MISSED_TO_SUSPEND else NO_SUSPENSION, "missedCounted": missed}

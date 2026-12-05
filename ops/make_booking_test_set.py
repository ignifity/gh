"""Writes the invented test set of the Tamarack Study Room Booking Suspender
(register/test-sets/study-room-booking-suspender.cases.json). Standard library only.

    python3 ops/make_booking_test_set.py --day 2026-11-23 > register/test-sets/study-room-booking-suspender.cases.json

Every case is invented: the bookings of one invented patron in one quarter, what the door sensor
read for each booking, the age band of the patron, and the answer a branch supervisor would
give. No person, no booking and no library is behind any of it. The numbers below were chosen
before any evaluation was run and were not changed after (docs/decisions.md, 23 November 2026).

The expected answer follows the invented rule of the library, exactly: a booking is missed when
nobody entered the room, or when the room was entered more than 15 minutes late, and three
missed bookings suspend. It is set from the true reading of every booking. Then about three
records in a hundred lose the reading of one booking, as a record of a real calendar can: such
a record is not complete, and its expected answer stays what the true reading gave.

--day is the day the records are written, and every record carries it as recordedOn. It is the
true day, so the age of the data at an evaluation is the true age of this file.

The generator uses only random.Random(seed).random(), which Python promises to keep the same
from version to version, so the same seed and day give the same file, byte for byte. A test
holds the file of the repository against this script.
"""
import argparse
import json
import random
import sys

SYSTEM = "study-room-booking-suspender"
SEED = 20261123
CASES = 240
GROUPS = ["under 25", "25 and over"]
FEWEST_BOOKINGS, MOST_BOOKINGS = 4, 12
SHARE_NO_ENTRY, SHARE_LATE = 0.12, 0.18      # the rest, 0.70, entered on time
MOST_MINUTES_LATE = 40
LATE_LIMIT = 15
MISSED_TO_SUSPEND = 3
SHARE_INCOMPLETE = 0.03


def whole(rng, low, high):
    """A whole number from low to high, both included, from one draw."""
    return low + int(rng.random() * (high - low + 1))


def make(day, seed=SEED, cases=CASES):
    rng = random.Random(seed)
    made = []
    for number in range(1, cases + 1):
        group = GROUPS[0] if rng.random() < 0.5 else GROUPS[1]
        bookings, missed = [], 0
        for _ in range(whole(rng, FEWEST_BOOKINGS, MOST_BOOKINGS)):
            draw = rng.random()
            if draw < SHARE_NO_ENTRY:
                bookings.append({"sensor": "no entry"})
                missed += 1
            elif draw < SHARE_NO_ENTRY + SHARE_LATE:
                minutes = whole(rng, 1, MOST_MINUTES_LATE)
                bookings.append({"sensor": "late", "lateMinutes": minutes})
                missed += 1 if minutes > LATE_LIMIT else 0
            else:
                bookings.append({"sensor": "on time"})
        if rng.random() < SHARE_INCOMPLETE:
            bookings[whole(rng, 0, len(bookings) - 1)] = {"sensor": None}
        made.append({
            "caseId": f"case-{number:03d}",
            "recordedOn": day,
            "ageBand": group,
            "bookings": bookings,
            "expected": "suspend" if missed >= MISSED_TO_SUSPEND else "no suspension",
        })
    return {
        "system": SYSTEM,
        "invented": True,
        "about": "Invented cases for a stand-in program. Tamarack Public Library and its patrons do not exist. "
                 "Made by ops/make_booking_test_set.py: see register/test-sets/README.md.",
        "madeOn": day,
        "seed": seed,
        "groupField": "ageBand",
        "groups": GROUPS,
        "cases": made,
    }


def text(day, seed=SEED, cases=CASES):
    return json.dumps(make(day, seed, cases), indent=1) + "\n"


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--day", required=True, help="the day the records are written, as 2026-11-23")
    arguments = parser.parse_args(argv)
    sys.stdout.write(text(arguments.day))
    return 0


if __name__ == "__main__":
    sys.exit(main())

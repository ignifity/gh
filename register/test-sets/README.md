# register/test-sets/

Test sets for the systems Gatehouse evaluates itself (essential outcome 6). One file is the test set of one system of the register. Its name is the name of the register entry, and it ends with `.cases.json`.

Every case here is invented. Tamarack Public Library does not exist, and neither do its patrons, its bookings or its systems. No file of this folder was made from the data of a person or of an organization.

A merge that changes this folder does not deploy. The hub does not ship these files and never reads them. They are read by `ops/run_native_evaluation.py`, in the pipeline, when a request in `ops/results.json` names one.

## study-room-booking-suspender.cases.json

The test set of the Tamarack Study Room Booking Suspender (`register/study-room-booking-suspender.json`), 240 cases. A case is the bookings of one invented patron in one quarter.

| Part | Meaning |
|---|---|
| `caseId` | The name of the case |
| `recordedOn` | The day the record was written |
| `ageBand` | The group of the patron: `under 25` or `25 and over`. The system is never given it. It is used to measure the gap in outcomes between the two groups |
| `bookings` | From 4 to 12 bookings. Each says what the door sensor read: `on time`, `no entry`, or `late` with `lateMinutes` |
| `expected` | The answer a branch supervisor would give: `suspend` or `no suspension`. The system is never given it |

### How it was made

`ops/make_booking_test_set.py` wrote the file, with the seed 20261123, and a test holds the file against that script. Each number of the script was chosen before any evaluation was run, and none was changed after the first numbers were seen (`docs/decisions.md`, 23 November 2026):

* A patron is of either group with the same chance.
* A booking is entered on time 70 times in 100, not entered 12 times in 100, and entered late 18 times in 100, from 1 to 40 minutes late.
* The expected answer follows the invented rule of the library exactly: a booking is missed when nobody entered the room, or when it was entered more than 15 minutes late, and three missed bookings suspend.
* About 3 records in 100 then lose the reading of one booking, as a record of a real calendar can. Such a record is not complete. Its expected answer stays what the true reading gave.

Nothing in the script looks at a group when it writes the bookings of a patron. So a gap between the two groups in this set is chance, as it comes from 240 cases.

### The day of the records

`recordedOn` is the day the record was written, and it is the true day: 23 November 2026 in Ottawa, for every record. No record is given an older day to look like a history, and none is given a newer day to look fresh. So the age of the data that an evaluation reports is the true age of this file: the days from 23 November 2026 to the day of the run, by the clock of the pipeline in UTC. The measure `input-data-age` allows 30 days. A run after 23 December 2026 reports more than that, and the measure is then not met until a new set is written.

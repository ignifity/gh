"""The count of the minutes the pipeline used: how one job counts, and how the jobs add up by
day and by workflow. A fake stands in for GitHub."""
import sys
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "scripts"))

import pipeline_minutes as count  # noqa: E402


def job(start, end, steps=3):
    return {"name": "a job", "started_at": start, "completed_at": end, "steps": [{}] * steps}


def a_run(name, event, *jobs):
    return {"name": name, "event": event, "jobs": list(jobs)}


class OneJob(unittest.TestCase):
    def test_a_job_is_rounded_up_to_a_whole_minute(self):
        for end, minutes in (("12:00:01Z", 1), ("12:00:59Z", 1), ("12:01:00Z", 1), ("12:01:01Z", 2), ("12:02:00Z", 2), ("12:48:21Z", 49)):
            self.assertEqual(minutes, count.minutes_of(job("2026-11-11T12:00:00Z", f"2026-11-11T{end}")), end)

    def test_a_job_that_ran_counts_for_at_least_one_minute(self):
        self.assertEqual(1, count.minutes_of(job("2026-11-11T12:00:00Z", "2026-11-11T12:00:00Z")))

    def test_a_job_github_refused_before_it_started_counts_for_nothing(self):
        self.assertEqual(0, count.minutes_of(job("2026-11-12T01:08:47Z", "2026-11-12T01:08:50Z", steps=0)))
        self.assertEqual(0, count.minutes_of({"name": "x", "started_at": None, "completed_at": None, "steps": [{}]}))
        self.assertEqual(0, count.minutes_of({"name": "x", "started_at": "2026-11-11T12:00:00Z", "completed_at": None, "steps": [{}]}))


class TheSum(unittest.TestCase):
    RUNS = [
        a_run("ci", "pull_request", job("2026-11-11T12:00:00Z", "2026-11-11T12:01:19Z"), job("2026-11-11T12:00:00Z", "2026-11-11T12:00:36Z")),
        a_run("ci", "push", job("2026-11-11T12:10:00Z", "2026-11-11T12:11:19Z")),
        a_run("deploy", "push", job("2026-11-12T03:00:00Z", "2026-11-12T03:04:11Z")),
        a_run("data-check", "schedule", job("2026-11-12T11:17:00Z", "2026-11-12T11:17:36Z")),
        a_run("ci", "pull_request", job("2026-11-12T01:08:47Z", "2026-11-12T01:08:50Z", steps=0)),
    ]

    def test_the_jobs_add_up(self):
        held = count.add_up(self.RUNS)
        self.assertEqual(11, held["total"])
        self.assertEqual(5, held["jobs"])

    def test_a_day_is_a_day_in_ottawa(self):
        # 03:00 in UTC on the 12th is 22:00 on the 11th in Ottawa.
        self.assertEqual({"2026-11-11": 10, "2026-11-12": 1}, count.add_up(self.RUNS)["days"])
        summer = [a_run("ci", "push", job("2026-07-02T03:30:00Z", "2026-07-02T03:30:10Z"), job("2026-07-02T04:00:00Z", "2026-07-02T04:00:10Z"))]
        self.assertEqual({"2026-07-01": 1, "2026-07-02": 1}, count.add_up(summer)["days"])

    def test_the_workflows_are_in_the_order_of_what_they_used(self):
        self.assertEqual(
            [("deploy (push)", 5), ("ci (pull_request)", 3), ("ci (push)", 2), ("data-check (schedule)", 1)],
            list(count.add_up(self.RUNS)["workflows"].items()))

    def test_the_report_says_what_it_is_and_what_it_is_not(self):
        said = []
        count.report("2026-11-11", self.RUNS, said.append)
        self.assertEqual(
            "PIPELINE MINUTES since 2026-11-11: 11 in 5 job(s) of 5 run(s). Each job is rounded up to a whole minute, as GitHub counts it.", said[0])
        self.assertIn("  2026-11-11 | 10", said)
        self.assertIn("  deploy (push) | 5", said)
        self.assertEqual("This is a count from the runs of the repository, not the bill.", said[-1])


class TheRead(unittest.TestCase):
    def test_every_page_of_the_runs_is_read_and_the_jobs_of_each_run(self):
        asked = []

        def github(path):
            asked.append(path)
            if "/jobs?" in path:
                return {"jobs": [job("2026-11-11T12:00:00Z", "2026-11-11T12:00:30Z")]}
            page = int(path.split("&page=")[1].split("&")[0])
            many = 100 if page == 1 else 20
            return {"workflow_runs": [{"id": page * 1000 + number, "name": "ci", "event": "pull_request"} for number in range(many)]}

        runs = count.read_runs("2026-11-01", github)
        self.assertEqual(120, len(runs))
        self.assertEqual(120, count.add_up(runs)["total"])
        self.assertEqual(
            f"repos/{count.REPOSITORY}/actions/runs?per_page=100&page=1&created=%3E%3D2026-11-01", asked[0])
        self.assertEqual(120, len([path for path in asked if path.endswith("/jobs?per_page=100&filter=all")]))

    def test_more_runs_than_github_gives_for_one_question_is_said(self):
        def github(path):
            return {"workflow_runs": [{"id": number, "name": "ci", "event": "push"} for number in range(100)]} if "page=" in path and int(
                path.split("&page=")[1].split("&")[0]) <= 10 else {"workflow_runs": [], "jobs": []}

        with self.assertRaises(SystemExit) as stopped:
            count.read_runs("2026-01-01", github)
        self.assertIn("More than 1,000 runs", str(stopped.exception))

    def test_the_first_day_is_a_date(self):
        for argv in (["x"], ["x", "November"], ["x", "2026-11-01", "more"], ["x", "2026-13-01"]):
            with self.assertRaises(SystemExit):
                count.main(argv)


if __name__ == "__main__":
    unittest.main()

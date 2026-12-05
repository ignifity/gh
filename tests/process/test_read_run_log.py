"""Run with:  python -m unittest discover -s tests/process -v

The reader of the log of a run (scripts/read_run_log.py). It prints what GitHub wrote, without
the time before each line and without an id, and it writes nothing. A job that the zip holds as
one file is cut into the steps GitHub names for it, and a line no step can be given is said.
"""
import io
import json
import sys
import unittest
import zipfile
from pathlib import Path
from types import SimpleNamespace

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "scripts"))

import read_run_log as reader  # noqa: E402

AN_ID = "0f1e2d3c-4b5a-6978-8695-a4b3c2d1e0f9"
CHECK = (f"\ufeff2026-11-15T14:11:40.1234567Z DATA CHECK of the resource group gatehousedev.\n"
         f"2026-11-15T14:11:41.0000000Z   gatehousefn | asks of a caller: no sign in | as the rules say\n"
         f"2026-11-15T14:11:41.5Z Subscription {AN_ID} and tenant {AN_ID.upper()}\n"
         f"2026-11-15T14:11:42Z DATA CHECK: 126 line(s) as the rules say, 0 differ, 0 not read.\n")


def log(files):
    held = io.BytesIO()
    with zipfile.ZipFile(held, "w") as archive:
        for name, text in files.items():
            archive.writestr(name, text)
    return held.getvalue()


# In the order a zip may hold them, which is not the order of the run: the tenth step and
# after stand before the second when names are sorted as words.
FILES = {
    "0_data-check.txt": "the whole job, which is not a step\n",
    "data-check/13_Complete job.txt": "2026-11-15T14:12:41.0000000Z Cleaning up\n",
    "data-check/5_Hold the live resources against rules_data-rules.json.txt": CHECK,
    "data-check/1_Set up job.txt": "2026-11-15T14:11:12.0000000Z Current runner version\n",
    "data-check/system.txt": "no step\n",
}


def step(number, name, started, completed, conclusion="success"):
    day = "2026-11-18T19:04:"
    return {"number": number, "name": name, "conclusion": conclusion, "started_at": f"{day}{started}Z", "completed_at": f"{day}{completed}Z"}


def line(second, words):
    return f"2026-11-18T19:04:{second}Z {words}\n"


# A job as one file, as the runs of 18 November 2026 gave it: no file of a step. The steps
# come from the jobs of the run, in whole seconds, and not in their order.
JOBS = {"jobs": [{"name": "indexer", "steps": [
    step(13, "Complete job", "47", "47"),
    step(2, "Run actions/checkout@11d5960a", "10", "15"),
    step(1, "Set up job", "07", "10"),
    step(5, "Run the indexer as ops/indexer.json asks", "15", "45"),
    step(6, "Tell a person when the daily check is red", "45", "45", "skipped"),
    step(11, "Post Run actions/checkout@11d5960a", "46", "47"),
]}, {"name": "another", "steps": [step(1, "Set up job", "07", "10")]}]}
ONE_FILE = {
    "indexer/system.txt": "no step\n",
    "0_indexer.txt": "\ufeff" + line("07.5696737", "Current runner version") + line("10.3642295", "Complete job name: indexer")
    + line("10.4294586", "##[group]Run actions/checkout@11d5960a") + line("12.1", f"Syncing {AN_ID}") + "a line with no time\n"
    + line("15.9310567", "##[group]Run INDEXER_HOST=$(az resource show)") + line("20.5", "##[group]Run a step of an action inside the step")
    + line("44.9", "WATCH: 1 differ") + line("46.5831420", "Post job cleanup.") + line("47.1", "Post job cleanup. Said again by the step itself")
    + line("47.3281738", "Cleaning up orphan processes") + line("47.3539553", "##[warning]Node.js 20 is deprecated"),
}
CUT = "indexer | the steps of this job were cut from its one file, 0_indexer.txt"


class Gh:
    def __init__(self, data=None, code=0, error=b"", jobs=None, jobs_code=0):
        self.data, self.code, self.error, self.asked = log(FILES) if data is None else data, code, error, []
        self.jobs, self.jobs_code = json.dumps(JOBS if jobs is None else jobs).encode() if not isinstance(jobs, bytes) else jobs, jobs_code

    def __call__(self, command, capture_output=False, timeout=None):
        self.asked.append(command)
        if command[2].endswith("/logs"):
            return SimpleNamespace(returncode=self.code, stdout=self.data, stderr=self.error)
        return SimpleNamespace(returncode=self.jobs_code, stdout=self.jobs, stderr=self.error)


def read(*arguments, gh=None):
    gh = gh or Gh()
    said = []
    code = reader.main(list(arguments), gh, said.append)
    return code, said, gh


class TheSteps(unittest.TestCase):
    def test_with_the_id_alone_it_names_each_step_in_the_order_of_the_run(self):
        code, said, gh = read("43722963917")
        self.assertEqual(0, code)
        self.assertEqual(["data-check | step 1 | Set up job | 1 line(s)",
                          "data-check | step 5 | Hold the live resources against rules_data-rules.json | 4 line(s)",
                          "data-check | step 13 | Complete job | 1 line(s)"], said)
        self.assertEqual([["gh", "api", "repos/cloudagile-inc/gatehouse/actions/runs/43722963917/logs"]], gh.asked)

    def test_with_words_it_prints_the_lines_of_the_steps_whose_name_holds_them(self):
        code, said, _ = read("43722963917", "hold the LIVE")
        self.assertEqual(0, code)
        self.assertEqual("== data-check | step 5 | Hold the live resources against rules_data-rules.json", said[0])
        self.assertEqual("DATA CHECK of the resource group gatehousedev.", said[1])
        self.assertEqual("  gatehousefn | asks of a caller: no sign in | as the rules say", said[2])
        self.assertEqual("DATA CHECK: 126 line(s) as the rules say, 0 differ, 0 not read.", said[-1])
        self.assertEqual(5, len(said))

    def test_all_prints_every_step_and_never_the_file_of_a_whole_job(self):
        _, said, _ = read("43722963917", "--all")
        self.assertEqual(3, len([line for line in said if line.startswith("== ")]))
        self.assertNotIn("the whole job, which is not a step", said)
        self.assertNotIn("no step", said)


class AJobThatIsOneFile(unittest.TestCase):
    def test_its_steps_are_cut_as_the_jobs_of_the_run_name_them_and_one_line_says_so(self):
        code, said, gh = read("44376491646", gh=Gh(log(ONE_FILE)))
        self.assertEqual(0, code)
        self.assertEqual([CUT,
                          "indexer | step 1 | Set up job | 2 line(s)",
                          "indexer | step 2 | Run actions/checkout@11d5960a | 3 line(s)",
                          "indexer | step 5 | Run the indexer as ops/indexer.json asks | 3 line(s)",
                          "indexer | step 11 | Post Run actions/checkout@11d5960a | 2 line(s)",
                          "indexer | step 13 | Complete job | 2 line(s)"], said)
        self.assertEqual([["gh", "api", "repos/cloudagile-inc/gatehouse/actions/runs/44376491646/logs"],
                          ["gh", "api", "repos/cloudagile-inc/gatehouse/actions/runs/44376491646/jobs?per_page=100"]], gh.asked)

    def test_the_lines_of_a_step_lose_their_time_and_their_id_and_the_line_that_says_so_comes_once(self):
        _, said, _ = read("7", "CHECKOUT", gh=Gh(log(ONE_FILE)))
        self.assertEqual([CUT, "== indexer | step 2 | Run actions/checkout@11d5960a", "##[group]Run actions/checkout@11d5960a",
                          "Syncing (an id)", "a line with no time",
                          "== indexer | step 11 | Post Run actions/checkout@11d5960a", "Post job cleanup.",
                          "Post job cleanup. Said again by the step itself"], said)
        _, said, _ = read("7", "--all", gh=Gh(log(ONE_FILE)))
        self.assertEqual(1, said.count(CUT))
        self.assertEqual(5, len([each for each in said if each.startswith("== ")]))
        self.assertEqual(12 + 5 + 1, len(said))
        self.assertNotIn("2026-11-18T", "\n".join(said))

    def test_a_step_starts_at_its_own_line_in_its_own_seconds_and_nowhere_else(self):
        _, said, _ = read("7", "indexer as", gh=Gh(log(ONE_FILE)))
        # The line of an action inside the step is no start: no step started in that second.
        self.assertEqual([CUT, "== indexer | step 5 | Run the indexer as ops/indexer.json asks", "##[group]Run INDEXER_HOST=$(az resource show)",
                          "##[group]Run a step of an action inside the step", "WATCH: 1 differ"], said)
        # The last line of a step is written in the second the next one starts: it stays where it stands.
        _, said, _ = read("7", "set up", gh=Gh(log(ONE_FILE)))
        self.assertEqual(["Current runner version", "Complete job name: indexer"], said[2:])
        _, said, _ = read("7", "complete", gh=Gh(log(ONE_FILE)))
        self.assertEqual(["Cleaning up orphan processes", "##[warning]Node.js 20 is deprecated"], said[2:])

    def test_a_line_that_begins_as_a_start_is_one_only_in_the_seconds_of_the_step_it_would_start(self):
        files = {"0_indexer.txt": ONE_FILE["0_indexer.txt"].replace(line("12.1", f"Syncing {AN_ID}"), line("12.1", "##[group]Run git, inside the step"))}
        _, said, _ = read("7", gh=Gh(log(files)))
        self.assertEqual(["indexer | step 2 | Run actions/checkout@11d5960a | 3 line(s)",
                          "indexer | step 5 | Run the indexer as ops/indexer.json asks | 3 line(s)"], said[2:4])

    def test_two_steps_that_start_in_one_second_each_have_their_own_start(self):
        jobs = {"jobs": [{"name": "indexer", "steps": [step(1, "Set up job", "07", "10"), step(2, "Run actions/setup-python", "10", "10"),
                                                       step(3, "Rehearse the alert", "10", "47")]}]}
        files = {"0_indexer.txt": line("07.5", "Current runner version") + line("10.08", "##[group]Run actions/setup-python")
                 + line("10.2", "##[endgroup]") + line("10.29", "##[group]Run cat ops/tell.json") + line("43.1", "TELL: green again")}
        _, said, _ = read("7", gh=Gh(log(files), jobs=jobs))
        self.assertEqual([CUT, "indexer | step 1 | Set up job | 1 line(s)", "indexer | step 2 | Run actions/setup-python | 2 line(s)",
                          "indexer | step 3 | Rehearse the alert | 2 line(s)"], said)

    def test_a_line_with_no_time_and_none_before_it_stays_in_its_step(self):
        jobs = {"jobs": [{"name": "indexer", "steps": [step(1, "Set up job", "07", "10")]}]}
        _, said, _ = read("7", "--all", gh=Gh(log({"0_indexer.txt": "no time yet\n" + line("07.5", "Current runner version")}), jobs=jobs))
        self.assertEqual([CUT, "== indexer | step 1 | Set up job", "no time yet", "Current runner version"], said)

    def test_a_line_that_falls_between_two_steps_is_given_to_no_step_and_said(self):
        files = dict(ONE_FILE)
        files["0_indexer.txt"] = files["0_indexer.txt"].replace(line("46.5831420", "Post job cleanup."),
                                                                line("46.1", "written after the step ended") + line("46.5831420", "Post job cleanup."))
        _, said, _ = read("7", gh=Gh(log(files)))
        self.assertEqual(["indexer | step 5 | Run the indexer as ops/indexer.json asks | 3 line(s)",
                          "indexer | after the start of step 5 | given to no step | 1 line(s)",
                          "indexer | step 11 | Post Run actions/checkout@11d5960a | 2 line(s)"], said[3:6])
        _, said, _ = read("7", "indexer as", gh=Gh(log(files)))
        self.assertEqual(["WATCH: 1 differ", "== indexer | after the start of step 5 | given to no step", "written after the step ended"], said[-3:])
        _, said, _ = read("7", "post run", gh=Gh(log(files)))
        self.assertNotIn("written after the step ended", said)

    def test_a_line_before_its_step_started_is_given_to_no_step(self):
        jobs = {"jobs": [{"name": "indexer", "steps": [step(1, "Set up job", "08", "10")]}]}
        _, said, _ = read("7", gh=Gh(log(ONE_FILE), jobs=jobs))
        self.assertEqual("indexer | step 1 | Set up job | 2 line(s)", said[1])
        self.assertEqual("indexer | after the start of step 1 | given to no step | 10 line(s)", said[2])

    def test_a_step_that_ran_and_has_no_start_in_the_file_is_said_and_a_skipped_one_is_not_named(self):
        files = {"0_indexer.txt": ONE_FILE["0_indexer.txt"].replace("Cleaning up orphan processes", "Something else")}
        _, said, _ = read("7", gh=Gh(log(files)))
        self.assertEqual("indexer | step 13 | Complete job | no line of the file starts it", said[-1])
        self.assertEqual("indexer | step 11 | Post Run actions/checkout@11d5960a | 4 line(s)", said[-2])
        self.assertEqual([], [each for each in said if "Tell a person" in each])
        _, said, _ = read("7", "complete", gh=Gh(log(files)))
        self.assertEqual([CUT, "== indexer | step 13 | Complete job | no line of the file starts it"], said)

    def test_a_step_that_still_runs_keeps_its_lines(self):
        jobs = {"jobs": [{"name": "indexer", "steps": [dict(step(1, "Set up job", "07", "10"), completed_at=None, conclusion=None)]}]}
        _, said, _ = read("7", gh=Gh(log(ONE_FILE), jobs=jobs))
        self.assertEqual([CUT, "indexer | step 1 | Set up job | 12 line(s)"], said)

    def test_a_job_with_the_files_of_its_steps_is_read_from_them_and_the_jobs_are_not_asked(self):
        files = dict(FILES)
        files.update(ONE_FILE)
        _, said, gh = read("7", gh=Gh(log(files)))
        self.assertEqual(3, len([each for each in said if each.startswith("data-check | step ")]))
        self.assertEqual(5, len([each for each in said if each.startswith("indexer | step ")]))
        self.assertEqual(1 + 3 + 5, len(said))
        self.assertEqual(2, len(gh.asked))
        self.assertEqual(said.index(CUT), 3)

    def test_the_name_of_a_job_stands_in_the_name_of_its_file_with_no_slash(self):
        jobs = {"jobs": [{"name": "build / test", "steps": [step(1, "Set up job", "07", "47")]}]}
        _, said, _ = read("7", gh=Gh(log({"3_build _ test.txt": ONE_FILE["0_indexer.txt"]}), jobs=jobs))
        self.assertEqual(["build _ test | the steps of this job were cut from its one file, 3_build _ test.txt",
                          "build _ test | step 1 | Set up job | 12 line(s)"], said)

    def test_a_job_the_run_does_not_name_once_is_not_cut(self):
        files = dict(ONE_FILE)
        files["1_unknown.txt"] = "x\n"
        _, said, _ = read("7", gh=Gh(log(files)))
        self.assertEqual("unknown | its one file, 1_unknown.txt, was not cut: the jobs of the run name 0 job(s) of that name", said[0])
        self.assertEqual(CUT, said[1])
        twice = {"jobs": JOBS["jobs"][:1] * 2}
        with self.assertRaises(SystemExit) as stopped:
            read("7", gh=Gh(log(ONE_FILE), jobs=twice))
        self.assertIn("holds no step. indexer | its one file, 0_indexer.txt, was not cut: the jobs of the run name 2 job(s) of that name.", str(stopped.exception))

    def test_without_the_jobs_it_stops(self):
        with self.assertRaises(SystemExit) as stopped:
            read("7", gh=Gh(log(ONE_FILE), jobs_code=1, error=f"gh: Not Found (HTTP 404) for {AN_ID}\n".encode()))
        self.assertIn("GitHub gave no jobs for run 7: gh: Not Found (HTTP 404) for (an id).", str(stopped.exception))
        for jobs in (b"not json", b"[]", b'{"jobs": 3}'):
            with self.assertRaises(SystemExit) as stopped:
                read("7", gh=Gh(log(ONE_FILE), jobs=jobs))
            self.assertIn("is not a list of jobs", str(stopped.exception))


class WhatALineLoses(unittest.TestCase):
    def test_no_time_and_no_id_is_printed(self):
        _, said, _ = read("43722963917", "--all")
        text = "\n".join(said)
        self.assertNotIn(AN_ID, text.lower())
        self.assertNotIn("2026-11-15T", text)
        self.assertNotIn("\ufeff", text)
        self.assertIn("Subscription (an id) and tenant (an id)", said)

    def test_a_line_keeps_the_spaces_it_begins_with_and_a_time_inside_it(self):
        self.assertEqual("  a line | made at 2026-11-15T09:30:49Z", reader.clean("2026-11-15T14:11:41.0000000Z   a line | made at 2026-11-15T09:30:49Z"))
        self.assertEqual("no time before it", reader.clean("no time before it"))
        self.assertEqual("", reader.clean("2026-11-15T14:11:41.0000000Z"))


class WhatStopsIt(unittest.TestCase):
    def stopped(self, *arguments, gh=None):
        with self.assertRaises(SystemExit) as stopped:
            read(*arguments, gh=gh)
        return str(stopped.exception)

    def test_how_it_is_called(self):
        for arguments in ((), ("not-a-number",), ("1", "2", "3"), ("../1",)):
            self.assertIn("usage: read_run_log.py <run id>", self.stopped(*arguments))

    def test_a_run_github_gives_no_log_for(self):
        said = self.stopped("7", gh=Gh(b"", 1, f"gh: Not Found (HTTP 404) for {AN_ID}\n".encode()))
        self.assertIn("GitHub gave no log for run 7: gh: Not Found (HTTP 404) for (an id).", said)
        self.assertIn("A run that is still going has none yet", said)

    def test_what_is_no_zip_and_a_zip_with_no_step(self):
        self.assertIn("is not the zip of a log", self.stopped("7", gh=Gh(b"not a zip")))
        self.assertIn("holds no step", self.stopped("7", gh=Gh(log({"0_job.txt": "x"}))))
        self.assertIn("the log of run 7 holds no step.", self.stopped("7", gh=Gh(log({"indexer/system.txt": "x", "notes.txt": "x"}))))
        self.assertIn("no step of run 7 has a name that holds 'publish'", self.stopped("7", "publish"))

    def test_it_writes_nothing_and_asks_github_for_the_log_alone(self):
        source = (ROOT / "scripts" / "read_run_log.py").read_text(encoding="utf-8")
        for word in ("open(", "write_text", "write_bytes", "extractall", "--method", "POST", "DELETE"):
            self.assertNotIn(word, source, word)
        self.assertEqual(1, source.count('["gh", "api"'))


if __name__ == "__main__":
    unittest.main()

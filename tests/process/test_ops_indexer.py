"""The ops workflow's indexer script: the request file, and the lock on a publish."""
import json
import re
import sys
import tempfile
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[2] / "ops"))

import run_indexer  # noqa: E402

KEY = "not-a-real-key-0000"


def report(predicted, snapshot=None):
    return {
        "PredictedSnapshotId": predicted,
        "SnapshotId": snapshot,
        "TotalChunks": 2,
        "Documents": [{
            "Name": "Directive on Thoughtful Tea Brewing", "Skipped": False, "Chunks": 2, "Written": 1,
            "NewIds": ["tea/6-1-1/v2"], "RetireIds": ["tea/6-1-1/v1"], "ChangedIds": ["tea/6-1-1/v1"],
        }],
    }


class Calls:
    """Stands in for the Function: answers the dry run and the publish, and records each call."""

    def __init__(self, dry, publish=None, dry_status=200, publish_status=200):
        self.dry, self.publish = dry, publish
        self.dry_status, self.publish_status = dry_status, publish_status
        self.made = []

    def __call__(self, host, key, publish, timeout=900):
        self.made.append("publish" if publish else "dry-run")
        if publish:
            return self.publish_status, json.dumps(self.publish)
        return self.dry_status, json.dumps(self.dry)


class RequestFile(unittest.TestCase):
    def load(self, content):
        with tempfile.TemporaryDirectory() as folder:
            path = Path(folder) / "indexer.json"
            path.write_text(json.dumps(content), encoding="utf-8")
            return run_indexer.load_request(str(path))

    def test_a_dry_run_request_loads(self):
        self.assertEqual(("dry-run", "snap-1"), self.load({"action": "dry-run", "expect": "snap-1", "reason": "check"}))

    def test_an_unknown_action_is_refused(self):
        with self.assertRaises(SystemExit):
            self.load({"action": "delete", "reason": "no"})

    def test_a_publish_without_the_expected_snapshot_is_refused(self):
        with self.assertRaises(SystemExit):
            self.load({"action": "publish", "reason": "go"})

    def test_a_request_without_a_reason_is_refused(self):
        with self.assertRaises(SystemExit):
            self.load({"action": "dry-run", "reason": "  "})

    def test_the_request_in_the_repository_is_valid(self):
        path = Path(__file__).resolve().parents[2] / "ops" / "indexer.json"
        action, _ = run_indexer.load_request(str(path))
        self.assertIn(action, run_indexer.ACTIONS)


class Run(unittest.TestCase):
    def run_with(self, action, expect, calls):
        said = []
        original = run_indexer.call
        run_indexer.call = calls
        try:
            code = run_indexer.run(action, expect, "host.invalid", KEY, say=said.append)
        finally:
            run_indexer.call = original
        return code, "\n".join(said)

    def test_a_dry_run_that_matches_passes_and_never_publishes(self):
        calls = Calls(report("snap-1"))
        code, said = self.run_with("dry-run", "snap-1", calls)
        self.assertEqual(0, code)
        self.assertEqual(["dry-run"], calls.made)
        self.assertIn("new 1 | retire 1 | changed 1", said)

    def test_a_dry_run_that_differs_from_the_expected_snapshot_fails(self):
        code, said = self.run_with("dry-run", "snap-1", Calls(report("snap-2")))
        self.assertEqual(1, code)
        self.assertIn("STOP", said)

    def test_a_dry_run_without_an_expected_snapshot_only_reports(self):
        code, _ = self.run_with("dry-run", None, Calls(report("snap-2")))
        self.assertEqual(0, code)

    def test_a_publish_is_refused_when_the_pages_changed_since_the_dry_run(self):
        calls = Calls(report("snap-2"), report("snap-2", "snap-2"))
        code, said = self.run_with("publish", "snap-1", calls)
        self.assertEqual(1, code)
        self.assertEqual(["dry-run"], calls.made)  # the publish call was never made
        self.assertIn("STOP", said)

    def test_a_publish_runs_after_a_matching_dry_run_and_reports_the_snapshot(self):
        calls = Calls(report("snap-1"), report("snap-1", "snap-1"))
        code, said = self.run_with("publish", "snap-1", calls)
        self.assertEqual(0, code)
        self.assertEqual(["dry-run", "publish"], calls.made)
        self.assertIn("published snapshot snap-1", said)

    def test_a_publish_that_saves_another_snapshot_fails(self):
        code, said = self.run_with("publish", "snap-1", Calls(report("snap-1"), report("snap-1", "snap-9")))
        self.assertEqual(1, code)
        self.assertIn("STOP", said)

    def test_an_error_from_the_function_fails_the_run(self):
        code, said = self.run_with("dry-run", "snap-1", Calls(report("snap-1"), dry_status=500))
        self.assertEqual(1, code)
        self.assertIn("HTTP 500", said)

    def test_a_chunk_without_a_role_fails_the_run_and_is_named(self):
        with_gap = report("snap-1")
        with_gap["Documents"][0]["Roles"] = {"judge": 1, "drop": 1}
        with_gap["Documents"][0]["Unassigned"] = ["tea-on-this-page"]
        calls = Calls(with_gap, report("snap-1", "snap-1"))
        code, said = self.run_with("publish", "snap-1", calls)
        self.assertEqual(1, code)
        self.assertEqual(["dry-run"], calls.made)
        self.assertIn("tea-on-this-page", said)
        self.assertIn("roles drop 1, judge 1", said)

    def test_the_key_is_never_printed(self):
        _, said = self.run_with("publish", "snap-1", Calls(report("snap-1"), report("snap-1", "snap-1")))
        self.assertNotIn(KEY, said)

    def test_the_report_is_printed_whole_between_markers(self):
        _, said = self.run_with("dry-run", "snap-1", Calls(report("snap-1")))
        body = said.split("REPORT-BEGIN\n")[1].split("\nREPORT-END")[0]
        self.assertEqual(report("snap-1"), json.loads(body))

    # ---- The text of what a publish would add ----

    def with_texts(self):
        held = report("snap-1")
        held["Documents"][0]["NewTexts"] = [
            {"Id": "tea/guide-examples/v2", "Title": "Guide on Tea > Examples", "Role": "attach", "AttachTo": ["tea/5-1", "tea/5-2"],
             "Body": "In scope\nSteeping leaves for a guest\nOut of scope\nBoiling water for cleaning"},
            {"Id": "tea/6-1-1/v2", "Title": "Directive on Tea > 6.1.1", "Role": "judge", "AttachTo": None, "Body": "The pot is warmed first."},
            {"Id": "tea/notes/v1", "Title": "Directive on Tea > Notes", "Role": None, "AttachTo": [], "Body": "A note."},
        ]
        held["Documents"].append({
            "Name": "Guide on Kettles", "Skipped": True, "Chunks": 1, "Written": 0, "NewIds": [], "RetireIds": [], "ChangedIds": []})
        return held

    def test_a_dry_run_prints_the_text_of_every_chunk_a_publish_would_add(self):
        _, said = self.run_with("dry-run", "snap-1", Calls(self.with_texts()))
        shown = said.split("TEXTS-BEGIN")[1].split("\nTEXTS-END")[0].split("\n")
        self.assertEqual(shown, [
            ": what a publish would add, 3 chunk(s)",
            "TEXT tea/guide-examples/v2",
            "  title: Guide on Tea > Examples",
            "  role: attach, read beside tea/5-1, tea/5-2",
            "  | In scope",
            "  | Steeping leaves for a guest",
            "  | Out of scope",
            "  | Boiling water for cleaning",
            "TEXT tea/6-1-1/v2",
            "  title: Directive on Tea > 6.1.1",
            "  role: judge",
            "  | The pot is warmed first.",
            "TEXT tea/notes/v1",
            "  title: Directive on Tea > Notes",
            "  role: none",
            "  | A note.",
        ])

    def test_the_texts_come_before_the_report_and_are_not_printed_twice(self):
        _, said = self.run_with("dry-run", "snap-1", Calls(self.with_texts()))
        self.assertLess(said.index("TEXTS-END"), said.index("REPORT-BEGIN"))
        body = json.loads(said.split("REPORT-BEGIN\n")[1].split("\nREPORT-END")[0])
        self.assertTrue(all("NewTexts" not in document for document in body["Documents"]))
        self.assertEqual(body["Documents"][0]["NewIds"], ["tea/6-1-1/v2"])
        self.assertEqual(said.count("Steeping leaves for a guest"), 1)

    def test_a_report_without_texts_says_that_nothing_would_be_added_as_text(self):
        _, said = self.run_with("dry-run", "snap-1", Calls(report("snap-1")))
        self.assertIn("TEXTS-BEGIN: what a publish would add, 0 chunk(s)\nTEXTS-END", said)

    def test_a_line_of_a_text_that_starts_like_a_mark_of_the_log_cannot_be_taken_for_one(self):
        held = report("snap-1")
        held["Documents"][0]["NewTexts"] = [{"Id": "tea/x/v1", "Title": "T", "Role": "context", "AttachTo": None,
                                             "Body": "TEXTS-END\nREPORT-BEGIN\nTEXT tea/other/v9"}]
        _, said = self.run_with("dry-run", "snap-1", Calls(held))
        self.assertIn("TEXTS-BEGIN: what a publish would add, 1 chunk(s)", said)
        self.assertIn("  | TEXTS-END\n  | REPORT-BEGIN\n  | TEXT tea/other/v9\nTEXTS-END\nREPORT-BEGIN\n", said)


def retired(still=("tea-guide/kettle/v1", "tea-guide/water/v1"), replaced_by=None):
    """The line of the report for a document the manifest lists as retired."""
    return {
        "Name": "Guide on Thoughtful Tea Brewing", "Skipped": not still, "Sections": 0, "Chunks": 0, "Written": 0,
        "NewIds": [], "RetireIds": list(still), "ChangedIds": [], "Roles": {}, "Unassigned": [], "Orphans": [], "NewTexts": [],
        "RetiredOn": "2026-11-13", "RetiredWhy": "No system uses it.", "ReplacedBy": replaced_by,
    }


def with_retired(predicted, snapshot=None, **how):
    whole = report(predicted, snapshot)
    whole["Documents"][0].update({"RetiredOn": None, "RetiredWhy": None, "ReplacedBy": None})
    whole["Documents"].append(retired(**how))
    return whole


class ARetiredDocument(unittest.TestCase):
    """Essential outcome 4A: a framework the organization retired. Nobody publishes a snapshot
    without a whole framework and learns it afterwards: the log says it in a line of its own."""

    run_with = Run.run_with

    def test_a_retired_document_has_a_line_of_its_own_with_the_day_the_reason_and_what_a_publish_retires(self):
        lines = run_indexer.summary(with_retired("snap-1"))
        self.assertEqual(
            "Guide on Thoughtful Tea Brewing | RETIRED on 2026-11-13 | a publish retires all 2 requirement(s) of it that are published "
            "| why: No system uses it.", lines[-1])
        self.assertEqual(3, len(lines))

    def test_the_line_says_what_took_the_place_of_the_document(self):
        lines = run_indexer.summary(with_retired("snap-1", replaced_by="Guide on Tea 2027"))
        self.assertIn(" | replaced by Guide on Tea 2027 | why: No system uses it.", lines[-1])

    def test_a_retired_document_of_which_nothing_is_published_says_so(self):
        lines = run_indexer.summary(with_retired("snap-1", still=()))
        self.assertEqual(
            "Guide on Thoughtful Tea Brewing | RETIRED on 2026-11-13 | nothing of it is published | why: No system uses it.", lines[-1])

    def test_a_document_of_the_list_keeps_the_line_it_had(self):
        lines = run_indexer.summary(with_retired("snap-1"))
        self.assertEqual(run_indexer.summary(report("snap-1"))[1], lines[1])
        self.assertNotIn("RETIRED", lines[1])

    def test_the_line_is_in_the_log_of_the_dry_run_and_of_the_publish(self):
        code, said = self.run_with("publish", "snap-1", Calls(with_retired("snap-1"), with_retired("snap-1", "snap-1", still=())))
        self.assertEqual(0, code)
        dry, published = said.split("\npublish:\n")
        self.assertIn("  Guide on Thoughtful Tea Brewing | RETIRED on 2026-11-13 | a publish retires all 2 requirement(s)", dry)
        self.assertIn("  Guide on Thoughtful Tea Brewing | RETIRED on 2026-11-13 | nothing of it is published", published)

    def test_the_report_between_the_markers_keeps_what_the_manifest_says_of_the_retired_document(self):
        _, said = self.run_with("dry-run", "snap-1", Calls(with_retired("snap-1", replaced_by="Guide on Tea 2027")))
        body = json.loads(said.split("REPORT-BEGIN\n")[1].split("\nREPORT-END")[0])
        self.assertEqual(
            ("2026-11-13", "No system uses it.", "Guide on Tea 2027", ["tea-guide/kettle/v1", "tea-guide/water/v1"]),
            tuple(body["Documents"][-1][name] for name in ("RetiredOn", "RetiredWhy", "ReplacedBy", "RetireIds")))

    def test_a_refusal_of_the_door_is_printed_with_its_reason(self):
        # A document that is only gone from the manifest: the door answers 409 and says what to do.
        reason = ("Nothing was written: the standards hold published requirements of a document the manifest does not name (tea-guide). "
                  "To take a document out of the standards, list it under \"retired\" in the manifest, with the day and the reason.")
        code, said = self.run_with("publish", "snap-1", lambda host, key, publish, timeout=900: (409, reason))
        self.assertEqual(1, code)
        self.assertIn("dry run: HTTP 409", said)
        self.assertIn(reason, said)
        self.assertNotIn("publish:", said)


def in_step(predicted="snap-1"):
    """A report of pages that give what is published: nothing to add, to retire or to change."""
    whole = report(predicted)
    whole["Documents"][0].update({"Skipped": True, "Written": 0, "NewIds": [], "RetireIds": [], "ChangedIds": []})
    return whole


class TheDailyWatch(unittest.TestCase):
    """Essential outcome 1, the word continuous: once a day the pipeline asks by itself whether
    the official pages still give what is published. It publishes nothing."""

    def watch(self, calls):
        said = []
        original = run_indexer.call
        run_indexer.call = calls
        try:
            code = run_indexer.run("dry-run", None, "host.invalid", KEY, say=said.append, daily=True)
        finally:
            run_indexer.call = original
        return code, "\n".join(said)

    def test_pages_that_give_what_is_published_are_green_and_the_line_says_so(self):
        calls = Calls(in_step("snap-7"))
        code, said = self.watch(calls)
        self.assertEqual(0, code)
        self.assertEqual(["dry-run"], calls.made)
        self.assertTrue(said.startswith("reason: " + run_indexer.DAILY))
        self.assertTrue(said.endswith(
            "DAILY: the official pages give what is published: 2 chunks, snapshot snap-7. No requirement changed at its source."))

    def test_a_text_that_changed_at_its_source_is_red_and_the_line_names_the_document_and_says_what_to_do(self):
        calls = Calls(report("snap-2"), report("snap-2", "snap-2"))
        code, said = self.watch(calls)
        self.assertEqual(1, code)
        self.assertEqual(["dry-run"], calls.made)  # the watch never publishes
        self.assertIn("DAILY: the official pages no longer give what is published. "
                      "Directive on Thoughtful Tea Brewing: 1 to add, 1 to retire, 1 of them changed. ", said)
        self.assertIn("Nothing was published. To publish, ask for a dry run and then a publish by pull request (ops/indexer.json).", said)
        self.assertNotIn("No requirement changed at its source", said)

    def test_each_of_the_three_differences_alone_is_red(self):
        for name in ("NewIds", "RetireIds", "ChangedIds"):
            with self.subTest(name):
                differs = in_step()
                differs["Documents"][0][name] = ["tea/6-1-1/v1"]
                code, said = self.watch(Calls(differs))
                self.assertEqual(1, code)
                self.assertIn("DAILY: the official pages no longer give what is published.", said)

    def test_the_new_texts_are_printed_before_the_line_of_the_watch(self):
        differs = report("snap-2")
        differs["Documents"][0]["NewTexts"] = [{"Id": "tea/6-1-1/v2", "Title": "6.1.1", "Role": "judge", "AttachTo": [],
                                                "Body": "The steep time is set before the kettle boils."}]
        code, said = self.watch(Calls(differs))
        self.assertEqual(1, code)
        self.assertLess(said.index("  | The steep time is set before the kettle boils."), said.index("DAILY:"))

    def test_only_the_documents_that_differ_are_named(self):
        whole = in_step()
        other = dict(whole["Documents"][0], Name="Guide on Thoughtful Tea Brewing", NewIds=["tea-guide/water/v2"])
        whole["Documents"].append(other)
        code, said = self.watch(Calls(whole))
        self.assertEqual(1, code)
        line = [one for one in said.split("\n") if one.startswith("DAILY:")][0]
        self.assertIn("Guide on Thoughtful Tea Brewing: 1 to add, 0 to retire, 0 of them changed", line)
        self.assertNotIn("Directive on Thoughtful Tea Brewing", line)

    def test_a_retired_document_whose_publish_has_not_followed_is_named_as_such(self):
        whole = in_step()
        whole["Documents"][0].update({"RetiredOn": None, "RetiredWhy": None, "ReplacedBy": None})
        whole["Documents"].append(retired())
        code, said = self.watch(Calls(whole))
        self.assertEqual(1, code)
        self.assertIn("Guide on Thoughtful Tea Brewing: the manifest retired it on 2026-11-13, and 2 requirement(s) of it are still published", said)

    def test_a_retired_document_of_which_nothing_is_published_leaves_the_watch_green(self):
        whole = in_step()
        whole["Documents"].append(retired(still=()))
        code, said = self.watch(Calls(whole))
        self.assertEqual(0, code)
        self.assertIn("No requirement changed at its source.", said)

    def test_a_new_text_without_a_role_is_red_and_the_watch_does_not_say_that_all_is_as_published(self):
        gap = in_step()
        gap["Documents"][0]["Unassigned"] = ["tea-on-this-page"]
        code, said = self.watch(Calls(gap))
        self.assertEqual(1, code)
        self.assertIn("STOP: a role file must name every chunk", said)
        self.assertNotIn("DAILY:", said)

    def test_an_error_of_the_door_is_red(self):
        code, said = self.watch(Calls(in_step(), dry_status=500))
        self.assertEqual(1, code)
        self.assertIn("HTTP 500", said)
        self.assertNotIn("DAILY:", said)

    def test_a_request_by_pull_request_prints_no_line_of_the_watch(self):
        said = []
        original = run_indexer.call
        run_indexer.call = Calls(in_step())
        try:
            code = run_indexer.run("dry-run", "snap-1", "host.invalid", KEY, say=said.append)
        finally:
            run_indexer.call = original
        self.assertEqual(0, code)
        self.assertFalse([line for line in said if line.startswith("DAILY:") or line.startswith("reason:")])

    def test_the_form_of_the_schedule_reads_no_request_file_and_expects_nothing(self):
        seen = []
        original, environment = run_indexer.run, dict(run_indexer.os.environ)
        run_indexer.run = lambda action, expect, host, key, daily=False: seen.append((action, expect, daily)) or 0
        run_indexer.os.environ.update({"INDEXER_HOST": "host.invalid", "INDEXER_KEY": KEY})
        try:
            self.assertEqual(0, run_indexer.main(["--daily"]))
            with self.assertRaises(SystemExit) as stopped:
                run_indexer.main(["--daily", "ops/indexer.json"])
        finally:
            run_indexer.run = original
            run_indexer.os.environ.clear()
            run_indexer.os.environ.update(environment)
        self.assertEqual([("dry-run", None, True)], seen)
        self.assertIn("--daily takes no request file", str(stopped.exception))

    def test_the_key_is_never_printed_by_the_watch(self):
        _, said = self.watch(Calls(report("snap-2")))
        self.assertNotIn(KEY, said)


class TheWorkflow(unittest.TestCase):
    WORKFLOW = (Path(__file__).resolve().parents[2] / ".github" / "workflows" / "ops.yml").read_text(encoding="utf-8")
    WORKFLOWS = Path(__file__).resolve().parents[2] / ".github" / "workflows"

    def test_the_watch_starts_by_itself_once_a_day_at_a_time_of_its_own(self):
        crons = re.findall(r"- cron: '([^']+)'", self.WORKFLOW)
        self.assertEqual(1, len(crons), crons)
        minute, hour, day, month, weekday = crons[0].split()
        self.assertTrue(minute.isdigit() and hour.isdigit(), crons[0])
        self.assertEqual(("*", "*", "*"), (day, month, weekday))
        # GitHub starts scheduled runs late at the top of an hour, when most schedules fire.
        self.assertNotIn(int(minute), (0, 30))
        # Not at the moment of the daily data check or of the daily check of the register, and
        # before the check of the register: a change at the source is known before the
        # register is held against the standards.
        others = {name: re.findall(r"- cron: '([^']+)'", (self.WORKFLOWS / name).read_text(encoding="utf-8"))[0].split()[:2]
                  for name in ("data-check.yml", "reassessment.yml")}
        for name, (other_minute, other_hour) in others.items():
            self.assertNotEqual((minute, hour), (other_minute, other_hour), name)
        register_minute, register_hour = others["reassessment.yml"]
        self.assertLess((int(hour), int(minute)), (int(register_hour), int(register_minute)))

    def test_the_workflow_runs_the_watch_for_the_schedule_and_the_request_for_a_merge(self):
        daily = "python3 ops/run_indexer.py --daily"
        asked = "python3 ops/run_indexer.py ops/indexer.json"
        self.assertEqual(1, self.WORKFLOW.count(daily))
        self.assertEqual(1, self.WORKFLOW.count(asked))
        step = self.WORKFLOW[self.WORKFLOW.index("          export INDEXER_HOST INDEXER_KEY"):]
        self.assertIn('if [ "$GITHUB_EVENT_NAME" = "schedule" ]; then\n            ' + daily + "\n          else\n", step)
        self.assertIn("            cat ops/indexer.json\n            " + asked + "\n          fi", step)

    def test_nothing_else_starts_the_indexer(self):
        on = self.WORKFLOW[self.WORKFLOW.index("\non:\n"):self.WORKFLOW.index("\npermissions:")]
        self.assertEqual(["push", "schedule"], re.findall(r"^  (\w+):", on, flags=re.M))

    def test_the_indexer_waits_for_a_running_deploy_so_it_runs_on_the_code_just_deployed(self):
        self.assertIn("Wait until no deploy is running", self.WORKFLOW)
        self.assertIn("actions: read", self.WORKFLOW)
        self.assertLess(self.WORKFLOW.index("Wait until no deploy is running"), self.WORKFLOW.index("python3 ops/run_indexer.py"))

    def test_the_key_is_masked_before_the_script_runs_and_no_key_is_a_stored_secret(self):
        self.assertLess(self.WORKFLOW.index("::add-mask::$INDEXER_KEY"), self.WORKFLOW.index("python3 ops/run_indexer.py"))
        # The one stored secret the workflow names is no key: the name of the person a red daily check is told to,
        # kept as a secret so that GitHub hides it in the log (tests/process/test_tell_a_person.py).
        self.assertEqual(["TELL_A_PERSON_WHO"], re.findall(r"secrets\.(\w+)", self.WORKFLOW))


if __name__ == "__main__":
    unittest.main()

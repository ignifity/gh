"""The commands with which an operator sets how long the log workspace keeps a line, printed
from the data rules (scripts/log_retention_commands.py).

Why commands and not the template: a deployment sets a table as a whole, and the what-if of
12 November 2026 showed the schema of each of the twelve tables as something to remove.
Microsoft Learn gives a command for a change of the days alone ("Manage data retention in a
Log Analytics workspace"). The rule stays the one source: the block is printed from it.
"""
import io
import re
import sys
import unittest
from contextlib import redirect_stdout
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "ops"))
sys.path.insert(0, str(ROOT / "scripts"))
sys.path.insert(0, str(Path(__file__).resolve().parent))

import log_retention_commands as block  # noqa: E402
import run_data_check as check  # noqa: E402
from test_ops_data_check import APP_TABLES, days, rules  # noqa: E402

RULES = ROOT / "rules" / "data-rules.json"
QUERY = ('--query "{table:name, days: retentionInDays || properties.retentionInDays, '
         'total: totalRetentionInDays || properties.totalRetentionInDays}" -o tsv')


def held(logs):
    return check.check_rules(rules(retentionDays=days(logs=logs)))


class TheBlock(unittest.TestCase):
    def test_with_the_rules_of_the_repository_it_sets_the_days_of_the_rule(self):
        repository = check.load_rules(RULES)
        self.assertEqual(31, repository["retentionDays"]["logs"])
        self.assertEqual([
            "az monitor log-analytics workspace update -g gatehousedev --workspace-name gatehouselogs --retention-time 31 --query retentionInDays",
            "for t in AppAvailabilityResults AppBrowserTimings AppDependencies AppEvents AppExceptions AppGenAIContent AppMetrics AppPageViews "
            "AppPerformanceCounters AppRequests AppSystemEvents AppTraces; do az monitor log-analytics workspace table update -g gatehousedev "
            "--workspace-name gatehouselogs --name $t --retention-time 31 --total-retention-time 31 " + QUERY + "; done",
        ], block.commands(repository, "gatehousedev", "gatehouselogs"))

    def test_the_days_come_from_the_rule_of_the_logs_and_from_no_other_rule(self):
        lines = block.commands(held(45), "gatehousedev", "gatehouselogs")
        self.assertEqual(2, len(lines))
        self.assertEqual(["45"], re.findall(r"--retention-time (\S+)", lines[0]))
        self.assertEqual([("45", "45")], re.findall(r"--retention-time (\S+) --total-retention-time (\S+)", lines[1]))
        # No other number of the rules is in the block: not the 14 days of the messages, not the 7 of the delivery ids.
        self.assertEqual({"45"}, set(re.findall(r"\b\d+\b", " ".join(lines))))

    def test_the_tables_are_the_eleven_of_the_page_and_the_one_the_check_found(self):
        self.assertEqual(sorted(APP_TABLES + ("AppGenAIContent",)), list(block.TABLES))
        self.assertEqual(12, len(block.TABLES))
        # Each is one plain word, so a name cannot end the line of the shell and start another.
        self.assertTrue(all(re.fullmatch(r"App[A-Za-z]+", name) for name in block.TABLES))

    def test_it_only_sets_days_and_only_on_the_log_workspace(self):
        lines = block.commands(held(31), "gatehousedev", "gatehouselogs")
        self.assertTrue(lines[0].startswith("az monitor log-analytics workspace update "))
        self.assertEqual(1, lines[1].count("az monitor log-analytics workspace table update "))
        for line in lines:
            self.assertEqual(1, line.count("az "))
            for word in ("delete", "create", "--plan", "--columns", "purge", "rest "):
                self.assertNotIn(word, line)
        # The days at once and the days in all are set together: a table with fewer days at
        # once would keep its lines in all for the old time.
        self.assertIn("--retention-time 31 --total-retention-time 31", lines[1])

    def test_thirty_days_need_the_file_as_well(self):
        lines = block.commands(held(30), "gatehousedev", "gatehouselogs")
        self.assertEqual(3, len(lines))
        self.assertEqual(
            "# The rule is 30 days. Deploy infra/03-monitoring.bicep as well: it sets immediatePurgeDataOn30Days, "
            "without which the workspace may keep a line 31 days.", lines[2])
        self.assertEqual(2, len(block.commands(held(31), "gatehousedev", "gatehouselogs")))
        self.assertEqual(2, len(block.commands(held(29 + 2), "gatehousedev", "gatehouselogs")))

    def test_the_names_of_the_group_and_the_workspace_are_plain_names(self):
        for group, workspace in (("gatehouse dev", "gatehouselogs"), ("gatehousedev", "logs; rm -rf ~"), ("$(id)", "gatehouselogs"),
                                 ("gatehousedev", ""), ("", "gatehouselogs"), ("gatehousedev", "logs\nnext"), (None, "gatehouselogs"),
                                 ("-g", "gatehouselogs"), ("gatehousedev", "a`b")):
            with self.subTest(group=group, workspace=workspace), self.assertRaises(SystemExit):
                block.commands(held(31), group, workspace)
        self.assertEqual(2, len(block.commands(held(31), "rg-gatehouse-2", "logs-1")))

    def test_the_rules_are_read_with_the_reader_of_the_check(self):
        with self.assertRaises(SystemExit):
            block.main(["log_retention_commands.py", str(RULES)])
        # Rules the check would refuse print no block: 29 days is fewer than a workspace takes.
        import json
        import tempfile
        wrong = json.loads(RULES.read_text(encoding="utf-8"))
        wrong["retentionDays"]["logs"] = 29
        with tempfile.TemporaryDirectory() as folder:
            path = Path(folder) / "data-rules.json"
            path.write_text(json.dumps(wrong), encoding="utf-8")
            said = io.StringIO()
            with redirect_stdout(said), self.assertRaises(SystemExit) as stopped:
                block.main(["log_retention_commands.py", str(path), "gatehousedev", "gatehouselogs"])
            self.assertIn("The days of logs must be 30 or more", str(stopped.exception))
            self.assertEqual("", said.getvalue())
        said = io.StringIO()
        with redirect_stdout(said):
            self.assertEqual(0, block.main(["log_retention_commands.py", str(RULES), "gatehousedev", "gatehouselogs"]))
        self.assertEqual(block.commands(check.load_rules(RULES), "gatehousedev", "gatehouselogs"), said.getvalue().splitlines())


class OneWay(unittest.TestCase):
    """The days of a table are set in one way only. A template that also named the tables would
    set them as a whole at its next deploy."""

    def test_no_template_names_a_table_of_the_log_workspace(self):
        for file in sorted((ROOT / "infra").glob("*.bicep")):
            with self.subTest(template=file.name):
                self.assertNotIn("Microsoft.OperationalInsights/workspaces/tables", file.read_text(encoding="utf-8"))

    def test_the_deploy_notes_name_the_script(self):
        notes = (ROOT / "infra" / "deploy.md").read_text(encoding="utf-8")
        self.assertIn("python3 scripts/log_retention_commands.py rules/data-rules.json gatehousedev gatehouselogs", notes)


if __name__ == "__main__":
    unittest.main()

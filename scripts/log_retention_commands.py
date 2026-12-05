"""Prints the commands with which an operator sets how long the log workspace keeps a line,
from the data rules of the organization:

    python3 scripts/log_retention_commands.py rules/data-rules.json <resource group> <workspace>

The rule of the logs (rules/data-rules.json, retentionDays, logs) is for every table of the
workspace (docs/data-control-design.md, decision 13). Most tables follow the default of the
workspace. The tables of Application Insights do not: each has a time of its own, 90 days
from the start. So the block sets the default, and then each of those tables, the days a line
can be asked for at once and the days it is kept in all.

Why commands and not the Bicep file. A deployment sets a table as a whole, and the what-if of
12 November 2026 showed the schema of each table as something to remove. Microsoft Learn
gives a command for a change of the days alone ("Manage data retention in a Log Analytics
workspace", read 12 November 2026), and these are those commands. The rule stays the one
source: nobody types a number, the block is printed from the file.

The script prints and does nothing else. It signs in nowhere. The data check of the pipeline
reads every table back and is red until the block has been run.
"""
import re
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "ops"))

import run_data_check as check  # noqa: E402

# The tables of Application Insights: the eleven Microsoft Learn lists as kept 90 days, and
# AppGenAIContent, which the data check found at 90 days on 12 November 2026. A table that
# Azure adds later shows as a red line of the check, and is then added here.
TABLES = (
    "AppAvailabilityResults", "AppBrowserTimings", "AppDependencies", "AppEvents", "AppExceptions", "AppGenAIContent",
    "AppMetrics", "AppPageViews", "AppPerformanceCounters", "AppRequests", "AppSystemEvents", "AppTraces")
# A name of Azure that can stand in a line of a shell as it is.
NAME = re.compile(r"^[A-Za-z0-9][A-Za-z0-9-]*$")
# What each table says after its change, whichever of the two forms the Azure CLI answers in.
READ_BACK = ('--query "{table:name, days: retentionInDays || properties.retentionInDays, '
             'total: totalRetentionInDays || properties.totalRetentionInDays}" -o tsv')


def commands(rules, group, workspace):
    """The lines of the block, for rules the check has read."""
    for word, what in ((group, "resource group"), (workspace, "workspace")):
        if not isinstance(word, str) or not NAME.match(word):
            check.stop(f"The name of the {what} must be letters, digits and hyphens: {word!r}.")
    days = rules["retentionDays"]["logs"]
    lines = [
        f"az monitor log-analytics workspace update -g {group} --workspace-name {workspace} --retention-time {days} --query retentionInDays",
        f"for t in {' '.join(TABLES)}; do az monitor log-analytics workspace table update -g {group} --workspace-name {workspace} "
        f"--name $t --retention-time {days} --total-retention-time {days} {READ_BACK}; done",
    ]
    if days == check.THIRTY:
        lines.append(f"# The rule is {check.THIRTY} days. Deploy infra/03-monitoring.bicep as well: it sets {check.AT_ONCE}, "
                     "without which the workspace may keep a line 31 days.")
    return lines


def main(argv):
    if len(argv) != 4:
        check.stop("usage: log_retention_commands.py rules/data-rules.json <resource group> <workspace>")
    for line in commands(check.load_rules(argv[1]), argv[2], argv[3]):
        print(line)
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv))

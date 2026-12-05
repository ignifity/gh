"""A budget for the month, with three messages to a person (infra/20-budget.bicep; step 21 of
infra/deploy.md). The plan of 1 November 2026 asks for a budget alert at 50 dollars
(docs/plan.md, section 9), and until 15 November no template set one.

What these tests hold is small: the amount is the one of the plan, the budget is for a month
and for the whole subscription, a person is told three times, the address stands in no file,
and the step of the operator names what the template takes. And one thing the step must not
promise: a budget tells and stops nothing.

The compiler is `az bicep` in CI, where a missing one is a failure. On a machine without it
the tests that compile are skipped; set BICEP to the path of a Bicep CLI to run them.
"""
import json
import os
import re
import subprocess
import sys
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(Path(__file__).resolve().parent))

from test_retention_templates import compiler  # noqa: E402

TEMPLATE = ROOT / "infra" / "20-budget.bicep"
NOTES = ROOT / "infra" / "deploy.md"
PLAN = ROOT / "docs" / "plan.md"
NAME = "gatehouse-month"
# An address, wherever it stands: something, the sign, a name with a dot.
ADDRESS = re.compile(r"[A-Za-z0-9._%+-]+@[A-Za-z0-9-]+\.[A-Za-z0-9.-]+")
# The one address the step may name: the sender of the messages, which Microsoft Learn names.
SENDER = "azure-noreply@microsoft.com"


def step():
    """Step 21 of the notes for the operator, from its heading to the next one."""
    notes = NOTES.read_text(encoding="utf-8")
    start = notes.index("## 21. A budget for the month")
    return notes[start:notes.index("\n## ", start + 1)]


def default(text, name):
    found = re.search(rf"^param {name} \w+ = '?([^'\n]+)'?$", text, flags=re.MULTILINE)
    return None if found is None else found.group(1)


class Written(unittest.TestCase):
    def setUp(self):
        self.text = TEMPLATE.read_text(encoding="utf-8")

    def test_the_amount_is_the_one_the_plan_names(self):
        self.assertIn("budget alert at 50 dollars", PLAN.read_text(encoding="utf-8"))
        self.assertEqual("50", default(self.text, "amount"))
        self.assertEqual(NAME, default(self.text, "budgetName"))

    def test_the_address_and_the_start_have_no_value_in_the_file(self):
        # Each is given at the deploy: the address because it is in no file, and the start
        # because it is the month the budget is made in.
        self.assertRegex(self.text, r"(?m)^param contactEmail string$")
        self.assertRegex(self.text, r"(?m)^param startDate string$")
        self.assertEqual([], ADDRESS.findall(self.text))

    def test_the_step_names_no_address_but_the_sender_of_the_messages(self):
        self.assertEqual([SENDER], ADDRESS.findall(step()))
        self.assertEqual(2, step().count("contactEmail=<your address>"))

    def test_the_step_runs_what_the_template_takes(self):
        text = step()
        lines = [line for line in text.splitlines() if line.startswith("az deployment sub ")]
        self.assertEqual(["what-if", "create"], [line.split()[3] for line in lines])
        for line in lines:
            # On the subscription, with the two values that have none in the file, and with
            # the start worked out as the first day of the month.
            self.assertIn("--template-file gatehouse-20-budget.json", line)
            self.assertIn("-p startDate=$START contactEmail=<your address>", line)
            # What is given by name at the deploy is a parameter of the template.
            self.assertEqual(["startDate", "contactEmail"], re.findall(r"(\w+)=", line.split(" -p ", 1)[1].split(" --query", 1)[0]))
        self.assertIn("START=$(date -u +%Y-%m-01T00:00:00Z)", text)
        self.assertIn("add `amount=<number>`", text)
        for name in ("startDate", "contactEmail", "amount"):
            self.assertRegex(self.text, rf"(?m)^param {name} ")

    def test_the_step_reads_the_budget_back_by_the_name_and_the_version_of_the_template(self):
        text = step()
        version = re.search(r"'Microsoft\.Consumption/budgets@([0-9-]+)'", self.text).group(1)
        self.assertIn(
            f'az rest --method get --url "/subscriptions/{{subscriptionId}}/providers/Microsoft.Consumption/budgets/{NAME}?api-version={version}"',
            text)
        self.assertIn(f"the budget `{NAME}`", text)
        # The step says what the last line prints, and the template has that many messages.
        self.assertIn("and 3 messages", text)
        self.assertEqual(3, len(re.findall(r"(?m)^      \w+: \{$", self.text)))

    def test_the_step_says_that_a_budget_stops_nothing_and_that_a_message_is_late(self):
        text = step()
        self.assertIn("A budget tells. It stops nothing", text)
        self.assertIn("A message is late", text)
        self.assertIn("A budget tells. It stops nothing", self.text)

    def test_the_file_and_the_step_name_each_other(self):
        self.assertIn("Step 21 of infra/deploy.md", self.text)
        self.assertIn("(deploys infra/20-budget.bicep on the subscription)", step())


class Compiled(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        command = compiler()
        if command is None:
            if os.environ.get("CI"):
                raise AssertionError("CI has no Bicep compiler: neither az nor bicep is on the path.")
            raise unittest.SkipTest("no Bicep compiler here: set BICEP to the path of a Bicep CLI")
        built = subprocess.run(command(TEMPLATE), capture_output=True, text=True, timeout=300)
        if built.returncode != 0:
            raise AssertionError(f"20-budget.bicep does not build: {built.stderr[-600:]}")
        cls.warnings = built.stderr
        cls.template = json.loads(built.stdout)

    def test_it_compiles_without_a_warning(self):
        self.assertEqual("", self.warnings.strip())

    def test_the_amount_it_gives_back_is_the_amount_asked(self):
        # Azure gives the amount of a budget back as 50.0. An output of type int that reads it from
        # the budget fails the deployment after the budget is made (step 21, 18 November 2026).
        self.assertEqual({"type": "int", "value": "[parameters('amount')]"}, self.template["outputs"]["amount"])

    def test_it_is_deployed_on_the_subscription_and_makes_a_budget_and_nothing_else(self):
        self.assertTrue(self.template["$schema"].endswith("/subscriptionDeploymentTemplate.json#"))
        self.assertEqual(["Microsoft.Consumption/budgets"], [resource["type"] for resource in self.template["resources"]])
        self.assertEqual("[parameters('budgetName')]", self.template["resources"][0]["name"])

    def test_the_budget_is_for_a_month_of_cost_and_for_everything_in_the_subscription(self):
        budget = self.template["resources"][0]["properties"]
        self.assertEqual(("Cost", "Monthly"), (budget["category"], budget["timeGrain"]))
        self.assertEqual("[parameters('amount')]", budget["amount"])
        self.assertEqual({"startDate": "[parameters('startDate')]"}, budget["timePeriod"])
        # No filter: nothing in the subscription is left out of the count.
        self.assertNotIn("filter", budget)
        self.assertEqual(50, self.template["parameters"]["amount"]["defaultValue"])
        self.assertEqual(1, self.template["parameters"]["amount"]["minValue"])

    def test_a_person_is_told_three_times_and_each_time_at_the_address_given(self):
        messages = self.template["resources"][0]["properties"]["notifications"]
        self.assertEqual(
            [("Actual", 80), ("Actual", 100), ("Forecasted", 100)],
            sorted((message["thresholdType"], message["threshold"]) for message in messages.values()))
        for message in messages.values():
            self.assertIs(True, message["enabled"])
            self.assertEqual("GreaterThan", message["operator"])
            self.assertEqual("[variables('told')]", message["contactEmails"])
            self.assertEqual({"enabled", "operator", "threshold", "thresholdType", "contactEmails"}, set(message))
        self.assertEqual(["[parameters('contactEmail')]"], self.template["variables"]["told"])
        # Azure takes five at most.
        self.assertLessEqual(len(messages), 5)

    def test_the_address_and_the_start_must_be_given(self):
        for name in ("contactEmail", "startDate"):
            self.assertNotIn("defaultValue", self.template["parameters"][name])
        self.assertEqual(["amount", "budgetName", "contactEmail", "startDate"], sorted(self.template["parameters"]))


if __name__ == "__main__":
    unittest.main()

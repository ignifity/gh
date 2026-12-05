"""A judge that processes in Canada on reserved capacity, for one test: the template that makes
one deployment on an account that is there already (infra/21-judge-in-canada-reserved.bicep;
step 22 of infra/deploy.md; essential outcome 3A, residency).

Reserved capacity is billed by the hour from the moment the deployment is made until it is
deleted. So what these tests hold is what must not go wrong in one sitting: the type is the
one that processes in the region, the template makes the deployment and nothing else, the
version of the model does not move, the step names the same deployment and the same judge as
the file, the step deletes what it made, and the key that says which judge serves is not
touched.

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
sys.path.insert(0, str(ROOT / "ops"))

import run_data_check  # noqa: E402
import run_evaluation  # noqa: E402
from test_retention_templates import compiler  # noqa: E402

TEMPLATE = ROOT / "infra" / "21-judge-in-canada-reserved.bicep"
STANDARD = ROOT / "infra" / "17-judge-in-canada.bicep"
NOTES = ROOT / "infra" / "deploy.md"
RULES = json.loads((ROOT / "rules" / "data-rules.json").read_text(encoding="utf-8"))
ACCOUNT, OTHER_ACCOUNT = "gatehouseaieast", "gatehouseai"
DEPLOYMENT, JUDGE = "gatehouse-judge-canada-reserved", "canada-gpt-5-2"
MODEL, VERSION, UNITS = "gpt-5.2", "2025-12-11", 50


def step():
    """Step 22 of the notes for the operator, from its heading to the next one."""
    notes = NOTES.read_text(encoding="utf-8")
    start = notes.index("## 22. A judge in Canada on reserved capacity")
    return notes[start:notes.index("\n## ", start + 1)]


def part(letter):
    """One part of the step, from its bold letter to the next bold letter or the end."""
    text = step()
    start = text.index(f"**{letter}. ")
    following = re.search(r"\n\*\*[A-Z]\. ", text[start + 1:])
    return text[start:] if following is None else text[start:start + 1 + following.start()]


def blocks(text):
    return "\n".join(re.findall(r"```bash\n(.*?)```", text, flags=re.DOTALL))


def default(text, name):
    found = re.search(rf"^param {name} \w+ = '?([^'\n]+)'?$", text, flags=re.MULTILINE)
    return None if found is None else found.group(1)


class Written(unittest.TestCase):
    def setUp(self):
        self.text = TEMPLATE.read_text(encoding="utf-8")

    def test_the_names_are_the_ones_the_step_uses(self):
        self.assertEqual(ACCOUNT, default(self.text, "accountName"))
        self.assertEqual(DEPLOYMENT, default(self.text, "deploymentName"))
        self.assertEqual((MODEL, VERSION), (default(self.text, "modelName"), default(self.text, "modelVersion")))
        self.assertEqual(str(UNITS), default(self.text, "capacity"))
        # Not the deployment of step 17, which stays beside it on the same account.
        self.assertNotEqual(DEPLOYMENT, default(STANDARD.read_text(encoding="utf-8"), "deploymentName"))

    def test_both_accounts_it_may_be_made_on_are_in_a_region_the_rules_allow(self):
        # The account of step 17 is in Canada East. The account the hub serves from is in Canada
        # Central, where the first resource group is. Both are regions the rules allow, and the
        # hub holds its role on both.
        self.assertEqual("canadaeast", default(STANDARD.read_text(encoding="utf-8"), "location"))
        group = (ROOT / "infra" / "01-resourcegroup.bicep").read_text(encoding="utf-8")
        self.assertIn("canadacentral", group)
        for region in ("canadaeast", "canadacentral"):
            self.assertIn(region, RULES["allowedRegions"])
        on_both = {entry["on"].rsplit("/", 1)[-1] for entry in RULES["access"]["roles"]
                   if entry["who"] == "gatehouseid" and entry["role"] == "Cognitive Services OpenAI User"}
        self.assertLessEqual({ACCOUNT, OTHER_ACCOUNT}, on_both)

    def test_it_makes_no_account_and_gives_no_role_and_holds_no_key(self):
        self.assertRegex(self.text, r"resource account 'Microsoft\.CognitiveServices/accounts@[0-9-]+' existing = \{")
        self.assertNotIn("roleAssignments", self.text)
        for word in ("listKeys", "key1", "apiKey", "connectionString", "principalId"):
            self.assertNotIn(word, self.text)

    def test_the_name_of_the_judge_is_a_name_a_request_and_the_hub_take(self):
        self.assertRegex(JUDGE, run_evaluation.JUDGE)
        # The hub lists the judges it knows by their names in order: the one of step 17 first.
        self.assertEqual(["canada-east-gpt-4o", JUDGE], sorted(["canada-east-gpt-4o", JUDGE]))
        self.assertIn(f'"Named for evaluation runs: canada-east-gpt-4o, {JUDGE}"', step())
        program = (ROOT / "src" / "Gatehouse.Hub" / "Program.cs").read_text(encoding="utf-8")
        self.assertIn("Named for evaluation runs: ", program)

    def test_the_step_names_the_judge_to_the_hub_with_the_three_keys_the_hub_reads(self):
        text = part("C")
        judges = (ROOT / "src" / "Gatehouse.Hub" / "Judges.cs").read_text(encoding="utf-8")
        self.assertIn('public const string Section = "Gatehouse:Agents:Assessment:Judges";', judges)
        self.assertIn(f'JUDGE="Gatehouse%3AAgents%3AAssessment%3AJudges%3A{JUDGE}"', text)
        for name in ("Endpoint", "Deployment", "Reasoning"):
            self.assertIn(f'section["{name}"]', judges)
            self.assertIn(f"az rest --method put --uri \"$CFG/$JUDGE%3A{name}?api-version=", text)
        self.assertIn(f'\'{{"properties":{{"value":"{DEPLOYMENT}"}}}}\'', text)
        # gpt-5.2 reasons, and the prompt that is pinned names how hard.
        self.assertIn('\'{"properties":{"value":"true"}}\'', text)
        self.assertIn("-n $ACCOUNT --query properties.endpoint", text)
        # The hub reads its settings when it starts: the keys are followed by a restart, as a command.
        self.assertRegex(text, r"(?m)^az rest --method put .*%3AReasoning\?api-version=.*\naz containerapp revision restart -g gatehousedev -n gatehouse-hub ")

    def test_the_key_that_says_which_judge_serves_is_in_no_command_of_the_step(self):
        commands = blocks(step())
        self.assertNotIn("Assessment%3AJudge\"", commands)
        self.assertNotRegex(commands, r"Assessment%3AJudge(?!s)")
        self.assertIn("The key that says which judge serves is not touched", step())

    def test_the_step_makes_the_deployment_from_the_compiled_file_on_the_account_it_names(self):
        text = part("B")
        lines = [line for line in blocks(text).splitlines() if line.startswith("az deployment group ")]
        self.assertEqual(["what-if", "create"], [line.split()[3] for line in lines])
        for line in lines:
            self.assertIn("-g gatehousedev -f gatehouse-21-judge-in-canada-reserved.json -p accountName=$ACCOUNT", line)
        self.assertIn(f"ACCOUNT={ACCOUNT}\n", blocks(text))
        self.assertIn(f"set `ACCOUNT={OTHER_ACCOUNT}`", text)
        self.assertIn("infra/21-judge-in-canada-reserved.bicep", text)
        # What the step says the list shows is what the template makes.
        for words in (f"the deployment `{DEPLOYMENT}`", f"the model `{MODEL}`", f"the version `{VERSION}`", "the type `ProvisionedManaged`",
                      f"the capacity {UNITS}"):
            self.assertIn(words, text)
        # Each value the step gives by name is a parameter of the template.
        for name in ("accountName", "capacity"):
            self.assertRegex(self.text, rf"(?m)^param {name} ")
        self.assertIn("add `capacity=100`", text)

    def test_the_step_deletes_the_deployment_it_made_and_says_that_the_billing_stops_there(self):
        text = part("E")
        self.assertIn("The billing stops here", text)
        self.assertIn(f"az cognitiveservices account deployment delete -g gatehousedev -n $ACCOUNT --deployment-name {DEPLOYMENT}\n", blocks(text))
        self.assertIn(f"az cognitiveservices account deployment delete -g gatehousedev -n {ACCOUNT} --deployment-name {DEPLOYMENT}", self.text)
        # The deletion is a part of the step itself, before the keys are taken away.
        whole = step()
        self.assertLess(whole.index("**B. Make the deployment"), whole.index("**E. Delete the deployment"))
        self.assertLess(whole.index("**E. Delete the deployment"), whole.index("**F. Later"))
        self.assertIn("Hourly billing begins the moment a provisioned deployment is created and stops when the deployment is deleted", whole)

    def test_the_step_takes_away_the_three_keys_it_set_and_no_other(self):
        set_keys = re.findall(r"az rest --method put --uri \"\$CFG/\$JUDGE%3A(\w+)\?", blocks(part("C")))
        gone = re.findall(r"az rest --method delete --uri \"\$CFG/\$JUDGE%3A(\w+)\?", blocks(part("F")))
        self.assertEqual(["Endpoint", "Deployment", "Reasoning"], set_keys)
        self.assertEqual(set_keys, gone)
        self.assertEqual(3, blocks(step()).count("--method delete"))

    def test_the_step_holds_no_id_and_no_address(self):
        notes = step()
        self.assertNotRegex(notes, r"[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}")
        self.assertNotRegex(notes, r"https://[a-z0-9-]+\.openai\.azure\.com")
        self.assertNotRegex(notes, r"[A-Za-z0-9._%+-]+@[A-Za-z0-9-]+\.[a-z]{2,}")
        self.assertIn("SUB=$(az account show --query id -o tsv)", notes)

    def test_the_file_and_the_step_name_each_other(self):
        self.assertIn("Step 22 of infra/deploy.md", self.text)
        self.assertIn("(deploys infra/21-judge-in-canada-reserved.bicep, and deletes it the same day)", step())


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
            raise AssertionError(f"21-judge-in-canada-reserved.bicep does not build: {built.stderr[-600:]}")
        cls.warnings = built.stderr
        cls.template = json.loads(built.stdout)

    def test_it_compiles_without_a_warning(self):
        self.assertEqual("", self.warnings.strip())

    def test_it_makes_one_deployment_and_nothing_else(self):
        self.assertEqual(["Microsoft.CognitiveServices/accounts/deployments"], [resource["type"] for resource in self.template["resources"]])
        self.assertEqual("[format('{0}/{1}', parameters('accountName'), parameters('deploymentName'))]", self.template["resources"][0]["name"])

    def test_the_deployment_is_of_the_type_that_processes_in_the_region(self):
        kind = self.template["resources"][0]["sku"]["name"]
        self.assertEqual("ProvisionedManaged", kind)
        # The daily check holds every deployment by its type: this one needs no line among the
        # deployments that may process outside, and must never be of a type that may.
        self.assertIn(kind, run_data_check.IN_THE_GEOGRAPHY)
        self.assertNotIn(kind, run_data_check.MAY_LEAVE)
        named = {(entry["account"], entry["deployment"]) for entry in RULES["processingOutside"]}
        self.assertNotIn((ACCOUNT, DEPLOYMENT), named)
        self.assertNotIn((OTHER_ACCOUNT, DEPLOYMENT), named)

    def test_the_capacity_is_units_of_reserved_capacity_and_never_under_the_least_the_model_takes(self):
        self.assertEqual("[parameters('capacity')]", self.template["resources"][0]["sku"]["capacity"])
        self.assertEqual(UNITS, self.template["parameters"]["capacity"]["defaultValue"])
        self.assertEqual(UNITS, self.template["parameters"]["capacity"]["minValue"])

    def test_the_version_of_the_model_does_not_move_by_itself(self):
        properties = self.template["resources"][0]["properties"]
        self.assertEqual("NoAutoUpgrade", properties["versionUpgradeOption"])
        self.assertEqual({"format": "OpenAI", "name": "[parameters('modelName')]", "version": "[parameters('modelVersion')]"}, properties["model"])
        self.assertEqual((MODEL, VERSION), (self.template["parameters"]["modelName"]["defaultValue"], self.template["parameters"]["modelVersion"]["defaultValue"]))

    def test_every_value_has_a_default_so_that_the_step_gives_only_what_it_changes(self):
        for name, parameter in self.template["parameters"].items():
            self.assertIn("defaultValue", parameter, name)
        self.assertEqual(["accountName", "capacity", "deploymentName", "modelName", "modelVersion"], sorted(self.template["parameters"]))


if __name__ == "__main__":
    unittest.main()

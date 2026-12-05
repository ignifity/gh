"""A judge that processes in Canada: the template that makes a model account in Canada East
with a Standard deployment, and the role of the hub on it (infra/17-judge-in-canada.bicep;
essential outcome 3A, residency; docs/spoke-design.md, decision 46).

Where a prompt is processed depends on the type of the deployment. So what this file holds is
small and exact: the type is Standard, the region is a region the rules of the organization
allow, no key opens the account, the version of the model does not move by itself, and the
one role is the one the hub holds on the account it serves with today. And the notes for the
operator name the same account, the same deployment and the same judge as the file and the
documents do, because a name that differs by a letter is a judge the hub does not know.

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

TEMPLATE = ROOT / "infra" / "17-judge-in-canada.bicep"
IDENTITY = ROOT / "infra" / "02-identity.bicep"
NOTES = ROOT / "infra" / "deploy.md"
RULES = json.loads((ROOT / "rules" / "data-rules.json").read_text(encoding="utf-8"))
# Built-in role: Cognitive Services OpenAI User. The identity file gives the hub the same role, by the same id, on the account it serves with.
OPENAI_USER = "5e0bd9bd-7b93-4f28-af87-19fc36ad61bd"
ACCOUNT, DEPLOYMENT, JUDGE = "gatehouseaieast", "gatehouse-judge-canada", "canada-east-gpt-4o"


def step():
    """Step 17 of the notes for the operator, from its heading to the next one."""
    notes = NOTES.read_text(encoding="utf-8")
    # The step ends where the next part of the page begins.
    start = notes.index("## 17. A judge that processes in Canada")
    return notes[start:notes.index("\n## ", start + 1)]


def default(text, name):
    found = re.search(rf"^param {name} \w+ = '?([^'\n]+)'?$", text, flags=re.MULTILINE)
    return None if found is None else found.group(1)


class Written(unittest.TestCase):
    def setUp(self):
        self.text = TEMPLATE.read_text(encoding="utf-8")

    def test_the_account_is_in_a_region_the_rules_allow_and_not_where_the_hub_serves_today(self):
        region = default(self.text, "location")
        self.assertEqual("canadaeast", region)
        self.assertIn(region, RULES["allowedRegions"])

    def test_the_rules_name_the_account_and_the_one_role_on_it(self):
        # Since 14 November 2026 the account is live. The rules name from where it takes calls
        # and who holds a role on it: the hub, and nobody else. The door holds none.
        network = [entry for entry in RULES["networkAllowed"] if entry["name"] == ACCOUNT]
        self.assertEqual([("Microsoft.CognitiveServices/accounts", "calls from any address")], [(e["type"], e["what"]) for e in network])
        on_it = [entry for entry in RULES["access"]["roles"] if entry["on"].endswith("/" + ACCOUNT)]
        self.assertEqual([("gatehouseid", "Cognitive Services OpenAI User")], [(e["who"], e["role"]) for e in on_it])
        self.assertIn("infra/17-judge-in-canada.bicep", on_it[0]["why"])
        # No key opens the account, so no rule allows one.
        self.assertNotIn(ACCOUNT, [entry["name"] for entry in RULES["keysAllowed"]])

    def test_the_names_are_the_ones_the_notes_and_the_documents_use(self):
        self.assertEqual(ACCOUNT, default(self.text, "accountName"))
        self.assertEqual(DEPLOYMENT, default(self.text, "deploymentName"))
        self.assertEqual(("gpt-4o", "2024-11-20"), (default(self.text, "modelName"), default(self.text, "modelVersion")))

    def test_the_role_is_the_one_the_hub_holds_on_the_account_it_serves_with(self):
        self.assertIn(f"var cognitiveServicesOpenAIUser = '{OPENAI_USER}'", IDENTITY.read_text(encoding="utf-8"))
        self.assertIn(f"var cognitiveServicesOpenAIUser = '{OPENAI_USER}'", self.text)

    def test_the_file_makes_no_role_but_that_one_and_reads_no_key(self):
        self.assertEqual(1, self.text.count("Microsoft.Authorization/roleAssignments@"))
        self.assertEqual(["cognitiveServicesOpenAIUser"], re.findall(r"roleDefinitions', (\w+)\)", self.text))
        for word in ("listKeys", "key1", "apiKey", "connectionString"):
            self.assertNotIn(word, self.text)

    def test_the_name_of_the_judge_is_a_name_a_request_and_the_hub_take(self):
        self.assertRegex(JUDGE, run_evaluation.JUDGE)
        core = (ROOT / "src" / "Gatehouse.Core" / "GatehouseEvent.cs").read_text(encoding="utf-8")
        self.assertIn("IsJudgeName", core)

    def test_the_notes_name_the_judge_to_the_hub_with_the_three_keys_the_hub_reads(self):
        notes = step()
        judges = (ROOT / "src" / "Gatehouse.Hub" / "Judges.cs").read_text(encoding="utf-8")
        self.assertIn('public const string Section = "Gatehouse:Agents:Assessment:Judges";', judges)
        self.assertIn('public const string ServingKey = "Gatehouse:Agents:Assessment:Judge";', judges)
        self.assertIn("infra/17-judge-in-canada.bicep", notes)
        self.assertIn(f'JUDGE="Gatehouse%3AAgents%3AAssessment%3AJudges%3A{JUDGE}"', notes)
        for part in ("Endpoint", "Deployment", "Reasoning"):
            self.assertIn(f'section["{part}"]', judges)
            self.assertIn(f"$JUDGE%3A{part}?api-version=", notes)
        self.assertIn(f'\'{{"properties":{{"value":"{DEPLOYMENT}"}}}}\'', notes)
        self.assertIn('\'{"properties":{"value":"false"}}\'', notes)       # gpt-4o takes no reasoning effort
        self.assertIn(f"-n {ACCOUNT} --query properties.endpoint", notes)
        # The hub reads its settings when it starts: the keys are followed by a restart, as a command and not as a word.
        self.assertRegex(notes, r"(?m)^az rest --method put .*%3AReasoning\?api-version=.*\naz containerapp revision restart -g gatehousedev -n gatehouse-hub ")
        self.assertIn("`Gatehouse:Agents:Assessment:Judge`", notes)

    def test_the_notes_hold_no_id_and_no_address_of_the_subscription(self):
        notes = step()
        self.assertNotRegex(notes, r"[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}")
        self.assertNotRegex(notes, r"https://[a-z0-9-]+\.openai\.azure\.com")
        self.assertIn("SUB=$(az account show --query id -o tsv)", notes)

    def test_the_documents_name_the_same_judge(self):
        for path in ("docs/evaluation.md", "docs/spoke-design.md", "docs/data-control-design.md"):
            text = (ROOT / path).read_text(encoding="utf-8")
            self.assertIn("17-judge-in-canada.bicep" if path != "docs/evaluation.md" else JUDGE, text, path)
        self.assertIn(f'"judge": "{JUDGE}"', (ROOT / "docs" / "evaluation.md").read_text(encoding="utf-8"))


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
            raise AssertionError(f"17-judge-in-canada.bicep does not build: {built.stderr[-600:]}")
        cls.warnings = built.stderr
        cls.template = json.loads(built.stdout)
        cls.resources = {resource["type"]: resource for resource in cls.template["resources"]}

    def test_it_compiles_without_a_warning(self):
        self.assertEqual("", self.warnings.strip())

    def test_it_makes_an_account_a_deployment_and_a_role_and_nothing_else(self):
        self.assertEqual(
            ["Microsoft.Authorization/roleAssignments", "Microsoft.CognitiveServices/accounts", "Microsoft.CognitiveServices/accounts/deployments"],
            sorted(self.resources))
        self.assertEqual(3, len(self.template["resources"]))

    def test_no_key_opens_the_account(self):
        account = self.resources["Microsoft.CognitiveServices/accounts"]
        self.assertEqual("OpenAI", account["kind"])
        self.assertIs(True, account["properties"]["disableLocalAuth"])
        self.assertEqual("[parameters('accountName')]", account["properties"]["customSubDomainName"])

    def test_the_deployment_is_of_the_type_that_processes_in_the_region(self):
        deployment = self.resources["Microsoft.CognitiveServices/accounts/deployments"]
        kind = deployment["sku"]["name"]
        self.assertEqual("Standard", kind)
        # The daily check holds every deployment by its type: this one needs no line among the
        # deployments that may process outside, and must never be of a type that may.
        self.assertIn(kind, run_data_check.IN_THE_GEOGRAPHY)
        self.assertNotIn(kind, run_data_check.MAY_LEAVE)
        self.assertNotIn((ACCOUNT, DEPLOYMENT), {(entry["account"], entry["deployment"]) for entry in RULES["processingOutside"]})

    def test_the_version_of_the_model_does_not_move_by_itself(self):
        properties = self.resources["Microsoft.CognitiveServices/accounts/deployments"]["properties"]
        self.assertEqual("NoAutoUpgrade", properties["versionUpgradeOption"])
        self.assertEqual({"format": "OpenAI", "name": "[parameters('modelName')]", "version": "[parameters('modelVersion')]"}, properties["model"])

    def test_the_role_goes_to_the_identity_the_operator_names_on_the_account_alone(self):
        role = self.resources["Microsoft.Authorization/roleAssignments"]
        self.assertEqual("ServicePrincipal", role["properties"]["principalType"])
        self.assertEqual("[parameters('identityPrincipalId')]", role["properties"]["principalId"])
        self.assertIn("Microsoft.CognitiveServices/accounts", role["scope"])
        self.assertNotIn("defaultValue", self.template["parameters"]["identityPrincipalId"])


if __name__ == "__main__":
    unittest.main()

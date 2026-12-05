"""The app settings the template of the Intake gives it (infra/09-intake.bicep), held against
what the code reads and against what the owner read from the live Function app.

Found on 12 November 2026: Application Insights takes no key alone, the Intake had its
connection string and no setting to sign in, and in the first 14 days of the prototype no
line of the Intake arrived. An app that sends to Application Insights must sign in to it.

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

INTAKE = ROOT / "infra" / "09-intake.bicep"
SIGN_IN = "APPLICATIONINSIGHTS_AUTHENTICATION_STRING"
CONNECTION = "APPLICATIONINSIGHTS_CONNECTION_STRING"
# The names of the settings of the live Function app, read by the owner in Cloud Shell on
# 12 November 2026 with `az functionapp config appsettings list --query "[].name"`, after he
# had set the sign in by hand: fifteen names, in the order the app gave them. On 14 November
# 2026 he read them again, before and after the app was moved to its own identity: the same
# fifteen both times.
LIVE_ON_12_NOVEMBER = (
    "AzureWebJobsStorage__accountName", "AzureWebJobsStorage__credential", "AzureWebJobsStorage__clientId",
    CONNECTION, "APPCONFIG_ENDPOINT", "EVENTGRID_TOPIC_ENDPOINT", "COSMOS_ENDPOINT", "AZURE_CLIENT_ID",
    "INDEXER_PG_HOST", "INDEXER_PG_USER", "INDEXER_OPENAI_ENDPOINT", "INDEXER_EMBED_DEPLOYMENT", "INDEXER_BLOB_ENDPOINT",
    SIGN_IN, "SERVICEHOOK_HEADER_VALUE")
# The five settings of the standards indexer. Four are as the owner read them from the live
# app on 12 November 2026. The fifth, the role of the database, was gatehouseid on that day.
# On 14 November 2026 the app was moved to its own identity, and the file gives the name of
# that identity since. Nobody read the value back: the dry run of the indexer of that day
# signed in to the database, which a role that is not the one of the token cannot do
# (docs/decisions.md). They are names and addresses of resources the templates name, and no secret
# (infra/13-indexer-roles.bicep has held the same five since 4 November).
LIVE_INDEXER = {
    "INDEXER_PG_HOST": "gatehousepg.postgres.database.azure.com",
    "INDEXER_PG_USER": "gatehouseintakeid",
    "INDEXER_OPENAI_ENDPOINT": "https://gatehouseai.openai.azure.com",
    "INDEXER_EMBED_DEPLOYMENT": "text-embedding-3-small",
    "INDEXER_BLOB_ENDPOINT": "https://gatehousest.blob.core.windows.net",
}
# What the public cloud of Azure adds to a name: the host of a PostgreSQL flexible server and
# the storage suffix that environment() gives there.
POSTGRES_HOSTS, STORAGE_SUFFIX = ".postgres.database.azure.com", "core.windows.net"


def names_in(text):
    """The names of the app settings a Bicep file gives, in their order."""
    return re.findall(r"\{ name: '([A-Za-z_]+)', value: ", text)


def quoted_names(path, start):
    """The words in quotation marks of one list of a C# file: from the line that starts it to the first line that ends a list."""
    text = (ROOT / path).read_text(encoding="utf-8")
    listed = text[text.index(start):]
    return re.findall(r'"([A-Z_]+)"', listed[:listed.index("];") if "];" in listed else len(listed)])


class Written(unittest.TestCase):
    def test_an_app_that_sends_to_application_insights_signs_in_to_it(self):
        # Application Insights refuses a line that comes with the connection string alone.
        monitoring = (ROOT / "infra" / "03-monitoring.bicep").read_text(encoding="utf-8")
        self.assertEqual(1, monitoring.count("    DisableLocalAuth: true"))
        senders = [file.name for file in sorted((ROOT / "infra").glob("*.bicep")) if f"name: '{CONNECTION}'" in file.read_text(encoding="utf-8")]
        self.assertEqual(["09-intake.bicep"], senders)
        for name in senders:
            text = (ROOT / "infra" / name).read_text(encoding="utf-8")
            self.assertEqual(
                1, text.count("{ name: '" + SIGN_IN + "', value: 'Authorization=AAD;ClientId=${identity.properties.clientId}' }"), name)
            # The identity that signs in is the one the app runs as.
            self.assertEqual(1, text.count("{ name: 'AZURE_CLIENT_ID', value: identity.properties.clientId }"), name)

    def test_no_setting_is_given_twice(self):
        names = names_in(INTAKE.read_text(encoding="utf-8"))
        self.assertEqual(len(names), len(set(names)), names)
        self.assertEqual(15, len(names))

    def test_the_template_names_every_setting_the_intake_cannot_start_without(self):
        required = quoted_names("src/Gatehouse.Intake/IntakeSettings.cs", "RequiredNames =")
        self.assertEqual(
            ["APPCONFIG_ENDPOINT", "EVENTGRID_TOPIC_ENDPOINT", "COSMOS_ENDPOINT", "SERVICEHOOK_HEADER_VALUE", "AZURE_CLIENT_ID"], required)
        self.assertEqual([], sorted(set(required) - set(names_in(INTAKE.read_text(encoding="utf-8")))))

    def test_the_template_names_what_is_live_and_nothing_else(self):
        # A deploy of the file sets the list of settings as a whole. On 12 November the live app
        # had five settings the file did not give, the ones of the standards indexer, set by hand
        # on 4 November: a deploy would have taken them away, and the indexer would have stopped.
        # The file names them since the owner read their values.
        named = names_in(INTAKE.read_text(encoding="utf-8"))
        self.assertEqual(15, len(LIVE_ON_12_NOVEMBER))
        self.assertEqual(sorted(LIVE_ON_12_NOVEMBER), sorted(named))

    def test_the_template_names_every_setting_the_indexer_reads(self):
        # The door of the indexer and the daily timer read them through one place (IndexerRun).
        reads = quoted_names("src/Gatehouse.Intake/Indexing/IndexerRun.cs", "SettingNames =")
        for caller in ("IndexStandardsFunction.cs", "DailyWatchFunction.cs"):
            source = (ROOT / "src" / "Gatehouse.Intake" / "Indexing" / caller).read_text(encoding="utf-8")
            self.assertIn("IndexerRun.ReadSettings()", source, caller)
            self.assertNotIn("Environment.GetEnvironmentVariable", source, caller)
        self.assertEqual(sorted(LIVE_INDEXER), sorted(reads))
        self.assertEqual([], sorted(set(reads) - set(names_in(INTAKE.read_text(encoding="utf-8")))))
        # The step that gives the indexer its role no longer tells a person to set them by hand.
        roles = (ROOT / "infra" / "13-indexer-roles.bicep").read_text(encoding="utf-8")
        self.assertNotIn("appsettings set", roles)
        self.assertIn("infra/09-intake.bicep", roles)

    def test_the_deploy_notes_say_that_a_setting_set_by_hand_goes_into_the_file_first(self):
        notes = (ROOT / "infra" / "deploy.md").read_text(encoding="utf-8")
        self.assertNotIn("Do not deploy `infra/09-intake.bicep` over the live Function app", notes)
        self.assertIn("A setting that is set by hand and that the file does not name is gone after the next deploy of the file", notes)
        # No line of the notes sets a setting of the indexer by hand any more.
        self.assertEqual([], [line for line in notes.splitlines() if "appsettings set" in line and "INDEXER_" in line])


class Compiled(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        command = compiler()
        if command is None:
            if os.environ.get("CI"):
                raise AssertionError("CI has no Bicep compiler: neither az nor bicep is on the path.")
            raise unittest.SkipTest("no Bicep compiler here: set BICEP to the path of a Bicep CLI")
        done = subprocess.run(command(INTAKE), capture_output=True, text=True, timeout=300)
        if done.returncode != 0:
            raise AssertionError(f"09-intake.bicep does not build: {done.stderr[-600:]}")
        sites = [one for one in json.loads(done.stdout)["resources"] if one["type"] == "Microsoft.Web/sites"]
        if len(sites) != 1:
            raise AssertionError(f"{len(sites)} Function apps in the template")
        cls.settings = {one["name"]: one["value"] for one in sites[0]["properties"]["siteConfig"]["appSettings"]}
        cls.defaults = {name: one.get("defaultValue") for name, one in json.loads(done.stdout)["parameters"].items()}

    def test_the_compiler_gives_the_settings_the_file_names(self):
        self.assertEqual(sorted(names_in(INTAKE.read_text(encoding="utf-8"))), sorted(self.settings))

    def test_the_sign_in_names_the_identity_the_app_runs_as(self):
        runs_as = self.settings["AZURE_CLIENT_ID"]
        self.assertTrue(runs_as.startswith("[reference(resourceId('Microsoft.ManagedIdentity/userAssignedIdentities', parameters('identityName'))"), runs_as)
        self.assertTrue(runs_as.endswith(".clientId]"), runs_as)
        self.assertEqual("[format('Authorization=AAD;ClientId={0}', " + runs_as[1:-1] + ")]", self.settings[SIGN_IN])
        # The connection string is still there: Microsoft Learn says the sign in comes beside it.
        self.assertIn("Microsoft.Insights/components", self.settings[CONNECTION])

    def test_a_deploy_gives_the_indexer_the_values_that_are_live(self):
        # Each of the five is worked out from the name of a resource, so the default names of
        # the file give the values the owner read. A deploy changes none of them.
        live, given = LIVE_INDEXER, self.settings
        self.assertEqual("gatehousepg", self.defaults["postgresServerName"])
        self.assertEqual(
            "[reference(resourceId('Microsoft.DBforPostgreSQL/flexibleServers', parameters('postgresServerName')), '2024-08-01')"
            ".fullyQualifiedDomainName]", given["INDEXER_PG_HOST"])
        self.assertEqual(live["INDEXER_PG_HOST"], self.defaults["postgresServerName"] + POSTGRES_HOSTS)

        self.assertEqual("[parameters('identityName')]", given["INDEXER_PG_USER"])
        self.assertEqual(live["INDEXER_PG_USER"], self.defaults["identityName"])

        self.assertEqual("[format('https://{0}.openai.azure.com', parameters('aiAccountName'))]", given["INDEXER_OPENAI_ENDPOINT"])
        self.assertEqual(live["INDEXER_OPENAI_ENDPOINT"], "https://{0}.openai.azure.com".format(self.defaults["aiAccountName"]))

        self.assertEqual("[parameters('embeddingDeploymentName')]", given["INDEXER_EMBED_DEPLOYMENT"])
        self.assertEqual(live["INDEXER_EMBED_DEPLOYMENT"], self.defaults["embeddingDeploymentName"])

        self.assertEqual(
            "[format('https://{0}.blob.{1}', parameters('storageAccountName'), environment().suffixes.storage)]", given["INDEXER_BLOB_ENDPOINT"])
        self.assertEqual(live["INDEXER_BLOB_ENDPOINT"], "https://{0}.blob.{1}".format(self.defaults["storageAccountName"], STORAGE_SUFFIX))

    def test_the_embedding_deployment_is_one_the_data_rules_name(self):
        # The indexer calls a model deployment that may process outside Canada. The rules of the
        # organization name each such deployment with its reason, and this is one of them.
        rules = json.loads((ROOT / "rules" / "data-rules.json").read_text(encoding="utf-8"))
        named = [(one["account"], one["deployment"]) for one in rules["processingOutside"]]
        self.assertIn((self.defaults["aiAccountName"], self.defaults["embeddingDeploymentName"]), named)


if __name__ == "__main__":
    unittest.main()

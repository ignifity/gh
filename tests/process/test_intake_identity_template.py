"""An identity of its own for the Intake, the door that faces the internet: the template that
makes it with its roles (infra/18-intake-identity.bicep), the one role in the resource group
of the evidence (infra/19-intake-reads-evidence.bicep), and the steps of the operator
(infra/deploy.md, step 18). Essential outcome 3, access; docs/data-control-design.md,
decision 17.

What matters here is what the door gets and what it does not. So these tests hold the list:
six roles of Azure and three data roles of Cosmos, each with the id the file that gave it to
the identity of the hub uses, each on one resource, and none that writes a run record, adds
to the timeline or takes work from a queue. They hold the role in the database of the
standards against the statements the indexer runs. And they hold the order of the steps:
the roles first, the move of the app after, and the way back beside it.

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

INFRA = ROOT / "infra"
TEMPLATE = INFRA / "18-intake-identity.bicep"
EVIDENCE = INFRA / "19-intake-reads-evidence.bicep"
INTAKE = INFRA / "09-intake.bicep"
COSMOS = INFRA / "06-cosmos.bicep"
NOTES = INFRA / "deploy.md"
RULES = ROOT / "rules" / "data-rules.json"
ADAPTER = ROOT / "src" / "Gatehouse.Intake" / "Indexing" / "IndexerAdapters.cs"
DOOR, HUB = "gatehouseintakeid", "gatehouseid"

# Each role of Azure the door gets: the name of the variable, the id, the file that gives the
# same role to the identity of the hub, and the kind of resource it is on.
ROLES = {
    "appConfigDataReader": ("516239f1-63e1-4d78-a4de-a74fb236a071", "05-appconfig.bicep", "Microsoft.AppConfiguration/configurationStores"),
    "eventGridDataSender": ("d5a91429-5739-47e2-a06b-3470a27159e7", "07-messaging.bicep", "Microsoft.EventGrid/topics"),
    "keyVaultSecretsUser": ("4633458b-17de-408a-b874-0445c86b69e6", "04-keyvault.bicep", "Microsoft.KeyVault/vaults"),
    "storageBlobDataOwner": ("b7e6dc6d-f1e8-4753-8033-0f276bb0955b", "09-intake.bicep", "Microsoft.Storage/storageAccounts"),
    "monitoringMetricsPublisher": ("3913510d-42f4-4e42-8a64-420c390055eb", "03-monitoring.bicep", "Microsoft.Insights/components"),
    "cognitiveServicesOpenAIUser": ("5e0bd9bd-7b93-4f28-af87-19fc36ad61bd", "02-identity.bicep", "Microsoft.CognitiveServices/accounts"),
}
READER, CONTRIBUTOR = "00000000-0000-0000-0000-000000000001", "00000000-0000-0000-0000-000000000002"
BLOB_READER = "2a2b9908-6ea1-4ae2-8e65-a410df84e7d1"
# What the identity of the hub holds and the door must not: by the words a file would need.
NOT_FOR_THE_DOOR = ("serviceBus", "ServiceBus", "acrPull", "ContainerRegistry", "timeline", "traceability", "cognitiveServicesUser",
                    "storageBlobDataContributor", "gatehouseaieast", "DBforPostgreSQL", "Owner'", "Contributor'")
SETTINGS = 15


def step():
    """Step 18 of the notes for the operator, from its heading to the next one."""
    notes = NOTES.read_text(encoding="utf-8")
    # The step ends where the next part of the page begins: a step that was added after it, or the part on retention.
    start = notes.index("## 18. An identity of its own for the door")
    return notes[start:notes.index("\n## ", start + 1)]


def blocks(text):
    return re.findall(r"```bash\n(.*?)```", text, flags=re.DOTALL)


def default(text, name):
    found = re.search(rf"^param {name} \w+ = '?([^'\n]+)'?$", text, flags=re.MULTILINE)
    return None if found is None else found.group(1)


def code_of(text):
    """A Bicep file without its comments: what it does, and not what it says."""
    return "\n".join(line.split(" //")[0] for line in text.splitlines() if not line.lstrip().startswith("//"))


def statements():
    """What the indexer does to each table of the standards, read from the statements of its
    adapter, one statement at a time: the verbs a role of the database must hold for it."""
    text = ADAPTER.read_text(encoding="utf-8")
    written = re.findall(r'"""(.*?)"""', text, flags=re.DOTALL)
    written += re.findall(r'"((?:INSERT|UPDATE|SELECT|DELETE|TRUNCATE)\b[^"]*)"', re.sub(r'""".*?"""', "", text, flags=re.DOTALL))
    needs = {}
    for statement in written:
        into = re.findall(r"INSERT INTO (\w+)", statement)
        for table in into:
            needs.setdefault(table, set()).add("INSERT")
            # A row that is there is left or changed in place. PostgreSQL asks the right to read
            # for every form of ON CONFLICT, and the right to change for DO UPDATE (PostgreSQL 16
            # documentation, INSERT, read 13 November 2026).
            if "ON CONFLICT" in statement:
                needs[table].add("SELECT")
            if "DO UPDATE" in statement:
                needs[table].add("UPDATE")
        for table in re.findall(r"UPDATE (\w+) SET", statement):
            needs.setdefault(table, set()).add("UPDATE")
        for table in re.findall(r"\bFROM (\w+)\b", statement):
            if table != "pg_attribute":
                needs.setdefault(table, set()).add("SELECT")
        for found in re.findall(r"DELETE FROM (\w+)|TRUNCATE (?:TABLE )?(\w+)", statement):
            needs.setdefault(found[0] or found[1], set()).add("DELETE")
    return needs


def grants(text):
    given = {}
    for verbs, tables in re.findall(r"GRANT ([A-Z, ]+) ON ([a-z_, ]+) TO \"gatehouseintakeid\";", text):
        for table in (name.strip() for name in tables.split(",")):
            given.setdefault(table, set()).update(verb.strip() for verb in verbs.split(","))
    return given


class Written(unittest.TestCase):
    def setUp(self):
        self.text = TEMPLATE.read_text(encoding="utf-8")
        self.code = code_of(self.text)

    def test_the_identity_is_a_new_one_and_not_the_one_of_the_hub(self):
        self.assertEqual(DOOR, default(self.text, "identityName"))
        self.assertEqual(HUB, default((INFRA / "02-identity.bicep").read_text(encoding="utf-8"), "identityName"))
        self.assertEqual(1, self.code.count("'Microsoft.ManagedIdentity/userAssignedIdentities@"))
        self.assertNotIn("userAssignedIdentities@2023-01-31' existing", self.code)

    def test_each_role_has_the_id_the_file_that_gave_it_to_the_hub_uses(self):
        for name, (guid, file, _) in ROLES.items():
            line = f"var {name} = '{guid}'"
            self.assertIn(line, self.code, name)
            self.assertIn(line, (INFRA / file).read_text(encoding="utf-8"), f"{file} does not use this id for {name}")

    def test_the_file_gives_these_six_roles_of_azure_and_no_other(self):
        self.assertEqual(sorted(ROLES), sorted(re.findall(r"roleDefinitions', (\w+)\)", self.code)))
        self.assertEqual(6, self.code.count("'Microsoft.Authorization/roleAssignments@"))
        self.assertEqual(sorted(ROLES), sorted(re.findall(r"^var (\w+) = '[0-9a-f]{8}-(?!0000)", self.code, flags=re.MULTILINE)))

    def test_the_file_gives_three_data_roles_of_cosmos_and_the_runs_are_read_only(self):
        self.assertEqual(3, self.code.count("/sqlRoleAssignments@"))
        self.assertIn(f"var cosmosDataReader = '{READER}'", self.code)
        self.assertIn(f"var cosmosDataContributor = '{CONTRIBUTOR}'", self.code)
        self.assertIn(f"var cosmosDataContributor = '{CONTRIBUTOR}'", COSMOS.read_text(encoding="utf-8"))
        self.assertIn("var runsScope = '${cosmos.id}/dbs/${cosmosDatabaseName}/colls/runs'", self.code)
        self.assertIn("var deliveriesScope = '${cosmos.id}/dbs/${cosmosDatabaseName}/colls/deliveries'", self.code)
        # The reader is on the runs, the contributor on the deliveries, and never the other way.
        self.assertRegex(self.code, r"(?s)name: guid\(runsScope, identity\.id, cosmosDataReader\).*?roleDefinitionId: '\$\{cosmos\.id\}/sqlRoleDefinitions/\$\{cosmosDataReader\}'.*?scope: runsScope")
        self.assertRegex(self.code, r"(?s)name: guid\(deliveriesScope, identity\.id, cosmosDataContributor\).*?sqlRoleDefinitions/\$\{cosmosDataContributor\}'.*?scope: deliveriesScope")
        self.assertEqual(1, self.code.count("sqlRoleDefinitions/${cosmosDataContributor}"))
        self.assertEqual(1, self.code.count("sqlRoleDefinitions/${cosmosDataReader}"))

    def test_the_metadata_role_is_the_one_the_cosmos_file_defines(self):
        name = "name: guid({account}.id, 'Gatehouse metadata reader')"
        self.assertIn(name.format(account="account"), COSMOS.read_text(encoding="utf-8"))
        self.assertIn(name.format(account="cosmos"), self.code)
        self.assertRegex(self.code, r"sqlRoleDefinitions@2024-05-15' existing = \{\s+parent: cosmos\s+name: guid\(cosmos\.id, 'Gatehouse metadata reader'\)")

    def test_the_door_gets_nothing_that_only_the_hub_may_do(self):
        for word in NOT_FOR_THE_DOOR:
            self.assertNotIn(word, self.code.replace("storageBlobDataOwner", "").replace("cosmosDataContributor", ""), word)

    def test_the_host_storage_role_has_the_name_the_file_of_the_intake_gives_it(self):
        name = "name: guid(storage.id, identity.id, storageBlobDataOwner)"
        self.assertIn(name, INTAKE.read_text(encoding="utf-8"))
        self.assertIn(name, self.code)

    def test_the_file_changes_nothing_that_runs_and_reads_no_key(self):
        made = re.findall(r"^resource \w+ '([^@']+)@[^']+' = ", self.code, flags=re.MULTILINE)
        self.assertEqual({"Microsoft.ManagedIdentity/userAssignedIdentities", "Microsoft.Authorization/roleAssignments",
                          "Microsoft.DocumentDB/databaseAccounts/sqlRoleAssignments"}, set(made))
        for word in ("listKeys", "key1", "apiKey", "connectionString", "Microsoft.Web/sites"):
            self.assertNotIn(word, self.code)

    def test_no_id_of_the_identity_is_given_out(self):
        self.assertEqual(["identityName"], re.findall(r"^output (\w+) ", self.code, flags=re.MULTILINE))

    def test_the_file_of_the_intake_moves_to_an_identity_by_its_name_and_names_the_door_since_the_move(self):
        # Until 14 November 2026 the file named the identity of the hub. The app was moved on that
        # day and read back, so a deploy of the file without a parameter must keep it where it is.
        intake = INTAKE.read_text(encoding="utf-8")
        self.assertEqual(DOOR, default(intake, "identityName"))
        self.assertIn(f"// holds what the door used: -p identityName={HUB}.", intake)
        # Everything the app signs in with follows the one parameter.
        for line in ("'${identity.id}': {}", "keyVaultReferenceIdentity: identity.id", "userAssignedIdentityResourceId: identity.id",
                     "{ name: 'AzureWebJobsStorage__clientId', value: identity.properties.clientId }",
                     "{ name: 'AZURE_CLIENT_ID', value: identity.properties.clientId }", "{ name: 'INDEXER_PG_USER', value: identityName }",
                     "'Authorization=AAD;ClientId=${identity.properties.clientId}'"):
            self.assertIn(line, intake, line)
        self.assertEqual(SETTINGS, len(re.findall(r"^\s+\{ name: '[A-Za-z_]+', value: ", intake, flags=re.MULTILINE)))


class TheEvidenceRole(unittest.TestCase):
    def setUp(self):
        self.text = EVIDENCE.read_text(encoding="utf-8")
        self.code = code_of(self.text)

    def test_it_is_one_role_that_reads_on_the_one_container(self):
        self.assertEqual(1, self.code.count("'Microsoft.Authorization/roleAssignments@"))
        self.assertIn(f"var storageBlobDataReader = '{BLOB_READER}'", self.code)
        self.assertIn(f"var storageBlobDataReader = '{BLOB_READER}'", (INFRA / "14-evidence.bicep").read_text(encoding="utf-8"))
        self.assertEqual(["storageBlobDataReader"], re.findall(r"roleDefinitions', (\w+)\)", self.code))
        self.assertIn("scope: evidence", self.code)
        self.assertEqual(("gatehouseevidence", "evidence"), (default(self.text, "accountName"), default(self.text, "containerName")))

    def test_it_makes_nothing_else_and_does_not_deploy_the_account_again(self):
        made = re.findall(r"^resource \w+ '([^@']+)@[^']+' = ", self.code, flags=re.MULTILINE)
        self.assertEqual(["Microsoft.Authorization/roleAssignments"], made)
        self.assertEqual(3, self.code.count("' existing = {"))
        for word in ("immutabilityPolicies", "locks@", "Contributor"):
            self.assertNotIn(word, self.code)

    def test_the_id_of_the_identity_arrives_as_a_parameter(self):
        self.assertRegex(self.code, r"(?m)^param intakePrincipalId string$")
        self.assertIn("name: guid(evidence.id, intakePrincipalId, storageBlobDataReader)", self.code)


class TheNotes(unittest.TestCase):
    def setUp(self):
        self.step = step()
        self.blocks = blocks(self.step)

    def test_the_step_names_its_three_files(self):
        heading = self.step.splitlines()[0]
        for file in ("infra/18-intake-identity.bicep", "infra/19-intake-reads-evidence.bicep", "infra/09-intake.bicep"):
            self.assertIn(file, heading)
            self.assertTrue((ROOT / file).is_file(), file)

    def test_the_roles_come_first_the_database_second_the_move_third_and_the_way_back_last(self):
        self.assertEqual(4, len(self.blocks))
        roles, database, move, back = self.blocks
        self.assertIn("-f infra/18-intake-identity.bicep", roles)
        self.assertIn("-g gatehouseevidence -f infra/19-intake-reads-evidence.bicep -p intakePrincipalId=$DOOR", roles)
        self.assertNotIn("09-intake", roles + database)
        self.assertIn("pgaadauth_create_principal", database)
        self.assertIn(f"-f infra/09-intake.bicep -p identityName={DOOR}", move)
        self.assertEqual(f"az deployment group create -g gatehousedev -f infra/09-intake.bicep -p identityName={HUB} "
                         "--query properties.provisioningState -o tsv", back.strip())

    def test_each_deploy_is_looked_at_before_it_is_made(self):
        roles, _, move, _ = self.blocks
        for block, file in ((roles, "18-intake-identity.bicep"), (move, f"09-intake.bicep -p identityName={DOOR}")):
            self.assertLess(block.index(f"what-if -g gatehousedev -f infra/{file}"), block.index(f"create -g gatehousedev -f infra/{file}"))

    def test_the_move_waits_for_the_roles(self):
        self.assertIn("Ten minutes or more after part A", self.step)
        self.assertIn("can take up to ten minutes to take effect (Microsoft Learn, Troubleshoot Azure RBAC, read 13 November 2026)", self.step)
        self.assertIn("No card should be on its way through an assessment.", self.step)

    def test_the_role_of_the_database_is_no_administrator(self):
        database = self.blocks[1]
        self.assertIn(f"pgaadauth_create_principal('{DOOR}', false, false)", database)
        self.assertNotIn("true", database)
        self.assertIn('dbname=postgres" -c "select * from pgaadauth_create_principal', database)

    def test_the_role_of_the_database_may_do_what_the_indexer_does_and_nothing_else(self):
        needs, given = statements(), grants(self.blocks[1])
        self.assertEqual({"documents": {"SELECT", "INSERT", "UPDATE"}, "chunks": {"SELECT", "INSERT", "UPDATE"},
                          "snapshots": {"SELECT", "INSERT"}, "snapshot_chunks": {"SELECT", "INSERT"}}, needs)
        # Table by table, the role may do exactly what a statement of the indexer does.
        self.assertEqual(needs, given)
        for word in ("DELETE", "TRUNCATE", " ALL ", "OWNER", "CREATE ", "DROP "):
            self.assertNotIn(word, self.blocks[1].replace("pgaadauth_create_principal", ""), word)

    def test_the_grants_are_read_back_and_the_notes_say_what_they_print(self):
        database = self.blocks[1]
        self.assertIn("from information_schema.role_table_grants where grantee = 'gatehouseintakeid'", database)
        self.assertIn("`chunks` and `documents` with `INSERT, SELECT, UPDATE`, `snapshot_chunks` and `snapshots` with `INSERT, SELECT`", self.step)
        self.assertIn("If a `GRANT` is refused, stop here and say so", self.step)

    def test_the_token_stays_in_the_shell_and_is_taken_out_again(self):
        database = self.blocks[1]
        self.assertTrue(database.startswith("export PGPASSWORD=$(az account get-access-token --resource-type oss-rdbms --query accessToken -o tsv)\n"))
        self.assertTrue(database.rstrip().endswith("unset PGPASSWORD PG"))
        for word in ("echo", "printenv", "$PGPASSWORD", "-W", "password="):
            self.assertNotIn(word, database)
        # The sign in name is asked of Azure inside the line, and is not printed.
        self.assertIn("user=$(az ad signed-in-user show --query userPrincipalName -o tsv)", database)

    def test_the_move_is_read_back_three_ways(self):
        move = self.blocks[2]
        self.assertEqual(2, move.count('az functionapp config appsettings list -g gatehousedev -n gatehousefn --query "[].name" -o tsv'))
        self.assertIn('--query "keys(identity.userAssignedIdentities)" -o tsv | sed \'s#.*/##\'', move)
        self.assertIn('/config/configreferences/appsettings?api-version=2022-03-01" --query "value[].{setting:name, secret:properties.secretName, status:properties.status}"', move)
        self.assertIn("The two lists of names are the same fifteen.", self.step)
        self.assertIn("prints `gatehouseintakeid` and no other name", self.step)
        self.assertIn("the secret `servicehook-header` with the status `Resolved`", self.step)

    def test_the_notes_say_the_four_settings_that_change_and_they_are_the_ones_of_the_file(self):
        intake = INTAKE.read_text(encoding="utf-8")
        for setting in ("AzureWebJobsStorage__clientId", "APPLICATIONINSIGHTS_AUTHENTICATION_STRING", "AZURE_CLIENT_ID", "INDEXER_PG_USER"):
            self.assertIn(f"`{setting}`", self.step)
            line = next(text for text in intake.splitlines() if f"name: '{setting}'" in text)
            self.assertRegex(line, r"identity\.properties\.clientId|identityName", setting)
        follow = [text for text in intake.splitlines() if re.search(r"\{ name: '[A-Za-z_]+', value: .*(identity\.properties\.clientId|identityName)", text)]
        self.assertEqual(4, len(follow))

    def test_the_notes_hold_no_id_no_sign_in_name_and_no_secret(self):
        self.assertNotRegex(self.step, r"[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}")
        self.assertNotIn("@", self.step.replace("@Microsoft.KeyVault", ""))
        self.assertNotRegex(self.step, r"/subscriptions/[0-9a-f]")
        # No line prints an id of the identity: what is printed is a name, a role or a place.
        for block in self.blocks:
            for line in block.splitlines():
                if "--query principalId" in line or "--query id" in line:
                    self.assertRegex(line, r"^[A-Z]+=\$\(", line)

    def test_the_what_if_of_the_move_is_read_alone_and_prints_no_id(self):
        move = self.blocks[2]
        what_if = next(line for line in move.splitlines() if "what-if" in line)
        self.assertTrue(what_if.endswith("| sed -E 's/[0-9a-fA-F]{8}(-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12}/(an id)/g'"), what_if)
        for words in ("Run the first two lines alone and read the what-if before the create.",
                      "which a what-if cannot work out",
                      "The what-if does not show the four settings that follow the identity",
                      "a read of an app gives no setting back",
                      "It does not show the old identity leaving the app either.",
                      "in two rows: the setting, and the same setting under the prefix `APPSETTING_`",
                      "wait a minute and run the last line again before anything else"):
            self.assertIn(words, self.step, words)

    def test_the_step_says_what_to_do_in_a_shell_that_keeps_no_files(self):
        for words in ("A Cloud Shell that keeps no files between two sessions has none",
                      "None of the three templates of this step reads another file",
                      "The log then names the commit and the SHA-256 of each file",
                      "Done on 14 November 2026 by Qussai"):
            self.assertIn(words, self.step, words)
        # The claim of the step: none of the three reads another file.
        for file in (TEMPLATE, EVIDENCE, INTAKE):
            text = code_of(file.read_text(encoding="utf-8"))
            for word in ("loadJsonContent", "loadTextContent", "loadYamlContent", "module "):
                self.assertNotIn(word, text, f"{file.name} reads another file: {word}")

    def test_the_line_of_cosmos_says_the_account_in_words(self):
        # On 14 November 2026 the account came as an empty line, and the operator took the line for one that hangs.
        roles = self.blocks[0]
        self.assertIn("| sed 's#.*/gatehousecosmos##; s#^$#the account#'", roles)
        self.assertIn("prints three places: `the account`, `/dbs/gatehouse/colls/deliveries` and `/dbs/gatehouse/colls/runs`", self.step)

    def test_the_notes_say_what_the_step_leaves_and_what_was_not_tried(self):
        self.assertIn("`gatehouseid` keeps the roles that only the door used", self.step)
        self.assertIn("The three reads of part C ran against the live app on 14 November 2026", self.step)
        self.assertIn("So the data check is red on them", self.step)

    def test_the_design_names_the_files_and_the_step(self):
        design = (ROOT / "docs" / "data-control-design.md").read_text(encoding="utf-8")
        for words in ("infra/18-intake-identity.bicep", "infra/19-intake-reads-evidence.bicep", "`infra/deploy.md`, step 18", "`gatehouseintakeid`"):
            self.assertIn(words, design, words)


# The name of each role of Azure the door gets, as Azure and the rules say it.
ROLE_NAMES = {
    "appConfigDataReader": "App Configuration Data Reader",
    "eventGridDataSender": "EventGrid Data Sender",
    "keyVaultSecretsUser": "Key Vault Secrets User",
    "storageBlobDataOwner": "Storage Blob Data Owner",
    "monitoringMetricsPublisher": "Monitoring Metrics Publisher",
    "cognitiveServicesOpenAIUser": "Cognitive Services OpenAI User",
}
# The data roles of Cosmos the door gets, as the rules say them.
DOOR_IN_COSMOS = {
    ("Cosmos DB Built-in Data Contributor", "dbs/gatehouse/colls/deliveries"),
    ("Cosmos DB Built-in Data Reader", "dbs/gatehouse/colls/runs"),
    ("Gatehouse metadata reader", "the account"),
}
# What the identity of the hub holds only because the door used to sign in as it.
LEFT_FROM_THE_DOOR = {
    ("EventGrid Data Sender", "Microsoft.EventGrid/topics/gatehouseeg"),
    ("Key Vault Secrets User", "Microsoft.KeyVault/vaults/gatehousekv"),
    ("Monitoring Metrics Publisher", "Microsoft.Insights/components/gatehouseinsights"),
    ("Storage Blob Data Owner", "Microsoft.Storage/storageAccounts/gatehousest"),
}


class TheRules(unittest.TestCase):
    """The rules of the organization name the door since it was moved, on 14 November 2026. The
    data check holds the live resources against the rules. These tests hold the rules against
    the files that made the resources, so that the three say the same."""

    def setUp(self):
        self.rules = json.loads(RULES.read_text(encoding="utf-8"))
        self.access = self.rules["access"]

    def of(self, who, part="roles"):
        return [entry for entry in self.access[part] if entry["who"] == who]

    def test_the_intake_signs_in_as_the_door_and_the_hub_as_itself(self):
        runs = {entry["name"]: entry for entry in self.access["runsAs"]}
        self.assertEqual({"gatehousefn": DOOR, "gatehouse-hub": HUB}, {name: entry["as"] for name, entry in runs.items()})
        # The file that moves the app and the rule name the same identity.
        self.assertEqual(runs["gatehousefn"]["as"], default(INTAKE.read_text(encoding="utf-8"), "identityName"))
        for words in ("an identity of its own since 14 November 2026", "it cannot write a run record, add to the timeline or take work from the queues"):
            self.assertIn(words, runs["gatehousefn"]["why"])

    def test_the_rules_name_each_role_the_file_gives_the_door_and_no_other(self):
        held = {(entry["role"], entry["on"]) for entry in self.of(DOOR)}
        self.assertEqual(len(held), len(self.of(DOOR)), "a role of the door is named twice")
        self.assertEqual(sorted(ROLE_NAMES.values()), sorted(role for role, _ in held))
        for variable, (_, _, kind) in ROLES.items():
            where = [on for role, on in held if role == ROLE_NAMES[variable]]
            self.assertEqual(1, len(where), variable)
            # On one resource of its kind, by its name: never on the group or above it.
            self.assertRegex(where[0], rf"^{re.escape(kind)}/gatehouse[a-z]+$", variable)
        for entry in self.of(DOOR):
            self.assertIn("infra/18-intake-identity.bicep", entry["why"], entry["role"])

    def test_the_rules_name_the_three_data_roles_of_the_door(self):
        self.assertEqual(DOOR_IN_COSMOS, {(entry["role"], entry["on"]) for entry in self.of(DOOR, "cosmosDataRoles")})
        self.assertEqual(3, len(self.of(DOOR, "cosmosDataRoles")))

    def test_the_door_holds_nothing_of_what_only_the_hub_may_do(self):
        text = json.dumps(self.of(DOOR) + self.of(DOOR, "cosmosDataRoles"))
        for word in ("ServiceBus", "ContainerRegistry", "traceability", "gatehousecs", "gatehouseaieast", "the resource group", "the subscription"):
            self.assertNotIn(word, text, f"the rules give the door something on {word}")
        runs = [entry for entry in self.of(DOOR, "cosmosDataRoles") if entry["on"].endswith("/runs")]
        self.assertEqual(["Cosmos DB Built-in Data Reader"], [entry["role"] for entry in runs], "the door reads a run record and writes none")

    def test_the_rules_say_which_roles_of_the_hub_are_left_from_the_door(self):
        # The roles stay live until a person takes them away, so the rules must still name them:
        # each says that it is left, that the hub does not use it, and where the plan is.
        for entry in self.of(HUB):
            left = (entry["role"], entry["on"]) in LEFT_FROM_THE_DOOR
            self.assertEqual(left, entry["why"].startswith("Left from the time the Intake signed in as this identity"), entry["role"])
            self.assertEqual(left, "decision 17, step 5" in entry["why"], entry["role"])
        self.assertEqual(LEFT_FROM_THE_DOOR, {(e["role"], e["on"]) for e in self.of(HUB) if e["why"].startswith("Left from")})
        deliveries = [e for e in self.of(HUB, "cosmosDataRoles") if e["on"] == "dbs/gatehouse/colls/deliveries"]
        self.assertEqual(1, len(deliveries))
        for words in ("The hub reads a results file", "to lower to a reader in a later sitting", "decision 17, step 5"):
            self.assertIn(words, deliveries[0]["why"])
        # And the code agrees that the hub only reads there.
        reader = (ROOT / "src" / "Gatehouse.Hub" / "StagedResultsReader.cs").read_text(encoding="utf-8")
        self.assertIn("It only reads.", reader)

    def test_no_rule_still_says_that_the_intake_shares_the_identity_of_the_hub(self):
        text = RULES.read_text(encoding="utf-8")
        for words in ("the identity it shares with the hub", "is being built", "The hub and the Intake read their settings, among them"):
            self.assertNotIn(words, text)


class Compiled(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        command = compiler()
        if command is None:
            if os.environ.get("CI"):
                raise AssertionError("CI has no Bicep compiler: neither az nor bicep is on the path.")
            raise unittest.SkipTest("no Bicep compiler here: set BICEP to the path of a Bicep CLI")
        cls.built = {}
        for file in (TEMPLATE, EVIDENCE, INTAKE, COSMOS):
            done = subprocess.run(command(file), capture_output=True, text=True, timeout=300)
            if done.returncode != 0:
                raise AssertionError(f"{file.name} does not build: {done.stderr[-600:]}")
            cls.built[file.name] = json.loads(done.stdout)

    @staticmethod
    def resources(built):
        held = built["resources"]
        return list(held.values()) if isinstance(held, dict) else held

    def of(self, file, kind):
        return [one for one in self.resources(self.built[file]) if one["type"] == kind]

    def test_the_file_makes_one_identity_six_roles_three_data_roles_and_nothing_else(self):
        kinds = sorted(one["type"] for one in self.resources(self.built[TEMPLATE.name]) if not one.get("existing"))
        self.assertEqual(["Microsoft.Authorization/roleAssignments"] * 6
                         + ["Microsoft.DocumentDB/databaseAccounts/sqlRoleAssignments"] * 3
                         + ["Microsoft.ManagedIdentity/userAssignedIdentities"], kinds)

    def test_every_role_is_made_always_and_none_under_a_condition(self):
        # A role that is made only when something holds is a role that may be missing.
        for file in (TEMPLATE.name, EVIDENCE.name):
            self.assertEqual([], [one["type"] for one in self.resources(self.built[file]) if "condition" in one], file)

    def test_each_role_is_on_one_resource_of_its_kind_and_for_the_new_identity(self):
        variables = self.built[TEMPLATE.name]["variables"]
        seen = {}
        for one in self.of(TEMPLATE.name, "Microsoft.Authorization/roleAssignments"):
            role = re.search(r"variables\('(\w+)'\)\)\]$", one["properties"]["roleDefinitionId"]).group(1)
            seen[role] = one
            guid, _, kind = ROLES[role]
            self.assertEqual(guid, variables[role])
            self.assertRegex(one["scope"], rf"^\[resourceId\('{re.escape(kind)}', parameters\('\w+'\)\)\]$", role)
            self.assertEqual("ServicePrincipal", one["properties"]["principalType"])
            self.assertIn("resourceId('Microsoft.ManagedIdentity/userAssignedIdentities', parameters('identityName'))", one["properties"]["principalId"])
            self.assertIn("resourceId('Microsoft.ManagedIdentity/userAssignedIdentities', parameters('identityName'))", one["name"])
        self.assertEqual(sorted(ROLES), sorted(seen))
        self.assertEqual(DOOR, self.built[TEMPLATE.name]["parameters"]["identityName"]["defaultValue"])

    def test_the_host_storage_role_compiles_to_the_name_the_file_of_the_intake_compiles_to(self):
        def owner(file):
            found = [one for one in self.of(file, "Microsoft.Authorization/roleAssignments")
                     if one["properties"]["roleDefinitionId"].endswith("variables('storageBlobDataOwner'))]")]
            self.assertEqual(1, len(found), file)
            return found[0]
        mine, theirs = owner(TEMPLATE.name), owner(INTAKE.name)
        self.assertEqual(theirs["name"], mine["name"])
        self.assertEqual(theirs["scope"], mine["scope"])
        self.assertEqual(self.built[INTAKE.name]["variables"]["storageBlobDataOwner"], self.built[TEMPLATE.name]["variables"]["storageBlobDataOwner"])
        self.assertEqual(self.built[INTAKE.name]["parameters"]["storageAccountName"]["defaultValue"],
                         self.built[TEMPLATE.name]["parameters"]["storageAccountName"]["defaultValue"])

    def test_the_data_roles_of_cosmos_are_the_metadata_the_deliveries_to_write_and_the_runs_to_read(self):
        built = self.built[TEMPLATE.name]
        variables = built["variables"]
        self.assertEqual((READER, CONTRIBUTOR), (variables["cosmosDataReader"], variables["cosmosDataContributor"]))
        for name, place in (("deliveriesScope", "deliveries"), ("runsScope", "runs")):
            self.assertEqual(
                f"[format('{{0}}/dbs/{{1}}/colls/{place}', resourceId('Microsoft.DocumentDB/databaseAccounts', parameters('cosmosAccountName')), "
                "parameters('cosmosDatabaseName'))]", variables[name])
        self.assertEqual("gatehouse", built["parameters"]["cosmosDatabaseName"]["defaultValue"])
        by_scope = {}
        for one in self.of(TEMPLATE.name, "Microsoft.DocumentDB/databaseAccounts/sqlRoleAssignments"):
            by_scope[one["properties"]["scope"]] = one["properties"]["roleDefinitionId"]
        self.assertEqual(3, len(by_scope))
        self.assertIn("variables('cosmosDataContributor')", by_scope["[variables('deliveriesScope')]"])
        self.assertIn("variables('cosmosDataReader')", by_scope["[variables('runsScope')]"])
        account = "[resourceId('Microsoft.DocumentDB/databaseAccounts', parameters('cosmosAccountName'))]"
        self.assertIn("'Gatehouse metadata reader'", by_scope[account])
        self.assertNotIn("traceability", json.dumps(built))

    def test_the_metadata_role_compiles_to_the_name_the_cosmos_file_gives_its_role(self):
        defined = [one for one in self.of(COSMOS.name, "Microsoft.DocumentDB/databaseAccounts/sqlRoleDefinitions")
                   if one["properties"]["roleName"] == "Gatehouse metadata reader"]
        self.assertEqual(1, len(defined))
        mine = [one["properties"]["roleDefinitionId"] for one in self.of(TEMPLATE.name, "Microsoft.DocumentDB/databaseAccounts/sqlRoleAssignments")
                if "'Gatehouse metadata reader'" in one["properties"]["roleDefinitionId"]]
        self.assertEqual(1, len(mine))
        # Their file names the account by the parameter accountName, this one by cosmosAccountName.
        guid = re.search(r"guid\(resourceId\('Microsoft\.DocumentDB/databaseAccounts', parameters\('accountName'\)\), 'Gatehouse metadata reader'\)", defined[0]["name"])
        self.assertIsNotNone(guid, defined[0]["name"])
        self.assertIn(guid.group(0).replace("'accountName'", "'cosmosAccountName'"), mine[0])
        self.assertEqual(self.built[COSMOS.name]["parameters"]["accountName"]["defaultValue"],
                         self.built[TEMPLATE.name]["parameters"]["cosmosAccountName"]["defaultValue"])

    def test_the_data_roles_of_cosmos_are_made_one_after_the_other(self):
        chain = self.of(TEMPLATE.name, "Microsoft.DocumentDB/databaseAccounts/sqlRoleAssignments")
        waits = sorted(len([name for name in one.get("dependsOn", []) if "sqlRoleAssignments" in name]) for one in chain)
        self.assertEqual([0, 1, 1], waits)
        last = [one for one in chain if "variables('runsScope')" in one["properties"]["scope"]][0]
        self.assertTrue(any("variables('deliveriesScope')" in name for name in last["dependsOn"]), last["dependsOn"])

    def test_the_evidence_file_makes_one_role_on_the_container_for_the_id_it_is_given(self):
        made = [one for one in self.resources(self.built[EVIDENCE.name]) if not one.get("existing")]
        self.assertEqual(1, len(made))
        role = made[0]
        self.assertEqual("Microsoft.Authorization/roleAssignments", role["type"])
        self.assertEqual(BLOB_READER, self.built[EVIDENCE.name]["variables"]["storageBlobDataReader"])
        self.assertIn("resourceId('Microsoft.Storage/storageAccounts/blobServices/containers', parameters('accountName'), 'default', parameters('containerName'))", role["scope"])
        self.assertEqual("[parameters('intakePrincipalId')]", role["properties"]["principalId"])
        self.assertNotIn("defaultValue", self.built[EVIDENCE.name]["parameters"]["intakePrincipalId"])

    def test_the_file_of_the_intake_names_the_identity_only_through_its_parameter(self):
        # So one parameter moves the app as a whole: no place of the file is left on a name.
        built = self.built[INTAKE.name]
        held = built["parameters"]["identityName"]
        self.assertEqual(("string", DOOR), (held["type"], held["defaultValue"]))
        rest = json.dumps({key: value for key, value in built.items() if key != "parameters"})
        self.assertNotIn(HUB, rest)
        self.assertNotIn(DOOR, rest)
        self.assertIn("parameters('identityName')", rest)


if __name__ == "__main__":
    unittest.main()

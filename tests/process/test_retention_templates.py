"""How long each store keeps what it holds is one rule in one file, rules/data-rules.json, and
the Bicep files that deploy the stores read that file (essential outcome 3A, step 3 of
docs/data-control-design.md). These tests hold that no template keeps a number of its own, and,
with the Bicep compiler, that what each template would deploy is what the rules say: for the
rules of the repository, and for rules that were changed.

The compiler is `az bicep` in CI, where a missing one is a failure. On a machine without it
the tests that compile are skipped; set BICEP to the path of a Bicep CLI to run them.
"""
import json
import os
import re
import shutil
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "ops"))
sys.path.insert(0, str(Path(__file__).resolve().parent))

import run_data_check as check  # noqa: E402
from test_ops_data_check import APP_TABLES  # noqa: E402

RULES = ROOT / "rules" / "data-rules.json"
LOADS = "var retention = loadJsonContent('../rules/data-rules.json', '$.retentionDays')"
TEMPLATES = ("03-monitoring.bicep", "06-cosmos.bicep", "07-messaging.bicep", "14-evidence.bicep")
DAY = 86400
FOREVER = "P10675199DT2H48M5.4775807S"
TODAY = {"runs": 0, "timeline": 0, "deliveryIds": 7, "messages": 14, "logs": 31, "evidenceWriteOnce": 365, "evidenceSoftDelete": 30}
# The tables of Application Insights, which do not follow the default of the workspace: the
# eleven Microsoft Learn lists, and the one more the data check found in the live workspace on
# 12 November 2026. The operator sets them with a block printed from the rule
# (scripts/log_retention_commands.py), and no template names them.
TELEMETRY_TABLES = sorted(APP_TABLES + ("AppGenAIContent",))
CHANGED = {"runs": 90, "timeline": 2555, "deliveryIds": 0, "messages": 0, "logs": 45, "evidenceWriteOnce": 400, "evidenceSoftDelete": 14}


def bicep(name):
    return (ROOT / "infra" / name).read_text(encoding="utf-8")


# ---- A small reader of the expressions the compiler writes into a template ----

TOKEN = re.compile(r"\s*(?:(?P<number>-?\d+)|'(?P<text>(?:[^']|'')*)'|(?P<name>[A-Za-z_$#][A-Za-z0-9_$#]*)|(?P<sign>[()\[\],.]))")


class Template:
    """A compiled template, and the value of an expression in it. It knows the functions the
    four templates use for their retention and for the names of their resources, and stops on
    any other: a value this reader cannot work out is never guessed."""

    def __init__(self, document):
        self.document = document
        # The turn of a loop, while a resource the compiler wrote once for a loop is worked out.
        self.turn = None

    def tokens(self, text):
        found, at = [], 0
        while at < len(text):
            match = TOKEN.match(text, at)
            if not match:
                if text[at:].strip() == "":
                    break
                raise ValueError(f"cannot read the expression at: {text[at:at + 40]}")
            at = match.end()
            if match.group("number") is not None:
                found.append(("number", int(match.group("number"))))
            elif match.group("text") is not None:
                found.append(("text", match.group("text").replace("''", "'")))
            elif match.group("name") is not None:
                found.append(("name", match.group("name")))
            else:
                found.append(("sign", match.group("sign")))
        return found

    def value(self, held):
        """What a value of the template is once its expressions are worked out, all the way down."""
        if isinstance(held, str) and held.startswith("[") and held.endswith("]") and not held.startswith("[["):
            tokens = self.tokens(held[1:-1])
            worked, rest = self.expression(tokens)
            if rest:
                raise ValueError(f"words left over in {held}")
            return self.value(worked)
        if isinstance(held, dict):
            return {name: self.value(part) for name, part in held.items()}
        if isinstance(held, list):
            return [self.value(part) for part in held]
        return held

    def expression(self, tokens):
        kind, word = tokens[0]
        rest = tokens[1:]
        if kind in ("number", "text"):
            worked = word
        elif kind == "name" and rest and rest[0] == ("sign", "("):
            arguments, rest = [], rest[1:]
            while rest[0] != ("sign", ")"):
                argument, rest = self.expression(rest)
                arguments.append(argument)
                if rest[0] == ("sign", ","):
                    rest = rest[1:]
            rest = rest[1:]
            worked = self.call(word, arguments)
        elif kind == "name" and word in ("true", "false", "null"):
            worked = {"true": True, "false": False, "null": None}[word]
        else:
            raise ValueError(f"cannot read {word!r} in an expression")
        while rest and rest[0] in (("sign", "."), ("sign", "[")):
            if rest[0] == ("sign", "."):
                worked = self.value(worked)[rest[1][1]]
                rest = rest[2:]
            else:
                place, rest = self.expression(rest[1:])
                if not rest or rest[0] != ("sign", "]"):
                    raise ValueError("a place in a list that does not end")
                worked = self.value(worked)[self.value(place)]
                rest = rest[1:]
        return worked, rest

    def call(self, name, arguments):
        arguments = [self.value(argument) for argument in arguments]
        if name == "variables":
            return self.value(self.document["variables"][arguments[0]])
        if name == "parameters":
            return self.value(self.document["parameters"][arguments[0]]["defaultValue"])
        if name == "if":
            return arguments[1] if arguments[0] else arguments[2]
        if name == "equals":
            return arguments[0] == arguments[1]
        if name == "mul":
            return arguments[0] * arguments[1]
        if name == "format":
            return re.sub(r"\{(\d+)\}", lambda place: str(arguments[1 + int(place.group(1))]), arguments[0])
        if name == "createObject":
            return dict(zip(arguments[0::2], arguments[1::2]))
        if name == "createArray":
            return list(arguments)
        if name == "union":
            joined = {}
            for part in arguments:
                joined.update(part)
            return joined
        if name == "length":
            return len(arguments[0])
        if name == "copyIndex":
            if arguments or self.turn is None:
                raise ValueError("copyIndex with a word, or outside a loop")
            return self.turn
        raise ValueError(f"this reader does not know the function {name}")

    def each(self, resource):
        """The resources one resource of the template stands for, each as its name and its
        properties: one, or as many as the loop the compiler wrote has turns."""
        loop = resource.get("copy")
        if loop is None:
            return [(self.value(resource["name"]), self.value(resource["properties"]))]
        made = []
        for turn in range(self.value(loop["count"])):
            self.turn = turn
            try:
                made.append((self.value(resource["name"]), self.value(resource["properties"])))
            finally:
                self.turn = None
        return made

    def resources(self, kind, last=None):
        """The resources of one type, and with `last` the one whose name ends with that word."""
        found = [one for one in self.document["resources"] if one["type"] == kind]
        if last is None:
            return found
        named = [one for one in found if self.value(one["name"]).split("/")[-1] == last]
        if len(named) != 1:
            raise ValueError(f"{len(named)} resources of type {kind} are named {last}")
        return named[0]


class TheReader(unittest.TestCase):
    """The reader itself, on expressions written by hand: a wrong reader would make every
    test below say nothing."""

    TEMPLATE = Template({
        "parameters": {"account": {"defaultValue": "gatehousecosmos"}, "other": {"defaultValue": "[parameters('account')]"}},
        "variables": {"$fxv#0": {"runs": 0, "logs": 30}, "retention": "[variables('$fxv#0')]", "day": 86400,
                      "tables": ["AppEvents", "AppTraces"]},
        "resources": [],
    })

    def test_it_works_out_what_the_compiler_writes(self):
        for written, worked in [
            ("[variables('retention').logs]", 30),
            ("[mul(variables('retention').logs, variables('day'))]", 2592000),
            ("[if(equals(variables('retention').runs, 0), -1, mul(variables('retention').runs, 86400))]", -1),
            ("[if(equals(variables('retention').logs, 0), -1, mul(variables('retention').logs, 86400))]", 2592000),
            ("[format('P{0}D', variables('retention').logs)]", "P30D"),
            ("[format('{0}/{1}/{2}', parameters('other'), 'gatehouse', 'runs')]", "gatehousecosmos/gatehouse/runs"),
            ("[union(createObject('id', 'x'), if(equals(variables('retention').runs, 0), createObject(), createObject('defaultTtl', 5)))]", {"id": "x"}),
            ("[union(createObject('id', 'x'), if(equals(variables('retention').logs, 0), createObject(), createObject('defaultTtl', 5)))]", {"id": "x", "defaultTtl": 5}),
            ("[if(equals(1, 1), 'it''s', 'no')]", "it's"),
            ("[createObject('paths', createArray('/requirementId'), 'kind', 'Hash')]", {"paths": ["/requirementId"], "kind": "Hash"}),
            ("[createArray()]", []),
            ("[length(variables('tables'))]", 2),
            ("[variables('tables')[1]]", "AppTraces"),
            ("[format('{0}/{1}', parameters('account'), variables('tables')[0])]", "gatehousecosmos/AppEvents"),
            ("[equals(variables('retention').logs, 30)]", True),
            ("plain words", "plain words"),
            ("[[not an expression]", "[[not an expression]"),
            ({"a": ["[mul(2, 3)]", 7], "b": "[variables('day')]"}, {"a": [6, 7], "b": 86400}),
        ]:
            with self.subTest(written=written):
                self.assertEqual(worked, self.TEMPLATE.value(written))

    def test_it_stops_on_what_it_does_not_know(self):
        for written in ("[reference('x').y]", "[variables('retention').logs extra]", "[%]", "[variables('nothing')]",
                        "[variables('tables')[copyIndex()]]", "[variables('tables')[2]]", "[variables('tables')[0]",
                        "[copyIndex('other')]", "[copyIndex(1)]"):
            with self.subTest(written=written), self.assertRaises((ValueError, KeyError, IndexError)):
                self.TEMPLATE.value(written)

    def test_it_works_out_a_resource_the_compiler_wrote_once_for_a_loop(self):
        loop = {"copy": {"name": "tables", "count": "[length(variables('tables'))]", "mode": "serial", "batchSize": 1},
                "name": "[format('{0}/{1}', 'logs', variables('tables')[copyIndex()])]",
                "properties": {"days": "[variables('retention').logs]", "table": "[variables('tables')[copyIndex()]]"}}
        self.assertEqual(
            [("logs/AppEvents", {"days": 30, "table": "AppEvents"}), ("logs/AppTraces", {"days": 30, "table": "AppTraces"})],
            self.TEMPLATE.each(loop))
        # After a loop the reader is outside it again.
        with self.assertRaises(ValueError):
            self.TEMPLATE.value("[copyIndex()]")
        one = {"name": "[parameters('account')]", "properties": {"days": "[variables('retention').logs]"}}
        self.assertEqual([("gatehousecosmos", {"days": 30})], self.TEMPLATE.each(one))


# ---- The templates as they are written ----

class NoNumberOfItsOwn(unittest.TestCase):
    def test_each_template_reads_the_retention_part_of_the_rules_and_only_that_part(self):
        for name in TEMPLATES:
            with self.subTest(template=name):
                text = bicep(name)
                self.assertEqual(1, text.count(LOADS), name)
                # The whole file would put every reason and every fingerprint of the rules into
                # the history of the deployments. Only the days are read.
                self.assertEqual(1, text.count("loadJsonContent("), name)
        self.assertTrue((ROOT / "infra" / ".." / "rules" / "data-rules.json").resolve().samefile(RULES))

    def test_no_template_holds_a_number_for_a_time_a_store_keeps_something(self):
        # Whatever the letters: Azure writes the same setting as retentionInDays on a workspace
        # and on a table, and as RetentionInDays on a component of Application Insights.
        literal = re.compile(
            r"(?<![A-Za-z])retentionInDays:\s*-?\d|defaultTtl:\s*-?\d|defaultMessageTimeToLive:\s*'|immutabilityPeriodSinceCreationInDays:\s*\d"
            r"|(?:deleteRetentionPolicy|containerDeleteRetentionPolicy):\s*\{[^}]*days:\s*\d", re.IGNORECASE)
        for file in sorted((ROOT / "infra").glob("*.bicep")):
            with self.subTest(template=file.name):
                found = literal.findall(file.read_text(encoding="utf-8"))
                # One number stays, and the template says why it is not a rule: the component of
                # Application Insights keeps its data in the workspace, where the tables decide.
                self.assertEqual(["RetentionInDays: 3"] if file.name == "03-monitoring.bicep" else [], found)
        text = bicep("03-monitoring.bicep")
        before = text[:text.index("    RetentionInDays: 30\n")]
        self.assertIn("Not a rule of Gatehouse and not what decides", before[-500:])
        self.assertEqual(1, text.count("RetentionInDays: 30"))

    def test_the_rule_of_the_logs_is_read_once_and_set_on_the_default_of_the_workspace(self):
        text = bicep("03-monitoring.bicep")
        self.assertEqual(1, text.count("var logDays = retention.logs"))
        self.assertEqual(1, text.count("    retentionInDays: logDays // "))  # the default of the workspace
        self.assertEqual(1, text.count("      immediatePurgeDataOn30Days: logDays == 30\n"))  # what makes 30 days exact
        self.assertEqual(2, len(re.findall(r"\blogDays\b(?! = )", text)))
        # The tables that have a time of their own are not set here: a deployment sets a table
        # as a whole. The operator's block sets them, from the same rule.
        self.assertNotIn("Microsoft.OperationalInsights/workspaces/tables", text)
        self.assertIn("scripts/log_retention_commands.py", text)
        sys.path.insert(0, str(ROOT / "scripts"))
        import log_retention_commands
        self.assertEqual(TELEMETRY_TABLES, list(log_retention_commands.TABLES))

    def test_the_evidence_template_takes_its_days_from_the_rules_and_not_from_a_parameter(self):
        text = bicep("14-evidence.bicep")
        self.assertNotIn("param retentionDays", text)
        self.assertNotIn("param softDeleteDays", text)
        self.assertIn("immutabilityPeriodSinceCreationInDays: retention.evidenceWriteOnce", text)
        self.assertEqual(2, text.count("days: retention.evidenceSoftDelete"))

    def test_every_store_of_the_rules_is_read_by_a_template(self):
        every = "\n".join(bicep(name) for name in TEMPLATES)
        for store in check.STORES:
            self.assertIn(f"retention.{store}", every, store)
        self.assertEqual(sorted(TODAY), sorted(check.load_rules(RULES)["retentionDays"]))

    def test_each_store_is_read_by_one_template_and_in_one_place_of_it(self):
        # So a changed rule changes one store and no other. Soft delete is one rule for two
        # settings of one account: the files, and the containers.
        for store in check.STORES:
            places = {name: bicep(name).count(f"retention.{store}") for name in TEMPLATES}
            readers = {name: count for name, count in places.items() if count}
            with self.subTest(store=store):
                self.assertEqual(1, len(readers), places)
                times = 2 if store in ("runs", "deliveryIds", "timeline", "messages", "evidenceSoftDelete") else 1
                self.assertEqual([times], list(readers.values()), places)

    def test_the_rules_refuse_a_time_no_template_can_deploy(self):
        held = json.loads(RULES.read_text(encoding="utf-8"))
        for store, wrong, named in [
            ("evidenceWriteOnce", 0, "evidenceWriteOnce"),
            ("evidenceSoftDelete", 0, "evidenceSoftDelete"),
            ("evidenceSoftDelete", 366, "evidenceSoftDelete"),
            ("logs", 0, "logs"),
            ("logs", 29, "logs"),
            ("logs", 731, "logs"),
        ]:
            changed = json.loads(json.dumps(held))
            changed["retentionDays"][store] = wrong
            with self.subTest(store=store, wrong=wrong), self.assertRaises(SystemExit) as stopped:
                check.check_rules(changed)
            self.assertIn(named, str(stopped.exception))
        for store, fine in [("evidenceWriteOnce", 1), ("evidenceSoftDelete", 1), ("evidenceSoftDelete", 365), ("logs", 30), ("logs", 730),
                            ("runs", 0), ("timeline", 0), ("deliveryIds", 0), ("messages", 0)]:
            changed = json.loads(json.dumps(held))
            changed["retentionDays"][store] = fine
            if store == "logs":
                # A table the rules accept keeps a line longer than the rule of the logs. With
                # the rule at 730 days no table does, and the rules say so themselves.
                changed["logTablesKeptLonger"] = []
            self.assertEqual(fine, check.check_rules(changed)["retentionDays"][store], store)


# ---- The templates as the compiler makes them ----

def compiler():
    """The command that compiles one Bicep file to standard output, or None when there is none."""
    explicit = os.environ.get("BICEP")
    if explicit:
        return lambda file: [explicit, "build", str(file), "--stdout"]
    if shutil.which("bicep"):
        return lambda file: ["bicep", "build", str(file), "--stdout"]
    if shutil.which("az"):
        return lambda file: ["az", "bicep", "build", "--file", str(file), "--stdout"]
    return None


class Compiled(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        command = compiler()
        if command is None:
            if os.environ.get("CI"):
                raise AssertionError("CI has no Bicep compiler: neither az nor bicep is on the path.")
            raise unittest.SkipTest("no Bicep compiler here: set BICEP to the path of a Bicep CLI")
        cls.command = staticmethod(command)
        cls.folder = tempfile.TemporaryDirectory()
        cls.made = {}
        cls.trees = 0

    @classmethod
    def tearDownClass(cls):
        if getattr(cls, "folder", None):
            cls.folder.cleanup()

    def template(self, name, days):
        """The template the compiler makes of one Bicep file, beside rules that hold these days."""
        key = (name, json.dumps(days, sort_keys=True))
        if key not in self.made:
            type(self).trees += 1
            tree = Path(self.folder.name) / str(self.trees)
            (tree / "infra").mkdir(parents=True)
            (tree / "rules").mkdir()
            shutil.copy(ROOT / "infra" / name, tree / "infra" / name)
            rules = json.loads(RULES.read_text(encoding="utf-8"))
            rules["retentionDays"] = days
            (tree / "rules" / "data-rules.json").write_text(json.dumps(rules), encoding="utf-8")
            done = subprocess.run(self.command(tree / "infra" / name), capture_output=True, text=True, timeout=300)
            self.assertEqual(0, done.returncode, f"{name} does not build: {done.stderr[-600:]}")
            self.made[key] = (Template(json.loads(done.stdout)), done.stdout)
        return self.made[key]

    def deployed(self, days):
        """What the four templates would deploy for these days, in the words the data check reads live."""
        cosmos, _ = self.template("06-cosmos.bicep", days)
        messaging, _ = self.template("07-messaging.bicep", days)
        monitoring, _ = self.template("03-monitoring.bicep", days)
        evidence, _ = self.template("14-evidence.bicep", days)
        container = "Microsoft.DocumentDB/databaseAccounts/sqlDatabases/containers"
        soft = evidence.value(evidence.resources("Microsoft.Storage/storageAccounts/blobServices", "default")["properties"])
        workspace = monitoring.value(monitoring.resources("Microsoft.OperationalInsights/workspaces")[0]["properties"])
        return {
            "exactly30": workspace["features"]["immediatePurgeDataOn30Days"],
            "tableResources": len(monitoring.resources("Microsoft.OperationalInsights/workspaces/tables")),
            "runs": cosmos.value(cosmos.resources(container, "runs")["properties"]["resource"]),
            "deliveries": cosmos.value(cosmos.resources(container, "deliveries")["properties"]["resource"]),
            "traceability": cosmos.value(cosmos.resources(container, "traceability")["properties"]["resource"]),
            "queues": sorted(
                (messaging.value(queue["name"]).split("/")[-1], messaging.value(queue["properties"]["defaultMessageTimeToLive"]))
                for queue in messaging.resources("Microsoft.ServiceBus/namespaces/queues")),
            "logs": monitoring.value(monitoring.resources("Microsoft.OperationalInsights/workspaces")[0]["properties"]["retentionInDays"]),
            "writeOnce": evidence.value(evidence.resources(
                "Microsoft.Storage/storageAccounts/blobServices/containers/immutabilityPolicies", "default")["properties"]["immutabilityPeriodSinceCreationInDays"]),
            "softDelete": (soft["deleteRetentionPolicy"], soft["containerDeleteRetentionPolicy"]),
        }

    def test_with_the_rules_of_the_repository_the_templates_deploy_the_days_of_the_rules(self):
        self.assertEqual(TODAY, check.load_rules(RULES)["retentionDays"])
        would = self.deployed(TODAY)

        # For six of the seven rules these are the values the templates held as numbers until
        # 11 November. The rule of the logs went from 30 to 31 days on 12 November.
        self.assertEqual(-1, would["runs"]["defaultTtl"])
        self.assertEqual(7 * DAY, would["deliveries"]["defaultTtl"])
        self.assertNotIn("defaultTtl", would["traceability"])
        self.assertEqual("traceability", would["traceability"]["id"])
        self.assertEqual({"paths": ["/requirementId"], "kind": "Hash"}, would["traceability"]["partitionKey"])
        self.assertEqual([("gatehouse-audit", "P14D"), ("gatehouse-work", "P14D")], would["queues"])
        self.assertEqual(31, would["logs"])
        self.assertEqual(365, would["writeOnce"])
        self.assertEqual(({"enabled": True, "days": 30}, {"enabled": True, "days": 30}), would["softDelete"])

        # No table of the workspace is a resource of the template: the operator's block sets
        # the ones that have a time of their own.
        self.assertEqual(0, would["tableResources"])
        self.assertIs(False, would["exactly30"])

    def test_a_rule_of_thirty_days_is_made_exact(self):
        # A workspace set to 30 days may keep a line 31 days, unless this setting is true.
        would = self.deployed(dict(TODAY, logs=30))
        self.assertEqual(30, would["logs"])
        self.assertIs(True, would["exactly30"])

    def test_a_changed_rule_changes_what_the_templates_deploy(self):
        would = self.deployed(CHANGED)

        self.assertEqual(90 * DAY, would["runs"]["defaultTtl"])
        self.assertEqual(2555 * DAY, would["traceability"]["defaultTtl"])
        self.assertEqual("traceability", would["traceability"]["id"])
        self.assertEqual(-1, would["deliveries"]["defaultTtl"])  # 0 days: kept until a person deletes it
        self.assertEqual([("gatehouse-audit", FOREVER), ("gatehouse-work", FOREVER)], would["queues"])
        self.assertEqual(45, would["logs"])
        self.assertIs(False, would["exactly30"])  # the setting has a meaning for 30 days only
        self.assertEqual(400, would["writeOnce"])
        self.assertEqual(({"enabled": True, "days": 14}, {"enabled": True, "days": 14}), would["softDelete"])

    def test_what_the_templates_deploy_is_what_the_data_check_accepts(self):
        # The check reads the live resources against the rules. What a template deploys for a
        # rule must be what the check takes as that rule, or a deploy would turn the check red.
        from test_ops_data_check import FakeAzure, days, look, rules
        for held in (TODAY, dict(TODAY, logs=30), CHANGED):
            with self.subTest(days=held):
                would = self.deployed(held)
                azure = FakeAzure()
                for name in ("runs", "deliveries", "traceability"):
                    live = azure.containers[("gatehousecosmos", "gatehouse", name)]["resource"]
                    live.pop("defaultTtl", None)
                    if "defaultTtl" in would[name]:
                        live["defaultTtl"] = would[name]["defaultTtl"]
                for queue in azure.queues["gatehousesb"]:
                    queue["defaultMessageTimeToLive"] = dict(would["queues"])[queue["name"]]
                # A workspace after the template and the operator's block: the template sets the
                # default, which every table without a time of its own follows; the block sets
                # the tables of Application Insights, which start at 90 days, to the days the
                # block names; and two tables keep 90 days by themselves.
                azure.workspaces["gatehouselogs"]["retentionInDays"] = would["logs"]
                azure.workspaces["gatehouselogs"]["features"] = {"immediatePurgeDataOn30Days": would["exactly30"]}
                sys.path.insert(0, str(ROOT / "scripts"))
                import log_retention_commands
                block = log_retention_commands.commands(check.check_rules(rules(retentionDays=days(**held))), "gatehousedev", "gatehouselogs")
                set_to = [int(number) for number in re.findall(r"--retention-time (\d+) --total-retention-time \1 ", block[1])]
                self.assertEqual(1, len(set_to), block)
                for table in azure.tables["gatehouselogs"]:
                    name = table["name"]
                    if name in ("Usage", "AzureActivity"):
                        continue
                    kept = set_to[0] if name in log_retention_commands.TABLES else would["logs"]
                    table["properties"]["retentionInDays"] = table["properties"]["totalRetentionInDays"] = kept
                code, said, _ = look(azure, rules(retentionDays=days(**held)))
                kept = [line for line in said if line.startswith(("  runs |", "  timeline |", "  deliveryIds |", "  messages |", "  logs |"))]
                # Three stores, two queues, and four lines of the logs: the default, the tables
                # that keep a line as the rule says, and the two tables the rules accept.
                self.assertEqual(9, len(kept), said)
                self.assertTrue(all(line.endswith("| as the rules say") for line in kept), kept)
                self.assertEqual(0, code)

    def test_only_the_days_of_the_rules_are_in_a_template(self):
        for name in TEMPLATES:
            with self.subTest(template=name):
                _, text = self.template(name, TODAY)
                self.assertIn('"evidenceWriteOnce": 365', text)
                for word in ("keysAllowed", "allowedRegions", "processingOutside", "withoutRegion", '"access"', '"why"', "553672686858"):
                    self.assertNotIn(word, text)


if __name__ == "__main__":
    unittest.main()

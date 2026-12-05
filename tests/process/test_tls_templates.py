"""The oldest TLS each resource takes, as the templates set it. Found on 12 November 2026: the
Event Grid topic was made without such a setting and took TLS 1.0, which a what-if showed.
Every setting for the oldest TLS in a template says 1.2, and this list names where each is, so
that one that is taken out is noticed. Since 12 November 2026 the data check reads the same
settings from Azure and holds them against the rule of the organization (ops/run_data_check.py,
the part OLDEST TLS; rules/data-rules.json, oldestTls).

The compiler is `az bicep` in CI, where a missing one is a failure. On a machine without it
the test that compiles is skipped; set BICEP to the path of a Bicep CLI to run it.
"""
import json
import os
import re
import subprocess
import sys
import tempfile
import shutil
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(Path(__file__).resolve().parent))

from test_retention_templates import compiler  # noqa: E402

# Azure writes the same thing in four ways. Each line: the file, the setting, the value that means TLS 1.2.
LEAST = re.compile(r"^\s*(minimumTlsVersionAllowed|minimumTlsVersion|minimalTlsVersion|minTlsVersion):\s*'([^']*)'", re.MULTILINE | re.IGNORECASE)
WHERE = [
    ("06-cosmos.bicep", "minimalTlsVersion", "Tls12"),             # the Cosmos account
    ("07-messaging.bicep", "minimumTlsVersion", "TLS1_2"),         # the storage account gatehousest
    ("07-messaging.bicep", "minimumTlsVersion", "1.2"),            # the Service Bus namespace
    ("07-messaging.bicep", "minimumTlsVersionAllowed", "1.2"),     # the Event Grid topic
    ("14-evidence.bicep", "minimumTlsVersion", "TLS1_2"),          # the evidence account
]


class Written(unittest.TestCase):
    def test_every_setting_for_the_oldest_tls_says_1_2_and_each_is_where_this_list_says(self):
        found = []
        for file in sorted((ROOT / "infra").glob("*.bicep")):
            for setting, value in LEAST.findall(file.read_text(encoding="utf-8")):
                found.append((file.name, setting, value))
        self.assertEqual(WHERE, found)
        self.assertTrue(all(value in ("1.2", "TLS1_2", "Tls12") for _, _, value in found))

    def test_the_intake_takes_https_only(self):
        self.assertEqual(1, (ROOT / "infra" / "09-intake.bicep").read_text(encoding="utf-8").count("    httpsOnly: true\n"))


class Compiled(unittest.TestCase):
    def test_the_topic_takes_tls_1_2_and_newer(self):
        command = compiler()
        if command is None:
            if os.environ.get("CI"):
                raise AssertionError("CI has no Bicep compiler: neither az nor bicep is on the path.")
            raise unittest.SkipTest("no Bicep compiler here: set BICEP to the path of a Bicep CLI")
        with tempfile.TemporaryDirectory() as folder:
            tree = Path(folder)
            (tree / "infra").mkdir()
            (tree / "rules").mkdir()
            shutil.copy(ROOT / "infra" / "07-messaging.bicep", tree / "infra" / "07-messaging.bicep")
            shutil.copy(ROOT / "rules" / "data-rules.json", tree / "rules" / "data-rules.json")
            done = subprocess.run(command(tree / "infra" / "07-messaging.bicep"), capture_output=True, text=True, timeout=300)
        self.assertEqual(0, done.returncode, done.stderr[-600:])
        topics = [one for one in json.loads(done.stdout)["resources"] if one["type"] == "Microsoft.EventGrid/topics"]
        self.assertEqual(1, len(topics))
        self.assertEqual("1.2", topics[0]["properties"]["minimumTlsVersionAllowed"])
        # The topic still takes no key and still gives its events in the same form.
        self.assertIs(True, topics[0]["properties"]["disableLocalAuth"])
        self.assertEqual("CloudEventSchemaV1_0", topics[0]["properties"]["inputSchema"])


if __name__ == "__main__":
    unittest.main()

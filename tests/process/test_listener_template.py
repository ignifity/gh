"""A system that listens: the template that gives one other system its own subscription to the
events of Gatehouse (infra/16-listener.bicep; essential outcome 2A; docs/outcomes-audit.md, gap 3).

The organization that runs Gatehouse decides who listens: an operator deploys the file once
for each system. The system gets a queue of its own, a subscription that puts the events of
the types it asked for on that queue as CloudEvents 1.0, and one role, on that queue and on
nothing else. It gets no content: an event says that something happened, and a read door
gives the record.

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

LISTENER = ROOT / "infra" / "16-listener.bicep"
MESSAGING = ROOT / "infra" / "07-messaging.bicep"
EVENTS = json.loads((ROOT / "interfaces" / "events" / "gatehouse-event.schema.json").read_text(encoding="utf-8"))
RULES = json.loads((ROOT / "rules" / "data-rules.json").read_text(encoding="utf-8"))
# Built-in role: Azure Service Bus Data Receiver. The messaging file gives the hub the same role by the same id.
RECEIVER = "4f6d3b9b-027b-4f4c-9142-0e5a2a2247e0"


class Written(unittest.TestCase):
    def setUp(self):
        self.text = LISTENER.read_text(encoding="utf-8")

    def test_the_role_is_the_one_the_messaging_file_calls_the_receiver(self):
        self.assertIn(f"var serviceBusDataReceiver = '{RECEIVER}'", MESSAGING.read_text(encoding="utf-8"))
        self.assertIn(f"var serviceBusDataReceiver = '{RECEIVER}'", self.text)

    def test_the_file_makes_no_role_but_that_one_and_gives_no_person_and_no_key_anything(self):
        self.assertEqual(1, self.text.count("Microsoft.Authorization/roleAssignments@"))
        self.assertEqual(["serviceBusDataReceiver"], re.findall(r"roleDefinitions', (\w+)\)", self.text))
        for word in ("listKeys", "authorizationRules", "SharedAccess", "connectionString"):
            self.assertNotIn(word, self.text)

    def test_the_types_a_listener_gets_by_default_are_types_of_the_published_interface(self):
        default = re.search(r"param eventTypes array = \[([^\]]*)\]", self.text)
        self.assertIsNotNone(default)
        named = re.findall(r"'([A-Za-z]+)'", default.group(1))
        self.assertEqual(["GateApproved", "DraftRejected", "StateChanged"], named)
        self.assertEqual([], [name for name in named if name not in EVENTS["properties"]["type"]["enum"]])

    def test_the_deploy_notes_say_how_a_listener_is_made_and_how_it_is_taken_away(self):
        notes = (ROOT / "infra" / "deploy.md").read_text(encoding="utf-8")
        self.assertIn("infra/16-listener.bicep", notes)
        self.assertIn("-p listenerName=pipeline", notes)
        self.assertIn("az eventgrid event-subscription delete", notes)

    def test_the_deploy_notes_say_how_a_listener_is_given_the_cards_of_systems_alone(self):
        notes = (ROOT / "infra" / "deploy.md").read_text(encoding="utf-8")
        self.assertIn("-p workItemTypes='[\"AISystem\"]'", notes)
        self.assertIn("advancedFilters", notes)

    def test_the_interface_notes_say_how_another_system_listens(self):
        notes = (ROOT / "interfaces" / "README.md").read_text(encoding="utf-8")
        self.assertIn("infra/16-listener.bicep", notes)
        self.assertIn("gatehouse-listener-", notes)


class Compiled(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        command = compiler()
        if command is None:
            if os.environ.get("CI"):
                raise AssertionError("CI has no Bicep compiler: neither az nor bicep is on the path.")
            raise unittest.SkipTest("no Bicep compiler here: set BICEP to the path of a Bicep CLI")
        done = subprocess.run(command(LISTENER), capture_output=True, text=True, timeout=300)
        if done.returncode != 0:
            raise AssertionError(f"16-listener.bicep does not build: {done.stderr[-600:]}")
        if done.stderr.strip():
            raise AssertionError(f"16-listener.bicep builds with a warning: {done.stderr[-600:]}")
        cls.template = json.loads(done.stdout)
        cls.by_type = {}
        for resource in cls.template["resources"]:
            cls.by_type.setdefault(resource["type"], []).append(resource)

    def one(self, kind):
        found = self.by_type.get(kind, [])
        self.assertEqual(1, len(found), kind)
        return found[0]

    def test_it_makes_a_queue_a_subscription_and_a_role_and_nothing_else(self):
        self.assertEqual(
            ["Microsoft.Authorization/roleAssignments", "Microsoft.EventGrid/topics/eventSubscriptions", "Microsoft.ServiceBus/namespaces/queues"],
            sorted(self.by_type))
        self.assertEqual(3, len(self.template["resources"]))

    def test_who_listens_and_as_whom_must_be_said_at_the_deploy(self):
        parameters = self.template["parameters"]
        for name in ("listenerName", "listenerPrincipalId"):
            self.assertNotIn("defaultValue", parameters[name], name)
        self.assertEqual(3, parameters["listenerName"]["minLength"])
        self.assertEqual(20, parameters["listenerName"]["maxLength"])
        self.assertEqual("gatehousesb", parameters["serviceBusNamespaceName"]["defaultValue"])
        self.assertEqual("gatehouseeg", parameters["eventGridTopicName"]["defaultValue"])

    def test_the_queue_is_the_listener_s_own_and_keeps_a_message_as_long_as_the_rule_says(self):
        queue = self.one("Microsoft.ServiceBus/namespaces/queues")
        self.assertEqual("[format('{0}/{1}', parameters('serviceBusNamespaceName'), format('gatehouse-listener-{0}', parameters('listenerName')))]", queue["name"])
        held = queue["properties"]
        # The days come from the rules, which the compiler reads into the template, and from no number of the file.
        loaded = [value for name, value in self.template["variables"].items() if name.startswith("$fxv")]
        self.assertEqual([RULES["retentionDays"]], loaded)
        self.assertEqual("[variables('$fxv#0')]", self.template["variables"]["retention"])
        self.assertEqual(
            "[if(equals(variables('retention').messages, 0), 'P10675199DT2H48M5.4775807S', format('P{0}D', variables('retention').messages))]",
            self.template["variables"]["messageTimeToLive"])
        self.assertEqual("[variables('messageTimeToLive')]", held["defaultMessageTimeToLive"])
        self.assertNotRegex(LISTENER.read_text(encoding="utf-8"), r"'P\d+D'")
        self.assertIs(False, held["requiresSession"])
        self.assertIs(True, held["deadLetteringOnMessageExpiration"])
        self.assertEqual(10, held["maxDeliveryCount"])

    def test_the_role_is_to_receive_and_it_is_on_that_queue_alone(self):
        role = self.one("Microsoft.Authorization/roleAssignments")
        own_queue = ("[resourceId('Microsoft.ServiceBus/namespaces/queues', parameters('serviceBusNamespaceName'), "
                     "format('gatehouse-listener-{0}', parameters('listenerName')))]")
        self.assertEqual(own_queue, role["scope"])
        self.assertEqual(own_queue, self.one("Microsoft.EventGrid/topics/eventSubscriptions")["properties"]["deliveryWithResourceIdentity"]["destination"]["properties"]["resourceId"])
        self.assertEqual(f"[subscriptionResourceId('Microsoft.Authorization/roleDefinitions', variables('serviceBusDataReceiver'))]", role["properties"]["roleDefinitionId"])
        self.assertEqual(RECEIVER, self.template["variables"]["serviceBusDataReceiver"])
        self.assertEqual("[parameters('listenerPrincipalId')]", role["properties"]["principalId"])
        self.assertEqual("[parameters('listenerPrincipalType')]", role["properties"]["principalType"])
        self.assertEqual("ServicePrincipal", self.template["parameters"]["listenerPrincipalType"]["defaultValue"])

    def test_the_subscription_delivers_cloudevents_of_the_types_asked_for_to_that_queue_as_the_topic_s_own_identity(self):
        subscription = self.one("Microsoft.EventGrid/topics/eventSubscriptions")
        self.assertEqual("[format('{0}/{1}', parameters('eventGridTopicName'), format('listener-{0}', parameters('listenerName')))]", subscription["name"])
        held = subscription["properties"]
        self.assertEqual("CloudEventSchemaV1_0", held["eventDeliverySchema"])
        self.assertEqual(
            {"includedEventTypes": "[parameters('eventTypes')]",
             # Only the work items of a type the listener asked for, when it asked for any.
             "advancedFilters": "[if(empty(parameters('workItemTypes')), createArray(), createArray(createObject("
                                "'operatorType', 'StringIn', 'key', 'data.workItemType', 'values', parameters('workItemTypes'))))]"},
            held["filter"])
        delivery = held["deliveryWithResourceIdentity"]
        self.assertEqual({"type": "SystemAssigned"}, delivery["identity"])
        self.assertEqual("ServiceBusQueue", delivery["destination"]["endpointType"])
        self.assertIn("gatehouse-listener-{0}", delivery["destination"]["properties"]["resourceId"])
        # No session and no attribute of a delivery: the queue of a listener asks for neither.
        self.assertNotIn("deliveryAttributeMappings", delivery["destination"]["properties"])
        # An event that cannot be delivered goes where the other two subscriptions put theirs.
        dead = held["deadLetterWithResourceIdentity"]
        self.assertEqual({"type": "SystemAssigned"}, dead["identity"])
        self.assertEqual("StorageBlob", dead["deadLetterDestination"]["endpointType"])
        self.assertEqual("[parameters('deadLetterContainerName')]", dead["deadLetterDestination"]["properties"]["blobContainerName"])
        self.assertEqual("eventgrid-deadletter", self.template["parameters"]["deadLetterContainerName"]["defaultValue"])
        self.assertEqual({"maxDeliveryAttempts": 10, "eventTimeToLiveInMinutes": 1440}, held["retryPolicy"])

    def test_a_listener_is_told_of_every_type_of_work_item_unless_the_deploy_names_some(self):
        # An event says the type of its work item (finding F26, 12 November). A listener that
        # follows systems is then given the cards alone: the deploy names AISystem. By default
        # nothing is filtered, so a listener that is deployed again as it was hears what it heard.
        types = self.template["parameters"]["workItemTypes"]
        self.assertEqual("array", types["type"])
        self.assertEqual([], types["defaultValue"])
        # The key is the name the published schema of an event gives the type.
        self.assertIn("workItemType", EVENTS["properties"]["data"]["properties"])
        self.assertIn("'data.workItemType'", self.one("Microsoft.EventGrid/topics/eventSubscriptions")["properties"]["filter"]["advancedFilters"])

    def test_the_queue_exists_before_the_subscription_that_delivers_to_it(self):
        subscription = self.one("Microsoft.EventGrid/topics/eventSubscriptions")
        self.assertTrue(any("queues" in one for one in subscription.get("dependsOn", [])), subscription.get("dependsOn"))


if __name__ == "__main__":
    unittest.main()

"""The data check's script: the rules file, the request file, what is read of Azure, what is
said of each line, and when the job is red. A fake stands in for the Azure CLI. It reads the
command itself: the verbs, the resource group, the names and the query, and answers from a
state that has the shape Azure gives."""
import copy
import hashlib
import json
import re
import sys
import unittest
from pathlib import Path
from unittest import mock

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "ops"))

import run_data_check as check  # noqa: E402

GROUP = "gatehousedev"
REASON = "a test"
FOREVER = "P10675199DT2H48M5.4775807S"

# Ids as Azure gives them. None of them may reach a log.
SUB = "0f1e2d3c-4b5a-6978-8695-a4b3c2d1e0f9"
HUB = "11111111-aaaa-4bbb-8ccc-000000000001"
DEPLOY = "22222222-aaaa-4bbb-8ccc-000000000002"
AI = "33333333-aaaa-4bbb-8ccc-000000000003"
OWNER = "44444444-AAAA-4BBB-8CCC-000000000004"
TEAM = "55555555-aaaa-4bbb-8ccc-000000000005"
OUTSIDE = "66666666-aaaa-4bbb-8ccc-000000000006"
# The tenant of the subscription, and the application of the doors in Microsoft Entra ID.
TENANT = "77777777-aaaa-4bbb-8ccc-000000000007"
DOORS = "88888888-AAAA-4bbb-8ccc-000000000008"
IDS = (SUB, HUB, DEPLOY, AI, OWNER, TEAM, OUTSIDE, TENANT, DOORS)

ROLES = {
    "b24988ac-6180-42a0-ab88-20f7382dd24c": "Contributor",
    "8e3af657-a8ff-443c-a75c-2fe8c4bcb635": "Owner",
    "acdd72a7-3385-48ef-bd42-f606fba81ae7": "Reader",
    "4f6d3b9b-027b-4f4c-9142-0e5a2a2247e0": "Azure Service Bus Data Receiver",
}
TIMELINE_WRITER = "7a6b5c4d-1111-4222-8333-444455556666"
READ_METADATA = "Microsoft.DocumentDB/databaseAccounts/readMetadata"
CREATE_ITEMS = "Microsoft.DocumentDB/databaseAccounts/sqlDatabases/containers/items/create"
ALL_ITEMS = "Microsoft.DocumentDB/databaseAccounts/sqlDatabases/containers/items/*"
RG = f"/subscriptions/{SUB}/resourceGroups/{GROUP}"
COSMOS_ID = f"{RG}/providers/Microsoft.DocumentDB/databaseAccounts/gatehousecosmos"
ASSIGNMENTS_URL = ("/subscriptions/{subscriptionId}/resourceGroups/gatehousedev/providers/Microsoft.Authorization/"
                   "roleAssignments?api-version=2022-04-01")
TABLES_URL = ("/subscriptions/{subscriptionId}/resourceGroups/gatehousedev/providers/Microsoft.OperationalInsights/"
              "workspaces/gatehouselogs/tables?api-version=2022-10-01")
# The eleven tables of Application Insights, as Microsoft Learn lists them.
APP_TABLES = ("AppAvailabilityResults", "AppBrowserTimings", "AppDependencies", "AppEvents", "AppExceptions", "AppMetrics",
              "AppPageViews", "AppPerformanceCounters", "AppRequests", "AppSystemEvents", "AppTraces")
DEFINITIONS_URL = ("/subscriptions/{subscriptionId}/resourceGroups/gatehousedev/providers/Microsoft.Authorization/"
                   "roleDefinitions?api-version=2022-04-01")


def mark(value):
    return hashlib.sha256(value.lower().encode("utf-8")).hexdigest()[:12]


def role_id(name):
    return next(guid for guid, held in ROLES.items() if held == name)


def assignment(principal, kind, role, scope, condition=None):
    """A role assignment as Azure Resource Manager gives it."""
    properties = {
        "roleDefinitionId": f"/subscriptions/{SUB}/providers/Microsoft.Authorization/roleDefinitions/{role_id(role) if role in ROLES.values() else role}",
        "principalId": principal, "principalType": kind, "scope": scope, "createdBy": OWNER, "condition": condition}
    return {"id": f"{scope}/providers/Microsoft.Authorization/roleAssignments/{mark(principal + role + scope)}",
            "type": "Microsoft.Authorization/roleAssignments", "properties": properties}


def data_role(principal, role, scope):
    """A data role assignment as the Cosmos account gives it."""
    return {"id": f"{COSMOS_ID}/sqlRoleAssignments/{mark(principal + role + scope)}", "principalId": principal,
            "roleDefinitionId": f"{COSMOS_ID}/sqlRoleDefinitions/{role}", "scope": scope, "resourceGroup": GROUP}


# How each kind that says its oldest TLS in a setting of its own writes TLS 1.2. A resource of
# the fake says so unless a test gives the setting another value.
TLS_1_2 = {
    "microsoft.documentdb/databaseaccounts": {"minimalTlsVersion": "Tls12"},
    "microsoft.servicebus/namespaces": {"minimumTlsVersion": "1.2"},
    "microsoft.eventgrid/topics": {"minimumTlsVersionAllowed": "1.2"},
    "microsoft.storage/storageaccounts": {"minimumTlsVersion": "TLS1_2"},
    # A Function app says on itself only whether it answers over https alone. Its oldest TLS
    # is in its configuration, which is a resource below it.
    "microsoft.web/sites": {"httpsOnly": True},
}
SITE_CONFIG_URL = ("/subscriptions/{subscriptionId}/resourceGroups/gatehousedev/providers/Microsoft.Web/sites/"
                   "NAME/config/web?api-version=2024-04-01")
SITE_CONFIG_QUERY = "{site:properties.minTlsVersion, scm:properties.scmMinTlsVersion}"
FIREWALL_URL = ("/subscriptions/{subscriptionId}/resourceGroups/gatehousedev/providers/Microsoft.DBforPostgreSQL/"
                "flexibleServers/NAME/firewallRules?api-version=2024-08-01")
FUNCTIONS_URL = ("/subscriptions/{subscriptionId}/resourceGroups/gatehousedev/providers/Microsoft.Web/sites/"
                 "NAME/functions?api-version=2024-04-01")
SIGN_IN_URL = ("/subscriptions/{subscriptionId}/resourceGroups/gatehousedev/providers/Microsoft.Web/sites/"
               "NAME/config/authsettingsV2?api-version=2024-04-01")


def firewall_rule(name, first, last):
    """A firewall rule of a PostgreSQL server as Azure Resource Manager gives it."""
    return {"id": f"/subscriptions/s/resourceGroups/{GROUP}/providers/Microsoft.DBforPostgreSQL/flexibleServers/x/firewallRules/{name}",
            "name": name, "type": "Microsoft.DBforPostgreSQL/flexibleServers/firewallRules",
            "properties": {"startIpAddress": first, "endIpAddress": last}}


# The one rule the Bicep file of the server makes: every address of Azure.
AZURE_SERVICES = firewall_rule("AllowAllAzureServicesAndResourcesWithinAzureIps", "0.0.0.0", "0.0.0.0")


def resource(name, kind, location="canadacentral", properties=None):
    held = dict(TLS_1_2.get(kind.lower(), {}))
    held.update({} if properties is None else properties)
    return {"id": f"/subscriptions/s/resourceGroups/{GROUP}/providers/{kind}/{name}", "name": name, "type": kind,
            "location": location, "tags": {}, "properties": held}


def table(name, days=30, total=None, plan="Analytics"):
    """A table of a log workspace as Azure Resource Manager lists it: the days a line can be
    asked for at once, and the days it is kept in all."""
    return {"id": f"{RG}/providers/Microsoft.OperationalInsights/workspaces/gatehouselogs/tables/{name}", "name": name,
            "properties": {"plan": plan, "retentionInDays": days, "totalRetentionInDays": days if total is None else total,
                           "archiveRetentionInDays": 0, "provisioningState": "Succeeded",
                           "schema": {"name": name, "columns": [{"name": "TimeGenerated", "type": "datetime"}]}}}


def deployment(name, sku, model="gpt-5.4-mini", version="2026-03-17"):
    return {"name": name, "sku": {"name": sku, "capacity": 50},
            "properties": {"model": {"format": "OpenAI", "name": model, "version": version}}}


# What Azure answered for a storage account in Canada Central on 23 November 2026 (issue 373):
# the versions of the API it offered there, and the newest stable one, which the Azure CLI took
# by itself and which it did not offer yet. The fake answers a read of a storage account so.
NEWEST_FOR_STORAGE = "2026-12-01"
OFFERED_FOR_STORAGE = ("2026-09-01", "2026-06-01", "2026-04-01", "2025-08-01", "2025-06-01", "2025-01-01",
                       "2024-01-01", "2023-05-01", "2023-04-01", "2023-01-01", "2022-09-01")
NOT_OFFERED = ("Message: No registered resource provider found for location 'canadacentral' and API version "
               "'{version}' for type 'storageAccounts'.")


class FakeAzure:
    """The state of a resource group as Azure answers it, and the commands that read it."""

    def __init__(self):
        self.group = GROUP
        # Each resource with the settings Azure Resource Manager gives for it. The log workspace
        # still takes its shared key, as the live one does.
        self.resources = [
            resource("gatehousecosmos", "Microsoft.DocumentDB/databaseAccounts", "canadaeast", {"disableLocalAuth": True, "documentEndpoint": "https://x"}),
            resource("gatehousesb", "Microsoft.ServiceBus/namespaces", properties={"disableLocalAuth": True}),
            resource("gatehouselogs", "Microsoft.OperationalInsights/workspaces", properties={"features": {"disableLocalAuth": False}, "retentionInDays": 30}),
            resource("gatehouseai", "Microsoft.CognitiveServices/accounts", properties={"disableLocalAuth": True}),
            resource("gatehousecs", "Microsoft.CognitiveServices/accounts", "canadaeast", {"disableLocalAuth": True}),
            resource("gatehouse-hub", "Microsoft.App/containerApps", properties={"configuration": {"secrets": None, "activeRevisionsMode": "Single"}}),
        ]
        self.deployments = {
            "gatehouseai": [deployment("gatehouse-judge", "GlobalStandard"),
                            deployment("text-embedding-3-small", "GlobalStandard", "text-embedding-3-small", "1")],
            "gatehousecs": [],
        }
        # A container as the management plane gives it. Time to live off is a container
        # without the property.
        self.containers = {
            ("gatehousecosmos", "gatehouse", "runs"): {"name": "runs", "resource": {"id": "runs", "defaultTtl": -1}},
            ("gatehousecosmos", "gatehouse", "traceability"): {"name": "traceability", "resource": {"id": "traceability"}},
            ("gatehousecosmos", "gatehouse", "deliveries"): {"name": "deliveries", "resource": {"id": "deliveries", "defaultTtl": 604800}},
        }
        self.queues = {"gatehousesb": [
            {"name": "gatehouse-work", "defaultMessageTimeToLive": "P14D", "requiresSession": True},
            {"name": "gatehouse-audit", "defaultMessageTimeToLive": "P14D", "requiresSession": False},
        ]}
        # The log workspace keeps exactly 30 days, and so does every table but the two Azure
        # keeps longer by itself. A workspace as Azure makes it is not like that: its tables of
        # Application Insights keep 90 days and it may keep a line one day more.
        self.workspaces = {"gatehouselogs": {"name": "gatehouselogs", "retentionInDays": 30, "sku": {"name": "PerGB2018"},
                                             "features": {"immediatePurgeDataOn30Days": True, "disableLocalAuth": False}}}
        self.tables = {"gatehouselogs": [table(name) for name in APP_TABLES] + [
            table("ContainerAppConsoleLogs_CL"), table("ContainerAppSystemLogs_CL"), table("Heartbeat"),
            table("Usage", 90), table("AzureActivity", 90)]}
        # Who holds which role. The AI account has an identity of its own, as Azure gives one.
        self.resources[3]["identity"] = {"principalId": AI, "tenantId": "t", "type": "SystemAssigned"}
        self.identities = [
            {"name": "gatehouseid", "principalId": HUB, "clientId": "c1", "location": "canadacentral"},
            {"name": "gatehouse-deploy", "principalId": DEPLOY, "clientId": "c2", "location": "canadacentral"},
        ]
        self.definitions = [
            {"id": f"/subscriptions/{SUB}/providers/Microsoft.Authorization/roleDefinitions/{guid}", "name": guid,
             "properties": {"roleName": name, "type": "BuiltInRole"}}
            for guid, name in ROLES.items()]
        self.assignments = [
            assignment(HUB, "ServicePrincipal", "Azure Service Bus Data Receiver", f"{RG}/providers/Microsoft.ServiceBus/namespaces/gatehousesb"),
            assignment(DEPLOY, "ServicePrincipal", "Contributor", RG),
            assignment(AI, "ServicePrincipal", "Reader", RG),
            assignment(OWNER, "User", "Owner", f"/subscriptions/{SUB}"),
        ]
        self.pages = {}
        self.data_definitions = {"gatehousecosmos": [
            {"id": f"{COSMOS_ID}/sqlRoleDefinitions/{TIMELINE_WRITER}", "name": TIMELINE_WRITER,
             "roleName": "Gatehouse timeline writer", "typePropertiesType": "CustomRole",
             "assignableScopes": [COSMOS_ID],
             "permissions": [{"dataActions": [READ_METADATA, CREATE_ITEMS], "notDataActions": []}]},
            {"id": f"{COSMOS_ID}/sqlRoleDefinitions/00000000-0000-0000-0000-000000000002",
             "name": "00000000-0000-0000-0000-000000000002", "roleName": "Cosmos DB Built-in Data Contributor",
             "typePropertiesType": "BuiltInRole", "assignableScopes": [COSMOS_ID],
             "permissions": [{"dataActions": [READ_METADATA, ALL_ITEMS.replace("/items/*", "/*"), ALL_ITEMS], "notDataActions": []}]},
        ]}
        self.data_roles = {"gatehousecosmos": [
            data_role(HUB, "00000000-0000-0000-0000-000000000002", f"{COSMOS_ID}/dbs/gatehouse/colls/runs"),
            data_role(HUB, TIMELINE_WRITER, f"{COSMOS_ID}/dbs/gatehouse/colls/traceability"),
        ]}
        # What the configuration of a Function app and the parameters of a PostgreSQL server say
        # of TLS, by name. One that is not named here answers as Azure makes a new one: TLS 1.2
        # for the app and for its deployment site, and no connection without TLS.
        self.sites = {}
        self.parameters = {}
        # The firewall rules of a PostgreSQL server, by its name. A server that is not named
        # here has the one rule its Bicep file makes.
        self.firewalls = {}
        # The Functions of a Function app, by its name, as Azure Resource Manager lists them. An
        # app that is not named here holds none. The part on what starts a Function has tests
        # of its own, which give an app its Functions.
        self.functions = {}
        # The settings of the built-in authentication of a Function app, by its name, as Azure
        # Resource Manager gives them. An app that is not named here answers as one on which
        # nobody set them: off. The part on the sign in has tests of its own, which give an app
        # its settings.
        self.sign_in = {}
        self.tenant = TENANT
        self.broken = {}
        self.asked = []

    def __call__(self, arguments):
        self.asked.append(list(arguments))
        verbs, options = self.parse(arguments)
        if verbs == ("rest",):
            return self.rest(options)
        if verbs in self.broken:
            raise check.CannotRead(self.broken[verbs])
        if verbs == ("account", "show"):
            # The tenant of the subscription the Azure CLI is signed in to. It is in no resource group.
            if options != {"--query": "tenantId"}:
                raise AssertionError(f"the account is asked for its tenant and nothing else: {sorted(options.items())}")
            return self.tenant
        if options.pop("-g", None) != self.group:
            raise check.CannotRead("(ResourceGroupNotFound) Resource group could not be found.")
        query = options.pop("--query")
        if verbs == ("resource", "list"):
            found = self.resources
        elif verbs == ("identity", "list"):
            found = self.identities
        elif verbs == ("resource", "show"):
            name, kind = options.pop("-n"), options.pop("--resource-type")
            version = options.pop("--api-version", None)
            if kind.lower() == STORAGE.lower():
                if version not in OFFERED_FOR_STORAGE:
                    raise check.CannotRead(NOT_OFFERED.format(version=version or NEWEST_FOR_STORAGE))
            elif version is not None:
                raise AssertionError(f"only a storage account is read with a version of its own: {kind}, {version}")
            found = self.shown(name, kind)
        elif verbs == ("cosmosdb", "sql", "role", "definition", "list"):
            found = self.held(self.data_definitions, options.pop("-a"))
        elif verbs == ("cosmosdb", "sql", "role", "assignment", "list"):
            found = self.held(self.data_roles, options.pop("-a"))
        elif verbs == ("cognitiveservices", "account", "deployment", "list"):
            found = self.held(self.deployments, options.pop("-n"))
        elif verbs == ("cosmosdb", "sql", "container", "show"):
            found = self.held(self.containers, (options.pop("-a"), options.pop("-d"), options.pop("-n")))
        elif verbs == ("servicebus", "queue", "list"):
            found = self.held(self.queues, options.pop("--namespace-name"))
        elif verbs == ("monitor", "log-analytics", "workspace", "show"):
            found = self.held(self.workspaces, options.pop("-n"))
        elif verbs == ("postgres", "flexible-server", "parameter", "show"):
            server, name = options.pop("-s"), options.pop("--name")
            self.shown(server, "Microsoft.DBforPostgreSQL/flexibleServers")
            found = self.parameters.get((server, name), {"require_secure_transport": {"value": "on"},
                                                         "ssl_min_protocol_version": {"value": "TLSv1.2"}}.get(name))
            if found is None:
                raise check.CannotRead("(ParameterNotFound) The server has no such parameter.")
        else:
            raise AssertionError(f"the fake does not know the command: {' '.join(verbs)}")
        if options:
            raise AssertionError(f"the fake does not know these options of {' '.join(verbs)}: {sorted(options)}")
        return project(query, copy.deepcopy(found))

    def rest(self, options):
        """A read of Azure Resource Manager itself. The Azure CLI puts the subscription in place
        of the token {subscriptionId}, so the url must hold the token and never an id."""
        if options.pop("--method", None) != "get":
            raise AssertionError("the check may only read: the method must be get")
        url = options.pop("--url")
        query = options.pop("--query", None)
        if options:
            raise AssertionError(f"the fake does not know these options of rest: {sorted(options)}")
        if url in self.broken:
            raise check.CannotRead(self.broken[url])
        # The configuration of a Function app, of which the check asks for two settings and no more.
        for site in [one for one in self.resources if one["type"].lower() == "microsoft.web/sites"]:
            if url == SITE_CONFIG_URL.replace("gatehousedev", self.group).replace("NAME", site["name"]):
                if query != SITE_CONFIG_QUERY:
                    raise AssertionError(f"the configuration of a Function app is asked for two settings only: {query}")
                held = self.sites.get(site["name"], {"minTlsVersion": "1.2", "scmMinTlsVersion": "1.2"})
                return project(query, {"properties": dict(held, publishingUsername="$not-for-the-check")})
        if query is not None:
            raise AssertionError(f"the fake does not know a query on this url: {url}")
        if url in self.pages:
            return copy.deepcopy(self.pages[url])
        for site in [one for one in self.resources if one["type"].lower() == "microsoft.web/sites"]:
            if url == FUNCTIONS_URL.replace("gatehousedev", self.group).replace("NAME", site["name"]):
                return {"value": copy.deepcopy(self.functions.get(site["name"], []))}
            if url == SIGN_IN_URL.replace("gatehousedev", self.group).replace("NAME", site["name"]):
                return copy.deepcopy(self.sign_in.get(site["name"], sign_in_settings(platform={"enabled": False, "runtimeVersion": "~1"})))
        for server in [one for one in self.resources if one["type"].lower() == "microsoft.dbforpostgresql/flexibleservers"]:
            if url == FIREWALL_URL.replace("gatehousedev", self.group).replace("NAME", server["name"]):
                return {"value": copy.deepcopy(self.firewalls.get(server["name"], [AZURE_SERVICES]))}
        if url == ASSIGNMENTS_URL.replace("gatehousedev", self.group):
            return {"value": copy.deepcopy(self.assignments)}
        if url == DEFINITIONS_URL.replace("gatehousedev", self.group):
            return {"value": copy.deepcopy(self.definitions)}
        for workspace, tables in self.tables.items():
            if url == TABLES_URL.replace("gatehousedev", self.group).replace("gatehouselogs", workspace):
                return {"value": copy.deepcopy(tables)}
        raise check.CannotRead("(ResourceGroupNotFound) Resource group could not be found.")

    def shown(self, name, kind):
        """One resource by its name and its type, as `az resource show` finds it."""
        for one in self.resources:
            if one["name"] == name and one["type"].lower() == kind.lower():
                return one
        raise check.CannotRead("(ResourceNotFound) The resource was not found.")

    @staticmethod
    def held(store, key):
        if key not in store:
            raise check.CannotRead("(ResourceNotFound) The resource was not found.")
        return store[key]

    @staticmethod
    def parse(arguments):
        verbs, options, index = [], {}, 0
        while index < len(arguments) and not arguments[index].startswith("-"):
            verbs.append(arguments[index])
            index += 1
        while index < len(arguments):
            options[arguments[index]] = arguments[index + 1]
            index += 2
        return tuple(verbs), options


def sign_in_settings(**properties):
    """The settings of the built-in authentication of an app as Azure Resource Manager gives
    them: one resource below the app, with what is set in its properties."""
    return {"id": f"{RG}/providers/Microsoft.Web/sites/x/config/authsettingsV2", "name": "authsettingsV2",
            "type": "Microsoft.Web/sites/config", "location": "Canada Central", "properties": properties}


def project(query, found):
    """The two forms of query the check uses, read as the Azure CLI reads them: a list of
    objects, each cut down to named paths, or one object cut down to named paths."""
    if query.startswith("[]."):
        return [project(query[3:], one) for one in found]
    if not (query.startswith("{") and query.endswith("}")):
        raise AssertionError(f"the fake does not know this query: {query}")
    cut = {}
    for part in query[1:-1].split(","):
        name, path = (piece.strip() for piece in part.split(":"))
        value = found
        for step in path.split("."):
            value = value.get(step) if isinstance(value, dict) else None
        cut[name] = value
    return cut


def rules(**more):
    held = {
        "allowedRegions": ["canadacentral", "canadaeast"],
        "withoutRegion": [],
        "processingOutside": [
            {"account": "gatehouseai", "deployment": "gatehouse-judge", "why": "No regional type for this model."},
            {"account": "gatehouseai", "deployment": "text-embedding-3-small", "why": "Public texts only."},
        ],
        "retentionDays": {"runs": 0, "timeline": 0, "deliveryIds": 7, "messages": 14, "logs": 30,
                          "evidenceWriteOnce": 365, "evidenceSoftDelete": 30},
        "logTablesKeptLonger": [
            {"table": "Usage", "days": 90, "why": "Azure keeps it at least 90 days by itself."},
            {"table": "AzureActivity", "days": 90, "why": "Azure keeps it at least 90 days by itself."},
        ],
        "keysAllowed": [
            {"name": "gatehouselogs", "type": "Microsoft.OperationalInsights/workspaces", "what": "a shared key",
             "why": "The environment sends its logs with this key."},
        ],
        "oldestTls": "1.2",
        "access": {
            "roles": [
                {"who": "gatehouseid", "role": "Azure Service Bus Data Receiver",
                 "on": "Microsoft.ServiceBus/namespaces/gatehousesb", "why": "The hub takes its work from the queue."},
                {"who": "gatehouse-deploy", "role": "Contributor", "on": "the resource group", "why": "The pipeline deploys."},
                {"who": "identity of gatehouseai", "role": "Reader", "on": "the resource group", "why": "The account reads its project."},
                {"who": f"user {mark(OWNER)}", "role": "Owner", "on": "the subscription", "why": "The owner of the subscription."},
            ],
            "cosmosDataRoles": [
                {"who": "gatehouseid", "role": "Cosmos DB Built-in Data Contributor", "on": "dbs/gatehouse/colls/runs",
                 "why": "The hub writes run records."},
                {"who": "gatehouseid", "role": "Gatehouse timeline writer", "on": "dbs/gatehouse/colls/traceability",
                 "why": "The hub adds entries to the timeline and can do nothing else there."},
            ],
            "cosmosCustomRoles": [
                {"role": "Gatehouse timeline writer", "allows": [READ_METADATA, CREATE_ITEMS], "why": "Create and nothing else."},
            ],
            # The one app of the fake holds no identity, so the rules name none for it. The part
            # on who an app signs in as has tests of its own, which give an app its identity.
            "runsAs": [],
            # The fake holds no Function app, and one a test adds holds no Function unless the
            # test gives it some: the part on what starts a Function has tests of its own.
            "functions": [],
            # The fake holds no Function app. For one a test adds, a look fills in that it asks
            # for no sign in, as an app does on which nobody set one: the part on the sign in
            # has tests of its own, which give their rules themselves.
            "signIn": [],
        },
    }
    held.update(more)
    return held


def access(roles=None, data=None, custom=None, runs=None, functions=None, sign_in=None):
    held = copy.deepcopy(rules()["access"])
    if functions is not None:
        held["functions"] = functions
    if sign_in is not None:
        held["signIn"] = sign_in
    if roles is not None:
        held["roles"] = roles
    if data is not None:
        held["cosmosDataRoles"] = data
    if custom is not None:
        held["cosmosCustomRoles"] = custom
    if runs is not None:
        held["runsAs"] = runs
    return held


def days(**more):
    held = rules()["retentionDays"]
    held.update(more)
    return held


def open_to(azure, group=GROUP):
    """Rules for the network that accept from each resource of a fake exactly what it takes,
    so that a test of another part is not red for the network. The part on the network has
    tests of its own, which give their rules themselves."""
    probe, accepted = copy.deepcopy(azure), []
    for one in probe.resources:
        if one["type"].lower() in check.NOTHING_TO_OPEN:
            continue
        try:
            way, _ = check.network_of(probe, group, one["name"], one["type"])
        except check.CannotRead:
            continue
        if way in check.NETWORK_WAYS:
            accepted.append({"name": one["name"], "type": one["type"], "what": way, "why": "A test of another part."})
    return accepted


def asks_for_no_sign_in(azure):
    """Rules that say of each Function app of a fake that it asks for no sign in, which is what
    an app answers on which nobody set one, so that a test of another part is not red for it."""
    return [{"app": one["name"], "asks": check.NO_SIGN_IN_ASKED, "why": "A test of another part."}
            for one in azure.resources if one["type"].lower() == "microsoft.web/sites"]


def look(azure=None, held=None, group=GROUP, sign_in_filled=True):
    azure = azure or FakeAzure()
    held = held or rules()
    if "networkAllowed" not in held:
        held = dict(held, networkAllowed=open_to(azure, group))
    if sign_in_filled and isinstance(held.get("access"), dict) and held["access"].get("signIn") == []:
        held = dict(held, access=dict(held["access"], signIn=asks_for_no_sign_in(azure)))
    said = []
    code = check.run(check.check_request({"reason": REASON}), check.check_rules(held), group, azure, said.append)
    return code, said, azure


# The start of the line of the default of the log workspace, and of the line of its tables.
DEFAULT = "logs | rules: 30 day(s) | live: workspace gatehouselogs keeps"
TABLES = "logs | rules: 30 day(s) | live: 14 table(s) of workspace gatehouselogs keep"


def notes(said):
    """The notes of a check, without the ones every check says: what its keys part, its part on
    TLS and its access part do not read, and the resources for which the part on TLS reads no
    setting."""
    always = (check.NOT_READ_HERE, check.KEYS_NOT_READ_HERE, check.TLS_NOT_READ_HERE, check.NETWORK_NOT_READ_HERE,
              check.SIGN_IN_NOT_READ_HERE)
    return [text for text in said if "note:" in text and text not in always
            and "this check reads no setting for the oldest TLS" not in text and "takes no call of its own" not in text
            and "holds no identity, so it signs in to nothing as itself" not in text
            and "holds no Function." not in text and "the resource group holds no Function app" not in text]


def part(said, head):
    """The lines of one part of the check: from the heading that starts with these words to the
    next heading. A resource has a line in more than one part."""
    starts = [index for index, text in enumerate(said) if text.startswith(head)]
    if len(starts) != 1:
        raise AssertionError(f"{len(starts)} heading(s) start with {head!r}: {said}")
    lines = []
    for text in said[starts[0] + 1:]:
        if not text.startswith("  "):
            break
        lines.append(text)
    return lines


def line(said, start):
    found = [text for text in said if text.strip().startswith(start)]
    if len(found) != 1:
        raise AssertionError(f"{len(found)} line(s) start with {start!r}: {said}")
    return found[0]


class RulesFile(unittest.TestCase):
    def refuse(self, held, words):
        with self.assertRaises(SystemExit) as stopped:
            check.check_rules(held)
        self.assertIn(words, str(stopped.exception))

    def test_the_rules_in_the_repository_are_valid_rules(self):
        held = check.load_rules(ROOT / "rules" / "data-rules.json")
        self.assertEqual(["canadacentral", "canadaeast"], held["allowedRegions"])
        self.assertEqual(list(check.STORES), list(held["retentionDays"]))

    def test_every_store_has_a_rule_and_nothing_is_filled_in(self):
        for store in check.STORES:
            held = rules()
            del held["retentionDays"][store]
            self.refuse(held, f"Missing: {store}")
        held = rules()
        del held["retentionDays"]
        self.refuse(held, "how many days each store keeps")

    def test_a_store_the_check_cannot_read_is_not_taken(self):
        self.refuse(rules(retentionDays=days(backups=7)), "a store the check does not know: backups")

    def test_days_are_whole_numbers_from_zero(self):
        for wrong in (-1, 1.5, "7", None, True):
            self.refuse(rules(retentionDays=days(runs=wrong)), "must be a whole number, 0 or more")
        self.assertEqual(0, check.check_rules(rules(retentionDays=days(messages=0)))["retentionDays"]["messages"])

    def test_days_no_template_could_deploy_are_refused(self):
        # The Bicep files deploy the days of the rules as they are (tests/process/test_retention_templates.py).
        self.refuse(rules(retentionDays=days(logs=0)), "The days of logs must be 30 or more and 730 or fewer")
        self.refuse(rules(retentionDays=days(logs=731)), "The days of logs must be 30 or more and 730 or fewer")
        self.refuse(rules(retentionDays=days(evidenceWriteOnce=0)), "The days of evidenceWriteOnce must be 1 or more")
        self.refuse(rules(retentionDays=days(evidenceSoftDelete=366)), "The days of evidenceSoftDelete must be 1 or more and 365 or fewer")
        for store in ("runs", "timeline", "deliveryIds", "messages"):
            self.assertEqual(0, check.check_rules(rules(retentionDays=days(**{store: 0})))["retentionDays"][store])

    def test_a_region_is_written_as_azure_names_it(self):
        for wrong in ("Canada Central", "canada-central", "CanadaCentral", "", 7):
            self.refuse(rules(allowedRegions=[wrong]), "as Azure names it")
        self.refuse(rules(allowedRegions=[]), "at least one allowed region")
        self.refuse(rules(allowedRegions="canadacentral"), "at least one allowed region")
        self.refuse(rules(allowedRegions=["canadaeast", "canadaeast"]), "twice")

    def test_an_exception_says_what_it_is_for_and_why(self):
        self.refuse(rules(processingOutside=[{"account": "a", "deployment": "d"}]), "account, deployment, why")
        self.refuse(rules(processingOutside=[{"account": "a", "deployment": "d", "why": "  "}]), "has no why")
        self.refuse(rules(processingOutside=[{"account": "a", "deployment": "d", "why": "x", "until": "2027"}]), "nothing else")
        self.refuse(rules(processingOutside={"account": "a"}), "must be a list")
        self.refuse(rules(withoutRegion=[{"type": "Microsoft.Insights/actionGroups", "why": "x"}]), "name, type, why")
        self.refuse(rules(withoutRegion=[{"name": "Smart Detection", "type": "", "why": "x"}]), "has no type")
        self.refuse(rules(withoutRegion=[{"name": " ", "type": "Microsoft.Insights/actionGroups", "why": "x"}]), "has no name")

    def test_an_exception_is_written_once(self):
        twice = {"account": "a", "deployment": "d", "why": "x"}
        self.refuse(rules(processingOutside=[twice, dict(twice, why="y")]), "accept a model deployment twice")
        self.refuse(rules(withoutRegion=[{"name": "n", "type": "A/b", "why": "x"}, {"name": "n", "type": "a/B", "why": "y"}]), "without a region twice")
        two = rules(withoutRegion=[{"name": "n", "type": "A/b", "why": "x"}, {"name": "m", "type": "A/b", "why": "y"}])
        self.assertEqual(2, len(check.check_rules(two)["withoutRegion"]))

    def test_a_key_the_check_does_not_know_stops_it(self):
        self.refuse(rules(allowedRegion=["canadacentral"]), "does not know: allowedRegion")
        self.refuse([], "must be an object")
        # A part written almost like one the check knows is not taken for it: the rule it
        # was meant to be would not be held, and nobody would see that.
        for almost in ("logTables", "logTablesKeptLonger ", "logtableskeptlonger", "tablesKeptLonger", "retention", "keys", "regions"):
            self.refuse(rules(**{almost: []}), f"does not know: {almost}")
        self.assertEqual(
            ["access", "allowedRegions", "keysAllowed", "logTablesKeptLonger", "networkAllowed", "oldestTls", "processingOutside", "retentionDays",
             "withoutRegion"],
            sorted(check.check_rules(rules())))

    def test_the_lists_of_exceptions_may_be_left_out(self):
        held = rules()
        del held["withoutRegion"], held["processingOutside"], held["keysAllowed"], held["logTablesKeptLonger"]
        self.assertEqual([], check.check_rules(held)["processingOutside"])
        self.assertEqual([], check.check_rules(held)["keysAllowed"])
        self.assertEqual([], check.check_rules(held)["logTablesKeptLonger"])

    def test_a_table_of_the_logs_is_accepted_by_its_name_its_days_and_a_reason(self):
        whole = {"table": "Usage", "days": 90, "why": "Azure keeps it longer by itself."}
        self.assertEqual([whole], check.check_rules(rules(logTablesKeptLonger=[whole]))["logTablesKeptLonger"])
        self.refuse(rules(logTablesKeptLonger={"Usage": 90}), "logTablesKeptLonger must be a list")
        for wrong in ({"table": "Usage", "days": 90}, dict(whole, more="x"), "Usage", ["Usage", 90, "x"]):
            self.refuse(rules(logTablesKeptLonger=[wrong]), "holds table, days, why, and nothing else")
        for field in ("table", "why"):
            for empty in ("", "  ", None, 7):
                self.refuse(rules(logTablesKeptLonger=[dict(whole, **{field: empty})]), f"has no {field}")

    def test_a_table_is_accepted_only_for_more_days_than_the_rule_of_the_logs(self):
        whole = {"table": "Usage", "days": 90, "why": "x"}
        # The rule of the logs is 30 days here. A table kept as long as the rule, or shorter,
        # needs no acceptance, and one would hide a table that should follow the rule.
        for wrong in (30, 29, 0, -1, "90", 90.0, True, None):
            self.refuse(rules(logTablesKeptLonger=[dict(whole, days=wrong)]), "a whole number above 30: Usage has")
        self.assertEqual(31, check.check_rules(rules(logTablesKeptLonger=[dict(whole, days=31)]))["logTablesKeptLonger"][0]["days"])
        # When the rule of the logs goes up to the days of the table, the acceptance is of no use any more.
        self.refuse(rules(retentionDays=days(logs=90)), "a whole number above 90: Usage has 90")
        held = rules(retentionDays=days(logs=89))
        self.assertEqual(2, len(check.check_rules(held)["logTablesKeptLonger"]))

    def test_a_table_of_the_logs_is_accepted_once(self):
        whole = {"table": "Usage", "days": 90, "why": "x"}
        self.refuse(rules(logTablesKeptLonger=[whole, dict(whole, days=120)]), "name a table of the logs twice")
        self.refuse(rules(logTablesKeptLonger=[whole, dict(whole, table="usage ")]), "name a table of the logs twice")

    def test_a_way_into_one_resource_is_accepted_by_name_type_and_what_it_is_with_a_reason(self):
        whole = {"name": "gatehouselogs", "type": "Microsoft.OperationalInsights/workspaces", "what": "a shared key", "why": "x"}
        self.assertEqual([whole], check.check_rules(rules(keysAllowed=[whole]))["keysAllowed"])
        for field in whole:
            less = dict(whole)
            del less[field]
            self.refuse(rules(keysAllowed=[less]), "each entry of keysAllowed holds name, type, what, why")
            self.refuse(rules(keysAllowed=[dict(whole, **{field: " "})]), f"an entry of keysAllowed has no {field}")
        self.refuse(rules(keysAllowed={}), "keysAllowed must be a list")
        self.refuse(rules(keysAllowed=[whole, dict(whole, why="y")]), "accept the same way into a resource twice")
        self.refuse(rules(keysAllowed=[whole, dict(whole, type=whole["type"].upper())]), "accept the same way into a resource twice")
        # Two ways into one resource are two entries, each with its reason.
        storage = {"name": "gatehousest", "type": "Microsoft.Storage/storageAccounts", "what": "a shared key", "why": "x"}
        held = check.check_rules(rules(keysAllowed=[storage, dict(storage, what=check.NO_SIGN_IN)]))["keysAllowed"]
        self.assertEqual(["a shared key", "a read without a sign in"], [entry["what"] for entry in held])

    def test_the_rules_accept_only_a_way_the_check_knows_for_that_type(self):
        for kind, what in (("Microsoft.OperationalInsights/workspaces", "a key"), ("Microsoft.Cache/redis", "a key"),
                           ("Microsoft.Web/serverFarms", "a key"), ("Microsoft.Storage/storageAccounts", "A shared key"),
                           (SITE, "a function key"), (ENVIRONMENT, "a shared key"), (APP, "a password")):
            self.refuse(rules(keysAllowed=[{"name": "x", "type": kind, "what": what, "why": "y"}]),
                        f"a way the check does not know for that type (keysAllowed): {what!r} for {kind}. It knows: ")
        self.refuse(rules(keysAllowed=[{"name": "x", "type": "Microsoft.Cache/redis", "what": "a key", "why": "y"}]), "It knows: none.")
        self.refuse(rules(keysAllowed=[{"name": "x", "type": "Microsoft.Storage/storageAccounts", "what": "a key", "why": "y"}]),
                    "It knows: a shared key, a read without a sign in.")
        for kind, what in ((SITE, "its access keys"), (ENVIRONMENT, "the shared key of a log workspace"), (APP, "a secret"),
                           ("microsoft.keyvault/VAULTS", "an access policy")):
            check.check_rules(rules(keysAllowed=[{"name": "x", "type": kind, "what": what, "why": "y"}]))


class RequestFile(unittest.TestCase):
    def refuse(self, held, words):
        with self.assertRaises(SystemExit) as stopped:
            check.check_request(held)
        self.assertIn(words, str(stopped.exception))

    def test_the_request_in_the_repository_is_a_valid_request(self):
        self.assertTrue(check.load_request(ROOT / "ops" / "data-check.json")["reason"])

    def test_a_request_says_why(self):
        self.refuse({}, "give a reason")
        self.refuse({"reason": "  "}, "give a reason")
        self.refuse({"reason": 7}, "give a reason")
        self.refuse([], "must be an object")

    def test_a_request_holds_nothing_else(self):
        self.refuse({"reason": REASON, "group": "another"}, "does not know: group")


class Regions(unittest.TestCase):
    def test_every_resource_in_an_allowed_region_is_as_the_rules_say(self):
        code, said, _ = look()
        self.assertEqual(0, code)
        self.assertIn("RESOURCES: 6, each with its type and its region.", said)
        self.assertEqual(
            "  gatehousecosmos | Microsoft.DocumentDB/databaseAccounts | canadaeast | as the rules say",
            line(part(said, "RESOURCES"), "gatehousecosmos |"))

    def test_the_resources_are_said_in_the_order_of_their_type_and_their_name(self):
        _, said, _ = look()
        start = said.index("RESOURCES: 6, each with its type and its region.")
        names = [text.strip().split(" | ")[0] for text in said[start + 1:start + 7]]
        self.assertEqual(["gatehouse-hub", "gatehouseai", "gatehousecs", "gatehousecosmos", "gatehouselogs", "gatehousesb"], names)

    def test_a_resource_in_another_region_is_said_with_the_regions_the_rules_allow(self):
        azure = FakeAzure()
        azure.resources.append(resource("gatehousesearch", "Microsoft.Search/searchServices", "eastus2"))
        code, said, _ = look(azure)
        self.assertEqual(1, code)
        self.assertEqual(
            "  gatehousesearch | Microsoft.Search/searchServices | eastus2 | DIFFERS: the rules allow canadacentral, canadaeast",
            line(part(said, "RESOURCES"), "gatehousesearch |"))

    def test_only_the_regions_of_the_rules_are_allowed(self):
        code, said, _ = look(held=rules(allowedRegions=["canadacentral"]))
        self.assertEqual(1, code)
        self.assertIn("DIFFERS: the rules allow canadacentral", line(part(said, "RESOURCES"), "gatehousecosmos |"))
        self.assertIn("as the rules say", line(part(said, "RESOURCES"), "gatehouse-hub |"))

    def test_a_region_is_read_as_azure_names_it_whatever_the_letters(self):
        azure = FakeAzure()
        azure.resources[1]["location"] = "Canada Central"
        code, said, _ = look(azure)
        self.assertEqual(0, code)
        self.assertIn("| canadacentral | as the rules say", line(part(said, "RESOURCES"), "gatehousesb |"))

    def test_a_resource_without_a_region_is_fine_only_when_the_rules_name_it(self):
        for nowhere in ("global", "Global", "", None):
            azure = FakeAzure()
            azure.resources.append(resource("Smart Detection", "Microsoft.Insights/actionGroups", nowhere))
            code, said, _ = look(azure)
            self.assertEqual(1, code)
            self.assertIn("DIFFERS: it has no region, and the rules do not name it", line(part(said, "RESOURCES"), "Smart Detection |"))

            named = rules(withoutRegion=[{
                "name": "Smart Detection", "type": "microsoft.insights/actiongroups",
                "why": "It holds an address list and no data of a system."}])
            code, said, _ = look(azure, named)
            self.assertEqual(0, code)
            self.assertEqual([], notes(part(said, "RESOURCES")))
            self.assertTrue(line(part(said, "RESOURCES"), "Smart Detection |").endswith(
                " | the rules name this resource as one without a region: It holds an address list and no data of a system. | as the rules say"))

    def test_a_resource_without_a_region_is_named_by_its_name_and_its_type(self):
        named = rules(withoutRegion=[{"name": "Smart Detection", "type": "Microsoft.Insights/actionGroups", "why": "x"}])
        for name, kind in (("Another group", "Microsoft.Insights/actionGroups"),
                           ("smart detection", "Microsoft.Insights/actionGroups"),
                           ("Smart Detection", "Microsoft.Insights/webhooks")):
            azure = FakeAzure()
            azure.resources.append(resource(name, kind, "global"))
            code, said, _ = look(azure, named)
            self.assertEqual(1, code, (name, kind))
            self.assertIn("DIFFERS: it has no region, and the rules do not name it", line(part(said, "RESOURCES"), f"{name} |"))

    def test_a_named_resource_is_not_excused_from_a_region_that_is_not_allowed(self):
        azure = FakeAzure()
        azure.resources.append(resource("Smart Detection", "Microsoft.Insights/actionGroups", "eastus"))
        named = rules(withoutRegion=[{"name": "Smart Detection", "type": "Microsoft.Insights/actionGroups", "why": "x"}])
        code, said, _ = look(azure, named)
        self.assertEqual(1, code)
        self.assertIn("DIFFERS: the rules allow", line(part(said, "RESOURCES"), "Smart Detection |"))

    def test_a_named_resource_nobody_holds_is_a_note_and_not_a_failure(self):
        named = rules(withoutRegion=[{"name": "Smart Detection", "type": "Microsoft.Insights/actionGroups", "why": "x"}])
        code, said, _ = look(held=named)
        self.assertEqual(0, code)
        self.assertIn(
            "  note: the rules name a resource without a region that the resource group does not hold: "
            "Smart Detection (microsoft.insights/actiongroups)", said)


class Deployments(unittest.TestCase):
    def test_a_global_deployment_the_rules_accept_is_said_with_the_reason(self):
        code, said, _ = look()
        self.assertEqual(0, code)
        self.assertEqual(
            "  gatehouseai/gatehouse-judge | gpt-5.4-mini 2026-03-17 | GlobalStandard | a prompt may be processed in any Azure region. "
            "The rules accept that for this deployment: No regional type for this model. | as the rules say",
            line(said, "gatehouseai/gatehouse-judge |"))

    def test_a_global_deployment_the_rules_do_not_accept_is_red(self):
        held = rules()
        held["processingOutside"].pop(0)
        code, said, _ = look(held=held)
        self.assertEqual(1, code)
        self.assertIn(
            "DIFFERS: a prompt may be processed in any Azure region, and the rules do not accept that for this deployment",
            line(said, "gatehouseai/gatehouse-judge |"))
        self.assertIn("as the rules say", line(said, "gatehouseai/text-embedding-3-small |"))

    def test_an_exception_is_for_one_deployment_of_one_account(self):
        azure = FakeAzure()
        azure.resources.append(resource("otherai", "Microsoft.CognitiveServices/accounts"))
        azure.deployments["otherai"] = [deployment("gatehouse-judge", "GlobalStandard")]
        code, said, _ = look(azure)
        self.assertEqual(1, code)
        self.assertIn("the rules do not accept that", line(said, "otherai/gatehouse-judge |"))
        self.assertIn("as the rules say", line(said, "gatehouseai/gatehouse-judge |"))

    def test_a_deployment_in_the_geography_needs_no_exception(self):
        for kind in ("Standard", "ProvisionedManaged"):
            azure = FakeAzure()
            azure.deployments["gatehouseai"] = [deployment("judge-in-canada", kind, "gpt-4.1-mini", "2025-04-14")]
            code, said, _ = look(azure, rules(processingOutside=[]))
            self.assertEqual(0, code)
            self.assertEqual(
                f"  gatehouseai/judge-in-canada | gpt-4.1-mini 2025-04-14 | {kind} | a prompt is processed in the geography of the account | as the rules say",
                line(said, "gatehouseai/judge-in-canada |"))

    def test_every_type_that_may_leave_needs_an_exception(self):
        for kind, where in check.MAY_LEAVE.items():
            azure = FakeAzure()
            azure.deployments["gatehouseai"] = [deployment("another", kind)]
            code, said, _ = look(azure)
            self.assertEqual(1, code, kind)
            self.assertIn(f"a prompt may be processed in {where}, and the rules do not accept", line(said, "gatehouseai/another |"))

    def test_a_type_the_check_does_not_know_is_never_taken_as_fine(self):
        for kind in ("CanadaStandard", "globalstandard", "", None):
            azure = FakeAzure()
            azure.deployments["gatehouseai"] = [deployment("gatehouse-judge", kind)]
            code, said, _ = look(azure)
            self.assertEqual(1, code, kind)
            self.assertIn("DIFFERS: a deployment type this check does not know", line(said, "gatehouseai/gatehouse-judge |"))

    def test_the_types_are_the_sku_codes_of_microsoft_learn(self):
        # "Deployment types for Microsoft Foundry Models", the table of SKU codes, read 11 November 2026.
        geography = {"Standard", "ProvisionedManaged"}
        elsewhere = {"GlobalStandard", "GlobalProvisionedManaged", "GlobalBatch", "DataZoneStandard",
                     "DataZoneProvisionedManaged", "DataZoneBatch", "DeveloperTier"}
        self.assertEqual(geography, set(check.IN_THE_GEOGRAPHY))
        self.assertEqual(elsewhere, set(check.MAY_LEAVE))

    def test_an_exception_for_a_deployment_that_is_not_there_is_a_note(self):
        azure = FakeAzure()
        azure.deployments["gatehouseai"] = [deployment("gatehouse-judge", "Standard")]
        code, said, _ = look(azure)
        self.assertEqual(0, code)
        self.assertIn(
            "  note: the rules accept processing outside for a deployment that is not there, or that stays in the geography now: "
            "gatehouseai/gatehouse-judge", said)
        self.assertIn(
            "  note: the rules accept processing outside for a deployment that is not there, or that stays in the geography now: "
            "gatehouseai/text-embedding-3-small", said)

    def test_the_deployments_of_every_ai_account_are_asked_for_and_of_nothing_else(self):
        _, _, azure = look()
        asked = [command[command.index("-n") + 1] for command in azure.asked if command[:4] == ["cognitiveservices", "account", "deployment", "list"]]
        self.assertEqual(["gatehouseai", "gatehousecs"], asked)

    def test_deployments_that_cannot_be_read_are_said_and_red(self):
        azure = FakeAzure()
        azure.broken[("cognitiveservices", "account", "deployment", "list")] = "(AuthorizationFailed) The client has no access."
        code, said, _ = look(azure)
        self.assertEqual(1, code)
        self.assertIn("  gatehouseai | its model deployments | NOT READ: (AuthorizationFailed) The client has no access.", said)


class Retention(unittest.TestCase):
    def runs(self, live, rule):
        azure = FakeAzure()
        if live is None:
            azure.containers[("gatehousecosmos", "gatehouse", "runs")]["resource"].pop("defaultTtl", None)
        else:
            azure.containers[("gatehousecosmos", "gatehouse", "runs")]["resource"]["defaultTtl"] = live
        code, said, _ = look(azure, rules(retentionDays=days(runs=rule)))
        return code, line(said, "runs |")

    def test_nothing_expires_is_what_zero_days_means(self):
        code, text = self.runs(-1, 0)
        self.assertEqual(0, code)
        self.assertEqual(
            "  runs | rules: kept until a person deletes it | live: nothing expires (container runs, time to live on with no default) | as the rules say", text)
        code, text = self.runs(None, 0)
        self.assertEqual(0, code)
        self.assertIn("live: nothing expires (container runs, time to live off) | as the rules say", text)

    def test_days_are_held_against_the_seconds_of_the_container(self):
        code, text = self.runs(30 * 86400, 30)
        self.assertEqual(0, code)
        self.assertEqual(
            "  runs | rules: 30 day(s) | live: an item is deleted 2592000 seconds after its last change (container runs) | as the rules say", text)
        for live in (30 * 86400 + 1, 29 * 86400, 30):
            code, text = self.runs(live, 30)
            self.assertEqual(1, code, live)
            self.assertIn("DIFFERS: the rules say 30 day(s)", text)

    def test_a_rule_of_days_is_not_met_by_a_container_that_keeps_everything(self):
        for live in (-1, None):
            code, text = self.runs(live, 30)
            self.assertEqual(1, code)
            self.assertIn("live: nothing expires", text)
            self.assertIn("DIFFERS: the rules say 30 day(s)", text)

    def test_a_rule_to_keep_is_not_met_by_a_container_that_deletes(self):
        code, text = self.runs(2592000, 0)
        self.assertEqual(1, code)
        self.assertIn("DIFFERS: the rules say kept until a person deletes it", text)

    def test_a_time_to_live_that_is_no_number_is_not_read(self):
        for live in ("-1", True, 1.5):
            code, text = self.runs(live, 0)
            self.assertEqual(1, code, live)
            self.assertIn("NOT READ: a time to live that is not a number", text)

    def test_each_store_reads_its_own_container(self):
        _, said, azure = look()
        self.assertIn("(container traceability, time to live off) | as the rules say", line(said, "timeline |"))
        self.assertIn("604800 seconds after its last change (container deliveries) | as the rules say", line(said, "deliveryIds |"))
        asked = [command[command.index("-n") + 1] for command in azure.asked if command[:4] == ["cosmosdb", "sql", "container", "show"]]
        self.assertEqual(["runs", "traceability", "deliveries"], asked)

    def test_the_names_are_the_ones_the_hub_and_the_intake_use(self):
        hub = (ROOT / "src" / "Gatehouse.Hub" / "HubSettings.cs").read_text(encoding="utf-8")
        intake = (ROOT / "src" / "Gatehouse.Intake" / "IntakeSettings.cs").read_text(encoding="utf-8")

        def constant(source, name):
            return re.search(rf'const string {name} = "([^"]+)"', source).group(1)

        self.assertEqual(constant(hub, "CosmosDatabase"), check.COSMOS_DATABASE)
        self.assertEqual(constant(intake, "CosmosDatabase"), check.COSMOS_DATABASE)
        self.assertEqual(constant(hub, "RunsContainer"), check.CONTAINERS["runs"])
        self.assertEqual(constant(hub, "TraceabilityContainer"), check.CONTAINERS["timeline"])
        self.assertEqual(constant(intake, "DeliveriesContainer"), check.CONTAINERS["deliveryIds"])

    def test_a_container_that_is_not_there_is_not_read(self):
        azure = FakeAzure()
        del azure.containers[("gatehousecosmos", "gatehouse", "traceability")]
        code, said, _ = look(azure)
        self.assertEqual(1, code)
        self.assertIn("NOT READ: (ResourceNotFound)", line(said, "timeline |"))
        self.assertIn("as the rules say", line(said, "runs |"))

    def test_the_check_reads_one_account_of_a_kind_and_says_when_there_are_more_or_none(self):
        azure = FakeAzure()
        azure.resources.append(resource("secondcosmos", "Microsoft.DocumentDB/databaseAccounts"))
        code, said, _ = look(azure)
        self.assertEqual(1, code)
        self.assertIn(
            "NOT READ: the resource group gatehousedev holds 2 resource(s) of type Microsoft.DocumentDB/databaseAccounts, and the check reads one",
            line(said, "runs |"))

        azure = FakeAzure()
        azure.resources = [held for held in azure.resources if held["name"] != "gatehouselogs"]
        code, said, _ = look(azure)
        self.assertEqual(1, code)
        self.assertIn("holds 0 resource(s) of type Microsoft.OperationalInsights/workspaces", line(said, "logs |"))

    def messages(self, live, rule=14):
        azure = FakeAzure()
        azure.queues["gatehousesb"][1]["defaultMessageTimeToLive"] = live
        code, said, _ = look(azure, rules(retentionDays=days(messages=rule)))
        return code, [text for text in said if text.strip().startswith("messages |")]

    def test_every_queue_is_held_against_the_days_of_the_rules(self):
        code, lines = self.messages("P14D")
        self.assertEqual(0, code)
        self.assertEqual([
            "  messages | rules: 14 day(s) | live: queue gatehouse-audit keeps a message P14D | as the rules say",
            "  messages | rules: 14 day(s) | live: queue gatehouse-work keeps a message P14D | as the rules say",
        ], lines)

    def test_one_queue_that_differs_is_named(self):
        code, lines = self.messages("P7D")
        self.assertEqual(1, code)
        self.assertIn("queue gatehouse-audit keeps a message P7D | DIFFERS: the rules say 14 day(s)", lines[0])
        self.assertIn("queue gatehouse-work keeps a message P14D | as the rules say", lines[1])

    def test_a_duration_is_held_by_its_length_and_not_by_its_spelling(self):
        for same in ("PT336H", "P13DT24H", "P14DT0H0M0S", "P13DT23H60M", "P13DT23H59M60S", "PT20160M", "PT1209600S"):
            code, _ = self.messages(same)
            self.assertEqual(0, code, same)
        for other in ("P14DT1S", "P14DT1M", "P14DT1H", "PT14H", "P1D"):
            code, _ = self.messages(other)
            self.assertEqual(1, code, other)

    def test_a_queue_that_keeps_a_message_until_it_is_read(self):
        code, lines = self.messages(FOREVER)
        self.assertEqual(1, code)
        self.assertIn("queue gatehouse-audit keeps a message until it is read | DIFFERS: the rules say 14 day(s)", lines[0])

        azure = FakeAzure()
        for queue in azure.queues["gatehousesb"]:
            queue["defaultMessageTimeToLive"] = FOREVER
        code, said, _ = look(azure, rules(retentionDays=days(messages=0)))
        self.assertEqual(0, code)
        code, lines = self.messages("P14D", rule=0)
        self.assertEqual(1, code)
        self.assertIn("DIFFERS: the rules say kept until a person deletes it", lines[0])

    def test_a_time_to_live_that_is_no_duration_is_not_read(self):
        for wrong in ("14", "", None, "P", "14 days"):
            code, lines = self.messages(wrong)
            self.assertEqual(1, code, wrong)
            self.assertIn("NOT READ: a time to live that is not a duration", lines[-1])

    def test_a_namespace_without_a_queue_is_not_read(self):
        azure = FakeAzure()
        azure.queues["gatehousesb"] = []
        code, said, _ = look(azure)
        self.assertEqual(1, code)
        self.assertIn("NOT READ: the namespace gatehousesb holds no queue", line(said, "messages |"))

    def test_the_logs_are_held_against_the_default_of_the_workspace(self):
        code, said, _ = look()
        self.assertEqual(0, code)
        self.assertEqual(
            "  logs | rules: 30 day(s) | live: workspace gatehouselogs keeps a log line 30 day(s) by default | as the rules say",
            line(said, DEFAULT))
        azure = FakeAzure()
        azure.workspaces["gatehouselogs"]["retentionInDays"] = 90
        code, said, _ = look(azure)
        self.assertEqual(1, code)
        self.assertIn("keeps a log line 90 day(s) by default | DIFFERS: the rules say 30 day(s)", line(said, DEFAULT))
        azure = FakeAzure()
        azure.workspaces["gatehouselogs"]["retentionInDays"] = None
        code, said, _ = look(azure)
        self.assertEqual(1, code)
        # A default that cannot be read: the one line of the logs says so, and the tables are not asked for.
        self.assertIn("NOT READ: a retention that is not a number of days", line(said, "logs |"))
        self.assertFalse(any(command[0] == "rest" and "/tables?" in command[-1] for command in azure.asked))

    def test_what_the_pipeline_does_not_read_is_said_with_the_command_of_the_operator(self):
        code, said, azure = look()
        self.assertEqual(0, code)
        once = line(said, "evidenceWriteOnce |")
        self.assertIn("rules: 365 day(s) | not read by the pipeline", once)
        self.assertIn(
            "az storage container immutability-policy show -g gatehouseevidence --account-name gatehouseevidence -c evidence "
            "--query \"{state:state, days:immutabilityPeriodSinceCreationInDays}\"", once)
        soft = line(said, "evidenceSoftDelete |")
        self.assertIn("rules: 30 day(s) | not read by the pipeline", soft)
        self.assertIn("az storage account blob-service-properties show -g gatehouseevidence -n gatehouseevidence", soft)
        self.assertFalse(any("gatehouseevidence" in " ".join(command) for command in azure.asked))

    def test_the_bicep_files_read_the_days_from_the_rules(self):
        # Until 11 November 2026 the Bicep files held the numbers and this test held the rules
        # against them. Now each file reads the rules: tests/process/test_retention_templates.py
        # holds that, and with the compiler what each file would deploy.
        for name in ("03-monitoring.bicep", "06-cosmos.bicep", "07-messaging.bicep", "14-evidence.bicep"):
            text = (ROOT / "infra" / name).read_text(encoding="utf-8")
            self.assertIn("loadJsonContent('../rules/data-rules.json', '$.retentionDays')", text, name)

SITE = "Microsoft.Web/sites"
ENVIRONMENT = "Microsoft.App/managedEnvironments"
APP = "Microsoft.App/containerApps"
# Each way the check knows into a resource of a kind that says it in a setting: the kind, what
# the way is, settings that shut every way of the kind, settings that leave this one way open,
# and the words of its line, shut and open.
STORAGE = "Microsoft.Storage/storageAccounts"
SHUT_STORAGE = {"allowSharedKeyAccess": False, "allowBlobPublicAccess": False}
WAYS_WITH_A_SETTING = (
    ("Microsoft.DocumentDB/databaseAccounts", "a key", {"disableLocalAuth": True}, {"disableLocalAuth": False},
     "a key does not open it (disableLocalAuth is true)", "a key opens it (disableLocalAuth is false)"),
    ("Microsoft.ServiceBus/namespaces", "a key", {"disableLocalAuth": True}, {},
     "a key does not open it (disableLocalAuth is true)", "a key opens it (disableLocalAuth is not set)"),
    ("Microsoft.EventGrid/topics", "a key", {"disableLocalAuth": True}, {"disableLocalAuth": None},
     "a key does not open it (disableLocalAuth is true)", "a key opens it (disableLocalAuth is not set)"),
    ("Microsoft.AppConfiguration/configurationStores", "a key", {"disableLocalAuth": True}, {"disableLocalAuth": False},
     "a key does not open it (disableLocalAuth is true)", "a key opens it (disableLocalAuth is false)"),
    ("Microsoft.CognitiveServices/accounts", "a key", {"disableLocalAuth": True}, {"disableLocalAuth": False},
     "a key does not open it (disableLocalAuth is true)", "a key opens it (disableLocalAuth is false)"),
    (STORAGE, "a shared key", SHUT_STORAGE, {"allowBlobPublicAccess": False},
     "a shared key does not open it (allowSharedKeyAccess is false)", "a shared key opens it (allowSharedKeyAccess is not set)"),
    (STORAGE, "a read without a sign in", SHUT_STORAGE, {"allowSharedKeyAccess": False, "allowBlobPublicAccess": True},
     "no container can be read without a sign in (allowBlobPublicAccess is false)",
     "a container can be set to be read without a sign in (allowBlobPublicAccess is true)"),
    ("Microsoft.ContainerRegistry/registries", "an admin password", {"adminUserEnabled": False}, {"adminUserEnabled": True},
     "an admin password does not open it (adminUserEnabled is false)", "an admin password opens it (adminUserEnabled is true)"),
    ("Microsoft.Insights/components", "an instrumentation key alone", {"DisableLocalAuth": True}, {"DisableLocalAuth": False},
     "an instrumentation key alone does not open it (DisableLocalAuth is true)", "an instrumentation key alone opens it (DisableLocalAuth is false)"),
    ("Microsoft.OperationalInsights/workspaces", "a shared key", {"features": {"disableLocalAuth": True}}, {"features": {}},
     "a shared key does not open it (features.disableLocalAuth is true)", "a shared key opens it (features.disableLocalAuth is not set)"),
    ("Microsoft.KeyVault/vaults", "an access policy", {"enableRbacAuthorization": True}, {"enableRbacAuthorization": False},
     "an access policy does not open it (enableRbacAuthorization is true)", "an access policy opens it (enableRbacAuthorization is false)"),
    ("Microsoft.DBforPostgreSQL/flexibleServers", "a password", {"authConfig": {"passwordAuth": "Disabled"}}, {"authConfig": {"passwordAuth": "Enabled"}},
     "a password does not open it (authConfig.passwordAuth is Disabled)", "a password opens it (authConfig.passwordAuth is Enabled)"),
)
# The stores of the prototype: what holds a record, a message, a setting, a secret, an image or
# a prompt. The rules of the repository accept a key for none of them.
STORES_OF_THE_PROTOTYPE = (
    "microsoft.documentdb/databaseaccounts", "microsoft.storage/storageaccounts", "microsoft.servicebus/namespaces",
    "microsoft.eventgrid/topics", "microsoft.appconfiguration/configurationstores", "microsoft.keyvault/vaults",
    "microsoft.dbforpostgresql/flexibleservers", "microsoft.cognitiveservices/accounts", "microsoft.containerregistry/registries")


class LogTables(unittest.TestCase):
    """The rule of the logs is held for every table of the log workspace, and not for the
    default of the workspace alone: a table can keep a line another time than the default."""

    def with_tables(self, change, held=None):
        azure = FakeAzure()
        change(azure.tables["gatehouselogs"])
        code, said, azure = look(azure, held)
        return code, [text for text in said if text.startswith("  logs |")], said, azure

    @staticmethod
    def keep(days, *names, total=None):
        def change(tables):
            for one in tables:
                if one["name"] in names:
                    one["properties"]["retentionInDays"] = days
                    one["properties"]["totalRetentionInDays"] = days if total is None else total
        return change

    def test_the_tables_that_keep_a_line_as_the_rule_says_are_one_line_with_their_count(self):
        code, said, _ = look()
        self.assertEqual(0, code)
        self.assertEqual(
            "  logs | rules: 30 day(s) | live: 14 table(s) of workspace gatehouselogs keep a line 30 day(s) | as the rules say",
            line(said, TABLES))
        # No table is named when all is as the rule says: a workspace has hundreds of them.
        self.assertNotIn("AppTraces", " ".join(said))

    def test_a_table_that_keeps_a_line_longer_is_red_and_is_named(self):
        code, logs, said, _ = self.with_tables(self.keep(90, "AppTraces"))
        self.assertEqual(1, code)
        self.assertIn(
            "  logs | rules: 30 day(s) | live: 1 table(s) of workspace gatehouselogs keep a line 90 day(s): AppTraces | "
            "DIFFERS: the rules say 30 day(s), and accept no other time for a table they do not name", logs)
        self.assertIn("  logs | rules: 30 day(s) | live: 13 table(s) of workspace gatehouselogs keep a line 30 day(s) | as the rules say", logs)
        self.assertEqual("DATA CHECK: 38 line(s) as the rules say, 1 differ, 0 not read.", said[-1])

    def test_a_table_that_keeps_a_line_shorter_is_red_too(self):
        code, logs, _, _ = self.with_tables(self.keep(4, "Heartbeat"))
        self.assertEqual(1, code)
        self.assertEqual(1, sum("keep a line 4 day(s): Heartbeat | DIFFERS: the rules say 30 day(s)" in text for text in logs))

    def test_a_workspace_as_azure_makes_it_names_the_eleven_tables_of_application_insights(self):
        code, logs, said, _ = self.with_tables(self.keep(90, *APP_TABLES))
        self.assertEqual(1, code)
        self.assertEqual(11, len(APP_TABLES))
        self.assertIn(
            "  logs | rules: 30 day(s) | live: 11 table(s) of workspace gatehouselogs keep a line 90 day(s): "
            "AppAvailabilityResults, AppBrowserTimings, AppDependencies, AppEvents, AppExceptions, AppMetrics, AppPageViews, "
            "AppPerformanceCounters, AppRequests, AppSystemEvents, AppTraces | "
            "DIFFERS: the rules say 30 day(s), and accept no other time for a table they do not name", logs)
        # Eleven tables are one line that differs, and the two the rules accept stay as they were.
        self.assertEqual("DATA CHECK: 38 line(s) as the rules say, 1 differ, 0 not read.", said[-1])
        self.assertEqual(2, sum("the rules accept that for this table" in text for text in logs))

    def test_each_number_of_days_is_a_line_of_its_own_in_the_order_of_the_days(self):
        def change(tables):
            self.keep(365, "AppRequests")(tables)
            self.keep(4, "Heartbeat")(tables)
            self.keep(120, "AppTraces", "AppEvents")(tables)
        code, logs, said, _ = self.with_tables(change)
        self.assertEqual(1, code)
        red = [text for text in logs if "DIFFERS" in text]
        self.assertEqual(3, len(red))
        self.assertIn("1 table(s) of workspace gatehouselogs keep a line 4 day(s): Heartbeat |", red[0])
        self.assertIn("2 table(s) of workspace gatehouselogs keep a line 120 day(s): AppEvents, AppTraces |", red[1])
        self.assertIn("1 table(s) of workspace gatehouselogs keep a line 365 day(s): AppRequests |", red[2])
        self.assertEqual("DATA CHECK: 38 line(s) as the rules say, 3 differ, 0 not read.", said[-1])

    def test_twelve_tables_are_named_in_a_line_and_the_rest_are_counted(self):
        self.assertEqual(12, check.TABLES_NAMED)
        names = [f"Custom{number:02d}_CL" for number in range(1, 15)]
        code, logs, _, _ = self.with_tables(lambda tables: tables.extend(table(name, 60) for name in reversed(names)))
        self.assertEqual(1, code)
        red = [text for text in logs if "DIFFERS" in text]
        self.assertEqual(1, len(red))
        self.assertIn(f"14 table(s) of workspace gatehouselogs keep a line 60 day(s): {', '.join(names[:12])} and 2 more | DIFFERS", red[0])
        self.assertNotIn("Custom13_CL", red[0])

        code, logs, _, _ = self.with_tables(lambda tables: tables.extend(table(name, 60) for name in names[:12]))
        red = [text for text in logs if "DIFFERS" in text]
        self.assertIn(f"12 table(s) of workspace gatehouselogs keep a line 60 day(s): {', '.join(names[:12])} | DIFFERS", red[0])
        self.assertNotIn("more", red[0])

    def test_the_days_a_line_is_kept_in_all_are_what_is_held(self):
        # 30 days to ask a line at once and 730 in all: the line is there for 730 days.
        code, logs, _, _ = self.with_tables(self.keep(30, "AppTraces", total=730))
        self.assertEqual(1, code)
        self.assertEqual(1, sum("1 table(s) of workspace gatehouselogs keep a line 730 day(s): AppTraces | DIFFERS" in text for text in logs))
        # Azure gives no table fewer days in all than at once. If it did, the longer time counts.
        code, logs, _, _ = self.with_tables(self.keep(90, "AppTraces", total=30))
        self.assertEqual(1, code)
        self.assertEqual(1, sum("keep a line 90 day(s): AppTraces | DIFFERS" in text for text in logs))
        # A table on a plan that has no days at once still has its days in all.
        def basic(tables):
            tables.append(table("Basic_CL", None, 30, plan="Basic"))
            tables.append(table("Long_CL", None, 365, plan="Auxiliary"))
        code, logs, _, _ = self.with_tables(basic)
        self.assertEqual(1, code)
        self.assertEqual(1, sum("15 table(s) of workspace gatehouselogs keep a line 30 day(s) | as the rules say" in text for text in logs))
        self.assertEqual(1, sum("keep a line 365 day(s): Long_CL | DIFFERS" in text for text in logs))

    def test_a_table_the_rules_accept_is_said_with_its_reason(self):
        code, said, _ = look()
        self.assertEqual(0, code)
        self.assertEqual(
            "  logs | rules: 30 day(s) | live: table Usage of workspace gatehouselogs keeps a line 90 day(s) | "
            "the rules accept that for this table: Azure keeps it at least 90 days by itself. | as the rules say",
            line(said, "logs | rules: 30 day(s) | live: table Usage"))
        self.assertIn("| as the rules say", line(said, "logs | rules: 30 day(s) | live: table AzureActivity"))
        self.assertEqual([], notes(said))

    def test_an_acceptance_is_for_one_table_by_its_name_as_azure_writes_it(self):
        held = rules(logTablesKeptLonger=[{"table": "Usage", "days": 90, "why": "x"}])
        code, said, _ = look(held=held)
        self.assertEqual(1, code)
        self.assertIn("1 table(s) of workspace gatehouselogs keep a line 90 day(s): AzureActivity | DIFFERS", " ".join(said))
        self.assertIn("table Usage of workspace gatehouselogs keeps a line 90 day(s) | the rules accept that", " ".join(said))

        held = rules(logTablesKeptLonger=[{"table": "usage", "days": 90, "why": "x"}, {"table": "AzureActivity", "days": 90, "why": "x"}])
        code, said, _ = look(held=held)
        self.assertEqual(1, code)
        self.assertIn("1 table(s) of workspace gatehouselogs keep a line 90 day(s): Usage | DIFFERS", " ".join(said))
        self.assertEqual(["  note: the rules accept a longer time for a table of the logs that is not there, or that keeps a line as "
                          "the rule says now: usage"], notes(said))

    def test_an_acceptance_is_for_the_days_it_names(self):
        code, logs, said, _ = self.with_tables(self.keep(120, "Usage"))
        self.assertEqual(1, code)
        self.assertIn(
            "  logs | rules: 30 day(s) | live: table Usage of workspace gatehouselogs keeps a line 120 day(s) | "
            "DIFFERS: the rules accept 90 day(s) for this table", logs)
        # The table is said once, and it is not a note: the rules name it.
        self.assertEqual(1, sum("Usage" in text for text in said))

    def test_an_acceptance_nobody_needs_is_a_note_and_not_a_failure(self):
        code, _, said, _ = self.with_tables(lambda tables: tables.remove(next(one for one in tables if one["name"] == "Usage")))
        self.assertEqual(0, code)
        self.assertEqual(["  note: the rules accept a longer time for a table of the logs that is not there, or that keeps a line as "
                          "the rule says now: Usage"], notes(said))

        code, logs, said, _ = self.with_tables(self.keep(30, "Usage", "AzureActivity"))
        self.assertEqual(0, code)
        self.assertIn("  logs | rules: 30 day(s) | live: 16 table(s) of workspace gatehouselogs keep a line 30 day(s) | as the rules say", logs)
        self.assertEqual(2, len(notes(said)))
        self.assertIn("AzureActivity", notes(said)[0])
        self.assertIn("Usage", notes(said)[1])

    def test_a_table_whose_time_is_not_a_number_of_days_is_not_read(self):
        for wrong in (None, "30", True, -1, 30.0, [30]):
            with self.subTest(wrong=wrong):
                def change(tables, wrong=wrong):
                    tables[0]["properties"]["totalRetentionInDays"] = wrong
                code, logs, said, _ = self.with_tables(change)
                self.assertEqual(1, code)
                self.assertIn(
                    "  logs | rules: 30 day(s) | 1 table(s) of workspace gatehouselogs: AppAvailabilityResults | "
                    "NOT READ: the time a table keeps a line is not a number of days", logs)
                self.assertEqual("DATA CHECK: 38 line(s) as the rules say, 0 differ, 1 not read.", said[-1])
        # A table with no settings at all, and one that is not a table.
        def broken(tables):
            del tables[0]["properties"]
            tables.append(None)
        code, logs, _, _ = self.with_tables(broken)
        self.assertEqual(1, code)
        self.assertEqual(1, sum("2 table(s) of workspace gatehouselogs: AppAvailabilityResults, None | NOT READ" in text for text in logs))

    def test_tables_that_are_not_read_are_named_up_to_twelve(self):
        names = [f"Odd{number:02d}_CL" for number in range(1, 14)]
        code, logs, _, _ = self.with_tables(lambda tables: tables.extend(table(name, 30, "?") for name in names))
        self.assertEqual(1, code)
        self.assertEqual(1, sum(f"13 table(s) of workspace gatehouselogs: {', '.join(names[:12])} and 1 more | NOT READ" in text for text in logs))

    def test_a_workspace_that_answers_with_no_table_is_not_taken_as_fine(self):
        code, logs, said, _ = self.with_tables(lambda tables: tables.clear())
        self.assertEqual(1, code)
        self.assertIn(
            "  logs | rules: 30 day(s) | the tables of workspace gatehouselogs | "
            "NOT READ: the workspace answered with no table. An empty answer is not taken as fine", logs)
        self.assertEqual("DATA CHECK: 35 line(s) as the rules say, 0 differ, 1 not read.", said[-1])

    def test_tables_that_cannot_be_read_are_said_and_red(self):
        azure = FakeAzure()
        azure.broken[TABLES_URL] = "(AuthorizationFailed) The client has no access."
        code, said, _ = look(azure)
        self.assertEqual(1, code)
        self.assertIn(
            "  logs | rules: 30 day(s) | the tables of workspace gatehouselogs | NOT READ: (AuthorizationFailed) The client has no access.", said)
        # The default of the workspace was read and is still said.
        self.assertIn("| as the rules say", line(said, DEFAULT))
        for answer in ({"value": "x"}, [], None, {"tables": []}):
            azure = FakeAzure()
            azure.pages[TABLES_URL] = answer
            code, said, _ = look(azure)
            self.assertEqual(1, code, answer)
            self.assertIn("the tables of workspace gatehouselogs | NOT READ: an answer that is not a list of values", " ".join(said))

    def test_the_tables_are_read_page_after_page(self):
        azure = FakeAzure()
        second = "https://management.azure.com/next?page=2"
        tables = azure.tables["gatehouselogs"]
        azure.pages[TABLES_URL] = {"value": tables[:5], "nextLink": second}
        azure.pages[second] = {"value": tables[5:] + [table("Late_CL", 400)]}
        code, said, azure = look(azure)
        self.assertEqual(1, code)
        self.assertIn("1 table(s) of workspace gatehouselogs keep a line 400 day(s): Late_CL | DIFFERS", " ".join(said))
        self.assertIn("14 table(s) of workspace gatehouselogs keep a line 30 day(s) | as the rules say", " ".join(said))
        urls = [command[command.index("--url") + 1] for command in azure.asked if command[0] == "rest"]
        self.assertEqual([TABLES_URL, second], urls[:2])

    def test_the_tables_are_asked_of_the_workspace_the_resource_group_holds(self):
        azure = FakeAzure()
        azure.resources[2]["name"] = "otherlogs"
        azure.workspaces = {"otherlogs": azure.workspaces["gatehouselogs"]}
        azure.tables = {"otherlogs": azure.tables["gatehouselogs"] + [table("Late_CL", 400)]}
        _, said, azure = look(azure)
        urls = [command[command.index("--url") + 1] for command in azure.asked if command[0] == "rest"]
        self.assertEqual(TABLES_URL.replace("gatehouselogs", "otherlogs"), urls[0])
        self.assertIn("{subscriptionId}", urls[0])
        self.assertIn("1 table(s) of workspace otherlogs keep a line 400 day(s): Late_CL | DIFFERS", " ".join(said))
        self.assertTrue(all(command[command.index("--method") + 1] == "get" for command in azure.asked if command[0] == "rest"))

    def test_a_changed_rule_is_held_for_the_default_and_for_every_table(self):
        held = rules(retentionDays=days(logs=31))
        code, said, _ = look(held=held)
        self.assertEqual(1, code)
        logs = [text for text in said if text.startswith("  logs |")]
        self.assertEqual(4, len(logs))
        self.assertEqual(
            "  logs | rules: 31 day(s) | live: workspace gatehouselogs keeps a log line 30 day(s) by default | DIFFERS: the rules say 31 day(s)",
            logs[0])
        self.assertIn(
            "  logs | rules: 31 day(s) | live: 14 table(s) of workspace gatehouselogs keep a line 30 day(s): AppAvailabilityResults, "
            "AppBrowserTimings, AppDependencies, AppEvents, AppExceptions, AppMetrics, AppPageViews, AppPerformanceCounters, AppRequests, "
            "AppSystemEvents, AppTraces, ContainerAppConsoleLogs_CL and 2 more | DIFFERS: the rules say 31 day(s), and accept no other time "
            "for a table they do not name", logs)
        self.assertEqual(2, sum("the rules accept that for this table" in text and text.endswith("| as the rules say") for text in logs))

        azure = FakeAzure()
        azure.workspaces["gatehouselogs"]["retentionInDays"] = 31
        self.keep(31, *[one["name"] for one in azure.tables["gatehouselogs"] if one["name"] not in ("Usage", "AzureActivity")])(azure.tables["gatehouselogs"])
        code, said, _ = look(azure, held)
        self.assertEqual(0, code)
        self.assertIn("  logs | rules: 31 day(s) | live: 14 table(s) of workspace gatehouselogs keep a line 31 day(s) | as the rules say", said)


class ThirtyDays(unittest.TestCase):
    """A workspace set to 30 days may keep a line 31 days, unless one setting of its features
    is true (Microsoft Learn, Manage data retention in a Log Analytics workspace)."""

    def default(self, features, live=30, rule=30):
        azure = FakeAzure()
        azure.workspaces["gatehouselogs"]["retentionInDays"] = live
        if features is None:
            del azure.workspaces["gatehouselogs"]["features"]
        else:
            azure.workspaces["gatehouselogs"]["features"] = features
        for one in azure.tables["gatehouselogs"]:
            if one["name"] not in ("Usage", "AzureActivity"):
                one["properties"]["retentionInDays"] = one["properties"]["totalRetentionInDays"] = live
        code, said, _ = look(azure, rules(retentionDays=days(logs=rule)))
        return code, line(said, f"logs | rules: {rule} day(s) | live: workspace gatehouselogs keeps")

    def test_thirty_days_are_exact_only_with_the_setting(self):
        self.assertEqual("immediatePurgeDataOn30Days", check.AT_ONCE)
        code, text = self.default({"immediatePurgeDataOn30Days": True})
        self.assertEqual(0, code)
        self.assertTrue(text.endswith("keeps a log line 30 day(s) by default | as the rules say"), text)
        for features in (None, {}, {"immediatePurgeDataOn30Days": False}, {"immediatePurgeDataOn30Days": None},
                         {"immediatePurgeDataOn30Days": "true"}, {"immediatePurgeDataOn30Days": 1}, {"disableLocalAuth": True}):
            with self.subTest(features=features):
                code, text = self.default(features)
                self.assertEqual(1, code)
                self.assertTrue(text.endswith(
                    "keeps a log line 30 day(s) by default, and Azure may keep it one day more (immediatePurgeDataOn30Days is not true) | "
                    "DIFFERS: the rules say 30 day(s). A workspace of 30 days keeps a line exactly 30 days only when "
                    "immediatePurgeDataOn30Days is true"), text)

    def test_no_other_number_of_days_has_that_day_more(self):
        for features in (None, {}, {"immediatePurgeDataOn30Days": False}, {"immediatePurgeDataOn30Days": True}):
            with self.subTest(features=features):
                code, text = self.default(features, live=31, rule=31)
                self.assertEqual(0, code)
                self.assertTrue(text.endswith("keeps a log line 31 day(s) by default | as the rules say"), text)

    def test_a_default_that_differs_says_the_day_more_and_is_red_for_the_number(self):
        code, text = self.default(None, live=30, rule=31)
        self.assertEqual(1, code)
        self.assertTrue(text.endswith(
            "keeps a log line 30 day(s) by default, and Azure may keep it one day more (immediatePurgeDataOn30Days is not true) | "
            "DIFFERS: the rules say 31 day(s)"), text)
        code, text = self.default(None, live=31, rule=30)
        self.assertEqual(1, code)
        self.assertTrue(text.endswith("keeps a log line 31 day(s) by default | DIFFERS: the rules say 30 day(s)"), text)


class Keys(unittest.TestCase):
    HEAD = "KEYS: whether something else than an identity with a role opens a resource."

    def one(self, kind, properties, accept=None):
        """A check with one resource of one kind set as the test says, and the lines of that
        resource in the keys part. A kind the usual resource group already holds is set on the
        resource it holds, so that the other parts of the check still find one account, one
        namespace and one workspace. The rules accept a way into this resource only when the
        test says so, as (what the way is, the reason)."""
        azure = FakeAzure()
        if kind.lower() == APP.lower():
            # What a container app says of its revisions stays, as what a kind says of TLS
            # does: the part on the network reads it to know that the configuration came back.
            properties = dict(properties, configuration=dict({"activeRevisionsMode": "Single"}, **(properties.get("configuration") or {})))
        same = [held for held in azure.resources if held["type"].lower() == kind.lower()]
        if same:
            name = same[0]["name"]
            # The settings of the test stand in the place of the usual ones. What the kind says
            # of TLS stays: that is another part of the check.
            same[0]["type"], same[0]["properties"] = kind, dict(TLS_1_2.get(kind.lower(), {}), **properties)
        else:
            name = "thing"
            azure.resources.append(resource(name, kind, properties=properties))
        held = rules()
        held["keysAllowed"] = [entry for entry in held["keysAllowed"] if entry["name"] != name]
        if accept:
            held["keysAllowed"].append({"name": name, "type": kind, "what": accept[0], "why": accept[1]})
        code, said, _ = look(azure, held)
        lines = [text.replace(f"  {name} | ", "  thing | ", 1) for text in part(said, "KEYS") if text.startswith(f"  {name} | {kind} | ")]
        return code, lines, said, azure

    def test_a_resource_only_an_identity_opens_is_as_the_rules_say(self):
        code, said, _ = look()
        self.assertEqual(0, code)
        self.assertIn(self.HEAD, said)
        self.assertEqual(
            "  gatehousecosmos | Microsoft.DocumentDB/databaseAccounts | a key does not open it (disableLocalAuth is true) | as the rules say",
            line(part(said, "KEYS"), "gatehousecosmos |"))
        self.assertGreater(said.index(self.HEAD), said.index("RETENTION: how long each store keeps what it holds."))
        self.assertLess(said.index(self.HEAD), said.index("ACCESS: who holds which role, at, above and below the resource group."))

    def test_a_key_the_rules_accept_is_said_with_the_reason(self):
        _, said, _ = look()
        self.assertIn(
            "  gatehouselogs | Microsoft.OperationalInsights/workspaces | a shared key opens it (features.disableLocalAuth is false) | "
            "the rules accept that for this resource: The environment sends its logs with this key. | as the rules say", said)

    def test_a_key_the_rules_do_not_accept_is_red(self):
        azure = FakeAzure()
        azure.resources[3]["properties"]["disableLocalAuth"] = False
        code, said, _ = look(azure)
        self.assertEqual(1, code)
        self.assertIn(
            "  gatehouseai | Microsoft.CognitiveServices/accounts | a key opens it (disableLocalAuth is false) | "
            "DIFFERS: the rules do not accept that for this resource", said)
        self.assertEqual("DATA CHECK: 37 line(s) as the rules say, 1 differ, 0 not read.", said[-1])

    def test_each_way_says_in_its_own_setting_whether_it_is_open(self):
        for kind, what, shut, opened, shut_words, open_words in WAYS_WITH_A_SETTING:
            code, lines, _, _ = self.one(kind, shut)
            self.assertEqual(0, code, kind)
            self.assertIn(f"  thing | {kind} | {shut_words} | as the rules say", lines)
            self.assertEqual(len(check.OPENED_BY[kind.lower()]), len(lines), kind)
            code, lines, _, _ = self.one(kind, opened)
            self.assertEqual(1, code, kind)
            self.assertIn(f"  thing | {kind} | {open_words} | DIFFERS: the rules do not accept that for this resource", lines)
            self.assertEqual(1, len([text for text in lines if "DIFFERS" in text]), kind)
            code, lines, _, _ = self.one(kind, opened, accept=(what, "A reason."))
            self.assertEqual(0, code, kind)
            self.assertIn(f"  thing | {kind} | {open_words} | the rules accept that for this resource: A reason. | as the rules say", lines)

    def test_the_ways_the_check_knows_are_the_ones_the_templates_set(self):
        self.assertEqual(
            sorted((kind.lower(), what) for kind, what, *_ in WAYS_WITH_A_SETTING),
            sorted((kind, way[0]) for kind, ways in check.OPENED_BY.items() for way in ways))
        bicep = "\n".join(file.read_text(encoding="utf-8") for file in sorted((ROOT / "infra").glob("*.bicep")))
        for kind, *_ in WAYS_WITH_A_SETTING:
            self.assertIn(f"'{kind}@".lower(), bicep.lower(), kind)
        for words in ("disableLocalAuth: true", "DisableLocalAuth: true", "allowSharedKeyAccess: false", "allowBlobPublicAccess: false",
                      "adminUserEnabled: false", "enableRbacAuthorization: true", "passwordAuth: 'Disabled'"):
            self.assertIn(words, bicep)

    def test_a_storage_account_has_two_ways_and_an_exception_is_for_one_of_them(self):
        code, lines, _, _ = self.one(STORAGE, {"allowSharedKeyAccess": True, "allowBlobPublicAccess": True}, accept=("a shared key", "A reason."))
        self.assertEqual(1, code)
        self.assertEqual([
            f"  thing | {STORAGE} | a shared key opens it (allowSharedKeyAccess is true) | the rules accept that for this resource: A reason. | as the rules say",
            f"  thing | {STORAGE} | a container can be set to be read without a sign in (allowBlobPublicAccess is true) | "
            "DIFFERS: the rules do not accept that for this resource"], lines)
        code, lines, _, _ = self.one(STORAGE, {"allowSharedKeyAccess": True, "allowBlobPublicAccess": True}, accept=("a read without a sign in", "A reason."))
        self.assertEqual(1, code)
        self.assertIn(f"  thing | {STORAGE} | a shared key opens it (allowSharedKeyAccess is true) | DIFFERS: the rules do not accept that for this resource", lines)
        self.assertEqual([f"  thing | {STORAGE} | a shared key does not open it (allowSharedKeyAccess is false) | as the rules say",
                          f"  thing | {STORAGE} | no container can be read without a sign in (allowBlobPublicAccess is false) | as the rules say"],
                         self.one(STORAGE, SHUT_STORAGE)[1])

    def test_only_the_exact_value_shuts_a_way(self):
        code, lines, _, _ = self.one("Microsoft.DBforPostgreSQL/flexibleServers", {"authConfig": {"passwordAuth": "disabled"}})
        self.assertEqual(0, code)
        self.assertIn("a password does not open it (authConfig.passwordAuth is disabled)", lines[0])
        self.assertEqual(0, self.one("microsoft.documentdb/DATABASEACCOUNTS", {"disableLocalAuth": True})[0])
        # A word is not the setting, and neither is a number: only true shuts it.
        for value in ("true", 1, "yes"):
            self.assertEqual(1, self.one("Microsoft.ServiceBus/namespaces", {"disableLocalAuth": value})[0], value)
        for value in (None, True, "false", 0):
            self.assertEqual(1, self.one(STORAGE, dict(SHUT_STORAGE, allowSharedKeyAccess=value))[0], value)
        code, lines, _, _ = self.one(STORAGE, {"allowBlobPublicAccess": False})
        self.assertIn("a shared key opens it (allowSharedKeyAccess is not set)", lines[0])
        for value in ("Enabled", "", None, True, False):
            self.assertEqual(1, self.one("Microsoft.DBforPostgreSQL/flexibleServers", {"authConfig": {"passwordAuth": value}})[0], value)

    def test_a_setting_that_is_not_a_word_or_a_number_is_not_printed(self):
        code, lines, said, _ = self.one("Microsoft.Insights/components", {"DisableLocalAuth": {"InstrumentationKey": "k-123"}})
        self.assertEqual(1, code)
        self.assertEqual(
            ["  thing | Microsoft.Insights/components | an instrumentation key alone opens it (DisableLocalAuth is not a word or a number) | "
             "DIFFERS: the rules do not accept that for this resource"], lines)
        self.assertNotIn("k-123", " ".join(said))

    def test_an_environment_that_sends_its_logs_with_the_key_of_the_workspace_says_so(self):
        code, lines, _, _ = self.one(ENVIRONMENT, {"appLogsConfiguration": {"destination": "log-analytics", "logAnalyticsConfiguration": {"customerId": "c"}}})
        self.assertEqual(1, code)
        self.assertEqual(
            [f"  thing | {ENVIRONMENT} | it sends its logs with the shared key of a log workspace (appLogsConfiguration.destination is log-analytics) | "
             "DIFFERS: the rules do not accept that for this resource"], lines)
        self.assertEqual(1, self.one(ENVIRONMENT, {"appLogsConfiguration": {"destination": "Log-Analytics"}})[0])
        code, lines, _, _ = self.one(ENVIRONMENT, {"appLogsConfiguration": {"destination": "log-analytics"}}, accept=("the shared key of a log workspace", "A reason."))
        self.assertEqual(0, code)
        self.assertTrue(lines[0].endswith("the rules accept that for this resource: A reason. | as the rules say"))
        for destination in ("azure-monitor", "none", "Azure-Monitor", "NONE"):
            code, lines, _, _ = self.one(ENVIRONMENT, {"appLogsConfiguration": {"destination": destination}})
            self.assertEqual(0, code, destination)
            self.assertEqual(
                [f"  thing | {ENVIRONMENT} | it holds no key of a log workspace (appLogsConfiguration.destination is {destination}) | as the rules say"], lines)

    def test_an_environment_with_a_destination_the_check_does_not_know_is_never_taken_as_fine(self):
        for properties, words in (({}, "not set"), ({"appLogsConfiguration": {"destination": None}}, "not set"),
                                  ({"appLogsConfiguration": {"destination": "somewhere"}}, "somewhere"),
                                  ({"appLogsConfiguration": {"destination": ["log-analytics"]}}, "not a word or a number")):
            for accept in (None, ("the shared key of a log workspace", "A reason.")):
                code, lines, said, _ = self.one(ENVIRONMENT, properties, accept=accept)
                self.assertEqual(1, code, properties)
                self.assertEqual(
                    [f"  thing | {ENVIRONMENT} | where it sends its logs is not one of the three this check knows (appLogsConfiguration.destination is {words}) | "
                     "DIFFERS: what this check does not know is never taken as fine"], lines)
                self.assertEqual([], notes(said))

    def test_a_container_app_that_holds_a_secret_says_how_many_and_never_which(self):
        for properties in ({"configuration": {"secrets": None}}, {"configuration": {"secrets": []}}, {"configuration": {}}, {}):
            code, lines, _, _ = self.one(APP, properties)
            self.assertEqual(0, code, properties)
            self.assertEqual([f"  thing | {APP} | it holds no secret (configuration.secrets is empty) | as the rules say"], lines)
        holds = {"configuration": {"secrets": [{"name": "the-hook-header"}, {"name": "another"}]}}
        code, lines, said, _ = self.one(APP, holds)
        self.assertEqual(1, code)
        self.assertEqual([f"  thing | {APP} | it holds 2 secret(s) (configuration.secrets) | DIFFERS: the rules do not accept that for this resource"], lines)
        self.assertNotIn("the-hook-header", " ".join(said))
        code, lines, _, _ = self.one(APP, holds, accept=("a secret", "A reason."))
        self.assertEqual(0, code)
        self.assertEqual([f"  thing | {APP} | it holds 2 secret(s) (configuration.secrets) | the rules accept that for this resource: A reason. | as the rules say"], lines)
        for odd in ("the-hook-header", {"name": "the-hook-header"}, 2):
            for accept in (None, ("a secret", "A reason.")):
                code, lines, said, _ = self.one(APP, {"configuration": {"secrets": odd}}, accept=accept)
                self.assertEqual(1, code, odd)
                self.assertEqual(
                    [f"  thing | {APP} | what it holds as secrets is not a list this check can count (configuration.secrets) | "
                     "DIFFERS: what this check does not know is never taken as fine"], lines)
                self.assertNotIn("the-hook-header", " ".join(said))

    def test_a_function_app_has_keys_by_design_and_is_not_asked(self):
        code, lines, _, azure = self.one(SITE, {})
        self.assertEqual(1, code)
        self.assertEqual(
            [f"  thing | {SITE} | function keys and a master key open its doors (a Function app has them by design, so nothing is read) | "
             "DIFFERS: the rules do not accept that for this resource"], lines)
        # This part asks the app for nothing. The two questions the app is asked are of other
        # parts: of the part on TLS, whether it answers over https only, and of the access part,
        # which identity it signs in as.
        self.assertEqual(
            [["resource", "show", "-g", GROUP, "-n", "thing", "--resource-type", SITE, "--query", "{https:properties.httpsOnly}"],
             ["resource", "show", "-g", GROUP, "-n", "thing", "--resource-type", SITE, "--query", check.IDENTITY_OF_AN_APP]],
            [command for command in azure.asked if command[:2] == ["resource", "show"] and "thing" in command])
        code, lines, _, _ = self.one(SITE, {}, accept=("its access keys", "The doors of the Intake."))
        self.assertEqual(0, code)
        self.assertTrue(lines[0].endswith("the rules accept that for this resource: The doors of the Intake. | as the rules say"))

    def test_a_kind_that_has_nothing_a_key_could_open_is_a_note_and_is_not_asked(self):
        azure = FakeAzure()
        for name, kind in (("gatehouseid", "Microsoft.ManagedIdentity/userAssignedIdentities"), ("Smart Detection", "microsoft.insights/actiongroups"),
                           ("gatehousefnplan", "Microsoft.Web/serverFarms"), ("gatehouseai/gatehouse", "Microsoft.CognitiveServices/accounts/projects")):
            azure.resources.append(resource(name, kind))
        code, said, _ = look(azure)
        self.assertEqual(0, code)
        self.assertIn(
            "  note: 4 resource(s) are of a kind that has nothing of its own to open: gatehouseai/gatehouse, gatehousefnplan, gatehouseid, Smart Detection.", said)
        shown = [command[command.index("-n") + 1] for command in azure.asked if command[:2] == ["resource", "show"]]
        # None of the four is asked for a setting, by this part, by the part on TLS, which
        # asks the account of Cosmos and the namespace once more, by the part on the
        # network, which asks the account of Cosmos, the two AI accounts and the hub, or by
        # the access part, which asks the hub which identity it signs in as.
        self.assertEqual(sorted(["gatehousecosmos", "gatehousecosmos", "gatehousecosmos", "gatehousesb", "gatehousesb", "gatehouselogs",
                                 "gatehouseai", "gatehouseai", "gatehousecs", "gatehousecs", "gatehouse-hub", "gatehouse-hub", "gatehouse-hub"]),
                         sorted(shown))
        self.assertEqual("DATA CHECK: 42 line(s) as the rules say, 0 differ, 0 not read.", said[-1])

    def test_a_kind_the_check_does_not_know_is_never_taken_as_fine(self):
        # The rules cannot accept it either: they name a way, and the check knows none for this kind.
        code, lines, _, azure = self.one("Microsoft.Cache/redis", {"disableAccessKeyAuthentication": True})
        self.assertEqual(1, code)
        self.assertEqual(["  thing | Microsoft.Cache/redis | DIFFERS: this check does not know how a resource of this kind says what opens it"], lines)
        self.assertFalse([command for command in azure.asked if command[:2] == ["resource", "show"] and "thing" in command])

    def test_an_exception_is_for_one_resource_of_one_kind(self):
        azure = FakeAzure()
        azure.resources.append(resource("otherlogs", "Microsoft.OperationalInsights/workspaces", properties={"features": {"disableLocalAuth": False}}))
        azure.workspaces["otherlogs"] = {"name": "otherlogs", "retentionInDays": 30}
        code, said, _ = look(azure)
        self.assertIn(
            "  otherlogs | Microsoft.OperationalInsights/workspaces | a shared key opens it (features.disableLocalAuth is false) | "
            "DIFFERS: the rules do not accept that for this resource", said)
        held = rules()
        held["keysAllowed"][0]["type"] = "microsoft.operationalinsights/WORKSPACES"
        _, said, _ = look(held=held)
        self.assertIn("the rules accept that for this resource", line(part(said, "KEYS"), "gatehouselogs |"))
        held["keysAllowed"][0]["name"] = "GatehouseLogs"
        _, said, _ = look(held=held)
        self.assertIn("DIFFERS: the rules do not accept that", line(part(said, "KEYS"), "gatehouselogs |"))

    def test_an_exception_nothing_needs_is_a_note(self):
        azure = FakeAzure()
        azure.resources[2]["properties"]["features"]["disableLocalAuth"] = True
        held = rules()
        held["keysAllowed"].append({"name": "gone", "type": STORAGE, "what": "a read without a sign in", "why": "x"})
        code, said, _ = look(azure, held)
        self.assertEqual(0, code)
        self.assertEqual([
            f"  note: the rules accept a read without a sign in for a resource the resource group does not hold: gone ({STORAGE})",
            "  note: the rules accept a shared key for gatehouselogs (Microsoft.OperationalInsights/workspaces), and that way is shut. The exception can go."],
            sorted(notes(said)))

    def test_an_exception_for_a_resource_that_was_not_read_is_not_a_note(self):
        azure = FakeAzure()
        azure.broken[("resource", "show")] = "(AuthorizationFailed) no access"
        code, said, _ = look(azure)
        self.assertEqual(1, code)
        self.assertEqual([], notes(said))

    def test_settings_that_cannot_be_read_are_said_and_red(self):
        azure = FakeAzure()
        azure.broken[("resource", "show")] = "(AuthorizationFailed) no access"
        code, said, _ = look(azure)
        self.assertEqual(1, code)
        self.assertIn("  gatehousecosmos | Microsoft.DocumentDB/databaseAccounts | NOT READ: (AuthorizationFailed) no access", said)
        # Six of the keys, two of the oldest TLS, four of the network, and the identity of the hub.
        self.assertEqual("DATA CHECK: 26 line(s) as the rules say, 0 differ, 13 not read.", said[-1])
        # A resource that gives no properties at all gives no setting: the way is taken as open.
        for properties in (None, "x", []):
            azure = FakeAzure()
            azure.resources[0]["properties"] = properties
            code, said, _ = look(azure)
            self.assertEqual(1, code)
            self.assertIn(
                "  gatehousecosmos | Microsoft.DocumentDB/databaseAccounts | a key opens it (disableLocalAuth is not set) | "
                "DIFFERS: the rules do not accept that for this resource", said)

    def test_an_answer_that_is_not_the_settings_is_not_read(self):
        for answer in (None, [], "x", [{"s0": True}]):
            said = []
            tally = check.Tally(said.append)
            check.check_keys(lambda arguments, answer=answer: answer, GROUP, [resource("one", "Microsoft.DocumentDB/databaseAccounts")],
                             check.check_rules(rules()), "ev", tally, said.append)
            self.assertEqual("  one | Microsoft.DocumentDB/databaseAccounts | NOT READ: the resource did not give its settings", said[0])
            self.assertEqual((0, 0, 1), (tally.fine, tally.differ, tally.unread))

    def test_a_resource_is_asked_for_by_its_name_and_its_kind_and_never_by_an_id(self):
        _, _, azure = look()
        asked = [command for command in azure.asked if command[:2] == ["resource", "show"]]
        # Six for the keys, two for the oldest TLS, four for the network, and one for the
        # identity the hub signs in as.
        self.assertEqual(13, len(asked))
        self.assertIn(
            ["resource", "show", "-g", GROUP, "-n", "gatehousecosmos", "--resource-type", "Microsoft.DocumentDB/databaseAccounts",
             "--query", "{s0:properties.disableLocalAuth}"], asked)
        self.assertFalse(any("--ids" in command for command in azure.asked))
        # The name and the kind go to Azure with the letters Azure gave them.
        azure = FakeAzure()
        azure.resources.append(resource("GatehouseKV", "Microsoft.KeyVault/VAULTS", properties={"enableRbacAuthorization": True}))
        code, _, azure = look(azure)
        self.assertEqual(0, code)
        self.assertIn(
            ["resource", "show", "-g", GROUP, "-n", "GatehouseKV", "--resource-type", "Microsoft.KeyVault/VAULTS",
             "--query", "{s0:properties.enableRbacAuthorization}"], azure.asked)

    def test_the_check_asks_for_the_settings_it_names_and_for_nothing_else(self):
        azure = FakeAzure()
        for kind, _, shut, *_ in WAYS_WITH_A_SETTING:
            if not any(held["type"] == kind for held in azure.resources):
                azure.resources.append(resource(f"one{len(azure.resources)}", kind, properties=shut))
        azure.resources.append(resource("env", ENVIRONMENT, properties={"appLogsConfiguration": {"destination": "none"}}))
        code, _, _ = look(azure)
        self.assertEqual(0, code)
        # The parts on TLS and on the network ask a resource too, each with a query of its own form: they are held in their own tests.
        queries = {command[command.index("--resource-type") + 1].lower(): command[command.index("--query") + 1]
                   for command in azure.asked if command[:2] == ["resource", "show"] and command[command.index("--query") + 1].startswith("{s0:")}
        self.assertEqual(sorted(list(check.OPENED_BY) + [ENVIRONMENT.lower(), APP.lower()]), sorted(queries))
        for kind, query in queries.items():
            self.assertRegex(query, r"^\{s0:properties\.[A-Za-z.]+(, s1:properties\.[A-Za-z.]+)?\}$", kind)
            self.assertEqual([f"properties.{path}" for path in check.settings_of(kind)], re.findall(r"s\d:(properties\.[A-Za-z.]+)", query), kind)
        self.assertEqual("{s0:properties.allowSharedKeyAccess, s1:properties.allowBlobPublicAccess}", queries[STORAGE.lower()])
        self.assertEqual("{s0:properties.appLogsConfiguration.destination}", queries[ENVIRONMENT.lower()])
        self.assertEqual("{s0:properties.configuration.secrets}", queries[APP.lower()])
        self.assertEqual("{s0:properties.DisableLocalAuth}", queries["microsoft.insights/components"])

    def test_the_lines_are_in_the_order_of_the_kind_and_the_name(self):
        _, said, _ = look()
        at = said.index(self.HEAD)
        self.assertEqual(
            ["gatehouse-hub", "gatehouseai", "gatehousecs", "gatehousecosmos", "gatehouselogs", "gatehousesb"],
            [text.strip().split(" | ")[0] for text in said[at + 1:at + 7]])

    def test_the_evidence_account_is_named_with_the_command_of_the_operator_and_is_not_counted(self):
        _, said, azure = look()
        self.assertEqual(
            "  gatehouseevidence | Microsoft.Storage/storageAccounts | not read by the pipeline: the evidence account is in its own resource group, "
            "where the pipeline has no role. The operator reads it with: az storage account show -g gatehouseevidence -n gatehouseevidence "
            "--query \"{sharedKey:allowSharedKeyAccess, publicBlob:allowBlobPublicAccess}\"", part(said, "KEYS")[-2])
        self.assertFalse([command for command in azure.asked if "gatehouseevidence" in command])
        self.assertEqual("DATA CHECK: 38 line(s) as the rules say, 0 differ, 0 not read.", said[-1])

    def test_the_part_ends_by_saying_what_it_does_not_read(self):
        _, said, _ = look()
        self.assertEqual(check.KEYS_NOT_READ_HERE, part(said, "KEYS")[-1])
        for words in ("tries no key", "app settings of a Function app", "environment variables of a container app", "token of the registry", "firewall rule"):
            self.assertIn(words, check.KEYS_NOT_READ_HERE)

    def test_the_rules_of_the_repository_accept_a_way_only_with_a_reason_that_says_what_uses_it(self):
        held = check.load_rules(ROOT / "rules" / "data-rules.json")["keysAllowed"]
        self.assertTrue(held)
        for entry in held:
            self.assertGreater(len(entry["why"]), 80, entry["name"])

    def test_the_rules_of_the_repository_accept_a_key_for_no_store(self):
        held = check.load_rules(ROOT / "rules" / "data-rules.json")["keysAllowed"]
        self.assertEqual([], [entry["name"] for entry in held if entry["type"].lower() in STORES_OF_THE_PROTOTYPE])
        # Every kind with a setting is a store or holds what a store sends: the two that are
        # not stores are named here, so that a new kind must be put on one side or the other.
        self.assertEqual(
            ["microsoft.insights/components", "microsoft.operationalinsights/workspaces"],
            sorted(set(check.OPENED_BY) - set(STORES_OF_THE_PROTOTYPE)))


POSTGRES = "Microsoft.DBforPostgreSQL/flexibleServers"
TOPIC = "Microsoft.EventGrid/topics"


class OldestTls(unittest.TestCase):
    """The oldest TLS a caller may use, read from the setting of each resource and held against
    the rule of the organization. Found on 12 November 2026 by a what-if and not by the check:
    the Event Grid topic took TLS 1.0."""

    HEAD = "OLDEST TLS: the oldest version of TLS a caller may use."

    def prototype(self):
        """The usual resource group with one more resource of each kind that says its oldest
        TLS, and of some that do not."""
        azure = FakeAzure()
        azure.resources += [
            resource("gatehouseeg", TOPIC, properties={"disableLocalAuth": True}),
            resource("gatehousest", STORAGE, properties=SHUT_STORAGE),
            resource("gatehousefn", SITE),
            resource("gatehousepg", POSTGRES, properties={"authConfig": {"passwordAuth": "Disabled"}}),
            resource("gatehousekv", "Microsoft.KeyVault/vaults", properties={"enableRbacAuthorization": True}),
            resource("gatehouseid", "Microsoft.ManagedIdentity/userAssignedIdentities"),
        ]
        held = rules()
        held["keysAllowed"].append({"name": "gatehousefn", "type": SITE, "what": "its access keys", "why": "The doors take a Function key."})
        return azure, held

    def lines(self, said):
        return part(said, "OLDEST TLS")

    def test_the_part_has_a_heading_of_its_own_between_the_keys_and_the_network(self):
        _, said, _ = look()
        heads = [text for text in said if not text.startswith("  ")]
        self.assertEqual(self.HEAD, heads[heads.index("KEYS: whether something else than an identity with a role opens a resource.") + 1])
        self.assertEqual("NETWORK: from where each resource takes calls.", heads[heads.index(self.HEAD) + 1])

    def test_each_resource_that_says_its_oldest_tls_is_held_against_the_rule(self):
        azure, held = self.prototype()
        code, said, _ = look(azure, held)
        self.assertEqual(0, code, said)
        self.assertEqual([
            "  gatehousepg | Microsoft.DBforPostgreSQL/flexibleServers | it takes no connection without TLS (require_secure_transport is on) | as the rules say",
            "  gatehousepg | Microsoft.DBforPostgreSQL/flexibleServers | the oldest TLS it takes is 1.2 (ssl_min_protocol_version is TLSv1.2) | as the rules say",
            "  gatehousecosmos | Microsoft.DocumentDB/databaseAccounts | the oldest TLS it takes is 1.2 (minimalTlsVersion is Tls12) | as the rules say",
            "  gatehouseeg | Microsoft.EventGrid/topics | the oldest TLS it takes is 1.2 (minimumTlsVersionAllowed is 1.2) | as the rules say",
            "  gatehousesb | Microsoft.ServiceBus/namespaces | the oldest TLS it takes is 1.2 (minimumTlsVersion is 1.2) | as the rules say",
            "  gatehousest | Microsoft.Storage/storageAccounts | the oldest TLS it takes is 1.2 (minimumTlsVersion is TLS1_2) | as the rules say",
            "  gatehousefn | Microsoft.Web/sites | the oldest TLS it takes is 1.2 (minTlsVersion is 1.2) | as the rules say",
            "  gatehousefn | Microsoft.Web/sites | its deployment site: the oldest TLS it takes is 1.2 (scmMinTlsVersion is 1.2) | as the rules say",
            "  gatehousefn | Microsoft.Web/sites | it answers over https only (httpsOnly is true) | as the rules say",
            "  note: 1 resource(s) are of a kind that takes no call of its own: gatehouseid.",
            "  note: for 5 resource(s) this check reads no setting for the oldest TLS: gatehouse-hub, gatehouseai, gatehousecs, gatehousekv, gatehouselogs. "
            "Azure has no such setting on a resource of these kinds, or this check does not know it. What the service takes there is not said here.",
            "  gatehouseevidence | Microsoft.Storage/storageAccounts | not read by the pipeline: the evidence account is in its own resource group, "
            "where the pipeline has no role. The operator reads it with: az storage account show -g gatehouseevidence -n gatehouseevidence "
            "--query minimumTlsVersion",
            check.TLS_NOT_READ_HERE,
        ], self.lines(said))

    def test_the_topic_that_took_tls_1_0_is_red_and_the_line_says_what_the_rules_allow(self):
        # What the what-if of 12 November 2026 showed on the live topic.
        azure, held = self.prototype()
        azure.shown("gatehouseeg", TOPIC)["properties"]["minimumTlsVersionAllowed"] = "1.0"
        code, said, _ = look(azure, held)
        self.assertEqual(1, code)
        self.assertEqual(
            "  gatehouseeg | Microsoft.EventGrid/topics | the oldest TLS it takes is 1.0 (minimumTlsVersionAllowed is 1.0) | "
            "DIFFERS: the rules allow nothing older than TLS 1.2", line(said, "gatehouseeg | Microsoft.EventGrid/topics | the oldest"))
        self.assertTrue(said[-1].endswith(", 1 differ, 0 not read."), said[-1])

    def test_each_way_azure_writes_an_older_version_is_read_as_older(self):
        for kind, setting, word, version in (
                ("Microsoft.DocumentDB/databaseAccounts", "minimalTlsVersion", "Tls", "1.0"),
                ("Microsoft.DocumentDB/databaseAccounts", "minimalTlsVersion", "Tls11", "1.1"),
                ("Microsoft.ServiceBus/namespaces", "minimumTlsVersion", "1.1", "1.1"),
                (STORAGE, "minimumTlsVersion", "TLS1_0", "1.0"), (STORAGE, "minimumTlsVersion", "TLS1_1", "1.1"),
                (TOPIC, "minimumTlsVersionAllowed", "1.1", "1.1")):
            with self.subTest(kind=kind, word=word):
                azure, held = self.prototype()
                target = [one for one in azure.resources if one["type"] == kind][0]
                target["properties"][setting] = word
                code, said, _ = look(azure, held)
                self.assertEqual(1, code)
                self.assertIn(f"  {target['name']} | {kind} | the oldest TLS it takes is {version} ({setting} is {word}) | "
                              "DIFFERS: the rules allow nothing older than TLS 1.2", said)

    def test_a_newer_version_than_the_rule_is_as_the_rules_say(self):
        azure, held = self.prototype()
        azure.shown("gatehousest", STORAGE)["properties"]["minimumTlsVersion"] = "TLS1_3"
        azure.parameters[("gatehousepg", "ssl_min_protocol_version")] = {"value": "TLSv1.3"}
        code, said, _ = look(azure, held)
        self.assertEqual(0, code, said)
        self.assertIn("  gatehousest | Microsoft.Storage/storageAccounts | the oldest TLS it takes is 1.3 (minimumTlsVersion is TLS1_3) | as the rules say", said)
        self.assertIn("  gatehousepg | Microsoft.DBforPostgreSQL/flexibleServers | the oldest TLS it takes is 1.3 (ssl_min_protocol_version is TLSv1.3) | as the rules say", said)

    def test_a_rule_of_1_3_makes_1_2_red(self):
        held = rules(oldestTls="1.3")
        code, said, _ = look(held=held)
        self.assertEqual(1, code)
        self.assertEqual([
            "  gatehousecosmos | Microsoft.DocumentDB/databaseAccounts | the oldest TLS it takes is 1.2 (minimalTlsVersion is Tls12) | "
            "DIFFERS: the rules allow nothing older than TLS 1.3",
            "  gatehousesb | Microsoft.ServiceBus/namespaces | the oldest TLS it takes is 1.2 (minimumTlsVersion is 1.2) | "
            "DIFFERS: the rules allow nothing older than TLS 1.3"], self.lines(said)[:2])

    def test_a_setting_that_is_not_set_or_is_a_word_the_check_does_not_know_is_never_taken_as_fine(self):
        for value, shown, why in ((None, "not set", "the setting is not set, so what it takes is not said"),
                                  ("TLS1_4", "TLS1_4", "this check does not know that word for a version of TLS"),
                                  ("", "", "this check does not know that word for a version of TLS"),
                                  (1.2, "1.2", "this check does not know that word for a version of TLS"),
                                  (True, "true", "this check does not know that word for a version of TLS")):
            with self.subTest(value=value):
                azure = FakeAzure()
                azure.shown("gatehousesb", "Microsoft.ServiceBus/namespaces")["properties"]["minimumTlsVersion"] = value
                code, said, _ = look(azure)
                self.assertEqual(1, code)
                self.assertIn(f"  gatehousesb | Microsoft.ServiceBus/namespaces | the oldest TLS it takes is not known (minimumTlsVersion is {shown}) | "
                              f"DIFFERS: {why}", said)

    def test_a_function_app_is_held_for_itself_for_its_deployment_site_and_for_https(self):
        for https, config, wrong in (
                (True, {"minTlsVersion": "1.0", "scmMinTlsVersion": "1.2"},
                 "the oldest TLS it takes is 1.0 (minTlsVersion is 1.0) | DIFFERS: the rules allow nothing older than TLS 1.2"),
                (True, {"minTlsVersion": "1.2", "scmMinTlsVersion": "1.1"},
                 "its deployment site: the oldest TLS it takes is 1.1 (scmMinTlsVersion is 1.1) | DIFFERS: the rules allow nothing older than TLS 1.2"),
                (False, {"minTlsVersion": "1.2", "scmMinTlsVersion": "1.2"},
                 "it also answers a call without TLS (httpsOnly is false) | DIFFERS: a call without TLS is older than any TLS the rules allow"),
                (None, {"minTlsVersion": "1.2", "scmMinTlsVersion": "1.2"},
                 "it also answers a call without TLS (httpsOnly is not set) | DIFFERS: a call without TLS is older than any TLS the rules allow"),
                (True, {"scmMinTlsVersion": "1.2"},
                 "the oldest TLS it takes is not known (minTlsVersion is not set) | DIFFERS: the setting is not set, so what it takes is not said")):
            with self.subTest(wrong=wrong):
                azure, held = self.prototype()
                azure.sites["gatehousefn"] = config
                azure.shown("gatehousefn", SITE)["properties"]["httpsOnly"] = https
                code, said, _ = look(azure, held)
                self.assertEqual(1, code)
                self.assertIn(f"  gatehousefn | Microsoft.Web/sites | {wrong}", said)
                self.assertTrue(said[-1].endswith(", 1 differ, 0 not read."), said[-1])

    def test_a_function_app_that_gives_no_setting_for_its_deployment_site_is_a_note(self):
        azure, held = self.prototype()
        azure.sites["gatehousefn"] = {"minTlsVersion": "1.2", "scmMinTlsVersion": None}
        code, said, _ = look(azure, held)
        self.assertEqual(0, code, said)
        self.assertIn("  note: gatehousefn gave no setting for its deployment site (scmMinTlsVersion), so nothing is said of it.", said)
        self.assertEqual(2, len([text for text in self.lines(said) if text.startswith("  gatehousefn | ")]))

    def test_a_function_app_that_does_not_give_its_settings_is_not_read(self):
        # The app is asked twice: itself, and its configuration. An answer of either that is
        # not the settings is never taken as fine.
        fine = {"site": "1.2", "scm": "1.2"}
        for site, config in ((None, fine), ([], fine), ("x", fine), ({"https": True}, None), ({"https": True}, []), ({"https": True}, "x")):
            with self.subTest(site=site, config=config):
                said = []
                tally = check.Tally(said.append)
                check.check_tls(lambda arguments, site=site, config=config: config if arguments[0] == "rest" else site,
                                GROUP, [resource("fn", SITE)], check.check_rules(rules()), "ev", tally, said.append)
                self.assertEqual("  fn | Microsoft.Web/sites | NOT READ: the Function app did not give its settings", said[0])
                self.assertEqual((0, 0, 1), (tally.fine, tally.differ, tally.unread))
        # The same two answers as they should be: three lines as the rules say.
        said = []
        tally = check.Tally(said.append)
        check.check_tls(lambda arguments: fine if arguments[0] == "rest" else {"https": True},
                        GROUP, [resource("fn", SITE)], check.check_rules(rules()), "ev", tally, said.append)
        self.assertEqual((3, 0, 0), (tally.fine, tally.differ, tally.unread))

    def test_a_postgresql_server_that_takes_a_connection_without_tls_is_red(self):
        for value, shown in (("off", "off"), ("OFF", "OFF"), (None, "not set"), ("", "")):
            with self.subTest(value=value):
                azure, held = self.prototype()
                azure.parameters[("gatehousepg", "require_secure_transport")] = {"value": value}
                code, said, _ = look(azure, held)
                self.assertEqual(1, code)
                self.assertIn(f"  gatehousepg | Microsoft.DBforPostgreSQL/flexibleServers | it also takes a connection without TLS "
                              f"(require_secure_transport is {shown}) | DIFFERS: a connection without TLS is older than any TLS the rules allow", said)
        azure, held = self.prototype()
        azure.parameters[("gatehousepg", "require_secure_transport")] = {"value": "ON"}
        self.assertEqual(0, look(azure, held)[0])

    def test_what_cannot_be_read_is_said_and_red_and_the_other_resources_are_still_held(self):
        for verbs, name, count in ((SITE_CONFIG_URL.replace("NAME", "gatehousefn"), "gatehousefn | Microsoft.Web/sites", 1),
                                   (("postgres", "flexible-server", "parameter", "show"), "gatehousepg | Microsoft.DBforPostgreSQL/flexibleServers", 1)):
            with self.subTest(verbs=verbs):
                azure, held = self.prototype()
                azure.broken[verbs] = "(Throttled) Try again later."
                code, said, _ = look(azure, held)
                self.assertEqual(1, code)
                self.assertIn(f"  {name} | NOT READ: (Throttled) Try again later.", said)
                self.assertTrue(said[-1].endswith(f", 0 differ, {count} not read."), said[-1])
                self.assertIn("  gatehousest | Microsoft.Storage/storageAccounts | the oldest TLS it takes is 1.2 (minimumTlsVersion is TLS1_2) | as the rules say", said)

    def test_only_the_settings_are_asked_for_and_each_command_only_reads(self):
        azure, held = self.prototype()
        look(azure, held)
        # The query is the last word of a command, but for a kind that is read with a version of its own (ApiVersions).
        asked = [command for command in azure.asked
                 if any(word.startswith(("{tls:", "{https:")) for word in command) or "/config/web" in " ".join(command)
                 or command[0] == "postgres"]
        self.assertEqual([
            ["postgres", "flexible-server", "parameter", "show", "-g", GROUP, "-s", "gatehousepg", "--name", "require_secure_transport", "--query", "{value:value}"],
            ["postgres", "flexible-server", "parameter", "show", "-g", GROUP, "-s", "gatehousepg", "--name", "ssl_min_protocol_version", "--query", "{value:value}"],
            ["resource", "show", "-g", GROUP, "-n", "gatehousecosmos", "--resource-type", "Microsoft.DocumentDB/databaseAccounts", "--query", "{tls:properties.minimalTlsVersion}"],
            ["resource", "show", "-g", GROUP, "-n", "gatehouseeg", "--resource-type", TOPIC, "--query", "{tls:properties.minimumTlsVersionAllowed}"],
            ["resource", "show", "-g", GROUP, "-n", "gatehousesb", "--resource-type", "Microsoft.ServiceBus/namespaces", "--query", "{tls:properties.minimumTlsVersion}"],
            ["resource", "show", "-g", GROUP, "-n", "gatehousest", "--resource-type", STORAGE, "--query", "{tls:properties.minimumTlsVersion}",
             "--api-version", "2026-09-01"],
            ["resource", "show", "-g", GROUP, "-n", "gatehousefn", "--resource-type", SITE, "--query", "{https:properties.httpsOnly}"],
            ["rest", "--method", "get", "--url", SITE_CONFIG_URL.replace("NAME", "gatehousefn"), "--query", SITE_CONFIG_QUERY],
        ], asked)
        # The url holds the token the Azure CLI fills in, and never the id of a subscription.
        self.assertIn("/subscriptions/{subscriptionId}/", asked[-1][4])

    def test_the_configuration_of_a_function_app_is_asked_for_by_a_plain_name(self):
        # The name of a resource stands in a url. A name that is not letters, digits and hyphens is not asked for.
        azure, held = self.prototype()
        azure.resources.append(resource("fn/../../other?x=", SITE))
        code, said, _ = look(azure, held)
        self.assertEqual(1, code)
        self.assertIn("  fn/../../other?x= | Microsoft.Web/sites | NOT READ: the name of the Function app is not one this check puts in a url", said)
        self.assertEqual([], [command for command in azure.asked if "other" in " ".join(command) and command[0] == "rest"])

    def test_the_configuration_of_a_function_app_is_asked_of_the_group_the_check_is_given(self):
        azure, held = self.prototype()
        azure.group = "another"
        _, said, _ = look(azure, held, group="another")
        urls = [command[command.index("--url") + 1] for command in azure.asked if command[0] == "rest"]
        self.assertEqual([SITE_CONFIG_URL.replace("gatehousedev", "another").replace("NAME", "gatehousefn")],
                         [url for url in urls if "/config/web" in url])
        self.assertIn("  gatehousefn | Microsoft.Web/sites | the oldest TLS it takes is 1.2 (minTlsVersion is 1.2) | as the rules say", said)

    def test_the_settings_the_check_reads_are_the_ones_the_templates_set(self):
        # Each kind the check reads a setting of has that setting in a Bicep file, by the same name.
        templates = "\n".join(file.read_text(encoding="utf-8") for file in sorted((ROOT / "infra").glob("*.bicep")))
        for kind, setting in check.OLDEST_TLS.items():
            with self.subTest(kind=kind):
                self.assertRegex(templates, rf"(?m)^\s*{setting}: '")
        self.assertEqual(["microsoft.documentdb/databaseaccounts", "microsoft.eventgrid/topics", "microsoft.servicebus/namespaces",
                          "microsoft.storage/storageaccounts"], sorted(check.OLDEST_TLS))

    def test_the_rule_names_a_version_that_may_still_be_used(self):
        for wrong in ("1.0", "1.1", "TLS1_2", 1.2, None, "", "1.4", ["1.2"]):
            with self.subTest(wrong=wrong), self.assertRaises(SystemExit) as stopped:
                check.check_rules(rules(oldestTls=wrong))
            self.assertIn("oldestTls", str(stopped.exception))
        held = rules()
        del held["oldestTls"]
        with self.assertRaises(SystemExit) as stopped:
            check.check_rules(held)
        self.assertIn("oldestTls", str(stopped.exception))
        for right in ("1.2", "1.3"):
            self.assertEqual(right, check.check_rules(rules(oldestTls=right))["oldestTls"])

    def test_the_rules_of_the_repository_allow_nothing_older_than_1_2(self):
        self.assertEqual("1.2", check.load_rules(ROOT / "rules" / "data-rules.json")["oldestTls"])


NAMED, OF_AZURE, ANYWHERE = check.NAMED_ADDRESSES, check.ANY_OF_AZURE, check.ANY_ADDRESS
COSMOS_KIND = "Microsoft.DocumentDB/databaseAccounts"
VAULT = "Microsoft.KeyVault/vaults"
# Addresses and a network as a resource names them. None of them may reach a log.
ADDRESSES = ("203.0.113.7", "198.51.100.0/24", "192.0.2.10", "192.0.2.255")
SUBNET = "/subscriptions/s/resourceGroups/net/providers/Microsoft.Network/virtualNetworks/office/subnets/desks"


class Network(unittest.TestCase):
    HEAD = "NETWORK: from where each resource takes calls."

    def one(self, kind, properties, accept=None, firewall=None):
        """A check with one resource of one kind set as the test says, and the lines of that
        resource in the part on the network, with "thing" for its name. A kind the usual
        resource group already holds is set on the resource it holds, so that the other parts
        of the check still find one account, one namespace and one workspace. The other
        resources are accepted as they are. The rules accept calls to this resource only when
        the test says so."""
        azure = FakeAzure()
        same = [held for held in azure.resources if held["type"].lower() == kind.lower()]
        held = rules()
        if same:
            name = same[0]["name"]
            same[0]["properties"].update(properties)
        else:
            name = "thing"
            azure.resources.append(resource(name, kind, properties=properties))
            held["keysAllowed"] += [{"name": name, "type": kind, "what": way, "why": "Not this part."} for way in check.known_ways(kind)]
        if firewall is not None:
            azure.firewalls[name] = firewall
        held["networkAllowed"] = [entry for entry in open_to(FakeAzure()) if entry["name"] != name]
        if accept:
            held["networkAllowed"].append({"name": name, "type": kind, "what": accept, "why": "A reason."})
        code, said, azure = look(azure, held)
        lines = [text.replace(f"  {name} | ", "  thing | ", 1) for text in part(said, "NETWORK") if text.startswith(f"  {name} | {kind} | ")]
        return code, lines, said, azure

    def words(self, kind, properties, firewall=None):
        """What the part says of one resource, without its name and its kind and without the verdict."""
        _, lines, _, _ = self.one(kind, properties, firewall=firewall)
        self.assertEqual(1, len(lines), lines)
        return lines[0].split(" | ", 2)[2].rsplit(" | ", 1)

    def test_the_part_has_a_heading_of_its_own_between_the_oldest_tls_and_the_access(self):
        _, said, _ = look()
        heads = [text for text in said if not text.startswith("  ")]
        self.assertEqual(self.HEAD, heads[heads.index("OLDEST TLS: the oldest version of TLS a caller may use.") + 1])
        self.assertEqual("ACCESS: who holds which role, at, above and below the resource group.", heads[heads.index(self.HEAD) + 1])

    def test_the_ways_are_in_the_order_from_the_narrowest_to_the_widest(self):
        self.assertEqual((NAMED, OF_AZURE, ANYWHERE), check.NETWORK_WAYS)
        self.assertEqual(("calls from the addresses and networks its own rules name", "calls from any address of Azure", "calls from any address"),
                         check.NETWORK_WAYS)

    def test_the_usual_resource_group_says_one_line_for_each_resource_in_the_order_of_type_and_name(self):
        azure = FakeAzure()
        code, said, _ = look(azure, rules(networkAllowed=[
            {"name": name, "type": kind, "what": ANYWHERE, "why": f"Why {name}."} for name, kind in (
                ("gatehousecosmos", COSMOS_KIND), ("gatehousesb", "Microsoft.ServiceBus/namespaces"),
                ("gatehouselogs", "Microsoft.OperationalInsights/workspaces"), ("gatehouseai", "Microsoft.CognitiveServices/accounts"),
                ("gatehousecs", "Microsoft.CognitiveServices/accounts"))]))
        self.assertEqual(0, code)
        nothing_read = "it is taken as open to any address: this check reads no setting for the network of a resource of this kind"
        flag_alone = ("it is taken as open to any address (publicNetworkAccess is not set): what another word than Enabled shuts for a "
                      "resource of this kind was not read on Microsoft Learn yet")
        self.assertEqual([
            "  gatehouse-hub | Microsoft.App/containerApps | it takes no call: it has no ingress (configuration.ingress is not set) | as the rules say",
            f"  gatehouseai | Microsoft.CognitiveServices/accounts | {flag_alone} | the rules accept calls from any address for this resource: "
            "Why gatehouseai. | as the rules say",
            f"  gatehousecs | Microsoft.CognitiveServices/accounts | {flag_alone} | the rules accept calls from any address for this resource: "
            "Why gatehousecs. | as the rules say",
            f"  gatehousecosmos | {COSMOS_KIND} | it takes calls from any address (publicNetworkAccess is not set, no rule for addresses, "
            "isVirtualNetworkFilterEnabled is not set) | the rules accept calls from any address for this resource: Why gatehousecosmos. | as the rules say",
            f"  gatehouselogs | Microsoft.OperationalInsights/workspaces | {nothing_read} | the rules accept calls from any address for this resource: "
            "Why gatehouselogs. | as the rules say",
            f"  gatehousesb | Microsoft.ServiceBus/namespaces | {nothing_read} | the rules accept calls from any address for this resource: "
            "Why gatehousesb. | as the rules say",
        ], [text for text in part(said, "NETWORK") if "note:" not in text and "not read by the pipeline" not in text])

    def test_a_resource_that_takes_calls_and_has_no_rule_is_red(self):
        code, said, _ = look(held=rules(networkAllowed=[]))
        self.assertEqual(1, code)
        lines = part(said, "NETWORK")
        self.assertEqual(5, sum(1 for text in lines if text.endswith("| DIFFERS: the rules do not accept that for this resource")))
        self.assertTrue(line(lines, "gatehouse-hub |").endswith("| as the rules say"))
        self.assertEqual("DATA CHECK: 33 line(s) as the rules say, 5 differ, 0 not read.", said[-1])

    def test_the_rules_may_say_nothing_of_the_network_and_then_accept_nothing(self):
        held = rules()
        self.assertNotIn("networkAllowed", held)
        self.assertEqual([], check.check_rules(held)["networkAllowed"])

    def test_a_rule_is_for_one_resource_by_its_name_and_its_kind_whatever_the_letters_of_the_kind(self):
        open_vault = {"publicNetworkAccess": "Enabled"}
        azure = FakeAzure()
        held = rules(networkAllowed=open_to(azure) + [{"name": "gatehousekv", "type": VAULT.upper(), "what": ANYWHERE, "why": "The operator."}])
        azure.resources += [resource("gatehousekv", VAULT, properties=open_vault), resource("otherkv", VAULT, properties=open_vault),
                            resource("gatehousekv", "Microsoft.AppConfiguration/configurationStores", properties=open_vault)]
        held["keysAllowed"] += [{"name": one["name"], "type": one["type"], "what": way, "why": "Not this part."}
                                for one in azure.resources[-3:] for way in check.known_ways(one["type"])]
        code, said, _ = look(azure, held)
        lines = part(said, "NETWORK")
        self.assertEqual(1, code)
        self.assertEqual(f"  gatehousekv | {VAULT} | it takes calls from any address (publicNetworkAccess is Enabled) | "
                         "the rules accept calls from any address for this resource: The operator. | as the rules say", line(lines, f"gatehousekv | {VAULT}"))
        self.assertTrue(line(lines, "otherkv |").endswith("| DIFFERS: the rules do not accept that for this resource"))
        self.assertTrue(line(lines, "gatehousekv | Microsoft.AppConfiguration").endswith("| DIFFERS: the rules do not accept that for this resource"))

    def test_a_rule_that_accepts_less_than_the_resource_takes_is_red_and_says_what_the_rules_accept(self):
        for accepted, wider in ((NAMED, {"ipRules": [{"ipAddressOrRange": "0.0.0.0"}]}), (NAMED, {}), (OF_AZURE, {})):
            code, lines, _, _ = self.one(COSMOS_KIND, wider, accept=accepted)
            self.assertEqual(1, code)
            self.assertTrue(lines[0].endswith(f"| DIFFERS: the rules accept only {accepted} for this resource"), lines)

    def test_a_rule_that_accepts_more_than_the_resource_takes_holds_and_is_a_note(self):
        named = {"ipRules": [{"ipAddressOrRange": ADDRESSES[0]}]}
        for accepted in (OF_AZURE, ANYWHERE):
            code, lines, said, _ = self.one(COSMOS_KIND, named, accept=accepted)
            self.assertEqual(0, code)
            self.assertTrue(lines[0].endswith(f"| the rules accept {accepted} for this resource: A reason. | as the rules say"), lines)
            self.assertEqual([f"  note: the rules accept {accepted} for gatehousecosmos ({COSMOS_KIND}), and it takes less. The exception can be made narrower."],
                             notes(said))
        code, _, said, _ = self.one(COSMOS_KIND, named, accept=NAMED)
        self.assertEqual((0, []), (code, notes(said)))

    def test_a_rule_for_a_resource_that_takes_no_call_is_a_note(self):
        code, lines, said, _ = self.one(STORAGE, {"publicNetworkAccess": "Disabled"}, accept=NAMED)
        self.assertEqual(0, code)
        self.assertEqual([f"  thing | {STORAGE} | it takes no call from the internet (publicNetworkAccess is Disabled) | as the rules say"], lines)
        self.assertEqual([f"  note: the rules accept {NAMED} for thing ({STORAGE}), and it takes none from outside. The exception can go."], notes(said))

    def test_a_rule_for_a_resource_nobody_holds_is_a_note_and_not_a_failure(self):
        azure = FakeAzure()
        held = rules(networkAllowed=open_to(azure) + [{"name": "gone", "type": VAULT, "what": ANYWHERE, "why": "It was here."}])
        code, said, _ = look(azure, held)
        self.assertEqual(0, code)
        self.assertEqual([f"  note: the rules accept {ANYWHERE} for a resource the resource group does not hold: gone ({VAULT})"], notes(said))

    def test_a_container_app_without_an_ingress_takes_no_call(self):
        for configuration in ({"activeRevisionsMode": "Single"}, {"activeRevisionsMode": "Multiple", "ingress": None, "secrets": []}):
            self.assertEqual(["it takes no call: it has no ingress (configuration.ingress is not set)", "as the rules say"],
                             self.words(APP, {"configuration": configuration}))

    def test_a_container_app_with_an_ingress_is_taken_as_open_whatever_the_ingress_says(self):
        for ingress, said in (({"external": True, "targetPort": 8080}, "true"), ({"external": False, "targetPort": 8080}, "false"),
                              ({"targetPort": 8080}, "not set"), ({"external": False}, "false")):
            words = self.words(APP, {"configuration": {"activeRevisionsMode": "Single", "ingress": ingress}})
            self.assertEqual([f"it has an ingress (configuration.ingress.external is {said}), and what reaches an ingress is not read here, "
                              "so it is taken as open to any address", "DIFFERS: the rules do not accept that for this resource"], words)
        code, lines, _, _ = self.one(APP, {"configuration": {"activeRevisionsMode": "Single", "ingress": {"external": False, "targetPort": 80}}},
                                     accept=ANYWHERE)
        self.assertEqual(0, code)
        self.assertTrue(lines[0].endswith("| the rules accept calls from any address for this resource: A reason. | as the rules say"))

    def test_a_container_app_whose_configuration_did_not_come_back_is_never_taken_as_shut(self):
        for properties in ({"configuration": None}, {"configuration": {}}, {"configuration": {"secrets": []}}, {"configuration": "x"}):
            for accept in (None, ANYWHERE):
                code, lines, _, _ = self.one(APP, properties, accept=accept)
                self.assertEqual(1, code)
                self.assertEqual([f"  thing | {APP} | its configuration did not come back, so whether it has an ingress is not known | "
                                  "DIFFERS: what this check does not know is never taken as fine"], lines)

    def test_a_storage_account_says_it_in_its_flag_and_in_the_default_action_of_its_rules(self):
        for flag in ("Disabled", "disabled", "DISABLED"):
            self.assertEqual([f"it takes no call from the internet (publicNetworkAccess is {flag})", "as the rules say"],
                             self.words(STORAGE, {"publicNetworkAccess": flag, "networkAcls": {"defaultAction": "Allow"}}))
        rules_of_it = {"defaultAction": "Deny", "ipRules": [{"value": ADDRESSES[0], "action": "Allow"}, {"value": ADDRESSES[1], "action": "Allow"}],
                       "virtualNetworkRules": [{"id": SUBNET, "action": "Allow"}], "bypass": "AzureServices"}
        self.assertEqual(["it takes calls only where its network rules allow (networkAcls.defaultAction is Deny, 2 rule(s) for addresses, 1 for networks)",
                          "DIFFERS: the rules do not accept that for this resource"],
                         self.words(STORAGE, {"publicNetworkAccess": "Enabled", "networkAcls": rules_of_it}))
        self.assertEqual(["it takes calls only where its network rules allow (networkAcls.defaultAction is deny, 0 rule(s) for addresses, 0 for networks)",
                          "DIFFERS: the rules do not accept that for this resource"],
                         self.words(STORAGE, {"networkAcls": {"defaultAction": "deny"}}))
        # Rules that are not a list are not counted as rules.
        self.assertEqual(["it takes calls only where its network rules allow (networkAcls.defaultAction is Deny, 0 rule(s) for addresses, 0 for networks)",
                          "DIFFERS: the rules do not accept that for this resource"],
                         self.words(STORAGE, {"networkAcls": {"defaultAction": "Deny", "ipRules": ADDRESSES[0], "virtualNetworkRules": {"id": SUBNET}}}))
        for properties, said in (({"publicNetworkAccess": "Enabled", "networkAcls": dict(rules_of_it, defaultAction="Allow")}, "Enabled, networkAcls.defaultAction is Allow"),
                                 ({}, "not set, networkAcls.defaultAction is not set"),
                                 ({"publicNetworkAccess": "SecuredByPerimeter", "networkAcls": {}}, "SecuredByPerimeter, networkAcls.defaultAction is not set"),
                                 ({"publicNetworkAccess": True, "networkAcls": {"defaultAction": ["Deny"]}}, "true, networkAcls.defaultAction is not a word or a number")):
            self.assertEqual([f"it takes calls from any address (publicNetworkAccess is {said})", "DIFFERS: the rules do not accept that for this resource"],
                             self.words(STORAGE, properties))

    def test_a_storage_account_with_rules_is_accepted_as_one_that_names_its_callers(self):
        properties = {"publicNetworkAccess": "Enabled", "networkAcls": {"defaultAction": "Deny", "ipRules": [{"value": ADDRESSES[0]}]}}
        code, lines, said, _ = self.one(STORAGE, properties, accept=NAMED)
        self.assertEqual(0, code)
        self.assertEqual([f"  thing | {STORAGE} | it takes calls only where its network rules allow (networkAcls.defaultAction is Deny, 1 rule(s) for "
                          f"addresses, 0 for networks) | the rules accept {NAMED} for this resource: A reason. | as the rules say"], lines)
        self.assertEqual([], notes(said))

    def test_a_cosmos_account_says_it_in_its_flag_its_rules_for_addresses_and_its_filter(self):
        one, other = {"ipAddressOrRange": ADDRESSES[0]}, {"ipAddressOrRange": ADDRESSES[1]}
        azure_too = {"ipAddressOrRange": "0.0.0.0"}
        subnet = {"id": SUBNET, "ignoreMissingVNetServiceEndpoint": False}
        differs = "DIFFERS: the rules do not accept that for this resource"
        for properties, words in (
                ({"publicNetworkAccess": "Disabled", "ipRules": [one]}, ["it takes no call from the internet (publicNetworkAccess is Disabled)", "as the rules say"]),
                ({"publicNetworkAccess": "disabled"}, ["it takes no call from the internet (publicNetworkAccess is disabled)", "as the rules say"]),
                ({"publicNetworkAccess": "Enabled", "ipRules": [one, other], "virtualNetworkRules": [subnet]},
                 ["it takes calls only from the addresses and networks its rules name (2 rule(s) for addresses, 1 for networks)", differs]),
                ({"isVirtualNetworkFilterEnabled": True, "virtualNetworkRules": [subnet, subnet]},
                 ["it takes calls only from the addresses and networks its rules name (0 rule(s) for addresses, 2 for networks)", differs]),
                ({"publicNetworkAccess": "Enabled", "ipRules": [one, azure_too], "isVirtualNetworkFilterEnabled": False},
                 ["it takes calls from any address of Azure, the resources of other customers among them (ipRules names 0.0.0.0; beside it "
                  "1 rule(s) for addresses, 0 for networks)", differs]),
                ({"ipRules": [{"ipAddressOrRange": " 0.0.0.0 "}]},
                 ["it takes calls from any address of Azure, the resources of other customers among them (ipRules names 0.0.0.0; beside it "
                  "0 rule(s) for addresses, 0 for networks)", differs]),
                ({"publicNetworkAccess": "Enabled", "ipRules": [], "isVirtualNetworkFilterEnabled": False, "virtualNetworkRules": []},
                 ["it takes calls from any address (publicNetworkAccess is Enabled, no rule for addresses, isVirtualNetworkFilterEnabled is false)", differs]),
                ({"publicNetworkAccess": "Enabled", "ipRules": "0.0.0.0", "isVirtualNetworkFilterEnabled": "true"},
                 ["it takes calls from any address (publicNetworkAccess is Enabled, no rule for addresses, isVirtualNetworkFilterEnabled is true)", differs])):
            self.assertEqual(words, self.words(COSMOS_KIND, properties), properties)

    def test_a_cosmos_account_is_accepted_by_what_it_takes(self):
        for properties, way in (({"ipRules": [{"ipAddressOrRange": ADDRESSES[0]}]}, NAMED), ({"ipRules": [{"ipAddressOrRange": "0.0.0.0"}]}, OF_AZURE),
                                ({"publicNetworkAccess": "Enabled"}, ANYWHERE)):
            code, lines, said, _ = self.one(COSMOS_KIND, properties, accept=way)
            self.assertEqual(0, code, way)
            self.assertTrue(lines[0].endswith(f"| the rules accept {way} for this resource: A reason. | as the rules say"))
            self.assertEqual([], notes(said))

    def test_a_postgresql_server_says_it_in_its_firewall_rules(self):
        home, range_of_256 = firewall_rule("home", ADDRESSES[2], ADDRESSES[2]), firewall_rule("office", "192.0.2.0", ADDRESSES[3])
        everywhere = firewall_rule("AllowAll_2026-11-12", "0.0.0.0", "255.255.255.255")
        differs = "DIFFERS: the rules do not accept that for this resource"
        of_azure = "it takes connections from any address of Azure, the resources of other customers among them (a firewall rule from 0.0.0.0 to 0.0.0.0; "
        for firewall, words in (
                (None, [of_azure + "1 rule(s) in all)", differs]),
                ([home, AZURE_SERVICES, range_of_256], [of_azure + "3 rule(s) in all)", differs]),
                ([AZURE_SERVICES, everywhere], ["it takes connections from any address (a firewall rule from 0.0.0.0 to 255.255.255.255; 2 rule(s) in all)", differs]),
                ([home], ["it takes connections only from the addresses its firewall rules name (1 rule(s), 1 address(es))", differs]),
                ([home, range_of_256], ["it takes connections only from the addresses its firewall rules name (2 rule(s), 257 address(es))", differs]),
                ([], ["it takes connections only from the addresses its firewall rules name (0 rule(s), 0 address(es))", differs])):
            self.assertEqual(words, self.words(POSTGRES, {}, firewall=firewall), firewall)

    def test_a_postgresql_server_is_accepted_by_what_it_takes(self):
        code, lines, said, _ = self.one(POSTGRES, {}, accept=OF_AZURE)
        self.assertEqual(0, code)
        self.assertTrue(lines[0].endswith(f"| the rules accept {OF_AZURE} for this resource: A reason. | as the rules say"))
        self.assertEqual([], notes(said))
        code, lines, _, _ = self.one(POSTGRES, {}, accept=NAMED)
        self.assertEqual(1, code)
        self.assertTrue(lines[0].endswith(f"| DIFFERS: the rules accept only {NAMED} for this resource"))

    def test_a_firewall_rule_that_is_not_two_addresses_is_never_taken_as_fine(self):
        for odd in (firewall_rule("x", "everywhere", "0.0.0.0"), firewall_rule("x", "192.0.2.9", "192.0.2.1"), {"name": "x"},
                    {"name": "x", "properties": {"startIpAddress": "192.0.2.1"}}, firewall_rule("x", "2001:db8::1", "2001:db8::2")):
            for accept in (None, ANYWHERE):
                code, lines, said, _ = self.one(POSTGRES, {}, accept=accept, firewall=[odd])
                self.assertEqual(1, code, odd)
                self.assertEqual([f"  thing | {POSTGRES} | a firewall rule of it is not two addresses this check can read (1 rule(s)) | "
                                  "DIFFERS: what this check does not know is never taken as fine"], lines)
                self.assertNotIn("192.0.2.9", " ".join(said))

    def test_the_firewall_rules_are_read_from_azure_resource_manager_itself_page_after_page(self):
        azure = FakeAzure()
        azure.resources.append(resource("gatehousepg", POSTGRES))
        url = FIREWALL_URL.replace("NAME", "gatehousepg")
        azure.pages[url] = {"value": [firewall_rule("home", ADDRESSES[2], ADDRESSES[2])], "nextLink": "next"}
        azure.pages["next"] = {"value": [firewall_rule("office", "192.0.2.0", ADDRESSES[3])]}
        _, said, azure = look(azure)
        self.assertIn("it takes connections only from the addresses its firewall rules name (2 rule(s), 257 address(es))",
                      line(part(said, "NETWORK"), "gatehousepg |"))
        self.assertIn(["rest", "--method", "get", "--url", url], azure.asked)
        self.assertIn("{subscriptionId}", url)
        self.assertFalse(check.AN_ID.search(url))

    def test_firewall_rules_that_cannot_be_read_are_said_and_red(self):
        azure = FakeAzure()
        azure.resources.append(resource("gatehousepg", POSTGRES))
        azure.broken[FIREWALL_URL.replace("NAME", "gatehousepg")] = "(AuthorizationFailed) no access"
        code, said, _ = look(azure)
        self.assertEqual(1, code)
        self.assertEqual(f"  gatehousepg | {POSTGRES} | NOT READ: (AuthorizationFailed) no access", line(part(said, "NETWORK"), "gatehousepg |"))
        azure = FakeAzure()
        azure.resources.append(resource("pg/../x", POSTGRES))
        code, said, azure = look(azure)
        self.assertEqual(f"  pg/../x | {POSTGRES} | NOT READ: the name of the server is not one this check puts in a url", line(part(said, "NETWORK"), "pg/../x |"))
        self.assertFalse(any("pg/../x" in " ".join(command) for command in azure.asked if command[0] == "rest"))

    def test_a_kind_that_says_it_in_one_flag_is_printed_as_it_says_and_taken_as_open(self):
        for kind in ("Microsoft.KeyVault/vaults", "Microsoft.AppConfiguration/configurationStores", "Microsoft.EventGrid/topics",
                     "Microsoft.ContainerRegistry/registries", "Microsoft.CognitiveServices/accounts", "Microsoft.App/managedEnvironments"):
            self.assertIn(kind.lower(), check.FLAG_ALONE)
            properties = {"appLogsConfiguration": {"destination": "none"}} if kind == ENVIRONMENT else {}
            self.assertEqual(["it takes calls from any address (publicNetworkAccess is Enabled)", "DIFFERS: the rules do not accept that for this resource"],
                             self.words(kind, dict(properties, publicNetworkAccess="Enabled")), kind)
            for flag, said in (("Disabled", "Disabled"), ("SecuredByPerimeter", "SecuredByPerimeter"), (None, "not set")):
                self.assertEqual([f"it is taken as open to any address (publicNetworkAccess is {said}): what another word than Enabled shuts for a "
                                  "resource of this kind was not read on Microsoft Learn yet", "DIFFERS: the rules do not accept that for this resource"],
                                 self.words(kind, dict(properties, publicNetworkAccess=flag)), kind)
        self.assertEqual(6, len(check.FLAG_ALONE))

    def test_a_flag_that_says_disabled_on_such_a_kind_still_needs_a_rule(self):
        code, lines, said, _ = self.one(VAULT, {"publicNetworkAccess": "Disabled"}, accept=ANYWHERE)
        self.assertEqual(0, code)
        self.assertTrue(lines[0].endswith("| the rules accept calls from any address for this resource: A reason. | as the rules say"))
        self.assertEqual([], notes(said))

    def test_a_kind_for_which_nothing_is_read_is_taken_as_open_and_is_not_asked(self):
        for kind in ("Microsoft.ServiceBus/namespaces", SITE, "Microsoft.Insights/components", "Microsoft.OperationalInsights/workspaces",
                     "Microsoft.Search/searchServices"):
            azure = FakeAzure()
            azure.resources.append(resource("thing", kind, properties={"publicNetworkAccess": "Disabled"}))
            _, said, azure = look(azure, rules(networkAllowed=open_to(FakeAzure())))
            self.assertEqual(f"  thing | {kind} | it is taken as open to any address: this check reads no setting for the network of a resource of this kind | "
                             "DIFFERS: the rules do not accept that for this resource", line(part(said, "NETWORK"), "thing |"), kind)
            asked = [command[command.index("--query") + 1] for command in azure.asked
                     if command[:2] == ["resource", "show"] and command[command.index("-n") + 1] == "thing"]
            self.assertFalse(any("publicNetworkAccess" in query or "ingress" in query for query in asked), asked)

    def test_a_kind_that_takes_no_call_of_its_own_is_a_note_and_has_no_line(self):
        azure = FakeAzure()
        for name, kind in (("gatehouseid", "Microsoft.ManagedIdentity/userAssignedIdentities"), ("Smart Detection", "microsoft.insights/actiongroups"),
                           ("gatehousefnplan", "Microsoft.Web/serverFarms"), ("gatehouseai/gatehouse", "Microsoft.CognitiveServices/accounts/projects")):
            azure.resources.append(resource(name, kind))
        code, said, _ = look(azure)
        lines = part(said, "NETWORK")
        self.assertEqual(0, code)
        self.assertIn("  note: 4 resource(s) are of a kind that takes no call of its own: gatehouseai/gatehouse, gatehousefnplan, gatehouseid, Smart Detection.", lines)
        self.assertFalse(any(text.startswith(("  gatehouseid |", "  Smart Detection |", "  gatehousefnplan |", "  gatehouseai/gatehouse |")) for text in lines))

    def test_the_part_asks_for_the_settings_it_names_and_for_nothing_else(self):
        azure = FakeAzure()
        azure.resources += [resource("st", STORAGE), resource("kv", VAULT, properties={"enableRbacAuthorization": True})]
        _, _, azure = look(azure)
        asked = {command[command.index("-n") + 1]: command[command.index("--query") + 1] for command in azure.asked
                 if command[:2] == ["resource", "show"] and not command[command.index("--query") + 1].startswith(("{s0:", "{tls:", "{kind:"))}
        self.assertEqual({
            "gatehouse-hub": "{mode:properties.configuration.activeRevisionsMode, external:properties.configuration.ingress.external, "
                             "port:properties.configuration.ingress.targetPort}",
            "gatehousecosmos": "{flag:properties.publicNetworkAccess, addresses:properties.ipRules, filter:properties.isVirtualNetworkFilterEnabled, "
                               "networks:properties.virtualNetworkRules}",
            "st": "{flag:properties.publicNetworkAccess, action:properties.networkAcls.defaultAction, addresses:properties.networkAcls.ipRules, "
                  "networks:properties.networkAcls.virtualNetworkRules}",
            "gatehouseai": "{flag:properties.publicNetworkAccess}", "gatehousecs": "{flag:properties.publicNetworkAccess}",
            "kv": "{flag:properties.publicNetworkAccess}"}, asked)

    def test_no_address_and_no_network_of_a_rule_is_ever_printed(self):
        azure = FakeAzure()
        azure.resources[0]["properties"].update({"ipRules": [{"ipAddressOrRange": ADDRESSES[0]}, {"ipAddressOrRange": ADDRESSES[1]}],
                                                 "isVirtualNetworkFilterEnabled": True, "virtualNetworkRules": [{"id": SUBNET}]})
        azure.resources += [
            resource("st", STORAGE, properties={"networkAcls": {"defaultAction": "Deny", "ipRules": [{"value": ADDRESSES[0], "action": "Allow"}],
                                                                "virtualNetworkRules": [{"id": SUBNET, "action": "Allow"}]}}),
            resource("pg", POSTGRES)]
        azure.firewalls["pg"] = [firewall_rule("home", ADDRESSES[2], ADDRESSES[3])]
        _, said, _ = look(azure)
        everything = "\n".join(said)
        self.assertIn("(2 rule(s) for addresses, 1 for networks)", line(part(said, "NETWORK"), "gatehousecosmos |"))
        self.assertIn("(1 rule(s), 246 address(es))", line(part(said, "NETWORK"), "pg |"))
        for secret in ADDRESSES + (SUBNET, "office", "desks", "home"):
            self.assertNotIn(secret, everything)

    def test_a_resource_that_cannot_be_read_is_said_and_red_and_the_others_are_still_held(self):
        azure = FakeAzure()
        azure.resources[0]["name"] = "elsewhere"   # the list names it, and a read of it finds nothing
        real = azure.shown
        azure.shown = lambda name, kind: (_ for _ in ()).throw(check.CannotRead("(ResourceNotFound) gone")) if name == "elsewhere" else real(name, kind)
        code, said, _ = look(azure, rules(networkAllowed=open_to(FakeAzure())))
        lines = part(said, "NETWORK")
        self.assertEqual(1, code)
        self.assertEqual(f"  elsewhere | {COSMOS_KIND} | NOT READ: (ResourceNotFound) gone", line(lines, "elsewhere |"))
        self.assertTrue(line(lines, "gatehouseai |").endswith("| as the rules say"))
        self.assertTrue(line(lines, "gatehouse-hub |").endswith("| as the rules say"))

    def test_an_answer_that_is_no_settings_is_not_read(self):
        azure = FakeAzure()
        azure.resources.append(resource("kv", VAULT, properties={"enableRbacAuthorization": True}))
        real = azure.__call__
        answers = lambda arguments: "x" if "{flag:properties.publicNetworkAccess}" in arguments and "kv" in arguments else real(arguments)  # noqa: E731
        said = []
        held = rules(networkAllowed=open_to(azure))
        code = check.run(check.check_request({"reason": REASON}), check.check_rules(held), GROUP, answers, said.append)
        self.assertEqual(1, code)
        self.assertEqual(f"  kv | {VAULT} | NOT READ: the resource did not give its settings", line(part(said, "NETWORK"), "kv |"))

    def test_the_evidence_account_is_named_with_the_command_of_the_operator_and_is_not_counted(self):
        _, said, _ = look()
        lines = part(said, "NETWORK")
        self.assertEqual(
            "  gatehouseevidence | Microsoft.Storage/storageAccounts | not read by the pipeline: the evidence account is in its own resource group, "
            "where the pipeline has no role. The operator reads it with: az storage account show -g gatehouseevidence -n gatehouseevidence "
            "--query \"{publicNetworkAccess:publicNetworkAccess, defaultAction:networkRuleSet.defaultAction}\"", lines[-2])
        self.assertEqual(check.NETWORK_NOT_READ_HERE, lines[-1])
        self.assertIn("It counts the rules a resource has for addresses and networks and prints none of them.", lines[-1])
        self.assertEqual("DATA CHECK: 38 line(s) as the rules say, 0 differ, 0 not read.", said[-1])

    def test_the_rules_refuse_calls_they_do_not_know_and_a_resource_named_twice(self):
        entry = {"name": "gatehousekv", "type": VAULT, "what": ANYWHERE, "why": "The operator."}
        for held, words in (
                (rules(networkAllowed=[dict(entry, what="calls from anywhere")]), "accept calls the check does not know (networkAllowed): 'calls from anywhere' for gatehousekv"),
                (rules(networkAllowed=[dict(entry, what="a key")]), "accept calls the check does not know (networkAllowed): 'a key' for gatehousekv"),
                (rules(networkAllowed=[entry, dict(entry)]), "say twice from where one resource may take calls (networkAllowed)"),
                (rules(networkAllowed=[entry, dict(entry, type=VAULT.lower(), what=NAMED)]), "say twice from where one resource may take calls (networkAllowed)")):
            with self.assertRaises(SystemExit) as stop:
                check.check_rules(held)
            self.assertIn(words, str(stop.exception))
        for missing in ("name", "type", "what", "why"):
            with self.assertRaises(SystemExit):
                check.check_rules(rules(networkAllowed=[{key: value for key, value in entry.items() if key != missing}]))
        with self.assertRaises(SystemExit):
            check.check_rules(rules(networkAllowed=[dict(entry, why=" ")]))
        self.assertEqual([entry], check.check_rules(rules(networkAllowed=[entry]))["networkAllowed"])

    def test_the_rules_of_the_repository_accept_for_the_server_what_its_bicep_file_makes(self):
        held = check.load_rules(ROOT / "rules" / "data-rules.json")
        bicep = (ROOT / "infra" / "12-postgres.bicep").read_text(encoding="utf-8")
        self.assertIn("startIpAddress: '0.0.0.0'\n    endIpAddress: '0.0.0.0'", bicep)
        self.assertEqual(1, bicep.count("firewallRules@"))
        server = [entry for entry in held["networkAllowed"] if entry["type"].lower() == POSTGRES.lower()]
        self.assertEqual([OF_AZURE], [entry["what"] for entry in server])

    def test_the_rules_of_the_repository_accept_nothing_for_a_container_app(self):
        held = check.load_rules(ROOT / "rules" / "data-rules.json")
        self.assertEqual([], [entry["name"] for entry in held["networkAllowed"] if entry["type"].lower() == APP.lower()])
        self.assertNotIn("ingress", (ROOT / "infra" / "10-hub.bicep").read_text(encoding="utf-8"))


class AccessRules(unittest.TestCase):
    def refuse(self, held, words):
        with self.assertRaises(SystemExit) as stopped:
            check.check_rules(held)
        self.assertIn(words, str(stopped.exception))

    def test_the_rules_must_say_who_may_hold_which_role(self):
        held = rules()
        del held["access"]
        self.refuse(held, "who may hold which role (access)")
        self.refuse(rules(access=[]), "who may hold which role (access)")
        six = "in six lists and nothing else"
        self.refuse(rules(access={"roles": []}), f"{six}: roles, cosmosDataRoles, cosmosCustomRoles, runsAs, functions, signIn")
        self.refuse(rules(access={"roles": [], "cosmosDataRoles": []}), six)
        self.refuse(rules(access={"roles": [], "cosmosDataRoles": [], "cosmosCustomRoles": []}), six)
        # The four lists of 13 November in the afternoon are not enough since the evening: what starts a Function is said too.
        self.refuse(rules(access={"roles": [], "cosmosDataRoles": [], "cosmosCustomRoles": [], "runsAs": []}), six)
        # And the five of that evening are not enough since 15 November: what a Function app asks of a caller beside a key is said too.
        self.refuse(rules(access={"roles": [], "cosmosDataRoles": [], "cosmosCustomRoles": [], "runsAs": [], "functions": []}), six)
        lists = {"roles": [], "cosmosDataRoles": [], "cosmosCustomRoles": [], "runsAs": [], "functions": [], "signIn": []}
        self.refuse(rules(access=dict(lists, keys=[])), six)
        for name in lists:
            self.refuse(rules(access=dict(lists, **{name: {}})), f"access, {name} must be a list")

    def test_the_lists_may_be_empty(self):
        empty = {"roles": [], "cosmosDataRoles": [], "cosmosCustomRoles": [], "runsAs": [], "functions": [], "signIn": []}
        self.assertEqual(empty, check.check_rules(rules(access=dict(empty)))["access"])

    def test_a_custom_role_says_its_name_what_it_allows_and_why(self):
        whole = {"role": "Gatehouse timeline writer", "allows": [READ_METADATA, CREATE_ITEMS], "why": "x"}
        self.assertEqual([whole], check.check_rules(rules(access=access(custom=[whole])))["access"]["cosmosCustomRoles"])
        for field in whole:
            less = dict(whole)
            del less[field]
            self.refuse(rules(access=access(custom=[less])), "each entry of access, cosmosCustomRoles holds role, allows, why, and nothing else")
        self.refuse(rules(access=access(custom=[dict(whole, on="the account")])), "and nothing else")
        self.refuse(rules(access=access(custom=["Gatehouse timeline writer"])), "holds role, allows, why")
        for field in ("role", "why"):
            self.refuse(rules(access=access(custom=[dict(whole, **{field: " "})])), f"an entry of access, cosmosCustomRoles has no {field}")
        for allows in ([], "create", [READ_METADATA, " "], [READ_METADATA, 7], None):
            self.refuse(rules(access=access(custom=[dict(whole, allows=allows)])), "what a custom role allows is a list of data actions, at least one")
        self.refuse(rules(access=access(custom=[dict(whole, allows=[READ_METADATA, READ_METADATA.upper()])])), "names a data action twice")

    def test_a_custom_role_is_named_once(self):
        whole = {"role": "Gatehouse timeline writer", "allows": [READ_METADATA], "why": "x"}
        self.refuse(rules(access=access(custom=[whole, dict(whole, why="y")])), "name a custom role twice (access, cosmosCustomRoles)")
        self.refuse(rules(access=access(custom=[whole, dict(whole, role="gatehouse TIMELINE writer")])), "name a custom role twice")

    def test_an_entry_says_who_which_role_where_and_why(self):
        whole = {"who": "gatehouseid", "role": "Reader", "on": "the resource group", "why": "x"}
        for part in ("roles", "cosmosDataRoles"):
            for field in whole:
                less = dict(whole)
                del less[field]
                self.refuse(rules(access=access(**{("roles" if part == "roles" else "data"): [less]})), f"each entry of access, {part} holds who, role, on, why")
                empty = dict(whole, **{field: " "})
                self.refuse(rules(access=access(**{("roles" if part == "roles" else "data"): [empty]})), f"an entry of access, {part} has no {field}")
        self.refuse(rules(access=access(roles=[dict(whole, label="the owner")])), "and nothing else")

    def test_an_assignment_is_named_once(self):
        whole = {"who": "gatehouseid", "role": "Reader", "on": "the resource group", "why": "x"}
        self.refuse(rules(access=access(roles=[whole, dict(whole, why="y")])), "name a role assignment twice (access, roles)")
        self.refuse(rules(access=access(data=[whole, dict(whole, why="y")])), "name a role assignment twice (access, cosmosDataRoles)")
        other = check.check_rules(rules(access=access(roles=[whole, dict(whole, on="the subscription")])))
        self.assertEqual(2, len(other["access"]["roles"]))

    def test_the_rules_of_the_repository_name_nobody_by_an_id(self):
        text = (ROOT / "rules" / "data-rules.json").read_text(encoding="utf-8")
        self.assertIsNone(check.AN_ID.search(text))
        self.assertNotIn("@", text)

    PERSON = re.compile(r"^(user|group|application|principal) [0-9a-f]{12}$")

    def test_each_role_of_an_identity_in_the_rules_of_the_repository_says_the_bicep_file_that_makes_it(self):
        # An identity of the prototype holds a role because a Bicep file gives it. A person may
        # hold one that was given by hand: then the reason says so, and names no file.
        held = check.load_rules(ROOT / "rules" / "data-rules.json")["access"]
        for part, made_as in (("roles", "'Microsoft.Authorization/roleAssignments@"), ("cosmosDataRoles", "/sqlRoleAssignments@")):
            self.assertTrue(held[part], part)
            for entry in held[part]:
                files = re.findall(r"infra/\d\d-[a-z-]+\.bicep", entry["why"])
                if self.PERSON.match(entry["who"]):
                    self.assertTrue(files or "by hand" in entry["why"] or "in no Bicep file" in entry["why"] or entry["on"] == "the subscription", entry)
                else:
                    self.assertTrue(files, f"no Bicep file in the reason of {entry['who']} | {entry['role']} | {entry['on']}")
                for name in files:
                    self.assertIn(made_as, (ROOT / name).read_text(encoding="utf-8"), f"{name} makes no assignment of this kind")

    def test_a_person_enters_the_rules_of_the_repository_only_with_who_confirmed_the_fingerprint(self):
        # A fingerprint says nothing to a reader. The reason of an entry that names somebody by
        # one says who held it against the account it stands for.
        held = check.load_rules(ROOT / "rules" / "data-rules.json")["access"]
        people = [entry for entry in held["roles"] + held["cosmosDataRoles"] if self.PERSON.match(entry["who"])]
        self.assertTrue(people)
        for entry in people:
            self.assertIn("Confirmed by ", entry["why"], entry["who"])

    def test_no_person_in_the_rules_of_the_repository_may_change_a_record_or_give_a_role(self):
        # What the owner agreed to on 11 November 2026: a person looks, and does not hold a role
        # that changes the records of the hub, sends a message or gives a role, on the prototype.
        # The owner of the subscription is the one exception, and is named as such.
        held = check.load_rules(ROOT / "rules" / "data-rules.json")["access"]
        wide = ("Contributor", "Data Owner", "User Access Administrator", "Role Based Access Control Administrator", "Data Sender")
        for entry in held["roles"] + held["cosmosDataRoles"]:
            if not self.PERSON.match(entry["who"]):
                continue
            if entry["role"] in ("Owner", "App Configuration Data Owner"):
                continue
            self.assertFalse(any(word in entry["role"] for word in wide), f"{entry['who']} | {entry['role']} | {entry['on']}")


class Access(unittest.TestCase):
    def test_each_assignment_the_rules_name_is_said_with_its_reason(self):
        code, said, _ = look()
        self.assertEqual(0, code)
        self.assertIn("ACCESS: who holds which role, at, above and below the resource group.", said)
        self.assertEqual(
            "  gatehouseid | Azure Service Bus Data Receiver | on Microsoft.ServiceBus/namespaces/gatehousesb | "
            "the rules say why: The hub takes its work from the queue. | as the rules say",
            line(said, "gatehouseid | Azure Service Bus Data Receiver"))
        self.assertEqual(
            "  gatehouse-deploy | Contributor | on the resource group | the rules say why: The pipeline deploys. | as the rules say",
            line(said, "gatehouse-deploy |"))
        self.assertEqual(
            "  identity of gatehouseai | Reader | on the resource group | the rules say why: The account reads its project. | as the rules say",
            line(said, "identity of gatehouseai |"))
        self.assertEqual(
            f"  user {mark(OWNER)} | Owner | on the subscription | the rules say why: The owner of the subscription. | as the rules say",
            line(said, "user "))

    def test_a_person_is_said_by_twelve_signs_of_the_object_id_whatever_its_letters(self):
        self.assertEqual(12, len(mark(OWNER)))
        self.assertEqual(mark(OWNER), check.fingerprint(OWNER.lower()))
        self.assertEqual(mark(OWNER), check.fingerprint(f" {OWNER.upper()} "))
        self.assertNotEqual(mark(OWNER), mark(TEAM))

    def test_an_assignment_the_rules_do_not_name_is_red(self):
        azure = FakeAzure()
        azure.assignments.append(assignment(TEAM, "Group", "Contributor", RG))
        code, said, _ = look(azure)
        self.assertEqual(1, code)
        self.assertEqual(
            f"  group {mark(TEAM)} | Contributor | on the resource group | DIFFERS: the rules do not name this assignment",
            line(said, "group "))
        self.assertEqual("DATA CHECK: 38 line(s) as the rules say, 1 differ, 0 not read.", said[-1])

    def test_a_rule_nobody_holds_is_red(self):
        held = rules()
        held["access"]["roles"].append({"who": "gatehouseid", "role": "Owner", "on": "the resource group", "why": "x"})
        code, said, _ = look(held=held)
        self.assertEqual(1, code)
        self.assertIn("  gatehouseid | Owner | on the resource group | DIFFERS: the rules name an assignment that is not there", said)

    def test_a_rule_is_for_one_holder_one_role_and_one_place(self):
        for other in (
                assignment(DEPLOY, "ServicePrincipal", "Azure Service Bus Data Receiver", f"{RG}/providers/Microsoft.ServiceBus/namespaces/gatehousesb"),
                assignment(HUB, "ServicePrincipal", "Contributor", f"{RG}/providers/Microsoft.ServiceBus/namespaces/gatehousesb"),
                assignment(HUB, "ServicePrincipal", "Azure Service Bus Data Receiver", RG),
                assignment(HUB, "ServicePrincipal", "Azure Service Bus Data Receiver", f"{RG}/providers/Microsoft.ServiceBus/namespaces/gatehousesb/queues/gatehouse-work")):
            azure = FakeAzure()
            azure.assignments.append(other)
            code, said, _ = look(azure)
            self.assertEqual(1, code)
            self.assertEqual(1, len([text for text in said if "the rules do not name this assignment" in text]), said)
            self.assertEqual("DATA CHECK: 38 line(s) as the rules say, 1 differ, 0 not read.", said[-1])

    def who(self, principal, kind):
        azure = FakeAzure()
        azure.assignments = [assignment(principal, kind, "Reader", RG)]
        _, said, _ = look(azure)
        return next(
            text for text in said
            if "| Reader | on the resource group |" in text and "that is not there" not in text).strip().split(" | ")[0]

    def test_who_holds_a_role_is_said_without_an_id(self):
        self.assertEqual("gatehouseid", self.who(HUB, "ServicePrincipal"))
        self.assertEqual("gatehouseid", self.who(HUB.upper(), "ServicePrincipal"))
        self.assertEqual("identity of gatehouseai", self.who(AI, "ServicePrincipal"))
        self.assertEqual(f"user {mark(OWNER)}", self.who(OWNER, "User"))
        self.assertEqual(f"group {mark(TEAM)}", self.who(TEAM, "Group"))
        self.assertEqual(f"application {mark(OUTSIDE)}", self.who(OUTSIDE, "ServicePrincipal"))
        self.assertEqual(f"principal {mark(OUTSIDE)}", self.who(OUTSIDE, "ForeignGroup"))
        self.assertEqual(f"principal {mark(OUTSIDE)}", self.who(OUTSIDE, None))

    def place(self, scope):
        azure = FakeAzure()
        azure.assignments = [assignment(TEAM, "Group", "Reader", scope)]
        _, said, _ = look(azure)
        return next(text for text in said if f"group {mark(TEAM)} | Reader | on " in text).split(" | on ")[1].split(" | ")[0]

    def test_where_an_assignment_is_is_said_from_the_resource_group(self):
        self.assertEqual("the resource group", self.place(RG))
        self.assertEqual("the resource group", self.place(RG.replace("resourceGroups/gatehousedev", "resourcegroups/GatehouseDev") + "/"))
        self.assertEqual("Microsoft.KeyVault/vaults/gatehousekv", self.place(f"{RG}/providers/Microsoft.KeyVault/vaults/gatehousekv"))
        self.assertEqual(
            "Microsoft.Storage/storageAccounts/gatehousest/blobServices/default/containers/evidence",
            self.place(f"{RG}/providers/Microsoft.Storage/storageAccounts/gatehousest/blobServices/default/containers/evidence"))
        self.assertEqual("the subscription", self.place(f"/subscriptions/{SUB}"))
        self.assertEqual("the subscription", self.place(f"/subscriptions/{SUB}/"))
        self.assertEqual("the root of the tenant", self.place("/"))
        self.assertEqual(f"a management group ({mark(SUB)})", self.place(f"/providers/Microsoft.Management/managementGroups/{SUB}"))
        self.assertEqual(
            f"elsewhere in the subscription ({mark('/resourceGroups/another')})", self.place(f"/subscriptions/{SUB}/resourceGroups/another"))
        self.assertEqual(
            f"elsewhere in the subscription ({mark('/resourceGroups/gatehousedev2')})", self.place(f"/subscriptions/{SUB}/resourceGroups/gatehousedev2"))
        inside_another = "/resourceGroups/another/providers/Microsoft.KeyVault/vaults/theirs"
        self.assertEqual(
            f"elsewhere in the subscription ({mark(inside_another)})", self.place(f"/subscriptions/{SUB}{inside_another}"))
        self.assertEqual("a place the answer did not give", self.place(""))

    def test_a_role_is_found_by_its_id_whatever_the_letters(self):
        azure = FakeAzure()
        held = azure.assignments[1]["properties"]
        held["roleDefinitionId"] = held["roleDefinitionId"].upper()
        azure.data_roles["gatehousecosmos"][1]["roleDefinitionId"] = azure.data_roles["gatehousecosmos"][1]["roleDefinitionId"].upper() + "/"
        code, said, _ = look(azure)
        self.assertEqual(0, code)
        self.assertIn("as the rules say", line(said, "gatehouse-deploy | Contributor"))
        self.assertIn("as the rules say", line(said, "gatehouseid | Gatehouse timeline writer"))

    def test_a_role_azure_does_not_define_is_said_as_such(self):
        azure = FakeAzure()
        azure.assignments.append(assignment(TEAM, "Group", "0a0a0a0a-1111-4222-8333-444444444444", RG))
        code, said, _ = look(azure)
        self.assertEqual(1, code)
        self.assertIn("| a role that is not defined (0a0a0a0a-1111-4222-8333-444444444444) | on the resource group | DIFFERS", line(said, "group "))

    def test_an_assignment_with_a_condition_is_not_the_plain_one_the_rules_name(self):
        azure = FakeAzure()
        azure.assignments[1] = assignment(DEPLOY, "ServicePrincipal", "Contributor", RG, condition="@Resource[x] StringEquals 'y'")
        code, said, _ = look(azure)
        self.assertEqual(1, code)
        self.assertIn(
            "  gatehouse-deploy | Contributor (with a condition) | on the resource group | DIFFERS: the rules do not name this assignment", said)
        self.assertIn("  gatehouse-deploy | Contributor | on the resource group | DIFFERS: the rules name an assignment that is not there", said)

    def test_the_list_is_read_page_after_page(self):
        azure = FakeAzure()
        second = "https://management.azure.com/subscriptions/x/next?page=2"
        azure.pages[ASSIGNMENTS_URL] = {"value": azure.assignments[:1], "nextLink": second}
        azure.pages[second] = {"value": azure.assignments[1:]}
        code, said, _ = look(azure)
        self.assertEqual(0, code)
        self.assertEqual("DATA CHECK: 38 line(s) as the rules say, 0 differ, 0 not read.", said[-1])
        urls = [command[command.index("--url") + 1] for command in azure.asked if command[0] == "rest"]
        self.assertEqual([TABLES_URL, DEFINITIONS_URL, ASSIGNMENTS_URL, second], urls)

    def test_a_list_that_never_ends_is_not_read(self):
        azure = FakeAzure()
        azure.pages[ASSIGNMENTS_URL] = {"value": azure.assignments[:1], "nextLink": ASSIGNMENTS_URL}
        code, said, _ = look(azure)
        self.assertEqual(1, code)
        self.assertIn("  the role assignments | NOT READ: a list of more than 50 pages", said)

    def test_the_subscription_is_asked_for_by_a_token_and_never_by_its_id(self):
        _, _, azure = look()
        urls = [command[command.index("--url") + 1] for command in azure.asked if command[0] == "rest"]
        self.assertEqual([TABLES_URL, DEFINITIONS_URL, ASSIGNMENTS_URL], urls)
        self.assertTrue(all("/subscriptions/{subscriptionId}/resourceGroups/gatehousedev/" in url for url in urls))

    def test_the_roles_are_asked_of_the_group_the_check_is_given(self):
        azure = FakeAzure()
        azure.group = "another"
        _, _, azure = look(azure, group="another")
        urls = [command[command.index("--url") + 1] for command in azure.asked if command[0] == "rest"]
        self.assertEqual(
            [url.replace("gatehousedev", "another") for url in (TABLES_URL, DEFINITIONS_URL, ASSIGNMENTS_URL)], urls)

    def test_what_cannot_be_read_is_said_and_red(self):
        for url, words in ((ASSIGNMENTS_URL, "(AuthorizationFailed) no access"), (DEFINITIONS_URL, "(Throttled) later")):
            azure = FakeAzure()
            azure.broken[url] = words
            code, said, _ = look(azure)
            self.assertEqual(1, code)
            self.assertIn(f"  the role assignments | NOT READ: {words}", said)
            self.assertEqual("DATA CHECK: 34 line(s) as the rules say, 0 differ, 1 not read.", said[-1])

    def test_an_answer_that_is_no_list_is_not_read(self):
        for answer in ({"error": "x"}, {"value": None}, [], None):
            azure = FakeAzure()
            azure.pages[ASSIGNMENTS_URL] = answer
            code, said, _ = look(azure)
            self.assertEqual(1, code)
            self.assertIn("  the role assignments | NOT READ: an answer that is not a list of values", said)

    def test_an_empty_list_of_assignments_is_not_taken_as_fine(self):
        azure = FakeAzure()
        azure.assignments = []
        code, said, _ = look(azure, rules(access=access(roles=[])))
        self.assertEqual(1, code)
        self.assertIn("  the role assignments | NOT READ: no role assignment came back. An empty answer is not taken as fine", said)

    def test_identities_that_cannot_be_read_are_said_and_their_roles_are_not_taken_as_named(self):
        azure = FakeAzure()
        azure.broken[("identity", "list")] = "(Throttled) later"
        code, said, _ = look(azure)
        self.assertEqual(1, code)
        self.assertIn("  the managed identities of the resource group | NOT READ: (Throttled) later", said)
        self.assertIn(
            f"  application {mark(HUB)} | Azure Service Bus Data Receiver | on Microsoft.ServiceBus/namespaces/gatehousesb | "
            "DIFFERS: the rules do not name this assignment", said)

    def test_the_check_says_what_it_does_not_read(self):
        _, said, _ = look()
        self.assertEqual(1, said.count(check.NOT_READ_HERE))
        for words in ("who is in a group", "waits to be activated", "deny assignment", "PostgreSQL", "the board", "a key of a door"):
            self.assertIn(words, check.NOT_READ_HERE)


class CosmosAccess(unittest.TestCase):
    def test_each_data_role_the_rules_name_is_said_with_its_reason(self):
        code, said, _ = look()
        self.assertEqual(0, code)
        self.assertIn("ACCESS TO THE DATA OF COSMOS: the roles the account itself gives.", said)
        self.assertEqual(
            "  gatehouseid | Cosmos DB Built-in Data Contributor | on dbs/gatehouse/colls/runs | "
            "the rules say why: The hub writes run records. | as the rules say",
            line(said, "gatehouseid | Cosmos DB Built-in Data Contributor"))
        self.assertEqual(
            "  gatehouseid | Gatehouse timeline writer | on dbs/gatehouse/colls/traceability | "
            "the rules say why: The hub adds entries to the timeline and can do nothing else there. | as the rules say",
            line(said, "gatehouseid | Gatehouse timeline writer"))

    def test_a_data_role_on_the_whole_account_is_not_the_one_on_a_container(self):
        azure = FakeAzure()
        azure.data_roles["gatehousecosmos"].append(data_role(HUB, "00000000-0000-0000-0000-000000000002", COSMOS_ID))
        code, said, _ = look(azure)
        self.assertEqual(1, code)
        self.assertIn(
            "  gatehouseid | Cosmos DB Built-in Data Contributor | on the account | DIFFERS: the rules do not name this assignment", said)
        azure.data_roles["gatehousecosmos"][-1]["scope"] = COSMOS_ID + "/"
        _, said, _ = look(azure)
        self.assertIn(
            "  gatehouseid | Cosmos DB Built-in Data Contributor | on the account | DIFFERS: the rules do not name this assignment", said)

    def test_the_account_is_found_in_a_scope_whatever_the_letters(self):
        azure = FakeAzure()
        for held in azure.data_roles["gatehousecosmos"]:
            held["scope"] = held["scope"].replace("databaseAccounts/gatehousecosmos", "DATABASEACCOUNTS/GatehouseCosmos")
        code, said, _ = look(azure)
        self.assertEqual(0, code)
        self.assertIn("on dbs/gatehouse/colls/runs | the rules say why", line(said, "gatehouseid | Cosmos DB Built-in Data Contributor"))

    def test_the_two_roles_every_account_has_are_named_even_when_the_account_does_not_list_them(self):
        azure = FakeAzure()
        azure.data_definitions["gatehousecosmos"] = azure.data_definitions["gatehousecosmos"][:1]
        azure.data_roles["gatehousecosmos"].append(data_role(TEAM, "00000000-0000-0000-0000-000000000001", COSMOS_ID))
        _, said, _ = look(azure)
        self.assertIn("as the rules say", line(said, "gatehouseid | Cosmos DB Built-in Data Contributor"))
        self.assertIn(
            f"  principal {mark(TEAM)} | Cosmos DB Built-in Data Reader | on the account | DIFFERS: the rules do not name this assignment", said)

    def test_a_holder_is_said_with_the_kind_its_role_assignments_of_azure_give_it(self):
        # The account gives a data role to an id and says nothing of what the id is. The role
        # assignments of Azure do, so one person has one name in both parts of the check.
        azure = FakeAzure()
        azure.assignments.append(assignment(OUTSIDE, "ServicePrincipal", "Reader", RG))
        azure.data_roles["gatehousecosmos"] += [
            data_role(OWNER.lower(), "00000000-0000-0000-0000-000000000002", COSMOS_ID),
            data_role(OUTSIDE.upper(), "00000000-0000-0000-0000-000000000001", COSMOS_ID),
            data_role(TEAM, "00000000-0000-0000-0000-000000000001", COSMOS_ID),
        ]
        _, said, _ = look(azure)
        self.assertIn(
            f"  user {mark(OWNER)} | Cosmos DB Built-in Data Contributor | on the account | DIFFERS: the rules do not name this assignment", said)
        self.assertIn(
            f"  application {mark(OUTSIDE)} | Cosmos DB Built-in Data Reader | on the account | DIFFERS: the rules do not name this assignment", said)
        # TEAM holds no role of Azure here, so nothing says what it is.
        self.assertIn(
            f"  principal {mark(TEAM)} | Cosmos DB Built-in Data Reader | on the account | DIFFERS: the rules do not name this assignment", said)
        self.assertEqual([], notes(said))

    def test_a_rule_names_a_person_the_same_way_in_both_lists(self):
        azure = FakeAzure()
        azure.data_roles["gatehousecosmos"].append(data_role(OWNER, "00000000-0000-0000-0000-000000000002", COSMOS_ID))
        held = rules()
        held["access"]["cosmosDataRoles"].append({
            "who": f"user {mark(OWNER)}", "role": "Cosmos DB Built-in Data Contributor", "on": "the account",
            "why": "The operator reads the records."})
        code, said, _ = look(azure, held)
        self.assertEqual(0, code)
        self.assertEqual(
            f"  user {mark(OWNER)} | Cosmos DB Built-in Data Contributor | on the account | "
            "the rules say why: The operator reads the records. | as the rules say",
            line(said, f"user {mark(OWNER)} | Cosmos"))
        self.assertEqual("DATA CHECK: 39 line(s) as the rules say, 0 differ, 0 not read.", said[-1])

    def test_an_identity_of_the_resource_group_keeps_its_name(self):
        _, said, _ = look()
        self.assertFalse(any(text.strip().startswith("application ") for text in said), said)
        self.assertIn("as the rules say", line(said, "gatehouseid | Gatehouse timeline writer"))

    def test_without_the_role_assignments_of_azure_the_kind_is_not_known_and_the_check_says_so(self):
        azure = FakeAzure()
        azure.broken[ASSIGNMENTS_URL] = "(Throttled) later"
        azure.data_roles["gatehousecosmos"].append(data_role(OWNER, "00000000-0000-0000-0000-000000000002", COSMOS_ID))
        code, said, _ = look(azure)
        self.assertEqual(1, code)
        self.assertIn(
            f"  principal {mark(OWNER)} | Cosmos DB Built-in Data Contributor | on the account | DIFFERS: the rules do not name this assignment", said)
        self.assertEqual([check.KIND_NOT_KNOWN], notes(said))
        at = said.index(check.KIND_NOT_KNOWN)
        self.assertEqual("ACCESS TO THE DATA OF COSMOS: the roles the account itself gives.", said[at - 1])
        self.assertIn("were not read", check.KIND_NOT_KNOWN)
        self.assertIn("a user, a group or an application", check.KIND_NOT_KNOWN)

    def test_a_data_role_the_account_does_not_define_is_said_as_such(self):
        azure = FakeAzure()
        azure.data_roles["gatehousecosmos"].append(data_role(HUB, "9f9f9f9f-1111-4222-8333-444444444444", COSMOS_ID))
        code, said, _ = look(azure)
        self.assertEqual(1, code)
        self.assertIn(
            "  gatehouseid | a role that is not defined (9f9f9f9f-1111-4222-8333-444444444444) | on the account | "
            "DIFFERS: the rules do not name this assignment", said)

    def test_a_rule_nobody_holds_is_red(self):
        azure = FakeAzure()
        azure.data_roles["gatehousecosmos"].pop()
        code, said, _ = look(azure)
        self.assertEqual(1, code)
        self.assertIn(
            "  gatehouseid | Gatehouse timeline writer | on dbs/gatehouse/colls/traceability | "
            "DIFFERS: the rules name an assignment that is not there", said)

    def test_an_account_that_gives_nobody_a_role_says_so(self):
        azure = FakeAzure()
        azure.data_roles["gatehousecosmos"] = []
        code, said, _ = look(azure, rules(access=access(data=[])))
        self.assertEqual(0, code)
        self.assertEqual(["  note: the account gives nobody a role on its data."], notes(said))
        code, said, _ = look(azure)
        self.assertEqual(1, code)
        self.assertEqual(2, len([text for text in said if "the rules name an assignment that is not there" in text]))

    def test_a_scope_of_another_account_is_not_said_as_this_one(self):
        azure = FakeAzure()
        other = COSMOS_ID.replace("gatehousecosmos", "othercosmos") + "/dbs/gatehouse/colls/runs"
        azure.data_roles["gatehousecosmos"] = [data_role(HUB, "00000000-0000-0000-0000-000000000002", other)]
        _, said, _ = look(azure)
        self.assertTrue(any(
            text.startswith(f"  gatehouseid | Cosmos DB Built-in Data Contributor | on elsewhere ({mark(other)}) | DIFFERS") for text in said))
        self.assertFalse(any("on dbs/gatehouse/colls/runs | the rules say why" in text for text in said))

    def test_data_roles_that_cannot_be_read_are_said_and_red(self):
        for verbs in (("cosmosdb", "sql", "role", "definition", "list"), ("cosmosdb", "sql", "role", "assignment", "list")):
            azure = FakeAzure()
            azure.broken[verbs] = "(AuthorizationFailed) no access"
            code, said, _ = look(azure)
            self.assertEqual(1, code)
            self.assertIn("  the data roles of the Cosmos account | NOT READ: (AuthorizationFailed) no access", said)
            self.assertEqual("DATA CHECK: 35 line(s) as the rules say, 0 differ, 1 not read.", said[-1])

    def test_the_data_roles_are_asked_of_the_one_cosmos_account(self):
        _, _, azure = look()
        asked = [command for command in azure.asked if command[:3] == ["cosmosdb", "sql", "role"]]
        self.assertEqual([["definition", "list"], ["assignment", "list"]], [command[3:5] for command in asked])
        self.assertTrue(all(command[command.index("-a") + 1] == "gatehousecosmos" for command in asked))


class CosmosCustomRoles(unittest.TestCase):
    HEAD = "WHAT A ROLE OF THE COSMOS ACCOUNT ALLOWS: the roles the account defines itself."
    LINE = f"  role Gatehouse timeline writer | allows {READ_METADATA}, {CREATE_ITEMS}"

    def writer(self, azure):
        return azure.data_definitions["gatehousecosmos"][0]

    def test_what_a_custom_role_allows_is_read_and_held_against_the_rules(self):
        code, said, _ = look()
        self.assertEqual(0, code)
        self.assertIn(self.HEAD, said)
        self.assertEqual(f"{self.LINE} | the rules say why: Create and nothing else. | as the rules say", line(said, "role Gatehouse timeline writer"))
        self.assertGreater(said.index(self.HEAD), said.index("ACCESS TO THE DATA OF COSMOS: the roles the account itself gives."))
        self.assertLess(said.index(self.HEAD), said.index(check.NOT_READ_HERE))

    def test_a_role_that_allows_more_than_the_rules_say_is_red(self):
        # The point of this part: who holds the timeline writer says nothing when the writer
        # itself was widened. A role that may also replace or delete is no longer append only.
        azure = FakeAzure()
        self.writer(azure)["permissions"][0]["dataActions"].append(ALL_ITEMS)
        code, said, _ = look(azure)
        self.assertEqual(1, code)
        self.assertEqual(
            f"  role Gatehouse timeline writer | allows {READ_METADATA}, {ALL_ITEMS}, {CREATE_ITEMS} | "
            f"DIFFERS: it allows what the rules do not: {ALL_ITEMS}",
            line(said, "role Gatehouse timeline writer"))
        self.assertEqual("DATA CHECK: 37 line(s) as the rules say, 1 differ, 0 not read.", said[-1])

    def test_the_actions_are_said_in_one_order(self):
        azure = FakeAzure()
        self.writer(azure)["permissions"][0]["dataActions"] = [CREATE_ITEMS, READ_METADATA]
        _, said, _ = look(azure)
        self.assertEqual(f"{self.LINE} | the rules say why: Create and nothing else. | as the rules say", line(said, "role Gatehouse timeline writer"))
        # The order does not hang on big and small letters, and an action is said as Azure wrote it.
        self.writer(azure)["permissions"][0]["dataActions"] = [CREATE_ITEMS, READ_METADATA.lower()]
        _, said, _ = look(azure)
        self.assertTrue(line(said, "role Gatehouse timeline writer").startswith(
            f"  role Gatehouse timeline writer | allows {READ_METADATA.lower()}, {CREATE_ITEMS} | the rules say why"))

    def test_a_role_that_allows_less_than_the_rules_say_is_red(self):
        azure = FakeAzure()
        self.writer(azure)["permissions"][0]["dataActions"] = [READ_METADATA]
        code, said, _ = look(azure)
        self.assertEqual(1, code)
        self.assertEqual(
            f"  role Gatehouse timeline writer | allows {READ_METADATA} | DIFFERS: it does not allow what the rules say: {CREATE_ITEMS}",
            line(said, "role Gatehouse timeline writer"))

    def test_more_and_less_are_both_said(self):
        azure = FakeAzure()
        self.writer(azure)["permissions"][0]["dataActions"] = [READ_METADATA, ALL_ITEMS]
        _, said, _ = look(azure)
        self.assertTrue(line(said, "role Gatehouse timeline writer").endswith(
            f"DIFFERS: it allows what the rules do not: {ALL_ITEMS}; it does not allow what the rules say: {CREATE_ITEMS}"))

    def test_the_actions_of_every_permission_of_a_role_count(self):
        azure = FakeAzure()
        self.writer(azure)["permissions"] = [{"dataActions": [READ_METADATA]}, {"dataActions": [CREATE_ITEMS], "notDataActions": None}]
        code, said, _ = look(azure)
        self.assertEqual(0, code)
        self.assertIn("as the rules say", line(said, "role Gatehouse timeline writer"))
        self.writer(azure)["permissions"].append({"dataActions": [ALL_ITEMS]})
        self.assertEqual(1, look(azure)[0])

    def test_an_action_is_the_same_whatever_its_letters(self):
        azure = FakeAzure()
        self.writer(azure)["permissions"][0]["dataActions"] = [READ_METADATA.upper(), CREATE_ITEMS.lower()]
        code, said, _ = look(azure)
        self.assertEqual(0, code)
        self.assertIn("as the rules say", line(said, "role Gatehouse timeline writer"))

    def test_a_custom_role_the_rules_do_not_name_is_red(self):
        azure = FakeAzure()
        azure.data_definitions["gatehousecosmos"].append({
            "name": "9f9f9f9f-1111-4222-8333-444444444444", "roleName": "Somebody's helper",
            "permissions": [{"dataActions": [ALL_ITEMS]}]})
        code, said, _ = look(azure)
        self.assertEqual(1, code)
        self.assertEqual(f"  role Somebody's helper | allows {ALL_ITEMS} | DIFFERS: the rules do not name this role", line(said, "role Somebody"))
        # It is red even when nobody holds it: a role that exists can be given in one line.
        self.assertFalse(any("Somebody's helper |" in text and "role Somebody" not in text for text in said))

    def test_a_role_the_rules_name_and_the_account_does_not_define_is_red(self):
        held = rules()
        held["access"]["cosmosCustomRoles"].append({"role": "Gatehouse metadata reader", "allows": [READ_METADATA], "why": "x"})
        code, said, _ = look(held=held)
        self.assertEqual(1, code)
        self.assertEqual(
            f"  role Gatehouse metadata reader | allows {READ_METADATA} | DIFFERS: the rules name a role the account does not define",
            line(said, "role Gatehouse metadata reader"))

    def test_a_role_is_found_by_its_name_whatever_the_letters(self):
        azure = FakeAzure()
        self.writer(azure)["roleName"] = "GATEHOUSE timeline WRITER"
        azure.data_roles["gatehousecosmos"].pop()
        held = rules()
        held["access"]["cosmosDataRoles"].pop()
        code, said, _ = look(azure, held)
        self.assertEqual(0, code)
        self.assertIn("as the rules say", line(said, "role GATEHOUSE timeline WRITER"))

    def test_the_two_roles_every_account_has_are_microsoft_s_and_are_not_held(self):
        code, said, _ = look()
        self.assertEqual(0, code)
        self.assertFalse(any(text.strip().startswith("role Cosmos DB Built-in") for text in said))
        self.assertEqual(1, len([text for text in said if text.strip().startswith("role ")]))

    def test_a_role_with_exclusions_is_never_taken_as_fine(self):
        azure = FakeAzure()
        self.writer(azure)["permissions"][0]["notDataActions"] = [CREATE_ITEMS]
        code, said, _ = look(azure)
        self.assertEqual(1, code)
        self.assertEqual(
            f"{self.LINE} | DIFFERS: the role also holds exclusions, which this check does not weigh: {CREATE_ITEMS}",
            line(said, "role Gatehouse timeline writer"))

    def test_a_role_that_does_not_say_what_it_allows_is_not_read(self):
        for permissions in (None, "all", [], [{"dataActions": "all"}], ["x"]):
            azure = FakeAzure()
            self.writer(azure)["permissions"] = permissions
            code, said, _ = look(azure)
            self.assertEqual(1, code, permissions)
            self.assertEqual(
                "  role Gatehouse timeline writer | NOT READ: the account did not say what the role allows", line(said, "role Gatehouse timeline writer"))
            self.assertEqual("DATA CHECK: 37 line(s) as the rules say, 0 differ, 1 not read.", said[-1])

    def test_a_role_without_a_name_is_said_by_its_id(self):
        azure = FakeAzure()
        azure.data_definitions["gatehousecosmos"].append({"name": "9f9f9f9f-1111-4222-8333-444444444444", "permissions": [{"dataActions": [ALL_ITEMS]}]})
        _, said, _ = look(azure)
        self.assertIn(f"  role 9f9f9f9f-1111-4222-8333-444444444444 | allows {ALL_ITEMS} | DIFFERS: the rules do not name this role", said)

    def test_the_roles_are_said_in_the_order_of_their_names(self):
        azure = FakeAzure()
        for name in ("zebra reader", "Apple reader"):
            azure.data_definitions["gatehousecosmos"].append({"name": mark(name), "roleName": name, "permissions": [{"dataActions": [READ_METADATA]}]})
        held = rules()
        held["access"]["cosmosCustomRoles"] += [
            {"role": "Mango reader", "allows": [READ_METADATA], "why": "x"}, {"role": "banana reader", "allows": [READ_METADATA], "why": "x"}]
        _, said, _ = look(azure, held)
        at = said.index(CosmosCustomRoles.HEAD)
        self.assertEqual(
            ["role Apple reader", "role Gatehouse timeline writer", "role zebra reader", "role banana reader", "role Mango reader"],
            [text.strip().split(" | ")[0] for text in said[at + 1:at + 6]])

    def test_exclusions_in_any_permission_of_a_role_count(self):
        azure = FakeAzure()
        self.writer(azure)["permissions"] = [{"dataActions": [READ_METADATA, CREATE_ITEMS]}, {"dataActions": [], "notDataActions": [CREATE_ITEMS]}]
        code, said, _ = look(azure)
        self.assertEqual(1, code)
        self.assertIn("the role also holds exclusions", line(said, "role Gatehouse timeline writer"))

    def test_an_account_with_no_custom_role_says_so(self):
        azure = FakeAzure()
        azure.data_definitions["gatehousecosmos"] = azure.data_definitions["gatehousecosmos"][1:]
        azure.data_roles["gatehousecosmos"].pop()
        held = rules()
        held["access"]["cosmosDataRoles"].pop()
        held["access"]["cosmosCustomRoles"] = []
        code, said, _ = look(azure, held)
        self.assertEqual(0, code)
        self.assertEqual(["  note: the account defines no role of its own."], notes(said))
        # The rules still name one: the note is said, and so is the role that is not there.
        held["access"]["cosmosCustomRoles"] = [{"role": "Gatehouse timeline writer", "allows": [READ_METADATA], "why": "x"}]
        code, said, _ = look(azure, held)
        self.assertEqual(1, code)
        self.assertEqual(["  note: the account defines no role of its own."], notes(said))
        self.assertIn("the rules name a role the account does not define", line(said, "role Gatehouse timeline writer"))

    def test_the_rules_of_the_repository_name_the_two_roles_the_template_makes_with_the_actions_it_gives(self):
        held = check.load_rules(ROOT / "rules" / "data-rules.json")["access"]["cosmosCustomRoles"]
        bicep = (ROOT / "infra" / "06-cosmos.bicep").read_text(encoding="utf-8")
        names = re.findall(r"roleName: '([^']+)'", bicep)
        self.assertEqual(sorted(names), sorted(entry["role"] for entry in held))
        variables = dict(re.findall(r"^var (\w+) = '(Microsoft\.DocumentDB/[^']+)'", bicep, flags=re.M))
        for entry in held:
            block = bicep[bicep.index(f"roleName: '{entry['role']}'"):].split("\nresource ")[0]
            actions = re.search(r"dataActions: \[([^\]]*)\]", block).group(1).replace(",", " ").split()
            self.assertEqual(sorted(variables[name] for name in actions), sorted(entry["allows"]), entry["role"])
            self.assertIn("infra/06-cosmos.bicep", entry["why"])
        writer = next(entry for entry in held if entry["role"] == "Gatehouse timeline writer")
        self.assertEqual([READ_METADATA, CREATE_ITEMS], writer["allows"])


IDENTITY = "Microsoft.ManagedIdentity/userAssignedIdentities"
RUNS = "WHO AN APP SIGNS IN AS"
HUB_RUNS_AS = {"name": "gatehouse-hub", "type": APP, "as": "gatehouseid", "why": "The hub signs in as this identity."}


def held_identity(*names, group=GROUP, kind="UserAssigned"):
    """The identity block of an app as Azure Resource Manager gives it: the kind, and each
    identity the app was given by its id, with the two ids Azure adds to it."""
    return {"type": kind, "tenantId": SUB, "userAssignedIdentities": {
        f"/subscriptions/{SUB}/resourcegroups/{group}/providers/{IDENTITY}/{name}": {"principalId": HUB, "clientId": DEPLOY}
        for name in names}}


def signs_in(said):
    """The lines of the part on who an app signs in as, without the note the access part ends with."""
    return [text for text in part(said, RUNS) if text != check.NOT_READ_HERE]


def with_identity(identity, runs=None, index=5):
    """A fake whose hub holds this identity, and rules that name these identities for apps."""
    azure = FakeAzure()
    azure.resources[index]["identity"] = identity
    return azure, rules(access=access(runs=[HUB_RUNS_AS] if runs is None else runs))


class RunsAsRules(unittest.TestCase):
    def refuse(self, held, words):
        with self.assertRaises(SystemExit) as stopped:
            check.check_rules(held)
        self.assertIn(words, str(stopped.exception))

    def test_an_entry_says_the_app_its_kind_the_identity_and_why(self):
        self.assertEqual([HUB_RUNS_AS], check.check_rules(rules(access=access(runs=[HUB_RUNS_AS])))["access"]["runsAs"])
        for field in HUB_RUNS_AS:
            less = dict(HUB_RUNS_AS)
            del less[field]
            self.refuse(rules(access=access(runs=[less])), "each entry of access, runsAs holds name, type, as, why, and nothing else")
            self.refuse(rules(access=access(runs=[dict(HUB_RUNS_AS, **{field: " "})])), f"an entry of access, runsAs has no {field}")
        self.refuse(rules(access=access(runs=[dict(HUB_RUNS_AS, role="Owner")])), "and nothing else")
        self.refuse(rules(access=access(runs=["gatehouse-hub"])), "holds name, type, as, why")

    def test_one_identity_is_named_once_for_one_app(self):
        self.refuse(rules(access=access(runs=[HUB_RUNS_AS, dict(HUB_RUNS_AS, why="again")])), "the same identity twice for one app (access, runsAs)")
        self.refuse(rules(access=access(runs=[HUB_RUNS_AS, dict(HUB_RUNS_AS, type=APP.upper())])), "the same identity twice for one app")
        self.refuse(rules(access=access(runs=[HUB_RUNS_AS, dict(HUB_RUNS_AS, **{"as": "GatehouseID"})])), "the same identity twice for one app")

    def test_an_app_may_hold_two_identities_and_two_apps_may_share_one(self):
        two = [HUB_RUNS_AS, dict(HUB_RUNS_AS, **{"as": "another"}), {"name": "gatehousefn", "type": SITE, "as": "gatehouseid", "why": "x"}]
        self.assertEqual(3, len(check.check_rules(rules(access=access(runs=two)))["access"]["runsAs"]))

    def test_a_kind_of_which_the_check_does_not_read_the_identity_is_not_taken(self):
        for kind in ("Microsoft.DocumentDB/databaseAccounts", "Microsoft.Compute/virtualMachines", "app"):
            self.refuse(rules(access=access(runs=[dict(HUB_RUNS_AS, type=kind)])),
                        f"of which this check does not read the identity (access, runsAs): {kind} for gatehouse-hub")
        for kind in (APP, SITE, APP.lower(), SITE.upper()):
            check.check_rules(rules(access=access(runs=[dict(HUB_RUNS_AS, type=kind)])))

    def test_the_rules_of_the_repository_name_an_identity_for_each_app_with_the_bicep_file_that_gives_it(self):
        held = check.load_rules(ROOT / "rules" / "data-rules.json")["access"]["runsAs"]
        self.assertEqual({("gatehouse-hub", "Microsoft.App/containerApps"), ("gatehousefn", "Microsoft.Web/sites")},
                         {(entry["name"], entry["type"]) for entry in held})
        for entry in held:
            files = re.findall(r"infra/\d\d-[a-z-]+\.bicep", entry["why"])
            self.assertTrue(files, f"no Bicep file in the reason of {entry['name']}")
            for name in files:
                text = (ROOT / name).read_text(encoding="utf-8")
                self.assertIn("userAssignedIdentities: {", text, f"{name} gives no identity to an app")
                self.assertIn(f"param identityName string = '{entry['as']}'", text, f"{name} does not give {entry['as']}")


class RunsAs(unittest.TestCase):
    def test_an_app_that_signs_in_as_the_identity_the_rules_name_is_said_with_the_reason(self):
        code, said, _ = look(*with_identity(held_identity("gatehouseid")))
        self.assertEqual(0, code)
        self.assertEqual(
            [f"  gatehouse-hub | {APP} | signs in as gatehouseid | the rules say why: The hub signs in as this identity. | as the rules say"],
            signs_in(said))
        self.assertEqual("DATA CHECK: 39 line(s) as the rules say, 0 differ, 0 not read.", said[-1])
        self.assertEqual([], notes(said))

    def test_the_part_is_said_with_access_and_before_what_access_does_not_read(self):
        _, said, _ = look(*with_identity(held_identity("gatehouseid")))
        heading = "WHO AN APP SIGNS IN AS: the identity of each Function app and each Container App."
        self.assertIn(heading, said)
        self.assertLess(said.index("WHAT A ROLE OF THE COSMOS ACCOUNT ALLOWS: the roles the account defines itself."), said.index(heading))
        self.assertEqual(check.NOT_READ_HERE, said[-2])

    def test_an_identity_the_rules_do_not_name_for_the_app_is_red(self):
        code, said, _ = look(*with_identity(held_identity("gatehouseid"), runs=[]))
        self.assertEqual(1, code)
        self.assertEqual(
            [f"  gatehouse-hub | {APP} | signs in as gatehouseid | DIFFERS: the rules do not name this identity for this app"],
            signs_in(said))
        self.assertEqual("DATA CHECK: 38 line(s) as the rules say, 1 differ, 0 not read.", said[-1])

    def test_an_app_that_was_moved_to_another_identity_is_red_twice_until_the_rules_follow(self):
        # The day the door gets an identity of its own: the app holds the new one, and the
        # rules still name the old one.
        code, said, _ = look(*with_identity(held_identity("gatehouseintakeid")))
        self.assertEqual(1, code)
        self.assertEqual(
            [f"  gatehouse-hub | {APP} | signs in as gatehouseintakeid | DIFFERS: the rules do not name this identity for this app",
             f"  gatehouse-hub | {APP} | signs in as gatehouseid | DIFFERS: the rules name an identity the app does not hold"],
            signs_in(said))
        self.assertEqual("DATA CHECK: 38 line(s) as the rules say, 2 differ, 0 not read.", said[-1])

    def test_an_app_that_holds_two_identities_has_a_line_for_each(self):
        both = [HUB_RUNS_AS, dict(HUB_RUNS_AS, **{"as": "gatehouseintakeid", "why": "For a while."})]
        code, said, _ = look(*with_identity(held_identity("gatehouseintakeid", "gatehouseid"), runs=both))
        self.assertEqual(0, code)
        self.assertEqual(
            [f"  gatehouse-hub | {APP} | signs in as gatehouseid | the rules say why: The hub signs in as this identity. | as the rules say",
             f"  gatehouse-hub | {APP} | signs in as gatehouseintakeid | the rules say why: For a while. | as the rules say"],
            signs_in(said))
        # One of the two that the rules do not name is red, and the other is still fine.
        code, said, _ = look(*with_identity(held_identity("gatehouseintakeid", "gatehouseid")))
        self.assertEqual(1, code)
        self.assertEqual("DATA CHECK: 39 line(s) as the rules say, 1 differ, 0 not read.", said[-1])

    def test_the_identity_azure_gives_the_app_itself_is_said_as_the_roles_part_says_its_holder(self):
        own = dict(HUB_RUNS_AS, **{"as": "identity of gatehouse-hub"})
        code, said, _ = look(*with_identity({"type": "SystemAssigned", "principalId": TEAM, "tenantId": SUB}, runs=[own]))
        self.assertEqual(0, code)
        self.assertEqual(
            [f"  gatehouse-hub | {APP} | signs in as identity of gatehouse-hub | the rules say why: The hub signs in as this identity. | as the rules say"],
            signs_in(said))
        # Both kinds at once: its own first, then the ones it was given.
        both = held_identity("gatehouseid", kind="SystemAssigned, UserAssigned")
        code, said, _ = look(*with_identity(both, runs=[own, HUB_RUNS_AS]))
        self.assertEqual(0, code)
        self.assertEqual(["identity of gatehouse-hub", "gatehouseid"],
                         [text.split(" | ")[2].removeprefix("signs in as ") for text in signs_in(said)])

    def test_a_rule_for_an_app_that_is_not_there_is_red(self):
        gone = {"name": "gatehousefn", "type": SITE, "as": "gatehouseid", "why": "The door."}
        code, said, _ = look(*with_identity(held_identity("gatehouseid"), runs=[HUB_RUNS_AS, gone]))
        self.assertEqual(1, code)
        self.assertIn(f"  gatehousefn | {SITE} | signs in as gatehouseid | DIFFERS: the rules name an identity the app does not hold", said)

    def test_a_function_app_is_asked_as_a_container_app_is(self):
        azure, _ = with_identity(held_identity("gatehouseid"))
        azure.resources.append(resource("gatehousefn", SITE))
        azure.resources[-1]["identity"] = held_identity("gatehouseintakeid")
        door = {"name": "gatehousefn", "type": SITE, "as": "gatehouseintakeid", "why": "The door has an identity of its own."}
        held = rules(access=access(runs=[HUB_RUNS_AS, door]), keysAllowed=rules()["keysAllowed"] + [
            {"name": "gatehousefn", "type": SITE, "what": "its access keys", "why": "The doors of the Intake."}])
        code, said, _ = look(azure, held)
        self.assertEqual(0, code, said)
        self.assertEqual(
            [f"  gatehouse-hub | {APP} | signs in as gatehouseid | the rules say why: The hub signs in as this identity. | as the rules say",
             f"  gatehousefn | {SITE} | signs in as gatehouseintakeid | the rules say why: The door has an identity of its own. | as the rules say"],
            signs_in(said))

    def test_the_kind_of_the_app_and_the_name_of_the_identity_are_held_whatever_their_case(self):
        azure, _ = with_identity(held_identity("GatehouseID"))
        held = rules(access=access(runs=[dict(HUB_RUNS_AS, type=APP.lower())]))
        code, said, _ = look(azure, held)
        self.assertEqual(0, code)
        # The identity is said as Azure writes it.
        self.assertIn(f"  gatehouse-hub | {APP} | signs in as GatehouseID | the rules say why: The hub signs in as this identity. | as the rules say", said)

    def test_the_name_of_the_app_is_held_as_it_is_written(self):
        # As every name of a resource in these rules: the rules say it as Azure does.
        code, said, _ = look(*with_identity(held_identity("gatehouseid"), runs=[dict(HUB_RUNS_AS, name="Gatehouse-Hub")]))
        self.assertEqual(1, code)
        self.assertEqual("DATA CHECK: 38 line(s) as the rules say, 2 differ, 0 not read.", said[-1])
        # So two entries whose apps differ by a capital letter are two entries.
        check.check_rules(rules(access=access(runs=[HUB_RUNS_AS, dict(HUB_RUNS_AS, name="Gatehouse-Hub")])))

    def test_an_identity_of_another_resource_group_is_said_by_twelve_signs_and_is_red(self):
        azure, held = with_identity(held_identity("gatehouseid", group="another"))
        code, said, _ = look(azure, held)
        self.assertEqual(1, code)
        own = f"/subscriptions/{SUB}/resourcegroups/another/providers/{IDENTITY}/gatehouseid"
        self.assertEqual(
            f"  gatehouse-hub | {APP} | signs in as an identity that is not of this resource group ({mark(own)}) | "
            "DIFFERS: the rules do not name this identity for this app",
            signs_in(said)[0])
        self.assertIn("the rules name an identity the app does not hold", signs_in(said)[1])

    def test_an_id_that_is_not_the_id_of_an_identity_is_not_taken_for_a_name(self):
        for own in ("gatehouseid", f"/subscriptions/{SUB}/resourcegroups/{GROUP}/providers/Microsoft.Web/sites/gatehouseid",
                    f"/subscriptions/{SUB}/resourcegroups/{GROUP}/providers/{IDENTITY}/gatehouseid/federatedIdentityCredentials/gatehouseid"):
            azure, held = with_identity({"type": "UserAssigned", "userAssignedIdentities": {own: {}}})
            code, said, _ = look(azure, held)
            self.assertEqual(1, code, own)
            self.assertIn("signs in as an identity that is not of this resource group (", signs_in(said)[0], own)

    def test_no_id_of_the_identity_reaches_the_log(self):
        for identity in (held_identity("gatehouseid"), held_identity("gatehouseid", group="another"),
                         {"type": "SystemAssigned", "principalId": TEAM, "tenantId": SUB}):
            _, said, _ = look(*with_identity(identity))
            for text in said:
                for held in IDS:
                    self.assertNotIn(held.lower(), text.lower(), text)
            self.assertNotIn("subscriptions/", " ".join(said))

    def test_only_the_identity_is_asked_for_and_only_of_an_app(self):
        azure, held = with_identity(held_identity("gatehouseid"))
        azure.resources.append(resource("gatehouseid", IDENTITY))
        _, _, azure = look(azure, held)
        asked = [command for command in azure.asked if command[-1] == check.IDENTITY_OF_AN_APP]
        self.assertEqual([["resource", "show", "-g", GROUP, "-n", "gatehouse-hub", "--resource-type", APP, "--query", check.IDENTITY_OF_AN_APP]], asked)
        self.assertEqual("{kind:identity.type, userAssigned:identity.userAssignedIdentities}", check.IDENTITY_OF_AN_APP)

    def test_an_app_that_holds_no_identity_is_a_note_and_no_line(self):
        code, said, _ = look()
        self.assertEqual(0, code)
        self.assertEqual([f"  note: gatehouse-hub | {APP} holds no identity, so it signs in to nothing as itself."], signs_in(said))
        for nothing in ({"type": "None"}, {"type": None, "userAssignedIdentities": None}, {"type": "None", "userAssignedIdentities": {}}):
            azure, held = with_identity(nothing, runs=[])
            code, said, _ = look(azure, held)
            self.assertEqual(0, code, nothing)
            self.assertEqual(1, len(signs_in(said)), nothing)

    def test_an_app_without_identity_that_the_rules_name_one_for_is_red(self):
        code, said, _ = look(held=rules(access=access(runs=[HUB_RUNS_AS])))
        self.assertEqual(1, code)
        self.assertIn(f"  gatehouse-hub | {APP} | signs in as gatehouseid | DIFFERS: the rules name an identity the app does not hold", said)

    def test_a_group_without_an_app_says_so(self):
        azure = FakeAzure()
        del azure.resources[5]
        code, said, _ = look(azure)
        self.assertEqual(0, code)
        self.assertEqual(["  note: the resource group holds no Function app and no Container App."], signs_in(said))

    def test_an_identity_that_cannot_be_read_is_not_read_and_is_not_also_said_to_be_missing(self):
        azure, held = with_identity(held_identity("gatehouseid"))

        def cannot(arguments):
            if arguments[-1] == check.IDENTITY_OF_AN_APP:
                raise check.CannotRead("(AuthorizationFailed) no access")
            return azure(arguments)

        said = []
        code = check.run(check.check_request({"reason": REASON}), check.check_rules(dict(held, networkAllowed=open_to(azure))), GROUP, cannot, said.append)
        self.assertEqual(1, code)
        self.assertEqual(
            [f"  gatehouse-hub | {APP} | the identity it signs in as | NOT READ: (AuthorizationFailed) no access"], signs_in(said))
        self.assertEqual("DATA CHECK: 38 line(s) as the rules say, 0 differ, 1 not read.", said[-1])

    def test_an_answer_that_is_not_an_identity_is_not_read(self):
        for answer, why in ((None, "an answer that is not an object"), ([], "an answer that is not an object"), ("x", "an answer that is not an object"),
                            ({"kind": "UserAssigned", "userAssigned": ["gatehouseid"]}, "identities that are not given by their ids"),
                            ({"kind": "UserAssigned", "userAssigned": None}, "the app says it holds an identity and names none"),
                            ({"kind": "SystemAssigned, UserAssigned", "userAssigned": {}}, "the app says it holds an identity and names none")):
            said = []
            tally = check.Tally(said.append)
            check.check_runs_as(lambda arguments, answer=answer: answer, GROUP, [resource("gatehouse-hub", APP)],
                                check.check_rules(rules(access=access(runs=[HUB_RUNS_AS]))), tally, said.append)
            self.assertEqual([f"  gatehouse-hub | {APP} | the identity it signs in as | NOT READ: {why}"], said, answer)
            self.assertEqual((0, 0, 1), (tally.fine, tally.differ, tally.unread))

    def test_the_apps_are_said_in_one_order_whatever_the_order_azure_gives(self):
        azure, _ = with_identity(held_identity("gatehouseid"))
        azure.resources.insert(0, resource("gatehousefn", SITE))
        azure.resources[0]["identity"] = held_identity("gatehouseid")
        door = {"name": "gatehousefn", "type": SITE, "as": "gatehouseid", "why": "The door."}
        held = rules(access=access(runs=[door, HUB_RUNS_AS]), keysAllowed=rules()["keysAllowed"] + [
            {"name": "gatehousefn", "type": SITE, "what": "its access keys", "why": "The doors of the Intake."}])
        _, said, _ = look(azure, held)
        self.assertEqual(["gatehouse-hub", "gatehousefn"], [text.strip().split(" | ")[0] for text in signs_in(said)])


STARTS = "WHAT STARTS A FUNCTION"
KEYS_OF_THE_DOOR = {"name": "gatehousefn", "type": SITE, "what": "its access keys", "why": "The doors of the Intake."}
WITH_A_KEY = "and Azure asks for a key"
WITH_NO_KEY = "and Azure asks for no key"
INTAKE_SOURCE = ROOT / "src" / "Gatehouse.Intake"


def door(route, verb="post", level="Function"):
    """The bindings of a door as Azure lists them: its trigger, and the binding through which it answers its caller."""
    return [{"name": "request", "type": "httpTrigger", "direction": "In", "authLevel": level, "methods": [verb], "route": route},
            {"name": "$return", "type": "http", "direction": "Out"}]


def clock(schedule="0 30 9 * * *", **more):
    """The binding of a Function that starts by a clock."""
    return [dict({"name": "timer", "type": "timerTrigger", "direction": "In", "schedule": schedule}, **more)]


def listed(name, bindings, app="gatehousefn", off=False):
    """A Function as Azure Resource Manager lists it (Microsoft Learn, Web Apps, List Functions):
    its name behind the name of the app, its bindings inside its config, and beside them an
    address and test data that are nobody's to print."""
    return {"id": f"{RG}/providers/Microsoft.Web/sites/{app}/functions/{name}", "name": f"{app}/{name}",
            "type": "Microsoft.Web/sites/functions", "location": "Canada Central",
            "properties": {
                "name": name, "function_app_id": f"{RG}/providers/Microsoft.Web/sites/{app}",
                "href": f"https://{app}.azurewebsites.net/admin/functions/{name}", "script_href": None, "config_href": None,
                "secrets_file_href": None, "test_data_href": None, "files": None,
                "config": {"name": name, "entryPoint": f"Gatehouse.Intake.{name}Function.RunAsync", "scriptFile": "Gatehouse.Intake.dll",
                           "language": "dotnet-isolated", "bindings": bindings},
                "test_data": "a body that is nobody's to print", "invoke_url_template": f"https://{app}.azurewebsites.net/api/somewhere",
                "language": "dotnet-isolated", "isDisabled": off}}


def rule(function, started, why="A reason.", app="gatehousefn"):
    return {"app": app, "function": function, "startedBy": started, "why": why}


READ = rule("ReadRun", f"a call: GET runs/{{workItemId:long}}/{{runId}}, {WITH_A_KEY}", "A read door.")
HOOK = rule("ServiceHook", f"a call: POST servicehook, {WITH_NO_KEY}", "The door holds the call to a secret header.")
WATCH = rule("DailyWatch", "a clock: 0 30 9 * * *", "The daily check.")
THREE = [listed("ReadRun", door("runs/{workItemId:long}/{runId}", "get")), listed("ServiceHook", door("servicehook", level="Anonymous")),
         listed("DailyWatch", clock())]


def with_functions(functions, named=(), app="gatehousefn"):
    """A fake with one Function app that holds these Functions, and rules that name these."""
    azure = FakeAzure()
    azure.resources.append(resource(app, SITE))
    azure.functions[app] = list(functions)
    return azure, rules(access=access(functions=list(named)), keysAllowed=rules()["keysAllowed"] + [dict(KEYS_OF_THE_DOOR, name=app)])


def starts(said):
    """The lines of the part on what starts a Function, without the note the access part ends with."""
    return [text for text in part(said, STARTS) if text != check.NOT_READ_HERE]


def counted(said):
    """The three counts of the last line: as the rules say, differ, not read."""
    return tuple(int(number) for number in re.findall(r"(\d+) (?:line\(s\) as the rules say|differ|not read)", said[-1]))


class FunctionsRules(unittest.TestCase):
    def refuse(self, held, words):
        with self.assertRaises(SystemExit) as stopped:
            check.check_rules(held)
        self.assertIn(words, str(stopped.exception))

    def test_an_entry_says_the_app_the_function_what_starts_it_and_why(self):
        self.assertEqual([READ], check.check_rules(rules(access=access(functions=[READ])))["access"]["functions"])
        for field in READ:
            less = dict(READ)
            del less[field]
            self.refuse(rules(access=access(functions=[less])), "each entry of access, functions holds app, function, startedBy, why, and nothing else")
            self.refuse(rules(access=access(functions=[dict(READ, **{field: " "})])), f"an entry of access, functions has no {field}")
        self.refuse(rules(access=access(functions=[dict(READ, key="x")])), "and nothing else")
        self.refuse(rules(access=access(functions=["ReadRun"])), "holds app, function, startedBy, why")

    def test_a_function_is_named_once_for_one_app_and_may_be_named_for_two_apps(self):
        self.refuse(rules(access=access(functions=[READ, dict(READ, why="again")])), "the same Function twice for one app (access, functions)")
        self.refuse(rules(access=access(functions=[READ, dict(READ, function="readrun")])), "the same Function twice for one app")
        self.assertEqual(2, len(check.check_rules(rules(access=access(functions=[READ, dict(READ, app="another")])))["access"]["functions"]))

    def test_what_starts_a_function_is_said_in_the_words_the_check_forms(self):
        for words in (
            f"a call: POST reassessments, {WITH_A_KEY}", f"a call: POST servicehook, {WITH_NO_KEY}",
            "a call: GET status, and Azure asks for the master key", f"a call: GET or POST things/{{id}}, {WITH_A_KEY}",
            f"a call: any verb things, {WITH_A_KEY}", "a clock: 0 30 9 * * *", "a clock: 0 30 9 * * *, and each time the app starts",
        ):
            check.check_rules(rules(access=access(functions=[dict(READ, startedBy=words)])))
        for words in (
            "a call", "a door with a key", "POST reassessments", "a call: POST reassessments", "a call: POST reassessments, with a key",
            f"a call: post reassessments, {WITH_A_KEY}", f"a call: POST , {WITH_A_KEY}", "a call: POST x, and Azure asks for any key",
            f"A call: POST reassessments, {WITH_A_KEY}", "a clock", "a clock: ", "a timer: 0 30 9 * * *",
            "something this check does not read: queueTrigger", f"a call: POST reassessments, {WITH_A_KEY}\nand more",
        ):
            with self.subTest(words=words):
                self.refuse(rules(access=access(functions=[dict(READ, startedBy=words)])),
                            f"in words this check does not form (access, functions): {words!r} for ReadRun of gatehousefn")
        self.refuse(rules(access=access(functions=[dict(READ, startedBy="a door")])), "It forms: a call: POST a/route, and Azure asks for a key;")

    def test_the_rules_of_the_repository_name_every_function_the_code_of_the_intake_declares_and_what_starts_it(self):
        # The same two forms the test of the interfaces reads the doors and the timer with.
        doors = re.compile(
            r'\[Function\("(?P<name>\w+)"\)\]\s*public\s+async\s+Task<HttpResponseData>\s+\w+\(\s*'
            r'\[HttpTrigger\(AuthorizationLevel\.(?P<level>\w+),\s*"(?P<verb>\w+)",\s*Route\s*=\s*"(?P<route>[^"]+)"\)\]')
        timers = re.compile(r'\[Function\("(?P<name>\w+)"\)\]\s*public\s+async\s+Task\s+\w+\(\s*\[TimerTrigger\((?P<schedule>[\w.]+)\)\]')
        asks = {"Function": WITH_A_KEY, "Anonymous": WITH_NO_KEY, "Admin": "and Azure asks for the master key"}
        declared, count = {}, 0
        for path in sorted(INTAKE_SOURCE.rglob("*.cs")):
            if "/bin/" in path.as_posix() or "/obj/" in path.as_posix():
                continue
            text = path.read_text(encoding="utf-8")
            count += len(re.findall(r"\[Function\(", text))
            for match in doors.finditer(text):
                declared[match["name"]] = f"a call: {match['verb'].upper()} {match['route']}, {asks[match['level']]}"
            for match in timers.finditer(text):
                self.assertEqual("DailyWatch.Schedule", match["schedule"])
                schedule = re.search(r'public const string Schedule = "([^"]+)";', (INTAKE_SOURCE / "DailyWatch.cs").read_text(encoding="utf-8"))
                declared[match["name"]] = f"a clock: {schedule.group(1)}"
        self.assertEqual(count, len(declared), "a Function is declared in a form this test does not read")
        self.assertEqual(9, len(declared))

        held = check.load_rules(ROOT / "rules" / "data-rules.json")["access"]["functions"]
        self.assertEqual(declared, {entry["function"]: entry["startedBy"] for entry in held})
        self.assertEqual({"gatehousefn"}, {entry["app"] for entry in held})
        self.assertEqual([entry["function"] for entry in held], sorted(entry["function"] for entry in held))

    def test_the_rules_of_the_repository_name_one_door_without_a_key_and_say_what_guards_it(self):
        held = check.load_rules(ROOT / "rules" / "data-rules.json")["access"]["functions"]
        without = [entry for entry in held if entry["startedBy"].endswith(WITH_NO_KEY)]
        self.assertEqual(["ServiceHook"], [entry["function"] for entry in without])
        self.assertIn("the secret value of one header", without[0]["why"])
        self.assertIn("the one inbound secret", without[0]["why"])
        # The code is what the reason says: the door reads nothing before the header matches.
        hook = (INTAKE_SOURCE / "ServiceHookFunction.cs").read_text(encoding="utf-8")
        self.assertLess(hook.index("if (!HeaderMatches(request))"), hook.index("request.Body"))
        self.assertIn("return request.CreateResponse(HttpStatusCode.Unauthorized);", hook)
        clocks = [entry for entry in held if entry["startedBy"].startswith("a clock: ")]
        self.assertEqual(["DailyWatch"], [entry["function"] for entry in clocks])
        self.assertNotIn("each time the app starts", clocks[0]["startedBy"])


class Functions(unittest.TestCase):
    def test_each_function_the_rules_name_is_said_with_what_starts_it_and_the_reason(self):
        code, said, azure = look(*with_functions(THREE, [READ, HOOK, WATCH]))
        self.assertEqual(0, code)
        self.assertEqual([
            "  gatehousefn | DailyWatch | started by a clock: 0 30 9 * * * | the rules say why: The daily check. | as the rules say",
            f"  gatehousefn | ReadRun | started by a call: GET runs/{{workItemId:long}}/{{runId}}, {WITH_A_KEY} | the rules say why: A read door. | as the rules say",
            f"  gatehousefn | ServiceHook | started by a call: POST servicehook, {WITH_NO_KEY} | "
            "the rules say why: The door holds the call to a secret header. | as the rules say",
        ], starts(said))
        _, without, _ = look(*with_functions([]))
        self.assertEqual((counted(without)[0] + 3, 0, 0), counted(said))
        self.assertEqual([], notes(said))

    def test_the_part_is_said_with_access_after_the_identities_and_before_what_access_does_not_read(self):
        _, said, _ = look(*with_functions(THREE, [READ, HOOK, WATCH]))
        heading = "WHAT STARTS A FUNCTION: each Function of each Function app, a call or a clock, and the key Azure asks a call for."
        self.assertIn(heading, said)
        self.assertLess(said.index("WHO AN APP SIGNS IN AS: the identity of each Function app and each Container App."), said.index(heading))
        self.assertEqual(check.NOT_READ_HERE, said[-2])

    def test_the_list_is_read_from_azure_resource_manager_and_nothing_is_asked_for_but_the_list(self):
        _, said, azure = look(*with_functions(THREE, [READ, HOOK, WATCH]))
        asked = [command for command in azure.asked if "/functions?" in command[-1]]
        self.assertEqual([["rest", "--method", "get", "--url", FUNCTIONS_URL.replace("NAME", "gatehousefn")]], asked)
        # The url holds the token of the Azure CLI for the subscription, and never an id.
        self.assertIn("{subscriptionId}", asked[0][-1])
        # No key of a door is asked for: the check says which doors ask for a key, and holds none.
        self.assertFalse(any("keys" in command for command in azure.asked))
        self.assertFalse(any("listkeys" in " ".join(command).lower() for command in azure.asked))

    def test_nothing_of_a_function_is_printed_but_its_name_and_what_starts_it(self):
        _, said, _ = look(*with_functions(THREE, [READ, HOOK, WATCH]))
        text = "\n".join(said)
        for never in ("nobody's to print", "azurewebsites.net", "entryPoint", "Gatehouse.Intake.dll", "admin/functions", SUB):
            self.assertNotIn(never, text)

    def test_a_function_the_rules_do_not_name_is_red(self):
        # A door, or a clock, that nobody decided.
        code, said, _ = look(*with_functions(THREE + [listed("Export", door("export", "get", "Anonymous"))], [READ, HOOK, WATCH]))
        self.assertEqual(1, code)
        self.assertIn(f"  gatehousefn | Export | started by a call: GET export, {WITH_NO_KEY} | DIFFERS: the rules do not name this Function for this app",
                      starts(said))
        self.assertEqual((1, 0), counted(said)[1:])

    def test_a_door_that_asks_for_no_key_where_the_rules_say_a_key_is_red(self):
        open_door = [listed("ReadRun", door("runs/{workItemId:long}/{runId}", "get", "Anonymous"))]
        code, said, _ = look(*with_functions(open_door, [READ]))
        self.assertEqual(1, code)
        self.assertEqual(
            [f"  gatehousefn | ReadRun | started by a call: GET runs/{{workItemId:long}}/{{runId}}, {WITH_NO_KEY} | "
             f"DIFFERS: the rules say: a call: GET runs/{{workItemId:long}}/{{runId}}, {WITH_A_KEY}"],
            starts(said))

    def test_a_door_with_another_verb_another_route_or_another_key_is_red(self):
        for bindings, live in (
            (door("runs/{workItemId:long}/{runId}", "post"), f"a call: POST runs/{{workItemId:long}}/{{runId}}, {WITH_A_KEY}"),
            (door("runs/{workItemId:int}/{runId}", "get"), f"a call: GET runs/{{workItemId:int}}/{{runId}}, {WITH_A_KEY}"),
            (door("runs/{workItemId:long}/{runId}", "get", "Admin"), "a call: GET runs/{workItemId:long}/{runId}, and Azure asks for the master key"),
            ([dict(door("runs/{workItemId:long}/{runId}")[0], methods=["post", "get"]), door("x")[1]],
             f"a call: GET or POST runs/{{workItemId:long}}/{{runId}}, {WITH_A_KEY}"),
        ):
            with self.subTest(live=live):
                code, said, _ = look(*with_functions([listed("ReadRun", bindings)], [READ]))
                self.assertEqual(1, code)
                self.assertEqual([f"  gatehousefn | ReadRun | started by {live} | DIFFERS: the rules say: {READ['startedBy']}"], starts(said))

    def test_the_level_and_the_verb_are_read_whatever_their_case(self):
        # Azure writes a level and a verb in the case it likes. A route is held as it is written.
        for level, verb in (("function", "GET"), ("FUNCTION", "Get"), (" Function ", " get ")):
            code, said, _ = look(*with_functions([listed("ReadRun", door("runs/{workItemId:long}/{runId}", verb, level))], [READ]))
            self.assertEqual(0, code, (level, verb))
        code, _, _ = look(*with_functions([listed("ReadRun", door("Runs/{workItemId:long}/{runId}", "get"))], [READ]))
        self.assertEqual(1, code)

    def test_a_door_that_does_not_say_its_key_its_verbs_or_its_route_matches_no_rule(self):
        base = door("runs/{workItemId:long}/{runId}", "get")
        for change, live in (
            ({"authLevel": None}, "a call: GET runs/{workItemId:long}/{runId}, and Azure does not say which key it asks for (not set)"),
            ({"authLevel": "user"}, "a call: GET runs/{workItemId:long}/{runId}, and Azure does not say which key it asks for (user)"),
            ({"authLevel": ["function"]}, "a call: GET runs/{workItemId:long}/{runId}, and Azure does not say which key it asks for (not a word or a number)"),
            ({"methods": None}, f"a call: any verb runs/{{workItemId:long}}/{{runId}}, {WITH_A_KEY}"),
            ({"methods": []}, f"a call: any verb runs/{{workItemId:long}}/{{runId}}, {WITH_A_KEY}"),
            ({"route": None}, f"a call: GET ReadRun, its own name, because no route is set, {WITH_A_KEY}"),
            ({"route": " "}, f"a call: GET ReadRun, its own name, because no route is set, {WITH_A_KEY}"),
        ):
            with self.subTest(change=change):
                code, said, _ = look(*with_functions([listed("ReadRun", [dict(base[0], **change), base[1]])], [READ]))
                self.assertEqual(1, code)
                self.assertEqual([f"  gatehousefn | ReadRun | started by {live} | DIFFERS: the rules say: {READ['startedBy']}"], starts(said))

    def test_a_clock_with_another_schedule_or_one_that_also_runs_when_the_app_starts_is_red(self):
        for bindings, live in (
            (clock("0 0 * * * *"), "a clock: 0 0 * * * *"),
            (clock(runOnStartup=True), "a clock: 0 30 9 * * *, and each time the app starts"),
        ):
            with self.subTest(live=live):
                code, said, _ = look(*with_functions([listed("DailyWatch", bindings)], [WATCH]))
                self.assertEqual(1, code)
                self.assertEqual([f"  gatehousefn | DailyWatch | started by {live} | DIFFERS: the rules say: a clock: 0 30 9 * * *"], starts(said))
        # What Azure adds to the binding of a clock and what says that it does not run at the start change nothing.
        for more in ({"runOnStartup": False}, {"useMonitor": True}, {"runOnStartup": "true"}):
            code, _, _ = look(*with_functions([listed("DailyWatch", clock(**more))], [WATCH]))
            self.assertEqual(0, code, more)

    def test_a_function_that_is_bound_to_something_beside_what_starts_it_is_red(self):
        # An output binding is a way out of the door that the rules do not name.
        bound = door("results") + [{"name": "copy", "type": "blob", "direction": "Out", "path": "somewhere/{rand-guid}"},
                                   {"name": "next", "type": "queue", "direction": "out", "queueName": "later"}]
        held = rule("ProvideResults", f"a call: POST results, {WITH_A_KEY}")
        code, said, _ = look(*with_functions([listed("ProvideResults", bound)], [held]))
        self.assertEqual(1, code)
        self.assertEqual(
            [f"  gatehousefn | ProvideResults | started by a call: POST results, {WITH_A_KEY} | "
             "DIFFERS: it is also bound to blob (out), queue (out), and the rules name nothing beside what starts it"],
            starts(said))
        self.assertNotIn("somewhere", "\n".join(said))

    def test_only_the_binding_through_which_a_door_answers_is_passed_over(self):
        # The answer of a door is of the kind http and goes out. A second answer, or a binding
        # of that kind that does not go out, is not it.
        held = rule("ProvideResults", f"a call: POST results, {WITH_A_KEY}")
        for more, said_as in (({"name": "odd", "type": "http", "direction": "In"}, "http (in)"),
                              ({"name": "odd", "type": "http"}, "http (no direction)"),
                              ({"name": "odd", "type": "HTTP", "direction": "OUT"}, None)):
            code, said, _ = look(*with_functions([listed("ProvideResults", door("results") + [more])], [held]))
            if said_as is None:
                self.assertEqual(0, code)
                continue
            self.assertEqual(1, code)
            self.assertEqual(
                [f"  gatehousefn | ProvideResults | started by a call: POST results, {WITH_A_KEY} | "
                 f"DIFFERS: it is also bound to {said_as}, and the rules name nothing beside what starts it"], starts(said))

    def test_a_function_that_is_turned_off_is_red(self):
        # A clock that is turned off never starts, and nothing else would say so.
        code, said, _ = look(*with_functions([listed("DailyWatch", clock(), off=True)], [WATCH]))
        self.assertEqual(1, code)
        self.assertEqual(["  gatehousefn | DailyWatch | started by a clock: 0 30 9 * * * | DIFFERS: Azure says that it is turned off"], starts(said))

    def test_every_difference_of_one_function_is_said_on_its_line(self):
        odd = clock("0 0 * * * *") + [{"name": "copy", "type": "blob", "direction": "Out"}]
        code, said, _ = look(*with_functions([listed("DailyWatch", odd, off=True)], [WATCH]))
        self.assertEqual(1, code)
        self.assertEqual(
            ["  gatehousefn | DailyWatch | started by a clock: 0 0 * * * * | DIFFERS: the rules say: a clock: 0 30 9 * * *; "
             "it is also bound to blob (out), and the rules name nothing beside what starts it; Azure says that it is turned off"],
            starts(said))
        self.assertEqual(1, counted(said)[1])

    def test_a_rule_that_names_a_function_the_app_does_not_have_is_red(self):
        # The day a deploy leaves the timer out, the check says it.
        code, said, _ = look(*with_functions(THREE[:2], [READ, HOOK, WATCH]))
        self.assertEqual(1, code)
        self.assertEqual("  gatehousefn | DailyWatch | started by a clock: 0 30 9 * * * | DIFFERS: the rules name a Function the app does not have",
                         starts(said)[-1])
        self.assertEqual(3, len(starts(said)))

    def test_an_app_that_lists_no_function_is_not_taken_as_fine_when_the_rules_name_some(self):
        code, said, _ = look(*with_functions([], [READ, WATCH]))
        self.assertEqual(1, code)
        self.assertEqual([
            "  note: gatehousefn holds no Function.",
            "  gatehousefn | DailyWatch | started by a clock: 0 30 9 * * * | DIFFERS: the rules name a Function the app does not have",
            f"  gatehousefn | ReadRun | started by {READ['startedBy']} | DIFFERS: the rules name a Function the app does not have",
        ], starts(said))
        code, said, _ = look(*with_functions([], []))
        self.assertEqual(0, code)
        self.assertEqual(["  note: gatehousefn holds no Function."], starts(said))

    def test_a_resource_group_without_a_function_app_says_so_and_a_rule_for_one_is_red(self):
        code, said, _ = look()
        self.assertEqual(0, code)
        self.assertEqual(["  note: the resource group holds no Function app."], starts(said))
        code, said, _ = look(held=rules(access=access(functions=[WATCH])))
        self.assertEqual(1, code)
        self.assertEqual("  gatehousefn | DailyWatch | started by a clock: 0 30 9 * * * | DIFFERS: the rules name a Function the app does not have",
                         starts(said)[-1])

    def test_a_trigger_of_a_kind_the_check_does_not_read_is_red_and_no_rule_can_name_it(self):
        queue = [{"name": "message", "type": "queueTrigger", "direction": "In", "queueName": "work", "connection": "Storage"}]
        code, said, _ = look(*with_functions([listed("Later", queue)], []))
        self.assertEqual(1, code)
        self.assertEqual(["  gatehousefn | Later | started by something this check does not read: queueTrigger | "
                          "DIFFERS: the rules do not name this Function for this app"], starts(said))
        with self.assertRaises(SystemExit):
            check.check_rules(rules(access=access(functions=[rule("Later", "something this check does not read: queueTrigger")])))

    def test_the_name_of_a_function_is_held_as_it_is_written(self):
        code, said, _ = look(*with_functions([listed("readrun", door("runs/{workItemId:long}/{runId}", "get"))], [READ]))
        self.assertEqual(1, code)
        self.assertEqual(2, counted(said)[1])

    def test_the_functions_are_said_in_one_order_whatever_the_order_azure_gives(self):
        for functions in (THREE, THREE[::-1], [THREE[1], THREE[2], THREE[0]]):
            _, said, _ = look(*with_functions(functions, [READ, HOOK, WATCH]))
            self.assertEqual(["DailyWatch", "ReadRun", "ServiceHook"], [text.strip().split(" | ")[1] for text in starts(said)])

    def test_two_function_apps_each_have_their_functions_and_their_rules(self):
        azure, held = with_functions(THREE[:1], [READ, rule("DailyWatch", "a clock: 0 30 9 * * *", app="another")])
        azure.resources.append(resource("another", SITE))
        azure.functions["another"] = [listed("DailyWatch", clock(), app="another"), listed("ReadRun", door("r", "get"), app="another")]
        held["keysAllowed"].append(dict(KEYS_OF_THE_DOOR, name="another"))
        code, said, _ = look(azure, held)
        self.assertEqual(1, code)
        self.assertEqual([
            "  another | DailyWatch | started by a clock: 0 30 9 * * * | the rules say why: A reason. | as the rules say",
            f"  another | ReadRun | started by a call: GET r, {WITH_A_KEY} | DIFFERS: the rules do not name this Function for this app",
            f"  gatehousefn | ReadRun | started by {READ['startedBy']} | the rules say why: A read door. | as the rules say",
        ], starts(said))

    def test_a_list_on_two_pages_is_read_whole(self):
        azure, held = with_functions([], [READ, HOOK, WATCH])
        first = FUNCTIONS_URL.replace("NAME", "gatehousefn")
        azure.pages[first] = {"value": THREE[:2], "nextLink": "https://management.azure.com/next-page-of-functions"}
        azure.pages["https://management.azure.com/next-page-of-functions"] = {"value": THREE[2:]}
        code, said, _ = look(azure, held)
        self.assertEqual(0, code)
        self.assertEqual(3, len(starts(said)))

    def test_a_list_that_cannot_be_read_is_not_read_and_its_functions_are_not_also_said_to_be_missing(self):
        azure, held = with_functions(THREE, [READ, HOOK, WATCH])
        azure.broken[FUNCTIONS_URL.replace("NAME", "gatehousefn")] = "(AuthorizationFailed) The client does not have authorization."
        code, said, _ = look(azure, held)
        self.assertEqual(1, code)
        self.assertEqual(["  gatehousefn | its Functions and what starts each | NOT READ: (AuthorizationFailed) The client does not have authorization."],
                         starts(said))
        self.assertEqual((0, 1), counted(said)[1:])

    def test_an_answer_that_is_not_a_list_of_functions_with_their_bindings_is_not_read(self):
        whole = listed("DailyWatch", clock())
        for answer, why in (
            ({"value": ["DailyWatch"]}, "a Function that is not an object"),
            ({"value": [dict(whole, name="")]}, "a Function without a name"),
            ({"value": [dict(whole, properties=None)]}, "the Function DailyWatch came without its bindings"),
            ({"value": [dict(whole, properties={"config": None, "isDisabled": False})]}, "the Function DailyWatch came without its bindings"),
            ({"value": [dict(whole, properties={"config": {"bindings": "timerTrigger"}})]}, "the Function DailyWatch came without its bindings"),
            ({"value": [dict(whole, properties={"config": {"bindings": ["timerTrigger"]}})]}, "the Function DailyWatch came without its bindings"),
            ({"value": [listed("DailyWatch", [])]}, "the Function DailyWatch has 0 triggers, and this check reads exactly one"),
            ({"value": [listed("DailyWatch", clock() + clock("0 0 * * * *"))]}, "the Function DailyWatch has 2 triggers, and this check reads exactly one"),
            ({"value": [listed("DailyWatch", clock(schedule=None))]}, "the Function DailyWatch starts by a clock and came without its schedule"),
            ({"value": [listed("DailyWatch", clock(schedule=" "))]}, "the Function DailyWatch starts by a clock and came without its schedule"),
            ({"value": "DailyWatch"}, "an answer that is not a list of values"),
            (["DailyWatch"], "an answer that is not a list of values"),
            (None, "an answer that is not a list of values"),
        ):
            with self.subTest(why=why, answer=str(answer)[:60]):
                said = []
                tally = check.Tally(said.append)
                check.check_functions(lambda arguments, answer=answer: answer, GROUP, [resource("gatehousefn", SITE)],
                                      check.check_rules(rules(access=access(functions=[WATCH]))), tally, said.append)
                self.assertEqual([f"  gatehousefn | its Functions and what starts each | NOT READ: {why}"], said)
                self.assertEqual((0, 0, 1), (tally.fine, tally.differ, tally.unread))

    def test_one_function_that_cannot_be_read_makes_the_whole_list_of_its_app_not_read(self):
        # A list that is read in part could hide the door that was not read.
        azure, held = with_functions(THREE[:2] + [listed("DailyWatch", [])], [READ, HOOK, WATCH])
        code, said, _ = look(azure, held)
        self.assertEqual(1, code)
        self.assertEqual(1, len(starts(said)))
        self.assertIn("NOT READ: the Function DailyWatch has 0 triggers", starts(said)[0])

    def test_a_name_of_an_app_that_is_no_name_is_put_in_no_url(self):
        azure = FakeAzure()
        azure.resources.append(resource("fn/../../other?x=", SITE))
        said = []
        tally = check.Tally(said.append)
        asked = []
        check.check_functions(lambda arguments: asked.append(arguments), GROUP, azure.resources, check.check_rules(rules()), tally, said.append)
        self.assertEqual([], asked)
        self.assertEqual(["  fn/../../other?x= | its Functions and what starts each | NOT READ: the name of the Function app is not one this check puts in a url"],
                         said)

    def test_the_list_is_asked_for_in_the_resource_group_of_the_check(self):
        azure, held = with_functions(THREE, [READ, HOOK, WATCH])
        azure.group = "another"
        code, said, _ = look(azure, held, group="another")
        self.assertIn(["rest", "--method", "get", "--url", FUNCTIONS_URL.replace("gatehousedev", "another").replace("NAME", "gatehousefn")], azure.asked)
        self.assertEqual(3, len(starts(said)))

    def test_a_container_app_has_no_functions_and_is_not_asked_for_any(self):
        _, _, azure = look()
        self.assertFalse(any("/functions?" in command[-1] for command in azure.asked))


class TheWholeCheck(unittest.TestCase):
    def test_the_last_line_counts_what_was_held(self):
        code, said, _ = look()
        self.assertEqual(0, code)
        # 6 resources, 2 deployments, 3 containers, 2 queues, 1 workspace, 6 resources and what opens them, 4 role assignments, 2 data roles, 1 custom role.
        self.assertEqual("DATA CHECK: 38 line(s) as the rules say, 0 differ, 0 not read.", said[-1])
        self.assertEqual(f"DATA CHECK of the resource group gatehousedev. Why: {REASON}", said[0])
        self.assertEqual("The rules allow the regions: canadacentral, canadaeast.", said[1])
        self.assertEqual([], notes(said))
        self.assertEqual(check.NOT_READ_HERE, said[-2])

    def test_one_line_that_differs_or_is_not_read_makes_the_job_red(self):
        azure = FakeAzure()
        azure.resources[5]["location"] = "westus3"
        code, said, _ = look(azure)
        self.assertEqual(1, code)
        self.assertEqual("DATA CHECK: 37 line(s) as the rules say, 1 differ, 0 not read.", said[-1])

        azure = FakeAzure()
        azure.broken[("monitor", "log-analytics", "workspace", "show")] = "(Throttled) Try again later."
        code, said, _ = look(azure)
        self.assertEqual(1, code)
        # The tables of a workspace whose default cannot be read are not asked for: three lines fewer.
        self.assertEqual("DATA CHECK: 34 line(s) as the rules say, 0 differ, 1 not read.", said[-1])

    def test_a_resource_group_that_cannot_be_read_is_not_taken_as_fine(self):
        azure = FakeAzure()
        azure.broken[("resource", "list")] = "(AuthorizationFailed) The client has no access."
        code, said, _ = look(azure)
        self.assertEqual(1, code)
        self.assertIn("NOT READ: the resources of gatehousedev: (AuthorizationFailed) The client has no access.", said)
        self.assertEqual("DATA CHECK: nothing could be read, so nothing is taken as fine.", said[-1])
        self.assertEqual(1, len(azure.asked))

    def test_an_empty_answer_is_not_taken_as_fine(self):
        azure = FakeAzure()
        azure.resources = []
        code, said, _ = look(azure)
        self.assertEqual(1, code)
        self.assertIn("answered with no resource. An empty answer is not taken as fine.", said[-1])

    def test_the_check_reads_the_group_it_is_given(self):
        code, said, azure = look(group="another")
        self.assertEqual(1, code)
        self.assertIn("NOT READ: the resources of another: (ResourceGroupNotFound)", said[2])
        self.assertTrue(all(command[command.index("-g") + 1] == "another" for command in azure.asked))

    def test_every_command_only_reads(self):
        _, _, azure = look()
        self.assertEqual(27, len(azure.asked))
        for command in azure.asked:
            verbs, options = FakeAzure.parse(command)
            if verbs == ("rest",):
                self.assertEqual("get", options["--method"], command)
            else:
                self.assertIn(verbs[-1], ("list", "show"), command)
            self.assertFalse({"keys", "secret", "connection-string", "--body"} & set(command), command)

    def test_no_id_reaches_the_log(self):
        azure = FakeAzure()
        azure.assignments += [
            assignment(TEAM, "Group", "Reader", f"/providers/Microsoft.Management/managementGroups/{SUB}"),
            assignment(OUTSIDE, "ServicePrincipal", "Contributor", "/"),
            assignment(OWNER, "User", "Reader", f"/subscriptions/{SUB}/resourceGroups/another"),
        ]
        azure.data_roles["gatehousecosmos"].append(data_role(OWNER, "00000000-0000-0000-0000-000000000002", COSMOS_ID))
        _, said, _ = look(azure)
        for text in said:
            for held in IDS:
                self.assertNotIn(held.lower(), text.lower(), text)
        self.assertNotIn("subscriptions/", " ".join(said))


class ApiVersions(unittest.TestCase):
    """The version of the API a read of a resource asks for. On 23 November 2026 the Azure CLI took
    2026-12-01 for a storage account, which Canada Central did not offer yet, and the three lines
    of gatehousest were not read (issue 373). A storage account is now read with 2026-09-01."""

    def storage_reads(self, azure):
        return [command for command in azure.asked
                if command[:2] == ["resource", "show"] and command[command.index("--resource-type") + 1].lower() == STORAGE.lower()]

    def test_a_storage_account_is_read_with_a_version_canada_central_offers_and_its_lines_are_read(self):
        azure, held = OldestTls().prototype()
        code, said, _ = look(azure, held)
        self.assertEqual(0, code, said)
        reads = self.storage_reads(azure)
        # What opens it, its oldest TLS, and from where it takes calls: the three lines of 23 November.
        self.assertEqual(3, len(reads))
        for command in reads:
            self.assertEqual(["--api-version", "2026-09-01"], command[-2:], command)
        self.assertFalse([text for text in said if text.startswith("  gatehousest") and "NOT READ" in text])

    def test_no_other_kind_is_read_with_a_version_of_its_own(self):
        azure, held = OldestTls().prototype()
        look(azure, held)
        others = [command for command in azure.asked if command[:2] == ["resource", "show"] and command not in self.storage_reads(azure)]
        self.assertTrue(others)
        self.assertFalse([command for command in others if "--api-version" in command])

    def test_without_the_version_the_three_lines_are_not_read_as_on_23_november(self):
        azure, held = OldestTls().prototype()
        with mock.patch.dict(check.API_VERSIONS, clear=True):
            code, said, _ = look(azure, held)
        self.assertEqual(1, code)
        missed = [text for text in said if text.startswith("  gatehousest") and "NOT READ" in text]
        self.assertEqual(3, len(missed), said)
        for text in missed:
            self.assertIn("No registered resource provider found for location 'canadacentral' and API version '2026-12-01'", text)

    def test_the_version_is_one_canada_central_offered_and_not_the_newest(self):
        self.assertEqual({check.STORAGE: "2026-09-01"}, check.API_VERSIONS)
        self.assertIn(check.API_VERSIONS[check.STORAGE], OFFERED_FOR_STORAGE)
        self.assertNotEqual(NEWEST_FOR_STORAGE, check.API_VERSIONS[check.STORAGE])

    def test_a_read_names_the_version_for_the_kind_in_any_case_and_for_no_other_kind(self):
        self.assertEqual(["resource", "show", "-g", GROUP, "-n", "a", "--resource-type", "Microsoft.Storage/STORAGEACCOUNTS",
                          "--query", "{s0:properties.x}", "--api-version", "2026-09-01"],
                         check.show(GROUP, "a", "Microsoft.Storage/STORAGEACCOUNTS", "{s0:properties.x}"))
        self.assertEqual(["resource", "show", "-g", GROUP, "-n", "b", "--resource-type", "Microsoft.KeyVault/vaults",
                          "--query", "{s0:properties.x}"],
                         check.show(GROUP, "b", "Microsoft.KeyVault/vaults", "{s0:properties.x}"))


class TheAzureCli(unittest.TestCase):
    def call(self, code=0, out="", err=""):
        done = mock.Mock(returncode=code, stdout=out, stderr=err)
        with mock.patch.object(check.subprocess, "run", return_value=done) as ran:
            try:
                return check.az(["resource", "list", "-g", GROUP]), ran
            except check.CannotRead as error:
                return error, ran

    def test_the_answer_is_asked_for_as_json_and_read_as_json(self):
        answer, ran = self.call(out='[{"name": "gatehousesb"}]\n')
        self.assertEqual([{"name": "gatehousesb"}], answer)
        self.assertEqual(["az", "resource", "list", "-g", GROUP, "-o", "json"], ran.call_args.args[0])

    def test_no_words_is_no_answer(self):
        answer, _ = self.call(out="  \n")
        self.assertIsNone(answer)

    def test_an_error_is_said_with_its_last_line(self):
        answer, _ = self.call(code=1, err="WARNING: a note\nERROR: (AuthorizationFailed) no access\n\n")
        self.assertIsInstance(answer, check.CannotRead)
        self.assertEqual("ERROR: (AuthorizationFailed) no access", str(answer))

    def test_an_error_is_said_without_the_ids_azure_puts_in_it(self):
        answer, _ = self.call(code=1, err=(
            f"ERROR: (AuthorizationFailed) The client '{DEPLOY}' with object id '{DEPLOY.upper()}' does not have authorization "
            f"to perform action 'x/read' over scope '/subscriptions/{SUB}/resourceGroups/gatehousedev'."))
        self.assertEqual(
            "ERROR: (AuthorizationFailed) The client '(an id)' with object id '(an id)' does not have authorization "
            "to perform action 'x/read' over scope '/subscriptions/(an id)/resourceGroups/gatehousedev'.", str(answer))
        answer, _ = self.call(code=3)
        self.assertEqual("the Azure CLI gave an error and no words", str(answer))

    def test_words_that_are_not_json_are_not_an_answer(self):
        answer, _ = self.call(out="Please run az login")
        self.assertIsInstance(answer, check.CannotRead)

    def test_a_cli_that_is_not_there_is_not_an_answer(self):
        with mock.patch.object(check.subprocess, "run", side_effect=FileNotFoundError("az")):
            with self.assertRaises(check.CannotRead) as stopped:
                check.az(["resource", "list"])
        self.assertIn("gave no answer (FileNotFoundError)", str(stopped.exception))


class Workflow(unittest.TestCase):
    WORKFLOW = (ROOT / ".github" / "workflows" / "data-check.yml").read_text(encoding="utf-8")

    def test_a_change_of_the_rules_or_of_the_request_starts_the_check(self):
        paths = re.search(r"paths:\n((?:\s+- '[^']+'\n)+)", self.WORKFLOW).group(1)
        self.assertEqual(["ops/data-check.json", "rules/data-rules.json"], re.findall(r"'([^']+)'", paths))
        self.assertIn("branches: [main]", self.WORKFLOW)

    def test_it_runs_the_script_on_the_two_files_and_the_resource_group(self):
        self.assertIn('python3 ops/run_data_check.py ops/data-check.json rules/data-rules.json "$RESOURCE_GROUP"', self.WORKFLOW)
        self.assertIn("RESOURCE_GROUP: gatehousedev", self.WORKFLOW)

    def test_it_signs_in_as_the_pipeline_and_reads_no_key(self):
        self.assertIn("uses: azure/login@7184910d9eb2b1c5e48f7073824a90609bb9b6d6 # v2.3.1", self.WORKFLOW)
        self.assertIn("id-token: write", self.WORKFLOW)
        self.assertIn("contents: read", self.WORKFLOW)
        # The one stored secret the workflow names is no key: the name of the person a red daily check is told to,
        # kept as a secret so that GitHub hides it in the log (tests/process/test_tell_a_person.py).
        self.assertEqual(["TELL_A_PERSON_WHO"], re.findall(r"secrets\.(\w+)", self.WORKFLOW))
        self.assertNotIn("keys list", self.WORKFLOW)
        self.assertNotIn("add-mask", self.WORKFLOW)

    def test_the_only_az_commands_are_the_ones_of_the_script(self):
        steps = self.WORKFLOW[self.WORKFLOW.index("jobs:"):]
        self.assertEqual([], re.findall(r"^\s*az\s", steps, flags=re.M))


class TheDailyCheck(unittest.TestCase):
    WORKFLOW = (ROOT / ".github" / "workflows" / "data-check.yml").read_text(encoding="utf-8")

    def test_the_check_also_starts_by_itself_once_a_day(self):
        crons = re.findall(r"- cron: '([^']+)'", self.WORKFLOW)
        self.assertEqual(1, len(crons), crons)
        minute, hour, day, month, weekday = crons[0].split()
        self.assertTrue(minute.isdigit() and hour.isdigit(), crons[0])
        self.assertEqual(("*", "*", "*"), (day, month, weekday))
        # GitHub starts scheduled runs late at the top of an hour, when most schedules fire.
        self.assertNotIn(int(minute), (0, 30))

    def test_a_run_of_the_schedule_says_that_nobody_asked_for_it(self):
        request = check.request_of("--daily")
        self.assertEqual({"reason": check.DAILY}, request)
        self.assertIn("the schedule", check.DAILY)
        self.assertIn("Nobody asked for it", check.DAILY)

    def test_a_run_by_pull_request_reads_its_request_file(self):
        request = check.request_of(str(ROOT / "ops" / "data-check.json"))
        self.assertNotEqual(check.DAILY, request["reason"])
        with self.assertRaises(OSError):
            check.request_of(str(ROOT / "ops" / "no-such-request.json"))

    def test_the_daily_check_holds_the_same_rules_the_same_way(self):
        said = []
        held = rules(networkAllowed=open_to(FakeAzure()))
        code = check.run(check.request_of("--daily"), check.check_rules(held), GROUP, FakeAzure(), said.append)
        self.assertEqual(0, code)
        self.assertEqual(f"DATA CHECK of the resource group gatehousedev. Why: {check.DAILY}", said[0])
        self.assertEqual("DATA CHECK: 38 line(s) as the rules say, 0 differ, 0 not read.", said[-1])

        azure = FakeAzure()
        azure.assignments.append(assignment(TEAM, "Group", "Contributor", RG))
        said = []
        self.assertEqual(1, check.run(check.request_of("--daily"), check.check_rules(held), GROUP, azure, said.append))

    def test_the_workflow_runs_the_daily_form_for_the_schedule_and_the_request_for_a_merge(self):
        daily = 'python3 ops/run_data_check.py --daily rules/data-rules.json "$RESOURCE_GROUP"'
        asked = 'python3 ops/run_data_check.py ops/data-check.json rules/data-rules.json "$RESOURCE_GROUP"'
        steps = self.WORKFLOW[self.WORKFLOW.index("jobs:"):].split("\n      - ")
        of_daily = [step for step in steps if daily in step]
        of_asked = [step for step in steps if asked in step]
        self.assertEqual(1, len(of_daily))
        self.assertEqual(1, len(of_asked))
        self.assertIn("if: github.event_name == 'schedule'", of_daily[0])
        self.assertIn("if: github.event_name != 'schedule'", of_asked[0])
        self.assertNotIn("ops/data-check.json", of_daily[0])

    def test_nothing_else_starts_the_check(self):
        on = self.WORKFLOW[self.WORKFLOW.index("\non:\n"):self.WORKFLOW.index("\npermissions:")]
        self.assertEqual(["push", "schedule"], re.findall(r"^  (\w+):", on, flags=re.M))


# What a Function app asks of a caller beside a key (docs/data-control-design.md, decision 19).
ASKS = "WHAT A FUNCTION APP ASKS OF A CALLER BESIDE A KEY"
OFF = "no sign in: the built-in authentication of the app is off"
ISSUER = f"https://login.microsoftonline.com/{TENANT}/v2.0"
START = "a sign in with Microsoft Entra ID, in this tenant, for one application: a call without a token "
BY_THE_PLATFORM = "is refused by the platform with 401, except to /api/servicehook. "
# A caller with a name in the resource group: the name, and the twelve signs that stand for its
# object id. The door writes the same signs on the timeline for who signed in.
PIPELINE = f"gatehouse-deploy ({mark(DEPLOY)})"
ON = START + BY_THE_PLATFORM + f"Callers: {PIPELINE}."
BY_THE_CODE = START + f"is let through to the code of the door. Callers: {PIPELINE}."
NOBODY_MAY = START + BY_THE_PLATFORM + "Nobody may call."
# The names the resource group gives its identities, by the id of each, as the access part builds them.
NAMES = {HUB.lower(): "gatehouseid", DEPLOY.lower(): "gatehouse-deploy", AI.lower(): "identity of gatehouseai"}
ENTRA = "identityProviders.azureActiveDirectory"
POLICY = ENTRA + ".validation.defaultAuthorizationPolicy"
GONE = object()


def turned_on(callers=(DEPLOY,), by_the_platform=True, **changed):
    """The properties of the built-in authentication of an app whose doors ask for a sign in, as
    the template of the Intake writes them (infra/09-intake.bicep): one application of this
    tenant, the callers by their object ids, a call without a token refused by the platform,
    and the door of the service hook outside. A change is named by the path of a setting, with
    two underscores for a dot, and GONE takes the setting away."""
    held = {
        "platform": {"enabled": True, "runtimeVersion": "~1"},
        "globalValidation": {"requireAuthentication": by_the_platform,
                             "unauthenticatedClientAction": "Return401" if by_the_platform else "AllowAnonymous",
                             "excludedPaths": ["/api/servicehook"] if by_the_platform else []},
        "identityProviders": {"azureActiveDirectory": {
            "enabled": True,
            "registration": {"clientId": DOORS, "openIdIssuer": ISSUER},
            "validation": {"allowedAudiences": [DOORS, "api://" + DOORS],
                           "defaultAuthorizationPolicy": {"allowedPrincipals": {"identities": list(callers)}}}}},
        "login": {"tokenStore": {"enabled": False}},
    }
    for path, value in changed.items():
        steps = path.replace("__", ".").split(".")
        at = held
        for step in steps[:-1]:
            at = at.setdefault(step, {})
        if value is GONE:
            at.pop(steps[-1], None)
        else:
            at[steps[-1]] = value
    return held


def never():
    raise AssertionError("the tenant is asked for only when the settings name an issuer")


def sentence(properties, tenant=lambda: TENANT.lower(), names=None):
    return check.asked_of_a_caller(sign_in_settings(**properties), tenant, NAMES if names is None else names)


def can_be_ruled(said):
    """Whether the rules can say this sentence: check_rules takes it or stops."""
    try:
        check.check_rules(rules(access=access(sign_in=[{"app": "gatehousefn", "asks": said, "why": "x"}])))
    except SystemExit:
        return False
    return True


def with_sign_in(properties=None, asks=OFF, app="gatehousefn"):
    """A fake with one Function app whose built-in authentication holds these properties, and
    rules that say this sentence for it. Without properties the app answers as one on which
    nobody set a sign in. Without a sentence the rules say nothing of the app."""
    azure = FakeAzure()
    azure.resources.append(resource(app, SITE))
    if properties is not None:
        azure.sign_in[app] = sign_in_settings(**properties)
    entries = [] if asks is None else [{"app": app, "asks": asks, "why": "Decided on a day."}]
    return azure, rules(access=access(sign_in=entries), keysAllowed=rules()["keysAllowed"] + [dict(KEYS_OF_THE_DOOR, name=app)])


def asked(said):
    """The lines of the part on what a Function app asks of a caller, without the two notes the access part ends with."""
    return [text for text in part(said, ASKS) if text not in (check.SIGN_IN_NOT_READ_HERE, check.NOT_READ_HERE)]


def reads_of_the_sign_in(azure):
    return [command for command in azure.asked if any("authsettings" in str(word) for word in command)]


class WhatAnAppAsksOfACaller(unittest.TestCase):
    """The one sentence the check forms from the settings of the built-in authentication."""

    def cannot(self, properties, words):
        with self.assertRaises(check.CannotRead) as stopped:
            sentence(properties)
        self.assertIn(words, str(stopped.exception))

    def test_an_app_on_which_nobody_set_a_sign_in_asks_for_none(self):
        self.assertEqual(OFF, check.NO_SIGN_IN_ASKED)
        for properties in ({"platform": {"enabled": False, "runtimeVersion": "~1"}}, {"platform": {}}, {"platform": None}, {}):
            self.assertEqual(OFF, sentence(properties, tenant=never), properties)

    def test_an_app_whose_authentication_is_off_asks_for_none_whatever_else_its_settings_hold(self):
        """A provider somebody left in the settings signs nobody in while the platform is off."""
        left = turned_on(platform__enabled=False)
        self.assertEqual(OFF, sentence(left, tenant=never))
        self.assertEqual(OFF, sentence(turned_on(platform__enabled=False, platform__configFilePath="/home/site/wwwroot/auth.json"), tenant=never))

    def test_whether_it_is_on_is_read_as_a_yes_or_a_no_and_as_nothing_else(self):
        for value in ("true", "false", 1, 0, [], {}, "on"):
            self.cannot({"platform": {"enabled": value}}, "say whether the authentication is on in a way this check does not read")
        self.cannot({"platform": []}, "a platform part that is not an object")
        self.cannot({"platform": "enabled"}, "a platform part that is not an object")

    def test_an_answer_that_is_no_settings_is_not_read(self):
        for answer in (None, [], "x", 7, {}, {"properties": None}, {"properties": []}, {"properties": "off"}):
            with self.assertRaises(check.CannotRead) as stopped:
                check.asked_of_a_caller(answer, never, NAMES)
            self.assertIn("settings of the built-in authentication that are not an object", str(stopped.exception), answer)

    def test_the_three_states_the_template_of_the_intake_writes(self):
        self.assertEqual(ON, sentence(turned_on()))
        self.assertEqual(BY_THE_CODE, sentence(turned_on(by_the_platform=False)))
        self.assertEqual(NOBODY_MAY, sentence(turned_on(callers=[check.NOBODY])))
        for said in (OFF, ON, BY_THE_CODE, NOBODY_MAY):
            self.assertTrue(can_be_ruled(said), said)

    def test_a_caller_is_said_by_the_name_the_resource_group_gives_it_or_by_twelve_signs(self):
        self.assertEqual(f"gatehouse-deploy ({mark(DEPLOY)})", PIPELINE)
        self.assertEqual(START + BY_THE_PLATFORM + f"Callers: {PIPELINE}, gatehouseid ({mark(HUB)}), principal {mark(OUTSIDE)}.",
                         sentence(turned_on(callers=[OUTSIDE, HUB, DEPLOY])))
        self.assertEqual(START + BY_THE_PLATFORM + f"Callers: identity of gatehouseai ({mark(AI)}).", sentence(turned_on(callers=[AI])))
        # The id is the same one in capital letters, and a caller that is listed twice is said once.
        self.assertEqual(ON, sentence(turned_on(callers=[DEPLOY.upper(), f" {DEPLOY} "])))
        self.assertEqual(START + BY_THE_PLATFORM + f"Callers: principal {mark(DEPLOY)}.", sentence(turned_on(), names={}))
        self.assertTrue(can_be_ruled(START + BY_THE_PLATFORM + f"Callers: {PIPELINE}, gatehouseid ({mark(HUB)}), principal {mark(OUTSIDE)}."))
        self.assertTrue(can_be_ruled(START + BY_THE_PLATFORM + f"Callers: identity of gatehouseai ({mark(AI)})."))
        # The signs are the ones the door writes for who signed in: twelve of the SHA-256 of the object id in small letters.
        self.assertEqual("0bfc761d32b9", mark(DEPLOY))
        self.assertEqual("gatehouse-deploy (0bfc761d32b9)", check.caller_of(DEPLOY.upper(), NAMES))
        self.assertEqual("principal de617d9a3dd2", check.caller_of(f" {OUTSIDE} ", NAMES))

    def test_an_empty_list_of_callers_is_every_identity_of_the_tenant(self):
        """Microsoft Learn: the list counts when it is a nonempty array. So an empty one, or none, lets the tenant in."""
        every = START + BY_THE_PLATFORM + "Every identity of the tenant may call."
        for change in ({POLICY + ".allowedPrincipals.identities": []}, {POLICY + ".allowedPrincipals.identities": GONE},
                       {POLICY + ".allowedPrincipals": GONE}, {POLICY + ".allowedPrincipals": None}, {POLICY: GONE},
                       {ENTRA + ".validation": GONE}):
            self.assertEqual(every, sentence(turned_on(**change)), change)
        self.assertFalse(can_be_ruled(every))

    def test_the_id_that_no_identity_has_is_nobody_only_when_it_stands_alone(self):
        self.assertEqual(NOBODY_MAY, sentence(turned_on(callers=[check.NOBODY])))
        self.assertEqual("00000000-0000-0000-0000-000000000000", check.NOBODY)
        self.assertEqual(START + BY_THE_PLATFORM + f"Callers: {PIPELINE}, principal {mark(check.NOBODY)}.",
                         sentence(turned_on(callers=[check.NOBODY, DEPLOY])))
        with_a_group = sentence(turned_on(callers=[check.NOBODY], **{POLICY + ".allowedPrincipals.groups": [TEAM]}))
        self.assertEqual(START + BY_THE_PLATFORM + f"Callers: principal {mark(check.NOBODY)}, and the members of 1 group(s).", with_a_group)
        self.assertFalse(can_be_ruled(with_a_group))

    def test_a_group_and_an_application_are_counted_and_no_rule_can_say_them(self):
        groups = sentence(turned_on(**{POLICY + ".allowedPrincipals.groups": [TEAM, OUTSIDE]}))
        self.assertEqual(START + BY_THE_PLATFORM + f"Callers: {PIPELINE}, and the members of 2 group(s).", groups)
        only = sentence(turned_on(callers=[], **{POLICY + ".allowedPrincipals.groups": [TEAM]}))
        self.assertEqual(START + BY_THE_PLATFORM + "Callers: the members of 1 group(s).", only)
        through = sentence(turned_on(**{POLICY + ".allowedApplications": [DOORS]}))
        self.assertEqual(START + BY_THE_PLATFORM + f"Callers: {PIPELINE}, and only through 1 application(s) the settings name.", through)
        every = sentence(turned_on(callers=[], **{POLICY + ".allowedApplications": [DOORS, OUTSIDE]}))
        self.assertEqual(START + BY_THE_PLATFORM + "Every identity of the tenant may call, and only through 2 application(s) the settings name.", every)
        for said in (groups, only, through, every):
            self.assertFalse(can_be_ruled(said), said)

    def test_the_tenant_is_the_one_of_the_subscription_or_it_is_said_that_it_is_not(self):
        other = "abababab-aaaa-4bbb-8ccc-00000000000a"
        elsewhere = sentence(turned_on(**{ENTRA + ".registration.openIdIssuer": f"https://login.microsoftonline.com/{other}/v2.0"}))
        self.assertEqual(ON.replace("in this tenant", f"in another tenant ({mark(other)})"), elsewhere)
        self.assertFalse(can_be_ruled(elsewhere))
        for issuer in ("https://login.microsoftonline.com/common/v2.0", "https://login.microsoftonline.com/organizations/v2.0", "", None, GONE,
                       f"http://login.microsoftonline.com/{TENANT}/v2.0", f"https://login.microsoftonline.com.example.org/{TENANT}/v2.0",
                       f"https://login.microsoftonline.com/{TENANT}/v2.0/x", f"https://example.org/{TENANT}"):
            said = sentence(turned_on(**{ENTRA + ".registration.openIdIssuer": issuer}), tenant=never)
            self.assertEqual(ON.replace("in this tenant", "with an issuer this check does not read"), said, issuer)
            self.assertFalse(can_be_ruled(said))
        # The forms Microsoft Entra ID writes an issuer of one tenant in, in small or capital letters.
        for issuer in (f"https://login.microsoftonline.com/{TENANT}/v2.0", f"https://login.microsoftonline.com/{TENANT.upper()}/v2.0/",
                       f"https://login.microsoftonline.com/{TENANT}", f"https://sts.windows.net/{TENANT}/"):
            self.assertEqual(ON, sentence(turned_on(**{ENTRA + ".registration.openIdIssuer": issuer})), issuer)

    def test_an_audience_beside_the_application_is_counted(self):
        self.assertEqual(ON, sentence(turned_on(**{ENTRA + ".validation.allowedAudiences": [DOORS.lower(), "API://" + DOORS.upper()]})))
        self.assertEqual(ON, sentence(turned_on(**{ENTRA + ".validation.allowedAudiences": GONE})))
        more = sentence(turned_on(**{ENTRA + ".validation.allowedAudiences": [DOORS, "api://another", f"api://{OUTSIDE}"]}))
        self.assertEqual(ON.replace("for one application:", "for one application and 2 other audience(s):"), more)
        self.assertFalse(can_be_ruled(more))

    def test_what_happens_to_a_call_without_a_token(self):
        self.assertEqual(START + f"is refused by the platform with 401, with no path outside. Callers: {PIPELINE}.",
                         sentence(turned_on(globalValidation__excludedPaths=[])))
        self.assertEqual(START + f"is refused by the platform with 401, with no path outside. Callers: {PIPELINE}.",
                         sentence(turned_on(globalValidation__excludedPaths=GONE)))
        two = sentence(turned_on(globalValidation__excludedPaths=["/api/servicehook", "/api/health"]))
        self.assertEqual(START + f"is refused by the platform with 401, except to /api/health and /api/servicehook. Callers: {PIPELINE}.", two)
        for said in (two, START + f"is refused by the platform with 401, with no path outside. Callers: {PIPELINE}."):
            self.assertTrue(can_be_ruled(said), said)
        # Let through is said only of settings that say so: nothing is required, and the action is the one that lets anybody in.
        for required in (False, None, GONE):
            through = sentence(turned_on(globalValidation={"unauthenticatedClientAction": "AllowAnonymous", "excludedPaths": ["/api/servicehook"]},
                                         **({} if required is GONE else {"globalValidation.requireAuthentication": required})))
            self.assertEqual(BY_THE_CODE, through, required)

    def test_an_answer_to_a_call_without_a_token_that_the_check_does_not_name_is_said_by_its_two_settings(self):
        for required, action, words in (
                (True, "RedirectToLoginPage", "authentication required: true, the action: RedirectToLoginPage"),
                (True, "Return403", "authentication required: true, the action: Return403"),
                (True, "AllowAnonymous", "authentication required: true, the action: AllowAnonymous"),
                (True, None, "authentication required: true, the action: not set"),
                (False, "Return401", "authentication required: false, the action: Return401"),
                (False, None, "authentication required: false, the action: not set"),
                (None, None, "authentication required: not set, the action: not set"),
                (False, "RedirectToLoginPage", "authentication required: false, the action: RedirectToLoginPage"),
                (None, "Return401", "authentication required: not set, the action: Return401"),
                ("true", "Return401", "authentication required: true, the action: Return401"),
                (True, ["Return401"], "authentication required: true, the action: not a word or a number")):
            said = sentence(turned_on(globalValidation={"requireAuthentication": required, "unauthenticatedClientAction": action}))
            self.assertEqual(START + f"gets an answer this check does not name ({words}). Callers: {PIPELINE}.", said)
            self.assertFalse(can_be_ruled(said), said)
        # A part that is not there at all leaves both unsaid. What Azure then does is not taken as known.
        for nothing in (GONE, None, {}):
            self.assertEqual(START + "gets an answer this check does not name (authentication required: not set, the action: not set). "
                             f"Callers: {PIPELINE}.", sentence(turned_on(globalValidation=nothing)), nothing)

    def test_another_provider_is_said_when_it_names_an_application_of_its_own(self):
        # Azure may list a provider nobody set, turned on and with nothing in it. It signs nobody in.
        listed = {"facebook": {"enabled": True, "registration": {}, "login": {}}, "gitHub": {"enabled": True, "registration": {}},
                  "google": {"enabled": True, "registration": {"clientId": None}}, "twitter": {"enabled": True, "registration": {"consumerKey": " "}},
                  "apple": None, "customOpenIdConnectProviders": {}, "legacyMicrosoftAccount": {"enabled": True}}
        self.assertEqual(ON, sentence(turned_on(**{f"identityProviders.{name}": held for name, held in listed.items()})))
        off = {"enabled": False, "registration": {"clientId": "an-application"}}
        self.assertEqual(ON, sentence(turned_on(identityProviders__gitHub=off)))
        named = sentence(turned_on(identityProviders__gitHub={"enabled": True, "registration": {"clientId": "an-application"}},
                                   identityProviders__facebook={"registration": {"appId": "1234"}}))
        self.assertEqual(ON + " Also on: facebook, gitHub.", named)
        own = sentence(turned_on(identityProviders__customOpenIdConnectProviders={"another": {"registration": {"clientId": "x"}}}))
        self.assertEqual(ON + " Also on: customOpenIdConnectProviders.", own)
        odd = sentence(turned_on(**{f"identityProviders__{OUTSIDE}": {"registration": {"clientId": "x"}}}))
        self.assertEqual(ON + " Also on: a provider with a name this check does not print.", odd)
        for said in (named, own, odd):
            self.assertFalse(can_be_ruled(said), said)

    def test_a_sign_in_that_is_on_without_microsoft_entra_id_is_said_so(self):
        for entra in (GONE, None, {"enabled": False, "registration": {"clientId": DOORS}}, []):
            self.assertEqual("a sign in that is on without Microsoft Entra ID. No provider is named.",
                             sentence(turned_on(**{ENTRA: entra}), tenant=never), entra)
        other = sentence(turned_on(**{ENTRA: GONE, "identityProviders.google": {"registration": {"clientId": "x"}}}), tenant=never)
        self.assertEqual("a sign in that is on without Microsoft Entra ID. Also on: google.", other)
        for client in (GONE, None, "", "  ", 7):
            unnamed = sentence(turned_on(**{ENTRA + ".registration.clientId": client}), tenant=never)
            self.assertEqual("a sign in that is on and names no application of Microsoft Entra ID.", unnamed, client)
        self.assertEqual("a sign in that is on and names no application of Microsoft Entra ID.",
                         sentence(turned_on(**{ENTRA + ".registration": GONE}), tenant=never))
        for said in (other, "a sign in that is on without Microsoft Entra ID. No provider is named.",
                     "a sign in that is on and names no application of Microsoft Entra ID."):
            self.assertFalse(can_be_ruled(said), said)

    def test_settings_in_a_file_inside_the_app_are_not_taken_from_what_azure_holds(self):
        """Microsoft Learn (Configure authentication by using a configuration file, read 15 November
        2026): with platform.configFilePath set, the contents of the file define the behavior."""
        in_a_file = sentence(turned_on(platform__configFilePath="/home/site/wwwroot/auth.json"), tenant=never)
        self.assertEqual("a sign in whose settings are in a file inside the app, which this check does not read.", in_a_file)
        self.assertFalse(can_be_ruled(in_a_file))
        self.assertEqual(in_a_file, sentence(turned_on(platform__configFilePath=["auth.json"]), tenant=never))
        for back in (None, "", GONE):
            self.assertEqual(ON, sentence(turned_on(platform__configFilePath=back)), back)

    def test_tokens_the_app_keeps_are_said(self):
        keeps = sentence(turned_on(login__tokenStore__enabled=True))
        self.assertEqual(ON + " The app keeps tokens.", keeps)
        self.assertFalse(can_be_ruled(keeps))
        for login in ({"tokenStore": {"enabled": False}}, {"tokenStore": {}}, {}, None, GONE):
            self.assertEqual(ON, sentence(turned_on(login=login)), login)

    def test_a_part_that_is_not_what_azure_gives_is_not_read_as_empty(self):
        for path, value, words in (
                ("identityProviders", [], "a list of providers that is not an object"),
                (ENTRA + ".registration", "x", "a registration that is not an object"),
                (ENTRA + ".validation", [], "a validation part that is not an object"),
                (ENTRA + ".validation.allowedAudiences", "api://x", "audiences that are not a list of words"),
                (ENTRA + ".validation.allowedAudiences", [7], "audiences that are not a list of words"),
                (POLICY, "nobody", "a policy that is not an object"),
                (POLICY + ".allowedPrincipals", [DEPLOY], "a list of callers that is not an object"),
                (POLICY + ".allowedPrincipals.identities", DEPLOY, "callers that are not a list of words"),
                (POLICY + ".allowedPrincipals.identities", [DEPLOY, " "], "callers that are not a list of words"),
                (POLICY + ".allowedPrincipals.identities", [DEPLOY, None], "callers that are not a list of words"),
                (POLICY + ".allowedPrincipals.groups", {}, "groups of callers that are not a list of words"),
                (POLICY + ".allowedApplications", "x", "applications that are not a list of words"),
                ("globalValidation", [], "a part on what is required that is not an object"),
                ("globalValidation.excludedPaths", "/api/servicehook", "paths outside that are not a list of words"),
                ("login", [], "a login part that is not an object"),
                ("login.tokenStore", True, "a token store that is not an object")):
            self.cannot(turned_on(**{path: value}), words)

    def test_no_id_is_in_a_sentence(self):
        other = "abababab-aaaa-4bbb-8ccc-00000000000a"
        said = [
            sentence(turned_on(callers=[OUTSIDE, HUB, DEPLOY, TEAM])),
            sentence(turned_on(**{ENTRA + ".registration.openIdIssuer": f"https://login.microsoftonline.com/{other}/v2.0"})),
            sentence(turned_on(**{ENTRA + ".validation.allowedAudiences": [DOORS, f"api://{OUTSIDE}"], POLICY + ".allowedApplications": [OUTSIDE],
                                  POLICY + ".allowedPrincipals.groups": [TEAM]})),
            sentence(turned_on(globalValidation__excludedPaths=[f"/api/systems/{OUTSIDE}/assessment"])),
            sentence(turned_on(globalValidation__unauthenticatedClientAction=f"Return{OUTSIDE}")),
            sentence(turned_on(**{f"identityProviders__{OUTSIDE}": {"registration": {"clientId": OUTSIDE}}})),
        ]
        for one in said:
            for held in IDS + (other, DOORS.lower(), TENANT.upper()):
                self.assertNotIn(held.lower(), one.lower(), one)
        self.assertIn("except to /api/systems/(an id)/assessment", said[3])
        self.assertIn("the action: Return(an id)", said[4])

    def test_the_sentences_the_rules_can_say_are_the_ones_somebody_decided(self):
        for said in (OFF, ON, BY_THE_CODE, NOBODY_MAY,
                     START + "is refused by the platform with 401, with no path outside. Nobody may call.",
                     START + "is let through to the code of the door. Nobody may call.",
                     START + "is refused by the platform with 401, except to /api/servicehook and /api/health. Callers: a (0123456789ab), b-c.d_e (ba9876543210), identity of f.g (0123456789ab), principal 0123456789ab."):
            self.assertTrue(check.SIGN_IN_ASKS.fullmatch(said), said)
            self.assertTrue(can_be_ruled(said), said)
        for said in ("no sign in", OFF + ".", OFF + " ", " " + OFF, OFF.upper(), ON[:-1], ON + " ", ON + "\n", ON + " Also on: google.",
                     ON.replace("in this tenant", "in another tenant (0123456789ab)"), ON.replace("in this tenant", "in any tenant"),
                     ON.replace("for one application", "for two applications"), ON.replace("with 401", "with 403"),
                     START + f"is refused by the platform with 403, with no path outside. Callers: {PIPELINE}.",
                     START + f"is refused by the code of the door. Callers: {PIPELINE}.",
                     ON.replace("except to /api/servicehook", "except to api/servicehook"), ON.replace("except to /api/servicehook", "except to /api/service hook"),
                     ON.replace("except to /api/servicehook", "except to "), ON.replace(f"Callers: {PIPELINE}", "Callers: "),
                     ON.replace(f"Callers: {PIPELINE}", "Callers: gatehouse-deploy,"), ON.replace(f"Callers: {PIPELINE}", "Callers: everybody. Really"),
                     ON.replace(f"Callers: {PIPELINE}", "Every identity of the tenant may call"),
                     ON.replace(f"Callers: {PIPELINE}", "Callers: gatehouse-deploy; drop table"),
                     ON.replace(f"Callers: {PIPELINE}", "Callers: gatehouse-deploy, and the members of 2 group(s)"),
                     ON.replace(f"Callers: {PIPELINE}", "Callers: the members of 1 group(s)"),
                     ON.replace(f"Callers: {PIPELINE}", "Callers: gatehouse-deploy, and only through 1 application(s) the settings name"),
                     ON.replace(f"Callers: {PIPELINE}", "Callers: principal 0123456789AB"), ON.replace(f"Callers: {PIPELINE}", "Callers: principal 0123"),
                     ON.replace(f"Callers: {PIPELINE}", "Callers: user 0123456789ab"), ON.replace(f"Callers: {PIPELINE}", "Callers: a b"),
                     # A name alone is no caller: the twelve signs are what ties the rule to the timeline.
                     ON.replace(f"Callers: {PIPELINE}", "Callers: gatehouse-deploy"), ON.replace(f"Callers: {PIPELINE}", "Callers: identity of gatehouseai"),
                     ON.replace(f"Callers: {PIPELINE}", "Callers: gatehouse-deploy (0123456789a)"), ON.replace(f"Callers: {PIPELINE}", "Callers: gatehouse-deploy(0123456789ab)"),
                     ON.replace(f"Callers: {PIPELINE}", "Callers: gatehouse-deploy (0123456789AB)"), ON.replace(f"Callers: {PIPELINE}", "Callers: (0123456789ab)"),
                     ON.replace(f"Callers: {PIPELINE}", "Callers: principal 0123456789ab (0123456789ab)"),
                     "a sign in", "a sign in with Microsoft Entra ID", ON + ON):
            self.assertFalse(can_be_ruled(said), said)


class SignInRules(unittest.TestCase):
    def refuse(self, held, words):
        with self.assertRaises(SystemExit) as stopped:
            check.check_rules(held)
        self.assertIn(words, str(stopped.exception))

    def test_an_entry_says_the_app_what_it_asks_and_why(self):
        whole = {"app": "gatehousefn", "asks": OFF, "why": "Nobody turned it on."}
        self.assertEqual([whole], check.check_rules(rules(access=access(sign_in=[whole])))["access"]["signIn"])
        for field in whole:
            less = dict(whole)
            del less[field]
            self.refuse(rules(access=access(sign_in=[less])), "each entry of access, signIn holds app, asks, why, and nothing else")
            self.refuse(rules(access=access(sign_in=[dict(whole, **{field: " "})])), f"an entry of access, signIn has no {field}")
        self.refuse(rules(access=access(sign_in=[dict(whole, callers=["gatehouse-deploy"])])), "and nothing else")
        self.refuse(rules(access=access(sign_in=["gatehousefn"])), "holds app, asks, why")
        self.refuse(rules(access=access(sign_in=[dict(whole, asks=True)])), "an entry of access, signIn has no asks")

    def test_one_app_is_said_once(self):
        whole = {"app": "gatehousefn", "asks": OFF, "why": "x"}
        self.refuse(rules(access=access(sign_in=[whole, dict(whole, asks=ON)])), "say twice what one app asks of a caller (access, signIn)")
        two = check.check_rules(rules(access=access(sign_in=[whole, dict(whole, app="another", asks=ON)])))["access"]["signIn"]
        self.assertEqual(["gatehousefn", "another"], [entry["app"] for entry in two])

    def test_a_sentence_that_names_no_state_somebody_decided_stops_the_check_and_says_what_can_be_said(self):
        whole = {"app": "gatehousefn", "asks": "a sign in, for everybody", "why": "x"}
        with self.assertRaises(SystemExit) as stopped:
            check.check_rules(rules(access=access(sign_in=[whole])))
        said = str(stopped.exception)
        self.assertIn("in words that name no state somebody decided (access, signIn): 'a sign in, for everybody' for gatehousefn", said)
        self.assertIn(OFF, said)
        self.assertIn("is refused by the platform with 401, except to /a/path. Callers: a-name (0123456789ab), principal 0123456789ab.", said)
        self.assertIn("is let through to the code of the door", said)
        self.assertIn("Nobody may call", said)

    def test_a_caller_is_never_named_by_an_id(self):
        by_id = ON.replace(PIPELINE, DEPLOY)
        self.refuse(rules(access=access(sign_in=[{"app": "gatehousefn", "asks": by_id, "why": "x"}])),
                    "name a caller by an id (access, signIn, gatehousefn). A caller is said as the check prints it: the name the resource "
                    "group gives its identity and twelve signs, or principal and twelve signs.")
        with self.assertRaises(SystemExit) as stopped:
            check.check_rules(rules(access=access(sign_in=[{"app": "gatehousefn", "asks": by_id, "why": "x"}])))
        self.assertNotIn(DEPLOY, str(stopped.exception))

    # The four states in which the block of the operator leaves the sign in on (infra/deploy.md, step 19).
    TURNED_ON = re.compile(
        r"a sign in with Microsoft Entra ID, in this tenant, for one application: a call without a token "
        r"(?:is refused by the platform with 401, except to /api/servicehook|is let through to the code of the door)\. "
        r"(?:Nobody may call|Callers: gatehouse-deploy \([0-9a-f]{12}\))\.")

    def test_the_rules_of_the_repository_say_a_state_the_block_of_the_operator_makes_with_a_reason_that_fits(self):
        """The rules follow what the operator did. Off, they say that the sign in is built and
        where. On, they say one of the four states his block makes, who is on the list by twelve
        signs, the day he turned it on and the step. So the pull request that follows his deploy
        changes the rules and no test."""
        held = check.load_rules(ROOT / "rules" / "data-rules.json")["access"]
        self.assertEqual(1, len(held["signIn"]))
        entry = held["signIn"][0]
        self.assertEqual("gatehousefn", entry["app"])
        for words in ("docs/data-control-design.md, decision 19", "or the check is red"):
            self.assertIn(words, entry["why"])
        if entry["asks"] == OFF:
            for words in ("is built and is not turned on", "infra/09-intake.bicep"):
                self.assertIn(words, entry["why"])
        else:
            self.assertIsNotNone(self.TURNED_ON.fullmatch(entry["asks"]), entry["asks"])
            self.assertIn("infra/deploy.md, step 19", entry["why"])
            self.assertRegex(entry["why"], r"\bon \d{1,2} [A-Z][a-z]+ 20\d\d\b", "the day the operator turned it on")
            self.assertNotIn("is not turned on", entry["why"])
            if "Nobody may call" in entry["asks"]:
                self.assertIn("part B", entry["why"], "nobody on the list is the state between two parts of the step, and the reason says so")
        # Every Function app the rules name anywhere has a line here.
        apps = {entry["app"] for entry in held["functions"]} | {entry["name"] for entry in held["runsAs"] if entry["type"].lower() == "microsoft.web/sites"}
        self.assertEqual(apps, {entry["app"] for entry in held["signIn"]})

    def test_what_the_rules_may_say_when_the_sign_in_is_on_is_what_the_check_can_say(self):
        for sentence in (ON, NOBODY_MAY, BY_THE_CODE):
            self.assertIsNotNone(self.TURNED_ON.fullmatch(sentence), sentence)
            self.assertIsNotNone(check.SIGN_IN_ASKS.fullmatch(sentence), sentence)
        for sentence in (OFF, ON.replace("gatehouse-deploy", "gatehouseid"), ON.replace(PIPELINE, PIPELINE + ", principal 0123456789ab"),
                         ON.replace("/api/servicehook", "/api/servicehook and /api/results"), ON + " "):
            self.assertIsNone(self.TURNED_ON.fullmatch(sentence), sentence)

    def test_the_comment_of_the_rules_says_this_part(self):
        comment = json.loads((ROOT / "rules" / "data-rules.json").read_text(encoding="utf-8"))["comment"]
        self.assertIn("what the door asks of a caller beside a key: a sign in, or none", comment)


class SignIn(unittest.TestCase):
    """The part of the check: the sentence of each Function app held against the rules."""

    def test_an_app_that_asks_for_no_sign_in_as_the_rules_say(self):
        azure, held = with_sign_in()
        code, said, _ = look(azure, held, sign_in_filled=False)
        self.assertEqual(0, code)
        self.assertEqual([f"  gatehousefn | asks of a caller: {OFF} | the rules say why: Decided on a day. | as the rules say"], asked(said))
        self.assertEqual((0, 0), counted(said)[1:])
        base = counted(look(azure, rules(access=access(sign_in=[{"app": "gatehousefn", "asks": ON, "why": "x"}]),
                                         keysAllowed=held["keysAllowed"]), sign_in_filled=False)[1])
        self.assertEqual((counted(said)[0] - 1, 1, 0), base, "the line is counted once, as the rules say or as one that differs")

    def test_an_app_that_asks_for_a_sign_in_as_the_rules_say(self):
        for properties, rule in ((turned_on(), ON), (turned_on(by_the_platform=False), BY_THE_CODE), (turned_on(callers=[check.NOBODY]), NOBODY_MAY)):
            azure, held = with_sign_in(properties, rule)
            code, said, _ = look(azure, held, sign_in_filled=False)
            self.assertEqual(0, code, said)
            self.assertEqual([f"  gatehousefn | asks of a caller: {rule} | the rules say why: Decided on a day. | as the rules say"], asked(said))

    def test_a_sign_in_that_somebody_turned_off_is_red(self):
        """The rules say that the door asks for a sign in, and the live app asks for none."""
        azure, held = with_sign_in(None, ON)
        code, said, _ = look(azure, held, sign_in_filled=False)
        self.assertEqual(1, code)
        self.assertEqual([f"  gatehousefn | asks of a caller: {OFF} | DIFFERS: the rules say: {ON}"], asked(said))
        self.assertEqual((1, 0), counted(said)[1:])

    def test_a_sign_in_that_somebody_turned_on_is_red_until_the_rules_say_it(self):
        azure, held = with_sign_in(turned_on(), OFF)
        code, said, _ = look(azure, held, sign_in_filled=False)
        self.assertEqual(1, code)
        self.assertEqual([f"  gatehousefn | asks of a caller: {ON} | DIFFERS: the rules say: {OFF}"], asked(said))

    def test_what_widens_the_door_is_red(self):
        for change, words in (
                ({"callers": [DEPLOY, OUTSIDE]}, f"Callers: {PIPELINE}, principal {mark(OUTSIDE)}."),
                ({"callers": []}, "Every identity of the tenant may call."),
                ({"globalValidation__excludedPaths": ["/api/servicehook", "/api/results"]}, "except to /api/results and /api/servicehook."),
                ({"by_the_platform": False}, "is let through to the code of the door."),
                ({ENTRA + ".validation.allowedAudiences": [DOORS, "api://another"]}, "for one application and 1 other audience(s):"),
                ({ENTRA + ".registration.openIdIssuer": "https://login.microsoftonline.com/common/v2.0"}, "with an issuer this check does not read"),
                ({"identityProviders__gitHub": {"registration": {"clientId": "x"}}}, "Also on: gitHub."),
                ({"platform__configFilePath": "/home/site/wwwroot/auth.json"}, "in a file inside the app"),
                ({POLICY + ".allowedPrincipals.groups": [TEAM]}, "and the members of 1 group(s)")):
            azure, held = with_sign_in(turned_on(**change), ON)
            code, said, _ = look(azure, held, sign_in_filled=False)
            self.assertEqual(1, code, change)
            lines = asked(said)
            self.assertEqual(1, len(lines))
            self.assertIn(words, lines[0])
            self.assertTrue(lines[0].endswith(f" | DIFFERS: the rules say: {ON}"), lines[0])

    def test_an_app_the_rules_do_not_name_is_red(self):
        azure, held = with_sign_in(None, None)
        code, said, _ = look(azure, held, sign_in_filled=False)
        self.assertEqual(1, code)
        self.assertEqual([f"  gatehousefn | asks of a caller: {OFF} | DIFFERS: the rules do not say what this app asks of a caller"], asked(said))

    def test_a_rule_for_an_app_that_is_not_there_is_red(self):
        azure, held = with_sign_in()
        held["access"]["signIn"].append({"app": "gone", "asks": ON, "why": "x"})
        code, said, _ = look(azure, held, sign_in_filled=False)
        self.assertEqual(1, code)
        self.assertEqual(
            [f"  gatehousefn | asks of a caller: {OFF} | the rules say why: Decided on a day. | as the rules say",
             f"  gone | asks of a caller: {ON} | DIFFERS: the rules name a Function app the resource group does not have"], asked(said))
        code, said, _ = look(FakeAzure(), rules(access=access(sign_in=[{"app": "gatehousefn", "asks": OFF, "why": "x"}])), sign_in_filled=False)
        self.assertEqual(1, code)
        self.assertEqual(["  note: the resource group holds no Function app.",
                          f"  gatehousefn | asks of a caller: {OFF} | DIFFERS: the rules name a Function app the resource group does not have"], asked(said))

    def test_each_app_has_its_line_in_the_order_of_its_name(self):
        azure, held = with_sign_in(turned_on(), ON)
        azure.resources.append(resource("Another", SITE))
        held["keysAllowed"].append(dict(KEYS_OF_THE_DOOR, name="Another"))
        held["access"]["signIn"].append({"app": "Another", "asks": OFF, "why": "It has no door."})
        code, said, _ = look(azure, held, sign_in_filled=False)
        self.assertEqual(0, code, said)
        self.assertEqual(
            [f"  Another | asks of a caller: {OFF} | the rules say why: It has no door. | as the rules say",
             f"  gatehousefn | asks of a caller: {ON} | the rules say why: Decided on a day. | as the rules say"], asked(said))

    def test_settings_that_cannot_be_read_are_not_read_and_the_app_is_not_also_said_to_be_missing(self):
        azure, held = with_sign_in(None, ON)
        azure.broken[SIGN_IN_URL.replace("NAME", "gatehousefn")] = "(AuthorizationFailed) The client has no access."
        code, said, _ = look(azure, held, sign_in_filled=False)
        self.assertEqual(1, code)
        self.assertEqual(["  gatehousefn | what it asks of a caller beside a key | NOT READ: (AuthorizationFailed) The client has no access."], asked(said))
        self.assertEqual((0, 1), counted(said)[1:])
        for answer, words in ((None, "settings of the built-in authentication that are not an object"),
                              (sign_in_settings(platform={"enabled": "true"}), "settings that say whether the authentication is on in a way this check does not read"),
                              (sign_in_settings(**turned_on(**{POLICY + ".allowedPrincipals.identities": DEPLOY})), "callers that are not a list of words")):
            azure, held = with_sign_in(None, ON)
            azure.sign_in["gatehousefn"] = answer
            code, said, _ = look(azure, held, sign_in_filled=False)
            self.assertEqual(1, code)
            self.assertEqual([f"  gatehousefn | what it asks of a caller beside a key | NOT READ: {words}"], asked(said))

    def test_the_tenant_is_asked_for_once_and_only_when_a_setting_names_an_issuer(self):
        azure, held = with_sign_in()
        look(azure, held, sign_in_filled=False)
        self.assertEqual([], [command for command in azure.asked if command[:2] == ["account", "show"]])

        azure, held = with_sign_in(turned_on(), ON)
        for name in ("b", "c"):
            azure.resources.append(resource(name, SITE))
            azure.sign_in[name] = sign_in_settings(**turned_on())
            held["keysAllowed"].append(dict(KEYS_OF_THE_DOOR, name=name))
            held["access"]["signIn"].append({"app": name, "asks": ON, "why": "x"})
        code, said, _ = look(azure, held, sign_in_filled=False)
        self.assertEqual(0, code, said)
        self.assertEqual([["account", "show", "--query", "tenantId"]], [command for command in azure.asked if command[:2] == ["account", "show"]])

    def test_a_tenant_that_cannot_be_read_leaves_the_line_not_read(self):
        azure, held = with_sign_in(turned_on(), ON)
        azure.broken[("account", "show")] = "(AuthorizationFailed) Please run az login."
        code, said, _ = look(azure, held, sign_in_filled=False)
        self.assertEqual(1, code)
        self.assertEqual(["  gatehousefn | what it asks of a caller beside a key | NOT READ: (AuthorizationFailed) Please run az login."], asked(said))
        for answer in (None, "", "the-tenant", {"tenantId": TENANT}, [TENANT], f"{TENANT} {TENANT}", 7):
            azure, held = with_sign_in(turned_on(), ON)
            azure.tenant = answer
            code, said, _ = look(azure, held, sign_in_filled=False)
            self.assertEqual(1, code, answer)
            self.assertEqual(["  gatehousefn | what it asks of a caller beside a key | NOT READ: the tenant of the subscription did not come as an id"],
                             asked(said), answer)
        # The tenant in capital letters, or with a space around it, is the same tenant.
        azure, held = with_sign_in(turned_on(), ON)
        azure.tenant = f" {TENANT.upper()}\n"
        self.assertEqual(0, look(azure, held, sign_in_filled=False)[0])

    def test_the_issuer_of_another_tenant_is_red(self):
        azure, held = with_sign_in(turned_on(), ON)
        azure.tenant = OUTSIDE
        code, said, _ = look(azure, held, sign_in_filled=False)
        self.assertEqual(1, code)
        self.assertEqual([f"  gatehousefn | asks of a caller: {ON.replace('in this tenant', f'in another tenant ({mark(TENANT)})')}"
                          f" | DIFFERS: the rules say: {ON}"], asked(said))

    def test_the_settings_are_read_once_with_a_get_and_their_secrets_are_never_asked_for(self):
        """Azure gives the secrets of the older settings only to a POST on .../authsettings/list. The check never sends one."""
        azure, held = with_sign_in(turned_on(), ON)
        look(azure, held, sign_in_filled=False)
        self.assertEqual([["rest", "--method", "get", "--url", SIGN_IN_URL.replace("NAME", "gatehousefn")]], reads_of_the_sign_in(azure))
        self.assertEqual(SIGN_IN_URL.replace("NAME", "{name}").replace("gatehousedev", "{group}").replace("{subscriptionId}", "{{subscriptionId}}"),
                         check.AUTH_SETTINGS_OF)
        for command in azure.asked:
            self.assertNotIn("post", [str(word).lower() for word in command])
            self.assertFalse(any(str(word).rstrip("/").split("?")[0].endswith("/list") for word in command), command)
        source = (ROOT / "ops" / "run_data_check.py").read_text(encoding="utf-8")
        self.assertNotIn("authsettings/list", source)
        self.assertNotIn("authsettingsV2/list", source)
        self.assertEqual(1, source.count("config/authsettingsV2"))

    def test_the_door_of_the_pipeline_and_the_check_read_the_same_settings(self):
        """ops/door_sign_in.py reads these settings to know whether to ask for a token. The check reads the same resource."""
        sys.path.insert(0, str(ROOT / "ops"))
        import door_sign_in
        self.assertEqual(door_sign_in.AUTH_SETTINGS, check.AUTH_SETTINGS_OF)
        for properties, application in ((turned_on(), DOORS), (turned_on(by_the_platform=False), DOORS), ({"platform": {"enabled": False}}, None)):
            self.assertEqual(application, door_sign_in.application_of(sign_in_settings(**properties)))
            self.assertEqual(application is None, sentence(properties) == OFF)

    def test_a_name_that_cannot_stand_in_a_url_is_not_read(self):
        azure, held = with_sign_in(None, None, app="fn/../../other?x=")
        code, said, _ = look(azure, held, sign_in_filled=False)
        self.assertEqual(1, code)
        self.assertEqual(["  fn/../../other?x= | what it asks of a caller beside a key | NOT READ: the name of the Function app is not one this check puts in a url"],
                         asked(said))
        self.assertEqual([], reads_of_the_sign_in(azure))

    def test_no_id_is_said(self):
        for properties, rule in ((turned_on(callers=[DEPLOY, OUTSIDE, TEAM]), ON), (turned_on(), ON), (None, OFF),
                                 (turned_on(**{ENTRA + ".registration.openIdIssuer": f"https://login.microsoftonline.com/{OUTSIDE}/v2.0"}), ON)):
            azure, held = with_sign_in(properties, rule)
            _, said, _ = look(azure, held, sign_in_filled=False)
            text = "\n".join(said).lower()
            for held_id in IDS:
                self.assertNotIn(held_id.lower(), text)

    def test_the_part_stands_after_what_starts_a_function_and_says_what_it_does_not_read(self):
        azure, held = with_sign_in()
        _, said, _ = look(azure, held, sign_in_filled=False)
        heads = [text for text in said if not text.startswith("  ")]
        self.assertEqual("WHAT STARTS A FUNCTION", heads[-3][:22])
        self.assertEqual(ASKS + ": a sign in, read from the settings of its built-in authentication.", heads[-2])
        self.assertTrue(heads[-1].startswith("DATA CHECK: "))
        self.assertEqual([check.SIGN_IN_NOT_READ_HERE, check.NOT_READ_HERE], said[-3:-1])
        self.assertEqual(1, said.count(check.SIGN_IN_NOT_READ_HERE))
        for words in ("without their secrets", "does not read the settings of the app itself", "a further claim a token is held to",
                      "what the code of a door does with a call the platform lets through"):
            self.assertIn(words, check.SIGN_IN_NOT_READ_HERE)

    def test_a_look_of_another_part_fills_in_what_an_app_of_the_fake_asks(self):
        """So that a test of another part, which adds a Function app, is not red for this one."""
        azure = FakeAzure()
        azure.resources.append(resource("gatehousefn", SITE))
        held = rules(keysAllowed=rules()["keysAllowed"] + [dict(KEYS_OF_THE_DOOR, name="gatehousefn")])
        self.assertEqual(0, look(azure, held)[0])
        self.assertEqual(1, look(azure, held, sign_in_filled=False)[0])
        self.assertEqual([], held["access"]["signIn"], "the rules a test gave are not changed")


if __name__ == "__main__":
    unittest.main()

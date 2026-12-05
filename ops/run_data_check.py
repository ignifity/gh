"""Holds the live resources of the prototype against the data rules of the organization, for
the data check workflow (.github/workflows/data-check.yml).

The rules are the file rules/data-rules.json, changed by pull request (essential outcome 3A;
docs/data-control-design.md): the regions information may be in, the model deployments that
may process outside them, each with its reason, and how many days each store keeps what it
holds. The request is the file ops/data-check.json:

    {"reason": "..."}

The pipeline also runs the check once a day by itself, with --daily in place of the request
file: then the reason says that the schedule started it.

The check reads with the Azure CLI, as the identity of the pipeline, and changes nothing:

* every resource of the resource group, with its type and its region;
* every model deployment of each AI account, with its model and its deployment type;
* the retention setting of each store the rules name, and for the logs the time every table
  of the log workspace keeps a line;
* for each resource, whether a key, a password, a secret or no sign in at all opens it beside
  an identity with a role;
* for each resource, from where it takes calls: from nowhere, from the addresses and networks
  its own rules name, from any address of Azure, or from any address;
* every role assignment at, above and below the resource group, and every role the Cosmos
  account itself gives on its data: who holds which role on what;
* what each role the Cosmos account defines itself allows, action by action;
* for each app, a Function app or a Container App, the identity it signs in as: two apps
  that share one identity share every role of it;
* for each Function of a Function app, what starts it: a call, with its verbs, its route and
  the key Azure asks that call for, or a clock, with its schedule;
* for each Function app, what it asks of a caller beside a key: a sign in, or none, from the
  settings of its built-in authentication, read without their secrets.

It prints the map and says, line by line, whether the live value is what the rules say.

The job is red when a resource is in a region the rules do not allow; when a resource has no
region and the rules do not name it; when a model deployment may process outside the
allowed regions and the rules do not accept it by name; when a deployment type is one this
check does not know; when a retention setting differs from the rules; when a table of the log
workspace keeps a line another time than the rule of the logs and the rules do not accept that
for the table by name; when a key, a password,
a secret or no sign in at all opens a resource and the rules do not accept that way into that
resource by name, or the resource is of a kind this check does not know how to ask; when a
resource takes calls from further away than the rules accept for it by name; when
somebody holds a role the rules do not name, or the rules name a role nobody holds; when a
role the Cosmos account defines itself allows more or less than the rules say; when an app
signs in as an identity the rules do not name for it, or the rules name an identity an app
does not hold; when a Function app holds a Function the rules do not name, a door asks its
caller for another key than the rules say, a Function is bound to something beside what starts
it or is turned off, or the rules name a Function the app does not have; when a Function app
asks a caller for something else than the rules say, or the rules do not say what it asks;
and when something the rules name could not be read. An unknown is never taken as fine.

Who holds a role is said without an id of a person. A managed identity of the resource group
is said by its name, the identity of a resource as "identity of" that resource, and anybody
else by a kind and twelve signs that stand for the object id and cannot be turned back into
it. The rules name people the same way. No object id, no sign in name and no subscription id
is printed. The Cosmos account gives a data role to an id and says nothing of what the id is,
so its part takes the kind from the role assignments of Azure: one person has one name in
both parts.

The evidence account is not read here: it is in a resource group of its own, where the
pipeline has no role, on purpose. Its two retention settings and what opens it are printed
with the command the operator reads them with, and are not a failure.

Nothing here is a secret: names, types, regions, numbers of days and settings. The check asks
each resource for the settings it names and for nothing else, so no key comes back to it, and
it tries no key. The rules a resource has for addresses and networks do come back, because
they are what is counted. The check prints how many there are and never one of them.
"""
import hashlib
import ipaddress
import json
import re
import subprocess
import sys
from pathlib import Path

# The stores the rules must name, each once. The check knows how to read the first five.
STORES = ("runs", "timeline", "deliveryIds", "messages", "logs", "evidenceWriteOnce", "evidenceSoftDelete")

# The Bicep files read these days from the rules and deploy them as they are, so a number Azure
# does not take is refused here, before any deploy. A log workspace on the pay as you go plan
# keeps a line 30 to 730 days (Microsoft Learn, Azure Monitor service limits, and Manage data
# retention in a Log Analytics workspace, read 11 November 2026). A write once time is at least
# one day, and soft delete is 1 to 365 days: the bounds the evidence template held itself until
# it read the rules. The other stores take 0, which means kept until a person deletes it.
DEPLOYABLE = {"logs": (30, 730), "evidenceWriteOnce": (1, None), "evidenceSoftDelete": (1, 365)}

# The names Gatehouse gives its own database and containers (HubSettings.cs, IntakeSettings.cs).
COSMOS_DATABASE = "gatehouse"
CONTAINERS = {"runs": "runs", "timeline": "traceability", "deliveryIds": "deliveries"}

COSMOS = "Microsoft.DocumentDB/databaseAccounts"
SERVICE_BUS = "Microsoft.ServiceBus/namespaces"
WORKSPACE = "Microsoft.OperationalInsights/workspaces"
AI_ACCOUNT = "Microsoft.CognitiveServices/accounts"

# Deployment types by their SKU code, and where each processes a prompt (Microsoft Learn,
# "Deployment types for Microsoft Foundry Models", read 11 November 2026).
IN_THE_GEOGRAPHY = ("Standard", "ProvisionedManaged")
MAY_LEAVE = {
    "GlobalStandard": "any Azure region",
    "GlobalProvisionedManaged": "any Azure region",
    "GlobalBatch": "any Azure region",
    "DataZoneStandard": "anywhere in the data zone of the account",
    "DataZoneProvisionedManaged": "anywhere in the data zone of the account",
    "DataZoneBatch": "anywhere in the data zone of the account",
    "DeveloperTier": "any Azure region",
}

# Every table of a log workspace, asked of Azure Resource Manager itself (Tables, List By
# Workspace). The default of the workspace is not the whole truth about the logs: a table can
# have a time of its own, and some have one from the start. The tables of Application Insights
# keep a line 90 days whatever the default says, and so do Usage and AzureActivity (Microsoft
# Learn, "Manage data retention in a Log Analytics workspace", read 12 November 2026). A table
# has two numbers: the days a line can be asked for at once, and the days it is kept in all,
# which is the first plus a cheaper time after it. The rule is about the second.
LOG_TABLES = ("/subscriptions/{{subscriptionId}}/resourceGroups/{group}/providers/Microsoft.OperationalInsights/"
              "workspaces/{workspace}/tables?api-version=2022-10-01")
# So many names of tables stand in one line. The rest are counted.
TABLES_NAMED = 12
# A workspace set to 30 days may keep a line 31 days. It keeps exactly 30 when this setting of
# its features is true (the same page). No other number of days has that one day more.
THIRTY, AT_ONCE = 30, "immediatePurgeDataOn30Days"

# What the pipeline does not read, and how the operator does. The evidence account sits in
# its own resource group (infra/14-evidence.bicep).
OPERATOR_READS = {
    "evidenceWriteOnce": (
        "az storage container immutability-policy show -g {group} --account-name {account} -c evidence "
        "--query \"{{state:state, days:immutabilityPeriodSinceCreationInDays}}\""),
    "evidenceSoftDelete": (
        "az storage account blob-service-properties show -g {group} -n {account} "
        "--query \"{{blobs:deleteRetentionPolicy.days, containers:containerDeleteRetentionPolicy.days}}\""),
}

# Role assignments and role definitions, asked of Azure Resource Manager itself. Without a
# filter the answer holds what applies at the scope, above it and below it (Microsoft Learn,
# "List Azure role assignments using the REST API", read 11 November 2026). The Azure CLI puts
# the subscription in place of the token, so this script never holds its id.
ROLE_ASSIGNMENTS = ("/subscriptions/{{subscriptionId}}/resourceGroups/{group}/providers/Microsoft.Authorization/"
                    "roleAssignments?api-version=2022-04-01")
ROLE_DEFINITIONS = ("/subscriptions/{{subscriptionId}}/resourceGroups/{group}/providers/Microsoft.Authorization/"
                    "roleDefinitions?api-version=2022-04-01")
# The two data roles every Cosmos account has (Microsoft Learn, "Azure Cosmos DB for NoSQL
# data plane security reference", read 11 November 2026).
COSMOS_BUILT_IN = {
    "00000000-0000-0000-0000-000000000001": "Cosmos DB Built-in Data Reader",
    "00000000-0000-0000-0000-000000000002": "Cosmos DB Built-in Data Contributor",
}
KINDS = {"user": "user", "group": "group", "serviceprincipal": "application"}
# What else than an identity with a role can open a resource, kind by kind. Each way has the
# name the rules use for it, the setting under the properties of the resource, and the value
# that shuts it. The names of the settings are the ones Azure Resource Manager gives and the
# Bicep files set. Only the exact value that shuts a way counts as shut: a setting that is not
# set, or holds another value, is taken as open, whatever the default of Azure is.
#
# A storage account has a second way, which is no key at all. With allowBlobPublicAccess false
# no container of the account can be public, whatever the container says; with true a person
# with the permission can set a container to be read by a request that does not sign in
# (Microsoft Learn, "Configure anonymous read access for containers and blobs", read
# 11 November 2026). So that way has words of its own, shut and open.
NO_SIGN_IN = "a read without a sign in"
OPENED_BY = {
    "microsoft.documentdb/databaseaccounts": (("a key", "disableLocalAuth", True),),
    "microsoft.servicebus/namespaces": (("a key", "disableLocalAuth", True),),
    "microsoft.eventgrid/topics": (("a key", "disableLocalAuth", True),),
    "microsoft.appconfiguration/configurationstores": (("a key", "disableLocalAuth", True),),
    "microsoft.cognitiveservices/accounts": (("a key", "disableLocalAuth", True),),
    "microsoft.storage/storageaccounts": (
        ("a shared key", "allowSharedKeyAccess", False),
        (NO_SIGN_IN, "allowBlobPublicAccess", False,
         "no container can be read without a sign in", "a container can be set to be read without a sign in")),
    "microsoft.containerregistry/registries": (("an admin password", "adminUserEnabled", False),),
    "microsoft.insights/components": (("an instrumentation key alone", "DisableLocalAuth", True),),
    "microsoft.operationalinsights/workspaces": (("a shared key", "features.disableLocalAuth", True),),
    "microsoft.keyvault/vaults": (("an access policy", "enableRbacAuthorization", True),),
    "microsoft.dbforpostgresql/flexibleservers": (("a password", "authConfig.passwordAuth", "Disabled"),),
}
# Three kinds say it in their own way. An environment of Container Apps sends the logs of its
# apps to a destination that is log-analytics, azure-monitor or none, and holds the shared key
# of a workspace only for the first (Microsoft Learn, "Log storage and monitoring options in
# Azure Container Apps", read 11 November 2026). A container app holds secrets or holds none.
# The check counts the entries of configuration.secrets and prints no name. The value of a
# secret needs an action of its own, listSecrets, which this check never calls (Microsoft Learn,
# "Manage secrets in Azure Container Apps", read 11 November 2026). A Function app has function
# keys and a master key by design (Microsoft Learn, "Work with access keys in Azure Functions",
# read 11 November 2026), so nothing is asked of it.
ENVIRONMENT = "microsoft.app/managedenvironments"
CONTAINER_APP = "microsoft.app/containerapps"
FUNCTION_APP = "microsoft.web/sites"
LOG_KEY = "the shared key of a log workspace"
SECRET = "a secret"
ACCESS_KEYS = "its access keys"
ASKED_IN_ITS_OWN_WAY = {
    ENVIRONMENT: ("appLogsConfiguration.destination",),
    CONTAINER_APP: ("configuration.secrets",),
}
SHUT, OPEN, NOT_KNOWN = "shut", "open", "not known"
# Kinds that have nothing of their own to open: an identity, a plan, a list of who is told, and
# the project of an AI account, which is opened through its account.
NOTHING_TO_OPEN = (
    "microsoft.managedidentity/userassignedidentities", "microsoft.insights/actiongroups", "microsoft.web/serverfarms",
    "microsoft.cognitiveservices/accounts/projects")
# What the keys part does not read, said at its end.
KEYS_NOT_READ_HERE = (
    "  note: this part reads the settings and tries no key. It does not read the app settings of a Function app or the "
    "environment variables of a container app, where a secret could stand in plain words, a token of the registry, "
    "or a firewall rule.")

# The oldest TLS a caller may use. The rule of the organization names one version, and no
# resource may take an older one. The rule itself cannot be older than 1.2: Microsoft Learn
# says with RFC 8996 that TLS 1.0 and 1.1 must not be used ("Transport Layer Security (TLS) in
# Azure Database for PostgreSQL", read 12 November 2026).
TLS_RULES = ("1.2", "1.3")
# Four kinds say it in a setting under their properties. The names are the ones the Bicep
# files set (tests/process/test_tls_templates.py), and the what-if of 12 November 2026 showed
# the one of the topic on the live resource, with the value 1.0.
OLDEST_TLS = {
    "microsoft.documentdb/databaseaccounts": "minimalTlsVersion",
    "microsoft.eventgrid/topics": "minimumTlsVersionAllowed",
    "microsoft.servicebus/namespaces": "minimumTlsVersion",
    "microsoft.storage/storageaccounts": "minimumTlsVersion",
}
# A Function app says it in its configuration, which is a resource below the app, config/web:
# minTlsVersion for the app and scmMinTlsVersion for its deployment site (Microsoft Learn,
# "Manage minimum TLS versions for Azure App Service, Azure Functions, and Logic Apps
# (Standard)", read 12 November 2026, which changes both at that place). The app itself says
# whether it answers over https only. The first run of this part, on 12 November 2026, asked
# the Azure CLI command for a Function app the same page gives, and all three came back not
# set for an app on the Flex Consumption plan. So the check asks Azure Resource Manager
# itself, for two settings of the configuration and no more.
SITE_CONFIG = ("/subscriptions/{{subscriptionId}}/resourceGroups/{group}/providers/Microsoft.Web/sites/"
               "{name}/config/web?api-version=2024-04-01")
SITE_NAME = re.compile(r"^[A-Za-z0-9][A-Za-z0-9-]*$")
# A PostgreSQL flexible server says it in two server parameters:
# require_secure_transport, which is on unless somebody turned it off, and
# ssl_min_protocol_version. The service itself denies TLS 1.0 and 1.1 (Microsoft Learn,
# "Transport Layer Security (TLS) in Azure Database for PostgreSQL", read 12 November 2026).
POSTGRES = "microsoft.dbforpostgresql/flexibleservers"
POSTGRES_NEEDS_TLS, POSTGRES_OLDEST_TLS = "require_secure_transport", "ssl_min_protocol_version"
# The words Azure writes a version of TLS with, in small letters. "Tls" alone is TLS 1.0 in the
# setting of a Cosmos account.
TLS_WORDS = {
    "1.0": (1, 0), "1.1": (1, 1), "1.2": (1, 2), "1.3": (1, 3),
    "tls1_0": (1, 0), "tls1_1": (1, 1), "tls1_2": (1, 2), "tls1_3": (1, 3),
    "tls": (1, 0), "tls11": (1, 1), "tls12": (1, 2), "tls13": (1, 3),
    "tlsv1": (1, 0), "tlsv1.1": (1, 1), "tlsv1.2": (1, 2), "tlsv1.3": (1, 3),
}
TLS_NOT_READ_HERE = (
    "  note: this part reads the setting of a resource and makes no call to it. From where a resource takes calls "
    "is the part after this one.")

# From where a resource takes calls. Access to every resource of the prototype is by sign in
# and role, which the parts above and below read. This part reads the other half: which
# network a call may come from. It knows four answers, from the narrowest to the widest, and
# the rules accept one of the last three for one resource, by its name and its kind, with a
# reason. A resource that takes no call from outside needs no rule.
NAMED_ADDRESSES = "calls from the addresses and networks its own rules name"
ANY_OF_AZURE = "calls from any address of Azure"
ANY_ADDRESS = "calls from any address"
NETWORK_WAYS = (NAMED_ADDRESSES, ANY_OF_AZURE, ANY_ADDRESS)
# What this part says of a resource rests on what was read on Microsoft Learn, and on nothing
# else. Where nothing was read, the resource is taken as open to any address, whatever its
# setting says, so the check never says that a resource is shut when it is not.
#
# A storage account and a Cosmos account take no call from the internet when
# publicNetworkAccess is Disabled: only a private endpoint reaches them. For the Cosmos
# account the flag "takes precedence over any IP or virtual network rule". With the flag not
# Disabled, a storage account takes calls from all networks unless the default action of its
# network rules is Deny, and "network rules have no effect unless" it is. A Cosmos account
# with a rule for addresses blocks "all requests from machines outside the allowed list", and
# the address 0.0.0.0 in that list stands for every address of Azure, "including requests from
# the subscriptions of other customers" (Microsoft Learn, "Set the default public network
# access rule for an Azure Storage account", "Configure Azure Private Link for an Azure Cosmos
# DB account" and "Configure IP firewall for Azure Cosmos DB", read 12 November 2026). Services
# of Microsoft that a storage account trusts may still pass when the flag is Disabled
# ("Guidelines and limitations for the Azure Storage firewall", same day): that is not read.
STORAGE = "microsoft.storage/storageaccounts"
COSMOS_ACCOUNT = "microsoft.documentdb/databaseaccounts"
ALL_OF_AZURE = "0.0.0.0"
# A PostgreSQL flexible server with public access takes a connection only from an address a
# firewall rule names. A rule from 0.0.0.0 to 0.0.0.0 "configures the firewall to allow
# connections from IP addresses allocated to any Azure service or asset, including connections
# from the subscriptions of other customers", and a rule from 0.0.0.0 to 255.255.255.255 is
# every public address (Microsoft Learn, "Add firewall rules in Azure Database for PostgreSQL
# flexible server", read 12 November 2026). The rules are a list below the server, which the
# check reads from Azure Resource Manager itself, with the version of the Bicep file.
FIREWALL_RULES = ("/subscriptions/{{subscriptionId}}/resourceGroups/{group}/providers/Microsoft.DBforPostgreSQL/"
                  "flexibleServers/{name}/firewallRules?api-version=2024-08-01")
EVERY_ADDRESS = ("0.0.0.0", "255.255.255.255")
# A container app takes calls only through its ingress, and an app without one, such as a
# worker that takes its work from a queue, receives no inbound traffic (Microsoft Learn,
# "Networking in an Azure Container Apps environment" and "Ingress in Azure Container Apps",
# read 12 November 2026). With an ingress the app is taken as open: who reaches it then rests
# on the environment and on routes this check does not read.
# These kinds say in one flag whether the public network reaches them. The name of the flag
# is the one the Bicep files set, and for the environment of Container Apps the one the page
# on its networking names. What Disabled shuts for each of them was not read yet, so the
# flag is printed as it is and the resource is taken as open.
FLAG_ALONE = (
    "microsoft.keyvault/vaults", "microsoft.appconfiguration/configurationstores", "microsoft.eventgrid/topics",
    "microsoft.containerregistry/registries", "microsoft.cognitiveservices/accounts", ENVIRONMENT)
NETWORK_NOT_READ_HERE = (
    "  note: this part reads settings and makes no call. It does not read a private endpoint, the restrictions by "
    "address of a Function app, the network rules of a Service Bus namespace, or which services of Microsoft a "
    "resource trusts. It counts the rules a resource has for addresses and networks and prints none of them.")

ACCESS = ("roles", "cosmosDataRoles")
CUSTOM_ROLES = "cosmosCustomRoles"
# Which identity an app signs in as. A role says what an identity may do. This part says who
# is that identity: two apps that share one identity share every role of it, whatever the
# list of roles looks like. The kinds this check asks: a Function app and a Container App.
RUNS_AS = "runsAs"
RUNS_CODE = (FUNCTION_APP, CONTAINER_APP)
ITS_OWN = "identity of {name}"
IDENTITY_OF_AN_APP = "{kind:identity.type, userAssigned:identity.userAssignedIdentities}"
USER_ASSIGNED = re.compile(
    r"^/subscriptions/[^/]+/resourcegroups/([^/]+)/providers/microsoft\.managedidentity/userassignedidentities/([^/]+)$",
    re.IGNORECASE)
# What starts each Function of a Function app. A role says who may do what inside Azure. This
# part says how the code of the door is reached from outside: by a call, and whether Azure asks
# that call for a key, or by a clock. Azure Resource Manager lists the Functions of an app with
# their bindings (Microsoft Learn, Web Apps, List Functions, read 13 November 2026). For a door
# the authorization level says which key is asked for: none, a key of the function or of the
# app, or the master key (Microsoft Learn, Azure Functions HTTP trigger, Authorization level,
# read 13 November 2026). The rules say it as the sentence this check forms from the binding,
# so the two are held together word for word.
FUNCTIONS = "functions"
FUNCTIONS_OF = ("/subscriptions/{{subscriptionId}}/resourceGroups/{group}/providers/Microsoft.Web/sites/"
                "{name}/functions?api-version=2024-04-01")
KEY_ASKED = {
    "function": "and Azure asks for a key",
    "anonymous": "and Azure asks for no key",
    "admin": "and Azure asks for the master key",
}
STARTED_BY = re.compile(
    r"^(?:a call: (?:any verb|[A-Z]+(?: or [A-Z]+)*) \S.*, (?:" + "|".join(KEY_ASKED.values()) + r")|a clock: \S.*)$")
STARTED_BY_FORMS = ("a call: POST a/route, and Azure asks for a key; a call: POST a/route, and Azure asks for no key; "
                    "a call: GET a/route, and Azure asks for the master key; a clock: 0 30 9 * * *")
# What a Function app asks of a caller beside a key: a sign in. The built-in authentication of
# an app can hold a token against a tenant, an application and a list of callers before any
# code of the app runs, and refuse a call that has none (Microsoft Learn, Configure your App
# Service or Azure Functions app to use Microsoft Entra sign-in, read 14 November 2026). Its
# settings are one resource of the app, read here without its secrets. The check forms one
# sentence from them, and the rules say that sentence for the app, with a reason: the two are
# held together word for word, as with what starts a Function. The rules can only say a state
# that somebody decided: off, or on for one application of this tenant with the callers named.
# A state nobody would decide, such as every identity of the tenant or a second provider, is
# said as it is, and no rule can name it (docs/data-control-design.md, decision 19).
SIGN_IN = "signIn"
AUTH_SETTINGS_OF = ("/subscriptions/{{subscriptionId}}/resourceGroups/{group}/providers/Microsoft.Web/sites/"
                    "{name}/config/authsettingsV2?api-version=2024-04-01")
ENTRA = "azureActiveDirectory"
# The id that no identity has. The template of the Intake puts it on the list of callers when
# a sign in is asked for and no caller is named, because an empty list lets the tenant in.
NOBODY = "00000000-0000-0000-0000-000000000000"
NO_SIGN_IN_ASKED = "no sign in: the built-in authentication of the app is off"
PROVIDER = re.compile(r"^[A-Za-z]{1,40}$")
SIGN_IN_NOT_READ_HERE = ("  note: this check reads what the platform asks of a caller, from the settings of the built-in authentication "
                         "as Azure Resource Manager gives them, without their secrets. It does not read the settings of the app itself, "
                         "a further claim a token is held to, or what the code of a door does with a call the platform lets through.")
ISSUER = re.compile(r"^https://(?:login\.microsoftonline\.com|sts\.windows\.net)/([0-9a-fA-F]{8}-(?:[0-9a-fA-F]{4}-){3}[0-9a-fA-F]{12})(?:/v2\.0)?/?$")
A_PATH = r"/[A-Za-z0-9/_*{}:-]+"
# A caller as this check says one: the twelve signs that stand for its object id, after the
# word principal, or after the name the resource group gives the identity. Nothing else, so
# that no rule can say a group, or an application a call must come through, in the place of a
# caller. The door writes the same twelve signs on the timeline for who signed in
# (src/Gatehouse.Intake/DoorSignIn.cs), so a line of the timeline leads to a name in the rules.
A_CALLER = r"(?:principal [0-9a-f]{12}|(?:identity of )?[A-Za-z0-9][A-Za-z0-9._-]* \([0-9a-f]{12}\))"
# Held with fullmatch: a sentence with a line break after it is not the sentence.
SIGN_IN_ASKS = re.compile(
    r"(?:" + re.escape(NO_SIGN_IN_ASKED) + r"|a sign in with Microsoft Entra ID, in this tenant, for one application: a call without a token "
    r"(?:is refused by the platform with 401, except to " + A_PATH + r"(?: and " + A_PATH + r")*"
    r"|is refused by the platform with 401, with no path outside|is let through to the code of the door)\. "
    r"(?:Callers: " + A_CALLER + r"(?:, " + A_CALLER + r")*|Nobody may call)\.)")
SIGN_IN_FORMS = (NO_SIGN_IN_ASKED + "; a sign in with Microsoft Entra ID, in this tenant, for one application: a call without a token "
                 "is refused by the platform with 401, except to /a/path. Callers: a-name (0123456789ab), principal 0123456789ab.; "
                 "the same with: is refused by the platform with 401, with no path outside; the same with: is let through to the code "
                 "of the door; the same with: Nobody may call.")
NOT_READ_HERE = ("  note: this check does not read who is in a group, a role that waits to be activated, a deny assignment, "
                 "the administrators the PostgreSQL server names itself, who may open the board or the repository, "
                 "or who holds a key of a door.")

DAILY = ("The daily check, started by the schedule of the pipeline. Nobody asked for it by pull request: it holds the "
         "live resources against the rules as they are on main today.")
KIND_NOT_KNOWN = ("  note: the role assignments of Azure were not read, and they are what says whether a holder is "
                  "a user, a group or an application. So a holder that is not an identity of the resource group is "
                  "said here as a principal.")

REGION = re.compile(r"^[a-z0-9]+$")
AN_ID = re.compile(r"[0-9a-fA-F]{8}-(?:[0-9a-fA-F]{4}-){3}[0-9a-fA-F]{12}")
SUBSCRIPTION = re.compile(r"^/subscriptions/[^/]+", re.IGNORECASE)
DURATION = re.compile(r"^P(?:(\d+)D)?(?:T(?:(\d+)H)?(?:(\d+)M)?(?:(\d+(?:\.\d+)?)S)?)?$")
DAY = 86400
# Service Bus says "never" with the longest time it can hold, about 29,000 years.
FOREVER_DAYS = 10_000_000


class CannotRead(Exception):
    """A read that gave no answer. The line it belongs to is said as not read."""


def stop(message):
    raise SystemExit(message)


def load_request(path):
    return check_request(json.loads(Path(path).read_text(encoding="utf-8")))


def check_request(held):
    if not isinstance(held, dict):
        stop("ops/data-check.json must be an object.")
    reason = held.get("reason")
    if not isinstance(reason, str) or not reason.strip():
        stop("ops/data-check.json must give a reason: why the check is asked for.")
    unknown = sorted(set(held) - {"reason"})
    if unknown:
        stop(f"ops/data-check.json holds what the check does not know: {', '.join(unknown)}.")
    return {"reason": reason.strip()}


def load_rules(path):
    return check_rules(json.loads(Path(path).read_text(encoding="utf-8")))


def check_rules(held):
    """The rules as the check uses them. A rule that is missing or unclear stops the check:
    nothing is filled in for the organization."""
    if not isinstance(held, dict):
        stop("The data rules must be an object.")
    unknown = sorted(set(held) - {"comment", "allowedRegions", "withoutRegion", "processingOutside", "retentionDays", "logTablesKeptLonger",
                                  "keysAllowed", "oldestTls", "networkAllowed", "access"})
    if unknown:
        stop(f"The data rules hold what the check does not know: {', '.join(unknown)}.")

    regions = held.get("allowedRegions")
    if not isinstance(regions, list) or not regions:
        stop("The data rules must name at least one allowed region.")
    for region in regions:
        if not isinstance(region, str) or not REGION.match(region):
            stop(f"An allowed region must be written as Azure names it, in small letters with no space, like canadacentral: {region!r}.")
    if len(set(regions)) != len(regions):
        stop("The data rules name an allowed region twice.")

    without = []
    for entry in _entries(held, "withoutRegion", ("name", "type", "why")):
        without.append({"name": entry["name"], "type": entry["type"], "why": entry["why"]})
    if len({(entry["name"], entry["type"].lower()) for entry in without}) != len(without):
        stop("The data rules name a resource without a region twice.")

    outside = []
    for entry in _entries(held, "processingOutside", ("account", "deployment", "why")):
        outside.append({"account": entry["account"], "deployment": entry["deployment"], "why": entry["why"]})
    if len({(entry["account"], entry["deployment"]) for entry in outside}) != len(outside):
        stop("The data rules accept a model deployment twice.")

    days = held.get("retentionDays")
    if not isinstance(days, dict):
        stop("The data rules must say how many days each store keeps what it holds (retentionDays).")
    missing = [store for store in STORES if store not in days]
    if missing:
        stop(f"The data rules must say how long each store keeps what it holds. Missing: {', '.join(missing)}.")
    unknown = sorted(set(days) - set(STORES))
    if unknown:
        stop(f"The data rules name a store the check does not know: {', '.join(unknown)}.")
    for store in STORES:
        value = days[store]
        if isinstance(value, bool) or not isinstance(value, int) or value < 0:
            stop(f"The days of {store} must be a whole number, 0 or more: {value!r}.")
        least, most = DEPLOYABLE.get(store, (0, None))
        if value < least or (most is not None and value > most):
            stop(f"The days of {store} must be {least} or more" + (f" and {most} or fewer" if most is not None else "")
                 + f": {value!r}. The templates deploy this number as it is (infra), and Azure takes no other.")

    longer = _log_tables(held, days["logs"])

    keys = []
    for entry in _entries(held, "keysAllowed", ("name", "type", "what", "why")):
        keys.append({"name": entry["name"], "type": entry["type"], "what": entry["what"], "why": entry["why"]})
    if len({(entry["name"], entry["type"].lower(), entry["what"]) for entry in keys}) != len(keys):
        stop("The data rules accept the same way into a resource twice (keysAllowed).")
    for entry in keys:
        known = known_ways(entry["type"])
        if entry["what"] not in known:
            stop(f"The data rules accept a way the check does not know for that type (keysAllowed): {entry['what']!r} for "
                 f"{entry['type']}. It knows: {', '.join(known) if known else 'none'}.")

    network = []
    for entry in _entries(held, "networkAllowed", ("name", "type", "what", "why")):
        network.append({"name": entry["name"], "type": entry["type"], "what": entry["what"], "why": entry["why"]})
    if len({(entry["name"], entry["type"].lower()) for entry in network}) != len(network):
        stop("The data rules say twice from where one resource may take calls (networkAllowed).")
    for entry in network:
        if entry["what"] not in NETWORK_WAYS:
            stop(f"The data rules accept calls the check does not know (networkAllowed): {entry['what']!r} for {entry['name']}. "
                 f"It knows: {'; '.join(NETWORK_WAYS)}.")

    oldest = held.get("oldestTls")
    if oldest not in TLS_RULES:
        stop(f"The data rules must say the oldest TLS a caller may use (oldestTls): {' or '.join(TLS_RULES)}, as a word. "
             f"TLS 1.0 and 1.1 are not to be used: {oldest!r}.")

    access = held.get("access")
    if not isinstance(access, dict) or sorted(access) != sorted(ACCESS + (CUSTOM_ROLES, RUNS_AS, FUNCTIONS, SIGN_IN)):
        stop("The data rules must say who may hold which role (access), which identity each app signs in as, what "
             "starts each Function of a Function app and what such an app asks of a caller beside a key, in six lists and nothing else: "
             f"{', '.join(ACCESS + (CUSTOM_ROLES, RUNS_AS, FUNCTIONS, SIGN_IN))}.")
    named = {}
    for part in ACCESS:
        named[part] = [
            {"who": entry["who"], "role": entry["role"], "on": entry["on"], "why": entry["why"]}
            for entry in _entries(access, part, ("who", "role", "on", "why"), "access, ")]
        if len({(entry["who"], entry["role"], entry["on"]) for entry in named[part]}) != len(named[part]):
            stop(f"The data rules name a role assignment twice (access, {part}).")
    named[CUSTOM_ROLES] = _custom_roles(access)
    named[RUNS_AS] = [
        {"name": entry["name"], "type": entry["type"], "as": entry["as"], "why": entry["why"]}
        for entry in _entries(access, RUNS_AS, ("name", "type", "as", "why"), "access, ")]
    if len({app_and_identity(entry["name"], entry["type"], entry["as"]) for entry in named[RUNS_AS]}) != len(named[RUNS_AS]):
        stop(f"The data rules name the same identity twice for one app (access, {RUNS_AS}).")
    for entry in named[RUNS_AS]:
        if entry["type"].lower() not in RUNS_CODE:
            stop(f"The data rules name an identity for a kind of resource of which this check does not read the identity "
                 f"(access, {RUNS_AS}): {entry['type']} for {entry['name']}. It reads: a Function app (Microsoft.Web/sites) "
                 "and a Container App (Microsoft.App/containerApps).")
    named[FUNCTIONS] = [
        {"app": entry["app"], "function": entry["function"], "startedBy": entry["startedBy"], "why": entry["why"]}
        for entry in _entries(access, FUNCTIONS, ("app", "function", "startedBy", "why"), "access, ")]
    if len({(entry["app"], entry["function"].lower()) for entry in named[FUNCTIONS]}) != len(named[FUNCTIONS]):
        stop(f"The data rules name the same Function twice for one app (access, {FUNCTIONS}).")
    for entry in named[FUNCTIONS]:
        if not STARTED_BY.match(entry["startedBy"]):
            stop(f"The data rules say what starts a Function in words this check does not form (access, {FUNCTIONS}): "
                 f"{entry['startedBy']!r} for {entry['function']} of {entry['app']}. It forms: {STARTED_BY_FORMS}.")
    named[SIGN_IN] = [
        {"app": entry["app"], "asks": entry["asks"], "why": entry["why"]}
        for entry in _entries(access, SIGN_IN, ("app", "asks", "why"), "access, ")]
    if len({entry["app"] for entry in named[SIGN_IN]}) != len(named[SIGN_IN]):
        stop(f"The data rules say twice what one app asks of a caller (access, {SIGN_IN}).")
    for entry in named[SIGN_IN]:
        if AN_ID.search(entry["asks"]):
            stop(f"The data rules name a caller by an id (access, {SIGN_IN}, {entry['app']}). A caller is said as the check prints "
                 "it: the name the resource group gives its identity and twelve signs, or principal and twelve signs.")
        if not SIGN_IN_ASKS.fullmatch(entry["asks"]):
            stop(f"The data rules say what an app asks of a caller in words that name no state somebody decided (access, {SIGN_IN}): "
                 f"{entry['asks']!r} for {entry['app']}. They can say: {SIGN_IN_FORMS}")

    return {
        "allowedRegions": list(regions),
        "withoutRegion": without,
        "processingOutside": outside,
        "retentionDays": {store: days[store] for store in STORES},
        "logTablesKeptLonger": longer,
        "keysAllowed": keys,
        "oldestTls": oldest,
        "networkAllowed": network,
        "access": named,
    }


def _log_tables(held, logs):
    """The tables of the log workspace that may keep a line longer than the rule of the logs:
    a table by its name, its days and a reason. The list may be left out."""
    entries = held.get("logTablesKeptLonger", [])
    if not isinstance(entries, list):
        stop("The data rules: logTablesKeptLonger must be a list.")
    tables = []
    for entry in entries:
        if not isinstance(entry, dict) or sorted(entry) != ["days", "table", "why"]:
            stop("The data rules: each entry of logTablesKeptLonger holds table, days, why, and nothing else.")
        for field in ("table", "why"):
            if not isinstance(entry[field], str) or not entry[field].strip():
                stop(f"The data rules: an entry of logTablesKeptLonger has no {field}.")
        value = entry["days"]
        # True and false are 1 and 0 to Python, so they are refused here as not above the rule.
        if not isinstance(value, int) or value <= logs:
            stop(f"The data rules: a table of logTablesKeptLonger keeps a line longer than the rule of the logs, "
                 f"so its days are a whole number above {logs}: {entry['table']} has {value!r}.")
        tables.append({"table": entry["table"], "days": value, "why": entry["why"]})
    if len({entry["table"].strip().lower() for entry in tables}) != len(tables):
        stop("The data rules name a table of the logs twice (logTablesKeptLonger).")
    return tables


def _custom_roles(access):
    """What each role the Cosmos account defines itself may allow: a name, its data actions, a reason."""
    entries = access.get(CUSTOM_ROLES)
    if not isinstance(entries, list):
        stop(f"The data rules: access, {CUSTOM_ROLES} must be a list.")
    roles = []
    for entry in entries:
        if not isinstance(entry, dict) or sorted(entry) != ["allows", "role", "why"]:
            stop(f"The data rules: each entry of access, {CUSTOM_ROLES} holds role, allows, why, and nothing else.")
        for field in ("role", "why"):
            if not isinstance(entry[field], str) or not entry[field].strip():
                stop(f"The data rules: an entry of access, {CUSTOM_ROLES} has no {field}.")
        allows = entry["allows"]
        if not isinstance(allows, list) or not allows or any(not isinstance(action, str) or not action.strip() for action in allows):
            stop(f"The data rules: what a custom role allows is a list of data actions, at least one (access, {CUSTOM_ROLES}, {entry['role']}).")
        if len({action.strip().lower() for action in allows}) != len(allows):
            stop(f"The data rules: {entry['role']} names a data action twice (access, {CUSTOM_ROLES}).")
        roles.append({"role": entry["role"], "allows": list(allows), "why": entry["why"]})
    if len({entry["role"].strip().lower() for entry in roles}) != len(roles):
        stop(f"The data rules name a custom role twice (access, {CUSTOM_ROLES}).")
    return roles


def _entries(held, name, fields, inside=""):
    entries = held.get(name, [])
    if not isinstance(entries, list):
        stop(f"The data rules: {inside}{name} must be a list.")
    for entry in entries:
        if not isinstance(entry, dict) or sorted(entry) != sorted(fields):
            stop(f"The data rules: each entry of {inside}{name} holds {', '.join(fields)}, and nothing else.")
        for field in fields:
            if not isinstance(entry[field], str) or not entry[field].strip():
                stop(f"The data rules: an entry of {inside}{name} has no {field}.")
    return entries


# The version of the API that a read of a resource asks for. The Azure CLI takes the newest
# stable version of a kind when none is given ("omit for the latest stable version", Microsoft
# Learn, "az resource show", read 23 November 2026). On 23 November 2026 that version for a
# storage account was 2026-12-01, which Canada Central did not offer yet, and the three lines of
# gatehousest were NOT READ: "No registered resource provider found for location
# 'canadacentral' and API version '2026-12-01' for type 'storageAccounts'". So a storage account
# is read with 2026-09-01: the version of "Storage Accounts - Get Properties" on Microsoft Learn,
# read the same day, which holds every setting this check asks a storage account for, and one of
# the versions the error of that day named as supported in Canada Central. A kind that is not
# named here is read with the newest stable version, as before.
API_VERSIONS = {STORAGE: "2026-09-01"}


def show(group, name, kind, query):
    """The arguments of one read of a resource with az resource show: the settings the query
    names, and the version of the API that API_VERSIONS names for its kind, if it names one."""
    arguments = ["resource", "show", "-g", group, "-n", name, "--resource-type", kind, "--query", query]
    version = API_VERSIONS.get(kind.lower())
    return (arguments + ["--api-version", version]) if version else arguments


def az(arguments):
    """One read with the Azure CLI, answered as JSON."""
    try:
        done = subprocess.run(["az", *arguments, "-o", "json"], capture_output=True, text=True, timeout=120)
    except (OSError, subprocess.TimeoutExpired) as error:
        raise CannotRead(f"the Azure CLI gave no answer ({type(error).__name__})") from error
    if done.returncode != 0:
        lines = [line.strip() for line in (done.stderr or "").splitlines() if line.strip()]
        # An error of Azure names the caller and the subscription by their ids. They are not
        # secrets, and still they have no place in a log.
        raise CannotRead(AN_ID.sub("(an id)", lines[-1] if lines else "the Azure CLI gave an error and no words")[:300])
    text = done.stdout.strip()
    try:
        return json.loads(text) if text else None
    except json.JSONDecodeError as error:
        raise CannotRead("the Azure CLI answered something that is not JSON") from error


def fingerprint(value):
    """Twelve signs that stand for an id, in the log and in the rules. The id cannot be read
    back from them."""
    return hashlib.sha256(str(value).strip().lower().encode("utf-8")).hexdigest()[:12]


def region_of(resource):
    return (resource.get("location") or "").replace(" ", "").lower()


def seconds_of(duration):
    """The seconds of an ISO 8601 duration as Service Bus writes it: P14D, PT5M, P10675199DT2H48M5.4775807S."""
    match = DURATION.match(duration or "")
    if not match or not any(match.groups()):
        raise CannotRead(f"a time to live that is not a duration: {duration!r}")
    days, hours, minutes, seconds = (float(part) if part else 0.0 for part in match.groups())
    return days * DAY + hours * 3600 + minutes * 60 + seconds


def kept(days):
    return "kept until a person deletes it" if days == 0 else f"{days} day(s)"


class Tally:
    """The lines of the check, counted: as the rules say, differs, not read."""

    def __init__(self, say):
        self.say = say
        self.fine = self.differ = self.unread = 0

    def as_the_rules_say(self, line):
        self.fine += 1
        self.say(f"  {line} | as the rules say")

    def differs(self, line, why):
        self.differ += 1
        self.say(f"  {line} | DIFFERS: {why}")

    def not_read(self, line, why):
        self.unread += 1
        self.say(f"  {line} | NOT READ: {why}")


def check_regions(resources, rules, tally, say):
    allowed = rules["allowedRegions"]
    without = {(entry["name"], entry["type"].lower()): entry["why"] for entry in rules["withoutRegion"]}
    used = set()
    for resource in sorted(resources, key=lambda r: (str(r.get("type", "")).lower(), str(r.get("name", "")).lower())):
        kind = str(resource.get("type") or "")
        region = region_of(resource)
        line = f"{resource.get('name')} | {kind} | {region or 'no region'}"
        if region in allowed:
            tally.as_the_rules_say(line)
        elif region in ("", "global"):
            named = (str(resource.get("name")), kind.lower())
            if named in without:
                used.add(named)
                tally.as_the_rules_say(f"{line} | the rules name this resource as one without a region: {without[named]}")
            else:
                tally.differs(line, "it has no region, and the rules do not name it")
        else:
            tally.differs(line, f"the rules allow {', '.join(allowed)}")
    for name, kind in sorted(set(without) - used):
        say(f"  note: the rules name a resource without a region that the resource group does not hold: {name} ({kind})")


def check_deployments(run_az, group, resources, rules, tally, say):
    accepted = {(entry["account"], entry["deployment"]): entry["why"] for entry in rules["processingOutside"]}
    used = set()
    accounts = sorted(r["name"] for r in resources if str(r.get("type", "")).lower() == AI_ACCOUNT.lower())
    for account in accounts:
        try:
            deployments = run_az([
                "cognitiveservices", "account", "deployment", "list", "-g", group, "-n", account,
                "--query", "[].{name:name, model:properties.model.name, version:properties.model.version, type:sku.name}"])
        except CannotRead as error:
            tally.not_read(f"{account} | its model deployments", str(error))
            continue
        for deployment in sorted(deployments or [], key=lambda d: str(d.get("name"))):
            kind = str(deployment.get("type") or "")
            line = f"{account}/{deployment.get('name')} | {deployment.get('model')} {deployment.get('version')} | {kind or 'no type'}"
            key = (account, deployment.get("name"))
            if kind in IN_THE_GEOGRAPHY:
                tally.as_the_rules_say(f"{line} | a prompt is processed in the geography of the account")
            elif kind in MAY_LEAVE:
                if key in accepted:
                    used.add(key)
                    tally.as_the_rules_say(
                        f"{line} | a prompt may be processed in {MAY_LEAVE[kind]}. The rules accept that for this deployment: {accepted[key]}")
                else:
                    tally.differs(line, f"a prompt may be processed in {MAY_LEAVE[kind]}, and the rules do not accept that for this deployment")
            else:
                tally.differs(line, "a deployment type this check does not know. Read Microsoft Learn before it is taken as fine")
    for account, deployment in sorted(set(accepted) - used):
        say(f"  note: the rules accept processing outside for a deployment that is not there, or that stays in the geography now: {account}/{deployment}")


def the_one(resources, kind, group):
    names = sorted(r["name"] for r in resources if str(r.get("type", "")).lower() == kind.lower())
    if len(names) != 1:
        raise CannotRead(f"the resource group {group} holds {len(names)} resource(s) of type {kind}, and the check reads one")
    return names[0]


def check_retention(run_az, group, resources, rules, evidence, tally, say):
    days = rules["retentionDays"]

    for store, container in CONTAINERS.items():
        line = f"{store} | rules: {kept(days[store])}"
        try:
            account = the_one(resources, COSMOS, group)
            live = run_az([
                "cosmosdb", "sql", "container", "show", "-g", group, "-a", account, "-d", COSMOS_DATABASE, "-n", container,
                "--query", "{timeToLive:resource.defaultTtl}"])
        except CannotRead as error:
            tally.not_read(line, str(error))
            continue
        seconds = (live or {}).get("timeToLive")
        if isinstance(seconds, bool) or (seconds is not None and not isinstance(seconds, int)):
            tally.not_read(line, f"a time to live that is not a number: {seconds!r}")
        elif seconds is None or seconds == -1:
            said = f"{line} | live: nothing expires (container {container}, time to live {'off' if seconds is None else 'on with no default'})"
            if days[store] == 0:
                tally.as_the_rules_say(said)
            else:
                tally.differs(said, f"the rules say {days[store]} day(s)")
        else:
            said = f"{line} | live: an item is deleted {seconds} seconds after its last change (container {container})"
            if days[store] != 0 and seconds == days[store] * DAY:
                tally.as_the_rules_say(said)
            else:
                tally.differs(said, f"the rules say {kept(days[store])}")

    line = f"messages | rules: {kept(days['messages'])}"
    try:
        namespace = the_one(resources, SERVICE_BUS, group)
        queues = run_az([
            "servicebus", "queue", "list", "-g", group, "--namespace-name", namespace,
            "--query", "[].{name:name, timeToLive:defaultMessageTimeToLive}"])
        if not queues:
            raise CannotRead(f"the namespace {namespace} holds no queue")
        for queue in sorted(queues, key=lambda q: str(q.get("name"))):
            seconds = seconds_of(queue.get("timeToLive"))
            forever = seconds >= FOREVER_DAYS * DAY
            said = (f"{line} | live: queue {queue.get('name')} keeps a message "
                    f"{'until it is read' if forever else queue.get('timeToLive')}")
            if (days["messages"] == 0 and forever) or (days["messages"] != 0 and seconds == days["messages"] * DAY):
                tally.as_the_rules_say(said)
            else:
                tally.differs(said, f"the rules say {kept(days['messages'])}")
    except CannotRead as error:
        tally.not_read(line, str(error))

    line = f"logs | rules: {kept(days['logs'])}"
    try:
        workspace = the_one(resources, WORKSPACE, group)
        live = run_az([
            "monitor", "log-analytics", "workspace", "show", "-g", group, "-n", workspace,
            "--query", "{days:retentionInDays, atOnce:features." + AT_ONCE + "}"])
        held = (live or {}).get("days")
        if isinstance(held, bool) or not isinstance(held, int):
            raise CannotRead(f"a retention that is not a number of days: {held!r}")
        one_more = held == THIRTY and (live or {}).get("atOnce") is not True
        said = (f"{line} | live: workspace {workspace} keeps a log line {held} day(s) by default"
                + (f", and Azure may keep it one day more ({AT_ONCE} is not true)" if one_more else ""))
        if held != days["logs"]:
            tally.differs(said, f"the rules say {kept(days['logs'])}")
        elif one_more:
            tally.differs(said, f"the rules say {kept(days['logs'])}. A workspace of {THIRTY} days keeps a line exactly "
                                f"{THIRTY} days only when {AT_ONCE} is true")
        else:
            tally.as_the_rules_say(said)
    except CannotRead as error:
        tally.not_read(line, str(error))
    else:
        check_log_tables(run_az, group, workspace, rules, line, tally, say)

    for store, command in OPERATOR_READS.items():
        say(f"  {store} | rules: {kept(days[store])} | not read by the pipeline: the evidence account is in its own "
            f"resource group, where the pipeline has no role. The operator reads it with: "
            f"{command.format(group=evidence, account=evidence)}")


def check_log_tables(run_az, group, workspace, rules, line, tally, say):
    """Every table of the log workspace against the rule of the logs. The tables that keep a
    line as the rule says are one line with their count. A table the rules accept by name is a
    line with the reason. Every other table is red, in one line for each number of days."""
    rule = rules["retentionDays"]["logs"]
    accepted = {entry["table"]: entry for entry in rules["logTablesKeptLonger"]}
    try:
        tables = pages(run_az, LOG_TABLES.format(group=group, workspace=workspace))
        if not tables:
            raise CannotRead("the workspace answered with no table. An empty answer is not taken as fine")
    except CannotRead as error:
        tally.not_read(f"{line} | the tables of workspace {workspace}", str(error))
        return

    as_the_rule, others, unread, used = [], {}, [], set()
    for table in tables:
        name = str((table or {}).get("name"))
        settings = (table or {}).get("properties") or {}
        numbers = [settings.get(word) for word in ("retentionInDays", "totalRetentionInDays")]
        total = numbers[1]
        if isinstance(total, bool) or not isinstance(total, int) or total < 0:
            unread.append(name)
            continue
        # The days a line is kept in all are never fewer than the days it can be asked for.
        at_once = numbers[0]
        days = max(total, at_once) if isinstance(at_once, int) and not isinstance(at_once, bool) else total
        if days == rule:
            as_the_rule.append(name)
        else:
            others.setdefault(days, []).append(name)

    if as_the_rule:
        tally.as_the_rules_say(f"{line} | live: {len(as_the_rule)} table(s) of workspace {workspace} keep a line {rule} day(s)")
    for days in sorted(others):
        left = []
        for name in sorted(others[days]):
            entry = accepted.get(name)
            said = f"{line} | live: table {name} of workspace {workspace} keeps a line {days} day(s)"
            if entry is None:
                left.append(name)
            elif entry["days"] == days:
                used.add(name)
                tally.as_the_rules_say(f"{said} | the rules accept that for this table: {entry['why']}")
            else:
                used.add(name)
                tally.differs(said, f"the rules accept {entry['days']} day(s) for this table")
        if left:
            more = len(left) - TABLES_NAMED
            tally.differs(
                f"{line} | live: {len(left)} table(s) of workspace {workspace} keep a line {days} day(s): "
                f"{', '.join(left[:TABLES_NAMED])}" + (f" and {more} more" if more > 0 else ""),
                f"the rules say {kept(rule)}, and accept no other time for a table they do not name")
    if unread:
        more = len(unread) - TABLES_NAMED
        tally.not_read(
            f"{line} | {len(unread)} table(s) of workspace {workspace}: {', '.join(sorted(unread)[:TABLES_NAMED])}"
            + (f" and {more} more" if more > 0 else ""),
            "the time a table keeps a line is not a number of days")
    for name in sorted(set(accepted) - used):
        say(f"  note: the rules accept a longer time for a table of the logs that is not there, or that keeps a line as the "
            f"rule says now: {name}")


def shown(value):
    """A setting as the line says it. Only a word or a number is printed as it is."""
    if value is None:
        return "not set"
    if isinstance(value, bool):
        return "true" if value else "false"
    if isinstance(value, (str, int, float)):
        return str(value)
    return "not a word or a number"


def known_ways(kind):
    """The names of the ways this check knows into a resource of this kind, as the rules write them."""
    kind = kind.lower()
    if kind == FUNCTION_APP:
        return (ACCESS_KEYS,)
    if kind == ENVIRONMENT:
        return (LOG_KEY,)
    if kind == CONTAINER_APP:
        return (SECRET,)
    return tuple(way[0] for way in OPENED_BY.get(kind, ()))


def settings_of(kind):
    """The settings this check asks of a resource of this kind, as paths under its properties."""
    if kind in ASKED_IN_ITS_OWN_WAY:
        return ASKED_IN_ITS_OWN_WAY[kind]
    return tuple(way[1] for way in OPENED_BY[kind])


def ways_of(kind, values):
    """Each way something else than an identity with a role could open a resource of this
    kind: the name the rules use for it, whether it is shut, open or not known, and the words
    for it. The values are the settings of settings_of, in the same order."""
    if kind == ENVIRONMENT:
        destination = values[0]
        named = f"(appLogsConfiguration.destination is {shown(destination)})"
        lowered = destination.lower() if isinstance(destination, str) else None
        if lowered == "log-analytics":
            return [(LOG_KEY, OPEN, f"it sends its logs with the shared key of a log workspace {named}")]
        if lowered in ("azure-monitor", "none"):
            return [(LOG_KEY, SHUT, f"it holds no key of a log workspace {named}")]
        return [(LOG_KEY, NOT_KNOWN, f"where it sends its logs is not one of the three this check knows {named}")]
    if kind == CONTAINER_APP:
        secrets = values[0]
        if secrets is None or secrets == []:
            return [(SECRET, SHUT, "it holds no secret (configuration.secrets is empty)")]
        if isinstance(secrets, list):
            return [(SECRET, OPEN, f"it holds {len(secrets)} secret(s) (configuration.secrets)")]
        return [(SECRET, NOT_KNOWN, "what it holds as secrets is not a list this check can count (configuration.secrets)")]
    found = []
    for (what, path, shut, *words), value in zip(OPENED_BY[kind], values):
        if isinstance(shut, str):
            is_shut = isinstance(value, str) and value.lower() == shut.lower()
        else:
            is_shut = value is shut
        if words:
            said = words[0] if is_shut else words[1]
        else:
            said = f"{what} does not open it" if is_shut else f"{what} opens it"
        found.append((what, SHUT if is_shut else OPEN, f"{said} ({path} is {shown(value)})"))
    return found


def check_keys(run_az, group, resources, rules, evidence, tally, say):
    """Each resource, and whether a key, a password, a secret or no sign in at all opens it
    beside an identity with a role. The rules accept one way into one resource, by its name,
    its kind and what the way is, with a reason. A kind this check does not know, and a
    setting it does not know, are never taken as fine. Only the settings are asked for: no
    key, and nothing else the resource holds, comes back."""
    accepted = {(entry["name"], entry["type"].lower(), entry["what"]): entry for entry in rules["keysAllowed"]}
    held, used, shut, nothing = set(), set(), set(), []
    for resource in sorted(resources, key=lambda r: (str(r.get("type", "")).lower(), str(r.get("name", "")).lower())):
        name, kind = str(resource.get("name")), str(resource.get("type") or "")
        key = kind.lower()
        held.add((name, key))
        line = f"{name} | {kind}"
        if key in NOTHING_TO_OPEN:
            nothing.append(name)
            continue
        if key == FUNCTION_APP:
            ways = [(ACCESS_KEYS, OPEN, "function keys and a master key open its doors (a Function app has them by design, so nothing is read)")]
        elif key in OPENED_BY or key in ASKED_IN_ITS_OWN_WAY:
            paths = settings_of(key)
            query = "{" + ", ".join(f"s{index}:properties.{path}" for index, path in enumerate(paths)) + "}"
            try:
                answer = run_az(show(group, name, kind, query))
            except CannotRead as error:
                tally.not_read(line, str(error))
                continue
            if not isinstance(answer, dict):
                tally.not_read(line, "the resource did not give its settings")
                continue
            ways = ways_of(key, [answer.get(f"s{index}") for index in range(len(paths))])
        else:
            tally.differs(line, "this check does not know how a resource of this kind says what opens it")
            continue
        for what, state, words in ways:
            named = (name, key, what)
            if state == NOT_KNOWN:
                tally.differs(f"{line} | {words}", "what this check does not know is never taken as fine")
            elif state == SHUT:
                if named in accepted:
                    shut.add(named)
                tally.as_the_rules_say(f"{line} | {words}")
            elif named in accepted:
                used.add(named)
                tally.as_the_rules_say(f"{line} | {words} | the rules accept that for this resource: {accepted[named]['why']}")
            else:
                tally.differs(f"{line} | {words}", "the rules do not accept that for this resource")
    # An exception nothing needs is a note. One for a resource that was not read, or whose
    # setting this check does not know, is not: the line of the resource already says so.
    for named in sorted(set(accepted) - used):
        name, key, what = named
        kind = accepted[named]["type"]
        if (name, key) not in held:
            say(f"  note: the rules accept {what} for a resource the resource group does not hold: {name} ({kind})")
        elif named in shut:
            say(f"  note: the rules accept {what} for {name} ({kind}), and that way is shut. The exception can go.")
    if nothing:
        say(f"  note: {len(nothing)} resource(s) are of a kind that has nothing of its own to open: {', '.join(sorted(nothing, key=str.lower))}.")
    say(f"  {evidence} | Microsoft.Storage/storageAccounts | not read by the pipeline: the evidence account is in its own resource "
        f"group, where the pipeline has no role. The operator reads it with: az storage account show -g {evidence} -n {evidence} "
        "--query \"{sharedKey:allowSharedKeyAccess, publicBlob:allowBlobPublicAccess}\"")
    say(KEYS_NOT_READ_HERE)


def tls_of(value):
    """The version of TLS a setting names, as (1, 2), or None for a word this check does not know."""
    return TLS_WORDS.get(value.strip().lower()) if isinstance(value, str) else None


def hold_tls(line, what, setting, value, least, tally):
    """One setting for the oldest TLS against the rule. A setting that is not set, or holds a
    word this check does not know, is never taken as fine."""
    version = tls_of(value)
    named = f"({setting} is {shown(value)})"
    if version is None:
        why = "the setting is not set, so what it takes is not said" if value is None else "this check does not know that word for a version of TLS"
        tally.differs(f"{line} | {what}the oldest TLS it takes is not known {named}", why)
    elif version < least:
        tally.differs(f"{line} | {what}the oldest TLS it takes is {version[0]}.{version[1]} {named}",
                      f"the rules allow nothing older than TLS {least[0]}.{least[1]}")
    else:
        tally.as_the_rules_say(f"{line} | {what}the oldest TLS it takes is {version[0]}.{version[1]} {named}")


def check_tls(run_az, group, resources, rules, evidence, tally, say):
    """The oldest TLS each resource takes, read from its own setting and held against the rule
    of the organization. Only kinds that say it in a setting are held. The others are named in
    a note, each as what it is: a kind that takes no call of its own, or a kind for which this
    check reads no setting. Nothing is called and nothing but the settings comes back."""
    least = TLS_WORDS[rules["oldestTls"]]
    silent, unasked = [], []
    for resource in sorted(resources, key=lambda r: (str(r.get("type", "")).lower(), str(r.get("name", "")).lower())):
        name, kind = str(resource.get("name")), str(resource.get("type") or "")
        key = kind.lower()
        line = f"{name} | {kind}"
        try:
            if key in NOTHING_TO_OPEN:
                silent.append(name)
            elif key in OLDEST_TLS:
                setting = OLDEST_TLS[key]
                answer = run_az(show(group, name, kind, f"{{tls:properties.{setting}}}"))
                if not isinstance(answer, dict):
                    raise CannotRead("the resource did not give its setting")
                hold_tls(line, "", setting, answer.get("tls"), least, tally)
            elif key == FUNCTION_APP:
                if not SITE_NAME.match(name):
                    raise CannotRead("the name of the Function app is not one this check puts in a url")
                site = run_az(show(group, name, kind, "{https:properties.httpsOnly}"))
                answer = run_az(["rest", "--method", "get", "--url", SITE_CONFIG.format(group=group, name=name),
                                 "--query", "{site:properties.minTlsVersion, scm:properties.scmMinTlsVersion}"])
                if not isinstance(site, dict) or not isinstance(answer, dict):
                    raise CannotRead("the Function app did not give its settings")
                hold_tls(line, "", "minTlsVersion", answer.get("site"), least, tally)
                if answer.get("scm") is None:
                    say(f"  note: {name} gave no setting for its deployment site (scmMinTlsVersion), so nothing is said of it.")
                else:
                    hold_tls(line, "its deployment site: ", "scmMinTlsVersion", answer.get("scm"), least, tally)
                if site.get("https") is True:
                    tally.as_the_rules_say(f"{line} | it answers over https only (httpsOnly is true)")
                else:
                    tally.differs(f"{line} | it also answers a call without TLS (httpsOnly is {shown(site.get('https'))})",
                                  "a call without TLS is older than any TLS the rules allow")
            elif key == POSTGRES:
                values = {}
                for parameter in (POSTGRES_NEEDS_TLS, POSTGRES_OLDEST_TLS):
                    answer = run_az(["postgres", "flexible-server", "parameter", "show", "-g", group, "-s", name, "--name", parameter,
                                     "--query", "{value:value}"])
                    if not isinstance(answer, dict):
                        raise CannotRead(f"the server did not give its parameter {parameter}")
                    values[parameter] = answer.get("value")
                needs = values[POSTGRES_NEEDS_TLS]
                if isinstance(needs, str) and needs.strip().lower() == "on":
                    tally.as_the_rules_say(f"{line} | it takes no connection without TLS ({POSTGRES_NEEDS_TLS} is {shown(needs)})")
                else:
                    tally.differs(f"{line} | it also takes a connection without TLS ({POSTGRES_NEEDS_TLS} is {shown(needs)})",
                                  "a connection without TLS is older than any TLS the rules allow")
                hold_tls(line, "", POSTGRES_OLDEST_TLS, values[POSTGRES_OLDEST_TLS], least, tally)
            else:
                unasked.append(name)
        except CannotRead as error:
            tally.not_read(line, str(error))
    if silent:
        say(f"  note: {len(silent)} resource(s) are of a kind that takes no call of its own: {', '.join(sorted(silent, key=str.lower))}.")
    if unasked:
        say(f"  note: for {len(unasked)} resource(s) this check reads no setting for the oldest TLS: {', '.join(sorted(unasked, key=str.lower))}. "
            "Azure has no such setting on a resource of these kinds, or this check does not know it. What the service takes there is not said here.")
    say(f"  {evidence} | Microsoft.Storage/storageAccounts | not read by the pipeline: the evidence account is in its own resource "
        f"group, where the pipeline has no role. The operator reads it with: az storage account show -g {evidence} -n {evidence} "
        "--query minimumTlsVersion")
    say(TLS_NOT_READ_HERE)


def count_of(value):
    """How many rules a list holds. A setting that is not set holds none."""
    return len(value) if isinstance(value, list) else 0


def addresses_of(rules):
    """How many addresses the firewall rules of a server name, or None when a rule cannot be read as two addresses."""
    total = 0
    for rule in rules:
        held = rule.get("properties") if isinstance(rule, dict) else None
        try:
            first, last = (int(ipaddress.IPv4Address(str((held or {}).get(name)))) for name in ("startIpAddress", "endIpAddress"))
        except ValueError:
            return None
        if last < first:
            return None
        total += last - first + 1
    return total


def network_of(run_az, group, name, kind):
    """From where one resource takes calls: None when it takes none from outside, or one of
    the three ways the rules know, and the words for the line. Raises CannotRead for a
    resource that did not answer, and returns the way as NOT_KNOWN for an answer this check
    cannot read."""
    key = kind.lower()

    def settings(query):
        answer = run_az(show(group, name, kind, query))
        if not isinstance(answer, dict):
            raise CannotRead("the resource did not give its settings")
        return answer

    if key == CONTAINER_APP:
        answer = settings("{mode:properties.configuration.activeRevisionsMode, external:properties.configuration.ingress.external, "
                          "port:properties.configuration.ingress.targetPort}")
        if answer.get("mode") is None:
            return NOT_KNOWN, "its configuration did not come back, so whether it has an ingress is not known"
        if answer.get("external") is None and answer.get("port") is None:
            return None, "it takes no call: it has no ingress (configuration.ingress is not set)"
        return ANY_ADDRESS, (f"it has an ingress (configuration.ingress.external is {shown(answer.get('external'))}), and what reaches an "
                             "ingress is not read here, so it is taken as open to any address")
    if key == STORAGE:
        answer = settings("{flag:properties.publicNetworkAccess, action:properties.networkAcls.defaultAction, "
                          "addresses:properties.networkAcls.ipRules, networks:properties.networkAcls.virtualNetworkRules}")
        flag, action = answer.get("flag"), answer.get("action")
        if isinstance(flag, str) and flag.lower() == "disabled":
            return None, f"it takes no call from the internet (publicNetworkAccess is {shown(flag)})"
        if isinstance(action, str) and action.lower() == "deny":
            return NAMED_ADDRESSES, (f"it takes calls only where its network rules allow (networkAcls.defaultAction is {shown(action)}, "
                                     f"{count_of(answer.get('addresses'))} rule(s) for addresses, {count_of(answer.get('networks'))} for networks)")
        return ANY_ADDRESS, f"it takes calls from any address (publicNetworkAccess is {shown(flag)}, networkAcls.defaultAction is {shown(action)})"
    if key == COSMOS_ACCOUNT:
        answer = settings("{flag:properties.publicNetworkAccess, addresses:properties.ipRules, filter:properties.isVirtualNetworkFilterEnabled, "
                          "networks:properties.virtualNetworkRules}")
        flag, addresses = answer.get("flag"), answer.get("addresses") if isinstance(answer.get("addresses"), list) else []
        if isinstance(flag, str) and flag.lower() == "disabled":
            return None, f"it takes no call from the internet (publicNetworkAccess is {shown(flag)})"
        azure = sum(1 for rule in addresses if isinstance(rule, dict) and str(rule.get("ipAddressOrRange")).strip() == ALL_OF_AZURE)
        counted = f"{len(addresses) - azure} rule(s) for addresses, {count_of(answer.get('networks'))} for networks"
        if azure:
            return ANY_OF_AZURE, (f"it takes calls from any address of Azure, the resources of other customers among them "
                                  f"(ipRules names {ALL_OF_AZURE}; beside it {counted})")
        if addresses or answer.get("filter") is True:
            return NAMED_ADDRESSES, f"it takes calls only from the addresses and networks its rules name ({counted})"
        return ANY_ADDRESS, (f"it takes calls from any address (publicNetworkAccess is {shown(flag)}, no rule for addresses, "
                             f"isVirtualNetworkFilterEnabled is {shown(answer.get('filter'))})")
    if key == POSTGRES:
        if not SITE_NAME.match(name):
            raise CannotRead("the name of the server is not one this check puts in a url")
        rules = pages(run_az, FIREWALL_RULES.format(group=group, name=name))
        ends = [tuple(str((rule.get("properties") or {}).get(part)) for part in ("startIpAddress", "endIpAddress"))
                for rule in rules if isinstance(rule, dict)]
        if EVERY_ADDRESS in ends:
            return ANY_ADDRESS, f"it takes connections from any address (a firewall rule from {EVERY_ADDRESS[0]} to {EVERY_ADDRESS[1]}; {len(rules)} rule(s) in all)"
        if (ALL_OF_AZURE, ALL_OF_AZURE) in ends:
            return ANY_OF_AZURE, (f"it takes connections from any address of Azure, the resources of other customers among them "
                                  f"(a firewall rule from {ALL_OF_AZURE} to {ALL_OF_AZURE}; {len(rules)} rule(s) in all)")
        named = addresses_of(rules)
        if named is None:
            return NOT_KNOWN, f"a firewall rule of it is not two addresses this check can read ({len(rules)} rule(s))"
        return NAMED_ADDRESSES, f"it takes connections only from the addresses its firewall rules name ({len(rules)} rule(s), {named} address(es))"
    if key in FLAG_ALONE:
        flag = settings("{flag:properties.publicNetworkAccess}").get("flag")
        if isinstance(flag, str) and flag.lower() == "enabled":
            return ANY_ADDRESS, f"it takes calls from any address (publicNetworkAccess is {shown(flag)})"
        return ANY_ADDRESS, (f"it is taken as open to any address (publicNetworkAccess is {shown(flag)}): what another word than "
                             "Enabled shuts for a resource of this kind was not read on Microsoft Learn yet")
    return ANY_ADDRESS, "it is taken as open to any address: this check reads no setting for the network of a resource of this kind"


def check_network(run_az, group, resources, rules, evidence, tally, say):
    """Each resource, and from where it takes calls. A resource that takes none from outside
    is as the rules say. Any other needs a line in the rules that accepts calls from at least
    as far away as it takes them, by its name and its kind, with a reason. A setting this
    check has not read on Microsoft Learn is never taken as shutting anything. The rules of a
    resource for addresses and networks are counted, and none is printed."""
    accepted = {(entry["name"], entry["type"].lower()): entry for entry in rules["networkAllowed"]}
    width = {way: index for index, way in enumerate(NETWORK_WAYS)}
    held, silent = set(), []
    for resource in sorted(resources, key=lambda r: (str(r.get("type", "")).lower(), str(r.get("name", "")).lower())):
        name, kind = str(resource.get("name")), str(resource.get("type") or "")
        named = (name, kind.lower())
        held.add(named)
        line = f"{name} | {kind}"
        if named[1] in NOTHING_TO_OPEN:
            silent.append(name)
            continue
        try:
            way, words = network_of(run_az, group, name, kind)
        except CannotRead as error:
            tally.not_read(line, str(error))
            continue
        rule = accepted.get(named)
        if way == NOT_KNOWN:
            tally.differs(f"{line} | {words}", "what this check does not know is never taken as fine")
        elif way is None:
            tally.as_the_rules_say(f"{line} | {words}")
            if rule:
                say(f"  note: the rules accept {rule['what']} for {name} ({rule['type']}), and it takes none from outside. The exception can go.")
        elif rule is None:
            tally.differs(f"{line} | {words}", "the rules do not accept that for this resource")
        elif width[rule["what"]] < width[way]:
            tally.differs(f"{line} | {words}", f"the rules accept only {rule['what']} for this resource")
        else:
            tally.as_the_rules_say(f"{line} | {words} | the rules accept {rule['what']} for this resource: {rule['why']}")
            if width[rule["what"]] > width[way]:
                say(f"  note: the rules accept {rule['what']} for {name} ({rule['type']}), and it takes less. The exception can be made narrower.")
    for named in sorted(set(accepted) - held):
        say(f"  note: the rules accept {accepted[named]['what']} for a resource the resource group does not hold: "
            f"{named[0]} ({accepted[named]['type']})")
    if silent:
        say(f"  note: {len(silent)} resource(s) are of a kind that takes no call of its own: {', '.join(sorted(silent, key=str.lower))}.")
    say(f"  {evidence} | Microsoft.Storage/storageAccounts | not read by the pipeline: the evidence account is in its own resource "
        f"group, where the pipeline has no role. The operator reads it with: az storage account show -g {evidence} -n {evidence} "
        "--query \"{publicNetworkAccess:publicNetworkAccess, defaultAction:networkRuleSet.defaultAction}\"")
    say(NETWORK_NOT_READ_HERE)


def pages(run_az, url):
    """Every value of a list of Azure Resource Manager, page after page."""
    found, turns = [], 0
    while url:
        answer = run_az(["rest", "--method", "get", "--url", url])
        if not isinstance(answer, dict) or not isinstance(answer.get("value"), list):
            raise CannotRead("an answer that is not a list of values")
        found.extend(answer["value"])
        url = answer.get("nextLink")
        turns += 1
        if turns >= 50:
            raise CannotRead("a list of more than 50 pages")
    return found


def who_is(principal, kind, names):
    """Who holds a role, without an id: a name the resource group gives, or a kind and a fingerprint."""
    key = str(principal or "").strip().lower()
    if key in names:
        return names[key]
    return f"{KINDS.get(str(kind or '').lower(), 'principal')} {fingerprint(key)}"


def role_of(definition, names):
    last = str(definition or "").rstrip("/").rsplit("/", 1)[-1].lower()
    return names.get(last) or f"a role that is not defined ({last or 'no id'})"


def where(scope, group):
    """Where a role assignment is, said from the resource group: the group itself, a resource
    in it, the subscription above it, or higher. The subscription is never said by its id."""
    text = str(scope or "")
    if not text:
        return "a place the answer did not give"
    if not text.strip("/"):
        return "the root of the tenant"
    match = SUBSCRIPTION.match(text)
    if match:
        rest = text[match.end():].rstrip("/")
        base = f"/resourcegroups/{group.lower()}"
        if not rest:
            return "the subscription"
        if rest.lower() == base:
            return "the resource group"
        if rest.lower().startswith(base + "/providers/"):
            return rest[len(base) + len("/providers/"):]
        return f"elsewhere in the subscription ({fingerprint(rest)})"
    if text.lower().startswith("/providers/microsoft.management/managementgroups/"):
        return f"a management group ({fingerprint(text.rstrip('/').rsplit('/', 1)[-1])})"
    return f"elsewhere ({fingerprint(text)})"


def where_in_cosmos(scope, account):
    text = str(scope or "")
    mark = f"/databaseaccounts/{account.lower()}"
    at = text.lower().find(mark)
    if at < 0:
        return f"elsewhere ({fingerprint(text)})"
    rest = text[at + len(mark):].strip("/")
    return rest or "the account"


def hold_access(live, named, tally):
    """Each live assignment against the rules, and each rule against what is live."""
    rules = {(entry["who"], entry["role"], entry["on"]): entry["why"] for entry in named}
    used = set()
    for key in sorted(live):
        line = f"{key[0]} | {key[1]} | on {key[2]}"
        if key in rules:
            used.add(key)
            tally.as_the_rules_say(f"{line} | the rules say why: {rules[key]}")
        else:
            tally.differs(line, "the rules do not name this assignment")
    for who, role, place in sorted(set(rules) - used):
        tally.differs(f"{who} | {role} | on {place}", "the rules name an assignment that is not there")


def in_order(actions):
    return ", ".join(sorted(actions, key=str.lower))


def hold_custom_roles(listed, named, tally, say):
    """What each role the account defines itself allows, against the rules. Who holds a role
    says nothing when the role itself was widened: a writer that may also replace or delete is
    no longer a writer that can only add. The two roles every account has are Microsoft's and
    are not held here."""
    rules = {entry["role"].strip().lower(): entry for entry in named}
    seen = set()
    custom = [held for held in listed if str(held.get("id") or "").lower() not in COSMOS_BUILT_IN]
    if not custom:
        say("  note: the account defines no role of its own.")
    for held in sorted(custom, key=lambda one: str(one.get("name") or one.get("id") or "").lower()):
        name = str(held.get("name") or held.get("id") or "a role without a name")
        key = name.strip().lower()
        seen.add(key)
        permissions = held.get("permissions")
        if (not isinstance(permissions, list) or not permissions
                or any(not isinstance(one, dict) or not isinstance(one.get("dataActions") or [], list) for one in permissions)):
            tally.not_read(f"role {name}", "the account did not say what the role allows")
            continue
        allows = {str(action) for one in permissions for action in one.get("dataActions") or []}
        excluded = {str(action) for one in permissions for action in one.get("notDataActions") or []}
        line = f"role {name} | allows {in_order(allows)}"
        if excluded:
            tally.differs(line, f"the role also holds exclusions, which this check does not weigh: {in_order(excluded)}")
        elif key not in rules:
            tally.differs(line, "the rules do not name this role")
        else:
            wanted = {action.strip().lower(): action for action in rules[key]["allows"]}
            live = {action.strip().lower(): action for action in allows}
            more = [live[action] for action in live if action not in wanted]
            less = [wanted[action] for action in wanted if action not in live]
            if not more and not less:
                tally.as_the_rules_say(f"{line} | the rules say why: {rules[key]['why']}")
            else:
                said = []
                if more:
                    said.append(f"it allows what the rules do not: {in_order(more)}")
                if less:
                    said.append(f"it does not allow what the rules say: {in_order(less)}")
                tally.differs(line, "; ".join(said))
    for key in sorted(set(rules) - seen):
        entry = rules[key]
        tally.differs(f"role {entry['role']} | allows {in_order(entry['allows'])}", "the rules name a role the account does not define")


def identities_of(held, name, group):
    """The identities an app holds, each as the roles part names its holder: an identity of the
    resource group by its name, the identity Azure gives the app itself as "identity of" the
    app, and an identity of another resource group by twelve signs. No id is said."""
    if not isinstance(held, dict):
        raise CannotRead("an answer that is not an object")
    kind = str(held.get("kind") or "None").lower()
    given = held.get("userAssigned")
    if given is not None and not isinstance(given, dict):
        raise CannotRead("identities that are not given by their ids")
    found = []
    if "systemassigned" in kind:
        found.append(ITS_OWN.format(name=name))
    for one in sorted(given or {}, key=str.lower):
        match = USER_ASSIGNED.match(str(one).strip().rstrip("/"))
        if match and match.group(1).lower() == group.lower():
            found.append(match.group(2))
        else:
            found.append(f"an identity that is not of this resource group ({fingerprint(one)})")
    if "userassigned" in kind and not given:
        raise CannotRead("the app says it holds an identity and names none")
    return found


def app_and_identity(name, kind, identity):
    """One identity of one app, as the rules and Azure are held together: the name of the app
    as it is written, like every name in these rules, and the kind and the identity whatever
    their case, because Azure writes those in the case it likes."""
    return (name, kind.lower(), identity.lower())


def check_runs_as(run_az, group, resources, rules, tally, say):
    """Each app, and the identity it signs in as. The rules name one identity for one app, by
    the name and the kind of the app, with a reason. An app that signs in as an identity the
    rules do not name for it is red, and so is a rule that names an identity the app does not
    hold. Only the identity is asked for: no setting of the app comes back."""
    named = {app_and_identity(entry["name"], entry["type"], entry["as"]): entry for entry in rules["access"][RUNS_AS]}
    used = set()
    apps = sorted(
        (resource for resource in resources if str(resource.get("type") or "").lower() in RUNS_CODE),
        key=lambda resource: (str(resource.get("type") or "").lower(), str(resource.get("name") or "").lower()))
    if not apps:
        say("  note: the resource group holds no Function app and no Container App.")
    for app in apps:
        name, kind = str(app.get("name")), str(app.get("type") or "")
        line = f"{name} | {kind}"
        try:
            held = run_az(show(group, name, kind, IDENTITY_OF_AN_APP))
            found = identities_of(held, name, group)
        except CannotRead as error:
            tally.not_read(f"{line} | the identity it signs in as", str(error))
            # What could not be read is not also said to be missing.
            used.update(key for key in named if key[:2] == (name, kind.lower()))
            continue
        if not found:
            say(f"  note: {line} holds no identity, so it signs in to nothing as itself.")
        for identity in found:
            key = app_and_identity(name, kind, identity)
            if key in named:
                used.add(key)
                tally.as_the_rules_say(f"{line} | signs in as {identity} | the rules say why: {named[key]['why']}")
            else:
                tally.differs(f"{line} | signs in as {identity}", "the rules do not name this identity for this app")
    for key in sorted(set(named) - used):
        entry = named[key]
        tally.differs(f"{entry['name']} | {entry['type']} | signs in as {entry['as']}", "the rules name an identity the app does not hold")


def answers_the_call(binding):
    """The binding through which a door answers its caller. Every door has it, and it reaches
    nothing but the caller."""
    return str(binding.get("type") or "").lower() == "http" and str(binding.get("direction") or "").lower() == "out"


def started_by(name, trigger):
    """What starts a Function, as one sentence formed from its trigger: a call, with its verbs,
    its route and the key Azure asks for, or a clock, with its schedule. A trigger of a kind
    this check does not read is said as such, and no rule can name it: it is red until the
    check learns it."""
    kind = str(trigger.get("type") or "").lower()
    if kind == "httptrigger":
        methods = trigger.get("methods")
        if isinstance(methods, list) and methods and all(isinstance(method, str) and method.strip() for method in methods):
            verbs = " or ".join(sorted(method.strip().upper() for method in methods))
        else:
            verbs = "any verb"
        route = trigger.get("route")
        route = route.strip() if isinstance(route, str) and route.strip() else f"{name}, its own name, because no route is set"
        level = trigger.get("authLevel")
        # A level that is not said is not taken as the usual one: the sentence then says so, and no rule matches it.
        asks = KEY_ASKED.get(str(level).strip().lower()) if isinstance(level, str) else None
        return f"a call: {verbs} {route}, {asks or f'and Azure does not say which key it asks for ({shown(level)})'}"
    if kind == "timertrigger":
        schedule = trigger.get("schedule")
        if not isinstance(schedule, str) or not schedule.strip():
            raise CannotRead(f"the Function {name} starts by a clock and came without its schedule")
        return f"a clock: {schedule.strip()}" + (", and each time the app starts" if trigger.get("runOnStartup") is True else "")
    return f"something this check does not read: {shown(trigger.get('type'))}"


def function_of(listed):
    """One Function as Azure Resource Manager lists it: its name, what starts it, what else it
    is bound to, and whether it is turned off. Nothing else of the answer is read: not its
    address, not its files and not its test data."""
    if not isinstance(listed, dict):
        raise CannotRead("a Function that is not an object")
    name = str(listed.get("name") or "").rsplit("/", 1)[-1].strip()
    held = listed.get("properties")
    config = held.get("config") if isinstance(held, dict) else None
    bindings = config.get("bindings") if isinstance(config, dict) else None
    if not name:
        raise CannotRead("a Function without a name")
    if not isinstance(bindings, list) or not all(isinstance(binding, dict) for binding in bindings):
        raise CannotRead(f"the Function {name} came without its bindings")
    triggers = [binding for binding in bindings if str(binding.get("type") or "").lower().endswith("trigger")]
    if len(triggers) != 1:
        raise CannotRead(f"the Function {name} has {len(triggers)} triggers, and this check reads exactly one")
    beside = sorted(
        f"{shown(binding.get('type'))} ({str(binding.get('direction') or 'no direction').lower()})"
        for binding in bindings if binding is not triggers[0] and not answers_the_call(binding))
    return name, started_by(name, triggers[0]), beside, held.get("isDisabled") is True


def check_functions(run_az, group, resources, rules, tally, say):
    """Each Function of each Function app, and what starts it. The rules name every Function
    with the sentence this check forms from its trigger, and a reason. A Function the rules do
    not name is red: a door, or a clock, that nobody decided. So is a door that asks for
    another key than the rules say, a Function that is bound to something beside what starts
    it, one that Azure says is turned off, and a rule that names a Function the app does not
    have. Only the bindings are read: no key comes back, and none is asked for."""
    named = {(entry["app"], entry["function"]): entry for entry in rules["access"][FUNCTIONS]}
    used = set()
    apps = sorted((str(resource.get("name")) for resource in resources if str(resource.get("type") or "").lower() == FUNCTION_APP),
                  key=str.lower)
    if not apps:
        say("  note: the resource group holds no Function app.")
    for app in apps:
        try:
            if not SITE_NAME.match(app):
                raise CannotRead("the name of the Function app is not one this check puts in a url")
            found = sorted((function_of(listed) for listed in pages(run_az, FUNCTIONS_OF.format(group=group, name=app))),
                           key=lambda function: function[0].lower())
        except CannotRead as error:
            tally.not_read(f"{app} | its Functions and what starts each", str(error))
            # What could not be read is not also said to be missing.
            used.update(key for key in named if key[0] == app)
            continue
        if not found:
            say(f"  note: {app} holds no Function.")
        for name, sentence, beside, off in found:
            line = f"{app} | {name} | started by {sentence}"
            entry = named.get((app, name))
            if entry is None:
                tally.differs(line, "the rules do not name this Function for this app")
                continue
            used.add((app, name))
            wrong = []
            if sentence != entry["startedBy"]:
                wrong.append(f"the rules say: {entry['startedBy']}")
            if beside:
                wrong.append(f"it is also bound to {', '.join(beside)}, and the rules name nothing beside what starts it")
            if off:
                wrong.append("Azure says that it is turned off")
            if wrong:
                tally.differs(line, "; ".join(wrong))
            else:
                tally.as_the_rules_say(f"{line} | the rules say why: {entry['why']}")
    for key in sorted(set(named) - used):
        entry = named[key]
        tally.differs(f"{entry['app']} | {entry['function']} | started by {entry['startedBy']}", "the rules name a Function the app does not have")


def list_of_words(held, name, what):
    """A list of the settings that holds words, or nothing. Anything else is not read as empty."""
    found = held.get(name)
    if found is None:
        return []
    if not isinstance(found, list) or not all(isinstance(one, str) and one.strip() for one in found):
        raise CannotRead(f"{what} that are not a list of words")
    return [one.strip() for one in found]


def part_of(held, name, what):
    """One part of the settings: an object, or nothing. Anything else is not read as nothing."""
    found = held.get(name)
    if found is None:
        return {}
    if not isinstance(found, dict):
        raise CannotRead(f"{what} that is not an object")
    return found


def other_providers(providers):
    """The providers beside Microsoft Entra ID that could sign a caller in: each that is not
    turned off and names an application of its own. Azure may list a provider nobody set,
    turned on and with nothing in it, and such a one signs nobody in."""
    found = []
    for name in sorted(providers):
        one = providers[name]
        if name == ENTRA or not isinstance(one, dict) or one.get("enabled") is False:
            continue
        registration = one.get("registration")
        named = isinstance(registration, dict) and any(isinstance(value, str) and value.strip() for value in registration.values())
        # The providers an organization adds itself come under one name, each by a name of its own,
        # with no registration at their top.
        if named or (name in ("customOpenIdConnectProviders", "openIdConnectProviders") and len(one) > 0):
            found.append(name if PROVIDER.match(name) else "a provider with a name this check does not print")
    return found


def caller_of(principal, names):
    """A caller of a door as the sentence says one: the twelve signs that stand for its object
    id, after the name the resource group gives the identity when it gives one, and after the
    word principal when it gives none. The signs are in every form, because they are what the
    door writes on the timeline for who signed in: with them a line of the timeline leads to
    this sentence, and without the object id."""
    key = str(principal or "").strip().lower()
    return f"{names[key]} ({fingerprint(key)})" if key in names else f"principal {fingerprint(key)}"


def asked_of_a_caller(settings, tenant, names):
    """What the built-in authentication of an app asks of a caller, as one sentence formed from
    its settings: nothing, when it is off, or a sign in with Microsoft Entra ID, and then for
    which tenant and how many audiences, what happens to a call without a token, which paths
    are outside, and who may call. `tenant` gives the tenant of the subscription, and is asked
    only when the settings name an issuer. A caller is said by twelve signs, after the name the
    resource group gives it when it gives one. No id is said. Everything that widens the door
    is in the sentence, so that it differs from any sentence the rules can say."""
    held = settings.get("properties") if isinstance(settings, dict) else None
    if not isinstance(held, dict):
        raise CannotRead("settings of the built-in authentication that are not an object")
    platform = part_of(held, "platform", "a platform part")
    on = platform.get("enabled")
    if on is None or on is False:
        return NO_SIGN_IN_ASKED
    if on is not True:
        raise CannotRead("settings that say whether the authentication is on in a way this check does not read")
    if platform.get("configFilePath") not in (None, ""):
        # The platform then takes its settings from a file inside the app, and what Azure
        # Resource Manager holds counts for nothing (Microsoft Learn, Configure authentication
        # in Azure App Service by using a configuration file, read 15 November 2026).
        return "a sign in whose settings are in a file inside the app, which this check does not read."
    providers = part_of(held, "identityProviders", "a list of providers")
    others = other_providers(providers)
    also = f" Also on: {', '.join(others)}." if others else ""
    entra = providers.get(ENTRA)
    if not isinstance(entra, dict) or entra.get("enabled") is False:
        return "a sign in that is on without Microsoft Entra ID." + (also or " No provider is named.")
    registration = part_of(entra, "registration", "a registration")
    client = registration.get("clientId")
    if not isinstance(client, str) or not client.strip():
        return "a sign in that is on and names no application of Microsoft Entra ID." + also
    client = client.strip().lower()
    issuer = ISSUER.match(str(registration.get("openIdIssuer") or "").strip())
    if issuer is None:
        where = "with an issuer this check does not read"
    elif issuer.group(1).lower() == tenant():
        where = "in this tenant"
    else:
        where = f"in another tenant ({fingerprint(issuer.group(1))})"
    validation = part_of(entra, "validation", "a validation part")
    more = [one for one in list_of_words(validation, "allowedAudiences", "audiences") if one.lower() not in (client, "api://" + client)]
    what = "for one application" + (f" and {len(more)} other audience(s)" if more else "")
    policy = part_of(validation, "defaultAuthorizationPolicy", "a policy")
    principals = part_of(policy, "allowedPrincipals", "a list of callers")
    identities = list_of_words(principals, "identities", "callers")
    groups = list_of_words(principals, "groups", "groups of callers")
    applications = list_of_words(policy, "allowedApplications", "applications")
    if not identities and not groups:
        callers = "Every identity of the tenant may call"
    elif [one.lower() for one in identities] == [NOBODY] and not groups:
        callers = "Nobody may call"
    else:
        callers = "Callers: " + ", ".join(sorted({caller_of(one, names) for one in identities}))
        if groups:
            callers += f"{', and ' if identities else ''}the members of {len(groups)} group(s)"
    if applications:
        callers += f", and only through {len(applications)} application(s) the settings name"
    check = part_of(held, "globalValidation", "a part on what is required")
    required, action = check.get("requireAuthentication"), check.get("unauthenticatedClientAction")
    if required is True and action == "Return401":
        outside = sorted(list_of_words(check, "excludedPaths", "paths outside"))
        refused = "is refused by the platform with 401" + ((", except to " + " and ".join(outside)) if outside else ", with no path outside")
    elif required in (None, False) and action == "AllowAnonymous":
        refused = "is let through to the code of the door"
    else:
        refused = f"gets an answer this check does not name (authentication required: {shown(required)}, the action: {shown(action)})"
    keeps = part_of(part_of(held, "login", "a login part"), "tokenStore", "a token store").get("enabled") is True
    sentence = (f"a sign in with Microsoft Entra ID, {where}, {what}: a call without a token {refused}. {callers}.{also}"
                + (" The app keeps tokens." if keeps else ""))
    # A path or an action is a word somebody typed. An id in it has no place in a log.
    return AN_ID.sub("(an id)", sentence)


def check_sign_in(run_az, group, resources, rules, names, tally, say):
    """What each Function app asks of a caller beside a key. The rules say one sentence for one
    app, with a reason, and it is held against the sentence this check forms from the settings
    of the built-in authentication of the app. An app the rules do not name is red, and so is
    an app that asks for something else than the rules say: a sign in that was turned off, one
    that was turned on, a caller that was added, a path that was put outside. The settings are
    read without their secrets, and no id is printed."""
    named = {entry["app"]: entry for entry in rules["access"][SIGN_IN]}
    used = set()
    apps = sorted((str(resource.get("name")) for resource in resources if str(resource.get("type") or "").lower() == FUNCTION_APP),
                  key=str.lower)
    if not apps:
        say("  note: the resource group holds no Function app.")
    known = []

    def tenant():
        """The tenant of the subscription, asked for once and only when a setting names an issuer."""
        if not known:
            answered = run_az(["account", "show", "--query", "tenantId"])
            if not isinstance(answered, str) or not AN_ID.fullmatch(answered.strip()):
                raise CannotRead("the tenant of the subscription did not come as an id")
            known.append(answered.strip().lower())
        return known[0]

    for app in apps:
        try:
            if not SITE_NAME.match(app):
                raise CannotRead("the name of the Function app is not one this check puts in a url")
            sentence = asked_of_a_caller(run_az(["rest", "--method", "get", "--url", AUTH_SETTINGS_OF.format(group=group, name=app)]), tenant, names)
        except CannotRead as error:
            tally.not_read(f"{app} | what it asks of a caller beside a key", str(error))
            # What could not be read is not also said to be missing.
            used.add(app)
            continue
        line = f"{app} | asks of a caller: {sentence}"
        entry = named.get(app)
        if entry is None:
            tally.differs(line, "the rules do not say what this app asks of a caller")
            continue
        used.add(app)
        if sentence != entry["asks"]:
            tally.differs(line, f"the rules say: {entry['asks']}")
        else:
            tally.as_the_rules_say(f"{line} | the rules say why: {entry['why']}")
    for app in sorted(set(named) - used):
        tally.differs(f"{app} | asks of a caller: {named[app]['asks']}", "the rules name a Function app the resource group does not have")
    say(SIGN_IN_NOT_READ_HERE)


def check_access(run_az, group, resources, rules, tally, say):
    names = {}
    for resource in resources:
        if resource.get("principalId"):
            names[str(resource["principalId"]).lower()] = f"identity of {resource.get('name')}"
    try:
        identities = run_az(["identity", "list", "-g", group, "--query", "[].{name:name, principalId:principalId}"])
        for identity in identities or []:
            if identity.get("principalId"):
                names[str(identity["principalId"]).lower()] = str(identity.get("name"))
    except CannotRead as error:
        tally.not_read("the managed identities of the resource group", str(error))

    # What a holder is: only a role assignment of Azure says it. The Cosmos account gives a
    # data role to an id and nothing more, so its part takes the kind from here.
    kinds = None
    say("ACCESS: who holds which role, at, above and below the resource group.")
    try:
        definitions = {
            str(definition.get("name") or "").lower(): (definition.get("properties") or {}).get("roleName")
            for definition in pages(run_az, ROLE_DEFINITIONS.format(group=group))}
        assignments = pages(run_az, ROLE_ASSIGNMENTS.format(group=group))
        if not assignments:
            raise CannotRead("no role assignment came back. An empty answer is not taken as fine")
    except CannotRead as error:
        tally.not_read("the role assignments", str(error))
    else:
        live, kinds = [], {}
        for assignment in assignments:
            held = assignment.get("properties") or {}
            role = role_of(held.get("roleDefinitionId"), definitions)
            if held.get("condition"):
                role += " (with a condition)"
            kinds.setdefault(str(held.get("principalId") or "").strip().lower(), held.get("principalType"))
            live.append((who_is(held.get("principalId"), held.get("principalType"), names), role, where(held.get("scope"), group)))
        hold_access(live, rules["access"]["roles"], tally)

    say("ACCESS TO THE DATA OF COSMOS: the roles the account itself gives.")
    if kinds is None:
        say(KIND_NOT_KNOWN)
        kinds = {}
    try:
        account = the_one(resources, COSMOS, group)
        listed = run_az([
            "cosmosdb", "sql", "role", "definition", "list", "-g", group, "-a", account,
            "--query", "[].{id:name, name:roleName, permissions:permissions}"])
        definitions = dict(COSMOS_BUILT_IN)
        definitions.update({str(d.get("id") or "").lower(): d.get("name") for d in listed or [] if d.get("name")})
        assignments = run_az([
            "cosmosdb", "sql", "role", "assignment", "list", "-g", group, "-a", account,
            "--query", "[].{principalId:principalId, role:roleDefinitionId, scope:scope}"])
    except CannotRead as error:
        tally.not_read("the data roles of the Cosmos account", str(error))
    else:
        live = [
            (who_is(held.get("principalId"), kinds.get(str(held.get("principalId") or "").strip().lower()), names),
             role_of(held.get("role"), definitions), where_in_cosmos(held.get("scope"), account))
            for held in assignments or []]
        if not live:
            say("  note: the account gives nobody a role on its data.")
        hold_access(live, rules["access"]["cosmosDataRoles"], tally)
        say("WHAT A ROLE OF THE COSMOS ACCOUNT ALLOWS: the roles the account defines itself.")
        hold_custom_roles(listed or [], rules["access"][CUSTOM_ROLES], tally, say)
    say("WHO AN APP SIGNS IN AS: the identity of each Function app and each Container App.")
    check_runs_as(run_az, group, resources, rules, tally, say)
    say("WHAT STARTS A FUNCTION: each Function of each Function app, a call or a clock, and the key Azure asks a call for.")
    check_functions(run_az, group, resources, rules, tally, say)
    say("WHAT A FUNCTION APP ASKS OF A CALLER BESIDE A KEY: a sign in, read from the settings of its built-in authentication.")
    check_sign_in(run_az, group, resources, rules, names, tally, say)
    say(NOT_READ_HERE)


def run(request, rules, group, run_az, say, evidence="gatehouseevidence"):
    say(f"DATA CHECK of the resource group {group}. Why: {request['reason']}")
    say(f"The rules allow the regions: {', '.join(rules['allowedRegions'])}.")
    tally = Tally(say)

    try:
        resources = run_az([
            "resource", "list", "-g", group,
            "--query", "[].{name:name, type:type, location:location, principalId:identity.principalId}"])
    except CannotRead as error:
        say(f"NOT READ: the resources of {group}: {error}")
        say("DATA CHECK: nothing could be read, so nothing is taken as fine.")
        return 1
    if not resources:
        say(f"NOT READ: the resource group {group} answered with no resource. An empty answer is not taken as fine.")
        return 1

    say(f"RESOURCES: {len(resources)}, each with its type and its region.")
    check_regions(resources, rules, tally, say)
    say("MODEL DEPLOYMENTS: where a prompt is processed.")
    check_deployments(run_az, group, resources, rules, tally, say)
    say("RETENTION: how long each store keeps what it holds.")
    check_retention(run_az, group, resources, rules, evidence, tally, say)
    say("KEYS: whether something else than an identity with a role opens a resource.")
    check_keys(run_az, group, resources, rules, evidence, tally, say)
    say("OLDEST TLS: the oldest version of TLS a caller may use.")
    check_tls(run_az, group, resources, rules, evidence, tally, say)
    say("NETWORK: from where each resource takes calls.")
    check_network(run_az, group, resources, rules, evidence, tally, say)
    check_access(run_az, group, resources, rules, tally, say)

    say(f"DATA CHECK: {tally.fine} line(s) as the rules say, {tally.differ} differ, {tally.unread} not read.")
    return 0 if tally.differ == 0 and tally.unread == 0 else 1


def request_of(argument):
    """The request of a run: the file a pull request changed, or the daily check of the schedule."""
    if argument == "--daily":
        return check_request({"reason": DAILY})
    return load_request(argument)


def main(argv):
    if len(argv) != 4:
        stop("usage: run_data_check.py ops/data-check.json|--daily rules/data-rules.json <resource group>")
    request = request_of(argv[1])
    rules = load_rules(argv[2])
    return run(request, rules, argv[3], az, print)


if __name__ == "__main__":
    sys.exit(main(sys.argv))

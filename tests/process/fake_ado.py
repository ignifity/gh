"""A small in memory fake of the Azure DevOps process API, for local tests.

It proves our script logic (what it reads, what it writes, that a second run
changes nothing). It does not prove Microsoft's real request shapes: the first
run against the real organization is a preview for that reason.
"""
from __future__ import annotations

import json
import re
import threading
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from urllib.parse import urlparse

PID = "11111111-1111-1111-1111-111111111111"
WP = f"/_apis/work/processes/{PID}"
RANK = {"Proposed": 0, "InProgress": 1, "Resolved": 2, "Completed": 3, "Removed": 4}

# The types of a rule as the service takes them: the values of the two enumerations in the REST
# reference (Microsoft Learn, Processes, Rules, Add, api-version 7.1), which have no dollar
# sign. The sample request on the same page spells them with one ("$when"), and the real
# service refused that spelling on 11 November 2026: status 400, "Error converting value
# \"$whenWas\" to type '...RuleConditionType'", and the same for "$disallowValue",
# "$whenValueIsDefined" and "$makeRequired". This fake refuses what the service refused, in
# the words the service used. Whether the service is as strict about upper and lower case is
# not known, so the fake takes only the exact values of the reference.
CONDITION_TYPES = (
    "when", "whenNot", "whenChanged", "whenNotChanged", "whenWas", "whenStateChangedTo", "whenStateChangedFromAndTo",
    "whenWorkItemIsCreated", "whenValueIsDefined", "whenValueIsNotDefined", "whenCurrentUserIsMemberOfGroup",
    "whenCurrentUserIsNotMemberOfGroup")
ACTION_TYPES = (
    "makeRequired", "makeReadOnly", "setDefaultValue", "setDefaultFromClock", "setDefaultFromCurrentUser",
    "setDefaultFromField", "copyValue", "copyFromClock", "copyFromCurrentUser", "copyFromField", "setValueToEmpty",
    "copyFromServerClock", "copyFromServerCurrentUser", "hideTargetField", "disallowValue")
MODELS = "Microsoft.TeamFoundation.WorkItemTracking.Process.WebApi.Models"

# The conditions the service knows when a rule is added. A second apply on 11 November 2026 sent
# "whenValueIsDefined", a value of the enumeration, spelled as the service reads it. The
# service answered 400: "VS1640105: Unrecognized value '$whenValueIsDefined' for property
# condition.conditionType." So the enumeration lists more than this door takes. What it takes
# is not written in the REST reference. These seven are the ones Microsoft's Terraform provider
# for Azure DevOps takes for a rule of a process. Its source names the five others as "not
# supported by the API", with the error this fake gives
# (github.com/microsoft/terraform-provider-azuredevops, resource_rule.go, read at commit
# cb06bdf of 29 October 2026). The sample answer of Rules, List in the REST reference holds
# 59 rules and uses only when, whenChanged, whenNotChanged and whenWas. Seen on the real
# service so far: "whenValueIsDefined" is refused. The other four that this list leaves out
# are refused here on the word of that source, not on a real answer.
RECOGNIZED_CONDITIONS = (
    "when", "whenNot", "whenChanged", "whenNotChanged", "whenWas",
    "whenCurrentUserIsMemberOfGroup", "whenCurrentUserIsNotMemberOfGroup")


def unrecognized_condition(body):
    """The answer of the service for the first condition it does not know, word for word as
    it answered on 11 November 2026, or nothing."""
    for condition in body.get("conditions") or []:
        kind = condition.get("conditionType")
        if kind not in RECOGNIZED_CONDITIONS:
            return {"$id": "1", "innerException": None,
                    "message": f"VS1640105: Unrecognized value '${kind}' for property condition.conditionType.",
                    "typeName": "Microsoft.Azure.Boards.WebApi.Common.FieldRuleModelValidationException, "
                                "Microsoft.Azure.Boards.WebApi.Common",
                    "typeKey": "FieldRuleModelValidationException", "errorCode": 0, "eventId": 3000}
    return None


def misplaced_refusal(body):
    """The page of Microsoft's Terraform provider says the action that refuses a value must be
    on the state and stand with a condition on the state the work item was in. A rule that
    breaks that is refused here. The words are this fake's own: the real answer was never seen."""
    for action in body.get("actions") or []:
        if action.get("actionType") != "disallowValue":
            continue
        on_the_state = action.get("targetField") == "System.State"
        was = [c for c in body.get("conditions") or []
               if c.get("conditionType") == "whenWas" and c.get("field") == "System.State"]
        if not on_the_state or not was:
            return {"message": "(fake of the service) disallowValue must be on System.State, with a whenWas condition on System.State"}
    return None


def rule_type_errors(body):
    """What the service says of each type of a rule it cannot read, or nothing."""
    errors = []
    for number, condition in enumerate(body.get("conditions") or []):
        if condition.get("conditionType") not in CONDITION_TYPES:
            errors.append(f"Error converting value \"{condition.get('conditionType')}\" to type '{MODELS}.RuleConditionType'. "
                          f"Path 'conditions[{number}].conditionType', line 1, position 0.")
    for number, action in enumerate(body.get("actions") or []):
        if action.get("actionType") not in ACTION_TYPES:
            errors.append(f"Error converting value \"{action.get('actionType')}\" to type '{MODELS}.RuleActionType'. "
                          f"Path 'actions[{number}].actionType', line 1, position 0.")
    return errors


def broken_rule(field_name):
    """What the real service answered, with status 400, to a new work item that breaks a rule
    which makes a field required, when it was asked to validate only (11 November 2026, the
    Finding type, the field Gatehouse Override Reason). It names the field by its display
    name. The script that printed the answer cut it after 300 characters, inside the list
    "RuleValidationErrors": what that list holds and what follows it was not seen, so the
    list is empty here and nothing follows it."""
    return {"$id": "1",
            "customProperties": {
                "FieldReferenceName": None, "FieldStatusFlags": "none",
                "ErrorMessage": f"TF401320: Rule Error for field {field_name}. Error code: Required, InvalidEmpty.",
                "FieldStatusCode": 0, "RuleValidationErrors": []}}


def as_given_back(rule, mark):
    """A rule as the service gives it back. Seen in the export of 11 November 2026: each rule
    says whether it is disabled, and an action that was sent with an empty value (the action
    that makes a field required) comes back with the value null. The empty value of a
    condition comes back empty. The types carry the mark of the spelling the store is set to."""
    return {**rule,
            "isDisabled": bool(rule.get("isDisabled", False)),
            "conditions": [{**c, "conditionType": mark + str(c.get("conditionType", "")).lstrip("$")}
                           for c in rule.get("conditions") or []],
            "actions": [{**a, "actionType": mark + str(a.get("actionType", "")).lstrip("$"), "value": a.get("value") or None}
                        for a in rule.get("actions") or []]}


def plain(kind):
    """A type of a rule without the dollar sign and in lower case, to compare by."""
    return str(kind or "").lstrip("$").lower()


class CannotTell(Exception):
    """The fake was asked something of the rule engine that it does not know."""


class Store:
    def __init__(self, with_engine_fields=True):
        self.process = {"typeId": PID, "name": "Gatehouse", "referenceName": "inherited.Gatehouse",
                        "customizationType": "inherited", "url": "x"}
        self.wits = {"Microsoft.VSTS.WorkItemTypes.Epic": {"name": "Epic", "customization": "system"}}
        self.fields = {}
        self.lists = {}
        self.workitems = {}
        self.revs = {}
        self.next_workitem_id = 100
        self.writes = []
        self.validations = []
        self.validate_saves = False  # a test sets it to see that a validation that saved is noticed
        self.member_of = set()  # the groups the user who calls is in, each as a rule names it
        # How the service spells the types of a rule when it gives one back. The real service
        # gave its rules back as it takes them ("plain") on 11 November 2026: the export of
        # that day holds "whenWas", "disallowValue", "whenNot" and "makeRequired". Every sample
        # answer of the REST reference spells them with the dollar sign ("dollar"), so the
        # tests still run both and the scripts read both.
        self.rule_spelling = "plain"
        self.refuse_rules = None  # a test sets a message: every rule that is added or changed is then refused with it
        self.next_id = 1
        if with_engine_fields:
            for name in ("Gatehouse Run ID", "Gatehouse Phase", "Gatehouse Approved By",
                         "Gatehouse Approved On", "Gatehouse Artifact"):
                ref = "Custom." + name.replace(" ", "")
                self.fields[ref] = {"name": name, "referenceName": ref, "type": "string"}

    def new_id(self):
        self.next_id += 1
        return f"id-{self.next_id}"

    def add_state(self, wit, body):
        """Like the real service: order is a position, later states shift down, and the whole
        list must stay in category order (Proposed, InProgress, Resolved, Completed)."""
        states = sorted(wit["states"].values(), key=lambda s: s["order"])
        new = {"id": self.new_id(), "customizationType": "custom", "hidden": False, **body}
        states.insert(max(0, min(len(states), body["order"] - 1)), new)
        ranks = [RANK[s["stateCategory"]] for s in states]
        if ranks != sorted(ranks):
            return None
        for position, state in enumerate(states, start=1):
            state["order"] = position
        wit["states"][new["name"]] = new
        return new

    def refusal(self, fields, to):
        """Like the real service, as far as the scripts need it: a rule of the card's type with
        the condition "the state was X" and the action "disallow the value Y for the state"
        refuses the move from X to Y. Only the exact type names of the REST reference count."""
        was = fields.get("System.State")
        for wit in self.wits.values():
            if wit["name"] != fields.get("System.WorkItemType"):
                continue
            for rule in wit.get("rules", []):
                if rule.get("isDisabled"):
                    continue
                conditions = rule.get("conditions") or []
                # A rule on who the current user is: one condition, "is not member of group".
                # It holds for a user who is not in the group the rule names. How the real
                # service names a group in a rule is not known here: any word stands for one.
                outside = len(conditions) == 1 and plain(conditions[0].get("conditionType")) == "whencurrentuserisnotmemberofgroup"
                if outside and conditions[0].get("value") in self.member_of:
                    continue
                if not outside and (not conditions or not all(
                        plain(c.get("conditionType")) == "whenwas" and c.get("field") == "System.State"
                        and c.get("value") == was for c in conditions)):
                    continue
                for action in rule.get("actions") or []:
                    if plain(action.get("actionType")) == "disallowvalue" and action.get("targetField") == "System.State" \
                            and action.get("value") == to:
                        return (f"TF401320: Rule Error for field State. The value '{to}' is not allowed "
                                f"(fake of the service; rule \"{rule['name']}\").")
        return None

    def required_and_empty(self, wit, fields):
        """Like the real service, as far as the scripts need it: a rule of the type whose
        conditions all hold for these fields and whose action makes a field required refuses a
        work item in which that field is empty. Two conditions are known here: the field is
        equal to a value ("when") and it is not ("whenNot"), where the empty value stands for
        a field without a value. The real service took "whenNot" with an empty value and held
        it this way on 11 November 2026. For any other condition this fake does not guess
        whether it holds for a new work item: it says so, and the caller fails. The refusal is
        the answer of the real service of that day, as far as it was seen (see broken_rule)."""
        for rule in wit.get("rules", []):
            if rule.get("isDisabled"):
                continue
            required = [action.get("targetField") for action in rule.get("actions") or []
                        if plain(action.get("actionType")) == "makerequired"]
            if not required:
                continue
            holds = True
            for condition in rule.get("conditions") or []:
                kind = plain(condition.get("conditionType"))
                if kind not in ("when", "whennot"):
                    raise CannotTell(f'whether the condition {condition.get("conditionType")} of the rule "{rule["name"]}" '
                                     "holds for a new work item")
                same = (fields.get(condition.get("field")) or "") == (condition.get("value") or "")
                holds = holds and (same if kind == "when" else not same)
            if holds:
                for target in required:
                    if not fields.get(target):
                        return broken_rule((wit["fields"].get(target) or {}).get("name") or target)
        return None

    def create_wit(self, body):
        ref = "Gatehouse." + body["name"]
        self.wits[ref] = {
            "name": body["name"], "referenceName": ref, "customization": "custom",
            "color": body.get("color"), "icon": body.get("icon"),
            "fields": {}, "rules": [],
            # The three states a new type starts with are its own, as on the real service: on
            # 11 November 2026 the script could delete the state Active of the new type Finding,
            # and it deletes only a state the service marks as custom. Before that day this fake
            # called them states of the system, which can only be hidden.
            "states": {
                "New": {"id": "s-new", "name": "New", "stateCategory": "Proposed", "color": "b2b2b2",
                        "customizationType": "custom", "hidden": False, "order": 1},
                "Active": {"id": "s-active", "name": "Active", "stateCategory": "InProgress", "color": "007acc",
                           "customizationType": "custom", "hidden": False, "order": 2},
                "Closed": {"id": "s-closed", "name": "Closed", "stateCategory": "Completed", "color": "339933",
                           "customizationType": "custom", "hidden": False, "order": 3},
            },
            "layout": {"pages": [{"id": "page-1", "label": "Details", "sections": [
                {"id": "Section1", "groups": []}, {"id": "Section2", "groups": []},
                {"id": "Section3", "groups": []}]}]},
        }
        return self.wits[ref]


STORE = Store()


class Handler(BaseHTTPRequestHandler):
    def log_message(self, *args):
        pass

    def reply(self, code, payload=None):
        # Without spaces, as the real service writes its answers (seen on 11 November 2026).
        raw = b"" if payload is None else json.dumps(payload, separators=(",", ":")).encode()
        self.send_response(code)
        self.send_header("Content-Type", "application/json")
        self.send_header("Content-Length", str(len(raw)))
        self.end_headers()
        self.wfile.write(raw)

    def handle_any(self, method):
        store = self.server.store
        path = urlparse(self.path).path
        length = int(self.headers.get("Content-Length") or 0)
        body = json.loads(self.rfile.read(length)) if length else None
        if method != "GET":
            store.writes.append((method, path))

        if path == "/_apis/work/processes" and method == "GET":
            return self.reply(200, {"value": [store.process]})
        if path == "/_apis/connectionData":
            return self.reply(200, {"authenticatedUser": {
                "id": "77777777-7777-7777-7777-777777777777",
                "providerDisplayName": "T. Tester"}})
        if path == "/Gatehouse/_apis/wit/wiql" and method == "POST":
            # The scripts ask for the work items of one type. A work item a test made without a
            # type is of every type, as before this fake knew the question.
            asked = re.search(r"\[System\.WorkItemType\] = '([^']+)'", body.get("query", ""))
            found = [i for i in sorted(store.workitems)
                     if not asked or store.workitems[i].get("System.WorkItemType", asked.group(1)) == asked.group(1)]
            return self.reply(200, {"workItems": [{"id": i} for i in found]})
        if path == "/_apis/wit/workitems" and method == "GET":
            query = dict(p.split("=", 1) for p in (urlparse(self.path).query or "").split("&") if "=" in p)
            wanted = [int(i) for i in query.get("ids", "").split("%2C") if i] or \
                     [int(i) for i in query.get("ids", "").split(",") if i]
            return self.reply(200, {"value": [
                {"id": i, "rev": store.revs.get(i, 1), "fields": dict(store.workitems[i])} for i in wanted]})
        single = re.fullmatch(r"/Gatehouse/_apis/wit/workitems/(\d+)", path)
        if single and method == "GET":
            item_id = int(single.group(1))
            if item_id not in store.workitems:
                return self.reply(404, {"message": "work item not found"})
            return self.reply(200, {"id": item_id, "rev": store.revs.get(item_id, 1), "fields": store.workitems[item_id]})
        if single and method == "PATCH":
            if self.headers.get("Content-Type") != "application/json-patch+json":
                return self.reply(400, {"message": "work item writes need application/json-patch+json"})
            item_id = int(single.group(1))
            if item_id not in store.workitems:
                return self.reply(404, {"message": "work item not found"})
            for op in body:
                if op["path"] == "/fields/System.State":
                    refused = store.refusal(store.workitems[item_id], op["value"])
                    if refused:
                        return self.reply(400, {"message": refused})
            if "validateOnly=true" in (urlparse(self.path).query or ""):
                store.validations.append((item_id, [op["value"] for op in body if op["path"] == "/fields/System.State"]))
                if not store.validate_saves:
                    return self.reply(200, {"id": item_id, "rev": store.revs.get(item_id, 1), "fields": store.workitems[item_id]})
            for op in body:
                store.workitems[item_id][op["path"].removeprefix("/fields/")] = op["value"]
            store.revs[item_id] = store.revs.get(item_id, 1) + 1
            return self.reply(200, {"id": item_id, "rev": store.revs[item_id], "fields": store.workitems[item_id]})
        if path == "/Gatehouse/_apis/wit/workitems/$AISystem" and method == "POST":
            if self.headers.get("Content-Type") != "application/json-patch+json":
                return self.reply(400, {"message": "work item writes need application/json-patch+json"})
            fields = {op["path"].removeprefix("/fields/"): op["value"] for op in body}
            store.next_workitem_id += 1
            store.workitems[store.next_workitem_id] = fields
            return self.reply(200, {"id": store.next_workitem_id, "fields": fields})
        new = re.fullmatch(r"/Gatehouse/_apis/wit/workitems/\$([^/]+)", path)
        if new and method == "POST":
            # Work Items - Create (Microsoft Learn, api-version 7.1). With validateOnly the
            # work item is validated and not saved. What the real service gives back for a
            # validation is not in the reference, so the scripts read the status alone. Seen
            # on 11 November 2026: 400 for a work item that breaks a rule, and the count of the
            # work items of the type stayed as it was.
            if self.headers.get("Content-Type") != "application/json-patch+json":
                return self.reply(400, {"message": "work item writes need application/json-patch+json"})
            wit = next((w for w in store.wits.values() if w["name"] == new.group(1)), None)
            if wit is None:
                return self.reply(404, {"message": f"(fake of the service) the project has no work item type {new.group(1)}"})
            fields = {op["path"].removeprefix("/fields/"): op["value"] for op in body}
            foreign = sorted(name for name in fields if not name.startswith("System.") and name not in wit["fields"])
            if foreign:
                return self.reply(400, {"message": f"(fake of the service) the type has no field {', '.join(foreign)}"})
            validation = "validateOnly=true" in (urlparse(self.path).query or "")
            if validation:
                store.validations.append((wit["name"], sorted(name for name in fields if name != "System.Title")))
            try:
                refused = store.required_and_empty(wit, fields)
            except CannotTell as what:
                return self.reply(501, {"message": f"(fake of the service) this fake cannot tell {what}"})
            if refused:
                return self.reply(400, refused)
            if validation and not store.validate_saves:
                return self.reply(200, {"id": 0, "rev": 0, "fields": fields})
            store.next_workitem_id += 1
            store.workitems[store.next_workitem_id] = {**fields, "System.WorkItemType": wit["name"], "System.State": "New"}
            return self.reply(200, {"id": store.next_workitem_id, "rev": 1, "fields": store.workitems[store.next_workitem_id]})
        if path == "/_apis/wit/fields":
            if method == "GET":
                return self.reply(200, {"value": list(store.fields.values())})
            store.fields[body["referenceName"]] = dict(body)
            return self.reply(200, body)
        if path == "/_apis/work/processes/lists":
            if method == "GET":
                return self.reply(200, {"value": [{"id": i, "name": v["name"], "type": v["type"]}
                                                  for i, v in store.lists.items()]})
            new_id = store.new_id()
            store.lists[new_id] = dict(body)
            return self.reply(200, {"id": new_id, **body})
        m = re.fullmatch(r"/_apis/work/processes/lists/([^/]+)", path)
        if m:
            if method == "PUT":
                store.lists[m[1]] = dict(body)
            return self.reply(200, {"id": m[1], **store.lists[m[1]]})

        if path == f"{WP}/behaviors":
            return self.reply(200, {"value": []})
        if path == f"{WP}/workItemTypes":
            if method == "GET":
                return self.reply(200, {"value": [
                    {k: v for k, v in w.items() if k in ("name", "referenceName", "customization", "color", "icon")}
                    | {"referenceName": ref} for ref, w in store.wits.items()]})
            made = store.create_wit(body)
            return self.reply(200, {"name": made["name"], "referenceName": made["referenceName"]})

        m = re.fullmatch(rf"{re.escape(WP)}/workItemTypes/([^/]+)/(fields|states|rules|layout)(/.*)?", path)
        if not m:
            return self.reply(404, {"message": f"no route {method} {path}"})
        wit, kind, rest = store.wits[m[1]], m[2], m[3] or ""

        if kind == "fields":
            if method == "GET":
                return self.reply(200, {"value": list(wit["fields"].values())})
            if method == "POST":
                if body["referenceName"] not in store.fields:
                    return self.reply(400, {"message": "unknown field"})
                wit["fields"][body["referenceName"]] = {
                    **store.fields[body["referenceName"]], "required": body["required"]}
                return self.reply(200, wit["fields"][body["referenceName"]])
            ref = rest.strip("/")
            wit["fields"][ref]["required"] = body["required"]
            return self.reply(200, wit["fields"][ref])
        if kind == "rules":
            if method == "GET":
                mark = "$" if store.rule_spelling == "dollar" else ""
                given = [as_given_back(rule, mark) for rule in wit["rules"]]
                return self.reply(200, {"count": len(given), "value": given})
            rule_id = rest.strip("/")
            if method in ("POST", "PUT"):
                if store.refuse_rules:
                    return self.reply(400, {"count": 1, "value": {"Message": store.refuse_rules}})
                errors = rule_type_errors(body)
                if errors:
                    return self.reply(400, {"count": 1, "value": {"Message": "\r\n".join(errors) + "\r\n"}})
                refused = unrecognized_condition(body) or misplaced_refusal(body)
                if refused:
                    return self.reply(400, refused)
            if method == "POST":
                if any(rule["name"].lower() == body["name"].lower() for rule in wit["rules"]):
                    return self.reply(400, {"message": "a rule with this name exists"})
                rule = {"id": store.new_id(), "customizationType": "custom", **body}
                wit["rules"].append(rule)
                return self.reply(200, rule)
            current = next((rule for rule in wit["rules"] if rule["id"] == rule_id), None)
            if current is None:
                return self.reply(404, {"message": "no such rule"})
            if method == "DELETE":
                wit["rules"].remove(current)
                return self.reply(204)
            if method == "PUT":
                if body.get("id") != rule_id:
                    return self.reply(400, {"message": "the id in the body must be the id of the rule"})
                current.update({key: value for key, value in body.items() if key != "id"})
                return self.reply(200, current)
        if kind == "states":
            if method == "GET":
                return self.reply(200, {"value": list(wit["states"].values())})
            if method == "POST":
                state = store.add_state(wit, body)
                if state is None:
                    return self.reply(400, {"message": "VS403085: You specified a state order that is invalid. "
                                                       "State should follow state category order of Proposed, "
                                                       "In Progress, Resolved, Completed."})
                return self.reply(200, state)
            sid = rest.strip("/")
            state = next(s for s in wit["states"].values() if s["id"] == sid)
            if method == "DELETE":
                del wit["states"][state["name"]]
                return self.reply(204)
            state.update(body)
            return self.reply(200, state)
        # layout
        if rest == "":
            return self.reply(200, wit["layout"])
        if rest == "/pages":
            page = {"id": store.new_id(), "label": body["label"], "sections": [
                {"id": "Section1", "groups": []}]}
            wit["layout"]["pages"].append(page)
            return self.reply(200, page)
        e = re.fullmatch(r"/pages/([^/]+)/sections/([^/]+)/groups/([^/]+)", rest)
        if e and method == "PATCH":
            for page in wit["layout"]["pages"]:
                for section in page["sections"]:
                    for group in section["groups"]:
                        if group["id"] == e[3]:
                            group.update({k: v for k, v in body.items() if k != "id"})
                            return self.reply(200, group)
        g = re.fullmatch(r"/pages/([^/]+)/sections/([^/]+)/groups", rest)
        if g:
            page = next(p for p in wit["layout"]["pages"] if p["id"] == g[1])
            section = next(s for s in page["sections"] if s["id"] == g[2])
            group = {"id": store.new_id(), "label": body["label"], "controls": body.get("controls", []),
                     "visible": body.get("visible")}  # like the real service: hidden unless asked
            section["groups"].append(group)
            return self.reply(200, group)
        cp = re.fullmatch(r"/groups/([^/]+)/controls/([^/]+)", rest)
        if cp and method == "PATCH":
            for page in wit["layout"]["pages"]:
                for section in page["sections"]:
                    for group in section["groups"]:
                        if group["id"] == cp[1]:
                            for control in group["controls"]:
                                if control["id"] == cp[2]:
                                    # like the real service: an edit replaces the control, unsent fields are lost
                                    keep = {k: control[k] for k in ("id", "controlType", "order") if k in control}
                                    control.clear()
                                    control.update(keep)
                                    control.update(body)
                                    return self.reply(200, control)
        c = re.fullmatch(r"/groups/([^/]+)/controls", rest)
        if c:
            for page in wit["layout"]["pages"]:
                for section in page["sections"]:
                    for group in section["groups"]:
                        if group["id"] == c[1]:
                            group["controls"].append(body)
                            return self.reply(200, body)
        return self.reply(404, {"message": f"no route {method} {path}"})

    def do_GET(self):
        self.handle_any("GET")

    def do_POST(self):
        self.handle_any("POST")

    def do_PATCH(self):
        self.handle_any("PATCH")

    def do_PUT(self):
        self.handle_any("PUT")

    def do_DELETE(self):
        self.handle_any("DELETE")


def start(store):
    server = ThreadingHTTPServer(("127.0.0.1", 0), Handler)
    server.store = store
    threading.Thread(target=server.serve_forever, daemon=True).start()
    return server, f"http://127.0.0.1:{server.server_address[1]}"

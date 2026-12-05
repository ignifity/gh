"""The published interfaces (interfaces/): the OpenAPI file of the doors and the schema of the
events. They are held against the code of the Intake (every door, its verb, its route and how
it is guarded), against themselves (every reference leads somewhere, nothing is left over),
against the standard validators, and the small check the pipeline uses is tested word by word.

The names inside a run record and the events the code builds are held against the same files
by the C# tests (tests/Gatehouse.Hub.Tests/InterfaceTests.cs)."""
import copy
import json
import os
import re
import sys
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "ops"))
sys.path.insert(0, str(Path(__file__).resolve().parent))  # for the records of test_ops_read

import interface_check  # noqa: E402

OPENAPI = interface_check.load(interface_check.OPENAPI)
EVENT = interface_check.load(interface_check.EVENT)
INTAKE = ROOT / "src" / "Gatehouse.Intake"
VERBS = ("get", "put", "post", "delete", "patch", "head", "options", "trace")

DOOR = re.compile(
    r'\[Function\("(?P<name>\w+)"\)\]\s*'
    r'public\s+async\s+Task<HttpResponseData>\s+\w+\(\s*'
    r'\[HttpTrigger\(AuthorizationLevel\.(?P<level>\w+),\s*"(?P<verb>\w+)",\s*Route\s*=\s*"(?P<route>[^"]+)"\)\]')


# A Function the host starts by a clock: no route, no key, no caller. So it is no door, and
# the OpenAPI file does not name it.
TIMER = re.compile(
    r'\[Function\("(?P<name>\w+)"\)\]\s*'
    r'public\s+async\s+Task\s+\w+\(\s*\[TimerTrigger\((?P<schedule>[\w.]+)\)\]\s+TimerInfo\s+\w+')


def sources_of_the_intake():
    for path in sorted(INTAKE.rglob("*.cs")):
        if "/bin/" in path.as_posix() or "/obj/" in path.as_posix():
            continue
        yield path.read_text(encoding="utf-8")


def doors_in_the_code():
    """Every HTTP door of the Intake as its source declares it: the name of the Function, the
    verb, the route and the authorization level. Returns the doors and how many Functions the
    source declares in all, so a Function this pattern does not read is noticed."""
    doors, declared = {}, 0
    for text in sources_of_the_intake():
        declared += len(re.findall(r"\[Function\(", text))
        for match in DOOR.finditer(text):
            doors[match["name"]] = (match["verb"], match["route"], match["level"])
    return doors, declared


def timers_in_the_code():
    """Every Function of the Intake that starts by a clock: its name and where its schedule is written."""
    return {match["name"]: match["schedule"] for text in sources_of_the_intake() for match in TIMER.finditer(text)}


def route_prefix():
    """The prefix the Functions host puts before every route: "api" unless host.json says otherwise."""
    host = json.loads((INTAKE / "host.json").read_text(encoding="utf-8"))
    return host.get("extensions", {}).get("http", {}).get("routePrefix", "api")


def path_of(route):
    """The route of a Function as an OpenAPI path: the prefix, and {name:kind} as {name}."""
    prefix = route_prefix()
    return ("/" + prefix if prefix else "") + "/" + re.sub(r"\{(\w+):\w+\}", r"{\1}", route)


def operations():
    """Every operation of the OpenAPI file by its operationId: (verb, path, operation)."""
    found = {}
    for path, item in OPENAPI["paths"].items():
        for verb, operation in item.items():
            if verb in VERBS:
                found.setdefault(operation.get("operationId"), []).append((verb, path, operation))
    return found


def references(node):
    """Every $ref under a node."""
    if isinstance(node, dict):
        for name, part in node.items():
            if name == "$ref":
                yield part
            else:
                yield from references(part)
    elif isinstance(node, list):
        for part in node:
            yield from references(part)


class TheDoors(unittest.TestCase):
    def test_the_pattern_reads_every_function_the_intake_declares(self):
        doors, declared = doors_in_the_code()
        timers = timers_in_the_code()
        self.assertEqual(len(doors) + len(timers), declared,
                         "a Function is declared in a form this test does not read: look at it and at the OpenAPI file")
        self.assertGreaterEqual(len(doors), 6)
        self.assertEqual(set(), set(doors) & set(timers))

    def test_the_one_function_that_is_no_door_is_the_daily_timer(self):
        # It takes no call, so nothing of it is in the OpenAPI file. What it asks the hub for
        # is in the schema of the events, and what the hub keeps of it is in the record of a check.
        self.assertEqual({"DailyWatch": "DailyWatch.Schedule"}, timers_in_the_code())
        self.assertNotIn("DailyWatch", operations())
        self.assertIn("watch", EVENT["properties"]["data"]["properties"]["reassessment"]["properties"])
        self.assertIn("watch", OPENAPI["components"]["schemas"]["Reassessment"]["properties"])

    def test_every_door_of_the_code_is_in_the_file_with_its_verb_and_its_path(self):
        doors, _ = doors_in_the_code()
        published = operations()
        for name, (verb, route, _level) in doors.items():
            self.assertIn(name, published, f"the door {name} is not in interfaces/openapi.json")
            self.assertEqual([(found_verb, path) for found_verb, path, _ in published[name]], [(verb, path_of(route))], name)

    def test_the_file_names_no_door_the_code_does_not_have(self):
        doors, _ = doors_in_the_code()
        self.assertEqual(sorted(operations()), sorted(doors))

    def test_each_operation_is_named_once(self):
        for name, found in operations().items():
            self.assertIsNotNone(name)
            self.assertEqual(len(found), 1, name)

    def test_a_door_the_host_guards_asks_for_the_function_key_and_the_open_one_for_the_hook_header(self):
        doors, _ = doors_in_the_code()
        published = operations()
        # A door the host guards takes its key alone, or its key and a sign in where the
        # organization asks for one (from version 0.15.0). Never a sign in without the key.
        guards = {"Function": [{"functionKey": []}, {"functionKey": [], "signIn": []}], "Anonymous": [{"serviceHookHeader": []}]}
        for name, (_verb, _route, level) in doors.items():
            self.assertIn(level, guards, f"{name} has an authorization level this test does not know")
            self.assertEqual(published[name][0][2].get("security"), guards[level], name)
        # Only the service hook is open to the host: it checks its own header.
        self.assertEqual([name for name, door in doors.items() if door[2] == "Anonymous"], ["ServiceHook"])

    def test_the_hook_header_is_the_one_the_code_checks(self):
        source = (INTAKE / "IntakeSettings.cs").read_text(encoding="utf-8")
        name = re.search(r'public const string HeaderName = "([^"]+)";', source).group(1)
        scheme = OPENAPI["components"]["securitySchemes"]["serviceHookHeader"]
        self.assertEqual((scheme["type"], scheme["in"], scheme["name"]), ("apiKey", "header", name))

    def test_the_function_key_travels_in_the_header_the_host_reads(self):
        scheme = OPENAPI["components"]["securitySchemes"]["functionKey"]
        self.assertEqual((scheme["type"], scheme["in"], scheme["name"]), ("apiKey", "header", "x-functions-key"))

    def test_the_sign_in_is_a_token_in_the_header_the_scripts_of_the_pipeline_send(self):
        self.assertEqual(sorted(OPENAPI["components"]["securitySchemes"]), ["functionKey", "serviceHookHeader", "signIn"])
        scheme = OPENAPI["components"]["securitySchemes"]["signIn"]
        self.assertEqual((scheme["type"], scheme["scheme"], scheme["bearerFormat"]), ("http", "bearer", "JWT"))
        for words in ("beside the Function key", "only where the organization turned the sign in on", "The prototype asks for it since 18 November 2026",
                      "The door of the service hook never asks for it"):
            self.assertIn(words, scheme["description"])
        sender = (ROOT / "ops" / "door_sign_in.py").read_text(encoding="utf-8")
        self.assertIn('return {"Authorization": "Bearer " + self.token}', sender)

    def test_a_door_that_can_ask_for_a_sign_in_says_what_it_answers_without_one_and_to_a_caller_that_is_not_on_the_list(self):
        doors, _ = doors_in_the_code()
        published = operations()
        for name, (_verb, _route, level) in doors.items():
            answers = published[name][0][2]["responses"]
            if level == "Function":
                self.assertIn("no identity signed in for the call", answers["401"]["description"], name)
                self.assertIn("is not on the list of callers", answers["403"]["description"], name)
            else:
                self.assertNotIn("403", answers, name)
                self.assertNotIn("sign in", answers["401"]["description"], name)
        # The line of text the door itself answers with is the one the code holds.
        source = (INTAKE / "DoorSignIn.cs").read_text(encoding="utf-8")
        self.assertIn('"This door asks for a sign in with Microsoft Entra ID beside its key, and no identity signed in for this call."', source)

    def test_who_signed_in_stands_in_the_place_of_the_id_of_who_asked_as_the_door_writes_it(self):
        person = OPENAPI["components"]["schemas"]["Person"]
        for words in ("the word principal and twelve signs", "first twelve hexadecimal signs of the SHA-256 of the object id of the identity in small letters",
                      "cannot be read back"):
            self.assertIn(words, person["properties"]["id"]["description"])
        self.assertIn("who signed in (from version 0.15.0)", person["description"])
        asked = EVENT["properties"]["data"]["properties"]["requested_by"]
        self.assertIn("who signed in: the word principal and twelve signs", asked["description"])
        self.assertEqual(asked["properties"]["id"], {"type": ["string", "null"]})
        source = (INTAKE / "DoorSignIn.cs").read_text(encoding="utf-8")
        self.assertIn('"principal " + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(objectId.Trim().ToLowerInvariant())))[..12].ToLowerInvariant()',
                      source)
        page = (ROOT / "interfaces" / "README.md").read_text(encoding="utf-8")
        for words in ("## Sign in at a door", "The prototype asks for it since 18 November 2026", "`requestedBy.id` on a record, `requested_by.id` on an event",
                      "A call with no token is answered 401. A call of an identity that is not on the list is answered 403.",
                      "`rules/data-rules.json`, `access.signIn`"):
            self.assertIn(words, page)
        # The sign in is on in the prototype since 18 November 2026. No page of the interface says that it is not built,
        # or that the prototype does not ask for it.
        self.assertNotIn("does not ask for it yet", page)
        # The page says it in two places: where it says who may call, and in the part on the sign in.
        self.assertEqual(page.count("The prototype asks for it since 18 November 2026"), 2)
        self.assertNotIn("does not ask for it yet", json.dumps(OPENAPI))
        self.assertNotIn("not built yet", page)
        self.assertNotIn("not built", OPENAPI["components"]["securitySchemes"]["functionKey"]["description"])
        self.assertNotIn("not built", OPENAPI["info"]["description"])

    def test_each_part_of_a_path_in_braces_is_a_parameter_of_the_right_kind(self):
        doors, _ = doors_in_the_code()
        published = operations()
        for name, (_verb, route, _level) in doors.items():
            operation = published[name][0][2]
            in_path = {parameter["name"]: parameter for parameter in operation.get("parameters", []) if parameter["in"] == "path"}
            in_route = dict(re.findall(r"\{(\w+)(?::(\w+))?\}", route))
            self.assertEqual(sorted(in_path), sorted(in_route), name)
            for parameter, kind in in_route.items():
                self.assertTrue(in_path[parameter]["required"], f"{name} {parameter}")
                self.assertEqual(in_path[parameter]["schema"]["type"], "integer" if kind == "long" else "string", f"{name} {parameter}")

    def test_the_switches_of_a_door_are_the_ones_its_code_reads(self):
        published = operations()
        for name in published:
            path = next(file for file in INTAKE.rglob("*.cs") if f'[Function("{name}")]' in file.read_text(encoding="utf-8"))
            read = set(re.findall(r'\.Get\("(\w+)"\)', path.read_text(encoding="utf-8")))
            in_query = {parameter["name"] for parameter in published[name][0][2].get("parameters", []) if parameter["in"] == "query"}
            self.assertLessEqual(in_query, read, f"{name}: the file names a switch its code does not read")
        # The two read doors and the indexer share no file with a door that reads another switch.
        self.assertEqual(
            {parameter["name"] for parameter in published["ReadLatestAssessment"][0][2]["parameters"] if parameter["in"] == "query"},
            {"approved", "evidence"})
        self.assertEqual(
            {parameter["name"] for parameter in published["ReadRun"][0][2]["parameters"] if parameter["in"] == "query"}, {"evidence"})
        self.assertEqual(
            {parameter["name"] for parameter in published["IndexStandards"][0][2]["parameters"] if parameter["in"] == "query"}, {"publish"})


class TheFile(unittest.TestCase):
    def test_it_is_openapi_3_1(self):
        self.assertEqual(OPENAPI["openapi"], "3.1.0")
        self.assertTrue(OPENAPI["info"]["title"] and OPENAPI["info"]["version"])

    def test_the_version_of_the_file_is_the_newest_one_the_page_names(self):
        # A name that is added to a record raises the version (interfaces/README.md, at its
        # end), and the page says from which version a record holds the name. So the newest
        # version the page names is the version of the file: a name that is added with the
        # version left as it was, or a version that is raised and not written down, is seen here.
        page = (ROOT / "interfaces" / "README.md").read_text(encoding="utf-8")
        named = re.findall(r"from version (\d+)\.(\d+)\.(\d+)", page)
        self.assertGreater(len(named), 5, "the page names the versions in which a record got a name")
        newest = max(tuple(int(part) for part in version) for version in named)
        self.assertEqual(OPENAPI["info"]["version"], ".".join(str(part) for part in newest))

    def test_every_reference_leads_somewhere(self):
        for reference in references(OPENAPI):
            self.assertIsInstance(interface_check.resolve(reference, OPENAPI), dict, reference)
        for reference in references(EVENT):
            self.assertIsInstance(interface_check.resolve(reference, EVENT), dict, reference)

    def test_no_schema_is_left_over(self):
        used = {reference.rsplit("/", 1)[1] for reference in references(OPENAPI)}
        self.assertEqual(sorted(set(OPENAPI["components"]["schemas"]) - used), [])

    def test_every_answer_says_what_it_is(self):
        for name, found in operations().items():
            for status, answer in found[0][2]["responses"].items():
                content = answer.get("content", {})
                self.assertTrue(answer.get("description"), f"{name} {status}")
                if status in ("401", "403"):
                    # A refusal for a missing key or header has no body. What the platform writes when
                    # it refuses a caller that did not sign in, or is not on the list, is not ours to say.
                    self.assertEqual(content, {}, f"{name} {status}")
                    continue
                self.assertEqual(len(content), 1, f"{name} {status}")
                kind, body = next(iter(content.items()))
                self.assertEqual(kind, "application/json" if status in ("200", "202") and name != "ServiceHook" else "text/plain", f"{name} {status}")
                self.assertIn("schema", body, f"{name} {status}")

    def test_every_door_says_what_it_answers_to_a_caller_without_its_key_or_its_header(self):
        for name, found in operations().items():
            self.assertIn("401", found[0][2]["responses"], name)

    def test_every_word_of_the_schemas_is_one_the_check_reads(self):
        # The check stops on a word it does not read, so walking every schema with a value that
        # reaches every part is the proof. Here: each named schema is read without an error.
        for name, schema in OPENAPI["components"]["schemas"].items():
            interface_check.problems(None, schema, OPENAPI)
            for part in self.parts(schema):
                self.assertFalse(set(part) - interface_check.CHECKED - interface_check.DESCRIBES_ONLY, name)
        for part in self.parts(EVENT):
            self.assertFalse(set(part) - interface_check.CHECKED - interface_check.DESCRIBES_ONLY)

    def parts(self, schema):
        """Every schema inside a schema, itself included."""
        yield schema
        for name in ("properties",):
            for part in schema.get(name, {}).values():
                yield from self.parts(part)
        for name in ("items", "additionalProperties"):
            if isinstance(schema.get(name), dict):
                yield from self.parts(schema[name])
        for name in ("anyOf", "oneOf"):
            for part in schema.get(name, []):
                yield from self.parts(part)

    def test_a_run_record_and_what_it_holds_name_every_part(self):
        # A closed schema: a name the interface does not hold is a difference, so the read of a
        # live record notices a part nobody wrote down.
        closed = [
            "RunRecord", "Person", "Finding", "Usage", "ScopeDecision", "ScopeClause", "ApprovalBinding", "Decision", "Override",
            "FindingItems", "FindingItemRef", "Evaluation", "Reassessment", "SystemCheck", "InstrumentChange", "ChangedItem",
            "EvaluationAsk", "ReassessmentAsk", "EvaluationAsked", "ReassessmentAsked", "IndexReport", "DocumentReport", "ChunkText",
        ]
        for name in closed:
            self.assertIs(OPENAPI["components"]["schemas"][name].get("additionalProperties"), False, name)
        self.assertIs(EVENT["properties"]["data"]["additionalProperties"], False)
        # The envelope is open on purpose: CloudEvents allows other attributes.
        self.assertNotIn("additionalProperties", EVENT)

    def test_the_event_is_a_cloudevent_1_0(self):
        self.assertEqual(EVENT["properties"]["specversion"], {"const": "1.0"})
        self.assertEqual(EVENT["required"], ["specversion", "id", "type", "source", "subject", "time", "data"])
        self.assertEqual(EVENT["$schema"], "https://json-schema.org/draft/2020-12/schema")

    def test_the_interfaces_hold_no_secret_and_no_address_of_a_person(self):
        for path in (interface_check.OPENAPI, interface_check.EVENT, ROOT / "interfaces" / "README.md"):
            text = path.read_text(encoding="utf-8")
            self.assertIsNone(re.search(r"[\w.+-]+@[\w-]+\.[\w.]+", text), path.name)
            self.assertIsNone(re.search(r"(?i)(sig=|code=[A-Za-z0-9_-]{20,}|AccountKey=|SharedAccessKey=)", text), path.name)


class TheStandardValidators(unittest.TestCase):
    """The two files held against the validators everybody uses. CI installs them (ci.yml); on
    a machine without them these tests are skipped, and in CI a missing one is a failure."""

    @classmethod
    def setUpClass(cls):
        try:
            import jsonschema  # noqa: F401
            import openapi_spec_validator  # noqa: F401
            import referencing  # noqa: F401
        except ImportError as missing:
            if os.environ.get("CI"):
                raise AssertionError(f"CI must install the standard validators: {missing}") from missing
            raise unittest.SkipTest(f"the standard validators are not installed here: {missing}")

    def test_the_openapi_file_is_valid_openapi_3_1(self):
        from openapi_spec_validator import OpenAPIV31SpecValidator
        errors = [f"{'/'.join(str(step) for step in error.absolute_path)}: {error.message}"
                  for error in OpenAPIV31SpecValidator(OPENAPI).iter_errors()]
        self.assertEqual(errors, [])

    def test_the_event_schema_and_every_named_schema_are_valid_json_schema_2020_12(self):
        from jsonschema import Draft202012Validator
        Draft202012Validator.check_schema(EVENT)
        for schema in OPENAPI["components"]["schemas"].values():
            Draft202012Validator.check_schema(schema)

    def standard(self, name):
        from jsonschema import Draft202012Validator
        from referencing import Registry, Resource
        from referencing.jsonschema import DRAFT202012
        registry = Registry().with_resource("urn:gatehouse", Resource(contents=OPENAPI, specification=DRAFT202012))
        return Draft202012Validator({"$ref": f"urn:gatehouse#/components/schemas/{name}"}, registry=registry)

    def test_the_small_check_and_the_standard_validator_agree(self):
        # The pipeline uses the small check, so it must say yes and no where the standard says
        # yes and no. A full record, then the same record broken in one place at a time.
        from test_ops_read import DECISION, record, scope_decision
        clause = {"id": "directive/5-1/v1", "kind": "condition", "answer": "no", "votes": ["no", "no", "yes"], "evidence": "",
                  "confidence": "low", "explanation": "A reason."}
        whole = record(
            4, decision=DECISION, usage={"calls": 9, "inputTokens": 100, "outputTokens": 20},
            scope=[scope_decision(["Directive on Automated Decision-Making"], "no", judged=False, votes=None, clauses=[clause])],
            binding={"registrationSha256": "a" * 64, "evidenceSha256": "b" * 64, "approvalHash": "c" * 64},
            findingItems={"onBoard": True, "items": [{"findingId": "f2", "workItemId": 500}], "closed": [480]},
            reassessment=None)
        broken = []

        def breaks(change):
            held = copy.deepcopy(whole)
            change(held)
            broken.append(held)

        breaks(lambda held: held.pop("state"))
        breaks(lambda held: held.update(state="Done"))
        breaks(lambda held: held.update(workItemId="4"))
        breaks(lambda held: held.update(workItemId=True))
        breaks(lambda held: held.update(id="run-XYZ"))
        # Not here: an id with a line break at its end. The standard validator in Python lets
        # it through (its $ also stands before a last line break) and the small check does
        # not, which is what JSON Schema means. TheCheck holds that case.
        breaks(lambda held: held.update(more=1))
        breaks(lambda held: held["findings"][0].update(result="fine"))
        breaks(lambda held: held["findings"][1].pop("citation"))
        breaks(lambda held: held["findings"].append("a finding"))
        breaks(lambda held: held["decision"].update(by="R. Reviewer"))
        breaks(lambda held: held["decision"]["overrides"][0].update(reason="the text of a reason"))
        breaks(lambda held: held["scope"][0]["clauses"][0].update(votes=["no", None, "yes"]))
        breaks(lambda held: held["scope"][0].update(judged="no"))
        breaks(lambda held: held["findingItems"].update(closed=["480"]))
        breaks(lambda held: held.update(requestedBy={"name": "O. Owner"}))
        breaks(lambda held: held.update(createdAt=None))
        breaks(lambda held: held["usage"].update(calls=1.5))

        standard = self.standard("RunRecord")
        self.assertEqual(list(standard.iter_errors(whole)), [])
        self.assertEqual(interface_check.record_problems(whole, OPENAPI), [])
        for number, held in enumerate(broken):
            self.assertTrue(list(standard.iter_errors(held)), f"the standard validator accepts broken record {number}")
            self.assertTrue(interface_check.record_problems(held, OPENAPI), f"the small check accepts broken record {number}")

    def test_the_two_agree_on_requests_too(self):
        from jsonschema import Draft202012Validator  # noqa: F401
        standard = self.standard("EvaluationAsk")
        schema, document = interface_check.component("EvaluationAsk", OPENAPI)
        good = {"workItemId": 4, "promptVersion": "assessment-v11", "snapshotId": "snap-c120d96906c924b8", "label": "ops-1/4/1"}
        asks = [
            good, dict(good, requestedBy="a workflow"), {**{name: value for name, value in good.items() if name != "workItemId"}, "entry": "fee-exemption-screener"},
            dict(good, entry="fee-exemption-screener"), {name: value for name, value in good.items() if name != "workItemId"},
            dict(good, workItemId=0), dict(good, snapshotId="snap-1"), dict(good, label=""), dict(good, label="x" * 81),
            dict(good, requestedBy=""), dict(good, requestedBy="x" * 121), dict(good, more=True), dict(good, promptVersion="../x"),
        ]
        for ask in asks:
            self.assertEqual(
                not list(standard.iter_errors(ask)), not interface_check.problems(ask, schema, document), ask)
        self.assertEqual([not interface_check.problems(ask, schema, document) for ask in asks], [True, True, True] + [False] * 10)

    def test_the_two_agree_on_a_results_file_and_on_a_delivery_of_one(self):
        result = {"measure": "test-set-accuracy", "value": 92.5, "sample": 1200}
        good = {"measuredOn": "2026-11-10", "producedBy": "The test run of November", "results": [result]}
        files = [
            good,
            dict(good, results=[{"measure": "a", "value": -0.5}] + [{"measure": f"m-{number}", "value": number} for number in range(199)]),
            {name: value for name, value in good.items() if name != "measuredOn"},
            dict(good, measuredOn="10 November 2026"), dict(good, measuredOn=20261110),
            dict(good, producedBy=""), dict(good, producedBy="x" * 201), dict(good, producedBy=None),
            dict(good, results=[]), dict(good, results=[dict(result, measure=f"m-{number}") for number in range(201)]),
            dict(good, results=result), dict(good, results=[dict(result, value="92.5")]),
            dict(good, results=[dict(result, measure="Test Set Accuracy")]), dict(good, results=[dict(result, measure="a" * 61)]),
            dict(good, results=[dict(result, sample=-1)]), dict(good, results=[dict(result, sample=None)]),
            dict(good, results=[dict(result, sample="1200")]), dict(good, results=[{"measure": "a"}]),
            dict(good, results=[dict(result, approved=True)]), dict(good, approved=True),
        ]
        standard = self.standard("MeasuresFile")
        schema, document = interface_check.component("MeasuresFile", OPENAPI)
        for file in files:
            self.assertEqual(not list(standard.iter_errors(file)), not interface_check.problems(file, schema, document), file)
        self.assertEqual([not interface_check.problems(file, schema, document) for file in files], [True, True] + [False] * 18)

        ask = {"workItemId": 3, "label": "ops-77.2", "results": good}
        asks = [
            ask, dict(ask, requestedBy="results workflow, run 77"),
            {name: value for name, value in ask.items() if name != "label"}, dict(ask, label=""), dict(ask, label="x" * 81), dict(ask, label="a<b>"),
            dict(ask, workItemId=0), dict(ask, results=files[2]), dict(ask, state="Approved"), dict(ask, requestedBy="x" * 121),
        ]
        standard = self.standard("ResultsAsk")
        schema, document = interface_check.component("ResultsAsk", OPENAPI)
        for one in asks:
            self.assertEqual(not list(standard.iter_errors(one)), not interface_check.problems(one, schema, document), one)
        self.assertEqual([not interface_check.problems(one, schema, document) for one in asks], [True, True] + [False] * 8)


class TheWorkflowOfCi(unittest.TestCase):
    def test_ci_installs_the_standard_validators_at_fixed_versions_before_the_tests(self):
        workflow = (ROOT / ".github" / "workflows" / "ci.yml").read_text(encoding="utf-8")
        self.assertRegex(workflow, r"python -m pip install openapi-spec-validator==\d+\.\d+\.\d+ jsonschema==\d+\.\d+\.\d+ openpyxl==\d+\.\d+\.\d+\n")
        self.assertLess(
            workflow.index("python -m pip install openapi-spec-validator=="),
            workflow.index("python -m unittest discover -s tests/process"))


class TheCheck(unittest.TestCase):
    """The small check, word by word."""

    def said(self, value, schema, document=None):
        return interface_check.problems(value, schema, document or {})

    def test_a_kind(self):
        self.assertEqual(self.said("a", {"type": "string"}), [])
        self.assertEqual(self.said(1, {"type": "string"}), ["$: is integer, and the interface says string"])
        self.assertEqual(self.said(None, {"type": ["string", "null"]}), [])
        self.assertEqual(self.said(1.5, {"type": ["string", "null"]}), ["$: is number, and the interface says string or null"])

    def test_true_is_not_a_number_and_a_whole_number_is_a_number(self):
        self.assertTrue(self.said(True, {"type": "integer"}))
        self.assertTrue(self.said(True, {"type": "number"}))
        self.assertEqual(self.said(3, {"type": "number"}), [])
        self.assertTrue(self.said(3.5, {"type": "integer"}))
        self.assertEqual(self.said(False, {"type": "boolean"}), [])

    def test_a_wrong_kind_is_said_once_and_its_parts_are_not_looked_at(self):
        schema = {"type": "object", "required": ["a"], "properties": {"a": {"type": "string"}}}
        self.assertEqual(self.said([1], schema), ["$: is array, and the interface says object"])

    def test_required_names_and_names_the_interface_does_not_hold(self):
        schema = {"type": "object", "required": ["a", "b"], "properties": {"a": {"type": "string"}, "b": {"type": "integer"}},
                  "additionalProperties": False}
        self.assertEqual(self.said({"a": "x", "b": 1}, schema), [])
        self.assertEqual(self.said({"a": "x", "c": 1}, schema), ['$: has no "b"', '$: holds "c", which the interface does not name'])
        self.assertEqual(self.said({"a": 1, "b": 1}, schema), ["$.a: is integer, and the interface says string"])

    def test_an_open_object_holds_what_it_likes_and_a_map_holds_values_of_one_kind(self):
        self.assertEqual(self.said({"c": 1}, {"type": "object", "properties": {}}), [])
        counts = {"type": "object", "additionalProperties": {"type": "integer"}}
        self.assertEqual(self.said({"judge": 3}, counts), [])
        self.assertEqual(self.said({"judge": "3"}, counts), ["$.judge: is string, and the interface says integer"])

    def test_each_item_of_a_list(self):
        schema = {"type": "array", "items": {"type": "string", "enum": ["yes", "no"]}}
        self.assertEqual(self.said(["yes", "no"], schema), [])
        self.assertEqual(self.said(["yes", "maybe", 1], schema), [
            '$[1]: "maybe" is not one of "yes", "no"', "$[2]: is integer, and the interface says string"])

    def test_one_word_and_one_of_a_list_of_words(self):
        self.assertEqual(self.said("1.0", {"const": "1.0"}), [])
        self.assertEqual(self.said("1.1", {"const": "1.0"}), ['$: is "1.1", and the interface says "1.0"'])
        self.assertEqual(self.said("no", {"enum": ["yes", "no"]}), [])

    def test_a_pattern_holds_to_the_end_of_the_text(self):
        schema = {"type": "string", "pattern": "^snap-[0-9a-f]{16}$"}
        self.assertEqual(self.said("snap-c120d96906c924b8", schema), [])
        self.assertTrue(self.said("snap-c120d96906c924b8\n", schema))
        self.assertTrue(self.said("snap-C120D96906C924B8", schema))
        # A pattern that is not held to both ends is looked for anywhere, as JSON Schema says.
        self.assertEqual(self.said("the run-1 of them", {"type": "string", "pattern": "run-[0-9]"}), [])

    def test_lengths_and_the_least_number(self):
        text = {"type": "string", "minLength": 1, "maxLength": 3}
        self.assertEqual(self.said("abc", text), [])
        self.assertEqual(self.said("", text), ["$: is shorter than 1 character(s)"])
        self.assertEqual(self.said("abcd", text), ["$: is longer than 3 character(s)"])
        self.assertEqual(self.said(1, {"type": "integer", "minimum": 1}), [])
        self.assertEqual(self.said(0, {"type": "integer", "minimum": 1}), ["$: 0 is under 1"])

    def test_a_reference_is_followed_inside_the_file(self):
        document = {"components": {"schemas": {"Person": {"type": "object", "required": ["name"], "properties": {"name": {"type": "string"}}}}}}
        self.assertEqual(self.said({"name": "R. Reviewer"}, {"$ref": "#/components/schemas/Person"}, document), [])
        self.assertEqual(self.said({}, {"$ref": "#/components/schemas/Person"}, document), ['$: has no "name"'])
        with self.assertRaises(ValueError) as nothing:
            self.said({}, {"$ref": "#/components/schemas/Nobody"}, document)
        self.assertIn("names nothing in the file", str(nothing.exception))
        # A reference that leaves the file is never followed, and the error says that.
        with self.assertRaises(ValueError) as outside:
            self.said({}, {"$ref": "https://example.invalid/schema.json"}, document)
        self.assertIn("leaves the file", str(outside.exception))

    def test_this_or_null_says_where_the_value_differs(self):
        document = {"components": {"schemas": {"Person": {"type": "object", "required": ["name"], "properties": {"name": {"type": "string"}}}}}}
        schema = {"anyOf": [{"$ref": "#/components/schemas/Person"}, {"type": "null"}]}
        self.assertEqual(self.said(None, schema, document), [])
        self.assertEqual(self.said({"name": "x"}, schema, document), [])
        self.assertEqual(self.said({"name": 1}, schema, document), ["$.name: is integer, and the interface says string"])

    def test_any_of_several_forms(self):
        schema = {"anyOf": [{"type": "string"}, {"type": "integer"}]}
        self.assertEqual(self.said("a", schema), [])
        self.assertEqual(self.said(1, schema), [])
        self.assertEqual(self.said([], schema), [
            "$: fits none of the 2 forms the interface allows (the first: $: is array, and the interface says string)"])

    def test_exactly_one_of_several_forms(self):
        schema = {"type": "object", "oneOf": [{"required": ["a"]}, {"required": ["b"]}]}
        self.assertEqual(self.said({"a": 1}, schema), [])
        self.assertEqual(self.said({"b": 1}, schema), [])
        self.assertEqual(self.said({}, schema), ["$: fits 0 of the 2 forms the interface allows, and must fit exactly one"])
        self.assertEqual(self.said({"a": 1, "b": 1}, schema), ["$: fits 2 of the 2 forms the interface allows, and must fit exactly one"])

    def test_how_many_items_a_list_holds(self):
        schema = {"type": "array", "minItems": 1, "maxItems": 3}
        self.assertEqual(self.said([1], schema), [])
        self.assertEqual(self.said([1, "two", None], schema), [])
        self.assertEqual(self.said([], schema), ["$: has fewer than 1 item(s)"])
        self.assertEqual(self.said([1, 2, 3, 4], schema), ["$: has more than 3 item(s)"])
        # The count is said, and each item is still held against its own schema.
        self.assertEqual(self.said([1, 2, "x"], {"type": "array", "maxItems": 2, "items": {"type": "integer"}}), [
            "$: has more than 2 item(s)", "$[2]: is string, and the interface says integer"])
        # A count says nothing about a value that is not a list.
        self.assertEqual(self.said("abcd", {"minItems": 9, "maxItems": 1}), [])

    def test_a_word_the_check_does_not_read_stops_it(self):
        with self.assertRaises(ValueError) as stopped:
            self.said(3, {"type": "integer", "multipleOf": 3})
        self.assertIn("multipleOf", str(stopped.exception))
        with self.assertRaises(ValueError):
            self.said({"a": 1}, {"type": "object", "properties": {"a": {"not": {}}}})

    def test_the_words_that_only_describe_are_passed_over(self):
        schema = {"type": "string", "description": "d", "title": "t", "format": "date-time", "default": "x", "summary": "s",
                  "$schema": "https://json-schema.org/draft/2020-12/schema", "$id": "urn:x"}
        self.assertEqual(self.said("not a date", schema), [])

    def test_a_record_and_an_event_are_held_against_the_files_of_the_repository(self):
        from test_ops_read import record
        self.assertEqual(interface_check.record_problems(record(4)), [])
        self.assertEqual(interface_check.record_problems({"id": "run-0123456789abcdef"})[0], '$: has no "workItemId"')
        event = {
            "specversion": "1.0", "id": "d-1", "type": "AssessmentRequested", "source": "/azuredevops/org/project",
            "subject": "workitems/4/revisions/21", "time": "2026-11-11T07:40:00+00:00", "datacontenttype": "application/json",
            "data": {"workItemId": 4, "revision": 21, "phase": 1, "requested_by": {"id": "id-owner", "name": "O. Owner"}},
        }
        self.assertEqual(interface_check.event_problems(event), [])
        self.assertEqual(
            interface_check.event_problems(dict(event, data={"workItemId": "4", "revision": 21})),
            ["$.data.workItemId: is string, and the interface says integer"])
        self.assertEqual(
            interface_check.event_problems(dict(event, data={"workItemId": 4, "revision": 21, "comment": "the text of a comment"})),
            ['$.data: holds "comment", which the interface does not name'])


if __name__ == "__main__":
    unittest.main()

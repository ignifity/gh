"""Run with:  python -m unittest discover -s tests/process -v

The settings of the sign in at the doors, in the template of the Intake (infra/09-intake.bicep;
docs/data-control-design.md, decision 19, step 2).

The operator gives the client id of the application of the doors and the object ids of the
callers at deploy time. Nothing of them is in the repository. What the template then writes is
one resource, the settings of the built-in authentication of the app, and these tests hold
what it says in each case, by working the compiled template out for the values an operator
could give:

* no id: the authentication is off, no provider is named, and nothing is required. The
  resource is written all the same, so that a deploy without the ids is the way back;
* an id and callers: the platform holds a token against the tenant, the application and the
  callers, refuses a call without one with 401, and leaves the door of the service hook
  outside;
* an id and no caller: nobody may call. An empty list would let the whole tenant in;
* an id, and the code of the door is to refuse: the platform lets a call without a token
  through and still holds every token against the list.

The block of the operator that turns the sign in on (infra/deploy.md, step 19) is held against
all of it: each deploy of the block gives parameters the template has, leads to settings the
data check can name in a sentence the rules can say, and the lines that read the settings back
print what the step says they print.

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
sys.path.insert(0, str(Path(__file__).resolve().parent))

from test_retention_templates import compiler  # noqa: E402

INTAKE = ROOT / "infra" / "09-intake.bicep"
APPLICATION = "0a1b2c3d-1111-2222-3333-444455556666"
PIPELINE, OTHER = "11111111-aaaa-bbbb-cccc-000000000001", "22222222-aaaa-bbbb-cccc-000000000002"
NOBODY = "00000000-0000-0000-0000-000000000000"
TENANT = "99999999-9999-9999-9999-999999999999"
AN_ID = re.compile(r"[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}")
# The ids the file may hold: the id of a built-in role of Azure, and the id that no identity has.
KNOWN_IDS = {"b7e6dc6d-f1e8-4753-8033-0f276bb0955b", NOBODY}

TOKEN = re.compile(r"\s*(?:(?P<name>[A-Za-z_][A-Za-z0-9_]*)|(?P<text>'(?:[^']|'')*')|(?P<number>-?\d+)|(?P<sign>[(),.]))")


class Expression:
    """Works out an expression of a compiled template, for the functions the settings of the
    sign in use. Anything else stops the test: a function this does not know is not guessed."""

    def __init__(self, parameters, variables):
        self.parameters, self.variables = parameters, variables

    def value(self, raw):
        """A value of the template: an expression in square brackets is worked out, a list and
        an object are worked out part by part, and everything else is itself."""
        if isinstance(raw, str) and raw.startswith("[") and raw.endswith("]") and not raw.startswith("[["):
            self.signs = [(found.lastgroup, found.group(found.lastgroup)) for found in TOKEN.finditer(raw[1:-1])]
            self.at = 0
            result = self.term()
            assert self.at == len(self.signs), f"not read to its end: {raw}"
            return result
        if isinstance(raw, list):
            return [self.value(one) for one in raw]
        if isinstance(raw, dict):
            return {name: self.value(one) for name, one in raw.items()}
        return raw

    def take(self, kind=None, word=None):
        got_kind, got = self.signs[self.at]
        assert (kind is None or got_kind == kind) and (word is None or got == word), f"expected {word or kind}, found {got}"
        self.at += 1
        return got

    def peek(self):
        return self.signs[self.at] if self.at < len(self.signs) else (None, None)

    def term(self):
        kind, got = self.peek()
        if kind == "text":
            self.at += 1
            result = got[1:-1].replace("''", "'")
        elif kind == "number":
            self.at += 1
            result = int(got)
        else:
            name = self.take("name")
            self.take("sign", "(")
            arguments = []
            lazy = name == "if"
            while self.peek() != ("sign", ")"):
                start = self.at
                if lazy and len(arguments) in (1, 2) and bool(arguments[0]) != (len(arguments) == 1):
                    self.skip()  # the branch that is not taken is not worked out
                    arguments.append(None)
                else:
                    arguments.append(self.term())
                assert self.at > start
                if self.peek() == ("sign", ","):
                    self.at += 1
            self.take("sign", ")")
            result = self.call(name, arguments)
        while self.peek() == ("sign", "."):
            self.at += 1
            result = result[self.take("name")]
        return result

    def skip(self):
        """Steps over one term without working it out."""
        depth = 0
        while True:
            kind, got = self.peek()
            if depth == 0 and (kind, got) in (("sign", ","), ("sign", ")")):
                return
            depth += 1 if (kind, got) == ("sign", "(") else -1 if (kind, got) == ("sign", ")") else 0
            self.at += 1

    def call(self, name, arguments):
        if name == "parameters":
            return self.parameters[arguments[0]]
        if name == "variables":
            saved = (self.signs, self.at)
            result = self.value(self.variables[arguments[0]])
            self.signs, self.at = saved
            return result
        if name == "if":
            return arguments[1] if arguments[0] else arguments[2]
        if name == "not":
            return not arguments[0]
        if name == "and":
            return all(arguments)
        if name == "empty":
            return arguments[0] in ("", [], {}, None)
        if name == "true":
            return True
        if name == "false":
            return False
        if name == "createArray":
            return list(arguments)
        if name == "createObject":
            return dict(zip(arguments[0::2], arguments[1::2]))
        if name == "format":
            return re.sub(r"\{(\d+)\}", lambda found: str(arguments[1 + int(found.group(1))]), arguments[0])
        if name == "environment":
            return {"authentication": {"loginEndpoint": "https://login.microsoftonline.com/"}}
        if name == "tenant":
            return {"tenantId": TENANT}
        raise AssertionError(f"the template uses {name}(), which this test does not work out")


class TheFile(unittest.TestCase):
    """What can be held without a compiler: the words of the file."""

    @classmethod
    def setUpClass(cls):
        cls.text = INTAKE.read_text(encoding="utf-8")
        cls.code = "\n".join(line.split(" //")[0] for line in cls.text.splitlines() if not line.lstrip().startswith("//"))

    def test_no_id_of_an_application_or_of_a_caller_is_in_the_file(self):
        self.assertEqual(set(AN_ID.findall(self.text)) - KNOWN_IDS, set())
        self.assertRegex(self.code, r"(?m)^param doorsApplicationId string = ''$")
        self.assertRegex(self.code, r"(?m)^param doorsCallers array = \[\]$")
        self.assertRegex(self.code, r"(?m)^param doorsRefusedByThePlatform bool = true$")

    def test_the_settings_are_written_under_no_condition(self):
        """A resource that is made only when an id is given would leave the settings on after a deploy without one."""
        declared = re.search(r"(?m)^resource doorsSignIn 'Microsoft\.Web/sites/config@[0-9-]+' = (.*)$", self.code)
        self.assertIsNotNone(declared)
        self.assertEqual(declared.group(1), "{", "the resource is declared with no if in front")
        self.assertRegex(self.code, r"name: 'authsettingsV2'")

    def test_the_file_says_where_the_design_and_the_source_are(self):
        self.assertIn("docs/data-control-design.md, decision 19", self.text)
        self.assertIn("Microsoft Learn, Configure your App", self.text)
        self.assertIn("a deploy of this file without the ids is also the way back", self.text)

    def test_the_door_of_the_service_hook_is_the_path_the_app_serves_it_on(self):
        self.assertIn("'/api/servicehook'", self.code)
        self.assertIn("/api/servicehook'", self.code[self.code.index("output serviceHookUrl"):])
        hook = (ROOT / "src" / "Gatehouse.Intake" / "ServiceHookFunction.cs").read_text(encoding="utf-8")
        self.assertIn('Route = "servicehook"', hook)
        self.assertIn("AuthorizationLevel.Anonymous", hook)


BUILT = []


def built():
    """The compiled template of the Intake, built once for the classes of this file."""
    if not BUILT:
        command = compiler()
        if command is None:
            if os.environ.get("CI"):
                raise AssertionError("CI has no Bicep compiler: neither az nor bicep is on the path.")
            raise unittest.SkipTest("no Bicep compiler here: set BICEP to the path of a Bicep CLI")
        done = subprocess.run(command(INTAKE), capture_output=True, text=True, timeout=300)
        if done.returncode != 0:
            raise AssertionError(f"09-intake.bicep does not build: {done.stderr[-600:]}")
        BUILT.append(json.loads(done.stdout))
    return BUILT[0]


class Compiled(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.template = built()
        found = [one for one in cls.template["resources"] if one["type"] == "Microsoft.Web/sites/config"]
        if len(found) != 1:
            raise AssertionError(f"{len(found)} resources of the settings of an app in the template")
        cls.resource = found[0]

    def settings(self, **given):
        """What the template writes for the values an operator gives."""
        parameters = {name: one.get("defaultValue") for name, one in self.template["parameters"].items()}
        parameters.update(given)
        return Expression(parameters, self.template["variables"]).value(self.resource["properties"])

    def entra(self, **given):
        return self.settings(**given)["identityProviders"]["azureActiveDirectory"]

    def test_it_is_the_settings_of_the_built_in_authentication_of_the_function_app(self):
        self.assertEqual(self.resource["name"], "[format('{0}/{1}', parameters('functionAppName'), 'authsettingsV2')]")
        self.assertNotIn("condition", self.resource)
        self.assertEqual(self.resource["dependsOn"], ["[resourceId('Microsoft.Web/sites', parameters('functionAppName'))]"])

    def test_the_repository_gives_no_id(self):
        defaults = {name: one.get("defaultValue") for name, one in self.template["parameters"].items()}
        self.assertEqual((defaults["doorsApplicationId"], defaults["doorsCallers"], defaults["doorsRefusedByThePlatform"]), ("", [], True))

    def test_with_no_id_the_authentication_is_off_and_nothing_is_required(self):
        for given in ({}, {"doorsCallers": [PIPELINE]}, {"doorsRefusedByThePlatform": False}, {"doorsApplicationId": ""}):
            written = self.settings(**given)
            self.assertIs(written["platform"]["enabled"], False, given)
            self.assertEqual(written["globalValidation"], {"requireAuthentication": False, "unauthenticatedClientAction": "AllowAnonymous",
                                                           "excludedPaths": []}, given)
            self.assertEqual(written["identityProviders"], {}, given)
            self.assertIs(written["login"]["tokenStore"]["enabled"], False)

    def test_with_an_id_the_platform_holds_a_token_against_the_tenant_the_application_and_the_callers(self):
        written = self.settings(doorsApplicationId=APPLICATION, doorsCallers=[PIPELINE, OTHER])
        self.assertIs(written["platform"]["enabled"], True)
        entra = written["identityProviders"]["azureActiveDirectory"]
        self.assertIs(entra["enabled"], True)
        self.assertEqual(entra["registration"], {"clientId": APPLICATION, "openIdIssuer": f"https://login.microsoftonline.com/{TENANT}/v2.0"})
        self.assertEqual(entra["validation"]["allowedAudiences"], [APPLICATION, "api://" + APPLICATION])
        self.assertEqual(entra["validation"]["defaultAuthorizationPolicy"], {"allowedPrincipals": {"identities": [PIPELINE, OTHER]}})
        self.assertEqual(sorted(written["identityProviders"]), ["azureActiveDirectory"], "no other provider is named")

    def test_with_an_id_a_call_without_a_token_is_refused_with_401_before_any_code(self):
        check = self.settings(doorsApplicationId=APPLICATION, doorsCallers=[PIPELINE])["globalValidation"]
        self.assertIs(check["requireAuthentication"], True)
        self.assertEqual(check["unauthenticatedClientAction"], "Return401", "a door is called by a system: no page to sign in on")

    def test_the_door_of_the_service_hook_is_the_one_path_outside(self):
        check = self.settings(doorsApplicationId=APPLICATION, doorsCallers=[PIPELINE])["globalValidation"]
        self.assertEqual(check["excludedPaths"], ["/api/servicehook"])

    def test_with_an_id_and_no_caller_nobody_may_call(self):
        """An empty list would let every identity of the tenant in."""
        for callers in ([], None):
            given = {"doorsApplicationId": APPLICATION} if callers is None else {"doorsApplicationId": APPLICATION, "doorsCallers": callers}
            entra = self.entra(**given)
            self.assertEqual(entra["validation"]["defaultAuthorizationPolicy"]["allowedPrincipals"]["identities"], [NOBODY])
            self.assertIs(self.settings(**given)["platform"]["enabled"], True)

    def test_the_list_of_callers_is_never_empty_when_a_sign_in_is_asked_for(self):
        for callers in ([], [PIPELINE], [PIPELINE, OTHER]):
            identities = self.entra(doorsApplicationId=APPLICATION, doorsCallers=callers)["validation"]["defaultAuthorizationPolicy"][
                "allowedPrincipals"]["identities"]
            self.assertTrue(identities, callers)

    def test_when_the_code_of_the_door_is_to_refuse_the_platform_lets_a_call_through_and_still_holds_every_token(self):
        written = self.settings(doorsApplicationId=APPLICATION, doorsCallers=[PIPELINE], doorsRefusedByThePlatform=False)
        self.assertIs(written["platform"]["enabled"], True, "the platform must be on: it is what makes the header of the caller true")
        self.assertEqual(written["globalValidation"], {"requireAuthentication": False, "unauthenticatedClientAction": "AllowAnonymous",
                                                       "excludedPaths": []})
        policy = written["identityProviders"]["azureActiveDirectory"]["validation"]["defaultAuthorizationPolicy"]
        self.assertEqual(policy["allowedPrincipals"]["identities"], [PIPELINE])

    def test_no_token_is_kept_by_the_app(self):
        for given in ({}, {"doorsApplicationId": APPLICATION, "doorsCallers": [PIPELINE]}):
            self.assertEqual(self.settings(**given)["login"], {"tokenStore": {"enabled": False}})

    def test_the_settings_of_the_app_itself_are_the_fifteen_they_were(self):
        """This step adds no setting of the app: the code of the door does not read one yet."""
        sites = [one for one in self.template["resources"] if one["type"] == "Microsoft.Web/sites"]
        self.assertEqual(len(sites[0]["properties"]["siteConfig"]["appSettings"]), 15)


class WhatTheDataCheckSaysOfIt(unittest.TestCase):
    """Step 3 of decision 19: the data check forms one sentence from the settings of the
    built-in authentication, and the rules say that sentence (ops/run_data_check.py). These
    tests give the check what this template writes, in each state an operator can ask for. Each
    must be a sentence the rules can say, or an operator who turns the sign in on would have a
    check that is red for ever."""

    START = "a sign in with Microsoft Entra ID, in this tenant, for one application: a call without a token "

    @classmethod
    def setUpClass(cls):
        Compiled.setUpClass.__func__(cls)
        sys.path.insert(0, str(ROOT / "ops"))
        import run_data_check
        cls.check = run_data_check

    def said(self, **given):
        written = Compiled.settings(self, **given)
        names = {PIPELINE: "gatehouse-deploy"}
        return self.check.asked_of_a_caller({"properties": written}, lambda: TENANT, names)

    def can_be_ruled(self, sentence):
        return self.check.SIGN_IN_ASKS.fullmatch(sentence) is not None

    def test_with_no_id_it_says_that_the_door_asks_for_no_sign_in(self):
        for given in ({}, {"doorsCallers": [PIPELINE]}, {"doorsRefusedByThePlatform": False}):
            self.assertEqual(self.said(**given), "no sign in: the built-in authentication of the app is off", given)

    def pipeline(self):
        """The caller as the sentence says it: its name in the resource group, and the twelve signs
        that stand for its object id, which are what the door writes for who signed in."""
        return f"gatehouse-deploy ({self.check.fingerprint(PIPELINE)})"

    def test_with_an_id_and_a_caller_it_is_a_sentence_the_rules_can_say(self):
        said = self.said(doorsApplicationId=APPLICATION, doorsCallers=[PIPELINE])
        self.assertEqual(said, self.START + f"is refused by the platform with 401, except to /api/servicehook. Callers: {self.pipeline()}.")
        self.assertRegex(self.pipeline(), r"^gatehouse-deploy \([0-9a-f]{12}\)$")
        self.assertTrue(self.can_be_ruled(said))

    def test_a_caller_the_resource_group_does_not_name_is_said_by_twelve_signs(self):
        said = self.said(doorsApplicationId=APPLICATION, doorsCallers=[PIPELINE, OTHER])
        self.assertRegex(said, r"Callers: gatehouse-deploy \([0-9a-f]{12}\), principal [0-9a-f]{12}\.$")
        self.assertTrue(self.can_be_ruled(said))
        self.assertEqual(AN_ID.findall(said), [])

    def test_with_an_id_and_no_caller_it_says_that_nobody_may_call(self):
        said = self.said(doorsApplicationId=APPLICATION)
        self.assertEqual(said, self.START + "is refused by the platform with 401, except to /api/servicehook. Nobody may call.")
        self.assertTrue(self.can_be_ruled(said))

    def test_when_the_code_of_the_door_is_to_refuse_it_says_that_the_platform_lets_a_call_through(self):
        said = self.said(doorsApplicationId=APPLICATION, doorsCallers=[PIPELINE], doorsRefusedByThePlatform=False)
        self.assertEqual(said, self.START + f"is let through to the code of the door. Callers: {self.pipeline()}.")
        self.assertTrue(self.can_be_ruled(said))

    def test_the_check_and_the_template_name_the_same_id_for_nobody(self):
        self.assertEqual(self.check.NOBODY, NOBODY)
        self.assertEqual(Compiled.settings(self, doorsApplicationId=APPLICATION)["identityProviders"]["azureActiveDirectory"]["validation"][
            "defaultAuthorizationPolicy"]["allowedPrincipals"]["identities"], [self.check.NOBODY])


NOTES = ROOT / "infra" / "deploy.md"


def step():
    """Step 19 of the notes for the operator, from its heading to the next one."""
    notes = NOTES.read_text(encoding="utf-8")
    start = notes.index("## 19. A sign in at the doors, beside the key")
    return notes[start:notes.index("\n## ", start + 1)]


def lines_of_the_blocks(text):
    return [line for block in re.findall(r"```bash\n(.*?)```", text, flags=re.DOTALL) for line in block.splitlines() if line.strip()]


def given_by(line):
    """What one deploy of the operator gives the template, with the two names of the shell
    replaced by an application and a caller of these tests."""
    found = re.search(r" -p (.*?) (?:--query |\| sed )", line)
    given = {}
    for pair in (found.group(1).split() if found else []):
        name, _, value = pair.partition("=")
        given[name] = {"$APP_ID": APPLICATION, '"[\\"$PIPELINE\\"]"': [PIPELINE], "false": False}[value]
    return given


class TheBlockOfTheOperator(unittest.TestCase):
    """Step 5 of decision 19 is the operator's, in Cloud Shell (infra/deploy.md, step 19). A
    block with a wrong name costs a sitting of a person, and no run of the pipeline tries it
    first. So these tests hold each line of it against what it names: the parameters of the
    template, the settings the template then writes, the sentence the data check forms from
    them, the signs the check and the door write for a caller, and the request of the read."""

    @classmethod
    def setUpClass(cls):
        cls.step = step()
        cls.lines = lines_of_the_blocks(cls.step)
        cls.deploys = [line for line in cls.lines if line.startswith("az deployment group create ")]
        sys.path.insert(0, str(ROOT / "ops"))
        import door_sign_in
        import run_data_check
        import run_read
        cls.check, cls.sign_in, cls.read = run_data_check, door_sign_in, run_read

    def test_the_step_stands_between_the_identity_of_the_door_and_the_alert(self):
        notes = NOTES.read_text(encoding="utf-8")
        headings = re.findall(r"(?m)^## (\d+)\. ", notes)
        self.assertEqual(headings[headings.index("18"):headings.index("18") + 3], ["18", "19", "20"])

    def test_the_five_deploys_are_the_states_the_step_names_in_their_order(self):
        self.assertEqual([given_by(line) for line in self.deploys], [
            {"doorsApplicationId": APPLICATION},                                                                # B: nobody on the list
            {"doorsApplicationId": APPLICATION, "doorsCallers": [PIPELINE]},                                    # C: the pipeline
            {"doorsApplicationId": APPLICATION, "doorsRefusedByThePlatform": False},                            # the code refuses, nobody
            {"doorsApplicationId": APPLICATION, "doorsCallers": [PIPELINE], "doorsRefusedByThePlatform": False},  # the code refuses
            {},                                                                                                 # the way back
        ])

    def test_each_name_a_deploy_gives_is_a_parameter_of_the_template(self):
        template = INTAKE.read_text(encoding="utf-8")
        for line in self.deploys + [line for line in self.lines if " what-if " in line]:
            self.assertIn(" -g gatehousedev -f gatehouse-09-intake.json", line)
            for name in given_by(line):
                self.assertRegex(template, rf"(?m)^param {name} ", name)

    def test_the_what_if_is_of_the_first_deploy_and_prints_no_id(self):
        (what_if,) = [line for line in self.lines if " what-if " in line]
        self.assertEqual(given_by(what_if), given_by(self.deploys[0]))
        self.assertEqual(given_by(what_if), {"doorsApplicationId": APPLICATION})
        self.assertIn("| sed -E 's/[0-9a-fA-F]{8}(-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12}/(an id)/g'", what_if)

    def test_the_settings_are_read_where_the_check_and_the_scripts_read_them(self):
        reads = [line for line in self.lines if "/config/authsettingsV2?" in line]
        self.assertEqual(len(reads), 2)
        for line in reads:
            self.assertIn('az rest --method get --uri "$APP/config/authsettingsV2?api-version=2024-04-01"', line)
        self.assertIn("/config/authsettingsV2?api-version=2024-04-01", self.check.AUTH_SETTINGS_OF)
        self.assertIn("/config/authsettingsV2?api-version=2024-04-01", self.sign_in.AUTH_SETTINGS)

    def test_the_app_the_group_and_the_identity_are_the_ones_the_pipeline_names(self):
        workflow = (ROOT / ".github" / "workflows" / "read.yml").read_text(encoding="utf-8")
        self.assertIn("RESOURCE_GROUP: gatehousedev", workflow)
        self.assertIn("FUNCTION_APP: gatehousefn", workflow)
        self.assertIn("gatehouse-deploy", workflow)
        # A name of the shell is given the same way wherever the step gives it: in its part, and in the lines that bring it back.
        for name, line in (("APP", "APP=$(az resource show -g gatehousedev -n gatehousefn --resource-type Microsoft.Web/sites --query id -o tsv)"),
                           ("PIPELINE", "PIPELINE=$(az identity show -g gatehousedev -n gatehouse-deploy --query principalId -o tsv)"),
                           ("APP_ID", 'APP_ID=$(az ad app list --display-name gatehouse-doors --query "[0].appId" -o tsv)'),
                           ("LIST", 'LIST="identityProviders.azureActiveDirectory.validation.defaultAuthorizationPolicy.allowedPrincipals.identities"')):
            given = [one for one in self.lines if one.startswith(name + "=")]
            self.assertEqual((len(given), set(given)), (2, {line}), name)

    def test_the_design_names_the_step_and_the_expectation_of_the_read(self):
        design = (ROOT / "docs" / "data-control-design.md").read_text(encoding="utf-8")
        self.assertIn("(`infra/deploy.md`, step 19)", design)
        self.assertIn('with `"expectNotOnTheList": true` in `ops/read.json`', design)
        self.assertIn('`"expectSignedIn"` in `ops/reassessment.json`', design)
        self.assertIn("`scripts/sign_in_requests.py`", design)
        self.assertIn("The job is green only for 401 to the first and 403 to the second.", design)

    def test_the_id_that_no_identity_has_is_the_one_of_the_template_and_of_the_check(self):
        self.assertEqual(set(AN_ID.findall(self.step)), {NOBODY})
        self.assertEqual(self.check.NOBODY, NOBODY)
        self.assertIn(f"var nobody = '{NOBODY}'", INTAKE.read_text(encoding="utf-8"))

    def test_the_line_of_the_twelve_signs_gives_what_the_check_and_the_door_write(self):
        (line,) = [line for line in self.lines if "sha256sum | cut" in line]
        self.assertEqual(line, "printf %s \"$PIPELINE\" | tr 'A-F' 'a-f' | sha256sum | cut -c1-12")
        if not shutil.which("bash") or not shutil.which("sha256sum"):
            self.skipTest("no bash or no sha256sum here")
        # The second id is the one the tests of the door use, with the signs they expect of it (DoorSignInTests.cs).
        for caller, signs in ((PIPELINE.upper(), self.check.fingerprint(PIPELINE)), ("22222222-AAAA-4bbb-8ccc-000000000002", "0bfc761d32b9")):
            done = subprocess.run(["bash", "-c", line], capture_output=True, text=True, timeout=30, env={**os.environ, "PIPELINE": caller})
            self.assertEqual(done.stdout.strip(), signs)
            self.assertEqual(self.check.fingerprint(caller), signs)
        door = (ROOT / "tests" / "Gatehouse.Intake.Tests" / "DoorSignInTests.cs").read_text(encoding="utf-8")
        self.assertIn("0bfc761d32b9", door)

    def test_the_read_of_part_b_is_asked_for_in_words_the_script_of_the_read_knows(self):
        self.assertIn('`ops/read.json`, with `"expectNotOnTheList": true`', self.step)
        request = self.read.check_request({"reason": "a test", "systems": [{"workItemId": 13}], "expectNotOnTheList": True})
        self.assertTrue(request["expectNotOnTheList"])

    def test_the_preview_of_part_c_is_asked_for_in_words_the_script_of_the_register_knows(self):
        import run_reassessment
        self.assertIn('`ops/reassessment.json`, with `"expectSignedIn"`', self.step)
        request = run_reassessment.check_request({"snapshotId": "snap-0123456789abcdef", "mode": "preview", "reason": "a test",
                                                  "expectSignedIn": self.check.fingerprint(PIPELINE)})
        self.assertEqual(request["expectSignedIn"], self.check.fingerprint(PIPELINE))

    def test_the_step_names_the_script_that_writes_what_follows_a_deploy(self):
        self.assertIn("(`scripts/sign_in_requests.py`)", self.step)
        self.assertTrue((ROOT / "scripts" / "sign_in_requests.py").is_file())

    def test_the_application_gets_no_secret_and_tokens_of_version_2(self):
        (create,) = [line for line in self.lines if "az ad app create" in line]
        self.assertIn("--sign-in-audience AzureADMyOrg --requested-access-token-version 2", create)
        self.assertTrue(create.startswith('[ -z "$APP_ID" ] && '), "the application is made only when there is none of that name")
        for word in ("credential reset", "--password", "client-secret", "federated-credential"):
            self.assertNotIn(word, self.step)
        # The issuer the template holds a token against is the one of version 2.
        self.assertIn("}/v2.0'", INTAKE.read_text(encoding="utf-8"))

    def test_the_step_says_the_way_back_and_what_only_the_live_app_shows(self):
        for words in ("**The way back.**", "**What only the live app can show, and this step shows.**",
                      "**The code of the door refuses, in place of the platform.**", "**What this step leaves as it is.**",
                      "`docs/data-control-design.md`, decision 19", "Parts B and C belong together."):
            self.assertIn(words, self.step)

    def test_no_line_of_a_block_prints_an_id_a_key_or_a_token(self):
        for line in self.lines:
            self.assertNotIn("get-access-token", line)
            self.assertNotIn("keys list", line)
            self.assertNotRegex(line, r"echo \$(APP_ID|PIPELINE|APP)\b")
        # What a line prints of an id is its count, whether it is the id of nobody, or twelve signs.
        printed = [line for line in self.lines if "--query" in line and "appId" in line]
        for line in printed:
            self.assertRegex(line, r"^(\[ -z \"\$APP_ID\" \] && )?APP_ID=\$\(", "an id is taken into a name of the shell and not printed")


# A stand in for the Azure CLI, for the test that runs the block in a shell. It writes down what
# it was asked, word by word as the shell handed it over, and answers the few lines whose
# answer a later line of the block uses.
STAND_IN = r'''#!/usr/bin/env python3
import json, os, sys
args = sys.argv[1:]
with open(os.environ["ASKED"], "a", encoding="utf-8") as asked:
    asked.write(json.dumps(args) + "\n")
said = " ".join(args)
if said.startswith("ad app list"):
    print(os.environ.get("THE_APPLICATION_IS_THERE", ""))
elif said.startswith("ad app create"):
    print(os.environ["APPLICATION"])
elif said.startswith("ad sp show"):
    sys.exit(3)
elif said.startswith("resource show"):
    print("/subscriptions/s/resourceGroups/gatehousedev/providers/Microsoft.Web/sites/gatehousefn")
elif said.startswith("identity show"):
    print(os.environ["CALLER"])
elif said.startswith("deployment group what-if"):
    print("  clientId: " + os.environ["APPLICATION"])
'''


class TheBlockInAShell(unittest.TestCase):
    """The lines of step 19 as a shell runs them, one sitting from the first block to the way
    back, against a stand in for the Azure CLI. A line of a block is words for a shell: a
    quotation mark, a backtick or a name of the shell in the wrong place changes what the
    Azure CLI is handed, and reading the line does not show it. So the block is run, and what
    the stand in was handed is held: each query whole, each parameter of a deploy, and the id
    of the caller inside its list."""

    LIST = "identityProviders.azureActiveDirectory.validation.defaultAuthorizationPolicy.allowedPrincipals.identities"

    @classmethod
    def setUpClass(cls):
        if not shutil.which("bash") or not shutil.which("sha256sum"):
            raise unittest.SkipTest("no bash or no sha256sum here")
        blocks = re.findall(r"```bash\n(.*?)```", step(), flags=re.DOTALL)
        # The sitting: every block in its order but the one that brings the names back, which is for a shell that was closed.
        cls.sitting = [block for block in blocks if not block.startswith("APP_ID=$(az ad app list") or "az ad app create" in block]
        cls.said, cls.asked = cls.run_the(cls.sitting)
        sys.path.insert(0, str(ROOT / "ops"))
        import run_data_check
        cls.check = run_data_check

    @classmethod
    def run_the(cls, blocks, **environment):
        with tempfile.TemporaryDirectory() as folder:
            folder = Path(folder)
            (folder / "bin").mkdir()
            (folder / "bin" / "az").write_text(STAND_IN, encoding="utf-8")
            (folder / "bin" / "az").chmod(0o755)
            (folder / "gatehouse-09-intake.json").write_text("{}", encoding="utf-8")
            given = {**os.environ, "PATH": f"{folder / 'bin'}{os.pathsep}{os.environ['PATH']}", "ASKED": str(folder / "asked"),
                     "APPLICATION": APPLICATION, "CALLER": PIPELINE.upper(), **environment}
            done = subprocess.run(["bash", "-c", "\n".join(blocks)], cwd=folder, capture_output=True, text=True, timeout=120, env=given)
            asked = [json.loads(line) for line in (folder / "asked").read_text(encoding="utf-8").splitlines()]
        return done.stdout, asked

    def calls(self, *first):
        return [call for call in self.asked if call[:len(first)] == list(first)]

    def test_the_sitting_asks_the_azure_cli_what_the_step_says_in_its_order(self):
        self.assertEqual([" ".join(call[:3]) for call in self.asked], [
            "ad app list", "ad app create", "ad sp show", "ad sp create", "ad app show",                          # A
            "resource show -g", "functionapp config appsettings", "deployment group what-if", "deployment group create",
            "rest --method get", "functionapp config appsettings",                                                # B
            "identity show -g", "deployment group create", "rest --method get",                                   # C
            "deployment group create", "deployment group create",                                                 # the code of the door refuses
            "deployment group create"])                                                                           # the way back

    def test_each_deploy_is_handed_what_the_step_means(self):
        handed = []
        for call in self.calls("deployment", "group", "create"):
            self.assertEqual(call[3:7], ["-g", "gatehousedev", "-f", "gatehouse-09-intake.json"])
            self.assertEqual(call[-4:], ["--query", "properties.provisioningState", "-o", "tsv"])
            handed.append(call[8:-4] if call[7] == "-p" else call[7:-4])
        caller = f'doorsCallers=["{PIPELINE.upper()}"]'
        self.assertEqual(handed, [
            [f"doorsApplicationId={APPLICATION}"],
            [f"doorsApplicationId={APPLICATION}", caller],
            [f"doorsApplicationId={APPLICATION}", "doorsRefusedByThePlatform=false"],
            [f"doorsApplicationId={APPLICATION}", caller, "doorsRefusedByThePlatform=false"],
            []])
        # The list of callers is JSON as the Azure CLI takes a list: one id, in quotation marks, in square brackets.
        self.assertEqual(json.loads(caller.split("=", 1)[1]), [PIPELINE.upper()])

    def test_the_queries_reach_the_azure_cli_whole(self):
        after_b, after_c = self.calls("rest")
        empty = "`[]`"
        self.assertEqual(after_b[1:4], ["--method", "get", "--uri"])
        self.assertEqual(after_b[4], "/subscriptions/s/resourceGroups/gatehousedev/providers/Microsoft.Web/sites/gatehousefn/config/authsettingsV2"
                                     "?api-version=2024-04-01")
        self.assertEqual(after_b[5:], ["--query", (
            "properties.{on:platform.enabled, required:globalValidation.requireAuthentication, action:globalValidation.unauthenticatedClientAction, "
            f"outside:globalValidation.excludedPaths, callers:length({self.LIST} || {empty}), "
            f"nobody:contains({self.LIST} || {empty}, '{NOBODY}'), keepsTokens:login.tokenStore.enabled}}"), "-o", "json"])
        self.assertEqual(after_c[1:5], after_b[1:5], "the read after part C asks at the same address")
        self.assertEqual(after_c[5:], ["--query", (
            "properties.{on:platform.enabled, required:globalValidation.requireAuthentication, "
            f"callers:length({self.LIST} || {empty}), nobody:contains({self.LIST} || {empty}, '{NOBODY}')}}"), "-o", "json"])
        (shown,) = self.calls("ad", "app", "show")
        self.assertEqual(shown[3:], ["--id", APPLICATION, "--query", "{audience:signInAudience, tokenVersion:api.requestedAccessTokenVersion, "
                                     "secrets:length(passwordCredentials), keys:length(keyCredentials)}", "-o", "json"])

    def test_the_application_is_made_once_with_tokens_of_version_2_and_given_to_each_line_after(self):
        (made,) = self.calls("ad", "app", "create")
        self.assertEqual(made[3:], ["--display-name", "gatehouse-doors", "--sign-in-audience", "AzureADMyOrg", "--requested-access-token-version", "2",
                                    "--query", "appId", "-o", "tsv"])
        for call in self.calls("ad", "sp") + self.calls("ad", "app", "show"):
            self.assertEqual(call[3:5], ["--id", APPLICATION])
        # A second run of the first block finds the application and makes no second one.
        _, again = self.run_the(self.sitting[:2], THE_APPLICATION_IS_THERE=APPLICATION)
        self.assertEqual([call for call in again if call[:3] == ["ad", "app", "create"]], [])
        self.assertIn(["ad", "app", "show", "--id", APPLICATION], [call[:5] for call in again])

    def test_what_the_sitting_prints_holds_no_id_but_twelve_signs(self):
        self.assertEqual(AN_ID.findall(self.said), [], "the what-if is printed without its ids, and no other line prints one")
        self.assertIn("  clientId: (an id)", self.said)
        self.assertIn(self.check.fingerprint(PIPELINE) + "\n", self.said)

    def test_the_lines_that_bring_the_names_back_give_the_same_names(self):
        (back,) = [block for block in re.findall(r"```bash\n(.*?)```", step(), flags=re.DOTALL)
                   if block.startswith("APP_ID=$(az ad app list") and "az ad app create" not in block]
        said, asked = self.run_the([back, 'echo "$APP_ID|$APP|$LIST|$PIPELINE"'], THE_APPLICATION_IS_THERE=APPLICATION)
        self.assertEqual(said.strip(), f"{APPLICATION}|/subscriptions/s/resourceGroups/gatehousedev/providers/Microsoft.Web/sites/gatehousefn|"
                                       f"{self.LIST}|{PIPELINE.upper()}")
        self.assertEqual([" ".join(call[:2]) for call in asked], ["ad app", "resource show", "identity show"])


class WhatEachDeployOfTheOperatorLeadsTo(unittest.TestCase):
    """Each deploy of step 19, worked out through the compiled template, is a state the data
    check can name and the rules can say, and the read the step asks for prints what the step
    says it prints."""

    @classmethod
    def setUpClass(cls):
        WhatTheDataCheckSaysOfIt.setUpClass.__func__(cls)
        cls.step = step()
        cls.deploys = [given_by(line) for line in lines_of_the_blocks(cls.step) if line.startswith("az deployment group create ")]

    said = WhatTheDataCheckSaysOfIt.said
    can_be_ruled = WhatTheDataCheckSaysOfIt.can_be_ruled
    START = WhatTheDataCheckSaysOfIt.START

    def test_each_deploy_is_a_state_the_check_names_and_the_rules_can_say(self):
        pipeline = f"gatehouse-deploy ({self.check.fingerprint(PIPELINE)})"
        expected = [
            self.START + "is refused by the platform with 401, except to /api/servicehook. Nobody may call.",
            self.START + f"is refused by the platform with 401, except to /api/servicehook. Callers: {pipeline}.",
            self.START + "is let through to the code of the door. Nobody may call.",
            self.START + f"is let through to the code of the door. Callers: {pipeline}.",
            "no sign in: the built-in authentication of the app is off",
        ]
        for given, sentence in zip(self.deploys, expected, strict=True):
            self.assertEqual(self.said(**given), sentence, given)
            self.assertTrue(self.can_be_ruled(sentence), sentence)

    def test_the_rules_of_the_repository_say_what_one_deploy_of_the_block_leads_to(self):
        """The rules follow the operator: they say the state of his last deploy. Which one that
        is, no file knows. So the sentence of the rules must be the sentence of one of the five
        deploys of the block, with whatever twelve signs stand for the pipeline."""
        rules = self.check.load_rules(ROOT / "rules" / "data-rules.json")
        (ruled,) = [entry["asks"] for entry in rules["access"]["signIn"] if entry["app"] == "gatehousefn"]
        signs = self.check.fingerprint(PIPELINE)
        states = [re.escape(self.said(**given)).replace(signs, "[0-9a-f]{12}") for given in self.deploys]
        self.assertTrue(any(re.fullmatch(state, ruled) for state in states), ruled)
        # The way back is the state of a repository in which nobody has turned the sign in on.
        self.assertEqual(self.said(**self.deploys[-1]), "no sign in: the built-in authentication of the app is off")

    def read_of(self, given):
        """What the read of the settings in the block prints for a state: the names of its query, worked out."""
        written = Compiled.settings(self, **given)
        entra = written["identityProviders"].get("azureActiveDirectory", {})
        callers = entra.get("validation", {}).get("defaultAuthorizationPolicy", {}).get("allowedPrincipals", {}).get("identities") or []
        return {"on": written["platform"]["enabled"], "required": written["globalValidation"]["requireAuthentication"],
                "action": written["globalValidation"]["unauthenticatedClientAction"], "outside": written["globalValidation"]["excludedPaths"],
                "callers": len(callers), "nobody": NOBODY in callers, "keepsTokens": written["login"]["tokenStore"]["enabled"]}

    def test_the_query_of_the_read_names_what_the_template_writes(self):
        (query,) = [line for line in lines_of_the_blocks(self.step) if "keepsTokens:" in line]
        for path in ("on:platform.enabled", "required:globalValidation.requireAuthentication", "action:globalValidation.unauthenticatedClientAction",
                     "outside:globalValidation.excludedPaths", "callers:length($LIST || \\`[]\\`)",
                     "nobody:contains($LIST || \\`[]\\`, '00000000-0000-0000-0000-000000000000')", "keepsTokens:login.tokenStore.enabled"):
            self.assertIn(path, query)
        self.assertIn('LIST="identityProviders.azureActiveDirectory.validation.defaultAuthorizationPolicy.allowedPrincipals.identities"',
                      lines_of_the_blocks(self.step))

    def test_the_read_prints_what_the_step_says_it_prints(self):
        self.assertEqual(self.read_of(self.deploys[0]), {"on": True, "required": True, "action": "Return401", "outside": ["/api/servicehook"],
                                                         "callers": 1, "nobody": True, "keepsTokens": False})
        self.assertIn("The read prints `on` true, `required` true, `action` `Return401`, `outside` with the one path `/api/servicehook`, "
                      "`callers` 1, `nobody` true and `keepsTokens` false.", self.step)
        after_c = self.read_of(self.deploys[1])
        self.assertEqual((after_c["on"], after_c["required"], after_c["callers"], after_c["nobody"]), (True, True, 1, False))
        self.assertIn("The read prints `on` true, `required` true, `callers` 1 and `nobody` false.", self.step)


class TheReaderOfExpressions(unittest.TestCase):
    """The small reader these tests work the template out with: held against cases whose answer is plain."""

    def worked_out(self, raw, parameters=None, variables=None):
        return Expression(parameters or {}, variables or {}).value(raw)

    def test_it_works_out_what_the_settings_use(self):
        self.assertEqual(self.worked_out("[if(empty(parameters('a')), createArray('x'), parameters('a'))]", {"a": []}), ["x"])
        self.assertEqual(self.worked_out("[if(empty(parameters('a')), createArray('x'), parameters('a'))]", {"a": ["y"]}), ["y"])
        self.assertEqual(self.worked_out("[format('{0}{1}/v2.0', environment().authentication.loginEndpoint, tenant().tenantId)]"),
                         f"https://login.microsoftonline.com/{TENANT}/v2.0")
        self.assertIs(self.worked_out("[and(variables('on'), parameters('b'))]", {"b": True, "c": "x"}, {"on": "[not(empty(parameters('c')))]"}), True)
        self.assertIs(self.worked_out("[and(variables('on'), parameters('b'))]", {"b": True, "c": ""}, {"on": "[not(empty(parameters('c')))]"}), False)
        self.assertEqual(self.worked_out("[createObject('a', createObject('b', true()), 'c', createArray())]"), {"a": {"b": True}, "c": []})
        self.assertEqual(self.worked_out("[format('it''s {0}', 'so')]"), "it's so")

    def test_it_does_not_work_out_the_branch_that_is_not_taken(self):
        self.assertEqual(self.worked_out("[if(true(), 'kept', parameters('missing'))]"), "kept")
        self.assertEqual(self.worked_out("[if(false(), parameters('missing'), createArray('kept'))]"), ["kept"])

    def test_what_is_no_expression_is_itself(self):
        self.assertEqual(self.worked_out({"a": [1, "x", False], "b": "[[not an expression]"}), {"a": [1, "x", False], "b": "[[not an expression]"})

    def test_a_function_it_does_not_know_stops_the_test(self):
        with self.assertRaises(AssertionError):
            self.worked_out("[listKeys('x', '2024-01-01')]")


if __name__ == "__main__":
    unittest.main()

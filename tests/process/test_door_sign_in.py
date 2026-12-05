"""Run with:  python -m unittest discover -s tests/process -v

A sign in at the doors, beside the key (ops/door_sign_in.py; docs/data-control-design.md,
decision 19).

A door opens with a Function key. An organization can also ask a caller to sign in with
Microsoft Entra ID. A script of the pipeline reads from Azure whether the door asks for that,
and when it does, each call carries a token beside its key. Nothing of it stands in the
repository, and a door that asks for nothing is called as it always was.

These tests hold: when the door asks and when it does not, that the read happens once and is
said once, that a token is kept until it ends and never printed, that what a service answers
is printed without its ids, that the shared call of the scripts carries the token and the
knocks carry none, that a read knocks a second time at a door that asks for a sign in,
with the key alone, and is red when that call is answered, and that a request can expect the
door to refuse the caller because it is not on the list: green only when the door answers 401
without a token and 403 with one, and nothing is read.
"""
import re
import subprocess
import sys
import unittest
from pathlib import Path
from unittest import mock

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "ops"))

import door_sign_in  # noqa: E402
import run_evaluation  # noqa: E402
import run_indexer  # noqa: E402
import run_read  # noqa: E402

APPLICATION = "0a1b2c3d-1111-2222-3333-444455556666"
AN_ID = re.compile(r"[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}")
TOKEN = "eyJ0eXAi.a-token-that-must-never-be-printed.c2ln"
WHERE = {"RESOURCE_GROUP": "gatehousedev", "FUNCTION_APP": "gatehousefn"}
HOST = "gatehousefn.azurewebsites.net"
REASON = "A read for a test of the sign in at the door."


def settings(enabled=True, client=APPLICATION, provider=True, audiences=None, require=True):
    """The settings of the built-in authentication as Azure Resource Manager gives them."""
    entra = {"enabled": provider, "registration": {"clientId": client, "openIdIssuer": "https://login.microsoftonline.com/t/v2.0"},
             "validation": {"allowedAudiences": audiences or []}}
    return {"id": "/subscriptions/s/resourceGroups/gatehousedev/providers/Microsoft.Web/sites/gatehousefn/config/authsettingsV2",
            "properties": {"platform": {"enabled": enabled},
                           "globalValidation": {"requireAuthentication": require, "unauthenticatedClientAction": "Return401"},
                           "identityProviders": {"azureActiveDirectory": entra}}}


class Cli:
    """Stands in for the Azure CLI: what it answers to a read of the settings and to a request for a token."""

    def __init__(self, found=None, token=TOKEN, expires_on=None, refuse_settings=None, refuse_token=None):
        self.found = settings() if found is None else found
        self.token, self.expires_on = token, expires_on
        self.refuse_settings, self.refuse_token = refuse_settings, refuse_token
        self.asked = []

    def __call__(self, arguments):
        self.asked.append(list(arguments))
        if arguments[0] == "rest":
            if self.refuse_settings:
                raise door_sign_in.Problem(self.refuse_settings)
            return self.found
        assert arguments[:2] == ["account", "get-access-token"], arguments
        if self.refuse_token:
            raise door_sign_in.Problem(self.refuse_token)
        answer = {"accessToken": self.token, "tokenType": "Bearer"}
        if self.expires_on is not None:
            answer["expires_on"] = self.expires_on
        return answer

    def tokens_asked(self):
        return [arguments for arguments in self.asked if arguments[0] == "account"]


class Clock:
    def __init__(self, at=1_000_000.0):
        self.at = at

    def __call__(self):
        return self.at


def sign_in(cli, environment=WHERE, clock=None):
    said = []
    return door_sign_in.SignIn(environment=dict(environment), run=cli, clock=clock or Clock(), say=said.append), said


class WhetherTheDoorAsks(unittest.TestCase):
    def test_it_asks_when_the_built_in_authentication_is_on_with_microsoft_entra_id(self):
        self.assertEqual(door_sign_in.application_of(settings()), APPLICATION)
        # Whether the platform or the code of the door refuses a call without a token is not this module's business.
        self.assertEqual(door_sign_in.application_of(settings(require=False)), APPLICATION)

    def test_it_does_not_ask_when_the_built_in_authentication_is_off(self):
        self.assertIsNone(door_sign_in.application_of(settings(enabled=False)))
        for other in ("true", 1, None, "on"):
            found = settings()
            found["properties"]["platform"]["enabled"] = other
            self.assertIsNone(door_sign_in.application_of(found), other)

    def test_it_does_not_ask_when_microsoft_entra_id_is_no_provider(self):
        self.assertIsNone(door_sign_in.application_of(settings(provider=False)))
        found = settings()
        del found["properties"]["identityProviders"]["azureActiveDirectory"]
        self.assertIsNone(door_sign_in.application_of(found))

    def test_an_application_is_named_by_its_client_id_and_by_nothing_else(self):
        for other in ("", "   ", "gatehouse-doors", "api://" + APPLICATION, APPLICATION + "/x", None, 7, ["x"]):
            self.assertIsNone(door_sign_in.application_of(settings(client=other)), other)
        self.assertEqual(door_sign_in.application_of(settings(client=f" {APPLICATION} ")), APPLICATION)

    def test_what_is_no_setting_asks_for_nothing(self):
        for other in (None, [], "x", {}, {"properties": None}, {"properties": {"platform": "on"}},
                      {"properties": {"platform": {"enabled": True}, "identityProviders": []}},
                      {"properties": {"platform": {"enabled": True}, "identityProviders": {"azureActiveDirectory": {"registration": "x"}}}}):
            self.assertIsNone(door_sign_in.application_of(other), other)

    def test_the_settings_are_read_without_their_secrets_for_the_app_the_environment_names(self):
        cli = Cli()
        door_sign_in.read_settings("gatehousedev", "gatehousefn", cli)
        self.assertEqual(cli.asked, [["rest", "--method", "get", "--url",
                                      "/subscriptions/{subscriptionId}/resourceGroups/gatehousedev/providers/Microsoft.Web/sites/"
                                      "gatehousefn/config/authsettingsV2?api-version=2024-04-01"]])
        # The read that gives the secrets is another address, and it is never asked.
        self.assertNotIn("/list", cli.asked[0][-1])

    def test_a_name_that_is_no_name_is_never_put_into_an_address(self):
        cli = Cli()
        for group, name in (("a/b", "f"), ("g", "f?x=1"), ("", "f"), ("g", ".."), ("g g", "f")):
            with self.assertRaises(door_sign_in.Problem):
                door_sign_in.read_settings(group, name, cli)
        self.assertEqual(cli.asked, [])


class ADoorThatAsksForNothing(unittest.TestCase):
    def test_a_call_carries_nothing_more_and_one_line_says_so(self):
        cli = Cli(found=settings(enabled=False))
        signed, said = sign_in(cli)
        self.assertEqual(signed.headers(), {})
        self.assertEqual(said, ["SIGN IN: the door asks for none. A call carries its key."])
        self.assertEqual(cli.tokens_asked(), [])

    def test_the_settings_are_read_once_for_a_script(self):
        cli = Cli(found=settings(enabled=False))
        signed, said = sign_in(cli)
        for _ in range(5):
            self.assertEqual(signed.headers(), {})
        self.assertEqual(len(cli.asked), 1)
        self.assertEqual(len(said), 1)

    def test_without_the_two_names_nothing_is_read_and_nothing_is_said(self):
        for environment in ({}, {"RESOURCE_GROUP": "gatehousedev"}, {"FUNCTION_APP": "gatehousefn"}, {"RESOURCE_GROUP": "", "FUNCTION_APP": ""}):
            cli = Cli()
            signed, said = sign_in(cli, environment)
            self.assertEqual(signed.headers(), {})
            self.assertEqual((cli.asked, said), ([], []), environment)

    def test_settings_that_cannot_be_read_are_not_a_door_that_asks_for_nothing(self):
        cli = Cli(refuse_settings="the Azure CLI answered: AuthorizationFailed for (an id)")
        signed, said = sign_in(cli)
        self.assertEqual(signed.headers(), {})
        self.assertTrue(signed.unknown)
        self.assertEqual(said, [
            "SIGN IN: whether the door asks for a sign in could not be read (the Azure CLI answered: AuthorizationFailed for (an id)). "
            "A call carries its key alone. A door that asks for a sign in will refuse it with 401."])
        self.assertEqual(signed.headers(), {})
        self.assertEqual((len(cli.asked), len(said)), (1, 1), "it is read once and said once, also when the read failed")


class ADoorThatAsksForASignIn(unittest.TestCase):
    def test_a_call_carries_a_token_for_the_application_of_the_doors(self):
        cli = Cli()
        signed, said = sign_in(cli)
        self.assertEqual(signed.headers(), {"Authorization": "Bearer " + TOKEN})
        self.assertEqual(cli.tokens_asked(), [["account", "get-access-token", "--scope", APPLICATION + "/.default"]])
        self.assertEqual(said, ["SIGN IN: the door asks for a sign in with Microsoft Entra ID. A call carries a token of the Azure CLI beside its key."])

    def test_no_line_holds_the_token_or_an_id(self):
        cli = Cli()
        signed, said = sign_in(cli)
        signed.headers()
        for line in said:
            self.assertNotIn(TOKEN, line)
            self.assertNotRegex(line, AN_ID)
        code_said = []
        self.assertEqual(door_sign_in.main(say=code_said.append, environment=dict(WHERE), run=Cli()), 0)
        for line in code_said:
            self.assertNotIn(TOKEN, line)
            self.assertNotRegex(line, AN_ID)

    def test_a_token_is_kept_until_five_minutes_before_it_ends(self):
        clock = Clock()
        cli = Cli(expires_on=int(clock.at) + 3600)
        signed, _ = sign_in(cli, clock=clock)
        signed.headers()
        clock.at += 3299
        signed.headers()
        self.assertEqual(len(cli.tokens_asked()), 1, "55 minutes less a second: the same token")
        clock.at += 1
        cli.token = "eyJ.a-second-token.x"
        self.assertEqual(signed.headers(), {"Authorization": "Bearer eyJ.a-second-token.x"})
        self.assertEqual(len(cli.tokens_asked()), 2)

    def test_a_token_that_does_not_say_how_long_it_lasts_is_taken_for_ten_minutes(self):
        clock = Clock()
        for expires_on in (None, "soon", int(clock.at) - 5):
            cli = Cli(expires_on=expires_on)
            signed, _ = sign_in(cli, clock=clock)
            signed.headers()
            clock.at += 299
            signed.headers()
            self.assertEqual(len(cli.tokens_asked()), 1, expires_on)
            clock.at += 1
            signed.headers()
            self.assertEqual(len(cli.tokens_asked()), 2, expires_on)

    def test_a_token_that_ends_at_once_is_not_asked_for_at_every_call(self):
        clock = Clock()
        cli = Cli(expires_on=int(clock.at) + 60)
        signed, _ = sign_in(cli, clock=clock)
        signed.headers()
        clock.at += 29
        signed.headers()
        self.assertEqual(len(cli.tokens_asked()), 1)
        clock.at += 1
        signed.headers()
        self.assertEqual(len(cli.tokens_asked()), 2)

    def test_when_no_token_can_be_had_the_call_goes_with_its_key_and_one_line_says_why(self):
        cli = Cli(refuse_token="the Azure CLI answered: AADSTS700024: Client assertion is not within its valid time range")
        signed, said = sign_in(cli)
        self.assertEqual(signed.headers(), {})
        self.assertEqual(signed.headers(), {})
        self.assertEqual(len(said), 2)
        self.assertEqual(said[1], (
            "SIGN IN: the door asks for a sign in, and no token could be had (the Azure CLI answered: AADSTS700024: Client assertion "
            "is not within its valid time range). A call carries its key alone, and the door will refuse it with 401. "
            "A batch that waits longer than a token lasts is asked for in one run and read in another."))
        self.assertEqual(len(cli.tokens_asked()), 2, "it is asked for again at the next call, and said once")

    def test_a_token_that_can_be_had_again_is_used_again(self):
        clock = Clock()
        cli = Cli(expires_on=int(clock.at) + 3600)
        signed, said = sign_in(cli, clock=clock)
        signed.headers()
        clock.at += 3600
        cli.refuse_token = "the Azure CLI answered: no"
        self.assertEqual(signed.headers(), {}, "the old token has ended: it is not sent")
        cli.refuse_token = None
        cli.expires_on = int(clock.at) + 3600
        self.assertEqual(signed.headers(), {"Authorization": "Bearer " + TOKEN})
        cli.refuse_token = "the Azure CLI answered: no again"
        clock.at += 3600
        signed.headers()
        self.assertEqual(len([line for line in said if "no token could be had" in line]), 2, "each time it is lost, it is said once")

    def test_an_answer_without_a_token_is_no_token(self):
        for token in ("", "   ", None, 7):
            cli = Cli(token=token)
            signed, said = sign_in(cli)
            self.assertEqual(signed.headers(), {}, token)
            self.assertIn("the Azure CLI answered without a token", said[-1])


class TheCommand(unittest.TestCase):
    def run_it(self, cli, environment=WHERE):
        said = []
        return door_sign_in.main(say=said.append, environment=dict(environment), run=cli), said

    def test_it_ends_with_0_for_a_door_that_asks_for_nothing(self):
        self.assertEqual(self.run_it(Cli(found=settings(enabled=False))), (0, ["SIGN IN: the door asks for none. A call carries its key."]))

    def test_it_ends_with_0_when_a_token_was_had_and_prints_none(self):
        code, said = self.run_it(Cli())
        self.assertEqual(code, 0)
        self.assertEqual(said[-1], "SIGN IN: a token was had.")

    def test_it_ends_with_1_when_the_door_asks_and_no_token_can_be_had(self):
        code, said = self.run_it(Cli(refuse_token="the Azure CLI answered: no"))
        self.assertEqual(code, 1)
        self.assertIn("no token could be had", said[-1])

    def test_it_ends_with_1_when_the_settings_cannot_be_read(self):
        code, said = self.run_it(Cli(refuse_settings="the Azure CLI did not run: FileNotFoundError"))
        self.assertEqual(code, 1)
        self.assertIn("could not be read", said[-1])

    def test_it_ends_with_1_without_the_two_names(self):
        cli = Cli()
        self.assertEqual(self.run_it(cli, {}), (1, ["SIGN IN: RESOURCE_GROUP and FUNCTION_APP are not set, so nothing was read."]))
        self.assertEqual(cli.asked, [])


class TheAzureCli(unittest.TestCase):
    """What the module does with the Azure CLI itself: one command, and an answer without its ids."""

    def answered(self, returncode=0, stdout="{}", stderr=""):
        return mock.patch.object(door_sign_in.subprocess, "run",
                                 return_value=subprocess.CompletedProcess(["az"], returncode, stdout, stderr))

    def test_it_runs_one_command_and_reads_json(self):
        with self.answered(stdout='{"accessToken": "x"}') as ran:
            self.assertEqual(door_sign_in.az(["account", "get-access-token"]), {"accessToken": "x"})
        self.assertEqual(ran.call_args.args[0], ["az", "account", "get-access-token", "-o", "json"])
        self.assertNotIn("shell", ran.call_args.kwargs)

    def test_a_refusal_is_said_without_its_ids_and_without_a_second_line(self):
        refusal = ("WARNING: something\nERROR: (AuthorizationFailed) The client 'aaaaaaaa-1111-2222-3333-bbbbbbbbbbbb' with object id "
                   "'cccccccc-1111-2222-3333-dddddddddddd' does not have authorization to perform action 'Microsoft.Web/sites/config/read'\n")
        with self.answered(returncode=1, stderr=refusal):
            with self.assertRaises(door_sign_in.Problem) as raised:
                door_sign_in.az(["rest"])
        said = str(raised.exception)
        self.assertNotRegex(said, AN_ID)
        self.assertEqual(said, "the Azure CLI answered: ERROR: (AuthorizationFailed) The client '(an id)' with object id '(an id)' "
                               "does not have authorization to perform action 'Microsoft.Web/sites/config/read'")

    def test_a_long_answer_is_cut(self):
        with self.answered(returncode=1, stderr="ERROR: " + "x" * 2000):
            with self.assertRaises(door_sign_in.Problem) as raised:
                door_sign_in.az(["rest"])
        self.assertLessEqual(len(str(raised.exception)), len("the Azure CLI answered: ") + 300)

    def test_an_answer_that_is_no_json_and_a_cli_that_is_not_there_are_problems(self):
        with self.answered(stdout="not json"):
            with self.assertRaises(door_sign_in.Problem) as raised:
                door_sign_in.az(["rest"])
        self.assertEqual(str(raised.exception), "the Azure CLI did not answer in JSON")
        with mock.patch.object(door_sign_in.subprocess, "run", side_effect=FileNotFoundError("az")):
            with self.assertRaises(door_sign_in.Problem) as raised:
                door_sign_in.az(["rest"])
        self.assertEqual(str(raised.exception), "the Azure CLI did not run: FileNotFoundError")
        with mock.patch.object(door_sign_in.subprocess, "run", side_effect=subprocess.TimeoutExpired("az", 120)):
            with self.assertRaises(door_sign_in.Problem):
                door_sign_in.az(["rest"])

    def test_a_refusal_with_nothing_printed_is_still_a_problem(self):
        with self.answered(returncode=2, stderr="  \n"):
            with self.assertRaises(door_sign_in.Problem) as raised:
                door_sign_in.az(["rest"])
        self.assertEqual(str(raised.exception), "the Azure CLI answered: nothing")


class Sent:
    """The requests a test sent."""

    def __init__(self):
        self.requests = []


def opened(sent):
    """Stands in for urlopen: keeps each request and answers 200."""
    answer = mock.MagicMock()
    answer.__enter__.return_value = mock.MagicMock(status=200, read=lambda: b"{}")

    def urlopen(request, timeout=None):
        sent.requests.append(request)
        return answer

    return urlopen


def headers_of(request):
    return {name.lower(): value for name, value in request.header_items()}


class TheCallsOfTheScripts(unittest.TestCase):
    """The one call that the read, the evaluation, the deletion, the results and the reassessment share, and the call of the indexer."""

    def calling(self, signed_headers, function, *arguments, **options):
        sent = Sent()
        with mock.patch.object(door_sign_in, "headers", return_value=signed_headers), \
                mock.patch("urllib.request.urlopen", opened(sent)):
            function(*arguments, **options)
        return [headers_of(request) for request in sent.requests]

    def test_the_shared_call_carries_the_token_beside_the_key(self):
        (sent,) = self.calling({"Authorization": "Bearer " + TOKEN}, run_evaluation.call, "GET", f"https://{HOST}/api/systems/4/assessment", "the-key")
        self.assertEqual(sent["authorization"], "Bearer " + TOKEN)
        self.assertEqual(sent["x-functions-key"], "the-key")
        self.assertIn("x-gatehouse-caller", sent)

    def test_the_shared_call_carries_nothing_more_for_a_door_that_asks_for_nothing(self):
        (sent,) = self.calling({}, run_evaluation.call, "POST", f"https://{HOST}/api/evaluations", "the-key", {"a": 1})
        self.assertNotIn("authorization", sent)
        self.assertEqual(sorted(sent), ["content-type", "x-functions-key", "x-gatehouse-caller"])

    def test_the_shared_call_can_be_made_with_the_key_alone(self):
        sent = Sent()
        with mock.patch.object(door_sign_in, "headers", side_effect=AssertionError("no token is asked for")), \
                mock.patch("urllib.request.urlopen", opened(sent)):
            run_evaluation.call("GET", f"https://{HOST}/api/systems/4/assessment", "the-key", sign_in=False)
        self.assertNotIn("authorization", headers_of(sent.requests[0]))

    def test_the_scripts_that_share_the_call_are_the_ones_that_call_a_door(self):
        for name in ("run_read", "run_deletion", "run_results", "run_reassessment"):
            text = (ROOT / "ops" / f"{name}.py").read_text(encoding="utf-8")
            self.assertRegex(text, r"(?m)^from run_evaluation import .*\bcall\b", name)
        # No script builds a call with a key of its own beside the shared one and the indexer's.
        for path in sorted((ROOT / "ops").glob("*.py")):
            if path.name in ("run_evaluation.py", "run_indexer.py"):
                continue
            self.assertNotIn("x-functions-key", path.read_text(encoding="utf-8"), path.name)

    def test_the_call_of_the_indexer_carries_the_token_beside_the_key(self):
        (sent,) = self.calling({"Authorization": "Bearer " + TOKEN}, run_indexer.call, HOST, "the-key", False)
        self.assertEqual((sent["authorization"], sent["x-functions-key"]), ("Bearer " + TOKEN, "the-key"))
        (sent,) = self.calling({}, run_indexer.call, HOST, "the-key", True)
        self.assertNotIn("authorization", sent)

    def test_a_knock_without_a_key_carries_no_token_either(self):
        import run_deletion
        sent = Sent()
        with mock.patch.object(door_sign_in, "headers", side_effect=AssertionError("a knock asks for no token")), \
                mock.patch("urllib.request.urlopen", opened(sent)):
            run_read.knock(f"https://{HOST}/api/systems/4/assessment")
            run_deletion.knock_without_a_key(f"https://{HOST}/api/deletions")
        for request in sent.requests:
            sent_headers = headers_of(request)
            self.assertNotIn("authorization", sent_headers)
            self.assertNotIn("x-functions-key", sent_headers)

    def test_in_a_test_the_shared_call_reads_nothing_from_azure(self):
        """The suite never has the two names in its environment, so no test starts the Azure CLI."""
        with mock.patch.object(door_sign_in, "_ONE", None), mock.patch.dict("os.environ", {}, clear=False) as environment, \
                mock.patch.object(door_sign_in.subprocess, "run", side_effect=AssertionError("the Azure CLI is not run")):
            environment.pop("RESOURCE_GROUP", None)
            environment.pop("FUNCTION_APP", None)
            self.assertEqual(door_sign_in.headers(), {})
            self.assertFalse(door_sign_in.asks())


class Door:
    """Stands in for the read door: one record, and what it was asked."""

    def __init__(self):
        self.asked = []

    def __call__(self, method, url, key, body=None, timeout=60):
        self.asked.append((method, url, key))
        return 404, "No assessment is on record for that work item."


class AReadKnocksASecondTime(unittest.TestCase):
    """At a door that asks for a sign in, a call with the key and without a token must be refused."""

    def reading(self, asks, status=401, systems=({"workItemId": 6},), run_key="the-run-key"):
        knocked, said, door = [], [], Door()

        def with_the_key(url, key):
            knocked.append((url, key))
            return status

        code = run_read.run(run_read.check_request({"reason": REASON, "systems": list(systems)}), HOST, "the-key", call=door,
                            say=said.append, sleep=lambda seconds: None, knock=lambda url: 401, run_key=run_key,
                            asks_for_a_sign_in=lambda: asks, knock_with_the_key=with_the_key)
        return code, said, knocked, door

    def test_a_door_that_asks_for_nothing_is_not_knocked_at_a_second_time(self):
        code, said, knocked, _ = self.reading(False)
        self.assertEqual((code, knocked), (0, []))
        self.assertEqual([line for line in said if line.startswith("DOOR: ")], ["DOOR: a call without a key is refused (401)."])

    def test_a_door_that_asks_is_knocked_at_with_the_key_alone_before_any_read(self):
        code, said, knocked, door = self.reading(True)
        self.assertEqual(code, 0)
        self.assertEqual(knocked, [(f"https://{HOST}/api/systems/6/assessment", "the-key")])
        self.assertEqual(said[:2], ["DOOR: a call without a key is refused (401).",
                                    "DOOR: a call with the key and without a sign in is refused (401)."])
        self.assertEqual(len(door.asked), 1, "the read itself goes through the call that carries the token")

    def test_a_door_that_answers_the_key_alone_makes_the_job_red(self):
        for status in (200, 404, 400):
            code, said, _, _ = self.reading(True, status)
            self.assertEqual(code, 1, status)
            self.assertIn(f"FAILED: the door answered {status} to a call with its key and without a sign in. "
                          "It asks for a sign in, so it must refuse it.", said)

    def test_403_is_a_refusal_too(self):
        code, said, _, _ = self.reading(True, 403)
        self.assertEqual(code, 0)
        self.assertIn("DOOR: a call with the key and without a sign in is refused (403).", said)

    def test_a_door_that_does_not_answer_shows_nothing_and_the_read_goes_on(self):
        for status in (0, 503):
            code, said, _, _ = self.reading(True, status)
            self.assertEqual(code, 0)
            self.assertIn(f"DOOR: the call with the key and without a sign in got no answer from the door ({status}), "
                          "so this read does not show that it is refused.", said)

    def test_the_door_of_one_run_is_knocked_at_with_its_own_key(self):
        by_revision = {"workItemId": 13, "revision": 14, "promptVersion": "assessment-v15"}
        code, said, knocked, _ = self.reading(True, systems=({"workItemId": 6}, by_revision))
        named = run_read.run_id_of(13, 14, "assessment-v15")
        self.assertEqual(knocked, [(f"https://{HOST}/api/systems/6/assessment", "the-key"),
                                   (f"https://{HOST}/api/runs/13/{named}", "the-run-key")])
        self.assertIn("DOOR: a call with the key and without a sign in is refused at the door of one run too (401).", said)

    def test_the_knock_with_the_key_alone_is_the_shared_call_without_a_token(self):
        with mock.patch.object(run_read, "call", return_value=(401, "")) as called:
            self.assertEqual(run_read.with_the_key_alone(f"https://{HOST}/api/systems/6/assessment", "the-key"), 401)
        called.assert_called_once_with("GET", f"https://{HOST}/api/systems/6/assessment", "the-key", sign_in=False)

    def test_whether_the_door_asks_is_read_before_the_first_knock(self):
        order = []

        def asks():
            order.append("asks")
            return False

        run_read.run(run_read.check_request({"reason": REASON, "systems": [{"workItemId": 6}]}), HOST, "the-key", call=Door(),
                     say=lambda line: order.append(line), sleep=lambda seconds: None, knock=lambda url: 401,
                     asks_for_a_sign_in=asks)
        self.assertEqual(order[0], "asks")


class ACallerThatIsNotOnTheList(unittest.TestCase):
    """A request can say that the caller is not on the list of callers of the door. That is how
    it is shown that the door holds a caller against its list, and that a list with nobody on
    it lets nobody in. A 403 alone does not show it, so the door is asked twice with the same
    key: without a token and with one. Only 401 and then 403 make the job green."""

    RECORD = '{"runId": "run-0123456789abcdef", "state": "Approved", "findings": [{"id": "F01", "result": "met"}]}'

    def expecting(self, asks=True, alone=401, status=403, without_a_key=401, body=""):
        knocked, said, asked = [], [], []

        def with_the_key(url, key):
            knocked.append((url, key))
            return alone

        def door(method, url, key, body_sent=None, timeout=60):
            asked.append((method, url, key, body_sent))
            return status, body

        request = run_read.check_request({"reason": REASON, "systems": [{"workItemId": 6}], "expectNotOnTheList": True})
        code = run_read.run(request, HOST, "the-key", call=door, say=said.append, sleep=lambda seconds: None,
                            knock=lambda url: without_a_key, run_key="the-run-key",
                            asks_for_a_sign_in=lambda: asks, knock_with_the_key=with_the_key)
        return code, said, knocked, asked

    def test_401_without_a_token_and_403_with_one_is_what_the_request_expects(self):
        code, said, knocked, asked = self.expecting()
        self.assertEqual(code, 0)
        self.assertEqual(said, [
            "DOOR: a call without a key is refused (401).",
            "DOOR: a call with the key and without a sign in is refused (401).",
            "DOOR: a call with the key and the token of this caller is refused (403), and the same call without the token is refused "
            "another way (401). So the door took the token and refused who it names: this caller is not on the list.",
            "READ: nothing was read, as the request expects. The door refuses this caller."])
        url = f"https://{HOST}/api/systems/6/assessment"
        # The two calls of the pair go to one address with one key: the token is what differs.
        self.assertEqual(knocked[-1], (url, "the-key"))
        self.assertEqual(asked, [("GET", url, "the-key", None)])

    def test_the_same_answer_to_both_calls_does_not_show_that_the_list_refused(self):
        for alone in (403, 0, 503, 200, 404):
            code, said, _, _ = self.expecting(alone=alone)
            self.assertEqual(code, 1, alone)
            self.assertIn(f"FAILED: the door answered 403 to a call with the key and a token, and {alone} to the same call without the "
                          "token. Only 401 without a token and 403 with one show that the door took the token and refused its caller.", said)
            self.assertEqual(said[-1], "READ: nothing was read, and not as expected. A line above that begins with FAILED says why.")

    def test_a_401_to_a_call_with_a_token_says_that_the_door_did_not_take_the_token(self):
        code, said, _, _ = self.expecting(status=401)
        self.assertEqual(code, 1)
        (line,) = [line for line in said if line.startswith("FAILED")]
        self.assertIn("A caller that is not on the list gets 403.", line)
        self.assertIn("the door did not take the token", line)
        self.assertIn("no token could be had", line)
        self.assertIn("the application, the issuer or the version of the token", line)

    def test_a_door_that_reads_for_the_caller_is_red_and_the_record_is_not_printed(self):
        for status in (200, 404):
            code, said, _, _ = self.expecting(status=status, body=self.RECORD)
            self.assertEqual(code, 1, status)
            self.assertIn(f"FAILED: the door answered {status} to a caller that the request says is not on its list. It must refuse it "
                          "with 403. The call reached the code of the door, so the list did not hold this caller out.", said)
            self.assertNotIn("run-0123456789abcdef", "\n".join(said))
            self.assertNotIn("SYSTEM", "\n".join(said))

    def test_another_answer_is_red_and_says_no_more_than_it_knows(self):
        code, said, _, _ = self.expecting(status=429)
        self.assertEqual(code, 1)
        self.assertIn("FAILED: the door answered 429 to a caller that the request says is not on its list. It must refuse it with 403.", said)

    def test_a_door_that_does_not_answer_is_asked_again_and_then_shows_nothing(self):
        for status in (0, 503):
            code, said, _, asked = self.expecting(status=status)
            self.assertEqual((code, len(asked)), (1, 3), status)
            self.assertIn(f"FAILED: the call with the key and a token got no answer from the door ({status}), so this read does not show "
                          "that the list is held.", said)

    def test_a_door_without_a_sign_in_has_no_list_and_is_asked_nothing(self):
        code, said, knocked, asked = self.expecting(asks=False)
        self.assertEqual((code, knocked, asked), (1, [], []))
        self.assertIn("FAILED: the request expects a door that refuses a caller that is not on its list, and this read found no sign in "
                      "at the door. A door without a sign in has no list.", said)

    def test_a_door_that_answers_a_call_without_a_key_is_red_whatever_the_pair_says(self):
        code, said, _, _ = self.expecting(without_a_key=200)
        self.assertEqual(code, 1)
        self.assertIn("FAILED: the door answered 200 to a call without a key. It must refuse it.", said)
        self.assertEqual(said[-1], "READ: nothing was read, and not as expected. A line above that begins with FAILED says why.")

    def test_such_a_request_names_one_system_and_expects_nothing_of_a_record(self):
        def check(**request):
            return run_read.check_request({"reason": REASON, **request})

        for wrong in ("yes", 1, None, "true"):
            with self.assertRaisesRegex(SystemExit, "\"expectNotOnTheList\" must be true or false"):
                check(systems=[{"workItemId": 6}], expectNotOnTheList=wrong)
        by_revision = {"workItemId": 6, "revision": 3, "promptVersion": "assessment-v15"}
        for systems in ([{"workItemId": 6}, {"workItemId": 7}], [{"workItemId": 6, "expectState": "Approved"}],
                        [{"workItemId": 6, "approved": True}], [{"workItemId": 6, "expectFilesRead": 1}], [by_revision]):
            with self.assertRaisesRegex(SystemExit, "names one system by its workItemId alone"):
                check(systems=systems, expectNotOnTheList=True)
        for full in (True, False):
            with self.assertRaisesRegex(SystemExit, "names one system by its workItemId alone"):
                check(systems=[{"workItemId": 6}], expectNotOnTheList=True, full=full)
        self.assertTrue(check(systems=[{"workItemId": 6}], expectNotOnTheList=True)["expectNotOnTheList"])

    def test_a_request_that_says_false_is_an_ordinary_read(self):
        request = run_read.check_request({"reason": REASON, "expectNotOnTheList": False, "full": False,
                                          "systems": [{"workItemId": 6}, {"workItemId": 7, "expectState": "Approved"}]})
        said, door = [], Door()
        code = run_read.run(request, HOST, "the-key", call=door, say=said.append, sleep=lambda seconds: None, knock=lambda url: 401,
                            asks_for_a_sign_in=lambda: True, knock_with_the_key=lambda url, key: 401)
        self.assertEqual(len(door.asked), 2)
        self.assertEqual(code, 1, "work item 7 has nothing on record and a state is expected")
        self.assertTrue(said[-1].startswith("READ: 2 system(s)"), said[-1])

    def test_the_script_says_what_the_expectation_is_for(self):
        head = (ROOT / "ops" / "run_read.py").read_text(encoding="utf-8").split('"""')[1]
        self.assertIn('"expectNotOnTheList": true', head)
        self.assertIn("401 to the first and 403 to the second", head)


class TheWorkflows(unittest.TestCase):
    """A script reads the settings of the app the workflow names. So each workflow that runs a
    script that calls a door names the resource group and the app for every step."""

    CALLS_A_DOOR = ("run_read.py", "run_evaluation.py", "run_deletion.py", "run_results.py", "run_reassessment.py", "run_indexer.py")

    def test_each_workflow_that_calls_a_door_names_the_app(self):
        found = 0
        for path in sorted((ROOT / ".github" / "workflows").glob("*.yml")):
            text = path.read_text(encoding="utf-8")
            if not any(f"python3 ops/{script}" in text for script in self.CALLS_A_DOOR):
                continue
            found += 1
            top = text[:text.index("\njobs:")]
            self.assertRegex(top, r"(?m)^env:\n(?:  .*\n)*?  RESOURCE_GROUP: \S+", path.name)
            self.assertRegex(top, r"(?m)^  FUNCTION_APP: \S+", path.name)
            self.assertIn("azure/login@", text, path.name)
        self.assertEqual(found, 6)

    def test_no_workflow_names_an_application_of_the_doors(self):
        for path in sorted((ROOT / ".github" / "workflows").glob("*.yml")):
            text = path.read_text(encoding="utf-8")
            self.assertNotRegex(text, AN_ID, path.name)
            if any(f"python3 ops/{script}" in text for script in self.CALLS_A_DOOR):
                # The script asks for the token of a door. A workflow asks for none: the one that reads a queue asks for its own.
                self.assertNotIn("get-access-token", text, path.name)


if __name__ == "__main__":
    unittest.main()

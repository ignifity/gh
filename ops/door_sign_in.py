#!/usr/bin/env python3
"""A sign in at the doors, beside the key. Standard library only.

A door of Gatehouse opens with a Function key. An organization can also ask a caller to sign
in with Microsoft Entra ID: the built-in authentication of the Function app then holds a token
against the tenant, the application of the doors and a list of callers
(docs/data-control-design.md, decision 19). This module is how a script of the pipeline learns
whether the door asks for that, and how it gets the token.

  headers()   what a call to a door carries beside its key: nothing when the door asks for no
              sign in, and {"Authorization": "Bearer ..."} when it does.

Whether the door asks is read from Azure Resource Manager and never from a file of the
repository: the settings of the built-in authentication of the app (authsettingsV2), read
without its secrets. So no id of an application stands in the repository or in a variable of
the pipeline, and nothing changes for a door that asks for nothing. The read happens once for
a script, and one line says what it found.

The token comes from the Azure CLI, as whoever is signed in there: in a workflow the identity
of the pipeline, by hand the person. It is asked for the application the settings name, kept
in memory until five minutes before it ends, and then asked for again. It is never printed and
never written. What the Azure CLI answers to a refused request is printed without its ids.

A limit, said plainly. In a workflow the Azure CLI is signed in with a token of the run that
GitHub gave it, and that token lasts minutes. So the first token for the door is had, and one
asked for an hour later may be refused. A batch that waits longer than a token lasts is asked
for in one run and read in another, as the long ones are already. When a token cannot be had,
one line says so and the call goes with its key alone: the door then answers 401.

The script needs RESOURCE_GROUP and FUNCTION_APP in its environment, as every workflow that
calls a door has them. Without them it reads nothing and adds nothing: a script run in a test
or by hand against another host is left as it was.
"""
from __future__ import annotations

import json
import os
import re
import subprocess
import time

AUTH_SETTINGS = ("/subscriptions/{{subscriptionId}}/resourceGroups/{group}/providers/Microsoft.Web/sites/"
                 "{name}/config/authsettingsV2?api-version=2024-04-01")
EARLY = 300    # a token is asked for again five minutes before it ends
ASSUMED = 600  # how long a token is taken to last when the Azure CLI does not say
ID = re.compile(r"[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}")
WHOLE_ID = re.compile(r"^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$")
NAME = re.compile(r"^[A-Za-z0-9][A-Za-z0-9-]{0,62}$")

OFF = "SIGN IN: the door asks for none. A call carries its key."
ON = "SIGN IN: the door asks for a sign in with Microsoft Entra ID. A call carries a token of the Azure CLI beside its key."
UNKNOWN = ("SIGN IN: whether the door asks for a sign in could not be read ({why}). A call carries its key alone. "
           "A door that asks for a sign in will refuse it with 401.")
NO_TOKEN = ("SIGN IN: the door asks for a sign in, and no token could be had ({why}). A call carries its key alone, "
            "and the door will refuse it with 401. A batch that waits longer than a token lasts is asked for in one run "
            "and read in another.")


class Problem(Exception):
    """Why a setting could not be read or a token could not be had, in words that hold no id and no token."""


def plain(text) -> str:
    """One line of what a service answered, without its ids, and short."""
    return ID.sub("(an id)", " ".join(str(text).split()))[:300]


def az(arguments: list, timeout=120):
    """Runs the Azure CLI and gives what it printed as JSON."""
    try:
        done = subprocess.run(["az", *arguments, "-o", "json"], capture_output=True, text=True, timeout=timeout)
    except (OSError, subprocess.TimeoutExpired) as error:
        raise Problem(f"the Azure CLI did not run: {type(error).__name__}") from None
    if done.returncode != 0:
        said = [line for line in (done.stderr or done.stdout or "").strip().splitlines() if line.strip()]
        raise Problem("the Azure CLI answered: " + plain(said[-1] if said else "nothing"))
    try:
        return json.loads(done.stdout)
    except ValueError:
        raise Problem("the Azure CLI did not answer in JSON") from None


def application_of(settings) -> str | None:
    """The client id of the application a token for the door is asked for, or None when the
    door asks for no sign in. The door asks when the built-in authentication of the app is on
    and Microsoft Entra ID is one of its providers. Whether a call without a token is then
    refused by the platform or by the code of the door is not this module's business: a caller
    that can sign in does."""
    if not isinstance(settings, dict):
        return None
    properties = settings.get("properties") if isinstance(settings.get("properties"), dict) else settings
    platform = properties.get("platform")
    if not isinstance(platform, dict) or platform.get("enabled") is not True:
        return None
    providers = properties.get("identityProviders")
    provider = providers.get("azureActiveDirectory") if isinstance(providers, dict) else None
    if not isinstance(provider, dict) or provider.get("enabled") is False:
        return None
    registration = provider.get("registration")
    client = registration.get("clientId") if isinstance(registration, dict) else None
    return client.strip() if isinstance(client, str) and WHOLE_ID.match(client.strip()) else None


def read_settings(group: str, name: str, run=az):
    """The settings of the built-in authentication of the app, without its secrets."""
    if not NAME.match(group) or not NAME.match(name):
        raise Problem("RESOURCE_GROUP or FUNCTION_APP is not a name")
    return run(["rest", "--method", "get", "--url", AUTH_SETTINGS.format(group=group, name=name)])


def token_for(application: str, run=az, clock=time.time):
    """A token for the application of the doors from the Azure CLI, as whoever is signed in
    there. Returns (token, seconds it lasts)."""
    answer = run(["account", "get-access-token", "--scope", application + "/.default"])
    token = answer.get("accessToken") if isinstance(answer, dict) else None
    if not isinstance(token, str) or not token.strip():
        raise Problem("the Azure CLI answered without a token")
    try:
        lasts = int(answer.get("expires_on")) - int(clock())
    except (TypeError, ValueError):
        lasts = 0
    return token.strip(), lasts if lasts > 0 else ASSUMED


class SignIn:
    """What one script knows about the sign in of the door: read once, said once."""

    def __init__(self, environment=None, run=az, clock=time.time, say=print):
        self.environment = os.environ if environment is None else environment
        self.run, self.clock, self.say = run, clock, say
        self.looked = False
        self.application = None
        self.token = None
        self.until = 0.0
        self.said_no_token = False
        self.unknown = False  # the settings could not be read

    def look(self) -> None:
        """Reads once whether the door asks for a sign in, and says it."""
        self.looked = True
        group, name = self.environment.get("RESOURCE_GROUP"), self.environment.get("FUNCTION_APP")
        if not group or not name:
            return  # not a run against the door of a known app: nothing is read and nothing is said
        try:
            self.application = application_of(read_settings(group, name, self.run))
        except Problem as problem:
            self.unknown = True
            self.say(UNKNOWN.format(why=problem))
            return
        self.say(OFF if self.application is None else ON)

    def headers(self) -> dict:
        """What a call to a door carries beside its key."""
        if not self.looked:
            self.look()
        if self.application is None:
            return {}
        if self.token is None or self.clock() >= self.until:
            try:
                token, lasts = token_for(self.application, self.run, self.clock)
            except Problem as problem:
                self.token = None
                if not self.said_no_token:
                    self.say(NO_TOKEN.format(why=problem))
                    self.said_no_token = True
                return {}
            self.token, self.until, self.said_no_token = token, self.clock() + max(lasts - EARLY, 30), False
        return {"Authorization": "Bearer " + self.token}


_ONE = None


def one() -> SignIn:
    """The one sign in of this script."""
    global _ONE
    if _ONE is None:
        _ONE = SignIn()
    return _ONE


def headers() -> dict:
    """What a call of this script to a door carries beside its key."""
    return one().headers()


def asks() -> bool:
    """Whether the door asks for a sign in. The first call reads it and says it."""
    signed = one()
    if not signed.looked:
        signed.look()
    return signed.application is not None


def main(argv=None, say=print, environment=None, run=az) -> int:
    """Says whether the door of the app asks for a sign in, and whether a token can be had. It
    prints no token. 0 when the door asks for none or a token was had, 1 otherwise."""
    one = SignIn(environment=environment, run=run, say=say)
    if not one.environment.get("RESOURCE_GROUP") or not one.environment.get("FUNCTION_APP"):
        say("SIGN IN: RESOURCE_GROUP and FUNCTION_APP are not set, so nothing was read.")
        return 1
    got = one.headers()
    if got:
        say("SIGN IN: a token was had.")
    return 0 if got or (one.application is None and not one.unknown) else 1


if __name__ == "__main__":
    raise SystemExit(main())

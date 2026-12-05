"""Minimal Azure DevOps REST client for process work. Standard library only.

Sign in with the Azure CLI first (az login). The token comes from
`az account get-access-token` and is never printed or stored. No PAT.
"""
from __future__ import annotations

import json
import shutil
import subprocess
import urllib.error
import urllib.parse
import urllib.request

API_VERSION = "7.1"
ADO_RESOURCE = "499b84ac-1321-427f-aa17-267ca6975798"  # Azure DevOps, for Entra tokens


class AdoError(RuntimeError):
    def __init__(self, method, path, status, detail):
        super().__init__(f"{method} {path} failed with {status}: {detail}")
        self.status = status


def az_token():
    az = shutil.which("az")
    if not az:
        raise SystemExit("Azure CLI not found. Install it, then run: az login")
    done = subprocess.run(
        [az, "account", "get-access-token", "--resource", ADO_RESOURCE,
         "--query", "accessToken", "-o", "tsv"],
        capture_output=True, text=True)
    token = done.stdout.strip()
    if done.returncode != 0 or not token:
        raise SystemExit("No token. Run: az login (use the tenant that owns the Azure DevOps organization)")
    return token


class Ado:
    def __init__(self, org="cloudagile-inc", base_url=None, authenticate=True):
        self.base = (base_url or f"https://dev.azure.com/{org}").rstrip("/")
        self.token = az_token() if authenticate else None
        # An explicit base url is only used by the local tests: skip any system proxy.
        handlers = [urllib.request.ProxyHandler({})] if base_url else []
        self.opener = urllib.request.build_opener(*handlers)

    def call(self, method, path, body=None, content_type=None, **params):
        query = urllib.parse.urlencode({"api-version": API_VERSION, **params})
        data = None if body is None else json.dumps(body).encode("utf-8")
        request = urllib.request.Request(f"{self.base}{path}?{query}", data=data, method=method)
        request.add_header("Accept", "application/json")
        if data is not None:
            # Work item writes use JSON Patch and refuse plain application/json.
            request.add_header("Content-Type", content_type or "application/json")
        if self.token:
            request.add_header("Authorization", f"Bearer {self.token}")
        try:
            with self.opener.open(request, timeout=60) as response:
                raw = response.read()
        except urllib.error.HTTPError as error:
            detail = error.read().decode("utf-8", "replace")[:500]
            raise AdoError(method, path, error.code, detail) from None
        return json.loads(raw) if raw else None

    def get(self, path, **params):
        return self.call("GET", path, **params)

    def post(self, path, body):
        return self.call("POST", path, body)

    def patch(self, path, body):
        return self.call("PATCH", path, body)

    def put(self, path, body):
        return self.call("PUT", path, body)

    def delete(self, path):
        return self.call("DELETE", path)


def find_process(ado, name):
    processes = ado.get("/_apis/work/processes")["value"]
    for process in processes:
        if process["name"].lower() == name.lower():
            return process
    names = ", ".join(sorted(p["name"] for p in processes))
    raise SystemExit(f'Process "{name}" not found. Processes here: {names}')

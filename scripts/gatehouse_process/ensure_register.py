#!/usr/bin/env python3
"""Create the synthetic register's AISystem work items in project Gatehouse.

Reads every register/*.json, finds existing AISystem work items by title and
creates only the missing ones. Safe to run again: a second run changes nothing.

  python scripts/gatehouse_process/ensure_register.py            preview only
  python scripts/gatehouse_process/ensure_register.py --apply    asks for a typed yes

Needs az login on the tenant that owns the organization. The owner field is
set to the signed in user, read from the connection data.
"""
from __future__ import annotations

import argparse
import json
from pathlib import Path

from ado import Ado

REGISTER = Path(__file__).resolve().parents[2] / "register"
PROJECT = "Gatehouse"
PATCH = "application/json-patch+json"

FIELDS = {
    "intendedUse": "Custom.GatehouseIntendedUse",
    "riskTier": "Custom.GatehouseRiskTier",
    "frameworks": "Custom.GatehouseFrameworks",
}


def load_register():
    entries = []
    for path in sorted(REGISTER.glob("*.json")):
        entry = json.loads(path.read_text(encoding="utf-8"))
        missing = [k for k in ("title", "description", *FIELDS) if not entry.get(k)]
        if missing:
            raise SystemExit(f"{path.name} is missing {', '.join(missing)}")
        entries.append(entry)
    if not entries:
        raise SystemExit(f"No register entries found in {REGISTER}")
    return entries


def existing_titles(ado):
    """Titles of AISystem work items already in the project, by WIQL."""
    wiql = {"query": "SELECT [System.Id] FROM WorkItems "
                     "WHERE [System.TeamProject] = @project AND [System.WorkItemType] = 'AISystem'"}
    found = ado.post(f"/{PROJECT}/_apis/wit/wiql", wiql).get("workItems", [])
    if not found:
        return set()
    ids = ",".join(str(item["id"]) for item in found)
    items = ado.get("/_apis/wit/workitems", ids=ids, fields="System.Title")["value"]
    return {item["fields"]["System.Title"] for item in items}


def patch_document(entry, owner):
    operations = [
        {"op": "add", "path": "/fields/System.Title", "value": entry["title"]},
        {"op": "add", "path": "/fields/System.Description", "value": entry["description"]},
        {"op": "add", "path": "/fields/Custom.GatehouseSystemOwner", "value": owner},
    ]
    for key, reference in FIELDS.items():
        operations.append({"op": "add", "path": f"/fields/{reference}", "value": entry[key]})
    return operations


def ensure(ado, apply, say=print):
    entries = load_register()
    have = existing_titles(ado)
    # connectionData refuses api-version 7.1 ("resource is under preview", proven 4 Nov);
    # it wants the -preview form even though the rest of 7.1 is final.
    owner = ado.get("/_apis/connectionData",
                    **{"api-version": "7.1-preview"})["authenticatedUser"]["providerDisplayName"]
    changes = 0
    for entry in entries:
        if entry["title"] in have:
            say(f'  "{entry["title"]}" exists')
            continue
        changes += 1
        if not apply:
            say(f'  would create "{entry["title"]}" ({entry["riskTier"]})')
            continue
        made = ado.call("POST", f"/{PROJECT}/_apis/wit/workitems/$AISystem",
                        patch_document(entry, owner), content_type=PATCH)
        say(f'  created "{entry["title"]}" as work item {made["id"]}')
    return changes


def main(argv=None):
    parser = argparse.ArgumentParser()
    parser.add_argument("--apply", action="store_true")
    parser.add_argument("--yes", action="store_true", help="Skip the typed confirmation")
    parser.add_argument("--org", default="cloudagile-inc")
    parser.add_argument("--base-url", help="Override for tests")
    arguments = parser.parse_args(argv)

    if arguments.apply and not arguments.yes:
        answer = input(f'Type yes to create missing register work items in project {PROJECT}: ')
        if answer.strip().lower() != "yes":
            print("Cancelled.")
            return 1

    ado = Ado(org=arguments.org, base_url=arguments.base_url,
              authenticate=arguments.base_url is None)
    changes = ensure(ado, arguments.apply)
    if changes == 0:
        print("Nothing to do.")
    elif not arguments.apply:
        print(f"{changes} change(s) would be made. Run with --apply to make them.")
    else:
        print(f"{changes} change(s) made.")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())

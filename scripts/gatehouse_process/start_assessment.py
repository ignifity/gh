#!/usr/bin/env python3
"""Move one register card to Drafting, which starts its assessment run.

  python scripts/gatehouse_process/start_assessment.py --id 5            preview only
  python scripts/gatehouse_process/start_assessment.py --id 5 --apply    asks for a typed yes

The state change fires the workitem.updated service hook; the Intake publishes
AssessmentRequested; the hub runs the spoke. Needs az login on the tenant that
owns the organization, like the other process scripts.
"""
from __future__ import annotations

import argparse

from ado import Ado

PROJECT = "Gatehouse"
PATCH = "application/json-patch+json"
TARGET = "Drafting"


def start(ado, work_item_id: int, apply: bool, say=print) -> int:
    item = ado.get(f"/{PROJECT}/_apis/wit/workitems/{work_item_id}")
    fields = item["fields"]
    title = fields.get("System.Title", "?")
    state = fields.get("System.State", "?")
    say(f'Work item {work_item_id}: "{title}" is in state {state} (revision {item.get("rev", "?")})')

    if state == TARGET:
        say(f"Already {TARGET}; nothing to do.")
        return 0

    if not apply:
        say(f"Would move it to {TARGET}. Run with --apply to make the move.")
        return 1

    ado.call("PATCH", f"/{PROJECT}/_apis/wit/workitems/{work_item_id}",
             [{"op": "add", "path": "/fields/System.State", "value": TARGET}],
             content_type=PATCH)
    say(f"Moved to {TARGET}. The service hook fires the assessment now.")
    return 1


def main(argv=None):
    parser = argparse.ArgumentParser()
    parser.add_argument("--id", type=int, required=True, help="the AISystem work item id")
    parser.add_argument("--apply", action="store_true")
    parser.add_argument("--yes", action="store_true", help="Skip the typed confirmation")
    parser.add_argument("--org", default="cloudagile-inc")
    parser.add_argument("--base-url", help="Override for tests")
    arguments = parser.parse_args(argv)

    if arguments.apply and not arguments.yes:
        answer = input(f"Type yes to move work item {arguments.id} to {TARGET} and start its assessment: ")
        if answer.strip().lower() != "yes":
            print("Cancelled.")
            return 1

    ado = Ado(org=arguments.org, base_url=arguments.base_url,
              authenticate=arguments.base_url is None)
    start(ado, arguments.id, arguments.apply)
    return 0


if __name__ == "__main__":
    raise SystemExit(main())

#!/usr/bin/env python3
"""Export the Gatehouse inherited process to JSON, so the process lives in git.

  python scripts/gatehouse_process/export_process.py

Writes process/gatehouse-process.export.json. The file is sorted and has no
timestamps, so a change in the process shows up as a small diff in a pull request.
Types the process has not changed (system types) are listed by name only.
"""
from __future__ import annotations

import argparse
import json
from pathlib import Path

from ado import Ado, find_process

OUT = Path(__file__).resolve().parents[2] / "process" / "gatehouse-process.export.json"
NOISE = {"url", "_links"}


def clean(value):
    if isinstance(value, dict):
        return {k: clean(v) for k, v in value.items() if k not in NOISE}
    if isinstance(value, list):
        return [clean(v) for v in value]
    return value


def export(ado, process_name):
    process = find_process(ado, process_name)
    base = f"/_apis/work/processes/{process['typeId']}"
    types = {}
    for wit in sorted(ado.get(f"{base}/workItemTypes")["value"], key=lambda w: w["referenceName"]):
        ref = wit["referenceName"]
        if wit.get("customization") == "system":
            types[ref] = {"name": wit["name"], "customization": "system"}
            continue
        path = f"{base}/workItemTypes/{ref}"
        fields = [f for f in ado.get(f"{path}/fields")["value"] if f.get("customization") != "system"]
        states = ado.get(f"{path}/states")["value"]
        types[ref] = {
            "summary": wit,
            "fields": sorted(fields, key=lambda f: f["referenceName"]),
            "states": sorted(states, key=lambda s: (s.get("order", 0), s["name"])),
            "rules": sorted(ado.get(f"{path}/rules")["value"], key=lambda r: r.get("name", "")),
            "layout": ado.get(f"{path}/layout"),
        }
    lists = []
    for item in sorted(ado.get("/_apis/work/processes/lists")["value"], key=lambda x: x["name"]):
        lists.append(ado.get(f"/_apis/work/processes/lists/{item['id']}"))
    behaviors = sorted(ado.get(f"{base}/behaviors")["value"], key=lambda b: b["referenceName"])
    return clean({"process": process, "workItemTypes": types, "pickLists": lists, "behaviors": behaviors})


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--org", default="cloudagile-inc")
    parser.add_argument("--process", default="Gatehouse")
    parser.add_argument("--out", type=Path, default=OUT)
    parser.add_argument("--base-url", help=argparse.SUPPRESS)  # local tests only
    args = parser.parse_args(argv)

    ado = Ado(org=args.org, base_url=args.base_url, authenticate=not args.base_url)
    data = export(ado, args.process)
    args.out.parent.mkdir(parents=True, exist_ok=True)
    args.out.write_text(json.dumps(data, indent=2, sort_keys=True, ensure_ascii=False) + "\n", encoding="utf-8")
    custom = [k for k, v in data["workItemTypes"].items() if "summary" in v]
    print(f"Wrote {args.out} ({len(custom)} changed type(s): {', '.join(custom)})")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())

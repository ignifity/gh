"""Holds a JSON value against a schema of the published interfaces (interfaces/openapi.json and
interfaces/events/gatehouse-event.schema.json).

The read workflow uses it on every record it reads from the live door, so each read also says
whether the record is what the published interface says it is (essential outcomes 2A and 2C).
The tests use it on the files themselves.

It reads only the words of JSON Schema those two files use: type, properties, required,
additionalProperties, items, enum, const, pattern, minimum, minLength, maxLength, anyOf, oneOf
and a $ref inside the same file. The words that only describe (description, title, format,
default, summary, $schema, $id) are passed over. Any other word stops the check with an error,
so a schema can never say more than this check holds.

It needs nothing but Python: the pipeline installs no package for it. The files are also held
against the standard validators (tests/process/test_interfaces.py), which CI installs.
"""
import json
import re
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
OPENAPI = ROOT / "interfaces" / "openapi.json"
EVENT = ROOT / "interfaces" / "events" / "gatehouse-event.schema.json"

DESCRIBES_ONLY = {"description", "title", "format", "default", "summary", "$schema", "$id"}
CHECKED = {
    "type", "properties", "required", "additionalProperties", "items", "enum", "const", "pattern",
    "minimum", "minLength", "maxLength", "minItems", "maxItems", "anyOf", "oneOf", "$ref",
}
KINDS = {
    "string": lambda value: isinstance(value, str),
    "integer": lambda value: isinstance(value, int) and not isinstance(value, bool),
    "number": lambda value: isinstance(value, (int, float)) and not isinstance(value, bool),
    "boolean": lambda value: isinstance(value, bool),
    "object": lambda value: isinstance(value, dict),
    "array": lambda value: isinstance(value, list),
    "null": lambda value: value is None,
}


def load(path):
    return json.loads(Path(path).read_text(encoding="utf-8"))


def resolve(reference, document):
    """The part of the document a $ref names. Only a reference inside the same file is followed."""
    if not reference.startswith("#/"):
        raise ValueError(f"the reference {reference} leaves the file, and this check follows none that does")
    found = document
    for step in reference[2:].split("/"):
        step = step.replace("~1", "/").replace("~0", "~")
        if not isinstance(found, dict) or step not in found:
            raise ValueError(f"the reference {reference} names nothing in the file")
        found = found[step]
    return found


def kind_of(value):
    for name in ("null", "boolean", "integer", "number", "string", "array", "object"):
        if KINDS[name](value):
            return name
    return type(value).__name__


def whole(pattern):
    """The pattern with its end held to the end of the text: in Python a $ also stands before
    a last line break, and a schema does not mean that."""
    return pattern[:-1] + r"\Z" if pattern.endswith("$") and not pattern.endswith(r"\$") else pattern


def problems(value, schema, document, path="$"):
    """What in the value differs from the schema, as lines 'where: what'. Empty when nothing does."""
    if not isinstance(schema, dict):
        raise ValueError(f"the schema at {path} is not an object")
    unknown = sorted(set(schema) - CHECKED - DESCRIBES_ONLY)
    if unknown:
        raise ValueError(f"the schema at {path} uses word(s) this check does not read: {', '.join(unknown)}")

    found = []
    if "$ref" in schema:
        found += problems(value, resolve(schema["$ref"], document), document, path)

    if "type" in schema:
        kinds = schema["type"] if isinstance(schema["type"], list) else [schema["type"]]
        if not any(KINDS[kind](value) for kind in kinds):
            return found + [f"{path}: is {kind_of(value)}, and the interface says {' or '.join(kinds)}"]

    if "const" in schema and value != schema["const"]:
        found.append(f"{path}: is {json.dumps(value)}, and the interface says {json.dumps(schema['const'])}")
    if "enum" in schema and value not in schema["enum"]:
        found.append(f"{path}: {json.dumps(value)} is not one of {', '.join(json.dumps(item) for item in schema['enum'])}")

    if isinstance(value, str):
        if "pattern" in schema and not re.search(whole(schema["pattern"]), value):
            found.append(f"{path}: {json.dumps(value)} does not match {schema['pattern']}")
        if "minLength" in schema and len(value) < schema["minLength"]:
            found.append(f"{path}: is shorter than {schema['minLength']} character(s)")
        if "maxLength" in schema and len(value) > schema["maxLength"]:
            found.append(f"{path}: is longer than {schema['maxLength']} character(s)")

    if KINDS["number"](value) and "minimum" in schema and value < schema["minimum"]:
        found.append(f"{path}: {value} is under {schema['minimum']}")

    if isinstance(value, dict):
        named = schema.get("properties", {})
        for name in schema.get("required", []):
            if name not in value:
                found.append(f"{path}: has no \"{name}\"")
        for name, part in value.items():
            if name in named:
                found += problems(part, named[name], document, f"{path}.{name}")
            elif schema.get("additionalProperties") is False:
                found.append(f"{path}: holds \"{name}\", which the interface does not name")
            elif isinstance(schema.get("additionalProperties"), dict):
                found += problems(part, schema["additionalProperties"], document, f"{path}.{name}")

    if isinstance(value, list):
        if "minItems" in schema and len(value) < schema["minItems"]:
            found.append(f"{path}: has fewer than {schema['minItems']} item(s)")
        if "maxItems" in schema and len(value) > schema["maxItems"]:
            found.append(f"{path}: has more than {schema['maxItems']} item(s)")
        for number, item in enumerate(value if "items" in schema else []):
            found += problems(item, schema["items"], document, f"{path}[{number}]")

    if "anyOf" in schema:
        tries = [problems(value, choice, document, path) for choice in schema["anyOf"]]
        if all(tries):
            # "This, or null" is how the files say a part may be null. A value that is not null
            # is then held against the one form it could be, so the lines say where it differs.
            real = [found_in for choice, found_in in zip(schema["anyOf"], tries) if choice != {"type": "null"}]
            if len(real) == 1:
                found += real[0]
            else:
                found.append(f"{path}: fits none of the {len(tries)} forms the interface allows (the first: {tries[0][0]})")
    if "oneOf" in schema:
        fits = sum(1 for choice in schema["oneOf"] if not problems(value, choice, document, path))
        if fits != 1:
            found.append(f"{path}: fits {fits} of the {len(schema['oneOf'])} forms the interface allows, and must fit exactly one")

    return found


def component(name, document=None):
    """One named schema of the OpenAPI file, with the file it belongs to."""
    document = load(OPENAPI) if document is None else document
    return document["components"]["schemas"][name], document


def record_problems(record, document=None):
    """What in a run record differs from RunRecord in interfaces/openapi.json."""
    schema, document = component("RunRecord", document)
    return problems(record, schema, document)


def event_problems(event, schema=None):
    """What in an event differs from interfaces/events/gatehouse-event.schema.json."""
    schema = load(EVENT) if schema is None else schema
    return problems(event, schema, schema)

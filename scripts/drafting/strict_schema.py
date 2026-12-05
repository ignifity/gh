"""Strict schema: what the service would refuse in a schema for strict structured outputs, and
where a value is not what such a schema says. Standard library only.

Used by the checks of a draft registration of the intake (Microsoft Learn, "Structured
outputs", read 26 November 2026; archive/forebay/gate-1-build.md, section 7, names the pages).
The hub holds a value against a schema by the same rules in C# (StrictSchema.cs).
"""

# The keywords a strict schema may not use (Microsoft Learn, "Structured outputs", the table
# "Unsupported type-specific keywords", read 26 November 2026). The page writes "minlength":
# both spellings are refused here.
UNSUPPORTED_KEYWORDS = (
    "minLength", "minlength", "maxLength", "pattern", "format",
    "minimum", "maximum", "multipleOf",
    "patternProperties", "unevaluatedProperties", "propertyNames", "minProperties", "maxProperties",
    "unevaluatedItems", "contains", "minContains", "maxContains", "minItems", "maxItems", "uniqueItems",
)

# The keywords this schema may use. Narrower than the page allows: a keyword nobody has read
# about is refused until somebody has.
KNOWN_KEYWORDS = ("type", "properties", "required", "additionalProperties", "items", "enum", "anyOf", "$ref", "$defs", "description")

MAX_OBJECT_PROPERTIES = 100
MAX_NESTING = 5


def _resolve(node, root):
    """The node a "$ref" names, for references of the form "#/$defs/<name>"."""
    reference = node.get("$ref") if isinstance(node, dict) else None
    if reference is None:
        return node
    prefix = "#/$defs/"
    name = reference[len(prefix):] if isinstance(reference, str) and reference.startswith(prefix) else None
    definitions = root.get("$defs") if isinstance(root, dict) else None
    target = definitions.get(name) if name and isinstance(definitions, dict) else None
    if not isinstance(target, dict):
        raise ValueError(f"the reference {reference!r} names nothing in $defs")
    return target


def schema_limits(schema):
    """What in a schema the service would refuse as a strict schema, as a list of sentences.

    Empty when the schema is inside the documented limits. The count of properties and the
    depth are taken the careful way: a definition counts each time it is used, and a list
    counts as a level. A definition is read once for what it says, under its own name, and
    once more at each place that uses it, for the count and the depth."""
    found = []
    total = [0]
    deepest = [0]

    def walk(node, path, depth, open_refs, says, counts):
        def tell(sentence):
            if says:
                found.append(f"{path}: {sentence}")

        if not isinstance(node, dict):
            tell("a schema is an object")
            return
        for keyword in node:
            if keyword in UNSUPPORTED_KEYWORDS:
                tell(f"{keyword} is not supported in a strict schema")
            elif keyword not in KNOWN_KEYWORDS:
                tell(f"{keyword} is a keyword this check does not know")
        if "$ref" in node:
            reference = node["$ref"]
            if reference in open_refs:
                found.append(f"{path}: a schema that names itself is not read by this check")
                return
            try:
                target = _resolve(node, schema)
            except ValueError as problem:
                tell(str(problem))
                return
            walk(target, path, depth, open_refs + (reference,), False, counts)
            return
        if "anyOf" in node:
            options = node["anyOf"] if isinstance(node["anyOf"], list) else []
            for number, option in enumerate(options):
                walk(option, f"{path}.anyOf[{number}]", depth, open_refs, says, counts)
            return
        kind = node.get("type")
        if kind == "object":
            if counts:
                deepest[0] = max(deepest[0], depth)
            properties = node.get("properties")
            if not isinstance(properties, dict):
                tell("an object names its properties")
                return
            if node.get("additionalProperties") is not False:
                tell("an object says additionalProperties false")
            required = node.get("required")
            names = required if isinstance(required, list) and all(isinstance(name, str) for name in required) else None
            if names is None or sorted(names) != sorted(properties):
                tell("every property of an object is required")
            if counts:
                total[0] += len(properties)
            for name, child in properties.items():
                walk(child, f"{path}.{name}", depth + 1, open_refs, says, counts)
        elif kind == "array":
            if counts:
                deepest[0] = max(deepest[0], depth)
            if "items" not in node:
                tell("a list says what its items are")
                return
            walk(node["items"], f"{path}[]", depth + 1, open_refs, says, counts)
        elif kind not in ("string", "number", "integer", "boolean", "null"):
            tell(f"the type {kind!r} is not one this check knows")

    if not isinstance(schema, dict) or schema.get("type") != "object" or "anyOf" in schema:
        found.append("$: the root of a strict schema is an object, and not anyOf")
    walk(schema, "$", 1, (), True, True)
    definitions = schema.get("$defs", {}) if isinstance(schema, dict) else {}
    if not isinstance(definitions, dict):
        found.append("$defs: the definitions are an object")
        definitions = {}
    for name, definition in definitions.items():
        walk(definition, f"$defs.{name}", 1, (), True, False)
    if total[0] > MAX_OBJECT_PROPERTIES:
        found.append(f"$: {total[0]} object properties, and a strict schema takes {MAX_OBJECT_PROPERTIES}")
    if deepest[0] > MAX_NESTING:
        found.append(f"$: {deepest[0]} levels of nesting, and a strict schema takes {MAX_NESTING}")
    return found


def schema_problems(value, schema, root=None, path="$"):
    """Where a value is not what the schema says, as a list of (path, sentence).

    It reads the part of JSON Schema that a strict schema can use, and nothing more."""
    root = schema if root is None else root
    schema = _resolve(schema, root)
    if "anyOf" in schema:
        if any(not schema_problems(value, option, root, path) for option in schema["anyOf"]):
            return []
        return [(path, "is none of the forms the schema allows")]
    kind = schema.get("type")
    if kind == "object":
        if not isinstance(value, dict):
            return [(path, "is not an object")]
        found = []
        properties = schema.get("properties", {})
        for name in schema.get("required", []):
            if name not in value:
                found.append((path, f"lacks the field {name}"))
        for name in value:
            if name not in properties:
                found.append((path, f"holds the field {name}, which the schema does not have"))
        for name, child in properties.items():
            if name in value:
                found.extend(schema_problems(value[name], child, root, f"{path}.{name}"))
        return found
    if kind == "array":
        if not isinstance(value, list):
            return [(path, "is not a list")]
        found = []
        for number, element in enumerate(value):
            found.extend(schema_problems(element, schema["items"], root, f"{path}[{number}]"))
        return found
    if kind == "string":
        if not isinstance(value, str):
            return [(path, "is not text")]
        if "enum" in schema and value not in schema["enum"]:
            return [(path, f"is {value!r}, and the schema allows {', '.join(schema['enum'])}")]
        return []
    if kind == "boolean":
        return [] if isinstance(value, bool) else [(path, "is not true or false")]
    if kind in ("integer", "number"):
        is_number = isinstance(value, (int, float)) and not isinstance(value, bool)
        if not is_number or (kind == "integer" and not isinstance(value, int)):
            return [(path, f"is not a {kind}")]
        return []
    if kind == "null":
        return [] if value is None else [(path, "is not null")]
    raise ValueError(f"{path}: the schema has a type this check does not read: {kind!r}")

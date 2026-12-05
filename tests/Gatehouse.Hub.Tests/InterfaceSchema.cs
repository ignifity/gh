using System.Text.Json;
using System.Text.RegularExpressions;

namespace Gatehouse.Hub.Tests;

/// <summary>
/// Holds a JSON value against a schema of the published interfaces (interfaces/openapi.json and
/// interfaces/events/gatehouse-event.schema.json), for the tests that keep those files true to
/// the code. It reads the same words of JSON Schema as ops/interface_check.py, the check the
/// pipeline uses on live records, and stops on any other word, so a schema can never say more
/// than the tests hold. The files themselves are held against the standard validators by
/// tests/process/test_interfaces.py.
/// </summary>
public static class InterfaceSchema
{
    private static readonly HashSet<string> DescribesOnly =
        ["description", "title", "format", "default", "summary", "$schema", "$id"];

    private static readonly HashSet<string> Checked =
    [
        "type", "properties", "required", "additionalProperties", "items", "enum", "const", "pattern",
        "minimum", "minLength", "maxLength", "minItems", "maxItems", "anyOf", "oneOf", "$ref",
    ];

    /// <summary>interfaces/openapi.json.</summary>
    public static JsonElement OpenApi { get; } = Load("interfaces", "openapi.json");

    /// <summary>interfaces/events/gatehouse-event.schema.json.</summary>
    public static JsonElement Event { get; } = Load("interfaces", "events", "gatehouse-event.schema.json");

    /// <summary>One named schema of the OpenAPI file.</summary>
    public static JsonElement Named(string name) =>
        OpenApi.GetProperty("components").GetProperty("schemas").GetProperty(name);

    /// <summary>What in a value differs from a named schema of the OpenAPI file.</summary>
    public static IReadOnlyList<string> Against(string name, string json) => Problems(Parse(json), Named(name), OpenApi);

    /// <summary>What in an event differs from the event schema.</summary>
    public static IReadOnlyList<string> AgainstEvent(string json) => Problems(Parse(json), Event, Event);

    /// <summary>What in a run record, written the way the store writes it (every name as it is
    /// spelled, a null where there is none), differs from RunRecord.</summary>
    public static IReadOnlyList<string> AgainstRecord(RunRecord record) => Against("RunRecord", JsonSerializer.Serialize(record));

    public static JsonElement Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }

    public static List<string> Problems(JsonElement value, JsonElement schema, JsonElement document, string path = "$")
    {
        if (schema.ValueKind != JsonValueKind.Object)
        {
            throw new InvalidOperationException($"The schema at {path} is not an object.");
        }

        var unknown = schema.EnumerateObject().Select(word => word.Name)
            .Where(word => !Checked.Contains(word) && !DescribesOnly.Contains(word)).ToArray();
        if (unknown.Length > 0)
        {
            throw new InvalidOperationException($"The schema at {path} uses word(s) this check does not read: {string.Join(", ", unknown)}.");
        }

        var found = new List<string>();
        if (schema.TryGetProperty("$ref", out var reference))
        {
            found.AddRange(Problems(value, Resolve(reference.GetString()!, document), document, path));
        }

        if (schema.TryGetProperty("type", out var type))
        {
            var kinds = type.ValueKind == JsonValueKind.Array
                ? type.EnumerateArray().Select(kind => kind.GetString()!).ToArray()
                : [type.GetString()!];
            if (!kinds.Any(kind => Is(value, kind)))
            {
                found.Add($"{path}: is {KindOf(value)}, and the interface says {string.Join(" or ", kinds)}");
                return found;
            }
        }

        if (schema.TryGetProperty("const", out var only) && !Same(value, only))
        {
            found.Add($"{path}: is {value.GetRawText()}, and the interface says {only.GetRawText()}");
        }

        if (schema.TryGetProperty("enum", out var words) && !words.EnumerateArray().Any(word => Same(value, word)))
        {
            found.Add($"{path}: {value.GetRawText()} is not one of {string.Join(", ", words.EnumerateArray().Select(word => word.GetRawText()))}");
        }

        if (value.ValueKind == JsonValueKind.String)
        {
            var text = value.GetString()!;
            if (schema.TryGetProperty("pattern", out var pattern) && !Regex.IsMatch(text, Whole(pattern.GetString()!), RegexOptions.CultureInvariant))
            {
                found.Add($"{path}: {value.GetRawText()} does not match {pattern.GetString()}");
            }

            if (schema.TryGetProperty("minLength", out var least) && text.Length < least.GetInt32())
            {
                found.Add($"{path}: is shorter than {least.GetInt32()} character(s)");
            }

            if (schema.TryGetProperty("maxLength", out var most) && text.Length > most.GetInt32())
            {
                found.Add($"{path}: is longer than {most.GetInt32()} character(s)");
            }
        }

        if (value.ValueKind == JsonValueKind.Number && schema.TryGetProperty("minimum", out var minimum)
            && value.GetDouble() < minimum.GetDouble())
        {
            found.Add($"{path}: {value.GetRawText()} is under {minimum.GetRawText()}");
        }

        if (value.ValueKind == JsonValueKind.Object)
        {
            var named = schema.TryGetProperty("properties", out var properties) ? properties : default;
            if (schema.TryGetProperty("required", out var required))
            {
                foreach (var name in required.EnumerateArray().Select(name => name.GetString()!))
                {
                    if (!value.TryGetProperty(name, out _))
                    {
                        found.Add($"{path}: has no \"{name}\"");
                    }
                }
            }

            var more = schema.TryGetProperty("additionalProperties", out var additional) ? additional : default;
            foreach (var part in value.EnumerateObject())
            {
                if (named.ValueKind == JsonValueKind.Object && named.TryGetProperty(part.Name, out var partSchema))
                {
                    found.AddRange(Problems(part.Value, partSchema, document, $"{path}.{part.Name}"));
                }
                else if (more.ValueKind == JsonValueKind.False)
                {
                    found.Add($"{path}: holds \"{part.Name}\", which the interface does not name");
                }
                else if (more.ValueKind == JsonValueKind.Object)
                {
                    found.AddRange(Problems(part.Value, more, document, $"{path}.{part.Name}"));
                }
            }
        }

        if (value.ValueKind == JsonValueKind.Array)
        {
            if (schema.TryGetProperty("minItems", out var fewest) && value.GetArrayLength() < fewest.GetInt32())
            {
                found.Add($"{path}: has fewer than {fewest.GetInt32()} item(s)");
            }

            if (schema.TryGetProperty("maxItems", out var longest) && value.GetArrayLength() > longest.GetInt32())
            {
                found.Add($"{path}: has more than {longest.GetInt32()} item(s)");
            }

            if (schema.TryGetProperty("items", out var items))
            {
                var number = 0;
                foreach (var item in value.EnumerateArray())
                {
                    found.AddRange(Problems(item, items, document, $"{path}[{number++}]"));
                }
            }
        }

        if (schema.TryGetProperty("anyOf", out var anyOf))
        {
            var choices = anyOf.EnumerateArray().ToArray();
            var tries = choices.Select(choice => Problems(value, choice, document, path)).ToArray();
            if (tries.All(tried => tried.Count > 0))
            {
                // "This, or null" is how the files say a part may be null. A value that is not
                // null is held against the one form it could be, so the lines say where it differs.
                var real = choices.Zip(tries).Where(pair => !IsNullOnly(pair.First)).Select(pair => pair.Second).ToArray();
                if (real.Length == 1)
                {
                    found.AddRange(real[0]);
                }
                else
                {
                    found.Add($"{path}: fits none of the {tries.Length} forms the interface allows (the first: {tries[0][0]})");
                }
            }
        }

        if (schema.TryGetProperty("oneOf", out var oneOf))
        {
            var choices = oneOf.EnumerateArray().ToArray();
            var fits = choices.Count(choice => Problems(value, choice, document, path).Count == 0);
            if (fits != 1)
            {
                found.Add($"{path}: fits {fits} of the {choices.Length} forms the interface allows, and must fit exactly one");
            }
        }

        return found;
    }

    /// <summary>The part of the document a $ref names. Only a reference inside the same file is followed.</summary>
    public static JsonElement Resolve(string reference, JsonElement document)
    {
        if (!reference.StartsWith("#/", StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"The reference {reference} leaves the file.");
        }

        var found = document;
        foreach (var step in reference[2..].Split('/'))
        {
            if (found.ValueKind != JsonValueKind.Object || !found.TryGetProperty(step.Replace("~1", "/").Replace("~0", "~"), out found))
            {
                throw new InvalidOperationException($"The reference {reference} names nothing in the file.");
            }
        }

        return found;
    }

    private static JsonElement Load(params string[] parts) =>
        Parse(File.ReadAllText(Path.Combine([RepoFiles.Root, .. parts])));

    private static bool IsNullOnly(JsonElement schema) =>
        schema.EnumerateObject().Count() == 1 && schema.TryGetProperty("type", out var type)
        && type.ValueKind == JsonValueKind.String && type.GetString() == "null";

    private static bool Is(JsonElement value, string kind) => kind switch
    {
        "string" => value.ValueKind == JsonValueKind.String,
        "integer" => value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out _),
        "number" => value.ValueKind == JsonValueKind.Number,
        "boolean" => value.ValueKind is JsonValueKind.True or JsonValueKind.False,
        "object" => value.ValueKind == JsonValueKind.Object,
        "array" => value.ValueKind == JsonValueKind.Array,
        "null" => value.ValueKind == JsonValueKind.Null,
        _ => throw new InvalidOperationException($"The schema names a kind this check does not know: {kind}."),
    };

    private static string KindOf(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => "string",
        JsonValueKind.Number => value.TryGetInt64(out _) ? "integer" : "number",
        JsonValueKind.True or JsonValueKind.False => "boolean",
        JsonValueKind.Object => "object",
        JsonValueKind.Array => "array",
        _ => "null",
    };

    private static bool Same(JsonElement left, JsonElement right) =>
        left.ValueKind == right.ValueKind
        && (left.ValueKind == JsonValueKind.String ? left.GetString() == right.GetString() : left.GetRawText() == right.GetRawText());

    /// <summary>The pattern with its end held to the end of the text: in .NET a $ also stands
    /// before a last line break, and a schema does not mean that.</summary>
    private static string Whole(string pattern) =>
        pattern.EndsWith('$') && !pattern.EndsWith("\\$", StringComparison.Ordinal) ? pattern[..^1] + "\\z" : pattern;
}

using System.Globalization;
using System.Text.Json;

namespace Gatehouse.Core.Drafting;

/// <summary>
/// Holds a JSON value against a schema, for the part of JSON Schema that a strict structured
/// output can use: objects whose every field is named, lists, text with or without a list of
/// allowed words, numbers, true or false, null, a choice of forms, and a reference to a
/// definition of the same file. The service holds an answer to the schema itself. This check is
/// for a draft that comes from anywhere else, and so that the hub and the script that grades
/// (scripts/drafting/strict_schema.py) read one file and give one answer.
/// </summary>
public static class StrictSchema
{
    private const string DefinitionsPrefix = "#/$defs/";

    /// <summary>Where a value is not what the schema says: the path, and one sentence. Empty
    /// when the value is in the schema.</summary>
    public static IReadOnlyList<(string Path, string Sentence)> Problems(JsonElement value, JsonElement schema)
    {
        var found = new List<(string, string)>();
        Collect(value, schema, schema, "$", found);
        return found;
    }

    private static void Collect(JsonElement value, JsonElement schema, JsonElement root, string path, List<(string, string)> found)
    {
        schema = Resolve(schema, root);
        if (schema.TryGetProperty("anyOf", out var options))
        {
            foreach (var option in options.EnumerateArray())
            {
                var inner = new List<(string, string)>();
                Collect(value, option, root, path, inner);
                if (inner.Count == 0)
                {
                    return;
                }
            }

            found.Add((path, "is none of the forms the schema allows"));
            return;
        }

        var kind = schema.TryGetProperty("type", out var type) && type.ValueKind == JsonValueKind.String ? type.GetString() : null;
        switch (kind)
        {
            case "object":
                CollectObject(value, schema, root, path, found);
                return;
            case "array":
                if (value.ValueKind != JsonValueKind.Array)
                {
                    found.Add((path, "is not a list"));
                    return;
                }

                var index = 0;
                foreach (var element in value.EnumerateArray())
                {
                    Collect(element, schema.GetProperty("items"), root, $"{path}[{index.ToString(CultureInfo.InvariantCulture)}]", found);
                    index++;
                }

                return;
            case "string":
                if (value.ValueKind != JsonValueKind.String)
                {
                    found.Add((path, "is not text"));
                }
                else if (schema.TryGetProperty("enum", out var allowed))
                {
                    var words = allowed.EnumerateArray().Select(word => word.GetString()).ToList();
                    if (!words.Contains(value.GetString(), StringComparer.Ordinal))
                    {
                        found.Add((path, $"is \"{value.GetString()}\", and the schema allows {string.Join(", ", words)}"));
                    }
                }

                return;
            case "boolean":
                if (value.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                {
                    found.Add((path, "is not true or false"));
                }

                return;
            case "integer":
            case "number":
                if (value.ValueKind != JsonValueKind.Number || (kind == "integer" && !value.TryGetInt64(out _)))
                {
                    found.Add((path, $"is not a {kind}"));
                }

                return;
            case "null":
                if (value.ValueKind != JsonValueKind.Null)
                {
                    found.Add((path, "is not null"));
                }

                return;
            default:
                throw new InvalidOperationException($"{path}: the schema has a type this check does not read.");
        }
    }

    private static void CollectObject(JsonElement value, JsonElement schema, JsonElement root, string path, List<(string, string)> found)
    {
        if (value.ValueKind != JsonValueKind.Object)
        {
            found.Add((path, "is not an object"));
            return;
        }

        var properties = schema.TryGetProperty("properties", out var named) ? named : default;
        var known = properties.ValueKind == JsonValueKind.Object
            ? properties.EnumerateObject().Select(property => property.Name).ToHashSet(StringComparer.Ordinal)
            : [];
        // A name written twice is one field, and its last value is the one that is read.
        var given = value.EnumerateObject().Select(property => property.Name).Distinct(StringComparer.Ordinal).ToList();
        if (schema.TryGetProperty("required", out var required))
        {
            foreach (var name in required.EnumerateArray().Select(name => name.GetString()!))
            {
                if (!given.Contains(name, StringComparer.Ordinal))
                {
                    found.Add((path, $"lacks the field {name}"));
                }
            }
        }

        foreach (var name in given.Where(name => !known.Contains(name)))
        {
            found.Add((path, $"holds the field {name}, which the schema does not have"));
        }

        if (properties.ValueKind != JsonValueKind.Object)
        {
            return;
        }

        foreach (var property in properties.EnumerateObject())
        {
            if (value.TryGetProperty(property.Name, out var child))
            {
                Collect(child, property.Value, root, $"{path}.{property.Name}", found);
            }
        }
    }

    private static JsonElement Resolve(JsonElement schema, JsonElement root)
    {
        if (schema.ValueKind != JsonValueKind.Object || !schema.TryGetProperty("$ref", out var reference))
        {
            return schema;
        }

        var name = reference.GetString() ?? string.Empty;
        if (name.StartsWith(DefinitionsPrefix, StringComparison.Ordinal)
            && root.TryGetProperty("$defs", out var definitions)
            && definitions.ValueKind == JsonValueKind.Object
            && definitions.TryGetProperty(name[DefinitionsPrefix.Length..], out var target)
            && target.ValueKind == JsonValueKind.Object)
        {
            return target;
        }

        throw new InvalidOperationException($"The reference \"{name}\" names nothing in $defs.");
    }
}

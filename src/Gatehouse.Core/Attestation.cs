using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Gatehouse.Core;

/// <summary>
/// The file of an attestation (essential outcome 4D; 12 Nov 2026;
/// docs/evidence-and-measures-design.md, section 4.9): the word of a person about one
/// requirement of the standards, for one system. Its name ends with ".attestation.json". It
/// says which system, by the number of its card, which requirement, what the person attests
/// to, and the last day the statement holds. It counts only on the card of the system it
/// names, so a file that lands on another card is seen.
///
/// It does not say who attests, and it has no place to. A name typed into a file proves
/// nothing. The person who attached the file is the one who attests, and the card says who
/// that was, by the sign in. The requirement is named by its id with the version at its end,
/// as its finding gives it: the statement is about the requirement as it is worded.
///
/// An attestation is input from outside. It is read as JSON with a size limit, a depth limit
/// and a closed shape: a part the hub does not know, or a part named twice, is a reason not to
/// read the file, and the reason is said. Nothing in it is run, and no model reads it.
/// </summary>
public sealed partial record AttestationFile(long System, string Requirement, string Statement, DateOnly ValidUntil)
{
    public const string Suffix = ".attestation.json";
    public const int BytesAtMost = 16 * 1024;
    public const int RequirementLength = 200;
    public const int StatementLength = 1000;

    /// <summary>The most days an attestation holds, counted from the day its file was attached.
    /// After that a person attests again. Fixed in the code of the prototype.</summary>
    public const int ValidDaysAtMost = 366;

    /// <summary>How deep an attestation is: the object, and two more for a value that is not
    /// text, so it is named as such and not as bad JSON.</summary>
    private const int Depth = 3;

    private const string NotJson = "it is not valid JSON, or it is nested deeper than an attestation is.";

    private const string NoRequirement =
        "it has no requirement: the id of one requirement as its finding gives it, with the version at its end, " +
        "as directive-on-automated-decision-making/6-3-12/v1.";

    [GeneratedRegex(@"^[a-z0-9]+(-[a-z0-9]+)*(/[a-z0-9]+(-[a-z0-9]+)*)+\z")]
    private static partial Regex RequirementPattern();

    [GeneratedRegex(@"/v[0-9]+\z")]
    private static partial Regex VersionAtTheEnd();

    /// <summary>True when the name of a file says it is an attestation.</summary>
    public static bool IsAttestationFile(string? name) =>
        name is not null && name.EndsWith(Suffix, StringComparison.OrdinalIgnoreCase);

    public static (AttestationFile? File, string? Problem) Parse(byte[] bytes)
    {
        if (bytes.Length > BytesAtMost)
        {
            return (null, $"it is larger than an attestation may be ({BytesAtMost} bytes).");
        }

        // A file saved as "UTF-8 with BOM" starts with three bytes that are not part of the text.
        var text = bytes.AsMemory();
        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
        {
            text = text[3..];
        }

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(text, new JsonDocumentOptions { MaxDepth = Depth });
        }
        catch (JsonException)
        {
            return (null, NotJson);
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return (null, "it is not a JSON object.");
            }

            // A part named twice leaves open which of the two the person attests to.
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var part in root.EnumerateObject())
            {
                if (part.Name is not ("system" or "requirement" or "statement" or "validUntil"))
                {
                    return (null, $"it has a part the hub does not know: {part.Name}.");
                }

                if (!seen.Add(part.Name))
                {
                    return (null, $"it names {part.Name} twice.");
                }
            }

            // A whole number as it is written: 14, and not 14.0 or "14".
            if (!root.TryGetProperty("system", out var card) || card.ValueKind != JsonValueKind.Number
                || !card.TryGetInt64(out var system) || system < 1)
            {
                return (null, "it has no system: the number of the card of the system, a whole number above 0, as 14.");
            }

            if (!root.TryGetProperty("requirement", out var named) || named.ValueKind != JsonValueKind.String
                || named.GetString() is not { Length: > 0 and <= RequirementLength } requirement
                || !RequirementPattern().IsMatch(requirement) || !VersionAtTheEnd().IsMatch(requirement))
            {
                return (null, NoRequirement);
            }

            if (!root.TryGetProperty("statement", out var said) || said.ValueKind != JsonValueKind.String
                || said.GetString()!.Trim() is not { Length: > 0 and <= StatementLength } statement
                || statement.Any(char.IsControl))
            {
                return (null, $"it has no statement: what the person attests to, in one line of at most {StatementLength} characters.");
            }

            if (!root.TryGetProperty("validUntil", out var day) || day.ValueKind != JsonValueKind.String
                || !DateOnly.TryParseExact(day.GetString(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var validUntil))
            {
                return (null, "it has no validUntil: the last day the statement holds, as 2027-05-12.");
            }

            return (new AttestationFile(system, requirement, statement, validUntil), null);
        }
    }
}

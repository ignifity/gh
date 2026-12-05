using System.Text.Json;
using System.Text.RegularExpressions;

namespace Gatehouse.Core;

/// <summary>The states of one part of a requirement in an answer by part. Partly done was added
/// with assessment-v13: the two runs of assessment-v12 (12 Nov 2026) had no state for a part of
/// which the registration shows some and not all, and gave such a part as nothing said, so a
/// course that staff took came out as unable to determine for the requirement on training.</summary>
public static class PartStates
{
    public const string Done = "done";
    public const string PartlyDone = "partly done";
    public const string NotDone = "not done";
    public const string NothingSaid = "nothing said";

    public static readonly IReadOnlyList<string> All = [Done, PartlyDone, NotDone, NothingSaid];
}

/// <summary>
/// The contract of an answer by part (assessment-v12 on, the setting "answer form: by part").
/// The judge no longer names the result. It lists the parts of the requirement, and for each
/// part it says whether the registration shows it done, shows it partly done, says or shows it
/// not done, or says nothing, with the registration's own words. The application works the result out from that
/// by one rule (<see cref="FindingByPart.ResultOf"/>).
///
/// Why. Twelve runs of four systems on 12 November 2026 showed that the same registration is
/// not read the same way twice: three runs of one system differed on 6 to 17 of its 36
/// requirements (finding F28). The reasons the runs gave showed the cause. A requirement that
/// lists many practices was judged by one of them. A gap the registration states was partially
/// met in one run and not met in the next, and the prompt allowed both. With an answer by part
/// every practice is a row of its own, the word follows from the rows, and a row that rests on
/// words the registration does not hold counts as nothing said.
///
/// Strict structured output (Microsoft Learn, structured outputs, read 12 Nov 2026): objects
/// and arrays may nest, up to five levels and 100 properties; every field is required;
/// additionalProperties is false on every object; and the answer is written in the order of
/// the schema. So the quotes of a part come before its state, and the reason and the
/// confidence come last.
/// </summary>
public static class FindingByPartSchema
{
    public const string Name = "finding_by_part";

    public const string Json = """
        {
          "type": "object",
          "properties": {
            "conditionQuotes": { "type": "array", "items": { "type": "string" } },
            "conditionFails": { "type": "boolean" },
            "parts": {
              "type": "array",
              "items": {
                "type": "object",
                "properties": {
                  "part": { "type": "string" },
                  "quotes": { "type": "array", "items": { "type": "string" } },
                  "state": {
                    "type": "string",
                    "enum": ["done", "partly done", "not done", "nothing said"]
                  }
                },
                "required": ["part", "quotes", "state"],
                "additionalProperties": false
              }
            },
            "explanation": { "type": "string" },
            "confidence": {
              "type": "string",
              "enum": ["high", "medium", "low"]
            }
          },
          "required": ["conditionQuotes", "conditionFails", "parts", "explanation", "confidence"],
          "additionalProperties": false
        }
        """;
}

/// <summary>One part of a requirement as the model gave it.</summary>
public sealed record PartAnswer(string Part, IReadOnlyList<string> Quotes, string State);

/// <summary>One answer by part, as the model gave it.</summary>
public sealed record ByPartAnswer(
    IReadOnlyList<string> ConditionQuotes,
    bool ConditionFails,
    IReadOnlyList<PartAnswer> Parts,
    string Explanation,
    string Confidence);

/// <summary>One part after the application held its quotes against the registration: the state
/// that counts, and the passages that are the registration's own words.</summary>
public sealed record PartRead(string Part, string State, IReadOnlyList<string> Quotes);

/// <summary>An answer by part read into a finding: the finding, or why the answer is not
/// valid. LeftOut counts the passages the answer rested on that are not the source's own
/// words. Parts is what the result was worked out from.</summary>
public readonly record struct ByPartRead(ModelFinding? Finding, string? Error, int LeftOut, IReadOnlyList<PartRead>? Parts)
{
    public bool Ok => Finding is not null;
}

/// <summary>
/// Reads an answer by part and works out the result. The model sorts, the application decides:
///
/// * a condition of the requirement itself does not hold for this system: not applicable;
/// * no part is done or partly done, and no part is not done: unable to determine;
/// * no part is done or partly done, and a part is not done: not met;
/// * every part is done: met;
/// * in every other case, where something is done and something is partly done, not done or
///   has nothing said: partially met.
///
/// A part counts as done, partly done or not done only when one of its passages is the registration's own
/// words, of three words or more (<see cref="ConfidenceRules.SubstantialQuoteWords"/>);
/// otherwise it counts as nothing said. A condition counts as failing only when a passage of
/// the registration or of the requirement shows it. So no result rests on a sentence the model
/// wrote itself, the same rows always give the same result, and the finding says what was left
/// out.
///
/// What counts as the registration's own words. The model sees the registration under the
/// labels of the message ("Intended use: ...") and often quotes with the label, or starts a
/// quote in the middle of a sentence with another case: of 714 quoted pieces in the twelve runs
/// of 12 November, 41 began with a label and 26 differed in the case of their first letter,
/// and 4 were retold. So a passage may carry a label in front, may differ in the case of its
/// first letter, and may write a typographic quote for a plain one. What the finding shows is
/// always the registration's own text. A passage that is retold is left out.
/// </summary>
public static class FindingByPart
{
    /// <summary>How the evidence of a finding names its lists.</summary>
    public const string DoneLabel = "Shown as done:";

    public const string PartlyDoneLabel = "Shown as partly done:";

    public const string NotDoneLabel = "Said or shown as not done:";

    /// <summary>The longest name of a part the explanation repeats, and how many names of one
    /// state it lists.</summary>
    public const int PartNameLength = 120;

    public const int PartNamesListed = 20;

    /// <summary>What the explanation says when the answer claimed a condition and showed nothing for it.</summary>
    public const string ConditionNotShown =
        "The answer said that a condition of the requirement does not hold for this system and quoted nothing of the " +
        "registration or of the requirement that shows it, so the requirement was judged.";

    private static readonly Regex Whitespace = new(@"\s+", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex Ellipsis = new(@"\.\.\.|…", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex Label = new(@"^[A-Z][A-Za-z ]{1,24}:\s+", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly char[] EndMarks = [' ', '.', ',', ';', ':'];

    private static readonly char[] QuoteMarks = ['"', '“', '”'];

    /// <summary>The result the rule gives, from the number of parts in each state.</summary>
    public static string ResultOf(bool conditionFails, int done, int partlyDone, int notDone, int nothingSaid)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(done);
        ArgumentOutOfRangeException.ThrowIfNegative(partlyDone);
        ArgumentOutOfRangeException.ThrowIfNegative(notDone);
        ArgumentOutOfRangeException.ThrowIfNegative(nothingSaid);

        if (conditionFails)
        {
            return FindingResults.NotApplicable;
        }

        if (done == 0 && partlyDone == 0)
        {
            return notDone == 0 ? FindingResults.UnableToDetermine : FindingResults.NotMet;
        }

        return partlyDone == 0 && notDone == 0 && nothingSaid == 0 ? FindingResults.Met : FindingResults.PartiallyMet;
    }

    /// <summary>Reads the model's answer, keeps the passages that are the source's own words,
    /// and gives the finding the rule yields. The evidence is the kept passages of the
    /// registration, each in double quotes, under the name of its list; for not applicable it
    /// is the passages that show the condition fails. The explanation is the model's, followed
    /// by the parts with their states and by what the application left out.</summary>
    public static ByPartRead Read(string? json, string registrationText, string? requirementText = null)
    {
        ArgumentNullException.ThrowIfNull(registrationText);

        var (answer, error) = Parse(json);
        if (answer is null)
        {
            return new ByPartRead(null, error, 0, null);
        }

        var registration = new Source(registrationText);
        var requirement = requirementText is null ? null : new Source(requirementText);
        var leftOut = 0;

        // A condition fails only on a showing: a passage of the registration, or of the
        // requirement itself (a scope statement, a definition).
        var conditionQuotes = Array.Empty<string>();
        var conditionNotShown = false;
        if (answer.ConditionFails)
        {
            conditionQuotes = Kept(answer.ConditionQuotes, registration, requirement, out var dropped);
            leftOut += dropped;
            conditionNotShown = conditionQuotes.Length == 0;
        }

        // When the condition fails the parts are not looked at: nothing is asked of this system.
        var conditionFails = answer.ConditionFails && !conditionNotShown;
        var parts = new List<PartRead>();
        var withoutWords = 0;
        foreach (var part in conditionFails ? [] : answer.Parts)
        {
            var name = NameOf(part.Part);
            if (part.State == PartStates.NothingSaid)
            {
                parts.Add(new PartRead(name, PartStates.NothingSaid, []));
                continue;
            }

            var kept = Kept(part.Quotes, registration, null, out var dropped);
            leftOut += dropped;
            if (kept.Length == 0)
            {
                withoutWords++;
                parts.Add(new PartRead(name, PartStates.NothingSaid, []));
                continue;
            }

            parts.Add(new PartRead(name, part.State, kept));
        }

        var done = parts.Where(part => part.State == PartStates.Done).ToArray();
        var partly = parts.Where(part => part.State == PartStates.PartlyDone).ToArray();
        var notDone = parts.Where(part => part.State == PartStates.NotDone).ToArray();
        var nothing = parts.Where(part => part.State == PartStates.NothingSaid).ToArray();
        var result = ResultOf(conditionFails, done.Length, partly.Length, notDone.Length, nothing.Length);

        string evidence;
        var explanation = new List<string> { Normalize(answer.Explanation) };
        if (result == FindingResults.NotApplicable)
        {
            evidence = string.Join(" ", conditionQuotes.Select(Quoted));
        }
        else
        {
            evidence = string.Join(
                "\n",
                new[] { Listed(DoneLabel, done), Listed(PartlyDoneLabel, partly), Listed(NotDoneLabel, notDone) }.Where(line => line.Length > 0));
            if (conditionNotShown)
            {
                explanation.Add(ConditionNotShown);
            }

            if (parts.Count > 0)
            {
                explanation.Add("Parts of the requirement, as the assessment listed them."
                    + Named(" Done: ", done) + Named(" Partly done: ", partly) + Named(" Not done: ", notDone)
                    + Named(" Nothing said: ", nothing));
            }

            if (withoutWords > 0)
            {
                explanation.Add($"{withoutWords} part(s) given as done, partly done or not done had no passage of the registration's own " +
                                "words and count as nothing said.");
            }
        }

        var finding = new ModelFinding(
            result, evidence, answer.Confidence, string.Join(" ", explanation.Where(text => text.Length > 0)));
        return new ByPartRead(finding, null, leftOut, parts);
    }

    /// <summary>The confidence rules for a finding read from an answer by part: the written
    /// rules of <see cref="ConfidenceRules"/>, and one more. High confidence does not stand
    /// when the answer rested on a passage that is not the source's own words, even though the
    /// result was worked out without that passage.</summary>
    public static EnforcedFinding Enforce(ByPartRead read, string registrationText, string? requirementText = null)
    {
        if (read.Finding is null)
        {
            throw new ArgumentException("An answer that was not read has no finding to enforce.", nameof(read));
        }

        var enforced = ConfidenceRules.Enforce(read.Finding, registrationText, requirementText);
        if (read.LeftOut > 0 && enforced.Finding.Confidence == ConfidenceLevels.High)
        {
            return new EnforcedFinding(
                enforced.Finding with { Confidence = ConfidenceLevels.Medium },
                enforced.Finding.Result == FindingResults.NotApplicable
                    ? ConfidenceRules.NotVerbatimForNotApplicable
                    : ConfidenceRules.NotVerbatim);
        }

        return enforced;
    }

    /// <summary>The answer as the model gave it, or why it is not an answer by part.</summary>
    public static (ByPartAnswer? Answer, string? Error) Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return (null, "The model answer is empty.");
        }

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json);
        }
        catch (JsonException)
        {
            return (null, "The model answer is not valid JSON.");
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return (null, "The model answer must be a JSON object.");
            }

            if (!TryList(root, "conditionQuotes", out var conditionQuotes)) return (null, "conditionQuotes is missing or not a list of strings.");
            if (!TryBool(root, "conditionFails", out var conditionFails)) return (null, "conditionFails is missing or not true or false.");
            if (!root.TryGetProperty("parts", out var partsElement) || partsElement.ValueKind != JsonValueKind.Array)
            {
                return (null, "parts is missing or not a list.");
            }

            var parts = new List<PartAnswer>();
            foreach (var element in partsElement.EnumerateArray())
            {
                if (element.ValueKind != JsonValueKind.Object) return (null, "a part is not a JSON object.");
                if (!TryString(element, "part", out var name)) return (null, "part is missing or not a string.");
                if (!TryList(element, "quotes", out var quotes)) return (null, "quotes is missing or not a list of strings.");
                if (!TryString(element, "state", out var state)) return (null, "state is missing or not a string.");
                if (!PartStates.All.Contains(state))
                {
                    return (null, $"state \"{state}\" is not done, partly done, not done or nothing said.");
                }

                parts.Add(new PartAnswer(name, quotes, state));
            }

            if (!TryString(root, "explanation", out var explanation)) return (null, "explanation is missing or not a string.");
            if (!TryString(root, "confidence", out var confidence)) return (null, "confidence is missing or not a string.");
            if (!ConfidenceLevels.All.Contains(confidence))
            {
                return (null, $"confidence \"{confidence}\" is not high, medium or low.");
            }

            return (new ByPartAnswer(conditionQuotes, conditionFails, parts, explanation, confidence), null);
        }
    }

    /// <summary>A source text with white space made single, and the same text with typographic
    /// quotes written plain. The two have the same length, so a place found in the second is
    /// the same place in the first.</summary>
    private sealed class Source(string text)
    {
        private readonly string _own = Normalize(text);
        private readonly string _plain = Plain(Normalize(text));

        /// <summary>The source's own words for a piece, or null when the source does not hold it.</summary>
        public string? Find(string piece)
        {
            var plain = Plain(piece);
            if (plain.Length == 0)
            {
                return null;
            }

            var at = _plain.IndexOf(plain, StringComparison.Ordinal);
            return at < 0 ? null : _own.Substring(at, plain.Length);
        }
    }

    /// <summary>The passages that count, each once and as the source writes them. A passage may
    /// leave words out with an ellipsis: each piece must then be the source's own words, and
    /// one piece must have three words or more. Dropped counts the passages that do not count.</summary>
    private static string[] Kept(IReadOnlyList<string> passages, Source registration, Source? requirement, out int dropped)
    {
        var kept = new List<string>();
        dropped = 0;
        foreach (var raw in passages)
        {
            var passage = Normalize(raw);
            if (passage.Length == 0)
            {
                continue;
            }

            // A pair of quotes around the whole passage is the writer's. Tried second, because a
            // registration may itself begin a sentence with a quote.
            var found = Own(passage, registration, requirement) ?? Own(passage.Trim(QuoteMarks).Trim(), registration, requirement);
            if (found is null)
            {
                dropped++;
            }
            else if (!kept.Contains(found, StringComparer.Ordinal))
            {
                kept.Add(found);
            }
        }

        return [.. kept];
    }

    private static string? Own(string passage, Source registration, Source? requirement)
    {
        var pieces = Ellipsis.Split(passage).Select(piece => piece.Trim()).Where(piece => piece.Length > 0).ToArray();
        if (pieces.Length == 0)
        {
            return null;
        }

        var found = pieces.Select(piece => Match(piece, registration) ?? (requirement is null ? null : Match(piece, requirement))).ToArray();
        if (found.Any(piece => piece is null) || !found.Any(piece => Words(piece!) >= ConfidenceRules.SubstantialQuoteWords))
        {
            return null;
        }

        return string.Join(" ... ", found);
    }

    /// <summary>The source's own words for one piece: as given, without the marks a writer adds
    /// at either end, without a label in front, or with the other case for its first letter.</summary>
    private static string? Match(string piece, Source source)
    {
        var unlabelled = Label.Replace(piece, string.Empty);
        string[] candidates = [piece, unlabelled, piece.Trim(EndMarks), unlabelled.Trim(EndMarks)];
        foreach (var candidate in candidates.Where(text => text.Length > 0).Distinct(StringComparer.Ordinal))
        {
            var found = source.Find(candidate) ?? source.Find(OtherCase(candidate));
            if (found is not null)
            {
                return found;
            }
        }

        return null;
    }

    private static string OtherCase(string text) =>
        char.IsUpper(text[0]) ? char.ToLowerInvariant(text[0]) + text[1..] : char.ToUpperInvariant(text[0]) + text[1..];

    /// <summary>A passage in quotes for the evidence. A passage that holds a plain double quote
    /// is put in typographic ones, so that a reader of the evidence finds its ends.</summary>
    private static string Quoted(string passage) =>
        passage.Contains('"') && !passage.Contains('”') ? $"“{passage}”" : $"\"{passage}\"";

    private static string Listed(string label, IReadOnlyList<PartRead> parts)
    {
        var passages = parts.SelectMany(part => part.Quotes).Distinct(StringComparer.Ordinal).ToArray();
        return passages.Length == 0 ? "" : label + " " + string.Join(" ", passages.Select(Quoted));
    }

    private static string Named(string label, IReadOnlyList<PartRead> parts)
    {
        if (parts.Count == 0)
        {
            return "";
        }

        var names = parts.Take(PartNamesListed).Select(part => part.Part);
        var more = parts.Count > PartNamesListed ? $"; and {parts.Count - PartNamesListed} more" : "";
        return label + string.Join("; ", names) + more + ".";
    }

    private static string NameOf(string? part)
    {
        var name = Normalize(part ?? "").TrimEnd('.', ';', ':', ',');
        if (name.Length == 0)
        {
            return "(a part with no name)";
        }

        return name.Length <= PartNameLength ? name : name[..PartNameLength].TrimEnd() + " ...";
    }

    private static int Words(string text) => text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;

    private static string Normalize(string? text) => Whitespace.Replace(text ?? "", " ").Trim();

    private static string Plain(string text) =>
        text.Replace('’', '\'').Replace('‘', '\'').Replace('“', '"').Replace('”', '"');

    private static bool TryString(JsonElement element, string name, out string value)
    {
        value = string.Empty;
        if (!element.TryGetProperty(name, out var property) || property.ValueKind != JsonValueKind.String)
        {
            return false;
        }

        value = property.GetString()!;
        return true;
    }

    private static bool TryBool(JsonElement element, string name, out bool value)
    {
        value = false;
        if (!element.TryGetProperty(name, out var property) || property.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
        {
            return false;
        }

        value = property.GetBoolean();
        return true;
    }

    private static bool TryList(JsonElement element, string name, out IReadOnlyList<string> values)
    {
        values = [];
        if (!element.TryGetProperty(name, out var property) || property.ValueKind != JsonValueKind.Array)
        {
            return false;
        }

        var found = new List<string>();
        foreach (var item in property.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.String)
            {
                return false;
            }

            found.Add(item.GetString()!);
        }

        values = found;
        return true;
    }
}

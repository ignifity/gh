using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Gatehouse.Core;

/// <summary>The three kinds of a measure (essential outcome 6): what it is a measure of.</summary>
public static class MeasureKinds
{
    public const string Data = "data";
    public const string Model = "model";
    public const string Output = "output";

    public static readonly IReadOnlyList<string> All = [Data, Model, Output];
}

/// <summary>
/// One measure of risk, performance or quality that the organization defines (essential outcome
/// 6B; docs/evidence-and-measures-design.md, section 4.4). It is a file in measures/ in the
/// repository, changed by pull request, and its id is the name of the file. It says what it is
/// about (the kind and the criterion, in the organization's word), the unit, one threshold
/// (the value must reach AtLeast, or must not pass AtMost), how old a result may be, how far a
/// result may move from the baseline, and which systems it is for: the systems it names, the
/// risk tiers it names, and the systems for which the requirement it supports is judged. A
/// measure that names none of the three is for every system.
///
/// A measure file is closed: a part the hub does not know is a reason to refuse the file, so a
/// rule that was misspelled is never a rule that silently does not hold.
/// </summary>
public sealed partial record Measure(
    string Id,
    string Title,
    string Kind,
    string Criterion,
    string Unit,
    decimal? AtLeast,
    decimal? AtMost,
    int MaxAgeDays,
    decimal? MaxChange,
    string? Supports,
    IReadOnlyList<string>? RiskTiers,
    IReadOnlyList<long>? Systems)
{
    public const int IdLength = 60;
    public const int TitleLength = 200;
    public const int CriterionLength = 60;
    public const int UnitLength = 30;
    public const int MaxAgeDaysAtMost = 3650;

    /// <summary>The largest number, either way, that a measure or a result may hold. With at most
    /// six decimals it has fifteen digits at most, so it is the same number in every store.</summary>
    public const decimal NumberAtMost = 1_000_000_000m;

    public const int Decimals = 6;

    public const string NotExact = "the hub does not keep exactly: at most 6 decimals, and not past a billion.";

    private static readonly string[] Parts =
        ["title", "kind", "criterion", "unit", "atLeast", "atMost", "maxAgeDays", "maxChange", "supports", "riskTiers", "systems"];

    [GeneratedRegex(@"^[a-z0-9]+(-[a-z0-9]+)*\z")]
    private static partial Regex IdPattern();

    [GeneratedRegex(@"^[a-z0-9]+(-[a-z0-9]+)*(/[a-z0-9]+(-[a-z0-9]+)*)+\z")]
    private static partial Regex RequirementPattern();

    [GeneratedRegex(@"/v[0-9]+\z")]
    private static partial Regex VersionAtTheEnd();

    /// <summary>True for the id of a measure: lower case letters and digits, joined by single hyphens.</summary>
    public static bool IsId(string? text) =>
        text is { Length: > 0 and <= IdLength } && IdPattern().IsMatch(text);

    /// <summary>A number of a measure or of a result as text: the same number is the same text.</summary>
    public static string Text(decimal number) => number.ToString("0.######", CultureInfo.InvariantCulture);

    /// <summary>True when the number is one the hub keeps exactly.</summary>
    public static bool IsExact(decimal number) =>
        Math.Abs(number) <= NumberAtMost && decimal.Round(number, Decimals) == number;

    /// <summary>The number in its one form: without the zeros a person wrote after it.</summary>
    public static decimal Normal(decimal number) => decimal.Parse(Text(number), CultureInfo.InvariantCulture);

    /// <summary>The fingerprint of the measure: every part of it, and nothing else. A changed
    /// threshold, a changed age, another list of systems each give another one.</summary>
    public string Fingerprint() => RunIdentity.Fingerprint(
    [
        Id, Title, Kind, Criterion, Unit,
        AtLeast is { } least ? Text(least) : "",
        AtMost is { } most ? Text(most) : "",
        MaxAgeDays.ToString(CultureInfo.InvariantCulture),
        MaxChange is { } change ? Text(change) : "",
        Supports ?? "",
        "riskTiers", RiskTiers is null ? "-" : RiskTiers.Count.ToString(CultureInfo.InvariantCulture), .. RiskTiers ?? [],
        "systems", Systems is null ? "-" : Systems.Count.ToString(CultureInfo.InvariantCulture),
        .. (Systems ?? []).Select(system => system.ToString(CultureInfo.InvariantCulture)),
    ]);

    /// <summary>Reads one measure file. The id is the name of the file without its extension.</summary>
    public static (Measure? Measure, string? Problem) Parse(string id, string json)
    {
        if (!IsId(id))
        {
            return (null, "its name is not the id of a measure: lower case letters and digits, joined by single hyphens.");
        }

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json);
        }
        catch (JsonException)
        {
            return (null, "it is not valid JSON.");
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return (null, "it is not a JSON object.");
            }

            foreach (var part in root.EnumerateObject())
            {
                if (Array.IndexOf(Parts, part.Name) < 0)
                {
                    return (null, $"it has a part the hub does not know: {part.Name}.");
                }
            }

            foreach (var (name, length) in new[] { ("title", TitleLength), ("kind", CriterionLength), ("criterion", CriterionLength), ("unit", UnitLength) })
            {
                if (!root.TryGetProperty(name, out var text) || text.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(text.GetString()))
                {
                    return (null, $"it has no {name}.");
                }

                if (!IsOneLine(text.GetString()!, length))
                {
                    return (null, $"its {name} is not one line of at most {length} characters.");
                }
            }

            var kind = root.GetProperty("kind").GetString()!;
            if (!MeasureKinds.All.Contains(kind))
            {
                return (null, $"its kind is not one of {string.Join(", ", MeasureKinds.All)}.");
            }

            decimal? atLeast = null, atMost = null, maxChange = null;
            foreach (var name in new[] { "atLeast", "atMost", "maxChange" })
            {
                if (!root.TryGetProperty(name, out var number))
                {
                    continue;
                }

                if (number.ValueKind != JsonValueKind.Number)
                {
                    return (null, name == "maxChange" ? "maxChange is not a number above 0." : $"{name} is not a number.");
                }

                if (!number.TryGetDecimal(out var value) || !IsExact(value))
                {
                    return (null, $"{name} is a number {NotExact}");
                }

                if (name == "maxChange" && value <= 0)
                {
                    return (null, "maxChange is not a number above 0.");
                }

                value = Normal(value);
                switch (name)
                {
                    case "atLeast": atLeast = value; break;
                    case "atMost": atMost = value; break;
                    default: maxChange = value; break;
                }
            }

            if (atLeast is not null && atMost is not null)
            {
                return (null, "it has both atLeast and atMost: a measure has one threshold.");
            }

            if (atLeast is null && atMost is null)
            {
                return (null, "it has no threshold: give atLeast or atMost.");
            }

            if (!root.TryGetProperty("maxAgeDays", out var age))
            {
                return (null, "it has no maxAgeDays: say how old a result may be.");
            }

            if (age.ValueKind != JsonValueKind.Number || !age.TryGetInt32(out var maxAgeDays) || maxAgeDays < 1 || maxAgeDays > MaxAgeDaysAtMost)
            {
                return (null, $"maxAgeDays is not a whole number from 1 to {MaxAgeDaysAtMost}.");
            }

            string? supports = null;
            if (root.TryGetProperty("supports", out var supported))
            {
                supports = supported.ValueKind == JsonValueKind.String ? supported.GetString() : null;
                if (supports is not null && VersionAtTheEnd().Match(supports) is { Success: true } version)
                {
                    return (null,
                        $"supports names a version (\"{version.Value}\"): name the requirement without it, so the measure holds when the text changes.");
                }

                if (supports is null || supports.Length > TitleLength || !RequirementPattern().IsMatch(supports))
                {
                    return (null, "supports is not the name of a requirement: the instrument, a slash, and the clause, in lower case.");
                }
            }

            IReadOnlyList<string>? riskTiers = null;
            if (root.TryGetProperty("riskTiers", out var tiers))
            {
                if (tiers.ValueKind != JsonValueKind.Array || tiers.GetArrayLength() is < 1 or > 10
                    || tiers.EnumerateArray().Any(tier =>
                        tier.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(tier.GetString()) || !IsOneLine(tier.GetString()!, CriterionLength)))
                {
                    return (null, "riskTiers is not a list of 1 to 10 names.");
                }

                riskTiers = [.. tiers.EnumerateArray().Select(tier => tier.GetString()!.Trim())];
            }

            IReadOnlyList<long>? systems = null;
            if (root.TryGetProperty("systems", out var named))
            {
                if (named.ValueKind != JsonValueKind.Array || named.GetArrayLength() is < 1 or > 100
                    || named.EnumerateArray().Any(system => system.ValueKind != JsonValueKind.Number || !system.TryGetInt64(out var number) || number < 1))
                {
                    return (null, "systems is not a list of 1 to 100 work item ids.");
                }

                systems = [.. named.EnumerateArray().Select(system => system.GetInt64())];
            }

            return (new Measure(
                id,
                root.GetProperty("title").GetString()!.Trim(),
                kind,
                root.GetProperty("criterion").GetString()!.Trim(),
                root.GetProperty("unit").GetString()!.Trim(),
                atLeast, atMost, maxAgeDays, maxChange, supports, riskTiers, systems), null);
        }
    }

    /// <summary>True for a text of one line, without control characters, no longer than the length.</summary>
    public static bool IsOneLine(string text, int length) =>
        text.Length <= length && !text.Any(char.IsControl);
}

/// <summary>
/// The measures of the organization as the hub holds them: every file of measures/ that is a
/// measure, in the order of the ids, and one line for each file that is not, with the reason.
/// The id of the catalog is a fingerprint of its measures, like the id of a snapshot of the
/// standards: a run records the catalog it was evaluated against, and a changed threshold is
/// another catalog.
/// </summary>
public sealed class MeasureCatalog
{
    public MeasureCatalog(IReadOnlyList<Measure> measures, IReadOnlyList<string>? unreadable = null)
    {
        Measures = [.. measures.OrderBy(measure => measure.Id, StringComparer.Ordinal)];
        Unreadable = unreadable ?? [];
        Id = "measures-" + RunIdentity.Fingerprint([.. Measures.Select(measure => measure.Fingerprint())])[..16];
    }

    public static readonly MeasureCatalog None = new([]);

    public IReadOnlyList<Measure> Measures { get; }

    /// <summary>One line for each file of the folder that is not a measure, with the reason.</summary>
    public IReadOnlyList<string> Unreadable { get; }

    public string Id { get; }

    /// <summary>Reads every *.json file of a folder. A folder that is not there holds no measure.</summary>
    public static MeasureCatalog Load(string folder)
    {
        var measures = new List<Measure>();
        var unreadable = new List<string>();
        if (!Directory.Exists(folder))
        {
            return new MeasureCatalog(measures, unreadable);
        }

        foreach (var file in Directory.GetFiles(folder, "*.json").OrderBy(Path.GetFileName, StringComparer.Ordinal))
        {
            var (measure, problem) = Measure.Parse(Path.GetFileNameWithoutExtension(file), File.ReadAllText(file));
            if (measure is null)
            {
                unreadable.Add($"{Path.GetFileName(file)}: {problem}");
                continue;
            }

            measures.Add(measure);
        }

        return new MeasureCatalog(measures, unreadable);
    }
}

/// <summary>One measured value in a results file: the measure, the value, and the size of the
/// sample when the owner gave one.</summary>
public sealed record MeasureResult(string Measure, decimal Value, long? Sample);

/// <summary>
/// A results file (essential outcomes 6A and 6C; design section 4.5): what the owner of a system
/// measured, attached to the card of the system like any other file. Its name ends with
/// ".measures.json". It says the day the numbers were measured, what produced them, and one
/// value for each measure it reports.
///
/// A results file is input from outside. It is read as JSON with a size limit, a depth limit
/// and a closed shape: a part the hub does not know is a reason not to read the file, and the
/// reason is said. Nothing in it is run.
/// </summary>
public sealed partial record ResultsFile(DateOnly MeasuredOn, string ProducedBy, IReadOnlyList<MeasureResult> Results)
{
    public const string Suffix = ".measures.json";
    public const int BytesAtMost = 256 * 1024;
    public const int ResultsAtMost = 200;
    public const int ProducedByLength = 200;
    public const long SampleAtMost = 1_000_000_000_000;

    /// <summary>How deep a results file is: the object, the list, a result, and one more for a
    /// value that is not a number, so it is named as such and not as bad JSON.</summary>
    private const int Depth = 6;

    private const string NotJson = "it is not valid JSON, or it is nested deeper than a results file is.";

    /// <summary>True when the name of a file says it is a results file.</summary>
    public static bool IsResultsFile(string? name) =>
        name is not null && name.EndsWith(Suffix, StringComparison.OrdinalIgnoreCase);

    /// <summary>The longest results file the results door takes, in characters. A file a person
    /// attaches may be larger: this one rides in an event.</summary>
    public const int DoorCharsAtMost = 32 * 1024;

    /// <summary>How many signs of the hash the name of a file from the door holds.</summary>
    public const int DoorHashSigns = 12;

    [GeneratedRegex(@"^door-[0-9]{4}-[0-9]{2}-[0-9]{2}-[0-9a-f]{12}\.measures\.json\z")]
    private static partial Regex DoorNamePattern();

    [GeneratedRegex(@"^[0-9a-f]{64}\z")]
    private static partial Regex Sha256Pattern();

    /// <summary>The name a results file from the door gets on the card: door-, the day the
    /// numbers were measured, the start of the hash of the content, and the ending of a results
    /// file. The same content has the same name, so it is attached once.</summary>
    public static string DoorName(DateOnly measuredOn, string sha256) =>
        $"door-{measuredOn.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}-{sha256[..DoorHashSigns]}{Suffix}";

    /// <summary>True for a name the door gives, and for no other.</summary>
    public static bool IsDoorName(string? name) => name is not null && DoorNamePattern().IsMatch(name);

    /// <summary>True for a SHA-256 as the hub writes it: 64 hexadecimal signs in small letters.</summary>
    public static bool IsSha256(string? text) => text is not null && Sha256Pattern().IsMatch(text);

    /// <summary>The SHA-256 of a file given as text: of its bytes in UTF-8, in small letters.</summary>
    public static string Sha256Of(string content) =>
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(content))).ToLowerInvariant();

    public static (ResultsFile? File, string? Problem) Parse(byte[] bytes)
    {
        if (bytes.Length > BytesAtMost)
        {
            return (null, $"it is larger than a results file may be ({BytesAtMost} bytes).");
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

            foreach (var part in root.EnumerateObject())
            {
                if (part.Name is not ("measuredOn" or "producedBy" or "results"))
                {
                    return (null, $"it has a part the hub does not know: {part.Name}.");
                }
            }

            if (!root.TryGetProperty("measuredOn", out var day) || day.ValueKind != JsonValueKind.String
                || !DateOnly.TryParseExact(day.GetString(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var measuredOn))
            {
                return (null, "it has no measuredOn: the day the numbers were measured, as 2026-11-10.");
            }

            if (!root.TryGetProperty("producedBy", out var producer) || producer.ValueKind != JsonValueKind.String
                || string.IsNullOrWhiteSpace(producer.GetString()))
            {
                return (null, $"it has no producedBy: what produced the numbers, in one line of at most {ProducedByLength} characters.");
            }

            // A line that is there and is too long, or is two lines, is said as that: "it has no
            // producedBy" sent a person looking for a part that was in the file (13 Nov 2026).
            if (!Measure.IsOneLine(producer.GetString()!, ProducedByLength))
            {
                return (null, $"its producedBy is not one line of at most {ProducedByLength} characters.");
            }

            if (!root.TryGetProperty("results", out var list) || list.ValueKind != JsonValueKind.Array
                || list.GetArrayLength() is < 1 or > ResultsAtMost)
            {
                return (null, $"it has no results: a list of 1 to {ResultsAtMost} results.");
            }

            var results = new List<MeasureResult>();
            var number = 0;
            foreach (var item in list.EnumerateArray())
            {
                number++;
                if (item.ValueKind != JsonValueKind.Object)
                {
                    return (null, $"result {number} is not a JSON object.");
                }

                if (!item.TryGetProperty("measure", out var named) || named.ValueKind != JsonValueKind.String || !Measure.IsId(named.GetString()))
                {
                    return (null, $"result {number} does not name a measure by its id.");
                }

                var measure = named.GetString()!;
                foreach (var part in item.EnumerateObject())
                {
                    if (part.Name is not ("measure" or "value" or "sample"))
                    {
                        return (null, $"result {number} ({measure}) has a part the hub does not know: {part.Name}.");
                    }
                }

                if (!item.TryGetProperty("value", out var given) || given.ValueKind != JsonValueKind.Number)
                {
                    return (null, $"result {number} ({measure}) has no value that is a number.");
                }

                if (!given.TryGetDecimal(out var value) || !Measure.IsExact(value))
                {
                    return (null, $"result {number} ({measure}) has a value {Measure.NotExact}");
                }

                long? sample = null;
                if (item.TryGetProperty("sample", out var size))
                {
                    if (size.ValueKind != JsonValueKind.Number || !size.TryGetInt64(out var count) || count < 0 || count > SampleAtMost)
                    {
                        return (null, $"result {number} ({measure}) has a sample that is not a whole number from 0 up.");
                    }

                    sample = count;
                }

                if (results.Any(result => result.Measure == measure))
                {
                    return (null, $"it gives the measure {measure} more than once.");
                }

                results.Add(new MeasureResult(measure, Measure.Normal(value), sample));
            }

            return (new ResultsFile(measuredOn, producer.GetString()!.Trim(), results), null);
        }
    }
}

/// <summary>A results file as the evaluation sees it: a key that tells it from the others (the
/// hash of its content), the moment it was attached to the card when the card says so, and
/// what it holds.</summary>
public sealed record ProvidedResults(string Key, DateTimeOffset? ProvidedAt, ResultsFile File);

/// <summary>What the evaluation says of one measure for one system: the result, in the words
/// the assessment already uses, the reason, and the value it rests on with the file it came
/// from, when there is one.</summary>
public sealed record MeasureVerdict(
    Measure Measure, string Result, string Why, MeasureResult? From, ProvidedResults? File,
    MeasureBaseline? Baseline = null, decimal? Change = null);

/// <summary>The baseline of a measure for a system (essential outcome 6A): the value it had in
/// the newest assessment of the system that a person approved, and the run that holds it. The
/// hub has it on its own records, so nobody maintains it, and it is exactly what a person
/// accepted.</summary>
public sealed record MeasureBaseline(decimal Value, string RunId);

/// <summary>
/// The evaluation of the measures of the organization for one system (essential outcome 6;
/// design section 4.6). It is arithmetic: a value, a threshold, a date. No model takes part, so
/// the same files give the same answers every time.
///
/// For each measure: when it is not for this system, "not applicable", with why. Otherwise the
/// newest result among the results files of the card is taken (by the day it was measured, then
/// by the moment its file was attached, then by the key of the file, so the choice never depends
/// on the order of the files). No result, or one older than the measure allows: "unable to
/// determine". Otherwise "met" or "not met" against the threshold, and "not met" as well when
/// the value moved further from the baseline than the measure allows.
/// </summary>
public static partial class MeasureEvaluation
{
    /// <summary>The results a measure can have. A measure is met or it is not: "partially met"
    /// is a judgment, and this is arithmetic.</summary>
    public static readonly IReadOnlyList<string> Results =
        [FindingResults.Met, FindingResults.NotMet, FindingResults.UnableToDetermine, FindingResults.NotApplicable];

    [GeneratedRegex(@"/v[0-9]+\z")]
    private static partial Regex VersionAtTheEnd();

    /// <summary>The name of a requirement: its id without the version at its end. A measure
    /// names a requirement this way, so it holds when the text of the requirement changes.</summary>
    public static string RequirementName(string requirementId) =>
        VersionAtTheEnd().Replace(requirementId, "");

    /// <summary>True when a results file says it was measured on a day that had not come when
    /// the system was assessed. One day is left for the time zones: a file dated tomorrow by
    /// the clock of the hub can be of today where it was written.</summary>
    public static bool IsFromTheFuture(ResultsFile file, DateOnly asOf) =>
        file.MeasuredOn.DayNumber > asOf.DayNumber + 1;

    public static IReadOnlyList<MeasureVerdict> Evaluate(
        IReadOnlyList<Measure> measures,
        long workItemId,
        string riskTier,
        IReadOnlySet<string> judgedRequirements,
        IReadOnlyList<ProvidedResults> files,
        DateOnly asOf,
        IReadOnlyDictionary<string, MeasureBaseline>? baselines = null) =>
        [.. measures.Select(measure => Evaluate(measure, workItemId, riskTier, judgedRequirements, files, asOf, baselines))];

    /// <summary>True when the measure is for this system: every condition it names holds. A
    /// measure that names a clause its instrument does not have counts as for the system where
    /// that instrument is judged, because an assessment then says so and a person must see it.</summary>
    public static bool IsFor(Measure measure, long workItemId, string riskTier, IReadOnlySet<string> judgedRequirements) =>
        NotFor(measure, workItemId, riskTier, judgedRequirements)?.Result != FindingResults.NotApplicable;

    private static MeasureVerdict Evaluate(
        Measure measure, long workItemId, string riskTier, IReadOnlySet<string> judgedRequirements,
        IReadOnlyList<ProvidedResults> files, DateOnly asOf, IReadOnlyDictionary<string, MeasureBaseline>? baselines)
    {
        if (NotFor(measure, workItemId, riskTier, judgedRequirements) is { } said)
        {
            return said;
        }

        return Held(measure, files, asOf, baselines);
    }

    /// <summary>What is said of a measure before any result is looked at: that it is not for this
    /// system, or that it names a clause its instrument does not have. Null when the measure is
    /// for the system and its results are to be held against it.</summary>
    private static MeasureVerdict? NotFor(Measure measure, long workItemId, string riskTier, IReadOnlySet<string> judgedRequirements)
    {
        if (measure.Systems is { } systems && !systems.Contains(workItemId))
        {
            return new MeasureVerdict(
                measure, FindingResults.NotApplicable,
                $"This measure is for the systems {string.Join(", ", systems.Select(system => system.ToString(CultureInfo.InvariantCulture)))}. " +
                $"This system is work item {workItemId.ToString(CultureInfo.InvariantCulture)}.",
                null, null);
        }

        var tier = riskTier.Trim();
        if (measure.RiskTiers is { } tiers && !tiers.Any(named => string.Equals(named.Trim(), tier, StringComparison.OrdinalIgnoreCase)))
        {
            return new MeasureVerdict(
                measure, FindingResults.NotApplicable,
                $"This measure is for the risk tiers {string.Join(", ", tiers)}. The risk tier of this system is {(tier.Length == 0 ? "not given" : tier)}.",
                null, null);
        }

        if (measure.Supports is { } supports && !judgedRequirements.Contains(supports))
        {
            var instrument = supports[..(supports.IndexOf('/') + 1)];
            return judgedRequirements.Any(name => name.StartsWith(instrument, StringComparison.Ordinal))
                ? new MeasureVerdict(
                    measure, FindingResults.UnableToDetermine,
                    $"This measure supports the requirement {supports}. Its instrument is judged for this system, " +
                    "and that requirement is not among the ones judged. Check the measure against the standards in force.",
                    null, null)
                : new MeasureVerdict(
                    measure, FindingResults.NotApplicable,
                    $"This measure supports the requirement {supports}, whose instrument is not judged for this system.",
                    null, null);
        }

        return null;
    }

    /// <summary>The newest result of a measure that is for the system, held against its
    /// threshold and against the baseline.</summary>
    private static MeasureVerdict Held(
        Measure measure, IReadOnlyList<ProvidedResults> files, DateOnly asOf, IReadOnlyDictionary<string, MeasureBaseline>? baselines)
    {
        var newest = files
            .Where(file => !IsFromTheFuture(file.File, asOf))
            .SelectMany(file => file.File.Results.Where(result => result.Measure == measure.Id).Select(result => (File: file, Result: result)))
            .OrderByDescending(found => found.File.File.MeasuredOn)
            .ThenByDescending(found => found.File.ProvidedAt ?? DateTimeOffset.MinValue)
            .ThenByDescending(found => found.File.Key, StringComparer.Ordinal)
            .Select(found => ((ProvidedResults File, MeasureResult Result)?)found)
            .FirstOrDefault();
        if (newest is not { } counted)
        {
            return new MeasureVerdict(
                measure, FindingResults.UnableToDetermine, "No results file on the card gives a value for this measure.", null, null);
        }

        var value = counted.Result.Value;
        var measuredOn = counted.File.File.MeasuredOn;
        var day = measuredOn.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        // A file dated tomorrow by the clock of the hub has an age under zero, which is under every limit.
        var age = asOf.DayNumber - measuredOn.DayNumber;
        if (age > measure.MaxAgeDays)
        {
            return new MeasureVerdict(
                measure, FindingResults.UnableToDetermine,
                $"The newest result, {Measure.Text(value)} {measure.Unit}, was measured on {day}, " +
                $"{age.ToString(CultureInfo.InvariantCulture)} days before this assessment. " +
                $"The measure asks for a result not older than {measure.MaxAgeDays.ToString(CultureInfo.InvariantCulture)} days.",
                counted.Result, counted.File);
        }

        var sample = counted.Result.Sample is { } size ? $" on a sample of {size.ToString(CultureInfo.InvariantCulture)}" : "";
        var (holds, asked) = measure.AtLeast is { } least
            ? (value >= least, $"at least {Measure.Text(least)}")
            : (value <= measure.AtMost!.Value, $"at most {Measure.Text(measure.AtMost.Value)}");

        // The baseline (essential outcome 6A): the value of the last approved assessment. A value
        // within its threshold that moved further from it than the measure allows is not met:
        // a sudden change is a finding, also when the number still looks fine.
        var baseline = baselines is not null && baselines.TryGetValue(measure.Id, out var known) ? known : null;
        decimal? change = baseline is null ? null : Measure.Normal(value - baseline.Value);
        var movedTooFar = change is { } moved && measure.MaxChange is { } allowed && Math.Abs(moved) > allowed;
        var why =
            $"{Measure.Text(value)} {measure.Unit}, measured on {day}{sample}. The measure asks for {asked} {measure.Unit}" +
            (holds && movedTooFar ? ", and the value is within it." : ".") +
            (baseline is null
                ? ""
                : $" The last approved assessment had {Measure.Text(baseline.Value)} {measure.Unit} (run {baseline.RunId}): " +
                  $"the value moved by {Measure.Text(Math.Abs(change!.Value))}" +
                  (movedTooFar ? $", and the measure allows a move of {Measure.Text(measure.MaxChange!.Value)}." : "."));
        return new MeasureVerdict(
            measure, holds && !movedTooFar ? FindingResults.Met : FindingResults.NotMet, why,
            counted.Result, counted.File, baseline, change);
    }
}

/// <summary>What an approved assessment knew of one measure: its id, the fingerprint of its
/// definition at that time, and whether it was for the system.</summary>
public sealed record MeasureThen(string Id, string Fingerprint, bool Applied);

/// <summary>What changed for one system between the measures its approved assessment was held
/// against and the measures of the organization now: the ids of the measures that are new for
/// it, changed for it, and retired for it, each list in the order of the ids.</summary>
public sealed record MeasureChange(IReadOnlyList<string> Added, IReadOnlyList<string> Changed, IReadOnlyList<string> Retired)
{
    /// <summary>How many ids a list names in words. The record has every one.</summary>
    public const int NamesInWords = 5;

    public bool IsEmpty => Added.Count + Changed.Count + Retired.Count == 0;

    /// <summary>The change in words: "1 new (a), 2 changed (b, c)". Only what there is.</summary>
    public string InWords()
    {
        static string Part(IReadOnlyList<string> ids, string word) =>
            ids.Count == 0
                ? ""
                : $"{ids.Count.ToString(CultureInfo.InvariantCulture)} {word} ({string.Join(", ", ids.Take(NamesInWords))}" +
                  (ids.Count > NamesInWords ? $" and {(ids.Count - NamesInWords).ToString(CultureInfo.InvariantCulture)} more)" : ")");

        return string.Join(", ", new[] { Part(Added, "new"), Part(Changed, "changed"), Part(Retired, "retired") }.Where(part => part.Length > 0));
    }
}

/// <summary>
/// What a change of the measures of the organization means for one system (essential outcomes
/// 6 and 6B; design section 4.7). The organization changes a threshold, adds a measure or takes
/// one away by pull request. An approval that was made under the measures as they were does not
/// cover the system under the new ones, but only where the change touches that system:
///
/// a measure that is new and is for the system; a measure whose definition changed and that was
/// for the system or is for it now; a measure that is gone and was for the system. A change to a
/// measure that was never for the system, and is not now, is no change for it.
/// </summary>
public static class MeasureChanges
{
    public static MeasureChange Between(
        IReadOnlyList<MeasureThen> then, IReadOnlyList<Measure> now, long workItemId, string riskTier,
        IReadOnlySet<string> judgedRequirements)
    {
        var before = then.GroupBy(known => known.Id, StringComparer.Ordinal).ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);
        var ids = now.Select(measure => measure.Id).ToHashSet(StringComparer.Ordinal);
        var added = new List<string>();
        var changed = new List<string>();
        foreach (var measure in now)
        {
            var isFor = MeasureEvaluation.IsFor(measure, workItemId, riskTier, judgedRequirements);
            if (!before.TryGetValue(measure.Id, out var known))
            {
                if (isFor)
                {
                    added.Add(measure.Id);
                }
            }
            else if (known.Fingerprint != measure.Fingerprint() && (isFor || known.Applied))
            {
                changed.Add(measure.Id);
            }
        }

        var retired = before.Values.Where(known => known.Applied && !ids.Contains(known.Id)).Select(known => known.Id);
        return new MeasureChange(
            [.. added.Order(StringComparer.Ordinal)], [.. changed.Order(StringComparer.Ordinal)], [.. retired.Order(StringComparer.Ordinal)]);
    }
}

using System.Text.RegularExpressions;

namespace Gatehouse.Core;

/// <summary>
/// Where the quotes of a finding come from, worked out by the application and never taken from
/// the model (assessment-v15 on; essential outcome 4D): the registration, or a text file of the
/// card, named with the start of the hash of its content. A reviewer then knows which file a
/// finding rests on, and the approval, which binds to the files by their hashes, covers it.
///
/// A passage belongs to a source when the source holds it word for word, by the rule of
/// <see cref="ConfidenceRules.QuotesVerbatim"/>; a passage that leaves words out with an
/// ellipsis belongs to a source that holds each of its pieces. A passage that no source holds
/// names none, and a high confidence does not stand on it: with files, each passage must be
/// the words of one source (<see cref="EveryPassageHasOneSource"/>).
/// </summary>
public static class QuoteSources
{
    public const string Registration = "the registration";

    private static readonly Regex Ellipsis = new(@"\.\.\.|…", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    /// <summary>The label of a field in front of a passage: the judge sees the registration under
    /// the labels of the message ("Intended use: ...") and often quotes with the label.</summary>
    private static readonly Regex Label = new(@"^[A-Z][A-Za-z ]{1,24}:\s+", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    /// <summary>How a file is named on a finding: its name and the first twelve characters of
    /// the SHA-256 of its bytes, as the comment of the hub names every file.</summary>
    public static string File(EvidenceFileInput file)
    {
        ArgumentNullException.ThrowIfNull(file);
        return $"file {file.Name} (SHA-256 {(file.Sha256.Length > 12 ? file.Sha256[..12] : file.Sha256)})";
    }

    /// <summary>The sources of the quoted passages of one evidence text: the registration first,
    /// then the files in their order, each once. Empty when the evidence is empty or no source
    /// holds a passage.</summary>
    public static IReadOnlyList<string> Of(string evidence, string registrationText, IReadOnlyList<EvidenceFileInput> files)
    {
        ArgumentNullException.ThrowIfNull(registrationText);
        ArgumentNullException.ThrowIfNull(files);

        var passages = Passages(evidence);
        if (passages.Count == 0)
        {
            return [];
        }

        var sources = new List<string>();
        if (passages.Any(passage => Holds(registrationText, passage)))
        {
            sources.Add(Registration);
        }

        sources.AddRange(files.Where(file => passages.Any(passage => Holds(file.Text, passage))).Select(File));
        return sources;
    }

    /// <summary>True when each passage of the evidence is the words of one source: the
    /// registration, one file, or the text of the requirement, which a finding may quote beside
    /// them. A passage whose pieces stand in two documents is a quote of neither, so a high
    /// confidence cannot rest on it. True too when the evidence holds no passage: the rule on
    /// evidence that quotes nothing is not this one.</summary>
    public static bool EveryPassageHasOneSource(
        string evidence, string registrationText, IReadOnlyList<EvidenceFileInput> files, string? requirementText = null)
    {
        ArgumentNullException.ThrowIfNull(registrationText);
        ArgumentNullException.ThrowIfNull(files);

        IReadOnlyList<string> sources =
        [
            registrationText,
            .. files.Select(file => file.Text),
            .. requirementText is null ? Array.Empty<string>() : [requirementText],
        ];
        return Passages(evidence).All(passage => sources.Any(source => Holds(source, passage)));
    }

    /// <summary>
    /// The quoted passages of an evidence text that are the words of no source (finding F32):
    /// neither the registration, nor a file that was read, nor the requirement, which a finding
    /// may quote beside them. Each once, in the order of the evidence.
    ///
    /// A high confidence never stood on such a passage. A finding at medium or low confidence
    /// could carry one and nothing said so: on 14 November 2026 four findings of a live run
    /// quoted one sentence of a file with a changed word. The record now names each such
    /// passage, at every confidence. It changes no result and no confidence: it tells the
    /// reviewer which quote to hold against its source.
    ///
    /// What counts as the words of a source is wider here than for a high confidence, on
    /// purpose. The judge sees the registration under the labels of the message and often quotes
    /// with the label in front, begins a quote in the middle of a sentence with the other case,
    /// or writes a typographic quote for a plain one. Each of these is still the source's own
    /// sentence, and a flag on it would hide the flags that matter. A passage that leaves words
    /// out with an ellipsis is held piece by piece, all pieces in one source.
    ///
    /// Only what stands in quotation marks is a passage here. Evidence that quotes nothing
    /// claims the words of nobody.
    /// </summary>
    public static IReadOnlyList<string> NotWordForWord(
        string? evidence, string registrationText, IReadOnlyList<EvidenceFileInput> files, string? requirementText = null)
    {
        ArgumentNullException.ThrowIfNull(registrationText);
        ArgumentNullException.ThrowIfNull(files);

        string[] sources =
        [
            Plain(registrationText),
            .. files.Select(file => Plain(file.Text)),
            .. requirementText is null ? Array.Empty<string>() : [Plain(requirementText)],
        ];
        return ConfidenceRules.QuotedPassages(evidence ?? string.Empty)
            .Where(passage => !sources.Any(source => HoldsLoosely(source, Plain(passage))))
            .Distinct(StringComparer.Ordinal)
            .ToArray();
    }

    /// <summary>The passages of an evidence text: what stands in double quotes, or the whole
    /// text when nothing does. A judge that gives the words of a file without quotation marks
    /// still gave the words of the file.</summary>
    private static IReadOnlyList<string> Passages(string? evidence)
    {
        var quoted = ConfidenceRules.QuotedPassages(evidence ?? string.Empty);
        if (quoted.Count > 0)
        {
            return quoted;
        }

        var whole = (evidence ?? string.Empty).Trim();
        return whole.Length == 0 ? [] : [whole];
    }

    /// <summary>True when the source holds the passage word for word, each piece of it when the
    /// passage leaves words out with an ellipsis.</summary>
    private static bool Holds(string source, string passage)
    {
        var pieces = Ellipsis.Split(passage)
            .Select(piece => piece.Trim(' ', '.', ',', ';', ':'))
            .Where(piece => piece.Length > 0)
            .ToArray();
        return pieces.Length > 0 && pieces.All(piece => ConfidenceRules.QuotesVerbatim(piece, source));
    }

    /// <summary>True when the source holds each piece of the passage as its own words: as given,
    /// without a label in front, or with the other case for its first letter.</summary>
    private static bool HoldsLoosely(string source, string passage)
    {
        var pieces = Ellipsis.Split(passage)
            .Select(piece => piece.Trim(' ', '.', ',', ';', ':'))
            .Where(piece => piece.Length > 0)
            .ToArray();
        return pieces.Length > 0 && pieces.All(piece => Candidates(piece).Any(candidate => ConfidenceRules.QuotesVerbatim(candidate, source)));
    }

    private static IEnumerable<string> Candidates(string piece)
    {
        var unlabelled = Label.Replace(piece, string.Empty).Trim(' ', '.', ',', ';', ':');
        foreach (var text in new[] { piece, unlabelled }.Where(text => text.Length > 0).Distinct(StringComparer.Ordinal))
        {
            yield return text;
            yield return char.IsUpper(text[0]) ? char.ToLowerInvariant(text[0]) + text[1..] : char.ToUpperInvariant(text[0]) + text[1..];
        }
    }

    /// <summary>A text with plain quotes and apostrophes for typographic ones.</summary>
    private static string Plain(string text) =>
        text.Replace('’', '\'').Replace('‘', '\'').Replace('“', '"').Replace('”', '"');
}

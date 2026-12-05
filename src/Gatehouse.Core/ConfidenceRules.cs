using System.Text.RegularExpressions;

namespace Gatehouse.Core;

public sealed record EnforcedFinding(ModelFinding Finding, string? AdjustedBecause);

/// <summary>
/// The written confidence rules, enforced in code so the model cannot award itself trust
/// (spoke-design decision 5). "Unable to determine" is always low, because confidence in a
/// finding built on nothing is not a thing. High requires the source's own words:
///
/// * the whole evidence is the registration's words (whitespace normalized), as before; or
/// * every passage the evidence quotes, in straight or curly double quotes, is the registration's
///   or the requirement's own words (a passage may leave words out with an ellipsis; each piece
///   must then be verbatim), and at least one passage of three words or more is the
///   registration's. Case stays significant.
///
/// For "not applicable" that passage of three words may be the requirement's own words instead,
/// which show it places no obligation on this system (a definition, a scope statement, an
/// obligation of the department): a not applicable finding often has nothing in the registration
/// to quote. Until 9 Nov 2026 the whole evidence string had to be one verbatim substring of the
/// registration, so a judge that wrote "The registration says: \"...\"" never kept a high, and every
/// finding of every card ended medium or low: confidence carried no signal (findings F15).
/// </summary>
public static class ConfidenceRules
{
    /// <summary>The shortest quoted passage that can carry a high finding on its own.</summary>
    public const int SubstantialQuoteWords = 3;

    /// <summary>Why a high does not stand when a quoted passage is not the registration's own words.</summary>
    public const string NotVerbatim = "high confidence requires every quoted passage to be the registration's own words";

    /// <summary>The same for a finding that was judged with the text files of the card
    /// (assessment-v15 on): a passage may be the words of a file that was read.</summary>
    public const string NotVerbatimWithFiles =
        "high confidence requires every quoted passage to be the words of the registration or of a file that was read";

    /// <summary>The same for a not applicable finding, which may quote the requirement.</summary>
    public const string NotVerbatimForNotApplicable =
        "high confidence requires every quoted passage to be the registration's or the requirement's own words";

    private static readonly Regex Whitespace = new(@"\s+", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex QuotedPassage =
        new("\"([^\"]+)\"|“([^”]+)”", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex Ellipsis = new(@"\.\.\.|…", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    public static EnforcedFinding Enforce(ModelFinding finding, string registrationText, string? requirementText = null)
    {
        ArgumentNullException.ThrowIfNull(finding);
        ArgumentNullException.ThrowIfNull(registrationText);

        if (finding.Result == FindingResults.UnableToDetermine && finding.Confidence != ConfidenceLevels.Low)
        {
            return new EnforcedFinding(
                finding with { Confidence = ConfidenceLevels.Low },
                "unable to determine is always low confidence");
        }

        if (finding.Confidence == ConfidenceLevels.High && !EvidenceIsVerbatim(finding, registrationText, requirementText))
        {
            return new EnforcedFinding(
                finding with { Confidence = ConfidenceLevels.Medium },
                finding.Result == FindingResults.NotApplicable ? NotVerbatimForNotApplicable : NotVerbatim);
        }

        return new EnforcedFinding(finding, null);
    }

    /// <summary>True when the finding's evidence is the source's own words, by the rule above.</summary>
    public static bool EvidenceIsVerbatim(ModelFinding finding, string registrationText, string? requirementText = null)
    {
        ArgumentNullException.ThrowIfNull(finding);
        ArgumentNullException.ThrowIfNull(registrationText);

        var notApplicable = finding.Result == FindingResults.NotApplicable;
        bool InRegistration(string text) => QuotesVerbatim(text, registrationText);
        bool InRequirement(string text) => requirementText is not null && QuotesVerbatim(text, requirementText);

        var evidence = finding.Evidence ?? "";
        if (InRegistration(evidence) || (notApplicable && InRequirement(evidence)))
        {
            return true;
        }

        var pieces = QuotedPassages(evidence)
            .SelectMany(passage => Ellipsis.Split(passage))
            .Select(Trim)
            .Where(piece => piece.Length > 0)
            .ToArray();
        if (pieces.Length == 0 || !pieces.All(piece => InRegistration(piece) || InRequirement(piece)))
        {
            return false;
        }

        // The finding must rest on the registration's own words; a not applicable finding may
        // rest on the requirement's instead.
        return pieces.Any(piece => Words(piece) >= SubstantialQuoteWords
            && (InRegistration(piece) || (notApplicable && InRequirement(piece))));
    }

    /// <summary>The passages the evidence quotes, in straight or curly double quotes, whitespace
    /// normalized, with the punctuation a writer adds at either end taken off.</summary>
    public static IReadOnlyList<string> QuotedPassages(string evidence) =>
        QuotedPassage.Matches(evidence ?? "")
            .Select(match => match.Groups[1].Success ? match.Groups[1].Value : match.Groups[2].Value)
            .Select(Trim)
            .Where(passage => passage.Length > 0)
            .ToArray();

    /// <summary>True when the text, whitespace normalized, is a substring of the source, whitespace
    /// normalized. Case stays significant: verbatim means the source's own words, not a retelling.</summary>
    public static bool QuotesVerbatim(string evidence, string registrationText)
    {
        var quote = Normalize(evidence);
        if (quote.Length == 0)
        {
            return false;
        }

        return Normalize(registrationText).Contains(quote, StringComparison.Ordinal);
    }

    private static string Trim(string text) => Normalize(text).Trim(' ', '.', ',', ';', ':');

    private static int Words(string text) => text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;

    private static string Normalize(string text) => Whitespace.Replace(text, " ").Trim();
}

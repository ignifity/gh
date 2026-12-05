using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Gatehouse.Core.Drafting;

namespace Gatehouse.Core.Registration;

/// <summary>
/// The second ask of a draft registration. When code refuses a quote of the first answer, and the
/// prompt file holds a second ask, the hub asks the model once more, and never more than that. The
/// second answer is used only when it is in the schema. Then code builds the answer that stands:
/// the first answer, with the quotes of each field that had a refused quote taken from the same
/// field of the second, but only where that field has the same status and the same text as in the
/// first, and some quote. A sentence not followed that was refused is taken from the same place of
/// the second list, but only where both lists are as long. A refused field or sentence that does
/// not meet that keeps its first quotes, and is named as not mended.
///
/// Every other word is the first answer's, so nothing but the quotes of those fields can change,
/// and a quote never moves onto a text it was not written for. The answer that stands is checked
/// again like any answer. When the second answer is not used, the first stands, and one of the
/// sentences here says why. Code chooses the sentence: no word of the model is in it.
/// </summary>
public static class RegistrationSecondAsk
{
    public const string ContentFilter = "the content filter blocked the second ask";
    public const string Refusal = "the model refused the second ask";
    public const string NoAnswer = "the model gave no second answer";
    public const string NotInSchema = "the second answer is not in the schema";

    /// <summary>Every sentence that can say why a second answer was not taken.</summary>
    public static readonly IReadOnlyList<string> Sentences = [ContentFilter, Refusal, NoAnswer, NotInSchema];

    private const string NotFollowed = "notFollowed";

    private static readonly JsonSerializerOptions Written = new()
    {
        // The answer stays readable as the model wrote it: letters such as é are not escaped.
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>Every quote of a draft that has the problem quote-not-in-source, field by field in
    /// the order of <see cref="RegistrationDraftChecks.FieldsOf"/>, then the sentences not followed,
    /// and quote by quote in the order of the field. The draft is JSON in the schema.</summary>
    public static IReadOnlyList<RegistrationRefusedQuote> RefusedQuotes(JsonElement draft, string source)
    {
        ArgumentNullException.ThrowIfNull(source);
        var refused = new List<RegistrationRefusedQuote>();
        foreach (var (where, fact) in RegistrationDraftChecks.FieldsOf(draft))
        {
            refused.AddRange(fact.GetProperty("quotes").EnumerateArray().Select(quote => quote.GetString()!)
                .Where(quote => Stranger(quote, source)).Select(quote => new RegistrationRefusedQuote(where, quote)));
        }

        var number = 0;
        foreach (var sentence in draft.GetProperty(NotFollowed).EnumerateArray().Select(quote => quote.GetString()!))
        {
            number++;
            if (Stranger(sentence, source))
            {
                refused.Add(new RegistrationRefusedQuote(NotFollowedAt(number), sentence));
            }
        }

        return refused;
    }

    /// <summary>
    /// The refused fields and sentences whose quotes the second answer cannot give, in the order of
    /// the draft: the field of the second has another status, another text, or no quote that says
    /// something; or the second list of sentences not followed is not as long as the first, or its
    /// sentence at that place says nothing. Both are JSON in the schema. A pure function.
    /// </summary>
    public static IReadOnlyList<string> NotMended(JsonElement first, JsonElement second, IReadOnlySet<string> refused)
    {
        ArgumentNullException.ThrowIfNull(refused);
        var notMended = new List<string>();
        foreach (var (where, fact) in RegistrationDraftChecks.FieldsOf(first))
        {
            if (!refused.Contains(where))
            {
                continue;
            }

            var other = FieldAt(second, where);
            if (!SameWords(fact, other) || other.GetProperty("quotes").EnumerateArray().All(quote => WordForWord.SaysNothing(quote.GetString()!)))
            {
                notMended.Add(where);
            }
        }

        var firstSentences = SentencesOf(first);
        var secondSentences = SentencesOf(second);
        for (var at = 0; at < firstSentences.Count; at++)
        {
            var where = NotFollowedAt(at + 1);
            if (refused.Contains(where)
                && (firstSentences.Count != secondSentences.Count || WordForWord.SaysNothing(secondSentences[at])))
            {
                notMended.Add(where);
            }
        }

        return notMended;
    }

    /// <summary>
    /// Whether the second answer differs from the first outside the quotes of the refused fields
    /// and sentences: the outcome, its reason, a status, a text, a quote of another field, or the
    /// sentences not followed. Code ignores all of that, and the evidence says that it was there.
    /// </summary>
    public static bool ChangedElsewhere(JsonElement first, JsonElement second, IReadOnlySet<string> refused)
    {
        ArgumentNullException.ThrowIfNull(refused);
        if (Text(first, "outcome") != Text(second, "outcome") || Text(first, "outcomeReason") != Text(second, "outcomeReason"))
        {
            return true;
        }

        foreach (var (where, fact) in RegistrationDraftChecks.FieldsOf(first))
        {
            var other = FieldAt(second, where);
            if (!SameWords(fact, other) || (!refused.Contains(where) && !SameQuotes(fact, other)))
            {
                return true;
            }
        }

        var firstSentences = SentencesOf(first);
        var secondSentences = SentencesOf(second);
        return firstSentences.Count != secondSentences.Count
               || Enumerable.Range(0, firstSentences.Count).Any(at =>
                   !refused.Contains(NotFollowedAt(at + 1)) && firstSentences[at] != secondSentences[at]);
    }

    /// <summary>
    /// The answer that stands after a second ask, as JSON text written by code: the first answer,
    /// with the quotes of each refused field replaced by the quotes of the same field of the second
    /// answer, and each refused sentence not followed by the sentence at the same place of the
    /// second, except for those <see cref="NotMended"/> names, which keep their first words. Code
    /// finds the refused fields itself, from the first answer and the source, so a caller cannot
    /// widen them. Both answers are JSON in the schema. Null when either answer cannot be written
    /// again as JSON, such as an object that names one key twice, or lacks a field of the schema.
    /// A pure function.
    /// </summary>
    public static RegistrationMended? Mended(JsonElement first, JsonElement second, string source)
    {
        ArgumentNullException.ThrowIfNull(source);

        // A key named twice: the check of the schema lets it pass, and which of the two a reader
        // takes is not the same for every reader. Code builds nothing on such an answer.
        if (NamesAKeyTwice(first) || NamesAKeyTwice(second))
        {
            return null;
        }

        try
        {
            var refused = RefusedQuotes(first, source).Select(quote => quote.Where).ToHashSet(StringComparer.Ordinal);
            var notMended = NotMended(first, second, refused);
            var mended = JsonNode.Parse(first.GetRawText())!.AsObject();
            foreach (var (where, _) in RegistrationDraftChecks.FieldsOf(first))
            {
                if (refused.Contains(where) && !notMended.Contains(where))
                {
                    NodeAt(mended, where)["quotes"] = JsonNode.Parse(FieldAt(second, where).GetProperty("quotes").GetRawText());
                }
            }

            var sentences = mended[NotFollowed]!.AsArray();
            var others = SentencesOf(second);
            for (var at = 0; at < sentences.Count; at++)
            {
                var where = NotFollowedAt(at + 1);
                if (refused.Contains(where) && !notMended.Contains(where))
                {
                    sentences[at] = JsonValue.Create(others[at]);
                }
            }

            return new RegistrationMended(mended.ToJsonString(Written), notMended);
        }
        catch (Exception problem) when (problem is ArgumentException or JsonException or InvalidOperationException or KeyNotFoundException)
        {
            return null;
        }
    }

    private static string NotFollowedAt(int number) => $"{NotFollowed}[{number.ToString(CultureInfo.InvariantCulture)}]";

    private static bool Stranger(string quote, string source) => !WordForWord.SaysNothing(quote) && !WordForWord.Holds(source, quote);

    private static string? Text(JsonElement draft, string name) => draft.GetProperty(name).GetString();

    private static List<string> SentencesOf(JsonElement draft) =>
        [.. draft.GetProperty(NotFollowed).EnumerateArray().Select(sentence => sentence.GetString()!)];

    private static bool SameWords(JsonElement one, JsonElement two) =>
        one.GetProperty("status").GetString() == two.GetProperty("status").GetString()
        && one.GetProperty("text").GetString() == two.GetProperty("text").GetString();

    private static bool SameQuotes(JsonElement one, JsonElement two) =>
        one.GetProperty("quotes").EnumerateArray().Select(quote => quote.GetString())
            .SequenceEqual(two.GetProperty("quotes").EnumerateArray().Select(quote => quote.GetString()), StringComparer.Ordinal);

    // The field a place names: title, intendedUse, riskTier, or facts.<id>.
    private static JsonElement FieldAt(JsonElement draft, string where) =>
        where.StartsWith("facts.", StringComparison.Ordinal)
            ? draft.GetProperty("facts").GetProperty(where["facts.".Length..])
            : draft.GetProperty(where);

    private static JsonObject NodeAt(JsonObject draft, string where) =>
        where.StartsWith("facts.", StringComparison.Ordinal)
            ? draft["facts"]![where["facts.".Length..]]!.AsObject()
            : draft[where]!.AsObject();

    private static bool NamesAKeyTwice(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.Object => element.EnumerateObject().GroupBy(property => property.Name, StringComparer.Ordinal).Any(names => names.Count() > 1)
                                || element.EnumerateObject().Any(property => NamesAKeyTwice(property.Value)),
        JsonValueKind.Array => element.EnumerateArray().Any(NamesAKeyTwice),
        _ => false,
    };
}

/// <summary>The answer that stands after a second ask, written by code, and the refused fields
/// and sentences that kept their first words.</summary>
public sealed record RegistrationMended(string Text, IReadOnlyList<string> NotMended);

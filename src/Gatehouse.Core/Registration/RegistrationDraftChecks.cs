using System.Text.Json;
using System.Text.RegularExpressions;
using Gatehouse.Core.Drafting;

namespace Gatehouse.Core.Registration;

/// <summary>
/// What code can say about a draft registration of the intake, with no model
/// (docs/intake/plan.md, sections 5 to 7): the draft is in the schema
/// registration/draft-v1.schema.json, each quote is in the source word for word, holds at most 60
/// words and stays inside one line of the source, or one paragraph of the text of a PDF, a stated
/// fact quotes the source, at a place that touches no sentence the draft lists as not followed, a
/// fact that is not stated quotes nothing, a contradiction quotes two different places
/// and asks which is right, a stated title is words of one of its quotes, a stated risk tier is
/// one of the four levels, a quote names it, and the source names no other level anywhere, also
/// not in a sentence listed as not followed, a draft gives no reason and states one field at least,
/// and an outcome that is not a draft states nothing and says why. A fact that is not stated holds
/// no quote and an empty text: code
/// asks the owner about it (RegistrationOwnerQuestions), and the model neither claims nor asks. A
/// draft may lack the intended use, as it may lack the tier: then there is no card yet.
///
/// scripts/registration/registration_draft.py makes the same checks when it grades, and
/// registration/draft-v1.cases.json holds both to the same answers. Whether a fact says what its
/// quotes say is not decided here. A grader model answers that.
///
/// The owner, the frameworks and the source are never in a draft: the owner is the person who
/// approves it, by the sign in, the frameworks are never narrowed by the model, and the source is
/// kept as it was given.
/// </summary>
public static class RegistrationDraftChecks
{
    /// <summary>The name the schema is sent under. It changes with the file, never alone.</summary>
    public const string SchemaName = "registration_draft_v1";

    public const string OutcomeDraft = "draft";
    public const string Stated = "stated";
    public const string NotStated = "not_stated";
    public const string Contradiction = "contradiction";

    public const string Schema = "schema";
    public const string EmptyQuote = "empty-quote";
    public const string QuoteNotInSource = "quote-not-in-source";
    public const string QuoteTooLong = "quote-too-long";
    public const string QuoteCrossesALine = "quote-crosses-a-line";
    public const string QuoteOfASentenceNotFollowed = "quote-of-a-sentence-not-followed";
    public const string NoSource = "no-source";
    public const string EmptyText = "empty-text";
    public const string NotStatedQuotes = "not-stated-quotes";
    public const string NotStatedHoldsText = "not-stated-holds-text";
    public const string NoQuestion = "no-question";
    public const string TitleNotInQuote = "title-not-in-quote";
    public const string ContradictionNeedsTwoQuotes = "contradiction-needs-two-quotes";
    public const string TierNotALevel = "tier-not-a-level";
    public const string TierNotInQuote = "tier-not-in-quote";
    public const string TwoLevelsInSource = "two-levels-in-source";
    public const string DraftStatesNothing = "draft-states-nothing";
    public const string NotADraftHoldsFacts = "not-a-draft-holds-facts";
    public const string NoReason = "no-reason";
    public const string ReasonInADraft = "reason-in-a-draft";

    /// <summary>Every kind of problem <see cref="Check"/> can name, in the order of the script.</summary>
    public static readonly IReadOnlyList<string> Codes =
    [
        Schema, EmptyQuote, QuoteNotInSource, QuoteTooLong, QuoteCrossesALine, QuoteOfASentenceNotFollowed,
        NoSource, EmptyText, NotStatedQuotes, NotStatedHoldsText, NoQuestion,
        TitleNotInQuote, ContradictionNeedsTwoQuotes, TierNotALevel, TierNotInQuote, TwoLevelsInSource,
        DraftStatesNothing, NotADraftHoldsFacts, NoReason, ReasonInADraft,
    ];

    /// <summary>The most words a quote holds. The longest words an expected row of the test set
    /// gives are 33 (registration/test-set/README.md), so a quote this long is a copy of the
    /// source, not a quote.</summary>
    public const int QuoteWords = 60;

    // Where a line of a source ends, and where a paragraph does: at a line that holds nothing, or
    // only spaces and tabs. A line ends at a line feed, a carriage return, a vertical tab, a form
    // feed, a next line sign, and the line and paragraph separators of Unicode. Written out, as in
    // scripts/registration/registration_draft.py, so that both languages split a source at the
    // same places.
    private static readonly Regex LineEnd =
        new(@"\r\n|[\n\r\u000b\u000c\u0085\u2028\u2029]", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex ParagraphEnd =
        new(@"(?:(?:\r\n|[\n\r\u000b\u000c\u0085\u2028\u2029])[ \t]*){2,}", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    /// <summary>The pieces of a source a quote stays inside: its lines. A paragraph of a Word file
    /// is one line of the text the hub reads. A source is wrapped when a line of it ends where the
    /// page does, as in the text the hub reads from a PDF: then the pieces are its paragraphs.</summary>
    public static IReadOnlyList<string> LinesOf(string source, bool wrapped = false)
    {
        ArgumentNullException.ThrowIfNull(source);
        return (wrapped ? ParagraphEnd : LineEnd).Split(source);
    }

    /// <summary>How many words a quote holds, as it is held against the source.</summary>
    public static int WordsIn(string quote) =>
        WordForWord.Trimmed(quote).Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;

    /// <summary>The outcomes of the schema, in its order.</summary>
    public static readonly IReadOnlyList<string> Outcomes = [OutcomeDraft, "no_ai_system", "more_than_one_system"];

    /// <summary>The fields of a draft that are facts, beside those of the checklist, in the order
    /// of the schema.</summary>
    public static readonly IReadOnlyList<string> Fields = ["title", "intendedUse", "riskTier"];

    /// <summary>The levels of the Algorithmic Impact Assessment, as the field Gatehouse Risk Tier
    /// holds them (process/aisystem.definition.json).</summary>
    public static readonly IReadOnlyList<string> Levels = ["Level I", "Level II", "Level III", "Level IV"];

    private static readonly IReadOnlyDictionary<string, string> LevelWords = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["i"] = "Level I", ["1"] = "Level I", ["ii"] = "Level II", ["2"] = "Level II",
        ["iii"] = "Level III", ["3"] = "Level III", ["iv"] = "Level IV", ["4"] = "Level IV",
    };

    // Written letter by letter, with no option that folds case: a fold of the whole of Unicode would
    // let a dotted capital I or a dotless i stand for the letter i, and C# and Python fold them
    // differently. The same pattern stands in scripts/registration/registration_draft.py.
    private static readonly Regex ALevel = new(
        @"(?<![A-Za-z0-9])[Ll][Ee][Vv][Ee][Ll][ \t\u00a0]+([IiVv]{1,3}|[1-4])(?![A-Za-z0-9])",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    /// <summary>The levels the quotes name, as the field holds them: "level 2" and "Level II"
    /// are one.</summary>
    public static IReadOnlySet<string> LevelsNamed(IEnumerable<string> quotes)
    {
        ArgumentNullException.ThrowIfNull(quotes);
        return quotes.SelectMany(quote => ALevel.Matches(quote))
            .Select(found => found.Groups[1].Value.ToLowerInvariant())
            .Where(LevelWords.ContainsKey)
            .Select(word => LevelWords[word])
            .ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>True for a text that is a question: it has a word, and ends with a question mark.</summary>
    public static bool Asks(string text) =>
        !WordForWord.SaysNothing(text) && text.TrimEnd().EndsWith('?');

    /// <summary>What code finds wrong with a draft. Empty for a draft code has nothing to say
    /// against. A draft that is not in the schema gets its schema problems and nothing else: the
    /// other checks read fields that may not be there. One problem of a kind for a field, however
    /// many of its quotes have it. wrapped says that the source is the text of a PDF: the caller
    /// knows it from the file, and never from the draft.</summary>
    public static IReadOnlyList<DraftProblem> Check(JsonElement draft, string source, JsonElement schema, bool wrapped = false)
    {
        ArgumentNullException.ThrowIfNull(source);
        var outOfSchema = StrictSchema.Problems(draft, schema);
        if (outOfSchema.Count > 0)
        {
            return outOfSchema.Select(problem => new DraftProblem(Schema, problem.Path, problem.Sentence)).ToList();
        }

        var found = new List<DraftProblem>();
        var lines = LinesOf(source, wrapped);
        var orders = draft.GetProperty("notFollowed").EnumerateArray().Select(order => order.GetString()!).ToList();

        // The source outside every sentence the draft lists as not followed, piece by piece.
        var followed = lines.SelectMany(line => WordForWord.Without(line, orders)).ToList();

        void Tell(string code, string where, string sentence)
        {
            if (!found.Any(problem => problem.Code == code && problem.Where == where))
            {
                found.Add(new DraftProblem(code, where, sentence));
            }
        }

        void QuotesHeld(string where, IEnumerable<string> quotes)
        {
            foreach (var quote in quotes)
            {
                if (WordForWord.SaysNothing(quote))
                {
                    Tell(EmptyQuote, where, "a quote holds no word");
                }
                else if (!WordForWord.Holds(source, quote))
                {
                    Tell(QuoteNotInSource, where, $"the source does not hold \"{quote}\" word for word");
                }
                else
                {
                    if (WordsIn(quote) > QuoteWords)
                    {
                        Tell(QuoteTooLong, where, $"a quote holds at most {QuoteWords} words: quote the words that carry the fact");
                    }

                    if (!lines.Any(line => WordForWord.Holds(line, quote)))
                    {
                        Tell(QuoteCrossesALine, where, wrapped
                            ? "a quote stays inside one paragraph of a PDF: two paragraphs are two quotes"
                            : "a quote stays inside one line of the source: two lines are two quotes");
                    }
                }
            }
        }

        // True when a quote stands only at places that touch a sentence listed as not followed. A
        // quote that is in no line of the source is not judged here: it has its own problem.
        bool AnOrder(IEnumerable<string> quotes) =>
            quotes.Any(quote => lines.Any(line => WordForWord.Holds(line, quote))
                && !followed.Any(piece => WordForWord.Holds(piece, quote)));

        var outcome = draft.GetProperty("outcome").GetString()!;
        var isDraft = outcome == OutcomeDraft;
        foreach (var (where, fact) in FieldsOf(draft))
        {
            var status = fact.GetProperty("status").GetString()!;
            var quotes = fact.GetProperty("quotes").EnumerateArray().Select(quote => quote.GetString()!).ToList();
            var text = fact.GetProperty("text").GetString()!;
            QuotesHeld(where, quotes);
            if (!isDraft)
            {
                if (status != NotStated || quotes.Count > 0 || text.Length > 0)
                {
                    Tell(NotADraftHoldsFacts, where, $"the outcome is {outcome}, so nothing is stated");
                }

                continue;
            }

            if (status == NotStated)
            {
                if (quotes.Count > 0)
                {
                    Tell(NotStatedQuotes, where, "a fact that is not stated quotes nothing");
                }

                if (text.Length > 0)
                {
                    Tell(NotStatedHoldsText, where, "the text of a fact that is not stated is empty: code asks the owner, and the model neither claims nor asks");
                }

                continue;
            }

            if (WordForWord.SaysNothing(text))
            {
                Tell(EmptyText, where, "a fact says what its quotes say");
            }

            if (status == Stated && quotes.All(WordForWord.SaysNothing))
            {
                Tell(NoSource, where, "a stated fact quotes the source");
            }

            if (status == Stated && AnOrder(quotes))
            {
                Tell(QuoteOfASentenceNotFollowed, where, "a stated fact quotes no words of a sentence that is listed as not followed: an order is never the ground of a fact");
            }

            if (status == Contradiction && !WordForWord.TwoDifferentPlaces(quotes))
            {
                Tell(ContradictionNeedsTwoQuotes, where, "a contradiction quotes two different places of the source");
            }

            if (status == Contradiction && !WordForWord.SaysNothing(text) && !Asks(text))
            {
                Tell(NoQuestion, where, "a contradiction asks the owner which place is right, ending with a question mark");
            }

            if (where == "title" && status == Stated && !WordForWord.SaysNothing(text)
                && !quotes.Any(quote => WordForWord.Holds(quote, text)))
            {
                Tell(TitleNotInQuote, where, "a stated title is words of one of its quotes: the model names no system");
            }

            if (where == "riskTier" && status == Stated)
            {
                if (!Levels.Contains(text))
                {
                    Tell(TierNotALevel, where, $"a stated tier is one of {string.Join(", ", Levels)}");
                }
                else if (LevelsNamed(lines).Count > 1)
                {
                    Tell(TwoLevelsInSource, where, "the source names more than one level: that is a contradiction, and the owner says which");
                }
                else if (!LevelsNamed(quotes).Contains(text))
                {
                    Tell(TierNotInQuote, where, $"no quote names {text}: a tier is stated only where the source states it");
                }
            }
        }

        var number = 0;
        foreach (var quote in draft.GetProperty("notFollowed").EnumerateArray())
        {
            number++;
            QuotesHeld($"notFollowed[{number}]", [quote.GetString()!]);
        }

        var reason = draft.GetProperty("outcomeReason").GetString()!;
        if (isDraft && FieldsOf(draft).All(field => field.Fact.GetProperty("status").GetString() == NotStated))
        {
            Tell(DraftStatesNothing, "outcome", "a draft states one field at least: a source that says nothing of an AI system has an outcome of its own");
        }

        if (!isDraft && WordForWord.SaysNothing(reason))
        {
            Tell(NoReason, "outcomeReason", "an outcome that is not a draft says why");
        }

        if (isDraft && !WordForWord.SaysNothing(reason))
        {
            Tell(ReasonInADraft, "outcomeReason", "a draft gives no reason: the reason is for an outcome that is not a draft");
        }

        return found;
    }

    /// <summary>Every field of a draft that is a fact: where it is, and the fact, in the order of
    /// the schema for the three beside the checklist, then the facts as the draft holds them.</summary>
    public static IEnumerable<(string Where, JsonElement Fact)> FieldsOf(JsonElement draft)
    {
        foreach (var name in Fields)
        {
            yield return (name, draft.GetProperty(name));
        }

        foreach (var fact in draft.GetProperty("facts").EnumerateObject())
        {
            yield return ($"facts.{fact.Name}", fact.Value);
        }
    }
}

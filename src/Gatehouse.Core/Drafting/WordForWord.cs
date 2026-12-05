using System.Text;

namespace Gatehouse.Core.Drafting;

/// <summary>
/// Whether a text holds a quote word for word, for a draft the model wrote from a source. The
/// same rule as scripts/drafting/word_for_word.py, which grades in the pipeline:
/// registration/word-for-word.cases.json holds both to one answer, row by row.
///
/// The same words in the same order, with the same letters, capitals and punctuation between
/// them. A run of whitespace is one space and a curly quotation mark is a straight one. Two
/// things are forgiven, because they change no word: the marks at either end of the quote, and
/// the case of its first letter. A quote starts and ends at the edge of a word, so "new" is not
/// held by "renewed". Three dots do not stand for words that were left out.
///
/// This is stricter than ConfidenceRules, which holds a passage of an assessment: that rule
/// reads letters and not whole words, and lets three dots leave words out.
/// </summary>
public static class WordForWord
{
    // The marks a writer adds at either end of a quote: a space, a full stop, a comma, a
    // semicolon, a colon, a quotation mark of either kind, and the two French ones.
    private const string EndMarks = " .,;:" + "\"'" + "\u00ab\u00bb";

    /// <summary>The text with every run of whitespace made one space, and curly marks made
    /// straight. Nothing else changes. Whitespace is what Python's str.split() takes as such:
    /// every sign with the Unicode property White_Space, and U+001C to U+001F.</summary>
    public static string Normalize(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var builder = new StringBuilder(text.Length);
        var pending = false;
        foreach (var rune in text.EnumerateRunes())
        {
            if (IsSpace(rune))
            {
                pending = builder.Length > 0;
                continue;
            }

            if (pending)
            {
                builder.Append(' ');
                pending = false;
            }

            builder.Append(rune.Value switch
            {
                0x2018 or 0x2019 => "'",
                0x201C or 0x201D => "\"",
                _ => rune.ToString(),
            });
        }

        return builder.ToString();
    }

    /// <summary>True for a text with no letter and no digit: empty, or only spaces and marks.</summary>
    public static bool SaysNothing(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        foreach (var rune in text.EnumerateRunes())
        {
            if (IsWordSign(rune))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>A quote as it is held against a text: normalized, without the marks a writer
    /// puts at either end.</summary>
    public static string Trimmed(string quote) => Normalize(quote).Trim(EndMarks.ToCharArray());

    /// <summary>True when the text holds the quote word for word.</summary>
    public static bool Holds(string text, string quote)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(quote);
        var words = Trimmed(quote);
        if (SaysNothing(words))
        {
            return false;
        }

        var source = Normalize(text);
        if (Found(source, words))
        {
            return true;
        }

        var first = Rune.GetRuneAt(words, 0);
        var rest = words[first.Utf16SequenceLength..];
        foreach (var other in new[] { Rune.ToLowerInvariant(first), Rune.ToUpperInvariant(first) })
        {
            if (other != first && Found(source, other + rest))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>True when two of the quotes are different places of a text: neither holds the
    /// other. The same sentence twice, or a sentence and a part of it, is one place. A part starts
    /// and ends at the edge of a word, as a quote does in its source: "Level I" is no part of
    /// "Level II", so the two levels of a source are two places. The case of a letter is not
    /// looked at here.</summary>
    public static bool TwoDifferentPlaces(IReadOnlyList<string> quotes)
    {
        ArgumentNullException.ThrowIfNull(quotes);
        var said = quotes.Where(quote => !SaysNothing(quote)).Select(quote => Trimmed(quote).ToLowerInvariant()).ToList();
        for (var one = 0; one < said.Count; one++)
        {
            for (var other = one + 1; other < said.Count; other++)
            {
                if (!Found(said[one], said[other]) && !Found(said[other], said[one]))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static bool Found(string source, string wanted) => PlacesOf(source, wanted).Any();

    // Every place where the source holds the words wanted, each from the edge of a word to the
    // edge of a word: where it starts and where it ends.
    private static IEnumerable<(int Start, int End)> PlacesOf(string source, string wanted)
    {
        var firstIsWord = IsWordSign(Rune.GetRuneAt(wanted, 0));
        var lastIsWord = IsWordSign(RuneBefore(wanted, wanted.Length));
        var at = source.IndexOf(wanted, StringComparison.Ordinal);
        while (at >= 0)
        {
            var end = at + wanted.Length;
            var startsAWord = at == 0 || !(firstIsWord && IsWordSign(RuneBefore(source, at)));
            var endsAWord = end == source.Length || !(lastIsWord && IsWordSign(RuneFrom(source, end)));
            if (startsAWord && endsAWord)
            {
                yield return (at, end);
            }

            at = at + 1 < source.Length ? source.IndexOf(wanted, at + 1, StringComparison.Ordinal) : -1;
        }
    }

    /// <summary>Every place where the text holds the quote word for word, by the rules of
    /// <see cref="Holds"/>: where it starts and ends in <see cref="Normalize"/> of the text, in
    /// the order of the text. scripts/drafting/word_for_word.py has the same as places().</summary>
    public static IReadOnlyList<(int Start, int End)> Places(string text, string quote)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(quote);
        var words = Trimmed(quote);
        if (SaysNothing(words))
        {
            return [];
        }

        var source = Normalize(text);
        var first = Rune.GetRuneAt(words, 0);
        var rest = words[first.Utf16SequenceLength..];
        var wanted = new List<string> { words };
        foreach (var other in new[] { Rune.ToLowerInvariant(first), Rune.ToUpperInvariant(first) })
        {
            if (other != first && !wanted.Contains(other + rest, StringComparer.Ordinal))
            {
                wanted.Add(other + rest);
            }
        }

        return wanted.SelectMany(one => PlacesOf(source, one)).Order().ToList();
    }

    /// <summary>What is left of a text when every place of every quote is cut out: the pieces
    /// between the cuts, normalized, in the order of the text. A piece that says nothing is left
    /// out. A quote that one of these pieces holds stands at a place of the text that touches
    /// none of the quotes cut out. scripts/drafting/word_for_word.py has the same as without().</summary>
    public static IReadOnlyList<string> Without(string text, IEnumerable<string> quotes)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(quotes);
        var source = Normalize(text);
        var pieces = new List<string>();
        var at = 0;
        foreach (var (start, end) in quotes.SelectMany(quote => Places(text, quote)).Order())
        {
            if (start > at)
            {
                pieces.Add(source[at..start]);
            }

            at = Math.Max(at, end);
        }

        pieces.Add(source[at..]);
        return pieces.Where(piece => !SaysNothing(piece)).Select(piece => piece.Trim(' ')).ToList();
    }

    // A letter or a number of any script: what Python's str.isalnum() takes as such.
    private static bool IsWordSign(Rune rune) => Rune.IsLetter(rune) || Rune.IsNumber(rune);

    private static bool IsSpace(Rune rune) => Rune.IsWhiteSpace(rune) || rune.Value is >= 0x1C and <= 0x1F;

    // The sign that ends just before the index. Half of a pair that lost its other half is
    // read as the sign that stands for what cannot be read, which is no letter.
    private static Rune RuneBefore(string text, int index)
    {
        if (index >= 2 && char.IsLowSurrogate(text[index - 1]) && char.IsHighSurrogate(text[index - 2]))
        {
            return new Rune(text[index - 2], text[index - 1]);
        }

        return Rune.TryCreate(text[index - 1], out var rune) ? rune : Rune.ReplacementChar;
    }

    private static Rune RuneFrom(string text, int index) =>
        Rune.TryGetRuneAt(text, index, out var rune) ? rune : Rune.ReplacementChar;
}

using System.Text.Json;
using Gatehouse.Core.Drafting;

namespace Gatehouse.Core.Registration;

/// <summary>
/// The description of a card, written by code from a draft registration. Decided on 30 November
/// 2026 (docs/intake/plan.md, section 5): the quotes of the source only, under a label of code for
/// each fact, and no text of the model. The intended use is the one text of the model on a card,
/// in a field of its own, and the title and the tier have theirs.
/// scripts/registration/registration_draft.py has the same as description_of(), and the cases of
/// registration/draft-v1.cases.json that give a description hold both to the same text.
/// </summary>
public static class RegistrationDescription
{
    /// <summary>For each fact of the checklist the draft states, in the order of the checklist:
    /// the label of the fact and a colon on one line, then each of its quotes on a line of its
    /// own, after "- " and in quotation marks, and an empty line between two facts. A quote is
    /// normalized as it is when it is held against the source: every run of whitespace is one
    /// space, so a quote is one line and starts no line of its own, and curly marks are straight.
    /// A quote that says nothing, or that the fact already holds, is left out. Only a stated fact
    /// is written. A fact that is not stated adds nothing, and a contradiction adds nothing
    /// either: it states nothing, it may quote a sentence that was not followed, and two places
    /// under one label would read as two facts. RegistrationOwnerQuestions.LacksForACard names
    /// it, so no card is made while it stands. An outcome that is not a draft has no
    /// description. For a draft code finds nothing in.</summary>
    public static string Of(JsonElement draft, JsonElement checklist)
    {
        if (draft.GetProperty("outcome").GetString() != RegistrationDraftChecks.OutcomeDraft)
        {
            return string.Empty;
        }

        var facts = draft.GetProperty("facts");
        var blocks = new List<string>();
        foreach (var fact in checklist.GetProperty("facts").EnumerateArray())
        {
            var held = facts.GetProperty(fact.GetProperty("id").GetString()!);
            if (held.GetProperty("status").GetString() != RegistrationDraftChecks.Stated)
            {
                continue;
            }

            var quotes = new List<string>();
            foreach (var quote in held.GetProperty("quotes").EnumerateArray())
            {
                var line = WordForWord.Normalize(quote.GetString()!);
                if (!WordForWord.SaysNothing(line) && !quotes.Contains(line, StringComparer.Ordinal))
                {
                    quotes.Add(line);
                }
            }

            if (quotes.Count > 0)
            {
                blocks.Add(string.Join("\n", quotes.Select(quote => $"- \"{quote}\"").Prepend(fact.GetProperty("label").GetString() + ":")));
            }
        }

        return string.Join("\n\n", blocks);
    }
}

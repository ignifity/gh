using System.Text.Json;

namespace Gatehouse.Core.Registration;

/// <summary>What code asks the owner about one field of a draft registration. Kind says what the
/// owner does: answer a field that is not stated, check a stated one against its quotes, or choose
/// between the places of a contradiction.</summary>
public sealed record RegistrationQuestion(string Where, string Kind, IReadOnlyList<string> Quotes, IReadOnlyList<string> Questions);

/// <summary>
/// The questions to the owner of a draft registration, and what a draft still lacks for a card.
/// Decided on 30 November 2026 (docs/intake/plan.md, section 6): code, not the model, asks the
/// owner, with the questions of registration/checklist.json. A fact is stated as soon as the source
/// states one part of it, so a stated fact shows its quotes beside every part, to check.
/// scripts/registration/registration_draft.py has the same as owner_questions() and
/// lacks_for_a_card(). Both are for a draft code finds nothing in.
/// </summary>
public static class RegistrationOwnerQuestions
{
    public const string Answer = "answer";
    public const string Check = "check";
    public const string Choose = "choose";

    /// <summary>The questions of the checklist for every field of a draft, in the order of the
    /// schema: one for each of the three fields beside the facts, and the parts of each fact.</summary>
    public static IReadOnlyList<(string Where, IReadOnlyList<string> Questions)> QuestionsOf(JsonElement checklist)
    {
        var asked = new List<(string Where, IReadOnlyList<string> Questions)>();
        var fields = checklist.GetProperty("fields");
        foreach (var name in RegistrationDraftChecks.Fields)
        {
            asked.Add((name, [fields.GetProperty(name).GetString()!]));
        }

        foreach (var fact in checklist.GetProperty("facts").EnumerateArray())
        {
            asked.Add(($"facts.{fact.GetProperty("id").GetString()}", fact.GetProperty("parts").EnumerateArray().Select(part => part.GetString()!).ToList()));
        }

        return asked;
    }

    /// <summary>What code asks the owner about a draft, field by field in the order of the schema.
    /// A field that is not stated: every question of the checklist for it, to answer. A stated
    /// field: its quotes and the same questions, to check. A contradiction: its quotes and the one
    /// question of code for a contradiction, to choose. Every question is the words of the
    /// checklist, and no text of the model is in what this gives, so a sentence of a source cannot
    /// reach the owner as a question. An outcome that is not a draft asks nothing.</summary>
    public static IReadOnlyList<RegistrationQuestion> Ask(JsonElement draft, JsonElement checklist)
    {
        if (draft.GetProperty("outcome").GetString() != RegistrationDraftChecks.OutcomeDraft)
        {
            return [];
        }

        var asked = QuestionsOf(checklist).ToDictionary(one => one.Where, one => one.Questions, StringComparer.Ordinal);
        var found = new List<RegistrationQuestion>();
        foreach (var (where, fact) in RegistrationDraftChecks.FieldsOf(draft))
        {
            var status = fact.GetProperty("status").GetString();
            var quotes = fact.GetProperty("quotes").EnumerateArray().Select(quote => quote.GetString()!).ToList();
            found.Add(status switch
            {
                RegistrationDraftChecks.NotStated => new RegistrationQuestion(where, Answer, [], asked[where]),
                RegistrationDraftChecks.Stated => new RegistrationQuestion(where, Check, quotes, asked[where]),
                _ => new RegistrationQuestion(where, Choose, quotes, [checklist.GetProperty("contradiction").GetString()!]),
            });
        }

        return found;
    }

    /// <summary>What stands between a draft and a card, as the names of its fields: the three
    /// beside the facts in the order of the schema, then the facts in the order the draft holds
    /// them. The title, the intended use and the risk tier where the draft does not state
    /// them (process/aisystem.definition.json requires the last two, and every work item has a
    /// title). And every fact of the checklist that is a contradiction: the owner has not chosen,
    /// and the description leaves a contradiction out, so a card made now would lose that fact
    /// without a word. A fact that is not stated stops no card. Empty when a card can be made. An
    /// outcome that is not a draft lacks its outcome.</summary>
    public static IReadOnlyList<string> LacksForACard(JsonElement draft)
    {
        if (draft.GetProperty("outcome").GetString() != RegistrationDraftChecks.OutcomeDraft)
        {
            return ["outcome"];
        }

        return RegistrationDraftChecks.Fields
            .Where(name => draft.GetProperty(name).GetProperty("status").GetString() != RegistrationDraftChecks.Stated)
            .Concat(draft.GetProperty("facts").EnumerateObject()
                .Where(fact => fact.Value.GetProperty("status").GetString() == RegistrationDraftChecks.Contradiction)
                .Select(fact => $"facts.{fact.Name}"))
            .ToList();
    }
}

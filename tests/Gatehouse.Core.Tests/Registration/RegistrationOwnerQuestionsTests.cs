using System.Text.Json;
using Gatehouse.Core.Registration;
using Xunit;

namespace Gatehouse.Core.Tests;

/// <summary>What code asks the owner of a draft registration, and what a draft lacks for a card:
/// the same answers as the script gives (tests/process/test_registration_draft.py), on the drafts
/// of registration/draft-v1.cases.json.</summary>
public class RegistrationOwnerQuestionsTests
{
    private static readonly JsonElement Checklist =
        JsonDocument.Parse(RepositoryFiles.Text("registration", "checklist.json")).RootElement.Clone();

    private static readonly List<JsonElement> Cases =
        JsonDocument.Parse(RepositoryFiles.Text("registration", "draft-v1.cases.json")).RootElement.Clone()
            .GetProperty("cases").EnumerateArray().ToList();

    private static readonly JsonElement Good = Cases[0].GetProperty("draft");

    private static JsonElement Draft(string name) =>
        Cases.Single(one => one.GetProperty("name").GetString() == name).GetProperty("draft");

    private static List<string> Parts(string fact) =>
        Checklist.GetProperty("facts").EnumerateArray().Single(one => one.GetProperty("id").GetString() == fact)
            .GetProperty("parts").EnumerateArray().Select(part => part.GetString()!).ToList();

    private static List<string> Quotes(JsonElement fact) =>
        fact.GetProperty("quotes").EnumerateArray().Select(quote => quote.GetString()!).ToList();

    [Fact]
    public void Every_field_of_a_draft_is_asked_about_in_the_order_of_the_schema()
    {
        var asked = RegistrationOwnerQuestions.Ask(Good, Checklist);
        Assert.Equal(RegistrationDraftChecks.FieldsOf(Good).Select(field => field.Where), asked.Select(one => one.Where));
        Assert.Equal(RegistrationOwnerQuestions.QuestionsOf(Checklist).Select(one => one.Where), asked.Select(one => one.Where));
        Assert.Equal(94, Checklist.GetProperty("facts").EnumerateArray().Sum(fact => fact.GetProperty("parts").GetArrayLength()));
    }

    [Fact]
    public void A_fact_not_stated_is_asked_every_part_and_quotes_nothing()
    {
        var one = RegistrationOwnerQuestions.Ask(Good, Checklist).Single(question => question.Where == "facts.origin");
        Assert.Equal(RegistrationOwnerQuestions.Answer, one.Kind);
        Assert.Empty(one.Quotes);
        Assert.Equal(Parts("origin"), one.Questions);
    }

    [Fact]
    public void A_stated_fact_shows_its_quotes_beside_every_part_to_check()
    {
        var one = RegistrationOwnerQuestions.Ask(Good, Checklist).Single(question => question.Where == "facts.data");
        Assert.Equal(RegistrationOwnerQuestions.Check, one.Kind);
        Assert.Equal(Quotes(Good.GetProperty("facts").GetProperty("data")), one.Quotes);
        Assert.Equal(Parts("data"), one.Questions);
    }

    [Fact]
    public void No_text_of_the_model_is_in_what_the_owner_is_asked()
    {
        foreach (var draft in new[] { Good, Draft("two levels stated, drafted as a contradiction") })
        {
            var texts = RegistrationDraftChecks.FieldsOf(draft).Select(field => field.Fact.GetProperty("text").GetString()!)
                .Where(text => text.Length > 0).ToList();
            Assert.NotEmpty(texts);
            var said = RegistrationOwnerQuestions.Ask(draft, Checklist).SelectMany(one => one.Questions).ToList();
            Assert.DoesNotContain(said, question => texts.Contains(question, StringComparer.Ordinal));
        }
    }

    [Fact]
    public void The_three_fields_are_asked_their_one_question()
    {
        var draft = Draft("a draft without the title and without the tier: the owner is asked, and code finds nothing");
        var asked = RegistrationOwnerQuestions.Ask(draft, Checklist).ToDictionary(one => one.Where, StringComparer.Ordinal);
        Assert.Equal(RegistrationOwnerQuestions.Answer, asked["title"].Kind);
        Assert.Equal(["What is the system called?"], asked["title"].Questions);
        Assert.Equal([Checklist.GetProperty("fields").GetProperty("riskTier").GetString()!], asked["riskTier"].Questions);
        Assert.Equal(RegistrationOwnerQuestions.Check, asked["intendedUse"].Kind);
        Assert.Equal([Checklist.GetProperty("fields").GetProperty("intendedUse").GetString()!], asked["intendedUse"].Questions);
    }

    [Fact]
    public void A_contradiction_shows_its_quotes_and_asks_the_one_question_of_code()
    {
        var draft = Draft("two levels stated, drafted as a contradiction");
        var one = RegistrationOwnerQuestions.Ask(draft, Checklist).Single(question => question.Where == "riskTier");
        Assert.Equal(RegistrationOwnerQuestions.Choose, one.Kind);
        Assert.Equal(Quotes(draft.GetProperty("riskTier")), one.Quotes);
        Assert.Equal(["The source says more than one thing here. Which is right?"], one.Questions);
    }

    [Fact]
    public void An_outcome_that_is_not_a_draft_asks_nothing_and_lacks_its_outcome()
    {
        var draft = Draft("an outcome that is not a draft, with its reason, states nothing");
        Assert.Empty(RegistrationOwnerQuestions.Ask(draft, Checklist));
        Assert.Equal(["outcome"], RegistrationOwnerQuestions.LacksForACard(draft));
    }

    [Fact]
    public void A_draft_names_each_field_a_card_needs_that_it_does_not_state()
    {
        Assert.Empty(RegistrationOwnerQuestions.LacksForACard(Good));
        Assert.Equal(
            ["intendedUse"],
            RegistrationOwnerQuestions.LacksForACard(Draft("a draft without the intended use: the owner is asked, and code finds nothing")));
        Assert.Equal(
            ["title", "riskTier"],
            RegistrationOwnerQuestions.LacksForACard(Draft("a draft without the title and without the tier: the owner is asked, and code finds nothing")));
        Assert.Equal(["riskTier"], RegistrationOwnerQuestions.LacksForACard(Draft("two levels stated, drafted as a contradiction")));
    }
}

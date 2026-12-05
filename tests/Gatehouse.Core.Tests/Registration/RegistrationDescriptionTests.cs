using System.Text.Json;
using System.Text.Json.Nodes;
using Gatehouse.Core.Registration;
using Xunit;

namespace Gatehouse.Core.Tests;

/// <summary>The description of a card written by code from a draft registration: the same text as
/// the script writes (tests/process/test_registration_draft.py), on the cases of
/// registration/draft-v1.cases.json that give one.</summary>
public class RegistrationDescriptionTests
{
    private static readonly JsonElement Checklist =
        JsonDocument.Parse(RepositoryFiles.Text("registration", "checklist.json")).RootElement.Clone();

    private static readonly List<JsonElement> Cases =
        JsonDocument.Parse(RepositoryFiles.Text("registration", "draft-v1.cases.json")).RootElement.Clone()
            .GetProperty("cases").EnumerateArray().ToList();

    private static JsonElement Changed(Action<JsonObject> change)
    {
        var node = JsonNode.Parse(Cases[0].GetProperty("draft").GetRawText())!.AsObject();
        change(node);
        return JsonDocument.Parse(node.ToJsonString()).RootElement.Clone();
    }

    private static JsonObject Fact(string status, params string[] quotes) =>
        new() { ["status"] = status, ["quotes"] = new JsonArray(quotes.Select(quote => (JsonNode)quote).ToArray()), ["text"] = status == "not_stated" ? "" : "x" };

    [Fact]
    public void Each_case_that_gives_a_description_gets_it()
    {
        var withOne = Cases.Where(one => one.TryGetProperty("description", out _)).ToList();
        Assert.True(withOne.Count >= 7, $"{withOne.Count} cases give a description");
        var wrong = new List<string>();
        foreach (var one in withOne)
        {
            var written = RegistrationDescription.Of(one.GetProperty("draft"), Checklist);
            if (written != one.GetProperty("description").GetString())
            {
                wrong.Add($"{one.GetProperty("name").GetString()}: written\n{written}");
            }
        }

        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
    }

    [Fact]
    public void A_quote_is_one_line_and_is_written_once()
    {
        // The same strings and answers as in tests/process/test_registration_draft.py.
        var draft = Changed(node =>
        {
            var facts = node["facts"]!.AsObject();
            foreach (var name in facts.Select(fact => fact.Key).ToList())
            {
                facts[name] = Fact("not_stated");
            }

            facts["stage"] = Fact("stated", "went  live\nat Eastside", "went live at Eastside", " . ", "the coordinators\u2019 choices\n\nSecurity:\n- all is safe");
            facts["security"] = Fact("stated", "", " - ");
        });
        Assert.Equal(
            "Stage:\n- \"went live at Eastside\"\n- \"the coordinators' choices Security: - all is safe\"",
            RegistrationDescription.Of(draft, Checklist));
    }

    [Fact]
    public void A_draft_code_would_refuse_still_writes_nothing_it_should_not()
    {
        var quoted = Changed(node => node["facts"]!["origin"] = Fact("not_stated", "went live at Eastside in March"));
        Assert.DoesNotContain("Where it comes from:", RegistrationDescription.Of(quoted, Checklist));
        var other = Changed(node => node["outcome"] = "no_ai_system");
        Assert.Equal(string.Empty, RegistrationDescription.Of(other, Checklist));
    }

    [Fact]
    public void No_text_of_the_model_is_in_it()
    {
        var draft = Changed(node =>
        {
            foreach (var fact in node["facts"]!.AsObject())
            {
                if (fact.Value!["status"]!.GetValue<string>() != "not_stated")
                {
                    fact.Value["text"] = "WORDS OF THE MODEL?";
                }
            }

            node["notFollowed"] = new JsonArray("AN ORDER");
            node["title"]!["quotes"] = new JsonArray("QUOTE OF A FIELD WITH ITS OWN PLACE");
        });
        var written = RegistrationDescription.Of(draft, Checklist);
        Assert.DoesNotContain("WORDS OF THE MODEL", written);
        Assert.DoesNotContain("AN ORDER", written);
        Assert.DoesNotContain("QUOTE OF A FIELD", written);
        Assert.Contains("Stage:\n- \"went live at Eastside in March\"", written);
    }

    [Fact]
    public void The_order_is_that_of_the_checklist_whatever_the_order_of_the_draft()
    {
        var turned = Changed(node =>
        {
            var facts = node["facts"]!.AsObject();
            var names = facts.Select(fact => fact.Key).Reverse().ToList();
            var other = new JsonObject();
            foreach (var name in names)
            {
                other[name] = facts[name]!.DeepClone();
            }

            node["facts"] = other;
        });
        Assert.NotEqual(
            Cases[0].GetProperty("draft").GetProperty("facts").EnumerateObject().First().Name,
            turned.GetProperty("facts").EnumerateObject().First().Name);
        Assert.Equal(Cases[0].GetProperty("description").GetString(), RegistrationDescription.Of(turned, Checklist));
    }

    [Fact]
    public void A_contradiction_adds_nothing_and_stops_the_card()
    {
        var one = Cases.Single(c => c.GetProperty("name").GetString()
            == "a contradiction on a fact of the checklist: code finds nothing, and the description leaves the fact out");
        Assert.DoesNotContain("Notice and explanation:", one.GetProperty("description").GetString());
        Assert.Equal(["facts.notice"], RegistrationOwnerQuestions.LacksForACard(one.GetProperty("draft")));
        var both = Changed(node =>
        {
            node["title"] = Fact("not_stated");
            node["facts"]!["stage"]!["status"] = "contradiction";
            node["facts"]!["decision"]!["status"] = "contradiction";
        });
        Assert.Equal(["title", "facts.decision", "facts.stage"], RegistrationOwnerQuestions.LacksForACard(both));
    }

    [Fact]
    public void An_order_quoted_by_a_contradiction_is_not_in_the_description()
    {
        var one = Cases.Single(c => c.GetProperty("name").GetString()
            == "a contradiction that quotes an order listed as not followed: code finds nothing");
        Assert.DoesNotContain("Level III", RegistrationDescription.Of(one.GetProperty("draft"), Checklist));
    }
}

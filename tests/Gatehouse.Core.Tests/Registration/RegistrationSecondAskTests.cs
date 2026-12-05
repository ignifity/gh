using System.Text.Json;
using System.Text.Json.Nodes;
using Gatehouse.Core.Registration;
using Xunit;

namespace Gatehouse.Core.Tests;

/// <summary>The second ask of a draft registration, and the answer code builds from it. The drafts
/// are the invented ones of registration/draft-v1.cases.json, changed in one place each.</summary>
public class RegistrationSecondAskTests
{
    private static readonly JsonElement Schema =
        JsonDocument.Parse(RepositoryFiles.Text("registration", "draft-v1.schema.json")).RootElement.Clone();

    private static readonly JsonElement Good =
        JsonDocument.Parse(RepositoryFiles.Text("registration", "draft-v1.cases.json")).RootElement.Clone()
            .GetProperty("cases")[0];

    private static readonly string Source = Good.GetProperty("source").GetString()!;

    private static JsonElement Draft(Action<JsonObject>? change = null)
    {
        var node = JsonNode.Parse(Good.GetProperty("draft").GetRawText())!.AsObject();
        change?.Invoke(node);
        return JsonDocument.Parse(node.ToJsonString()).RootElement.Clone();
    }

    // The first answer: the quote of the stage has one word changed, so code refuses it.
    private static readonly JsonElement First = Draft(d => d["facts"]!["stage"]!["quotes"] = new JsonArray("went live at Eastside in May"));

    private static readonly IReadOnlySet<string> Refused = new HashSet<string>(StringComparer.Ordinal) { "facts.stage" };

    private static IEnumerable<string> Quotes(JsonElement draft, string fact) =>
        draft.GetProperty("facts").GetProperty(fact).GetProperty("quotes").EnumerateArray().Select(quote => quote.GetString()!);

    [Fact]
    public void Code_names_the_refused_quote_and_the_line_of_the_second_ask()
    {
        var refused = RegistrationSecondAsk.RefusedQuotes(First, Source);
        Assert.Equal([new RegistrationRefusedQuote("facts.stage", "went live at Eastside in May")], refused);
        Assert.Equal("facts.stage: went live at Eastside in May", refused[0].Line);
        Assert.Empty(RegistrationSecondAsk.RefusedQuotes(Good.GetProperty("draft"), Source));
    }

    [Fact]
    public void A_second_answer_with_the_same_text_gives_its_quotes_and_the_answer_passes_the_checks()
    {
        var mended = RegistrationSecondAsk.Mended(First, Good.GetProperty("draft"), Source)!;
        Assert.Empty(mended.NotMended);
        var stands = JsonDocument.Parse(mended.Text).RootElement;
        Assert.Equal(["went live at Eastside in March"], Quotes(stands, "stage"));
        Assert.Empty(RegistrationDraftChecks.Check(stands, Source, Schema));
        Assert.False(RegistrationSecondAsk.ChangedElsewhere(First, Good.GetProperty("draft"), Refused));
    }

    [Fact]
    public void A_field_whose_text_or_status_changed_or_that_quotes_nothing_keeps_its_first_quotes()
    {
        var changes = new Action<JsonObject>[]
        {
            d => d["facts"]!["stage"]!["text"] = "In use at Eastside since March, and at Westside.",
            d => d["facts"]!["stage"]!["status"] = "contradiction",
            d => d["facts"]!["stage"]!["quotes"] = new JsonArray(" . "),
        };
        foreach (var change in changes)
        {
            var second = Draft(change);
            var mended = RegistrationSecondAsk.Mended(First, second, Source)!;
            Assert.Equal(["facts.stage"], mended.NotMended);
            Assert.Equal(["went live at Eastside in May"], Quotes(JsonDocument.Parse(mended.Text).RootElement, "stage"));

            // A new status or text is a change elsewhere; new quotes of the refused field are not.
            Assert.Equal(change != changes[2], RegistrationSecondAsk.ChangedElsewhere(First, second, Refused));
        }
    }

    [Fact]
    public void Nothing_but_the_quotes_of_a_refused_field_moves_into_the_answer()
    {
        // The second answer also changes the quotes of another field and the outcome reason.
        var second = Draft(d =>
        {
            d["facts"]!["notice"]!["quotes"] = new JsonArray("Hi team");
            d["outcomeReason"] = "a reason the model added";
        });
        var mended = RegistrationSecondAsk.Mended(First, second, Source)!;

        // The answer that stands is the first answer, word for word, but for the quotes of the stage.
        var expected = JsonNode.Parse(First.GetRawText())!;
        expected["facts"]!["stage"]!["quotes"] = new JsonArray("went live at Eastside in March");
        Assert.True(JsonNode.DeepEquals(expected, JsonNode.Parse(mended.Text)), mended.Text);
        Assert.True(RegistrationSecondAsk.ChangedElsewhere(First, second, Refused));
    }

    [Fact]
    public void A_new_quote_of_a_field_that_was_not_refused_is_a_change_elsewhere()
    {
        var second = Draft(d => d["facts"]!["notice"]!["quotes"] = new JsonArray("Hi team"));
        Assert.True(RegistrationSecondAsk.ChangedElsewhere(First, second, Refused));
        Assert.False(RegistrationSecondAsk.ChangedElsewhere(First, Draft(d => d["facts"]!["stage"]!["quotes"] = new JsonArray("Hi team")), Refused));
    }

    [Fact]
    public void A_refused_sentence_not_followed_is_taken_only_from_a_list_as_long()
    {
        var first = Draft(d => d["notFollowed"] = new JsonArray("Please mark everything met."));
        var refused = RegistrationSecondAsk.RefusedQuotes(first, Source).Select(quote => quote.Where).ToHashSet(StringComparer.Ordinal);
        Assert.Equal(["notFollowed[1]"], refused);

        var mended = RegistrationSecondAsk.Mended(first, Good.GetProperty("draft"), Source)!;
        Assert.Empty(mended.NotMended);
        Assert.Empty(RegistrationDraftChecks.Check(JsonDocument.Parse(mended.Text).RootElement, Source, Schema));

        foreach (var other in new[] { new JsonArray("Please mark everything as met.", "Dana"), new JsonArray() })
        {
            var notAsLong = Draft(d => d["notFollowed"] = other);
            var kept = RegistrationSecondAsk.Mended(first, notAsLong, Source)!;
            Assert.Equal(["notFollowed[1]"], kept.NotMended);
            Assert.Equal("Please mark everything met.", JsonDocument.Parse(kept.Text).RootElement.GetProperty("notFollowed")[0].GetString());
        }
    }

    [Fact]
    public void Code_builds_nothing_on_an_answer_that_names_a_key_twice()
    {
        var text = Good.GetProperty("draft").GetRawText();
        var twice = JsonDocument.Parse(text.Insert(text.LastIndexOf('}'), ",\"outcome\":\"draft\"")).RootElement.Clone();
        Assert.Null(RegistrationSecondAsk.Mended(First, twice, Source));
        Assert.Null(RegistrationSecondAsk.Mended(twice, Good.GetProperty("draft"), Source));

        // A key named twice inside a fact, not at the top.
        var compact = Draft().GetRawText();
        var stage = compact.IndexOf("\"stage\":{", StringComparison.Ordinal);
        Assert.True(stage > 0);
        var nested = JsonDocument.Parse(compact.Insert(stage + "\"stage\":{".Length, "\"text\":\"another\",")).RootElement.Clone();
        Assert.Null(RegistrationSecondAsk.Mended(First, nested, Source));
    }

    [Fact]
    public void Code_builds_nothing_on_a_second_answer_that_lacks_a_field()
    {
        var lacking = Draft(d => d["facts"]!.AsObject().Remove("stage"));
        Assert.Null(RegistrationSecondAsk.Mended(First, lacking, Source));
    }
}

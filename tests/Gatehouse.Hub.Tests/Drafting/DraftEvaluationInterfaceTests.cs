using System.Text.Json;
using System.Text.RegularExpressions;
using Gatehouse.Core;
using Xunit;

namespace Gatehouse.Hub.Tests;

/// <summary>The part of an event that asks for a draft registration of the intake, held against
/// the published schema of an event (interfaces/events/gatehouse-event.schema.json): what the
/// file takes, the code takes, and what the file refuses, the code refuses.</summary>
public class DraftEvaluationInterfaceTests
{
    private static string Event(string draft, string type = "RequirementRequested", string more = "") =>
        """
        {"specversion":"1.0","type":"TYPE","source":"/gatehouse/intake/evaluations",
         "subject":"workitems/0/revisions/0","id":"draft-0001","time":"2026-11-27T12:00:00Z",
         "data":{"workItemId":0,"revision":0,"phase":1,"requested_by":{"id":null,"name":"a runner"},"draftEvaluation":DRAFTMORE}}
        """.Replace("TYPE", type).Replace("DRAFT", draft).Replace("MORE", more);

    private static string Draft(string promptVersion = "registration-draft-v1", string label = "batch-1/01/1", string source = "01-staffing-forecaster-chat", string? judge = null) =>
        JsonSerializer.Serialize(judge is null
            ? new Dictionary<string, string> { ["promptVersion"] = promptVersion, ["label"] = label, ["source"] = source }
            : new Dictionary<string, string> { ["promptVersion"] = promptVersion, ["label"] = label, ["source"] = source, ["judge"] = judge });

    private static JsonElement Part(string name) =>
        InterfaceSchema.Event.GetProperty("properties").GetProperty("data").GetProperty("properties")
            .GetProperty("draftEvaluation").GetProperty("properties").GetProperty(name);

    [Fact]
    public void An_event_the_code_reads_is_an_event_the_file_takes()
    {
        foreach (var body in new[] { Event(Draft()), Event(Draft(judge: "drafter-canada")) })
        {
            Assert.True(GatehouseEventParser.Parse(body).Ok);
            Assert.Empty(InterfaceSchema.AgainstEvent(body));
        }
    }

    [Fact]
    public void The_file_and_the_code_refuse_the_same_half_named_and_over_full_parts()
    {
        string[] bad =
        [
            """{"label":"batch-1/01/1","source":"01-staffing-forecaster-chat"}""",
            """{"promptVersion":"registration-draft-v1","source":"01-staffing-forecaster-chat"}""",
            """{"promptVersion":"registration-draft-v1","label":"batch-1/01/1"}""",
            """{"promptVersion":"registration-draft-v1","label":"batch-1/01/1","source":"01-staffing-forecaster-chat","description":"content"}""",
            """{"promptVersion":"registration-draft-v1","label":"batch-1/01/1","source":"01-staffing-forecaster-chat","text":"content"}""",
            """{"promptVersion":"registration-draft-v1","label":"batch-1/01/1","card":"01-staffing-forecaster-chat"}""",
            """{"promptVersion":"registration-draft-v1","label":"batch-1/01/1","source":"01-staffing-forecaster-chat","card":"01-staffing-forecaster-chat"}""",
            """{"promptVersion":"registration-draft-v1","label":"batch-1/01/1","source":"01-staffing-forecaster-chat","judge":"Not A Judge"}""",
            "\"01-staffing-forecaster-chat\"",
        ];
        foreach (var draft in bad)
        {
            Assert.False(GatehouseEventParser.Parse(Event(draft)).Ok, draft);
            Assert.NotEmpty(InterfaceSchema.AgainstEvent(Event(draft)));
        }
    }

    [Theory]
    [InlineData("registration-draft-v1")]
    [InlineData("v1")]
    [InlineData("A.b_c-9")]
    [InlineData("")]
    [InlineData(".hidden")]
    [InlineData("a/b")]
    [InlineData("a b")]
    [InlineData("registration-draft-v1\n")]
    public void The_rule_of_a_prompt_version_is_one_rule_in_the_file_and_in_the_code(string text)
    {
        Assert.Equal(Regex.IsMatch(text, Whole(Part("promptVersion"))), DraftEvaluationRequest.IsPromptVersion(text));
    }

    [Theory]
    [InlineData("batch-1/01/1")]
    [InlineData("Run #2: v1 at 12.05")]
    [InlineData("a")]
    [InlineData("")]
    [InlineData(" a")]
    [InlineData("a;b")]
    [InlineData("a\tb")]
    [InlineData("batch\n")]
    public void The_rule_of_a_label_is_one_rule_in_the_file_and_in_the_code(string text)
    {
        Assert.Equal(Regex.IsMatch(text, Whole(Part("label"))), DraftEvaluationRequest.IsLabel(text));
    }

    [Theory]
    [InlineData("01-staffing-forecaster-chat")]
    [InlineData("a")]
    [InlineData("")]
    [InlineData("-a")]
    [InlineData("A")]
    [InlineData("a.md")]
    [InlineData("a.txt")]
    [InlineData("a.docx")]
    [InlineData("a.pdf")]
    [InlineData("../a")]
    [InlineData("a\n")]
    public void The_rule_of_a_source_name_is_one_rule_in_the_file_and_in_the_code(string text)
    {
        Assert.Equal(Regex.IsMatch(text, Whole(Part("source"))), DraftEvaluationRequest.IsSourceName(text));
        Assert.Equal(Regex.IsMatch(text, Whole(Part("source"))), EvaluationRequest.IsEntryName(text));
    }

    [Fact]
    public void The_lengths_are_the_same_in_the_file_and_in_the_code()
    {
        foreach (var (part, length) in new[] { ("promptVersion", 64), ("label", 80), ("source", 64) })
        {
            var rule = (Func<string?, bool>)(part switch
            {
                "promptVersion" => DraftEvaluationRequest.IsPromptVersion,
                "label" => DraftEvaluationRequest.IsLabel,
                _ => DraftEvaluationRequest.IsSourceName,
            });
            foreach (var count in new[] { length, length + 1 })
            {
                var text = new string('a', count);
                Assert.Equal(count == length, rule(text));
                Assert.Equal(count == length, Regex.IsMatch(text, Whole(Part(part))));
            }
        }
    }

    [Fact]
    public void The_file_says_the_three_names_are_needed_and_takes_nothing_beside_the_four()
    {
        var part = InterfaceSchema.Event.GetProperty("properties").GetProperty("data").GetProperty("properties").GetProperty("draftEvaluation");

        Assert.Equal(new[] { "label", "promptVersion", "source" }, part.GetProperty("required").EnumerateArray().Select(name => name.GetString()).Order(StringComparer.Ordinal));
        Assert.Equal(
            new[] { "judge", "label", "promptVersion", "source" },
            part.GetProperty("properties").EnumerateObject().Select(property => property.Name).Order(StringComparer.Ordinal));
        Assert.False(part.GetProperty("additionalProperties").GetBoolean());
    }

    [Fact]
    public void The_record_of_a_draft_run_is_a_record_the_published_interface_describes()
    {
        var record = new RunRecord(
            RunIdentity.ComputeDraftEvaluationRunId(1, "registration-draft-v1", "batch-1/01/1", "01-staffing-forecaster-chat"),
            0, 0, 1, "registration-draft-v1", RunState.Evaluated.ToString(), "draft-0001", new RequestedByDoc(null, "a runner"),
            DateTimeOffset.UtcNow, DateTimeOffset.UtcNow,
            model: "gatehouse-judge",
            evaluation: new EvaluationDoc("batch-1/01/1", entry: "01-staffing-forecaster-chat"),
            hubCommit: "0123abc") with { evidenceBlob = "https://evidence.invalid/evidence/registration/drafts/run-x.json" };

        Assert.Empty(InterfaceSchema.AgainstRecord(record));
        Assert.Empty(InterfaceSchema.AgainstRecord(record with
        {
            state = RunState.Failed.ToString(), evidenceBlob = null, model = null,
            evaluation = record.evaluation! with { stopped = "the source x is not among the sources of the test set in this image.", judge = "drafter" },
        }));
    }

    // The pattern of the file with the very end of the text in place of the end of a line: a
    // pattern of JSON Schema has no line mode, and .NET lets $ stand before a last line break.
    private static string Whole(JsonElement part) => part.GetProperty("pattern").GetString()!.TrimEnd('$') + @"\z";
}

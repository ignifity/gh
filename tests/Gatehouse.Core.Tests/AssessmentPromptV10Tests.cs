using System.Text.Json;
using Gatehouse.Core;
using Xunit;

namespace Gatehouse.Core.Tests;

/// <summary>
/// Prompt v10 (11 Nov 2026). v9 was graded on five cards no prompt had seen and 29.7 percent of
/// its findings were wrong. Two causes were about no card: the model was never asked to reason,
/// and the answer named its result before its reason. v10 keeps every word of v9 and adds a
/// settings section: how the model is asked is part of the version.
/// </summary>
public class AssessmentPromptV10Tests
{
    private static AssessmentPrompt Load(string version)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var candidate = Path.Combine(directory.FullName, "prompts", version + ".md");
            if (File.Exists(candidate))
            {
                return AssessmentPrompt.Parse(File.ReadAllText(candidate));
            }

            directory = directory.Parent!;
        }

        throw new InvalidOperationException($"prompts/{version}.md was not found above " + AppContext.BaseDirectory);
    }

    private const string TwoBlocks = "{covering clauses} {exclusions} {title}";

    private static string File_(string settings, string? scopeTemplate = TwoBlocks) =>
        "# assessment-test\n\n" + settings +
        "## Developer message\n\nJudge.\n\n## User message template\n\n{chunk body} {title}\n\n" +
        (scopeTemplate is null ? "" : "## Scope developer message\n\nDecide.\n\n## Scope user message template\n\n" + scopeTemplate + "\n");

    private static string Settings(params string[] lines) => "## Settings\n\n" + string.Join("\n", lines) + "\n\n";

    [Fact]
    public void Version_10_names_itself_and_carries_its_settings()
    {
        var prompt = Load("assessment-v10");

        Assert.Equal("assessment-v10", prompt.Version);
        Assert.Equal("medium", prompt.ReasoningEffort);
        Assert.Equal("high", prompt.ScopeReasoningEffort);
        Assert.True(prompt.ReasonFirst);
        Assert.True(prompt.ScopeInTwoQuestions);
    }

    [Fact]
    public void Its_four_messages_are_version_9_word_for_word()
    {
        var (nine, ten) = (Load("assessment-v9"), Load("assessment-v10"));

        Assert.Equal(nine.DeveloperMessage, ten.DeveloperMessage);
        Assert.Equal(nine.UserTemplate, ten.UserTemplate);
        Assert.Equal(nine.ScopeDeveloperMessage, ten.ScopeDeveloperMessage);
        Assert.Equal(nine.ScopeUserTemplate, ten.ScopeUserTemplate);
    }

    [Theory]
    [InlineData("assessment-v1")]
    [InlineData("assessment-v2")]
    [InlineData("assessment-v3")]
    [InlineData("assessment-v4")]
    [InlineData("assessment-v5")]
    [InlineData("assessment-v6")]
    [InlineData("assessment-v7")]
    [InlineData("assessment-v8")]
    [InlineData("assessment-v9")]
    public void Every_prompt_before_it_has_no_settings_and_is_asked_as_it_always_was(string version)
    {
        var prompt = Load(version);

        Assert.Null(prompt.ReasoningEffort);
        Assert.Null(prompt.ScopeReasoningEffort);
        Assert.False(prompt.ReasonFirst);
    }

    [Fact]
    public void The_scope_questions_use_the_effort_of_the_judge_when_the_file_sets_only_that_one()
    {
        var prompt = AssessmentPrompt.Parse(File_(Settings("reasoning effort: low")));

        Assert.Equal("low", prompt.ReasoningEffort);
        Assert.Equal("low", prompt.ScopeReasoningEffort);
        Assert.False(prompt.ReasonFirst);
    }

    [Fact]
    public void The_scope_questions_can_have_their_own_effort()
    {
        var prompt = AssessmentPrompt.Parse(File_(Settings("scope reasoning effort: high")));

        Assert.Null(prompt.ReasoningEffort);
        Assert.Equal("high", prompt.ScopeReasoningEffort);
    }

    [Theory]
    [InlineData("none")]
    [InlineData("low")]
    [InlineData("medium")]
    [InlineData("high")]
    public void Each_reasoning_effort_the_application_knows_is_read(string effort)
    {
        Assert.Equal(effort, AssessmentPrompt.Parse(File_(Settings("reasoning effort: " + effort))).ReasoningEffort);
    }

    [Fact]
    public void The_order_of_the_answer_is_result_first_unless_the_file_says_reason_first()
    {
        Assert.False(AssessmentPrompt.Parse(File_(Settings("answer order: result first"))).ReasonFirst);
        Assert.True(AssessmentPrompt.Parse(File_(Settings("answer order: reason first"))).ReasonFirst);
    }

    [Fact]
    public void A_prompt_without_a_scope_part_can_set_the_effort_and_the_order_of_a_finding()
    {
        var prompt = AssessmentPrompt.Parse(File_(Settings("reasoning effort: medium", "answer order: reason first"), scopeTemplate: null));

        Assert.Equal("medium", prompt.ReasoningEffort);
        Assert.Null(prompt.ScopeReasoningEffort);
        Assert.True(prompt.ReasonFirst);
    }

    [Fact]
    public void The_settings_are_read_wherever_the_section_stands_and_never_join_a_message()
    {
        var file = "# assessment-test\n\n## Developer message\n\nJudge.\n\n" + Settings("reasoning effort: high") +
                   "## User message template\n\n{chunk body} {title}\n";

        var prompt = AssessmentPrompt.Parse(file);

        Assert.Equal("high", prompt.ReasoningEffort);
        Assert.Equal("Judge.", prompt.DeveloperMessage);
        Assert.Equal("{chunk body} {title}", prompt.UserTemplate);
    }

    [Theory]
    [InlineData("temperature: 0", "unknown setting")]
    [InlineData("reasoning effort", "must be one of")]                 // no value
    [InlineData("reasoning effort: maximum", "must be one of")]
    [InlineData("reasoning effort: Medium", "must be one of")]          // exact words only
    [InlineData("answer order: label first", "must be one of")]
    [InlineData("scope reasoning effort: very high", "must be one of")]
    public void A_setting_nobody_knows_stops_the_load_with_its_text(string line, string reason)
    {
        var error = Assert.Throws<InvalidOperationException>(() => AssessmentPrompt.Parse(File_(Settings(line))));

        Assert.Contains(reason, error.Message);
    }

    [Fact]
    public void A_setting_given_twice_stops_the_load()
    {
        var error = Assert.Throws<InvalidOperationException>(
            () => AssessmentPrompt.Parse(File_(Settings("reasoning effort: low", "reasoning effort: high"))));

        Assert.Contains("twice", error.Message);
    }

    [Fact]
    public void An_empty_settings_section_stops_the_load()
    {
        Assert.Throws<InvalidOperationException>(() => AssessmentPrompt.Parse(File_("## Settings\n\n")));
    }

    [Fact]
    public void A_scope_effort_in_a_file_without_a_scope_part_stops_the_load()
    {
        var error = Assert.Throws<InvalidOperationException>(
            () => AssessmentPrompt.Parse(File_(Settings("scope reasoning effort: high"), scopeTemplate: null)));

        Assert.Contains("no scope part", error.Message);
    }

    [Fact]
    public void Reason_first_needs_the_scope_part_in_two_questions()
    {
        var error = Assert.Throws<InvalidOperationException>(
            () => AssessmentPrompt.Parse(File_(Settings("answer order: reason first"), scopeTemplate: "{scope clauses} {title}")));

        Assert.Contains("two questions", error.Message);
    }

    // ---- The two contracts that give the reason first ----

    private static string[] Names(string schemaJson, string array)
    {
        using var schema = JsonDocument.Parse(schemaJson);
        return array == "properties"
            ? [.. schema.RootElement.GetProperty("properties").EnumerateObject().Select(property => property.Name)]
            : [.. schema.RootElement.GetProperty(array).EnumerateArray().Select(item => item.GetString()!)];
    }

    private static string Property(string schemaJson, string name)
    {
        using var schema = JsonDocument.Parse(schemaJson);
        return schema.RootElement.GetProperty("properties").GetProperty(name).GetRawText();
    }

    [Fact]
    public void A_finding_with_the_reason_first_writes_evidence_and_reason_before_result_and_confidence()
    {
        Assert.Equal(["evidence", "explanation", "result", "confidence"], Names(FindingSchema.ReasonFirstJson, "properties"));
        Assert.Equal(["evidence", "explanation", "result", "confidence"], Names(FindingSchema.ReasonFirstJson, "required"));
    }

    [Fact]
    public void The_two_scope_answers_with_the_reason_first_come_after_the_evidence_and_the_reason()
    {
        string[] order = ["evidence", "explanation", "covered", "coveredBy", "excluded", "excludedBy", "confidence"];

        Assert.Equal(order, Names(ScopePartsSchema.ReasonFirstJson, "properties"));
        Assert.Equal(order, Names(ScopePartsSchema.ReasonFirstJson, "required"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_reason_first_contract_is_the_same_contract_in_another_order(bool finding)
    {
        var (first, plain) = finding
            ? (FindingSchema.ReasonFirstJson, FindingSchema.Json)
            : (ScopePartsSchema.ReasonFirstJson, ScopePartsSchema.Json);

        // The same fields, each with the same type and the same words, and nothing else allowed.
        Assert.Equal(Names(plain, "properties").Order(), Names(first, "properties").Order());
        foreach (var name in Names(plain, "properties"))
        {
            Assert.Equal(Property(plain, name), Property(first, name));
        }

        using var schema = JsonDocument.Parse(first);
        Assert.False(schema.RootElement.GetProperty("additionalProperties").GetBoolean());
        Assert.Equal("object", schema.RootElement.GetProperty("type").GetString());
    }

    [Fact]
    public void The_two_orders_have_two_names_so_the_client_never_takes_one_for_the_other()
    {
        Assert.NotEqual(FindingSchema.Name, FindingSchema.ReasonFirstName);
        Assert.NotEqual(ScopePartsSchema.Name, ScopePartsSchema.ReasonFirstName);
    }

    [Fact]
    public void The_parsers_read_an_answer_in_either_order()
    {
        var finding = ModelFindingParser.Parse(
            """{"evidence":"\"a notice is posted\"","explanation":"The notice is shown.","result":"met","confidence":"high"}""");
        var scope = ModelScopePartsParser.Parse(
            """{"evidence":"","explanation":"Clause 1.","covered":"yes","coveredBy":1,"excluded":"no","excludedBy":0,"confidence":"medium"}""");

        Assert.True(finding.Ok);
        Assert.Equal("met", finding.Finding!.Result);
        Assert.True(scope.Ok);
        Assert.Equal("yes", scope.Parts!.Covered);
    }
}

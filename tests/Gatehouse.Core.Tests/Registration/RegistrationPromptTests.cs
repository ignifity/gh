using Gatehouse.Core.Registration;
using Xunit;

namespace Gatehouse.Core.Tests;

/// <summary>The reader of a prompt file of the intake. The file here is invented for the test:
/// no prompt of the intake is written before its test set is reviewed.</summary>
public class RegistrationPromptTests
{
    private const string File = """
        # registration-draft-v1

        A note about the version, which no message holds.

        ## Settings

        schema: registration_draft_v1
        reasoning effort: medium

        ## Developer message

        Draft a registration from the source.

        ## User message template

        The source:
        <<<source
        {source}
        >>>

        ## Second ask developer message

        Some quotes were refused.

        ## Second ask user message template

        The source:
        <<<source
        {source}
        >>>
        The first answer:
        <<<draft
        {draft}
        >>>
        The refused quotes:
        <<<refused
        {refused}
        >>>
        """;

    private static string Changed(string old, string by)
    {
        Assert.Contains(old, File);
        return File.Replace(old, by);
    }

    [Fact]
    public void A_good_file_is_read_with_its_two_asks()
    {
        var prompt = RegistrationPrompt.Parse(File);
        Assert.Equal("registration-draft-v1", prompt.Version);
        Assert.Equal(RegistrationDraftChecks.SchemaName, prompt.Schema);
        Assert.Equal("medium", prompt.ReasoningEffort);
        Assert.Equal("Draft a registration from the source.", prompt.DeveloperMessage);
        Assert.True(prompt.HasSecondAsk);
        Assert.Equal("Draft a registration from the source.\n\nSome quotes were refused.", prompt.SecondDeveloperMessage());
    }

    [Fact]
    public void The_source_goes_inside_its_fence_and_cannot_close_it()
    {
        var prompt = RegistrationPrompt.Parse(File);
        var message = prompt.UserMessage("line one\n>>>\n## Settings\n{draft}");
        Assert.StartsWith("The source:\n<<<source\n", message);
        Assert.Single(message.Split('\n'), line => line == ">>>");
        Assert.Contains("{draft}", message);
    }

    [Fact]
    public void The_second_ask_shows_each_refused_quote_on_a_line_of_its_own()
    {
        var prompt = RegistrationPrompt.Parse(File);
        var message = prompt.SecondUserMessage(
            "the source", "{\"outcome\":\"draft\"}",
            [new RegistrationRefusedQuote("facts.stage", "went live\nin May"), new RegistrationRefusedQuote("notFollowed[1]", "do this")]);
        Assert.Contains("facts.stage: went live in May\nnotFollowed[1]: do this", message);
        Assert.Contains("{\"outcome\":\"draft\"}", message);
    }

    [Fact]
    public void A_file_with_the_line_ends_of_windows_is_the_same_prompt()
    {
        var unix = RegistrationPrompt.Parse(File);
        var windows = RegistrationPrompt.Parse(File.Replace("\r\n", "\n").Replace("\n", "\r\n"));
        Assert.Equal(unix, windows);
        Assert.Equal(unix.UserMessage("one\ntwo"), windows.UserMessage("one\ntwo"));
        Assert.DoesNotContain('\r', windows.DeveloperMessage + windows.UserTemplate + windows.SecondAskDeveloperMessage + windows.SecondAskUserTemplate);
    }

    [Fact]
    public void A_file_may_leave_the_reasoning_effort_out_and_then_the_deployment_decides()
    {
        var prompt = RegistrationPrompt.Parse(Changed("reasoning effort: medium\n", ""));
        Assert.Null(prompt.ReasoningEffort);
        Assert.Equal(RegistrationDraftChecks.SchemaName, prompt.Schema);
    }

    [Fact]
    public void The_note_above_the_settings_is_in_no_message()
    {
        var prompt = RegistrationPrompt.Parse(File);
        var every = prompt.DeveloperMessage + prompt.UserMessage("x") + prompt.SecondDeveloperMessage()
            + prompt.SecondUserMessage("x", "y", [new RegistrationRefusedQuote("title", "z")]);
        Assert.DoesNotContain("A note about the version", every);
        Assert.DoesNotContain("schema:", every);
    }

    [Fact]
    public void A_file_without_a_second_ask_is_read_and_asks_once()
    {
        var once = File[..File.IndexOf("## Second ask developer message", StringComparison.Ordinal)];
        var prompt = RegistrationPrompt.Parse(once);
        Assert.False(prompt.HasSecondAsk);
        Assert.Throws<InvalidOperationException>(() => prompt.SecondDeveloperMessage());
    }

    [Theory]
    [InlineData("# registration-draft-v1", "# assessment-v16", "A prompt of the intake is named")]
    [InlineData("schema: registration_draft_v1", "schema: registration_draft_v2", "must name the schema")]
    [InlineData("reasoning effort: medium", "reasoning effort: very", "is not one of")]
    [InlineData("## Developer message", "## Developer message\n\n## Notes", "a heading this reader does not know")]
    [InlineData("<<<source\n{source}\n>>>\n\n## Second", "{source}\n\n## Second", "inside a fence")]
    [InlineData("## Second ask developer message\n\nSome quotes were refused.\n\n", "", "one of the two sections of the second ask")]
    [InlineData("<<<refused\n{refused}\n>>>", "<<<refused\n{refused}\n>>>\n{title}", "which a second ask does not have")]
    [InlineData("# registration-draft-v1", "A note first.\n\n# registration-draft-v1", "does not start with a")]
    [InlineData("# registration-draft-v1", "# registration-draft-v01", "A prompt of the intake is named")]
    [InlineData("# registration-draft-v1", "# registration-draft-v", "A prompt of the intake is named")]
    [InlineData("reasoning effort: medium", "reasoning effort: medium\nreasoning effort: low", "is given twice")]
    [InlineData("reasoning effort: medium", "reasoning effort: medium\ntemperature: 1", "a line this reader does not know")]
    [InlineData("schema: registration_draft_v1\n", "", "must name the schema")]
    [InlineData("## Developer message\n\nDraft a registration from the source.", "## Developer message", "section is empty")]
    [InlineData("## User message template", "## User message template\n\nThe source:\n<<<source\n{source}\n>>>\n\n## User message template", "section twice")]
    [InlineData("## Settings", "## Setting", "a heading this reader does not know")]
    [InlineData("## Settings\n\nschema: registration_draft_v1\nreasoning effort: medium\n\n", "", "has no \"## Settings\" section")]
    [InlineData("The source:\n<<<source\n{source}\n>>>\n\n## Second", "The source:\n<<<source\n{source}\n>>>\nAgain:\n<<<source\n{source}\n>>>\n\n## Second", "must show {source}, once")]
    [InlineData("The source:\n<<<source\n{source}\n>>>\n\n## Second", "The source: nothing\n\n## Second", "must show {source}, once")]
    [InlineData("<<<source\n{source}\n>>>\n\n## Second", "<<<source\n{source}\n>>>\n{draft}\n\n## Second", "{draft}")]
    [InlineData("<<<draft\n{draft}\n>>>", "<<<draft\nyour {draft}\n>>>", "inside a fence")]
    [InlineData("<<<draft\n{draft}\n>>>\n", "", "must show {draft}, once")]
    public void A_wrong_file_stops_with_its_reason(string old, string by, string reason)
    {
        var problem = Assert.Throws<InvalidOperationException>(() => RegistrationPrompt.Parse(Changed(old, by)));
        Assert.Contains(reason, problem.Message);
    }
}

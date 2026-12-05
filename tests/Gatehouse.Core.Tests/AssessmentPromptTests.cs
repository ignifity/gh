using Gatehouse.Core;
using Xunit;

namespace Gatehouse.Core.Tests;

public class AssessmentPromptTests
{
    private static string RepoFile()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var candidate = Path.Combine(directory.FullName, "prompts", "assessment-v1.md");
            if (File.Exists(candidate))
            {
                return File.ReadAllText(candidate);
            }

            directory = directory.Parent!;
        }

        throw new InvalidOperationException("prompts/assessment-v1.md was not found above " + AppContext.BaseDirectory);
    }

    [Fact]
    public void The_repository_prompt_parses_and_its_heading_names_the_version()
    {
        var prompt = AssessmentPrompt.Parse(RepoFile());

        Assert.Equal("assessment-v1", prompt.Version);
        Assert.False(string.IsNullOrWhiteSpace(prompt.DeveloperMessage));
        Assert.False(string.IsNullOrWhiteSpace(prompt.UserTemplate));
    }

    [Fact]
    public void The_developer_message_carries_the_rules_the_design_demands()
    {
        var prompt = AssessmentPrompt.Parse(RepoFile());

        // The five result words, the verbatim quote rule and the contradiction rule.
        foreach (var word in FindingResults.All)
        {
            Assert.Contains(word, prompt.DeveloperMessage);
        }

        Assert.Contains("verbatim quote", prompt.DeveloperMessage);
        Assert.Contains("contradicts itself", prompt.DeveloperMessage);
        Assert.Contains("use only the registration text given to you", prompt.DeveloperMessage);
    }

    [Fact]
    public void The_user_template_renders_every_field_of_the_requirement_and_the_registration()
    {
        var prompt = AssessmentPrompt.Parse(RepoFile());
        var rendered = prompt.RenderUser(
            new RequirementInput("Directive on Thoughtful Tea Brewing", "Requirements > Steeping", "Tea must steep."),
            new RegistrationInput("Tamarack Tea Advisor", "A. Person", "Advises on tea.", "Level I", "AI Strategy", "An invented system."));

        Assert.Contains("Instrument: Directive on Thoughtful Tea Brewing.", rendered);
        Assert.Contains("Section: Requirements > Steeping.", rendered);
        Assert.Contains("Text: Tea must steep.", rendered);
        Assert.Contains("System: Tamarack Tea Advisor.", rendered);
        Assert.Contains("Owner: A. Person.", rendered);
        Assert.Contains("Intended use: Advises on tea.", rendered);
        Assert.Contains("Risk tier claimed: Level I.", rendered);
        Assert.Contains("Frameworks in scope: AI Strategy.", rendered);
        Assert.Contains("Description: An invented system.", rendered);
        Assert.DoesNotContain("{", rendered);
    }

    [Fact]
    public void An_unknown_placeholder_stops_the_render_naming_it()
    {
        var prompt = new AssessmentPrompt("assessment-v1", "dev", "Judge {something else} now.");

        var failure = Assert.Throws<InvalidOperationException>(() => prompt.RenderUser(
            new RequirementInput("d", "h", "b"),
            new RegistrationInput("t", "o", "u", "r", "f", "s")));

        Assert.Contains("something else", failure.Message);
    }

    [Theory]
    [InlineData("no heading at all")]
    [InlineData("# v1\n\n## Developer message\n\nonly half")]
    [InlineData("# v1\n\n## Developer message\n\n## User message template\n\nempty developer above")]
    public void A_half_readable_prompt_file_is_refused(string fileText)
    {
        Assert.ThrowsAny<Exception>(() => AssessmentPrompt.Parse(fileText));
    }
}

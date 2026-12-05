using Gatehouse.Core;
using Xunit;

namespace Gatehouse.Core.Tests;

public class AssessmentPromptV2Tests
{
    private static AssessmentPrompt Load()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var candidate = Path.Combine(directory.FullName, "prompts", "assessment-v2.md");
            if (File.Exists(candidate))
            {
                return AssessmentPrompt.Parse(File.ReadAllText(candidate));
            }

            directory = directory.Parent!;
        }

        throw new InvalidOperationException("prompts/assessment-v2.md was not found above " + AppContext.BaseDirectory);
    }

    [Fact]
    public void Version_2_parses_and_names_itself()
    {
        Assert.Equal("assessment-v2", Load().Version);
    }

    [Fact]
    public void Version_2_keeps_every_v1_rule()
    {
        var prompt = Load();
        foreach (var word in FindingResults.All)
        {
            Assert.Contains(word, prompt.DeveloperMessage);
        }

        Assert.Contains("verbatim quote", prompt.DeveloperMessage);
        Assert.Contains("contradicts itself", prompt.DeveloperMessage);
        Assert.Contains("use only the registration text given to you", prompt.DeveloperMessage);
    }

    [Fact]
    public void Version_2_says_a_definition_is_never_met_and_declared_scope_is_not_evidence()
    {
        var prompt = Load();

        Assert.Contains("a definition or an example is never met", prompt.DeveloperMessage);
        Assert.Contains("never treat them as evidence that any requirement is met", prompt.DeveloperMessage);
    }

    [Fact]
    public void Version_2_labels_the_frameworks_as_a_scope_claim_not_compliance()
    {
        var rendered = Load().RenderUser(
            new RequirementInput("Directive on Thoughtful Tea Brewing", "Requirements > Steeping", "Tea must steep."),
            new RegistrationInput("Tamarack Tea Advisor", "A. Person", "Advises on tea.", "Level I", "AI Strategy", "An invented system."));

        Assert.Contains("Frameworks the owner declared (a scope claim, not evidence of compliance): AI Strategy.", rendered);
        Assert.DoesNotContain("Frameworks in scope", rendered);
        Assert.DoesNotContain("{", rendered);
    }
}

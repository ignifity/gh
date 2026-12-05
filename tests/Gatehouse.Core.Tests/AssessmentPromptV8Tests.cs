using Gatehouse.Core;
using Xunit;

namespace Gatehouse.Core.Tests;

/// <summary>
/// Prompt v8 (10 Nov 2026): v7 graded by the first batch by role showed three faults. The scope
/// part read an exclusion backwards and gave both answers to one question, and the judge part
/// gave partially met for facts about something else. v8 changes those places and nothing else.
/// </summary>
public class AssessmentPromptV8Tests
{
    private const string OldMet = "Use met only when the registration's own words show the obligation is satisfied.";
    private const string NewMet = "Use met only when the registration's own words show the obligation is satisfied; when they do, do not lower the result because of a gap that belongs to another requirement.";
    private const string OldPartly = "Use partially met when its words show a part of the obligation, or when the registration itself says a part is missing.";
    private const string NewPartly = "Use partially met only when the registration's own words show that a part of what this requirement asks for is done, or say that a part of it is missing. A fact about something else, however close, such as another assessment, another notice or another check, is not a part of this requirement: when the registration says nothing about what this requirement asks for, the result is unable to determine, however well run the system looks. A gap the registration states counts only for the requirement that asks for the thing that is missing.";
    private const string OldEvidence = "Evidence must quote the registration's own words when they exist; claim high confidence only when your evidence is a verbatim quote that settles the result.";
    private const string NewEvidence = "The evidence field holds quotes and nothing else: the registration's own words, each passage in double quotes, with no sentence of your own; leave it empty when there is nothing to quote. Claim high confidence only when your evidence is a verbatim quote that settles the result.";

    private const string OldScopeAnswers = "Answer yes when the registration's facts show the system is of the kind the clauses cover and show no exclusion. Answer no when the registration's facts show the system is not of the kind the clauses cover, or show that an exclusion holds. Answer unable to determine when the clauses cover only systems of a certain kind and the registration does not give the facts to tell whether this system is of that kind. An exclusion, and a condition about when a system was developed or procured, count against the system only when the registration's facts show them: silence about an exclusion or about a date never gives no and never gives unable to determine.";
    private const string NewScopeAnswers = "A clause either says which systems the instrument covers, or leaves some systems out, which is an exclusion. When every clause given is an exclusion, the instrument covers every system that no exclusion catches. A system is of the kind a clause covers only when the registration's facts meet each part of that clause, read with the definitions; do not stretch a part to make a fact fit, and do not ignore a fact that meets it. Answer yes when the facts show the system is of the kind the clauses cover and show no exclusion. Answer no only when the facts show what the system does and that this is outside what the clauses cover, or show that an exclusion holds. Answer unable to determine when the facts leave open whether a part of a covering clause is met. An exclusion, and a condition about when a system was developed or procured, count against the system only when the registration's facts show them: silence about an exclusion or about a date never gives no and never gives unable to determine, so a system that no fact places inside an exclusion is not excluded.";
    private const string OldScopeReason = "In the explanation say in one or two sentences which clause and which fact decided; for unable to determine, say which fact the owner must add to the registration.";
    private const string NewScopeReason = "In the explanation name each part of the deciding clause and the fact that meets it or fails it, in two or three sentences; for unable to determine, say which fact the owner must add to the registration.";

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

    [Fact]
    public void Version_8_parses_names_itself_and_has_the_scope_part()
    {
        var prompt = Load("assessment-v8");

        Assert.Equal("assessment-v8", prompt.Version);
        Assert.True(prompt.HasScope);
    }

    [Fact]
    public void Both_user_messages_are_the_version_7_messages()
    {
        Assert.Equal(Load("assessment-v7").UserTemplate, Load("assessment-v8").UserTemplate);
        Assert.Equal(Load("assessment-v7").ScopeUserTemplate, Load("assessment-v8").ScopeUserTemplate);
    }

    [Fact]
    public void Everything_else_in_the_judge_part_is_version_7_word_for_word()
    {
        var back = Load("assessment-v8").DeveloperMessage
            .Replace(NewMet, OldMet)
            .Replace(NewPartly, OldPartly)
            .Replace(NewEvidence, OldEvidence);

        Assert.Equal(Load("assessment-v7").DeveloperMessage, back);
    }

    [Fact]
    public void Everything_else_in_the_scope_part_is_version_7_word_for_word()
    {
        var back = Load("assessment-v8").ScopeDeveloperMessage!
            .Replace(NewScopeAnswers, OldScopeAnswers)
            .Replace(NewScopeReason, OldScopeReason);

        Assert.Equal(Load("assessment-v7").ScopeDeveloperMessage, back);
    }

    [Theory]
    [InlineData(NewMet)]      // a met is not lowered for a gap that belongs elsewhere
    [InlineData(NewPartly)]   // a fact about something else is not a part of this requirement
    [InlineData(NewEvidence)] // quotes only
    public void The_judge_part_carries_the_new_rules(string rule)
    {
        Assert.Contains(rule, Load("assessment-v8").DeveloperMessage);
        Assert.DoesNotContain(rule, Load("assessment-v7").DeveloperMessage);
    }

    [Theory]
    [InlineData(NewScopeAnswers)] // what an exclusion is; each part of a clause met by a fact
    [InlineData(NewScopeReason)]  // the reason goes through the parts of the clause
    public void The_scope_part_carries_the_new_rules(string rule)
    {
        Assert.Contains(rule, Load("assessment-v8").ScopeDeveloperMessage);
        Assert.DoesNotContain(rule, Load("assessment-v7").ScopeDeveloperMessage);
    }
}

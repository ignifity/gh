using Gatehouse.Core;
using Xunit;

namespace Gatehouse.Core.Tests;

/// <summary>
/// Prompt v9 (10 Nov 2026). v8 with three votes still left the Policy on Service and Digital
/// out on card 5: asked whether the instrument covers the system, the model answered whether
/// its one exclusion applies. v9 asks two plain questions and leaves the decision to the
/// application. The judge part is v8, word for word.
/// </summary>
public class AssessmentPromptV9Tests
{
    private static readonly RegistrationInput Registration = new(
        "Tamarack Tea Brewer", "Q. Operator", "Brews tea.", "Level I", "AI Strategy", "It brews tea for patrons.");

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

    private static string File_(string scopeTemplate) =>
        "# assessment-test\n\n## Developer message\n\nJudge.\n\n## User message template\n\n{chunk body} {title}\n\n" +
        "## Scope developer message\n\nDecide.\n\n## Scope user message template\n\n" + scopeTemplate + "\n";

    [Fact]
    public void Version_9_parses_names_itself_and_asks_the_scope_in_two_questions()
    {
        var prompt = Load("assessment-v9");

        Assert.Equal("assessment-v9", prompt.Version);
        Assert.True(prompt.HasScope);
        Assert.True(prompt.ScopeInTwoQuestions);
    }

    [Theory]
    [InlineData("assessment-v7")]
    [InlineData("assessment-v8")]
    public void The_prompts_before_it_ask_for_the_decision_in_one_question(string version)
    {
        Assert.False(Load(version).ScopeInTwoQuestions);
    }

    [Fact]
    public void A_prompt_without_a_scope_part_asks_no_scope_question()
    {
        Assert.False(Load("assessment-v4").ScopeInTwoQuestions);
    }

    [Fact]
    public void The_judge_part_is_version_8_word_for_word()
    {
        Assert.Equal(Load("assessment-v8").DeveloperMessage, Load("assessment-v9").DeveloperMessage);
        Assert.Equal(Load("assessment-v8").UserTemplate, Load("assessment-v9").UserTemplate);
    }

    [Fact]
    public void The_scope_user_message_shows_the_covering_clauses_and_the_exclusions_in_two_blocks()
    {
        var message = Load("assessment-v9").RenderScope(
            new ScopeInput(
                "Directive on Tea",
                "[1] (5.1) Applies to tea.\n[2] (5.2) Excludes iced tea.",
                "tea: A drink.",
                CoveringClauses: "[1] (5.1) Applies to tea.",
                Exclusions: "[2] (5.2) Excludes iced tea."),
            Registration);

        Assert.Contains("<<<covering clauses>>>\n[1] (5.1) Applies to tea.\n<<<end covering clauses>>>", message);
        Assert.Contains("<<<exclusions>>>\n[2] (5.2) Excludes iced tea.\n<<<end exclusions>>>", message);
        Assert.DoesNotContain("<<<scope clauses>>>", message);
        Assert.Equal(1, Count(message, "Excludes iced tea")); // each clause is shown once
        Assert.Contains("<<<definitions>>>\ntea: A drink.\n<<<end definitions>>>", message);
        Assert.Contains("System: Tamarack Tea Brewer", message);
        Assert.DoesNotContain("{", message);
    }

    [Fact]
    public void An_instrument_with_only_exclusions_shows_none_in_the_covering_block()
    {
        var message = Load("assessment-v9").RenderScope(
            new ScopeInput("Policy on Cups", "[1] (6.3) Does not apply to paper cups.", Exclusions: "[1] (6.3) Does not apply to paper cups."),
            Registration);

        Assert.Contains("<<<covering clauses>>>\n(none)\n<<<end covering clauses>>>", message);
        Assert.Contains("<<<exclusions>>>\n[1] (6.3) Does not apply to paper cups.\n<<<end exclusions>>>", message);
    }

    [Theory]
    // The model is told it does not make the decision, and what each answer means.
    [InlineData("You do not decide whether the instrument applies to the system: the application works that out from your two answers.")]
    [InlineData("People sorted the clauses into the two blocks: never treat a covering clause as an exclusion or an exclusion as a covering clause.")]
    [InlineData("When the covering clauses block is (none), answer not asked.")]
    [InlineData("Answer yes only when a fact does, and give the number of that exclusion in excludedBy.")]
    [InlineData("that no does not leave the system out of the instrument: it says no exclusion removes it.")]
    [InlineData("silence about a date never gives no and never gives unable to determine.")]
    public void The_scope_part_says_what_the_two_answers_are(string rule)
    {
        Assert.Contains(rule, Load("assessment-v9").ScopeDeveloperMessage);
    }

    [Fact]
    public void The_scope_part_never_asks_the_model_for_the_decision()
    {
        // The word the old contract used for its answer. The model must not be led back to it.
        var scope = Load("assessment-v9").ScopeDeveloperMessage!;

        Assert.DoesNotContain("decidedBy", scope);
        Assert.DoesNotContain("Answer yes when the facts show the system is of the kind the clauses cover and show no exclusion", scope);
    }

    [Theory]
    [InlineData("{instruments} {covering clauses} {definitions} {title}")]                              // half of the two blocks
    [InlineData("{instruments} {exclusions} {definitions} {title}")]                                    // the other half
    [InlineData("{instruments} {scope clauses} {covering clauses} {exclusions} {definitions} {title}")] // every clause twice
    [InlineData("{instruments} {definitions} {title}")]                                                 // no clause at all
    public void A_scope_template_that_does_not_show_the_clauses_once_is_refused(string template)
    {
        var error = Assert.Throws<InvalidOperationException>(() => AssessmentPrompt.Parse(File_(template)));

        Assert.Contains("must show the scope clauses once", error.Message);
    }

    [Theory]
    [InlineData("{instruments} {scope clauses} {definitions} {title}", false)]
    [InlineData("{instruments} {covering clauses} {exclusions} {definitions} {title}", true)]
    public void A_scope_template_in_one_block_or_in_two_is_accepted(string template, bool twoQuestions)
    {
        Assert.Equal(twoQuestions, AssessmentPrompt.Parse(File_(template)).ScopeInTwoQuestions);
    }

    private static int Count(string text, string part) => text.Split(part).Length - 1;
}

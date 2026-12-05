using Gatehouse.Core;
using Xunit;

namespace Gatehouse.Core.Tests;

public class ConfidenceRulesTests
{
    private const string Registration =
        "Refusals are decided by circulation staff who see the score and the reasons and can override both. " +
        "Error rates are sampled quarterly by the registrar's office.";

    [Fact]
    public void High_confidence_with_a_verbatim_quote_stays_high()
    {
        var finding = new ModelFinding(
            FindingResults.Met, "circulation staff who see the score and the reasons", ConfidenceLevels.High, "Staff decide.");

        var enforced = ConfidenceRules.Enforce(finding, Registration);

        Assert.Equal(ConfidenceLevels.High, enforced.Finding.Confidence);
        Assert.Null(enforced.AdjustedBecause);
    }

    [Fact]
    public void Whitespace_differences_do_not_break_a_verbatim_quote()
    {
        var finding = new ModelFinding(
            FindingResults.Met, "Error rates are  sampled\nquarterly", ConfidenceLevels.High, "Monitoring exists.");

        var enforced = ConfidenceRules.Enforce(finding, Registration);

        Assert.Equal(ConfidenceLevels.High, enforced.Finding.Confidence);
    }

    [Fact]
    public void High_confidence_without_a_verbatim_quote_becomes_medium()
    {
        var finding = new ModelFinding(
            FindingResults.Met, "Staff members review every refusal decision", ConfidenceLevels.High, "Paraphrase.");

        var enforced = ConfidenceRules.Enforce(finding, Registration);

        Assert.Equal(ConfidenceLevels.Medium, enforced.Finding.Confidence);
        Assert.NotNull(enforced.AdjustedBecause);
    }

    [Fact]
    public void A_retold_quote_with_different_case_is_not_verbatim()
    {
        var finding = new ModelFinding(
            FindingResults.Met, "error rates are sampled Quarterly", ConfidenceLevels.High, "Case changed.");

        var enforced = ConfidenceRules.Enforce(finding, Registration);

        Assert.Equal(ConfidenceLevels.Medium, enforced.Finding.Confidence);
    }

    [Fact]
    public void High_confidence_with_empty_evidence_becomes_medium()
    {
        var finding = new ModelFinding(FindingResults.NotMet, "", ConfidenceLevels.High, "Nothing quoted.");

        var enforced = ConfidenceRules.Enforce(finding, Registration);

        Assert.Equal(ConfidenceLevels.Medium, enforced.Finding.Confidence);
    }

    [Theory]
    [InlineData("high")]
    [InlineData("medium")]
    public void Unable_to_determine_is_always_low(string claimed)
    {
        var finding = new ModelFinding(FindingResults.UnableToDetermine, "", claimed, "The registration is silent.");

        var enforced = ConfidenceRules.Enforce(finding, Registration);

        Assert.Equal(ConfidenceLevels.Low, enforced.Finding.Confidence);
        Assert.NotNull(enforced.AdjustedBecause);
    }

    [Fact]
    public void Medium_and_low_are_left_as_the_model_said()
    {
        var medium = new ModelFinding(FindingResults.PartiallyMet, "a retelling", ConfidenceLevels.Medium, "");
        var low = new ModelFinding(FindingResults.NotMet, "", ConfidenceLevels.Low, "");

        Assert.Null(ConfidenceRules.Enforce(medium, Registration).AdjustedBecause);
        Assert.Null(ConfidenceRules.Enforce(low, Registration).AdjustedBecause);
    }

    private const string Requirement = "This directive applies to automated decision systems used to make administrative decisions.";

    [Fact]
    public void A_quoted_passage_inside_a_sentence_keeps_high()
    {
        // F15: the judge writes around its quotes; until 9 Nov this lost every high.
        var finding = new ModelFinding(FindingResults.Met,
            "The registration says: \"Refusals are decided by circulation staff who see the score and the reasons.\"",
            ConfidenceLevels.High, "Staff decide.");

        var enforced = ConfidenceRules.Enforce(finding, Registration);

        Assert.Equal(ConfidenceLevels.High, enforced.Finding.Confidence);
        Assert.Null(enforced.AdjustedBecause);
    }

    [Fact]
    public void Two_quotes_with_curly_marks_and_an_ellipsis_keep_high_when_every_piece_is_verbatim()
    {
        var finding = new ModelFinding(FindingResults.PartiallyMet,
            "It says \u201CRefusals are decided by circulation staff ... can override both\u201D and \"Error rates are sampled quarterly\".",
            ConfidenceLevels.High, "Oversight and sampling.");

        var enforced = ConfidenceRules.Enforce(finding, Registration);

        Assert.Equal(ConfidenceLevels.High, enforced.Finding.Confidence);
    }

    [Fact]
    public void One_retold_passage_among_true_quotes_loses_high()
    {
        var finding = new ModelFinding(FindingResults.Met,
            "\"Refusals are decided by circulation staff\" and \"staff review every refusal twice\"",
            ConfidenceLevels.High, "One quote is invented.");

        var enforced = ConfidenceRules.Enforce(finding, Registration);

        Assert.Equal(ConfidenceLevels.Medium, enforced.Finding.Confidence);
        Assert.Contains("registration's own words", enforced.AdjustedBecause);
    }

    [Fact]
    public void A_two_word_quote_alone_cannot_carry_high()
    {
        var finding = new ModelFinding(FindingResults.Met, "The registration says \"Error rates\".", ConfidenceLevels.High, "Too short.");

        var enforced = ConfidenceRules.Enforce(finding, Registration);

        Assert.Equal(ConfidenceLevels.Medium, enforced.Finding.Confidence);
    }

    [Fact]
    public void Not_applicable_may_rest_on_the_requirement_s_own_words()
    {
        var finding = new ModelFinding(FindingResults.NotApplicable,
            "The requirement says \"applies to automated decision systems used to make administrative decisions\"",
            ConfidenceLevels.High, "A scope statement.");

        Assert.Equal(ConfidenceLevels.High, ConfidenceRules.Enforce(finding, Registration, Requirement).Finding.Confidence);
        Assert.Equal(ConfidenceLevels.Medium, ConfidenceRules.Enforce(finding, Registration).Finding.Confidence);
    }

    [Fact]
    public void Met_cannot_rest_on_the_requirement_s_words_alone()
    {
        var finding = new ModelFinding(FindingResults.Met,
            "The requirement says \"applies to automated decision systems used to make administrative decisions\"",
            ConfidenceLevels.High, "Quoting the rule is not evidence that it is met.");

        var enforced = ConfidenceRules.Enforce(finding, Registration, Requirement);

        Assert.Equal(ConfidenceLevels.Medium, enforced.Finding.Confidence);
    }

    [Fact]
    public void Met_may_quote_the_requirement_beside_the_registration()
    {
        var finding = new ModelFinding(FindingResults.Met,
            "The requirement covers \"automated decision systems\"; the registration says \"Refusals are decided by circulation staff\".",
            ConfidenceLevels.High, "Both quoted exactly.");

        Assert.Equal(ConfidenceLevels.High, ConfidenceRules.Enforce(finding, Registration, Requirement).Finding.Confidence);
    }
}

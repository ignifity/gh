using System.Text.Json;
using Gatehouse.Core;
using Xunit;

namespace Gatehouse.Core.Tests;

/// <summary>
/// The scope decision from answers about each clause, asked one at a time (11 Nov 2026,
/// assessment-v11). Every condition must hold and no exclusion may hold. The model answers
/// about one clause; the application puts the answers together and leans toward judging.
/// </summary>
public class ScopeByClauseTests
{
    private const string Yes = ScopeAnswers.Yes;
    private const string No = ScopeAnswers.No;
    private const string Unable = ScopeAnswers.UnableToDetermine;

    // ---- One clause from its votes ----

    [Theory]
    [InlineData(new[] { Yes, Yes, Yes }, Yes)]
    [InlineData(new[] { No, No, No }, No)]
    [InlineData(new[] { Unable, Unable, Unable }, Unable)]
    [InlineData(new[] { No, Yes, No }, Yes)]            // one yes is enough
    [InlineData(new[] { No, No, Yes }, Yes)]
    [InlineData(new[] { Unable, Yes, No }, Yes)]
    [InlineData(new[] { No, Unable, No }, Unable)]      // no yes, and not all no
    [InlineData(new[] { Unable, No, No }, Unable)]
    [InlineData(new[] { No }, No)]
    public void A_condition_is_not_met_only_when_every_vote_says_no(string[] votes, string expected)
    {
        Assert.Equal(expected, ScopeByClause.Vote(exclusion: false, votes));
    }

    [Fact]
    public void A_vote_with_no_valid_answer_counts_as_yes_for_a_condition()
    {
        // A fault of the model must never hide requirements.
        Assert.Equal(Yes, ScopeByClause.Vote(exclusion: false, [No, null, No]));
        Assert.Equal(Yes, ScopeByClause.Vote(exclusion: false, [null, null, null]));
    }

    [Theory]
    [InlineData(new[] { Yes, Yes, Yes }, Yes)]
    [InlineData(new[] { Yes, Yes, No }, No)]            // one vote that does not see it keeps the instrument in
    [InlineData(new[] { Yes, Unable, Yes }, No)]
    [InlineData(new[] { No, No, No }, No)]
    [InlineData(new[] { Yes }, Yes)]
    public void An_exclusion_holds_only_when_every_vote_says_so(string[] votes, string expected)
    {
        Assert.Equal(expected, ScopeByClause.Vote(exclusion: true, votes));
    }

    [Fact]
    public void A_vote_with_no_valid_answer_never_makes_an_exclusion_hold()
    {
        Assert.Equal(No, ScopeByClause.Vote(exclusion: true, [Yes, null, Yes]));
        Assert.Equal(No, ScopeByClause.Vote(exclusion: true, [null, null, null]));
    }

    [Fact]
    public void A_clause_without_a_vote_is_a_fault()
    {
        Assert.Throws<ArgumentException>(() => ScopeByClause.Vote(exclusion: false, []));
        Assert.Throws<ArgumentException>(() => ScopeByClause.Vote(exclusion: true, []));
    }

    // ---- The instrument from its clauses ----

    private static (bool, string)[] Clauses(params (bool Exclusion, string Answer)[] clauses) => clauses;

    private static readonly (bool, string) DateMet = (false, Yes);
    private static readonly (bool, string) DecisionMet = (false, Yes);
    private static readonly (bool, string) NotExcluded = (true, No);

    [Fact]
    public void Every_condition_met_and_no_exclusion_gives_yes_and_names_no_clause()
    {
        Assert.Equal((Yes, (int?)null), ScopeByClause.Decide(Clauses(DateMet, DecisionMet, NotExcluded)));
    }

    [Fact]
    public void One_condition_met_is_never_enough()
    {
        // The collections scorer: bought in 2016, and it decides about people. The first grading
        // by clause read "clause 5.1 is enough" in the votes. It is not.
        Assert.Equal((No, (int?)0), ScopeByClause.Decide(Clauses((false, No), DecisionMet, NotExcluded)));
        // The people counter: bought in 2023, and it decides about nobody.
        Assert.Equal((No, (int?)1), ScopeByClause.Decide(Clauses(DateMet, (false, No), NotExcluded)));
    }

    [Fact]
    public void A_condition_left_open_gives_unable_to_determine_and_names_it()
    {
        Assert.Equal((Unable, (int?)0), ScopeByClause.Decide(Clauses((false, Unable), DecisionMet, NotExcluded)));
        Assert.Equal((Unable, (int?)1), ScopeByClause.Decide(Clauses(DateMet, (false, Unable), NotExcluded)));
    }

    [Fact]
    public void A_condition_that_is_not_met_comes_before_one_that_is_left_open()
    {
        Assert.Equal((No, (int?)1), ScopeByClause.Decide(Clauses((false, Unable), (false, No), NotExcluded)));
    }

    [Fact]
    public void An_exclusion_that_holds_comes_before_everything()
    {
        Assert.Equal((No, (int?)2), ScopeByClause.Decide(Clauses((false, No), (false, Unable), (true, Yes))));
        Assert.Equal((No, (int?)2), ScopeByClause.Decide(Clauses(DateMet, DecisionMet, (true, Yes))));
    }

    [Fact]
    public void The_first_of_two_clauses_of_one_kind_is_the_one_named()
    {
        Assert.Equal((No, (int?)0), ScopeByClause.Decide(Clauses((true, Yes), (true, Yes))));
        Assert.Equal((No, (int?)0), ScopeByClause.Decide(Clauses((false, No), (false, No))));
        Assert.Equal((Unable, (int?)1), ScopeByClause.Decide(Clauses(DateMet, (false, Unable), (false, Unable))));
    }

    [Fact]
    public void An_instrument_with_exclusions_only_covers_every_system_no_exclusion_catches()
    {
        // The Policy on Service and Digital: its one scope clause leaves out national security systems.
        Assert.Equal((Yes, (int?)null), ScopeByClause.Decide(Clauses((true, No))));
        Assert.Equal((No, (int?)0), ScopeByClause.Decide(Clauses((true, Yes))));
    }

    [Fact]
    public void An_instrument_without_a_scope_clause_applies()
    {
        Assert.Equal((Yes, (int?)null), ScopeByClause.Decide([]));
    }

    [Fact]
    public void An_answer_that_is_no_answer_of_a_clause_is_a_fault()
    {
        Assert.Throws<ArgumentException>(() => ScopeByClause.Decide(Clauses((false, "maybe"))));
        Assert.Throws<ArgumentException>(() => ScopeByClause.Decide(Clauses((true, ScopeCovered.NotAsked))));
    }

    [Theory]
    [InlineData(Yes, true)]
    [InlineData(Unable, true)]      // nothing is hidden because a fact is missing
    [InlineData(No, false)]
    public void The_requirements_are_judged_unless_the_decision_is_no(string applies, bool judged)
    {
        Assert.Equal(judged, ScopeByClause.Judged(applies));
    }

    [Fact]
    public void The_votes_and_the_decision_together_lean_toward_judging()
    {
        // Card 4 as assessment-v10 voted on it, read clause by clause: the date is not stated,
        // and two votes of three say the list is about staff, not clients.
        var date = ScopeByClause.Vote(false, [Unable, Unable, Unable]);
        var decision = ScopeByClause.Vote(false, [No, Unable, No]);
        var exclusion = ScopeByClause.Vote(true, [No, No, No]);

        var (applies, decidedBy) = ScopeByClause.Decide(Clauses((false, date), (false, decision), (true, exclusion)));

        Assert.Equal(Unable, applies);
        Assert.Equal(0, decidedBy);
        Assert.True(ScopeByClause.Judged(applies));
    }

    // ---- The contract and its reader ----

    [Fact]
    public void The_contract_gives_the_evidence_and_the_reason_before_the_answer()
    {
        using var schema = JsonDocument.Parse(ScopeClauseSchema.Json);
        string[] order = ["evidence", "explanation", "answer", "confidence"];

        Assert.Equal(order, schema.RootElement.GetProperty("properties").EnumerateObject().Select(property => property.Name).ToArray());
        Assert.Equal(order, schema.RootElement.GetProperty("required").EnumerateArray().Select(item => item.GetString()!).ToArray());
        Assert.False(schema.RootElement.GetProperty("additionalProperties").GetBoolean());
        Assert.Equal("object", schema.RootElement.GetProperty("type").GetString());
    }

    [Fact]
    public void The_contract_allows_exactly_the_three_scope_answers_and_the_three_confidence_levels()
    {
        using var schema = JsonDocument.Parse(ScopeClauseSchema.Json);
        var properties = schema.RootElement.GetProperty("properties");

        Assert.Equal(ScopeAnswers.All, properties.GetProperty("answer").GetProperty("enum").EnumerateArray().Select(item => item.GetString()!).ToArray());
        Assert.Equal(ConfidenceLevels.All, properties.GetProperty("confidence").GetProperty("enum").EnumerateArray().Select(item => item.GetString()!).ToArray());
    }

    [Fact]
    public void The_contract_has_a_name_of_its_own()
    {
        string[] others = [FindingSchema.Name, FindingSchema.ReasonFirstName, ScopeSchema.Name, ScopePartsSchema.Name, ScopePartsSchema.ReasonFirstName];

        Assert.DoesNotContain(ScopeClauseSchema.Name, others);
    }

    [Fact]
    public void A_good_answer_is_read()
    {
        var parsed = ModelScopeClauseParser.Parse(
            """{"evidence":"\"bought in 2016\"","explanation":"Bought before April 1, 2020.","answer":"no","confidence":"high"}""");

        Assert.True(parsed.Ok);
        Assert.Equal(new ModelScopeClauseAnswer("no", "\"bought in 2016\"", "high", "Bought before April 1, 2020."), parsed.Answer);
    }

    [Theory]
    [InlineData("", "empty")]
    [InlineData("not json", "not valid JSON")]
    [InlineData("[1]", "must be a JSON object")]
    [InlineData("""{"evidence":"","explanation":"","answer":"maybe","confidence":"low"}""", "answer is missing or is not")]
    [InlineData("""{"evidence":"","explanation":"","answer":"not asked","confidence":"low"}""", "answer is missing or is not")]
    [InlineData("""{"evidence":"","explanation":"","confidence":"low"}""", "answer is missing or is not")]
    [InlineData("""{"evidence":"","explanation":"","answer":"yes","confidence":"certain"}""", "confidence is missing or is not")]
    [InlineData("""{"evidence":"","explanation":"","answer":"yes"}""", "confidence is missing or is not")]
    [InlineData("""{"explanation":"","answer":"yes","confidence":"low"}""", "evidence is missing")]
    [InlineData("""{"evidence":7,"explanation":"","answer":"yes","confidence":"low"}""", "evidence is missing")]
    [InlineData("""{"evidence":"","answer":"yes","confidence":"low"}""", "explanation is missing")]
    [InlineData("""{"evidence":"","explanation":null,"answer":"yes","confidence":"low"}""", "explanation is missing")]
    public void An_answer_that_is_not_one_is_refused_with_the_reason(string json, string reason)
    {
        var parsed = ModelScopeClauseParser.Parse(json);

        Assert.False(parsed.Ok);
        Assert.Contains(reason, parsed.Error);
    }
}

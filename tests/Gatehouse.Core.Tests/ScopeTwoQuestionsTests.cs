using System.Text.Json;
using Gatehouse.Core;
using Xunit;

namespace Gatehouse.Core.Tests;

/// <summary>
/// The scope decision in two questions (10 Nov 2026). Asked whether an instrument covers a
/// system, the model answered another question for an instrument whose only scope clause is
/// an exclusion: whether the clause applies. Three votes and better words did not fix it. So
/// the model now answers two plain questions, is the system of the kind the covering clauses
/// describe and is it inside an exclusion, and the application works out the decision from
/// them and from which clauses people marked as exclusions.
/// </summary>
public class ScopeTwoQuestionsTests
{
    // The Directive: clause 1 and 2 cover, clause 3 leaves out. The Policy: one exclusion.
    private static readonly bool[] Directive = [false, false, true];
    private static readonly bool[] Policy = [true];

    private static ModelScopeParts Parts(string covered, int coveredBy, string excluded, int excludedBy) =>
        new(covered, coveredBy, excluded, excludedBy, "\"Scores library card applications\"", "medium", "The reason.");

    [Fact]
    public void The_schema_is_valid_json_with_every_field_required_and_nothing_extra_allowed()
    {
        using var schema = JsonDocument.Parse(ScopePartsSchema.Json);
        var root = schema.RootElement;

        Assert.Equal("object", root.GetProperty("type").GetString());
        Assert.False(root.GetProperty("additionalProperties").GetBoolean());
        var properties = root.GetProperty("properties").EnumerateObject().Select(p => p.Name).Order().ToArray();
        var required = root.GetProperty("required").EnumerateArray().Select(r => r.GetString()!).Order().ToArray();
        Assert.Equal(["confidence", "covered", "coveredBy", "evidence", "excluded", "excludedBy", "explanation"], properties);
        Assert.Equal(properties, required);
        Assert.Matches("^[A-Za-z0-9_-]{1,64}$", ScopePartsSchema.Name);
        Assert.NotEqual(ScopeSchema.Name, ScopePartsSchema.Name);
    }

    [Fact]
    public void The_schema_enums_are_the_answers_of_each_question()
    {
        using var schema = JsonDocument.Parse(ScopePartsSchema.Json);
        var properties = schema.RootElement.GetProperty("properties");

        Assert.Equal(ScopeCovered.All, properties.GetProperty("covered").GetProperty("enum").EnumerateArray().Select(e => e.GetString()!));
        Assert.Equal(["yes", "no"], properties.GetProperty("excluded").GetProperty("enum").EnumerateArray().Select(e => e.GetString()!));
        Assert.Equal(ConfidenceLevels.All, properties.GetProperty("confidence").GetProperty("enum").EnumerateArray().Select(e => e.GetString()!));
        Assert.Equal("integer", properties.GetProperty("coveredBy").GetProperty("type").GetString());
        Assert.Equal("integer", properties.GetProperty("excludedBy").GetProperty("type").GetString());
    }

    [Fact]
    public void A_valid_answer_parses()
    {
        var parsed = ModelScopePartsParser.Parse(
            """{"covered":"yes","coveredBy":2,"excluded":"no","excludedBy":0,"evidence":"Staff decide.","confidence":"high","explanation":"It assists a decision."}""");

        Assert.True(parsed.Ok, parsed.Error);
        Assert.Equal(new ModelScopeParts("yes", 2, "no", 0, "Staff decide.", "high", "It assists a decision."), parsed.Parts);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("""{"covered":"maybe","coveredBy":0,"excluded":"no","excludedBy":0,"evidence":"","confidence":"low","explanation":""}""")]
    [InlineData("""{"covered":"yes","coveredBy":0,"excluded":"unable to determine","excludedBy":0,"evidence":"","confidence":"low","explanation":""}""")]
    [InlineData("""{"covered":"yes","coveredBy":0,"excluded":"not asked","excludedBy":0,"evidence":"","confidence":"low","explanation":""}""")]
    [InlineData("""{"coveredBy":0,"excluded":"no","excludedBy":0,"evidence":"","confidence":"low","explanation":""}""")]
    [InlineData("""{"covered":"yes","coveredBy":0,"excludedBy":0,"evidence":"","confidence":"low","explanation":""}""")]
    [InlineData("""{"covered":"yes","coveredBy":-1,"excluded":"no","excludedBy":0,"evidence":"","confidence":"low","explanation":""}""")]
    [InlineData("""{"covered":"yes","coveredBy":0,"excluded":"no","excludedBy":"1","evidence":"","confidence":"low","explanation":""}""")]
    [InlineData("""{"covered":"yes","coveredBy":0,"excluded":"no","excludedBy":1.5,"evidence":"","confidence":"low","explanation":""}""")]
    [InlineData("""{"covered":"yes","coveredBy":0,"excluded":"no","excludedBy":0,"evidence":"","confidence":"sure","explanation":""}""")]
    [InlineData("""{"covered":"yes","coveredBy":0,"excluded":"no","excludedBy":0,"confidence":"low","explanation":""}""")]
    [InlineData("""{"covered":"yes","coveredBy":0,"excluded":"no","excludedBy":0,"evidence":"","confidence":"low"}""")]
    [InlineData("""{"applies":"yes","decidedBy":1,"evidence":"","confidence":"low","explanation":""}""")] // the answer of the one question contract
    public void A_bad_answer_is_refused_with_a_reason(string json)
    {
        var parsed = ModelScopePartsParser.Parse(json);

        Assert.False(parsed.Ok);
        Assert.False(string.IsNullOrWhiteSpace(parsed.Error));
    }

    [Fact]
    public void An_instrument_with_only_exclusions_covers_a_system_that_no_exclusion_catches()
    {
        // The fault of 10 November: for the Policy the model said "no" 8 times of 9, with a
        // right reason. Now it is never asked that. Not excluded is covered, in code.
        var decision = ScopeParts.Combine(Parts(ScopeCovered.NotAsked, 0, "no", 0), Policy);

        Assert.True(decision.Ok, decision.Error);
        Assert.Equal(ScopeAnswers.Yes, decision.Answer!.Applies);
        Assert.Equal(0, decision.Answer.DecidedBy);
        Assert.Equal("The reason.", decision.Answer.Explanation);
        Assert.Equal("medium", decision.Answer.Confidence);
    }

    [Theory]
    [InlineData("no")]                   // "the system is not a national security system", read as not covered
    [InlineData("unable to determine")]
    [InlineData("yes")]
    public void With_no_covering_clause_the_first_answer_decides_nothing(string covered)
    {
        var decision = ScopeParts.Combine(Parts(covered, 1, "no", 0), Policy);

        Assert.Equal(ScopeAnswers.Yes, decision.Answer!.Applies);
        Assert.Equal(0, decision.Answer.DecidedBy); // clause 1 is an exclusion, so it is not what covers the system
    }

    [Fact]
    public void A_system_inside_an_exclusion_is_left_out_and_the_exclusion_is_the_clause_that_decided()
    {
        var policy = ScopeParts.Combine(Parts(ScopeCovered.NotAsked, 0, "yes", 1), Policy);
        var directive = ScopeParts.Combine(Parts("yes", 2, "yes", 3), Directive);

        Assert.Equal((ScopeAnswers.No, 1), (policy.Answer!.Applies, policy.Answer.DecidedBy));
        Assert.Equal((ScopeAnswers.No, 3), (directive.Answer!.Applies, directive.Answer.DecidedBy)); // the exclusion wins over a yes
    }

    [Theory]
    [InlineData("yes", 2, 2)]
    [InlineData("no", 2, 2)]
    [InlineData("unable to determine", 0, 0)]
    [InlineData("yes", 3, 0)]   // clause 3 is an exclusion: it cannot be what covers the system
    [InlineData("yes", 9, 0)]   // no such clause
    public void With_covering_clauses_and_no_exclusion_that_holds_the_first_answer_is_the_decision(string covered, int coveredBy, int decidedBy)
    {
        var decision = ScopeParts.Combine(Parts(covered, coveredBy, "no", 0), Directive);

        Assert.True(decision.Ok, decision.Error);
        Assert.Equal((covered, decidedBy), (decision.Answer!.Applies, decision.Answer.DecidedBy));
    }

    [Theory]
    [InlineData(0)]   // no clause named
    [InlineData(1)]   // a covering clause
    [InlineData(4)]   // no such clause
    public void An_exclusion_that_is_said_to_hold_must_be_an_exclusion(int excludedBy)
    {
        // An answer that leaves an instrument out must point at the clause that leaves it out.
        // One that cannot is not a valid answer: the hub asks again, and never hides requirements on it.
        var decision = ScopeParts.Combine(Parts("yes", 1, "yes", excludedBy), Directive);

        Assert.False(decision.Ok);
        Assert.Contains("not an exclusion", decision.Error);
    }

    [Fact]
    public void Not_asked_is_not_an_answer_when_the_instrument_has_covering_clauses()
    {
        var decision = ScopeParts.Combine(Parts(ScopeCovered.NotAsked, 0, "no", 0), Directive);

        Assert.False(decision.Ok);
        Assert.Contains("covering", decision.Error);
    }

    [Fact]
    public void An_instrument_without_exclusions_is_decided_by_the_first_answer_alone()
    {
        var decision = ScopeParts.Combine(Parts("no", 1, "no", 0), [false, false]);

        Assert.Equal((ScopeAnswers.No, 1), (decision.Answer!.Applies, decision.Answer.DecidedBy));
    }
}

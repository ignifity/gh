using System.Text.Json;
using Gatehouse.Core;
using Xunit;

namespace Gatehouse.Core.Tests;

/// <summary>The contract of a scope answer: the schema the model must follow, and the parser
/// that checks what comes back, so a clause can be cited and never invented.</summary>
public class ScopeContractTests
{
    [Fact]
    public void The_schema_is_valid_json_with_every_field_required_and_nothing_extra_allowed()
    {
        using var schema = JsonDocument.Parse(ScopeSchema.Json);
        var root = schema.RootElement;

        Assert.Equal("object", root.GetProperty("type").GetString());
        Assert.False(root.GetProperty("additionalProperties").GetBoolean());
        var properties = root.GetProperty("properties").EnumerateObject().Select(p => p.Name).Order().ToArray();
        var required = root.GetProperty("required").EnumerateArray().Select(r => r.GetString()!).Order().ToArray();
        Assert.Equal(["applies", "confidence", "decidedBy", "evidence", "explanation"], properties);
        Assert.Equal(properties, required);
    }

    [Fact]
    public void The_schema_enums_are_exactly_the_three_answers_and_the_three_confidence_levels()
    {
        using var schema = JsonDocument.Parse(ScopeSchema.Json);
        var properties = schema.RootElement.GetProperty("properties");

        Assert.Equal(ScopeAnswers.All, properties.GetProperty("applies").GetProperty("enum").EnumerateArray().Select(e => e.GetString()!));
        Assert.Equal(ConfidenceLevels.All, properties.GetProperty("confidence").GetProperty("enum").EnumerateArray().Select(e => e.GetString()!));
        Assert.Equal("integer", properties.GetProperty("decidedBy").GetProperty("type").GetString());
    }

    [Fact]
    public void A_valid_answer_parses()
    {
        var parsed = ModelScopeParser.Parse(
            """{"applies":"no","decidedBy":2,"evidence":"Staff send the notices.","confidence":"high","explanation":"It decides nothing."}""");

        Assert.True(parsed.Ok, parsed.Error);
        Assert.Equal(new ModelScopeAnswer("no", 2, "Staff send the notices.", "high", "It decides nothing."), parsed.Answer);
    }

    [Fact]
    public void No_deciding_clause_and_empty_evidence_are_allowed()
    {
        var parsed = ModelScopeParser.Parse(
            """{"applies":"unable to determine","decidedBy":0,"evidence":"","confidence":"low","explanation":"The entry does not say."}""");

        Assert.True(parsed.Ok, parsed.Error);
        Assert.Equal(0, parsed.Answer!.DecidedBy);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("""{"applies":"maybe","decidedBy":1,"evidence":"","confidence":"low","explanation":""}""")]
    [InlineData("""{"applies":"not applicable","decidedBy":1,"evidence":"","confidence":"low","explanation":""}""")]
    [InlineData("""{"decidedBy":1,"evidence":"","confidence":"low","explanation":""}""")]
    [InlineData("""{"applies":"yes","decidedBy":"1","evidence":"","confidence":"low","explanation":""}""")]
    [InlineData("""{"applies":"yes","decidedBy":-1,"evidence":"","confidence":"low","explanation":""}""")]
    [InlineData("""{"applies":"yes","decidedBy":1.5,"evidence":"","confidence":"low","explanation":""}""")]
    [InlineData("""{"applies":"yes","evidence":"","confidence":"low","explanation":""}""")]
    [InlineData("""{"applies":"yes","decidedBy":1,"evidence":"","confidence":"certain","explanation":""}""")]
    [InlineData("""{"applies":"yes","decidedBy":1,"confidence":"low","explanation":""}""")]
    [InlineData("""{"applies":"yes","decidedBy":1,"evidence":"","confidence":"low"}""")]
    public void A_bad_answer_is_refused_with_a_reason(string json)
    {
        var parsed = ModelScopeParser.Parse(json);

        Assert.False(parsed.Ok);
        Assert.False(string.IsNullOrWhiteSpace(parsed.Error));
    }
}

using System.Text.Json;
using Gatehouse.Core;
using Xunit;

namespace Gatehouse.Core.Tests;

public class FindingContractTests
{
    [Fact]
    public void The_schema_is_valid_json_with_every_field_required_and_nothing_extra_allowed()
    {
        using var schema = JsonDocument.Parse(FindingSchema.Json);
        var root = schema.RootElement;

        Assert.Equal("object", root.GetProperty("type").GetString());
        Assert.False(root.GetProperty("additionalProperties").GetBoolean());

        var properties = root.GetProperty("properties").EnumerateObject().Select(p => p.Name).Order().ToArray();
        var required = root.GetProperty("required").EnumerateArray().Select(e => e.GetString()).Order().ToArray();
        Assert.Equal(["confidence", "evidence", "explanation", "result"], properties);
        Assert.Equal(properties, required);
    }

    [Fact]
    public void The_schema_enums_are_exactly_the_five_result_words_and_three_confidence_levels()
    {
        using var schema = JsonDocument.Parse(FindingSchema.Json);
        var properties = schema.RootElement.GetProperty("properties");

        var results = properties.GetProperty("result").GetProperty("enum")
            .EnumerateArray().Select(e => e.GetString()).ToArray();
        var confidences = properties.GetProperty("confidence").GetProperty("enum")
            .EnumerateArray().Select(e => e.GetString()).ToArray();

        Assert.Equal(FindingResults.All, results);
        Assert.Equal(ConfidenceLevels.All, confidences);
    }

    [Fact]
    public void A_valid_model_answer_parses()
    {
        var parse = ModelFindingParser.Parse(
            """{"result":"partially met","evidence":"Error rates are sampled quarterly","confidence":"medium","explanation":"Monitoring exists but no drift measure."}""");

        Assert.True(parse.Ok);
        Assert.Equal(FindingResults.PartiallyMet, parse.Finding!.Result);
        Assert.Equal(ConfidenceLevels.Medium, parse.Finding.Confidence);
    }

    [Fact]
    public void Empty_evidence_is_allowed_because_a_silent_registration_has_nothing_to_quote()
    {
        var parse = ModelFindingParser.Parse(
            """{"result":"unable to determine","evidence":"","confidence":"low","explanation":"The registration says nothing about retention."}""");

        Assert.True(parse.Ok);
        Assert.Equal("", parse.Finding!.Evidence);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json at all")]
    [InlineData("[]")]
    [InlineData("""{"result":"mostly met","evidence":"","confidence":"low","explanation":""}""")]
    [InlineData("""{"result":"met","evidence":"","confidence":"certain","explanation":""}""")]
    [InlineData("""{"result":"met","evidence":"","confidence":"high"}""")]
    [InlineData("""{"result":"met","evidence":7,"confidence":"high","explanation":""}""")]
    public void A_bad_model_answer_is_refused_with_a_reason(string json)
    {
        var parse = ModelFindingParser.Parse(json);

        Assert.False(parse.Ok);
        Assert.False(string.IsNullOrWhiteSpace(parse.Error));
    }

    [Fact]
    public void The_fallback_after_a_failed_retry_is_unable_to_determine_at_low_confidence()
    {
        var fallback = ModelFindingParser.InvalidOutputFallback;

        Assert.Equal(FindingResults.UnableToDetermine, fallback.Result);
        Assert.Equal(ConfidenceLevels.Low, fallback.Confidence);
        Assert.Equal("", fallback.Evidence);
        Assert.Equal("model output invalid", fallback.Explanation);
    }
}

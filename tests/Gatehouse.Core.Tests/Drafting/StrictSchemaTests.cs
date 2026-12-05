using System.Text.Json;
using Gatehouse.Core.Drafting;
using Xunit;

namespace Gatehouse.Core.Tests;

/// <summary>A JSON value held against a strict schema by code. The schema of a draft
/// registration and its cases hold the same reader through the checks of a draft
/// (RegistrationDraftChecksTests); here are the forms that schema does not use.</summary>
public class StrictSchemaTests
{
    [Fact]
    public void The_reader_of_a_schema_knows_the_other_forms_a_strict_schema_may_use()
    {
        var schema = JsonDocument.Parse("""
            {"type":"object","additionalProperties":false,"required":["count","share","done","none","either","more"],
             "properties":{"count":{"type":"integer"},"share":{"type":"number"},"done":{"type":"boolean"},"none":{"type":"null"},
               "either":{"anyOf":[{"type":"string"},{"type":"null"}]},
               "more":{"type":"array","items":{"$ref":"#/$defs/one"}}},
             "$defs":{"one":{"type":"object","additionalProperties":false,"required":["word"],"properties":{"word":{"type":"string","enum":["a","b"]}}}}}
            """).RootElement;
        List<string> Paths(string value) =>
            [.. StrictSchema.Problems(JsonDocument.Parse(value).RootElement, schema).Select(problem => problem.Path + " " + problem.Sentence)];

        Assert.Empty(Paths("""{"count":3,"share":0.5,"done":true,"none":null,"either":null,"more":[{"word":"a"}]}"""));
        Assert.Empty(Paths("""{"count":3,"share":2,"done":false,"none":null,"either":"x","more":[]}"""));
        Assert.Equal(
            new[]
            {
                "$.count is not a integer", "$.share is not a number", "$.done is not true or false", "$.none is not null",
                "$.either is none of the forms the schema allows", "$.more[1].word is \"c\", and the schema allows a, b",
            },
            Paths("""{"count":3.5,"share":"half","done":"yes","none":0,"either":7,"more":[{"word":"a"},{"word":"c"}]}"""));
        Assert.Equal(new[] { "$ lacks the field more" }, Paths("""{"count":3,"share":2,"done":false,"none":null,"either":"x"}"""));
        Assert.Equal(new[] { "$.more is not a list" }, Paths("""{"count":3,"share":2,"done":false,"none":null,"either":"x","more":{}}"""));
    }

    [Fact]
    public void A_schema_this_reader_can_not_read_stops_with_the_reason()
    {
        var value = JsonDocument.Parse("{\"a\":1}").RootElement;
        Assert.Throws<InvalidOperationException>(() =>
            StrictSchema.Problems(value, JsonDocument.Parse("""{"type":"object","properties":{"a":{"type":"text"}}}""").RootElement));
        var lost = Assert.Throws<InvalidOperationException>(() =>
            StrictSchema.Problems(value, JsonDocument.Parse("""{"type":"object","properties":{"a":{"$ref":"#/$defs/gone"}}}""").RootElement));
        Assert.Contains("names nothing in $defs", lost.Message);
    }
}

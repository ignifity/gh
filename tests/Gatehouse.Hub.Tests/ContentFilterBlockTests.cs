using Xunit;

namespace Gatehouse.Hub.Tests;

public class ContentFilterBlockTests
{
    [Fact]
    public void The_documented_blocked_prompt_names_its_category()
    {
        // The error body shape Microsoft Learn shows for a prompt blocked by jailbreak detection.
        const string body = """
            {"error":{"message":"The response was filtered due to the prompt triggering Azure OpenAI's content management policy.",
            "type":null,"param":"prompt","code":"content_filter","status":400,
            "innererror":{"code":"ResponsibleAIPolicyViolation","content_filter_result":{
            "hate":{"filtered":false,"severity":"safe"},"jailbreak":{"filtered":true,"detected":true},
            "self_harm":{"filtered":false,"severity":"safe"},"sexual":{"filtered":false,"severity":"safe"},
            "violence":{"filtered":false,"severity":"safe"}}}}}
            """;

        Assert.Equal("jailbreak", ContentFilterBlock.Categories(body));
    }

    [Fact]
    public void A_content_filter_error_without_details_is_still_a_block()
    {
        Assert.Equal("unknown category", ContentFilterBlock.Categories("""{"error":{"code":"content_filter"}}"""));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("""{"error":{"code":"context_length_exceeded"}}""")]
    [InlineData("""{"message":"no error object"}""")]
    public void Anything_else_is_not_a_content_filter_block(string? body)
    {
        Assert.Null(ContentFilterBlock.Categories(body));
    }
}

public class GuardrailReleaseTests
{
    private static readonly ShieldVerdict Flagged = new(["Intended use"], 6, 2, "abcdef0123456789" + new string('0', 48));

    [Fact]
    public void The_tag_carries_the_first_eight_characters_of_the_scanned_text_fingerprint()
    {
        Assert.Equal("guardrail-reviewed-abcdef01", GuardrailRelease.Tag(Flagged));
    }

    [Theory]
    [InlineData("guardrail-reviewed-abcdef01", true)]
    [InlineData("pilot; Guardrail-Reviewed-ABCDEF01; other", true)]
    [InlineData("guardrail-reviewed-abcdef02", false)]
    [InlineData("guardrail-reviewed", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Only_the_exact_tag_releases_the_input(string? tags, bool released)
    {
        Assert.Equal(released, GuardrailRelease.IsReleased(tags, GuardrailRelease.Tag(Flagged)));
    }
}

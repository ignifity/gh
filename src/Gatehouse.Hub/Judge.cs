using System.ClientModel;
using Azure.AI.OpenAI;
using Gatehouse.Core;
using Microsoft.Extensions.Logging;
using OpenAI.Chat;

namespace Gatehouse.Hub;

/// <summary>One model answer: the JSON text, or a refusal, plus the token counts for the
/// usage line and the cost question (spoke-design decision 2), and how many times the call
/// waited out a rate limit before it was answered. ContentFilter names the categories when
/// the deployment's content filter blocked the prompt (HTTP 400 content_filter): no model saw
/// it, so there is no text. ReasoningTokens is the part of the output tokens the model spent
/// reasoning before it wrote the answer: zero means it did not reason.</summary>
public sealed record JudgeAnswer(
    string? Text, string? Refusal, int InputTokens, int OutputTokens, int RateLimitWaits = 0, string? ContentFilter = null,
    int ReasoningTokens = 0);

/// <summary>
/// Reads a blocked prompt's error body. The documented shape (Microsoft Learn, content
/// filtering and the troubleshooting page, read 8 Nov 2026): HTTP 400, error.code
/// "content_filter", innererror.content_filter_result with one entry per category, each with
/// filtered true or false (jailbreak, hate, sexual, violence, self_harm, ...).
/// </summary>
public static class ContentFilterBlock
{
    /// <summary>The filtered categories joined ("jailbreak"), "unknown category" when the body
    /// says content_filter without naming one, or null when it is not a content filter block.</summary>
    public static string? Categories(string? body)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return null;
        }

        try
        {
            using var json = System.Text.Json.JsonDocument.Parse(body);
            if (!json.RootElement.TryGetProperty("error", out var error)
                || !error.TryGetProperty("code", out var code)
                || code.GetString() != "content_filter")
            {
                return null;
            }

            var filtered = new List<string>();
            if (error.TryGetProperty("innererror", out var inner)
                && inner.TryGetProperty("content_filter_result", out var results)
                && results.ValueKind == System.Text.Json.JsonValueKind.Object)
            {
                foreach (var category in results.EnumerateObject())
                {
                    if (category.Value.ValueKind == System.Text.Json.JsonValueKind.Object
                        && category.Value.TryGetProperty("filtered", out var flag)
                        && flag.ValueKind == System.Text.Json.JsonValueKind.True)
                    {
                        filtered.Add(category.Name);
                    }
                }
            }

            return filtered.Count > 0 ? string.Join(", ", filtered) : "unknown category";
        }
        catch (System.Text.Json.JsonException)
        {
            return null;
        }
    }
}

/// <summary>The strict output contract of one kind of model call: its name and its JSON schema.
/// Four kinds exist: a finding for one requirement, a scope decision for a group of instruments
/// (prompts assessment-v7 and v8), the two scope questions the application combines into
/// that decision (assessment-v9 and v10), and one scope clause asked alone (assessment-v11 on). The finding and the two questions also exist with the
/// evidence and the reason before the answer (assessment-v10 on), and the finding exists as an
/// answer by part, from which the application works out the result (assessment-v12 on). ReasoningEffort is how hard
/// the model is asked to think before it answers, as the prompt file sets it; null sends
/// nothing, and the model's own default holds.</summary>
public sealed record AnswerSchema(string Name, string Json)
{
    public static readonly AnswerSchema Finding = new(FindingSchema.Name, FindingSchema.Json);
    public static readonly AnswerSchema FindingReasonFirst = new(FindingSchema.ReasonFirstName, FindingSchema.ReasonFirstJson);
    public static readonly AnswerSchema FindingByPart = new(FindingByPartSchema.Name, FindingByPartSchema.Json);
    public static readonly AnswerSchema Scope = new(ScopeSchema.Name, ScopeSchema.Json);
    public static readonly AnswerSchema ScopeParts = new(ScopePartsSchema.Name, ScopePartsSchema.Json);
    public static readonly AnswerSchema ScopePartsReasonFirst = new(ScopePartsSchema.ReasonFirstName, ScopePartsSchema.ReasonFirstJson);
    public static readonly AnswerSchema ScopeClause = new(ScopeClauseSchema.Name, ScopeClauseSchema.Json);

    public string? ReasoningEffort { get; init; }

    /// <summary>True for the contracts of a scope decision, in any form.</summary>
    public bool ForScope => Name == ScopeSchema.Name || Name == ScopePartsSchema.Name || Name == ScopePartsSchema.ReasonFirstName
        || Name == ScopeClauseSchema.Name;

    /// <summary>The contract a prompt asks a finding with: an answer by part when the prompt
    /// says so, otherwise the finding itself, with the reason first when the prompt says so.</summary>
    public static AnswerSchema FindingOf(AssessmentPrompt prompt) =>
        (prompt.AnswerByPart ? FindingByPart : prompt.ReasonFirst ? FindingReasonFirst : Finding)
            with { ReasoningEffort = prompt.ReasoningEffort };

    /// <summary>The contract a prompt asks its scope question with: the decision in one block,
    /// or the two questions, with the reason first when the prompt says so.</summary>
    public static AnswerSchema ScopeOf(AssessmentPrompt prompt) =>
        (!prompt.ScopeInTwoQuestions ? Scope : prompt.ReasonFirst ? ScopePartsReasonFirst : ScopeParts)
            with { ReasoningEffort = prompt.ScopeReasoningEffort };

    /// <summary>The contract for one scope clause asked alone (assessment-v11 on).</summary>
    public static AnswerSchema ScopeClauseOf(AssessmentPrompt prompt) =>
        ScopeClause with { ReasoningEffort = prompt.ScopeReasoningEffort };
}

/// <summary>The judge model behind an interface, so the spoke's behaviour is proven with a
/// fake and the live client is exercised in the PR D runs.</summary>
public interface IJudge
{
    Task<JudgeAnswer> AskAsync(AnswerSchema schema, string developerMessage, string userMessage, CancellationToken cancellationToken);
}

public static class JudgeCalls
{
    /// <summary>One requirement judged: the finding contract.</summary>
    public static Task<JudgeAnswer> AskAsync(
        this IJudge judge, string developerMessage, string userMessage, CancellationToken cancellationToken) =>
        judge.AskAsync(AnswerSchema.Finding, developerMessage, userMessage, cancellationToken);
}

/// <summary>
/// The live judge: gatehouse-judge on gatehouseai through Azure.AI.OpenAI. Strict
/// json_schema output, and deliberately no temperature or top_p, which the reasoning
/// family rejects (spoke-design, verified platform facts, 5 Nov 2026).
///
/// The reasoning effort is sent only when the contract carries one (prompts from
/// assessment-v10 on). ChatCompletionOptions.ReasoningEffortLevel came with OpenAI 2.2.0, so
/// the hub moved from Azure.AI.OpenAI 2.1.0 to 2.9.0-beta.1 for it (11 Nov 2026; the
/// changelogs of both libraries). The member is marked experimental there (OPENAI001;
/// Microsoft Learn, Azure OpenAI reasoning models, read 11 Nov 2026).
///
/// No output token cap, a logged deviation from the design's 1500 (decisions.md, 5 Nov):
/// the first live run proved the pinned 2.1.0 client sends the cap as max_tokens, which
/// gpt-5.4-mini refuses, and the SDK's experimental opt in for the new name throws on a
/// fresh options object. The strict schema keeps answers short, the usage line prices
/// every run, and the budget alert is the backstop; the cap returns with an SDK upgrade.
///
/// A 429 is waited out per call (RateLimitRetry), so a rate limited card slows down instead
/// of failing its work message (live walk, 6 Nov 2026).
///
/// sendsReasoningEffort is false for a deployment of a model that does not reason, such as
/// gpt-4o: it refuses the setting, so the effort a prompt file names is then not sent
/// (13 Nov 2026; a judge the operator named, NamedJudges).
/// </summary>
public sealed class AzureOpenAIJudge(
    AzureOpenAIClient client, string deployment, ILogger<AzureOpenAIJudge> logger, bool sendsReasoningEffort = true) : IJudge
{
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, ChatResponseFormat> Formats = new(StringComparer.Ordinal);

    /// <summary>The strict json_schema format of a contract, built once for each.</summary>
    private static ChatResponseFormat FormatOf(AnswerSchema schema) => Formats.GetOrAdd(
        schema.Name,
        _ => ChatResponseFormat.CreateJsonSchemaFormat(schema.Name, BinaryData.FromString(schema.Json), jsonSchemaIsStrict: true));

    private readonly RateLimitRetry _retry = new(RateLimitRetry.AzureOpenAI, Task.Delay);

    /// <summary>What goes with a call beside the two messages: the strict output contract, for
    /// every deployment, and the reasoning effort of the contract, for a deployment that takes one.</summary>
    public static ChatCompletionOptions OptionsOf(AnswerSchema schema, bool sendsReasoningEffort)
    {
        var options = new ChatCompletionOptions
        {
            ResponseFormat = FormatOf(schema),
        };
        if (schema.ReasoningEffort is not null && sendsReasoningEffort)
        {
#pragma warning disable OPENAI001 // an experimental member of the OpenAI library; see the class summary
            options.ReasoningEffortLevel = new ChatReasoningEffortLevel(schema.ReasoningEffort);
#pragma warning restore OPENAI001
        }

        return options;
    }

    public async Task<JudgeAnswer> AskAsync(
        AnswerSchema schema, string developerMessage, string userMessage, CancellationToken cancellationToken)
    {
        var options = OptionsOf(schema, sendsReasoningEffort);

        ChatCompletion completion;
        int waits;
        try
        {
            (completion, waits) = await _retry.RunAsync(
                async token => (await client.GetChatClient(deployment).CompleteChatAsync(
                    [new SystemChatMessage(developerMessage), new UserChatMessage(userMessage)],
                    options,
                    token)).Value,
                (attempt, wait) => logger.LogWarning(
                    "Judge rate limited (429) on attempt {Attempt}; waiting {Seconds:F1}s before trying the call again.",
                    attempt, wait.TotalSeconds),
                cancellationToken);
        }
        catch (ClientResultException exception) when (exception.Status == 400
            && ContentFilterBlock.Categories(exception.GetRawResponse()?.Content?.ToString()) is { } categories)
        {
            // A blocked prompt is an outcome for this one requirement, not a failure of the run:
            // retrying the message five times only dead letters the whole card (8 Nov 2026).
            logger.LogWarning("The content filter blocked a judge prompt: {Categories}.", categories);
            return new JudgeAnswer(null, null, 0, 0, 0, categories);
        }

        var text = completion.Content.Count > 0 ? completion.Content[0].Text : null;
        return new JudgeAnswer(
            text,
            completion.Refusal,
            completion.Usage?.InputTokenCount ?? 0,
            completion.Usage?.OutputTokenCount ?? 0,
            waits,
            ReasoningTokens: completion.Usage?.OutputTokenDetails?.ReasoningTokenCount ?? 0);
    }
}

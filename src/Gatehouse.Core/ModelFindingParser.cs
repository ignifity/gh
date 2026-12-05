using System.Text.Json;

namespace Gatehouse.Core;

public readonly record struct FindingParse(ModelFinding? Finding, string? Error)
{
    public bool Ok => Finding is not null;
}

/// <summary>
/// Reads and checks one model answer. Strict structured output makes a bad answer rare,
/// but the spoke still retries once on a refusal here and then records the fallback below
/// (spoke-design decision 8), so a requirement is never silently dropped.
/// </summary>
public static class ModelFindingParser
{
    /// <summary>What a run records when the model's output stayed invalid after the one retry.</summary>
    public static readonly ModelFinding InvalidOutputFallback = new(
        FindingResults.UnableToDetermine, "", ConfidenceLevels.Low, "model output invalid");

    /// <summary>What a run records when the deployment's content filter blocked the prompt for a
    /// requirement twice: no model judged it, so a person must, and the finding says so.</summary>
    public static ModelFinding ContentFilterFallback(string categories) => new(
        FindingResults.UnableToDetermine,
        "",
        ConfidenceLevels.Low,
        $"The model's content filter blocked the prompt for this requirement ({categories}), so no model judged it. " +
        "A person must assess this requirement against the registration.");

    public static FindingParse Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return Fail("The model answer is empty.");
        }

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json);
        }
        catch (JsonException)
        {
            return Fail("The model answer is not valid JSON.");
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return Fail("The model answer must be a JSON object.");
            }

            if (!TryString(root, "result", out var result)) return Fail("result is missing or not a string.");
            if (!FindingResults.All.Contains(result))
            {
                return Fail($"result \"{result}\" is not one of the five finding words.");
            }

            if (!TryString(root, "confidence", out var confidence)) return Fail("confidence is missing or not a string.");
            if (!ConfidenceLevels.All.Contains(confidence))
            {
                return Fail($"confidence \"{confidence}\" is not high, medium or low.");
            }

            // Evidence and explanation may legitimately be empty (a silent registration has
            // nothing to quote), so only their presence and type are checked.
            if (!root.TryGetProperty("evidence", out var evidence) || evidence.ValueKind != JsonValueKind.String)
            {
                return Fail("evidence is missing or not a string.");
            }

            if (!root.TryGetProperty("explanation", out var explanation) || explanation.ValueKind != JsonValueKind.String)
            {
                return Fail("explanation is missing or not a string.");
            }

            return new FindingParse(
                new ModelFinding(result, evidence.GetString()!, confidence, explanation.GetString()!), null);
        }
    }

    private static bool TryString(JsonElement element, string name, out string value)
    {
        value = string.Empty;
        if (!element.TryGetProperty(name, out var property) || property.ValueKind != JsonValueKind.String)
        {
            return false;
        }

        var text = property.GetString();
        if (string.IsNullOrEmpty(text))
        {
            return false;
        }

        value = text;
        return true;
    }

    private static FindingParse Fail(string error) => new(null, error);
}

using System.Text.Json;

namespace Gatehouse.Core;

/// <summary>The three answers of a scope decision: does the instrument cover this system.</summary>
public static class ScopeAnswers
{
    public const string Yes = "yes";
    public const string No = "no";
    public const string UnableToDetermine = "unable to determine";

    public static readonly IReadOnlyList<string> All = [Yes, No, UnableToDetermine];
}

/// <summary>
/// What the model returns for one scope decision, and nothing more. DecidedBy is the number of
/// the scope clause that decided, as the user message numbered them, or 0 when none did in
/// particular; code maps it to the chunk, so a clause can be cited and never invented.
/// </summary>
public sealed record ModelScopeAnswer(string Applies, int DecidedBy, string Evidence, string Confidence, string Explanation);

/// <summary>
/// The strict structured output contract for the scope decision, the same shape of rules as
/// <see cref="FindingSchema"/>: every field required, additionalProperties false, enums only.
/// The string goes to the API verbatim; a test parses it and keeps it equal to the constants.
/// </summary>
public static class ScopeSchema
{
    public const string Name = "scope_decision";

    public const string Json = """
        {
          "type": "object",
          "properties": {
            "applies": {
              "type": "string",
              "enum": ["yes", "no", "unable to determine"]
            },
            "decidedBy": { "type": "integer" },
            "evidence": { "type": "string" },
            "confidence": {
              "type": "string",
              "enum": ["high", "medium", "low"]
            },
            "explanation": { "type": "string" }
          },
          "required": ["applies", "decidedBy", "evidence", "confidence", "explanation"],
          "additionalProperties": false
        }
        """;
}

public readonly record struct ScopeParse(ModelScopeAnswer? Answer, string? Error)
{
    public bool Ok => Answer is not null;
}

/// <summary>Reads and checks one scope answer, as <see cref="ModelFindingParser"/> does for a
/// finding. A bad answer is refused with the reason; the hub decides what a refusal means.</summary>
public static class ModelScopeParser
{
    public static ScopeParse Parse(string? json)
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

            if (!root.TryGetProperty("applies", out var applies) || applies.ValueKind != JsonValueKind.String
                || !ScopeAnswers.All.Contains(applies.GetString()))
            {
                return Fail("applies is missing or is not yes, no or unable to determine.");
            }

            if (!root.TryGetProperty("decidedBy", out var decidedBy) || decidedBy.ValueKind != JsonValueKind.Number
                || !decidedBy.TryGetInt32(out var clause) || clause < 0)
            {
                return Fail("decidedBy is missing or is not a whole number from 0 up.");
            }

            if (!root.TryGetProperty("confidence", out var confidence) || confidence.ValueKind != JsonValueKind.String
                || !ConfidenceLevels.All.Contains(confidence.GetString()))
            {
                return Fail("confidence is missing or is not high, medium or low.");
            }

            if (!root.TryGetProperty("evidence", out var evidence) || evidence.ValueKind != JsonValueKind.String)
            {
                return Fail("evidence is missing or not a string.");
            }

            if (!root.TryGetProperty("explanation", out var explanation) || explanation.ValueKind != JsonValueKind.String)
            {
                return Fail("explanation is missing or not a string.");
            }

            return new ScopeParse(
                new ModelScopeAnswer(
                    applies.GetString()!, clause, evidence.GetString()!, confidence.GetString()!, explanation.GetString()!),
                null);
        }
    }

    private static ScopeParse Fail(string error) => new(null, error);
}

/// <summary>
/// The answers to the first of the two scope questions (prompts from assessment-v9 on): do the
/// facts show a system of the kind the covering clauses describe. "not asked" is the answer
/// when the instrument has no covering clause, only exclusions.
/// </summary>
public static class ScopeCovered
{
    public const string NotAsked = "not asked";

    public static readonly IReadOnlyList<string> All =
        [ScopeAnswers.Yes, ScopeAnswers.No, ScopeAnswers.UnableToDetermine, NotAsked];
}

/// <summary>
/// What the model returns when the scope decision is asked as two questions. Covered: is the
/// system of the kind the covering clauses describe. Excluded: does a fact place it inside an
/// exclusion. The model never says whether the instrument applies; <see cref="ScopeParts"/>
/// works that out. CoveredBy and ExcludedBy are clause numbers as the user message numbered
/// them, or 0.
/// </summary>
public sealed record ModelScopeParts(
    string Covered, int CoveredBy, string Excluded, int ExcludedBy, string Evidence, string Confidence, string Explanation);

/// <summary>The strict structured output contract for the scope decision in two questions.</summary>
public static class ScopePartsSchema
{
    public const string Name = "scope_two_questions";

    public const string Json = """
        {
          "type": "object",
          "properties": {
            "covered": {
              "type": "string",
              "enum": ["yes", "no", "unable to determine", "not asked"]
            },
            "coveredBy": { "type": "integer" },
            "excluded": {
              "type": "string",
              "enum": ["yes", "no"]
            },
            "excludedBy": { "type": "integer" },
            "evidence": { "type": "string" },
            "confidence": {
              "type": "string",
              "enum": ["high", "medium", "low"]
            },
            "explanation": { "type": "string" }
          },
          "required": ["covered", "coveredBy", "excluded", "excludedBy", "evidence", "confidence", "explanation"],
          "additionalProperties": false
        }
        """;

    public const string ReasonFirstName = "scope_two_questions_reason_first";

    /// <summary>The same contract with the evidence and the reason before the two answers
    /// (assessment-v10 on), for the reason given at <see cref="FindingSchema.ReasonFirstJson"/>.</summary>
    public const string ReasonFirstJson = """
        {
          "type": "object",
          "properties": {
            "evidence": { "type": "string" },
            "explanation": { "type": "string" },
            "covered": {
              "type": "string",
              "enum": ["yes", "no", "unable to determine", "not asked"]
            },
            "coveredBy": { "type": "integer" },
            "excluded": {
              "type": "string",
              "enum": ["yes", "no"]
            },
            "excludedBy": { "type": "integer" },
            "confidence": {
              "type": "string",
              "enum": ["high", "medium", "low"]
            }
          },
          "required": ["evidence", "explanation", "covered", "coveredBy", "excluded", "excludedBy", "confidence"],
          "additionalProperties": false
        }
        """;
}

public readonly record struct ScopePartsParse(ModelScopeParts? Parts, string? Error)
{
    public bool Ok => Parts is not null;
}

/// <summary>Reads and checks one answer to the two scope questions.</summary>
public static class ModelScopePartsParser
{
    public static ScopePartsParse Parse(string? json)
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

            if (!root.TryGetProperty("covered", out var covered) || covered.ValueKind != JsonValueKind.String
                || !ScopeCovered.All.Contains(covered.GetString()))
            {
                return Fail("covered is missing or is not yes, no, unable to determine or not asked.");
            }

            if (!root.TryGetProperty("excluded", out var excluded) || excluded.ValueKind != JsonValueKind.String
                || excluded.GetString() is not (ScopeAnswers.Yes or ScopeAnswers.No))
            {
                return Fail("excluded is missing or is not yes or no.");
            }

            if (!Clause(root, "coveredBy", out var coveredBy))
            {
                return Fail("coveredBy is missing or is not a whole number from 0 up.");
            }

            if (!Clause(root, "excludedBy", out var excludedBy))
            {
                return Fail("excludedBy is missing or is not a whole number from 0 up.");
            }

            if (!root.TryGetProperty("confidence", out var confidence) || confidence.ValueKind != JsonValueKind.String
                || !ConfidenceLevels.All.Contains(confidence.GetString()))
            {
                return Fail("confidence is missing or is not high, medium or low.");
            }

            if (!root.TryGetProperty("evidence", out var evidence) || evidence.ValueKind != JsonValueKind.String)
            {
                return Fail("evidence is missing or not a string.");
            }

            if (!root.TryGetProperty("explanation", out var explanation) || explanation.ValueKind != JsonValueKind.String)
            {
                return Fail("explanation is missing or not a string.");
            }

            return new ScopePartsParse(
                new ModelScopeParts(
                    covered.GetString()!, coveredBy, excluded.GetString()!, excludedBy,
                    evidence.GetString()!, confidence.GetString()!, explanation.GetString()!),
                null);
        }
    }

    private static bool Clause(JsonElement root, string name, out int clause)
    {
        clause = 0;
        return root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number
            && value.TryGetInt32(out clause) && clause >= 0;
    }

    private static ScopePartsParse Fail(string error) => new(null, error);
}

/// <summary>
/// Works out the scope decision from the two answers. This is the step the model got wrong
/// when it was asked for the decision itself (10 Nov 2026), so it is code now, and the kinds of
/// the clauses come from the role files people reviewed, never from the model:
///
/// a system inside an exclusion is left out, and that exclusion is the clause that decided;
/// otherwise an instrument with no covering clause covers the system, whatever the first answer
/// says, because it was not asked; otherwise the first answer is the decision.
///
/// An answer that says an exclusion holds and cannot name one is not valid, and neither is "not
/// asked" for an instrument that has covering clauses. The hub treats an answer that is not
/// valid as it always did: it asks again, and never hides requirements on it.
/// </summary>
public static class ScopeParts
{
    /// <param name="parts">The model's two answers.</param>
    /// <param name="exclusions">For each scope clause, in the numbering of the user message
    /// (clause 1 first): true when people marked it as an exclusion.</param>
    public static ScopeParse Combine(ModelScopeParts parts, IReadOnlyList<bool> exclusions)
    {
        ArgumentNullException.ThrowIfNull(parts);
        ArgumentNullException.ThrowIfNull(exclusions);

        bool IsExclusion(int clause) => clause >= 1 && clause <= exclusions.Count && exclusions[clause - 1];
        bool IsCovering(int clause) => clause >= 1 && clause <= exclusions.Count && !exclusions[clause - 1];

        if (parts.Excluded == ScopeAnswers.Yes)
        {
            return IsExclusion(parts.ExcludedBy)
                ? Decision(ScopeAnswers.No, parts.ExcludedBy)
                : new ScopeParse(null, $"excluded is yes, and excludedBy names clause {parts.ExcludedBy}, which is not an exclusion.");
        }

        if (!exclusions.Contains(false))
        {
            return Decision(ScopeAnswers.Yes, 0);
        }

        if (parts.Covered == ScopeCovered.NotAsked)
        {
            return new ScopeParse(null, "covered is not asked, and the instrument has covering clauses.");
        }

        return Decision(parts.Covered, IsCovering(parts.CoveredBy) ? parts.CoveredBy : 0);

        ScopeParse Decision(string applies, int decidedBy) =>
            new(new ModelScopeAnswer(applies, decidedBy, parts.Evidence, parts.Confidence, parts.Explanation), null);
    }
}


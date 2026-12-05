using System.Text.Json;

namespace Gatehouse.Core;

/// <summary>
/// What the model returns for one scope clause, asked alone (prompts from assessment-v11 on).
/// For a condition of scope the answer says whether the registration's facts meet it. For an
/// exclusion it says whether a fact places the system inside it. The model never says whether
/// the instrument applies: <see cref="ScopeByClause"/> works that out.
/// </summary>
public sealed record ModelScopeClauseAnswer(string Answer, string Evidence, string Confidence, string Explanation);

/// <summary>The strict structured output contract for one scope clause. The evidence and the
/// reason come before the answer, for the reason given at <see cref="FindingSchema.ReasonFirstJson"/>.</summary>
public static class ScopeClauseSchema
{
    public const string Name = "scope_clause";

    public const string Json = """
        {
          "type": "object",
          "properties": {
            "evidence": { "type": "string" },
            "explanation": { "type": "string" },
            "answer": {
              "type": "string",
              "enum": ["yes", "no", "unable to determine"]
            },
            "confidence": {
              "type": "string",
              "enum": ["high", "medium", "low"]
            }
          },
          "required": ["evidence", "explanation", "answer", "confidence"],
          "additionalProperties": false
        }
        """;
}

public readonly record struct ScopeClauseParse(ModelScopeClauseAnswer? Answer, string? Error)
{
    public bool Ok => Answer is not null;
}

/// <summary>Reads and checks one answer about one scope clause.</summary>
public static class ModelScopeClauseParser
{
    public static ScopeClauseParse Parse(string? json)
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

            if (!root.TryGetProperty("answer", out var answer) || answer.ValueKind != JsonValueKind.String
                || !ScopeAnswers.All.Contains(answer.GetString()))
            {
                return Fail("answer is missing or is not yes, no or unable to determine.");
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

            return new ScopeClauseParse(
                new ModelScopeClauseAnswer(answer.GetString()!, evidence.GetString()!, confidence.GetString()!, explanation.GetString()!),
                null);
        }
    }

    private static ScopeClauseParse Fail(string error) => new(null, error);
}

/// <summary>
/// Works out a scope decision from answers about each scope clause, asked one at a time. This
/// is the step the model got wrong when it saw the clauses together (11 Nov 2026): it read two
/// covering clauses of one instrument as a choice and judged a system that met only one. The
/// Government's own guide on the scope of the Directive on Automated Decision-Making lists
/// "the five key elements that must be met for a system to fall within scope". So the rule is
/// code now, and the kinds of the clauses come from the role files people reviewed:
///
/// every condition must hold, and no exclusion may hold.
///
/// The rule leans one way on purpose, as the votes always did: leaving an instrument out hides
/// its requirements from the reviewer, and judging one too many only adds findings. An
/// instrument is left out only on a showing: every vote says a condition is not met, or every
/// vote says an exclusion holds. A condition the registration leaves open does not leave the
/// instrument out. The decision is then "unable to determine", the requirements are judged,
/// and the card says which fact is missing.
/// </summary>
public static class ScopeByClause
{
    /// <summary>The answer of one clause, from its votes. A vote that is null gave no valid
    /// answer. For a condition: any yes, or any vote with no valid answer, gives yes; otherwise
    /// any unable to determine gives unable to determine; only when every vote says no is the
    /// condition not met. For an exclusion: it holds only when every vote says yes.</summary>
    public static string Vote(bool exclusion, IReadOnlyList<string?> votes)
    {
        ArgumentNullException.ThrowIfNull(votes);
        if (votes.Count == 0)
        {
            throw new ArgumentException("A scope clause needs at least one vote.", nameof(votes));
        }

        if (exclusion)
        {
            return votes.All(vote => vote == ScopeAnswers.Yes) ? ScopeAnswers.Yes : ScopeAnswers.No;
        }

        return votes.Any(vote => vote is null or ScopeAnswers.Yes) ? ScopeAnswers.Yes
            : votes.Any(vote => vote == ScopeAnswers.UnableToDetermine) ? ScopeAnswers.UnableToDetermine
            : ScopeAnswers.No;
    }

    /// <summary>
    /// The decision for the instrument, from the answer of each of its scope clauses in the
    /// order of the list. DecidedBy is the position in the list of the clause that decided, or
    /// null when every condition holds and no exclusion does. An exclusion that holds comes
    /// first, then a condition that is not met, then a condition that is left open.
    /// </summary>
    public static (string Applies, int? DecidedBy) Decide(IReadOnlyList<(bool Exclusion, string Answer)> clauses)
    {
        ArgumentNullException.ThrowIfNull(clauses);
        foreach (var (_, answer) in clauses)
        {
            if (!ScopeAnswers.All.Contains(answer))
            {
                throw new ArgumentException($"\"{answer}\" is not the answer of a scope clause.", nameof(clauses));
            }
        }

        for (var index = 0; index < clauses.Count; index++)
        {
            if (clauses[index].Exclusion && clauses[index].Answer == ScopeAnswers.Yes)
            {
                return (ScopeAnswers.No, index);
            }
        }

        for (var index = 0; index < clauses.Count; index++)
        {
            if (!clauses[index].Exclusion && clauses[index].Answer == ScopeAnswers.No)
            {
                return (ScopeAnswers.No, index);
            }
        }

        for (var index = 0; index < clauses.Count; index++)
        {
            if (!clauses[index].Exclusion && clauses[index].Answer == ScopeAnswers.UnableToDetermine)
            {
                return (ScopeAnswers.UnableToDetermine, index);
            }
        }

        return (ScopeAnswers.Yes, null);
    }

    /// <summary>True when the requirements of the instrument are judged after this decision:
    /// always, unless the decision is no.</summary>
    public static bool Judged(string applies) => applies != ScopeAnswers.No;
}

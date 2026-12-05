namespace Gatehouse.Core;

/// <summary>
/// The five result words of the finding schema (essential outcome 4e). Nothing else is
/// accepted anywhere: not from the model, not in the ground truth, not in a report.
/// </summary>
public static class FindingResults
{
    public const string Met = "met";
    public const string PartiallyMet = "partially met";
    public const string NotMet = "not met";
    public const string NotApplicable = "not applicable";
    public const string UnableToDetermine = "unable to determine";

    public static readonly IReadOnlyList<string> All =
        [Met, PartiallyMet, NotMet, NotApplicable, UnableToDetermine];
}

/// <summary>The three confidence levels (essential outcome 4c). Bound by written rules
/// and enforced in code by <see cref="ConfidenceRules"/>, never left to the model alone.</summary>
public static class ConfidenceLevels
{
    public const string High = "high";
    public const string Medium = "medium";
    public const string Low = "low";

    public static readonly IReadOnlyList<string> All = [High, Medium, Low];
}

/// <summary>
/// What the model returns for one requirement, and nothing more. The citation, the
/// requirement id, the snapshot id and the prompt version are attached by code from the
/// chunk row (spoke-design decision 3), so a link cannot be invented.
/// </summary>
public sealed record ModelFinding(string Result, string Evidence, string Confidence, string Explanation);

/// <summary>
/// The strict structured output contract for the judge call: every field required,
/// additionalProperties false, enums only (spoke-design decision 4, structured outputs GA
/// rules read 5 Nov 2026). The string below goes to the API verbatim; a test parses it
/// and keeps it equal to the constants above.
/// </summary>
public static class FindingSchema
{
    public const string Name = "finding";

    public const string Json = """
        {
          "type": "object",
          "properties": {
            "result": {
              "type": "string",
              "enum": ["met", "partially met", "not met", "not applicable", "unable to determine"]
            },
            "evidence": { "type": "string" },
            "confidence": {
              "type": "string",
              "enum": ["high", "medium", "low"]
            },
            "explanation": { "type": "string" }
          },
          "required": ["result", "evidence", "confidence", "explanation"],
          "additionalProperties": false
        }
        """;

    public const string ReasonFirstName = "finding_reason_first";

    /// <summary>The same contract with the fields in another order (assessment-v10 on): the
    /// evidence and the reason first, the result and the confidence after them. A strict answer
    /// is written in the order of its schema, so the model writes what the registration says
    /// before it names the result. The parser reads both orders: it reads by name.</summary>
    public const string ReasonFirstJson = """
        {
          "type": "object",
          "properties": {
            "evidence": { "type": "string" },
            "explanation": { "type": "string" },
            "result": {
              "type": "string",
              "enum": ["met", "partially met", "not met", "not applicable", "unable to determine"]
            },
            "confidence": {
              "type": "string",
              "enum": ["high", "medium", "low"]
            }
          },
          "required": ["evidence", "explanation", "result", "confidence"],
          "additionalProperties": false
        }
        """;
}

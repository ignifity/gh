namespace Gatehouse.Core.Drafting;

/// <summary>One thing code finds wrong with a draft: the kind of problem, the item or the
/// place it is about (empty for the draft as a whole), and one sentence for a person.</summary>
public sealed record DraftProblem(string Code, string Where, string Sentence)
{
    /// <summary>The problem as the shared cases list it: the code, then the place.</summary>
    public string Told => Where.Length == 0 ? Code : $"{Code} {Where}";
}

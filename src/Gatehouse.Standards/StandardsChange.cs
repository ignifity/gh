namespace Gatehouse.Standards;

public static class ChangeKinds
{
    public const string New = "new";
    public const string Changed = "changed";
    public const string Retired = "retired";
}

public static class ChangeParts
{
    /// <summary>A clause an assessment judges.</summary>
    public const string Requirement = "requirement";

    /// <summary>A clause that decides whether the instrument covers a system.</summary>
    public const string ScopeClause = "scope clause";

    /// <summary>The scope decision of the instrument as a whole: a definition its scope clauses
    /// use, or the instrument whose scope it follows.</summary>
    public const string Scope = "scope";
}

/// <summary>
/// One thing an assessment reads that is not the same in two snapshots. Name is the chunk
/// without its version, Before and After are the chunk ids in the older and the newer snapshot
/// (null when it is in one only), and What says in words what differs. The title and the source
/// url are the newer ones when there is a newer one: they are what a person is sent to read.
/// </summary>
public sealed record ChangedItem(
    string Kind, string Part, string Name, string Title, string SourceUrl, string? Before, string? After, string What);

/// <summary>What changed for one instrument: its scope first, then its requirements, each in
/// the order of its name.</summary>
public sealed record InstrumentChange(string Document, IReadOnlyList<ChangedItem> Items)
{
    public int Count(string kind) => Items.Count(item => item.Kind == kind);
}

/// <summary>
/// What changed between two snapshots of the standards, in the terms of what an assessment
/// reads (essential outcome 1; 10 Nov 2026). It compares two assessment plans, not two lists
/// of chunks: a clause that is judged, the detail read with it, the definitions its text uses,
/// and the scope clauses that decide whether an instrument covers a system. So a system is
/// flagged when something its assessment sends to the judge is no longer the same, and is not
/// flagged when a page changed where no assessment reads (context, page furniture, a
/// definition no sent text uses).
///
/// The plans are built from the chunks of the system's own instruments, so the result is what
/// changed for that system. No model output and no card text takes part: the same two
/// snapshots always give the same change.
/// </summary>
public sealed record StandardsChange(IReadOnlyList<InstrumentChange> Instruments)
{
    public bool IsEmpty => Instruments.Count == 0;

    public int Count(string kind) => Instruments.Sum(instrument => instrument.Count(kind));

    public static StandardsChange Between(AssessmentPlan before, AssessmentPlan after)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);

        var documents = Documents(before).Union(Documents(after), StringComparer.Ordinal).Order(StringComparer.Ordinal);
        var changes = new List<InstrumentChange>();
        foreach (var document in documents)
        {
            var items = Scope(document, before.GroupOf(document), after.GroupOf(document))
                .Concat(Requirements(document, before, after))
                .ToArray();
            if (items.Length > 0)
            {
                changes.Add(new InstrumentChange(document, items));
            }
        }

        return new StandardsChange(changes);
    }

    private static IEnumerable<string> Documents(AssessmentPlan plan) =>
        plan.Requirements.Select(requirement => requirement.Chunk.Document)
            .Concat(plan.ScopeGroups.SelectMany(group => group.Instruments).Select(instrument => instrument.Document));

    /// <summary>The scope decision of one instrument: each scope clause that decides for it, by
    /// name, then the definitions those clauses use and the instrument it follows.</summary>
    private static IEnumerable<ChangedItem> Scope(string document, ScopeGroup? before, ScopeGroup? after)
    {
        var old = (before?.Gates ?? []).ToDictionary(gate => gate.Name, StringComparer.Ordinal);
        var now = (after?.Gates ?? []).ToDictionary(gate => gate.Name, StringComparer.Ordinal);
        var any = false;
        foreach (var name in old.Keys.Union(now.Keys, StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            old.TryGetValue(name, out var was);
            now.TryGetValue(name, out var gate);
            if (was is null)
            {
                any = true;
                yield return Item(ChangeKinds.New, ChangeParts.ScopeClause, null, gate!, "a scope clause that was not read before");
            }
            else if (gate is null)
            {
                any = true;
                yield return Item(ChangeKinds.Retired, ChangeParts.ScopeClause, was, null, "it is no longer a scope clause");
            }
            else if (Differs(was, gate) is { } what)
            {
                any = true;
                yield return Item(ChangeKinds.Changed, ChangeParts.ScopeClause, was, gate, what);
            }
        }

        // One line for the decision as a whole, and only when no clause already says why: a
        // definition the clauses use, or the instrument whose scope this one follows.
        if (any || before is null || after is null)
        {
            yield break;
        }

        var pointerBefore = before.Instruments.First(instrument => instrument.Document == document).Pointer;
        var pointerAfter = after.Instruments.First(instrument => instrument.Document == document).Pointer;
        var what2 =
            !SameIds(before.Attached, after.Attached) ? "the detail read with its scope clauses"
            : !SameIds(before.Definitions, after.Definitions) ? "a definition its scope clauses use"
            : pointerBefore?.Id != pointerAfter?.Id ? "the instrument whose scope it follows, or the clause that says so"
            : null;
        if (what2 is not null)
        {
            var lead = after.Gates[0];
            yield return new ChangedItem(
                ChangeKinds.Changed, ChangeParts.Scope, document,
                $"The clauses that decide whether {document} covers a system", lead.SourceUrl, null, null, what2);
        }
    }

    private static IEnumerable<ChangedItem> Requirements(string document, AssessmentPlan before, AssessmentPlan after)
    {
        var old = before.Requirements.Where(requirement => requirement.Chunk.Document == document)
            .ToDictionary(requirement => requirement.Chunk.Name, StringComparer.Ordinal);
        var now = after.Requirements.Where(requirement => requirement.Chunk.Document == document)
            .ToDictionary(requirement => requirement.Chunk.Name, StringComparer.Ordinal);
        foreach (var name in old.Keys.Union(now.Keys, StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            old.TryGetValue(name, out var was);
            now.TryGetValue(name, out var requirement);
            if (was is null)
            {
                yield return Item(ChangeKinds.New, ChangeParts.Requirement, null, requirement!.Chunk, "a requirement that was not judged before");
            }
            else if (requirement is null)
            {
                yield return Item(ChangeKinds.Retired, ChangeParts.Requirement, was.Chunk, null, "it is no longer judged");
            }
            else
            {
                var what = new List<string>();
                if (Differs(was.Chunk, requirement.Chunk) is { } own)
                {
                    what.Add(own);
                }

                if (!SameIds(was.Attached, requirement.Attached))
                {
                    what.Add("the detail read with it");
                }

                if (!SameIds(was.Definitions, requirement.Definitions))
                {
                    what.Add("a definition it uses");
                }

                if (what.Count > 0)
                {
                    yield return Item(ChangeKinds.Changed, ChangeParts.Requirement, was.Chunk, requirement.Chunk, string.Join(", ", what));
                }
            }
        }
    }

    /// <summary>What differs between two versions of one chunk, in words, or null when they are
    /// the same chunk. The text first; then the title, which the judge reads too; then how
    /// people marked it; otherwise it was published again with the same words, and its id,
    /// which a finding cites, is another one.</summary>
    private static string? Differs(RequirementChunk was, RequirementChunk now) =>
        was.Body != now.Body ? "its text"
        : was.Title != now.Title ? "its title"
        : was.Role != now.Role ? $"how it is read: {was.Role ?? "no role"} before, {now.Role ?? "no role"} now"
        : was.Id != now.Id ? "it was published again with the same words"
        : null;

    private static bool SameIds(IReadOnlyList<RequirementChunk> first, IReadOnlyList<RequirementChunk> second) =>
        first.Select(chunk => chunk.Id).Order(StringComparer.Ordinal)
            .SequenceEqual(second.Select(chunk => chunk.Id).Order(StringComparer.Ordinal), StringComparer.Ordinal);

    private static ChangedItem Item(string kind, string part, RequirementChunk? was, RequirementChunk? now, string what)
    {
        var shown = now ?? was!;
        return new ChangedItem(kind, part, shown.Name, shown.Title, shown.SourceUrl, was?.Id, now?.Id, what);
    }
}

using System.Text.RegularExpressions;

namespace Gatehouse.Standards;

/// <summary>One requirement an assessment judges, with what the judge reads beside it: the
/// detail attached to it by the role files (it may come from another document) and the
/// definitions of its own document whose term occurs in the text.</summary>
public sealed record JudgedRequirement(
    RequirementChunk Chunk,
    IReadOnlyList<RequirementChunk> Attached,
    IReadOnlyList<RequirementChunk> Definitions);

/// <summary>One instrument inside a scope decision. Pointer is the instrument's own gate chunk
/// when its scope follows the gates of another document; null when its own gates decide.</summary>
public sealed record ScopedInstrument(string Document, RequirementChunk? Pointer);

/// <summary>
/// One scope decision: the scope clauses that decide, the definitions whose term occurs in them,
/// and the instruments the decision is for. Instruments whose scope is decided by the same
/// clauses are in one group, so they get one decision and can never disagree. Gates holds every
/// scope clause in the order of its id, which is the numbering a scope answer uses; people
/// marked each one as a gate, which says what the instrument covers, or an exclusion, which
/// leaves systems out. Attached holds the detail the role files attach to these clauses (it may
/// come from another document); the definitions cover its text too.
/// </summary>
public sealed record ScopeGroup(
    IReadOnlyList<RequirementChunk> Gates,
    IReadOnlyList<RequirementChunk> Definitions,
    IReadOnlyList<ScopedInstrument> Instruments)
{
    /// <summary>The detail attached to the scope clauses of this group, in the order of its id.</summary>
    public IReadOnlyList<RequirementChunk> Attached { get; init; } = [];

    /// <summary>The detail attached to one scope clause of this group.</summary>
    public IReadOnlyList<RequirementChunk> AttachedTo(RequirementChunk gate) =>
        [.. Attached.Where(detail => detail.AttachTo.Contains(gate.Name, StringComparer.Ordinal))];

    /// <summary>The clauses that say which systems the instrument covers. Empty when the
    /// instrument only says what it leaves out: it then covers every system no exclusion catches.</summary>
    public IReadOnlyList<RequirementChunk> Covering => [.. Gates.Where(gate => gate.Role != Roles.Exclusion)];

    /// <summary>The clauses that leave systems out.</summary>
    public IReadOnlyList<RequirementChunk> Exclusions => [.. Gates.Where(gate => gate.Role == Roles.Exclusion)];
}

/// <summary>
/// What an assessment does with the chunks of a snapshot, decided by the application from the
/// roles people reviewed (knowledge base design of 10 November, rules 2 to 5). No model output
/// and no card text takes part in this: the same chunks always give the same plan.
///
/// A snapshot from before the role files carries no role. It is assessed as before: every
/// chunk is judged alone and no scope decision is made (ByRole is false).
///
/// With roles: an instrument is in a scope group when it has scope clauses, gates or
/// exclusions, and an instrument with none always applies. Only judge chunks are judged. Context is never judged and never
/// sent, apart from a definition that explains a term in a text that is sent. A snapshot that
/// does not fit together stops here with the reason, loudly: an assessment that silently
/// dropped an attached row or a scope clause would look complete and not be.
/// </summary>
public sealed record AssessmentPlan(
    bool ByRole,
    IReadOnlyList<ScopeGroup> ScopeGroups,
    IReadOnlyList<JudgedRequirement> Requirements)
{
    /// <summary>The scope group an instrument is in, or null when it has no gate and so always applies.</summary>
    public ScopeGroup? GroupOf(string document) =>
        ScopeGroups.FirstOrDefault(group => group.Instruments.Any(instrument => instrument.Document == document));

    public static AssessmentPlan Build(IReadOnlyList<RequirementChunk> chunks)
    {
        ArgumentNullException.ThrowIfNull(chunks);

        if (chunks.All(chunk => chunk.Role is null))
        {
            return new AssessmentPlan(
                false,
                [],
                chunks.OrderBy(chunk => chunk.Id, StringComparer.Ordinal)
                    .Select(chunk => new JudgedRequirement(chunk, [], []))
                    .ToArray());
        }

        var wrong = chunks.FirstOrDefault(chunk => chunk.Role is null || !Roles.Known.Contains(chunk.Role) || chunk.Role == Roles.Drop);
        if (wrong is not null)
        {
            throw new InvalidOperationException(
                $"The snapshot mixes chunks with and without a usable role: {wrong.Id} has \"{wrong.Role ?? "none"}\". " +
                "A snapshot is assessed by role only when every chunk has one of judge, gate, attach or context.");
        }

        var ordered = chunks.OrderBy(chunk => chunk.Id, StringComparer.Ordinal).ToArray();
        var byName = new Dictionary<string, RequirementChunk>(StringComparer.Ordinal);
        foreach (var chunk in ordered)
        {
            if (!byName.TryAdd(chunk.Name, chunk))
            {
                throw new InvalidOperationException(
                    $"The snapshot holds two versions of {chunk.Name}: {byName[chunk.Name].Id} and {chunk.Id}.");
            }
        }

        var definitions = ordered
            .Where(chunk => chunk.Kind == SectionKinds.Definition)
            .ToLookup(chunk => chunk.Document, StringComparer.Ordinal);

        return new AssessmentPlan(true, Groups(ordered, byName, definitions), Judged(ordered, byName, definitions));
    }

    private static ScopeGroup[] Groups(
        RequirementChunk[] ordered,
        Dictionary<string, RequirementChunk> byName,
        ILookup<string, RequirementChunk> definitions)
    {
        // The gates that decide for a document: its own, or the ones its gate follows.
        var groups = new Dictionary<string, (List<RequirementChunk> Gates, List<ScopedInstrument> Instruments)>(StringComparer.Ordinal);
        foreach (var document in ordered.Where(chunk => Roles.IsScopeClause(chunk.Role)).GroupBy(chunk => chunk.Document, StringComparer.Ordinal))
        {
            var deciding = new List<RequirementChunk>();
            RequirementChunk? pointer = null;
            foreach (var gate in document)
            {
                if (gate.AttachTo.Count == 0)
                {
                    deciding.Add(gate);
                    continue;
                }

                pointer ??= gate;
                foreach (var target in gate.AttachTo)
                {
                    if (!byName.TryGetValue(target, out var followed) || !Roles.IsScopeClause(followed.Role) || followed.AttachTo.Count > 0)
                    {
                        throw new InvalidOperationException(
                            $"The gate {gate.Id} follows \"{target}\", which is not a deciding scope clause among the chunks of this assessment. " +
                            "The document it follows must be in scope and published in the same snapshot.");
                    }

                    deciding.Add(followed);
                }
            }

            var gates = deciding.DistinctBy(gate => gate.Id).OrderBy(gate => gate.Id, StringComparer.Ordinal).ToList();
            var key = string.Join("|", gates.Select(gate => gate.Id));
            if (!groups.TryGetValue(key, out var group))
            {
                group = (gates, []);
                groups[key] = group;
            }

            // A document that only follows carries its pointer; one with gates of its own does not.
            group.Instruments.Add(new ScopedInstrument(document.Key, deciding.Any(gate => gate.Document == document.Key) ? null : pointer));
        }

        return groups.Values
            .Select(group =>
            {
                // The detail people attached to these clauses, and the definitions of every
                // document that speaks here: the clauses' own and the detail's.
                var names = group.Gates.Select(gate => gate.Name).ToHashSet(StringComparer.Ordinal);
                var attached = ordered
                    .Where(chunk => chunk.Role == Roles.Attach && chunk.AttachTo.Any(names.Contains))
                    .ToArray();
                var documents = group.Gates.Concat(attached).Select(chunk => chunk.Document).Distinct(StringComparer.Ordinal);
                var attachedIds = attached.Select(detail => detail.Id).ToHashSet(StringComparer.Ordinal);
                return new ScopeGroup(
                    group.Gates,
                    // A definition that is itself attached is read as detail, not twice.
                    [.. Matching(documents.SelectMany(name => definitions[name]), group.Gates.Concat(attached).Select(chunk => chunk.Body))
                        .Where(definition => !attachedIds.Contains(definition.Id))],
                    // The instrument that owns the gates first, then the ones that follow it.
                    group.Instruments
                        .OrderBy(instrument => instrument.Pointer is null ? 0 : 1)
                        .ThenBy(instrument => instrument.Document, StringComparer.Ordinal)
                        .ToArray())
                {
                    Attached = attached,
                };
            })
            .OrderBy(group => group.Gates[0].Id, StringComparer.Ordinal)
            .ToArray();
    }

    private static JudgedRequirement[] Judged(
        RequirementChunk[] ordered,
        Dictionary<string, RequirementChunk> byName,
        ILookup<string, RequirementChunk> definitions)
    {
        var attachedTo = new Dictionary<string, List<RequirementChunk>>(StringComparer.Ordinal);
        foreach (var detail in ordered.Where(chunk => chunk.Role == Roles.Attach))
        {
            if (detail.AttachTo.Count == 0)
            {
                throw new InvalidOperationException($"The attach chunk {detail.Id} names no chunk to be read with.");
            }

            foreach (var target in detail.AttachTo)
            {
                if (byName.TryGetValue(target, out var clause) && Roles.IsScopeClause(clause.Role) && clause.AttachTo.Count == 0)
                {
                    continue; // detail of a scope clause: the scope group of that clause holds it
                }

                if (!byName.TryGetValue(target, out var judged) || judged.Role != Roles.Judge)
                {
                    throw new InvalidOperationException(
                        $"The chunk {detail.Id} is attached to \"{target}\", which is not a judged chunk among the chunks of this assessment, " +
                        "nor a scope clause that decides for itself. The document it belongs to must be in scope and published in the same snapshot.");
                }

                if (!attachedTo.TryGetValue(judged.Id, out var list))
                {
                    list = [];
                    attachedTo[judged.Id] = list;
                }

                list.Add(detail);
            }
        }

        return ordered
            .Where(chunk => chunk.Role == Roles.Judge)
            .Select(chunk =>
            {
                var attached = attachedTo.GetValueOrDefault(chunk.Id) ?? [];
                var documents = attached.Select(detail => detail.Document).Prepend(chunk.Document).Distinct(StringComparer.Ordinal);
                return new JudgedRequirement(
                    chunk,
                    attached,
                    Matching(documents.SelectMany(name => definitions[name]), attached.Select(detail => detail.Body).Prepend(chunk.Body)));
            })
            .ToArray();
    }

    /// <summary>The term a definition chunk defines: the last part of its title, where the
    /// parser put the term of the definition list.</summary>
    public static string TermOf(RequirementChunk definition)
    {
        var cut = definition.Title.LastIndexOf(" > ", StringComparison.Ordinal);
        return (cut < 0 ? definition.Title : definition.Title[(cut + 3)..]).Trim();
    }

    /// <summary>True when the term occurs in the text as whole words, in any letter case, with
    /// or without a plural s. "client" occurs in "clients", not in "client-centric".</summary>
    public static bool Occurs(string term, string text)
    {
        if (string.IsNullOrWhiteSpace(term))
        {
            return false;
        }

        return Regex.IsMatch(
            text,
            @"(?<![\p{L}\p{N}-])" + Regex.Escape(term) + @"s?(?![\p{L}\p{N}-])",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }

    private static RequirementChunk[] Matching(IEnumerable<RequirementChunk> definitions, IEnumerable<string> texts)
    {
        var read = texts.ToArray();
        return definitions
            .Where(definition => read.Any(text => Occurs(TermOf(definition), text)))
            .DistinctBy(definition => definition.Id)
            .OrderBy(definition => definition.Id, StringComparer.Ordinal)
            .ToArray();
    }
}

using System.Text.Json;
using System.Text.Json.Serialization;

namespace Gatehouse.Standards;

/// <summary>How an assessment uses one chunk: its role and its targets (full names,
/// "document-slug/chunk-name"). For the role attach the targets are the chunks it is read
/// with: judged chunks, or scope clauses that decide for themselves. For a gate they are the
/// gates of another document that decide this document's scope: an instrument with no scope
/// clause of its own follows the one it serves.</summary>
public sealed record ChunkRole(string Role, IReadOnlyList<string> AttachTo);

/// <summary>
/// The role files, standards/roles/*.json: one file per document, changed by pull request. A
/// chunk is a piece of a page; whether one system can meet or fail it is a decision a person
/// reviews, not something the model decides in a prompt (knowledge base design of 10 November,
/// rules 2 and 3). Six roles: judge (an obligation or a principle one system can meet or fail,
/// one finding each), gate (a scope clause that says which systems the instrument covers),
/// exclusion (a scope clause that leaves some systems out), attach (detail read together with
/// the chunks it names, never judged alone), context (kept and citable, never judged),
/// drop (page furniture, not indexed at all).
///
/// An attach chunk names judged chunks, scope clauses, or both (11 Nov 2026). Detail attached
/// to a scope clause is what a person reads beside that clause to decide the scope: the
/// Directive on Automated Decision-Making speaks of a client and does not define the word, and
/// the Government's guide on its scope takes the definition from the Policy on Service and
/// Digital. The first grading with reasoning showed votes that left the Directive out because a
/// list of staff is "not about a client".
///
/// Gates and exclusions are the scope clauses of an instrument. They are kept apart because the
/// first grading by role showed a model reading an exclusion backwards: asked whether the
/// instrument covers the system, it answered whether the clause applies (10 Nov 2026). So a
/// person says which kind a clause is, here, and the application works out the scope from two
/// plain answers: is the system of the kind the gates describe, and is it inside an exclusion.
///
/// A gate decides which systems an instrument covers. Which institutions an instrument binds
/// is not a gate: the manifest is the organization's statement that these instruments bind it,
/// and no assessment of one system decides that again. A gate may name scope clauses of another
/// document in "to": this document's scope then follows those, so the two instruments get one
/// scope decision and can never disagree (the Algorithmic Impact Assessment is the Directive's
/// tool and has no scope clause of its own).
///
/// A chunk is named by the middle of its id, between the document and the version: "6-2-1" for
/// directive-on-automated-decision-making/6-2-1/v1. The dry run lists every chunk without a
/// role and every role without a chunk, and a publish refuses the first.
/// </summary>
public sealed class Roles
{
    public const string Judge = "judge";
    public const string Gate = "gate";
    public const string Exclusion = "exclusion";
    public const string Attach = "attach";
    public const string Context = "context";
    public const string Drop = "drop";

    public static readonly IReadOnlySet<string> Known = new HashSet<string> { Judge, Gate, Exclusion, Attach, Context, Drop };

    /// <summary>True for the two roles a scope decision reads: a gate and an exclusion.</summary>
    public static bool IsScopeClause(string? role) => role is Gate or Exclusion;

    /// <summary>True for a chunk that detail can be attached to: a judged chunk, or a scope
    /// clause that decides for itself. A gate that follows another document's clauses is only a
    /// pointer, so detail belongs with the clauses it follows.</summary>
    private static bool CanCarryDetail(ChunkRole target) =>
        target.Role == Judge || (IsScopeClause(target.Role) && target.AttachTo.Count == 0);

    private sealed record Entry(
        [property: JsonPropertyName("name")] string? Name,
        [property: JsonPropertyName("role")] string? Role,
        [property: JsonPropertyName("to")] IReadOnlyList<string>? To = null,
        [property: JsonPropertyName("note")] string? Note = null);

    private sealed record RoleFile(
        [property: JsonPropertyName("document")] string? Document,
        [property: JsonPropertyName("chunks")] IReadOnlyList<Entry>? Chunks);

    private static readonly JsonSerializerOptions Options = new() { PropertyNameCaseInsensitive = false };

    private readonly Dictionary<string, IReadOnlyDictionary<string, ChunkRole>> _byDocument;

    private Roles(Dictionary<string, IReadOnlyDictionary<string, ChunkRole>> byDocument) => _byDocument = byDocument;

    /// <summary>The documents that have a role file.</summary>
    public IReadOnlyCollection<string> Documents => _byDocument.Keys;

    /// <summary>One document's roles by chunk name, or null when it has no role file.</summary>
    public IReadOnlyDictionary<string, ChunkRole>? For(string documentName) => _byDocument.GetValueOrDefault(documentName);

    /// <summary>Reads and checks the role files. A wrong file stops here with the reason: a role
    /// that does not exist, a chunk named twice, an attach with nothing to attach to, or a target
    /// that is neither a judged chunk nor a scope clause that decides for itself.</summary>
    public static Roles Load(IEnumerable<string> files, Manifest manifest)
    {
        ArgumentNullException.ThrowIfNull(files);
        ArgumentNullException.ThrowIfNull(manifest);

        var known = manifest.Documents.Select(document => document.Name).ToHashSet(StringComparer.Ordinal);
        var byDocument = new Dictionary<string, IReadOnlyDictionary<string, ChunkRole>>(StringComparer.Ordinal);
        foreach (var json in files)
        {
            var file = JsonSerializer.Deserialize<RoleFile>(json, Options)
                ?? throw new InvalidOperationException("A role file is empty.");
            var document = file.Document ?? "";
            if (!known.Contains(document))
            {
                throw new InvalidOperationException(
                    (manifest.Retired ?? []).Any(retired => string.Equals(retired.Name, document, StringComparison.Ordinal))
                        ? $"A role file names the document \"{document}\", which the manifest lists as retired. Take the role file out with the document."
                        : $"A role file names the document \"{document}\", which is not in the manifest.");
            }

            if (byDocument.ContainsKey(document))
            {
                throw new InvalidOperationException($"{document}: two role files name this document.");
            }

            if (file.Chunks is null || file.Chunks.Count == 0)
            {
                throw new InvalidOperationException($"{document}: the role file lists no chunk.");
            }

            var roles = new Dictionary<string, ChunkRole>(StringComparer.Ordinal);
            foreach (var entry in file.Chunks)
            {
                var name = entry.Name ?? "";
                if (name.Length == 0)
                {
                    throw new InvalidOperationException($"{document}: a chunk has no name.");
                }

                if (entry.Role is null || !Known.Contains(entry.Role))
                {
                    throw new InvalidOperationException(
                        $"{document}: chunk \"{name}\" has the role \"{entry.Role}\"; use one of {string.Join(", ", Known.Order(StringComparer.Ordinal))}.");
                }

                var to = entry.To ?? [];
                if (entry.Role == Attach && to.Count == 0)
                {
                    throw new InvalidOperationException($"{document}: chunk \"{name}\" is attach and names no chunk to attach to.");
                }

                if (entry.Role != Attach && entry.Role != Gate && to.Count > 0)
                {
                    throw new InvalidOperationException(
                        $"{document}: chunk \"{name}\" is {entry.Role}; only an attach chunk or a gate names chunks in \"to\".");
                }

                if (!roles.TryAdd(name, new ChunkRole(entry.Role, to)))
                {
                    throw new InvalidOperationException($"{document}: chunk \"{name}\" is listed twice.");
                }
            }

            byDocument[document] = roles;
        }

        // A target is a full name, so detail of one instrument can be read with a clause of another
        // (the guidance on the Algorithmic Impact Assessment explains clauses of the Directive).
        var bySlug = byDocument.Keys.ToDictionary(Chunker.DocumentSlug, name => name, StringComparer.Ordinal);
        foreach (var (document, roles) in byDocument)
        {
            foreach (var (name, role) in roles)
            {
                foreach (var target in role.AttachTo)
                {
                    var cut = target.IndexOf('/', StringComparison.Ordinal);
                    string? targetDocument = null;
                    ChunkRole? targetRole = null;
                    var found = cut > 0
                        && bySlug.TryGetValue(target[..cut], out targetDocument)
                        && byDocument[targetDocument].TryGetValue(target[(cut + 1)..], out targetRole);

                    if (role.Role == Attach && (!found || !CanCarryDetail(targetRole!)))
                    {
                        throw new InvalidOperationException(
                            $"{document}: chunk \"{name}\" attaches to \"{target}\", which is not a judged chunk in any role file, " +
                            "nor a gate or an exclusion that decides for itself. Write the target as document-slug/chunk-name.");
                    }

                    // A gate follows scope clauses that decide for themselves, in another document:
                    // no chain and no circle, so who decides a document's scope is read in one step.
                    if (role.Role == Gate
                        && (!found || !IsScopeClause(targetRole!.Role) || targetRole.AttachTo.Count > 0 || targetDocument == document))
                    {
                        throw new InvalidOperationException(
                            $"{document}: the gate \"{name}\" follows \"{target}\", which is not a gate or an exclusion of another document that decides for itself. " +
                            "Write the target as document-slug/chunk-name.");
                    }
                }
            }
        }

        return new Roles(byDocument);
    }
}

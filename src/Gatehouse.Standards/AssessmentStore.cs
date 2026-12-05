using Npgsql;

namespace Gatehouse.Standards;

/// <summary>One requirement as the assessment spoke receives it. The id is the finding's
/// requirementId, the title is the heading path, and the source url is the citation the
/// code attaches (spoke-design decision 3): the model never sees or writes a link.</summary>
public sealed record RequirementChunk(
    string Id, string Document, string Title, int Version, string Body, string SourceUrl)
{
    /// <summary>How an assessment uses the chunk (Roles), as it was published. Null in a snapshot
    /// from before the role files: such a snapshot is assessed chunk by chunk, as before.</summary>
    public string? Role { get; init; }

    /// <summary>The targets of an attach chunk or of a gate that follows another document.</summary>
    public IReadOnlyList<string> AttachTo { get; init; } = [];

    /// <summary>What the chunk is on the page (SectionKinds): a definition is found by its kind.</summary>
    public string Kind { get; init; } = SectionKinds.Section;

    /// <summary>The instrument's own number when the chunk is one numbered clause.</summary>
    public string? Clause { get; init; }

    /// <summary>The chunk without its version, "document-slug/chunk-name": the form a role file
    /// uses for a target.</summary>
    public string Name => Id[..Id.LastIndexOf('/')];
}

/// <summary>
/// Retrieval for the assessment: the whole filtered set, no vector search in version 1
/// (spoke-design decision 7). Scope is the chunks of the pinned snapshot in the card's
/// frameworks. A snapshot holds only chunks that were published when it was saved, and a
/// chunk retired later stays in every snapshot that holds it, so a run on an older snapshot
/// can always be reproduced (9 Nov 2026). The filter is built by the application, never from
/// model output or user input (architecture, section 6).
/// </summary>
public interface IAssessmentStore
{
    Task<IReadOnlyList<RequirementChunk>> PublishedChunksAsync(
        string snapshotId, IReadOnlyList<string> frameworks, CancellationToken cancellationToken);

    /// <summary>The names of the instruments a snapshot holds, in the order of the names: every
    /// document with a chunk in it. A card may name these in its frameworks field and no other
    /// (essential outcome 4B). A snapshot the database does not hold throws
    /// SnapshotNotFoundException, as for the chunks.</summary>
    Task<IReadOnlyList<string>> InstrumentsAsync(string snapshotId, CancellationToken cancellationToken);
}

/// <summary>
/// What a card is assessed against. A governance tool cannot let the system under review
/// pick its own rules, or a system dodges an instrument by not declaring it. So scope is
/// the mandatory floor, always, plus any further instrument the card declares (SSC essential
/// outcome 4a: "compliance assessment at minimum against" the five instruments; 4b: different
/// criteria for each system). The card's frameworks field can add to the floor, never subtract
/// below it; card 4 (declared AI Strategy only, yet squarely in the Directive's territory) is
/// exactly why.
/// </summary>
public static class AssessmentScope
{
    /// <summary>The five Government of Canada instruments every registered system is assessed
    /// against, whatever its frameworks field says: the minimum of the challenge notice. The
    /// manifest must hold them. What the organization indexes beside them (another guide of
    /// the Government, NIST, ISO, the EU AI Act) is for the cards that name it, not this floor.</summary>
    public static readonly IReadOnlyList<string> Mandatory =
    [
        "Policy on Service and Digital",
        "Directive on Automated Decision-Making",
        "Algorithmic Impact Assessment",
        "AI Strategy",
        "AI ethics",
    ];

    /// <summary>The mandatory floor united with the card's declared instruments, floor first.
    /// An empty field is fine (the floor stands); a declared name that is not an instrument of
    /// the snapshot stops the run naming it, because a misspelling would retrieve nothing in
    /// silence. A declared name already in the floor is simply redundant.</summary>
    public static IReadOnlyList<string> Resolve(string? frameworksField, IReadOnlyCollection<string> indexed) =>
        TryResolve(frameworksField, indexed, out var scope, out var problem) ? scope : throw new InvalidOperationException(problem);

    /// <summary>The same rule without an exception: false, with the problem in words a person
    /// can act on, when the field names an instrument the snapshot does not hold. The hub stops
    /// the run with this on the card (8 Nov 2026) instead of failing the message in silence.
    /// indexed is the instruments of the snapshot the system is assessed against (11 Nov 2026):
    /// what the standards hold says which names exist, not a list in the code, so an instrument
    /// the organization adds to the manifest can be named by a card as soon as it is published.
    /// The names are compared exactly, as the retrieval filter compares them.</summary>
    public static bool TryResolve(
        string? frameworksField, IReadOnlyCollection<string> indexed, out IReadOnlyList<string> scope, out string? problem)
    {
        ArgumentNullException.ThrowIfNull(indexed);
        var declared = (frameworksField ?? "")
            .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        var known = indexed.Concat(Mandatory).ToHashSet(StringComparer.Ordinal);
        var unknown = declared.Where(name => !known.Contains(name)).ToArray();
        if (unknown.Length > 0)
        {
            scope = [];
            problem =
                $"The frameworks field names instrument(s) the standards do not hold: {string.Join(", ", unknown)}. " +
                $"Use the names of the indexed instruments, separated by semicolons: {string.Join("; ", known.Order(StringComparer.Ordinal))}.";
            return false;
        }

        var resolved = new List<string>(Mandatory);
        foreach (var name in declared)
        {
            if (!resolved.Contains(name))
            {
                resolved.Add(name);
            }
        }

        scope = resolved;
        problem = null;
        return true;
    }
}

/// <summary>The snapshot a run names is not in the standards database. Still an
/// InvalidOperationException, so a live run stays as loud as before; it has its own type so an
/// evaluation run, whose request named the snapshot, can end with the reason instead of
/// retrying a mistake no retry mends.</summary>
public sealed class SnapshotNotFoundException(string snapshotId)
    : InvalidOperationException($"The pinned snapshot {snapshotId} does not exist in the standards database.")
{
    public string SnapshotId { get; } = snapshotId;
}

/// <summary>
/// The live store over Npgsql, same shape as the indexer's: the Entra access token is the
/// password, from the same Postgres audience (the constant below). The caller fetches the
/// token and builds the store per run, so the token is always fresh and this library stays
/// free of Azure SDK references. A pinned snapshot that does not exist stops the run with
/// its id, never an empty answer: an assessment against nothing must be loud (rule 6, an
/// empty grounding result is a visible note, never silence; a missing snapshot is worse
/// and fails).
/// </summary>
public sealed class NpgsqlAssessmentStore : IAssessmentStore, IAsyncDisposable
{
    /// <summary>The Entra audience for Azure Database for PostgreSQL, same as the indexer store.</summary>
    public const string TokenAudience = "https://ossrdbms-aad.database.windows.net/.default";

    private readonly NpgsqlDataSource _dataSource;

    public NpgsqlAssessmentStore(string host, string database, string user, string accessToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(accessToken);
        _dataSource = new NpgsqlDataSourceBuilder(
            $"Host={host};Database={database};Username={user};Password={accessToken};Ssl Mode=Require").Build();
    }

    public async Task<IReadOnlyList<RequirementChunk>> PublishedChunksAsync(
        string snapshotId, IReadOnlyList<string> frameworks, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(snapshotId);
        ArgumentNullException.ThrowIfNull(frameworks);

        await using (var exists = _dataSource.CreateCommand("SELECT 1 FROM snapshots WHERE id = $1"))
        {
            exists.Parameters.AddWithValue(snapshotId);
            if (await exists.ExecuteScalarAsync(cancellationToken) is null)
            {
                throw new SnapshotNotFoundException(snapshotId);
            }
        }

        var chunks = new List<RequirementChunk>();
        await using var command = _dataSource.CreateCommand(
            """
            SELECT c.id, c.document, c.title, c.version, c.body, c.source_url,
                   c.role, c.attach_to, c.kind, c.clause
            FROM chunks c
            JOIN snapshot_chunks sc ON sc.chunk_id = c.id
            WHERE sc.snapshot_id = $1
              AND c.document = ANY($2)
            ORDER BY c.document, c.id
            """);
        command.Parameters.AddWithValue(snapshotId);
        command.Parameters.AddWithValue(frameworks.ToArray());

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            chunks.Add(new RequirementChunk(
                reader.GetString(0), reader.GetString(1), reader.GetString(2),
                reader.GetInt32(3), reader.GetString(4), reader.GetString(5))
            {
                Role = reader.IsDBNull(6) ? null : reader.GetString(6),
                AttachTo = reader.IsDBNull(7) ? [] : reader.GetFieldValue<string[]>(7),
                Kind = reader.IsDBNull(8) ? SectionKinds.Section : reader.GetString(8),
                Clause = reader.IsDBNull(9) ? null : reader.GetString(9),
            });
        }

        return chunks;
    }

    /// <summary>The query for the instruments of a snapshot. Public so that a test can hold the
    /// fake of the store against what it asks.</summary>
    public const string InstrumentsQuery =
        """
        SELECT DISTINCT c.document
        FROM chunks c
        JOIN snapshot_chunks sc ON sc.chunk_id = c.id
        WHERE sc.snapshot_id = $1
        ORDER BY c.document
        """;

    public async Task<IReadOnlyList<string>> InstrumentsAsync(string snapshotId, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(snapshotId);

        await using (var exists = _dataSource.CreateCommand("SELECT 1 FROM snapshots WHERE id = $1"))
        {
            exists.Parameters.AddWithValue(snapshotId);
            if (await exists.ExecuteScalarAsync(cancellationToken) is null)
            {
                throw new SnapshotNotFoundException(snapshotId);
            }
        }

        var names = new List<string>();
        await using var command = _dataSource.CreateCommand(InstrumentsQuery);
        command.Parameters.AddWithValue(snapshotId);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            names.Add(reader.GetString(0));
        }

        return names;
    }

    public ValueTask DisposeAsync() => _dataSource.DisposeAsync();
}

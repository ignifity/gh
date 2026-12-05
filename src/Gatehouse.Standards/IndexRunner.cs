using System.Text;
using Gatehouse.Core;

namespace Gatehouse.Standards;

/// <summary>Fetches one url. Live implementation is HTTPS; tests use a fake.</summary>
public interface IDocumentSource
{
    Task<byte[]> FetchAsync(string url, CancellationToken cancellationToken);
}

/// <summary>Keeps the exact fetched bytes (the evidence copy). Live implementation is Blob.</summary>
public interface IRawStore
{
    Task SaveAsync(string documentName, string language, string contentHash, byte[] content, CancellationToken cancellationToken);
}

/// <summary>Turns texts into vectors. Live implementation is the Foundry embedding deployment.</summary>
public interface IEmbedder
{
    Task<IReadOnlyList<float[]>> EmbedAsync(IReadOnlyList<string> texts, CancellationToken cancellationToken);
}

public sealed record EmbeddedChunk(StandardsChunk Chunk, float[] Embedding);

/// <summary>What a published chunk says and how it is used: the two things a version stands for.</summary>
public sealed record PublishedChunk(string Body, string? Role = null, IReadOnlyList<string>? AttachTo = null)
{
    /// <summary>True when the produced chunk says the same and is used the same way.</summary>
    public bool Same(StandardsChunk chunk) =>
        string.Equals(Body, chunk.Body, StringComparison.Ordinal)
        && string.Equals(Role, chunk.Role, StringComparison.Ordinal)
        && (AttachTo ?? []).SequenceEqual(chunk.AttachTo, StringComparer.Ordinal);
}

/// <summary>What a publish did to one document's chunks.</summary>
public sealed record DocumentSetChange(int Published, int Retired);

/// <summary>The standards database. Live implementation is Npgsql against gatehousepg.</summary>
public interface IStandardsStore
{
    Task<string?> GetContentHashAsync(string documentName, CancellationToken cancellationToken);

    /// <summary>Creates or updates the document row. A null hash means "not indexed yet".</summary>
    Task UpsertDocumentAsync(ManifestDocument document, string? contentHash, CancellationToken cancellationToken);

    /// <summary>The document's published chunks by id: the text, the role and what it attaches to.</summary>
    Task<IReadOnlyDictionary<string, PublishedChunk>> PublishedChunksAsync(string documentName, CancellationToken cancellationToken);

    /// <summary>Writes each chunk as a draft: a new id is inserted, an id that is still a draft is
    /// refreshed (a draft was never published, so it is not history), and a published or retired
    /// id is left exactly as it is. Returns the rows written.</summary>
    Task<int> WriteDraftsAsync(IReadOnlyList<EmbeddedChunk> chunks, CancellationToken cancellationToken);

    /// <summary>Makes the document's published set exactly these ids, in one transaction: drafts
    /// among them are published, published chunks not among them are retired.</summary>
    Task<DocumentSetChange> ReplaceDocumentSetAsync(string documentName, IReadOnlyCollection<string> chunkIds, CancellationToken cancellationToken);

    Task<IReadOnlyList<(string ChunkId, int Version)>> PublishedPairsAsync(CancellationToken cancellationToken);

    /// <summary>The document's retired chunks with their versions: the history a chunk that comes
    /// back must not reuse.</summary>
    Task<IReadOnlyList<(string ChunkId, int Version)>> RetiredPairsAsync(string documentName, CancellationToken cancellationToken);
    Task SaveSnapshotAsync(string snapshotId, IReadOnlyList<(string ChunkId, int Version)> pairs, string note, CancellationToken cancellationToken);
}

/// <summary>
/// What one document's run found, so the dry run shows what a publish would change before anyone
/// publishes. Chunks is what the pages produce now, whether or not anything was written. NewIds
/// are produced but not published yet; RetireIds are published but no longer produced, and a
/// publish retires them; ChangedIds are the published ids whose text changed. Each of those is
/// also in RetireIds, and its next version ("/v2" after "/v1") is in NewIds: a publish retires
/// the old text and publishes the new one, and never rewrites a published row.
/// </summary>
public sealed record DocumentReport(
    string Name,
    bool Skipped,
    int Sections,
    int Chunks,
    int Written,
    IReadOnlyList<string> NewIds,
    IReadOnlyList<string> RetireIds,
    IReadOnlyList<string> ChangedIds)
{
    /// <summary>With role files in force: how many of the chunks the pages produce have each
    /// role. Chunks counts what is indexed, so the role drop is counted here and not there.</summary>
    public IReadOnlyDictionary<string, int> Roles { get; init; } = new Dictionary<string, int>();

    /// <summary>Chunk names the pages produce that no role file names. A publish refuses them.</summary>
    public IReadOnlyList<string> Unassigned { get; init; } = [];

    /// <summary>Names a role file holds that the pages do not produce: a file to tidy, never an error.</summary>
    public IReadOnlyList<string> Orphans { get; init; } = [];

    /// <summary>The chunks of NewIds as a publish would add them: the title, the text, the role
    /// and what each attaches to. So a person reads what will be published before it is
    /// published, word for word, and not a description of the page (11 Nov 2026).</summary>
    public IReadOnlyList<ChunkText> NewTexts { get; init; } = [];

    /// <summary>The day the manifest says the document was retired, or null for a document of
    /// its list. Nothing of a retired document is fetched or produced, and RetireIds holds every
    /// requirement of it that is still published: a publish retires them all (13 Nov 2026).</summary>
    public string? RetiredOn { get; init; }

    /// <summary>Why the document was retired, in the words of the manifest.</summary>
    public string? RetiredWhy { get; init; }

    /// <summary>The document that took the place of a retired one, when the manifest names it.</summary>
    public string? ReplacedBy { get; init; }
}

/// <summary>One chunk as a publish would add it, for the report of a run.</summary>
public sealed record ChunkText(string Id, string Title, string Body, string? Role, IReadOnlyList<string>? AttachTo);

/// <summary>The run's answer. PredictedSnapshotId is the id a publish of what the pages produce
/// now will get; after a publish, SnapshotId is the id it did get, and the two are equal.</summary>
public sealed record IndexReport(IReadOnlyList<DocumentReport> Documents, string? SnapshotId, string PredictedSnapshotId)
{
    public int TotalChunks => Documents.Sum(d => d.Chunks);
}

/// <summary>
/// The index run, orchestration only; every side effect goes through an interface above.
/// Version 1 scope, on purpose: English text is chunked and embedded, the French page is
/// fetched and kept as evidence only (bilingual retrieval is a named additional outcome).
/// A chunk keeps the version it was published with while its text is the same; when its
/// text changes it becomes its next version, and a chunk that was retired and is produced
/// again comes back as the version after its last one, so no retired row is ever reused
/// (WithVersions). Every run parses every page, which is cheap; only a document whose
/// chunks changed is embedded and written, and only chunks that are not published yet.
/// Publishing is separate from indexing: without publish the rows stay draft and invisible
/// to retrieval, which keeps the deliberate human step in the loop. A publish makes each
/// document's published set exactly what its pages produce now (a chunk the pages no longer
/// produce is retired, never deleted) and saves the snapshot only when the published set is
/// exactly what the pages produce. A document the manifest lists as retired is not fetched:
/// a publish retires every requirement of it, and the snapshot no longer holds the document
/// (essential outcome 4A: retire a framework, and replace it when another takes its place).
/// A document with published requirements that the manifest names nowhere stops the run.
/// </summary>
public sealed class IndexRunner(
    IDocumentSource source, IRawStore raw, IEmbedder embedder, IStandardsStore store)
{
    public const int EmbedBatchSize = 64;

    public Task<IndexReport> RunAsync(Manifest manifest, bool publish, CancellationToken cancellationToken) =>
        RunAsync(manifest, null, publish, cancellationToken);

    /// <param name="roles">The reviewed role files, or null to index every chunk without a role, as
    /// before roles existed. With roles, a chunk the files drop is not indexed, a chunk they do
    /// not name is reported, and a publish is refused while one is left.</param>
    public async Task<IndexReport> RunAsync(Manifest manifest, Roles? roles, bool publish, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        var reports = new List<DocumentReport>();
        var produced = new List<(string Document, IReadOnlyList<StandardsChunk> Chunks)>();

        // Every published requirement must be of a document the manifest names, in its list or
        // as retired. A document that is only gone from the list is a lost line until the
        // manifest says that it was retired: no run takes a whole instrument out on a guess, and
        // nothing is fetched or written before this is known (essential outcome 4A; 13 Nov 2026).
        var retiredDocuments = manifest.Retired ?? [];
        var namedSlugs = manifest.Documents.Select(document => Chunker.DocumentSlug(document.Name))
            .Concat(retiredDocuments.Select(document => Chunker.DocumentSlug(document.Name)))
            .ToHashSet(StringComparer.Ordinal);
        var strangers = (await store.PublishedPairsAsync(cancellationToken))
            .Select(pair => SlugOf(pair.ChunkId))
            .Where(slug => !namedSlugs.Contains(slug))
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToArray();
        if (strangers.Length > 0)
        {
            throw new InvalidOperationException(
                $"Nothing was written: the standards hold published requirements of a document the manifest does not name ({string.Join(", ", strangers)}). " +
                "To take a document out of the standards, list it under \"retired\" in the manifest, with the day and the reason.");
        }

        foreach (var document in manifest.Documents)
        {
            var english = await source.FetchAsync(document.Url, cancellationToken);
            await raw.SaveAsync(document.Name, "en", Hash(english), english, cancellationToken);
            if (document.UrlFr is not null)
            {
                var french = await source.FetchAsync(document.UrlFr, cancellationToken);
                await raw.SaveAsync(document.Name, "fr", Hash(french), french, cancellationToken);
            }

            var sections = PolicyHtmlParser.Parse(
                Encoding.UTF8.GetString(english), document.ListItemsAreRequirements, document.ClausesAreRequirements).ToList();
            var chunks = Chunker.Chunk(document.Name, document.Url, sections).Select(chunk => chunk with { Type = document.Type }).ToList();

            // Further pages of the same instrument: each kept raw like the main page, each
            // chunked under the document's name with its own url as the citation.
            foreach (var page in document.Pages ?? [])
            {
                var content = await source.FetchAsync(page.Url, cancellationToken);
                await raw.SaveAsync(document.Name, "en", Hash(content), content, cancellationToken);
                if (page.UrlFr is not null)
                {
                    var french = await source.FetchAsync(page.UrlFr, cancellationToken);
                    await raw.SaveAsync(document.Name, "fr", Hash(french), french, cancellationToken);
                }

                var pageSections = PolicyHtmlParser.Parse(
                    Encoding.UTF8.GetString(content), page.ListItemsAreRequirements, page.ClausesAreRequirements);
                sections.AddRange(pageSections);
                chunks.AddRange(Chunker.Chunk(document.Name, page.Url, pageSections).Select(chunk => chunk with { Type = document.Type }));
            }

            // A page that yields nothing (an error page answered 200, a redesign) must never
            // become a publish that retires the whole instrument.
            if (chunks.Count == 0)
            {
                throw new InvalidOperationException(
                    $"{document.Name}: the pages produced no requirement, so nothing was written; check the page before indexing again.");
            }

            // The store skips an id it already has, so a repeated id would drop a requirement
            // without a word. Two pages with the same heading path must stop the run instead.
            var repeated = chunks.GroupBy(chunk => chunk.Id).Where(group => group.Count() > 1).Select(group => group.Key).ToArray();
            if (repeated.Length > 0)
            {
                throw new InvalidOperationException(
                    $"{document.Name}: the pages produce the same chunk id more than once ({string.Join(", ", repeated)}); " +
                    "every requirement needs its own id.");
            }

            // The reviewed role of each chunk. A dropped chunk is not indexed; a chunk no file
            // names stays in, without a role, and is reported so that a person gives it one.
            var roleCounts = new SortedDictionary<string, int>(StringComparer.Ordinal);
            var unassigned = new List<string>();
            var orphans = new List<string>();
            if (roles is not null)
            {
                var named = roles.For(document.Name) ?? new Dictionary<string, ChunkRole>();
                var prefix = Chunker.DocumentSlug(document.Name).Length + 1;
                var producedNames = new HashSet<string>(StringComparer.Ordinal);
                var kept = new List<StandardsChunk>(chunks.Count);
                foreach (var chunk in chunks)
                {
                    var name = NameAndVersion(chunk.Id).Name[prefix..];
                    producedNames.Add(name);
                    if (!named.TryGetValue(name, out var role))
                    {
                        unassigned.Add(name);
                        kept.Add(chunk);
                        continue;
                    }

                    roleCounts[role.Role] = roleCounts.GetValueOrDefault(role.Role) + 1;
                    if (role.Role != Roles.Drop)
                    {
                        kept.Add(chunk with { Role = role.Role, AttachTo = role.AttachTo });
                    }
                }

                orphans.AddRange(named.Keys.Where(name => !producedNames.Contains(name)).Order(StringComparer.Ordinal));
                if (kept.Count == 0)
                {
                    throw new InvalidOperationException(
                        $"{document.Name}: the role file drops every chunk the pages produce, so nothing was written; a publish would retire the whole instrument.");
                }

                chunks = kept;
            }

            var published = await store.PublishedChunksAsync(document.Name, cancellationToken);
            var retired = await store.RetiredPairsAsync(document.Name, cancellationToken);
            chunks = WithVersions(chunks, published, retired, out var changedIds);

            var ids = chunks.Select(chunk => chunk.Id).ToHashSet(StringComparer.Ordinal);
            var newIds = chunks.Where(chunk => !published.ContainsKey(chunk.Id)).Select(chunk => chunk.Id).ToArray();
            var retireIds = published.Keys.Where(id => !ids.Contains(id)).Order(StringComparer.Ordinal).ToArray();

            var hash = DocumentHash(chunks);
            var stored = await store.GetContentHashAsync(document.Name, cancellationToken);
            var skipped = stored == hash;
            var written = 0;
            if (!skipped)
            {
                if (stored is null)
                {
                    // The row the chunks refer to, without a hash until they are written.
                    await store.UpsertDocumentAsync(document, null, cancellationToken);
                }

                var toWrite = chunks.Where(chunk => !published.ContainsKey(chunk.Id)).ToList();
                foreach (var batch in toWrite.Chunk(EmbedBatchSize))
                {
                    var vectors = await embedder.EmbedAsync(
                        batch.Select(c => c.Title + "\n" + c.Body).ToArray(), cancellationToken);
                    written += await store.WriteDraftsAsync(
                        batch.Zip(vectors, (chunk, vector) => new EmbeddedChunk(chunk, vector)).ToArray(), cancellationToken);
                }

                // The hash is stored last, so a run that fails before this line leaves the old hash
                // and the next run writes again instead of skipping a half written document.
                await store.UpsertDocumentAsync(document, hash, cancellationToken);
            }

            produced.Add((document.Name, chunks));
            reports.Add(new DocumentReport(document.Name, skipped, sections.Count, chunks.Count, written, newIds, retireIds, changedIds)
            {
                Roles = roleCounts,
                Unassigned = unassigned,
                Orphans = orphans,
                NewTexts =
                [
                    .. chunks
                        .Where(chunk => !published.ContainsKey(chunk.Id))
                        .Select(chunk => new ChunkText(chunk.Id, chunk.Title, chunk.Body, chunk.Role, chunk.AttachTo)),
                ],
            });
        }

        // A document the manifest retired: nothing of it is fetched or produced. The report names
        // every requirement of it that is still published, which is what a publish retires.
        foreach (var retired in retiredDocuments)
        {
            var stillPublished = await store.PublishedChunksAsync(retired.Name, cancellationToken);
            reports.Add(new DocumentReport(
                retired.Name, Skipped: stillPublished.Count == 0, Sections: 0, Chunks: 0, Written: 0,
                NewIds: [], RetireIds: [.. stillPublished.Keys.Order(StringComparer.Ordinal)], ChangedIds: [])
            {
                RetiredOn = retired.On,
                RetiredWhy = retired.Why,
                ReplacedBy = retired.ReplacedBy,
            });
        }

        var predicted = StandardsSnapshot.ComputeId(
            produced.SelectMany(document => document.Chunks).Select(chunk => (ChunkId: chunk.Id, chunk.Version)));
        if (!publish)
        {
            return new IndexReport(reports, null, predicted);
        }

        // A chunk without a role would be judged by default, which is the fault the roles remove.
        var withoutRole = reports.Where(report => report.Unassigned.Count > 0).ToArray();
        if (withoutRole.Length > 0)
        {
            throw new InvalidOperationException(
                "Nothing was published: a role file must name every chunk the pages produce. Without a role: " +
                string.Join("; ", withoutRole.Select(report =>
                    $"{report.Name}: {report.Unassigned.Count} ({string.Join(", ", report.Unassigned.Take(10))})")) + ".");
        }

        // Publish only after every document was fetched, parsed and written, so a failure on a
        // later page never leaves an earlier document half replaced.
        foreach (var (name, chunks) in produced)
        {
            await store.ReplaceDocumentSetAsync(name, chunks.Select(chunk => chunk.Id).ToArray(), cancellationToken);
        }

        // The published set of a retired document is the empty set: every requirement of it
        // that was published is retired, and none is deleted.
        foreach (var retired in retiredDocuments)
        {
            await store.ReplaceDocumentSetAsync(retired.Name, [], cancellationToken);
        }

        var pairs = await store.PublishedPairsAsync(cancellationToken);
        var producedIds = produced.SelectMany(document => document.Chunks).Select(chunk => chunk.Id).ToHashSet(StringComparer.Ordinal);
        var publishedIds = pairs.Select(pair => pair.ChunkId).ToHashSet(StringComparer.Ordinal);
        var missing = producedIds.Where(id => !publishedIds.Contains(id)).Order(StringComparer.Ordinal).ToArray();
        var extra = publishedIds.Where(id => !producedIds.Contains(id)).Order(StringComparer.Ordinal).ToArray();
        if (missing.Length > 0 || extra.Length > 0)
        {
            throw new InvalidOperationException(
                "The publish left a published set that is not what the pages produce, so no snapshot was saved and the hub stays on its pinned one. " +
                $"Produced but not published: {missing.Length} ({string.Join(", ", missing.Take(10))}). " +
                $"Published but not produced: {extra.Length} ({string.Join(", ", extra.Take(10))}).");
        }

        // The note of the snapshot says which documents this publish retired, so that a reader
        // of the snapshots finds why one holds an instrument and the next does not.
        var retiredNow = reports.Where(report => report.RetiredOn is not null && report.RetireIds.Count > 0).Select(report => report.Name).ToArray();
        var snapshotId = StandardsSnapshot.ComputeId(pairs);
        await store.SaveSnapshotAsync(snapshotId, pairs,
            $"Indexed {reports.Count(r => !r.Skipped)} changed document(s): {reports.Sum(r => r.Written)} chunk(s) written, " +
            $"{reports.Sum(r => r.RetireIds.Count)} retired, {pairs.Count} published." +
            (retiredNow.Length > 0 ? $" Retired by the manifest: {string.Join(", ", retiredNow)}." : ""),
            cancellationToken);

        return new IndexReport(reports, snapshotId, predicted);
    }

    /// <summary>
    /// Gives each produced chunk its place in the history the store holds. The chunker names
    /// every chunk as version 1. Here a chunk whose newest published version has the same text
    /// keeps that version, and nothing is written for it. A chunk whose text differs from its
    /// published one, or that was retired and is produced again, becomes the version after the
    /// highest it ever had, published or retired: a new id, so the old row stays as it was and
    /// the snapshot id changes with it (essential outcomes 1 and 4A; review of 10 November, R3
    /// and R4). changedIds are the published ids whose text or use changed. A version stands for
    /// what the chunk says and how an assessment uses it: its role and what it attaches to are
    /// compared with the text, so a chunk that moves from context to judge is a new version and a
    /// new snapshot, like a changed text. The title and the citation are not part of the
    /// comparison: a reworded heading over the same text is not a new version.
    /// </summary>
    public static List<StandardsChunk> WithVersions(
        IReadOnlyList<StandardsChunk> produced,
        IReadOnlyDictionary<string, PublishedChunk> published,
        IReadOnlyList<(string ChunkId, int Version)> retired,
        out IReadOnlyList<string> changedIds)
    {
        ArgumentNullException.ThrowIfNull(produced);
        ArgumentNullException.ThrowIfNull(published);
        ArgumentNullException.ThrowIfNull(retired);

        var newest = new Dictionary<string, (string Id, int Version, PublishedChunk Chunk)>(StringComparer.Ordinal);
        var highest = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var (id, chunk) in published)
        {
            var (name, version) = NameAndVersion(id);
            if (!newest.TryGetValue(name, out var seen) || version > seen.Version)
            {
                newest[name] = (id, version, chunk);
            }

            highest[name] = Math.Max(version, highest.GetValueOrDefault(name));
        }

        foreach (var (id, version) in retired)
        {
            var name = NameAndVersion(id).Name;
            highest[name] = Math.Max(version, highest.GetValueOrDefault(name));
        }

        var changed = new List<string>();
        var result = new List<StandardsChunk>(produced.Count);
        foreach (var chunk in produced)
        {
            var name = NameAndVersion(chunk.Id).Name;
            var isPublished = newest.TryGetValue(name, out var current);
            if (isPublished && current.Chunk.Same(chunk))
            {
                result.Add(chunk with { Id = current.Id, Version = current.Version });
            }
            else if (highest.TryGetValue(name, out var top))
            {
                if (isPublished)
                {
                    changed.Add(current.Id);
                }

                var next = top + 1;
                result.Add(chunk with { Id = $"{name}/v{next.ToString(System.Globalization.CultureInfo.InvariantCulture)}", Version = next });
            }
            else
            {
                result.Add(chunk);
            }
        }

        changedIds = changed;
        return result;
    }

    /// <summary>The first part of a chunk id, which is the slug of its document.</summary>
    private static string SlugOf(string chunkId)
    {
        var cut = chunkId.IndexOf('/', StringComparison.Ordinal);
        return cut < 0 ? chunkId : chunkId[..cut];
    }

    /// <summary>A chunk id is its name and its version: "directive/6-2-1/v2" is ("directive/6-2-1", 2).</summary>
    private static (string Name, int Version) NameAndVersion(string id)
    {
        var cut = id.LastIndexOf("/v", StringComparison.Ordinal);
        return cut > 0 && int.TryParse(id.AsSpan(cut + 2), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var version)
            ? (id[..cut], version)
            : (id, 1);
    }

    /// <summary>The document's content hash: a fingerprint of the chunks its pages produce (id,
    /// title, body, citation and role, in order). It changes when the text, the chunking rules or a role change,
    /// and never because a page answered different bytes around the same text: canada.ca does
    /// that on every fetch (findings F7), and the raw hash made every run look like a change.</summary>
    public static string DocumentHash(IReadOnlyList<StandardsChunk> chunks)
    {
        ArgumentNullException.ThrowIfNull(chunks);
        return RunIdentity.Fingerprint(
            chunks.SelectMany(chunk => new[]
            {
                chunk.Id, chunk.Title, chunk.Body, chunk.SourceUrl, chunk.Role ?? "", string.Join(",", chunk.AttachTo),
            }).ToArray());
    }

    private static string Hash(byte[] content) =>
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(content)).ToLowerInvariant();
}

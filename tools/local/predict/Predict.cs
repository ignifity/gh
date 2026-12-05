using System.Text;
using System.Text.Json;
using Gatehouse.Core;
using Gatehouse.Standards;

namespace Harness;

/// change <the same arguments>: prints what changed between each two snapshots, as an assessment reads it.
/// predict <manifest.json> <map.json: url -> html file> <evidence.json of a run on the live snapshot> <out.json> [roles folder] [roles folder of each publish since that snapshot, oldest first]
/// The real IndexRunner over the stored pages, against a store that holds the live published set
/// (ids and texts from the evidence file). A dry run, then a publish, then a second dry run.
public static class Predict
{
    private sealed record Row(string Document, string Body, string Status, int Version, string? Role = null, IReadOnlyList<string>? AttachTo = null)
    {
        public string Title { get; init; } = "";
        public string SourceUrl { get; init; } = "";
        public string Kind { get; init; } = SectionKinds.Section;
        public string? Clause { get; init; }
    }

    private sealed class World(Dictionary<string, string> map) : IDocumentSource, IRawStore, IEmbedder, IStandardsStore
    {
        public Dictionary<string, Row> Rows { get; } = new(StringComparer.Ordinal);
        public Dictionary<string, string?> Hashes { get; } = [];
        public string? Snapshot { get; private set; }
        public int SnapshotCount { get; private set; }

        public Task<byte[]> FetchAsync(string url, CancellationToken cancellationToken) =>
            Task.FromResult(map.TryGetValue(url, out var file) ? File.ReadAllBytes(file) : Encoding.UTF8.GetBytes("<html><body><main><h1>x</h1></main></body></html>"));
        public Task SaveAsync(string documentName, string language, string contentHash, byte[] content, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task<IReadOnlyList<float[]>> EmbedAsync(IReadOnlyList<string> texts, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<float[]>>(texts.Select(_ => new float[1]).ToArray());
        public Task<string?> GetContentHashAsync(string documentName, CancellationToken cancellationToken) =>
            Task.FromResult(Hashes.TryGetValue(documentName, out var hash) ? hash : null);
        public Task UpsertDocumentAsync(ManifestDocument document, string? contentHash, CancellationToken cancellationToken) { Hashes[document.Name] = contentHash; return Task.CompletedTask; }
        public Task<IReadOnlyDictionary<string, PublishedChunk>> PublishedChunksAsync(string documentName, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyDictionary<string, PublishedChunk>>(Rows.Where(r => r.Value.Document == documentName && r.Value.Status == "published").ToDictionary(r => r.Key, r => new PublishedChunk(r.Value.Body, r.Value.Role, r.Value.AttachTo), StringComparer.Ordinal));
        public Task<int> WriteDraftsAsync(IReadOnlyList<EmbeddedChunk> chunks, CancellationToken cancellationToken)
        {
            var written = 0;
            foreach (var e in chunks)
            {
                if (Rows.TryGetValue(e.Chunk.Id, out var row) && row.Status != "draft") continue;
                Rows[e.Chunk.Id] = new Row(e.Chunk.Document, e.Chunk.Body, "draft", e.Chunk.Version, e.Chunk.Role, e.Chunk.AttachTo)
                {
                    Title = e.Chunk.Title, SourceUrl = e.Chunk.SourceUrl, Kind = e.Chunk.Kind, Clause = e.Chunk.Clause,
                };
                written++;
            }
            return Task.FromResult(written);
        }
        public Task<DocumentSetChange> ReplaceDocumentSetAsync(string documentName, IReadOnlyCollection<string> chunkIds, CancellationToken cancellationToken)
        {
            var keep = chunkIds.ToHashSet(StringComparer.Ordinal); int published = 0, retired = 0;
            foreach (var (id, row) in Rows.Where(r => r.Value.Document == documentName).ToArray())
            {
                if (row.Status == "draft" && keep.Contains(id)) { Rows[id] = row with { Status = "published" }; published++; }
                else if (row.Status == "published" && !keep.Contains(id)) { Rows[id] = row with { Status = "retired" }; retired++; }
            }
            return Task.FromResult(new DocumentSetChange(published, retired));
        }
        public Task<IReadOnlyList<(string ChunkId, int Version)>> PublishedPairsAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<(string ChunkId, int Version)>>(Rows.Where(r => r.Value.Status == "published").Select(r => (r.Key, r.Value.Version)).OrderBy(p => p.Key, StringComparer.Ordinal).ToArray());
        public Task<IReadOnlyList<(string ChunkId, int Version)>> RetiredPairsAsync(string documentName, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<(string ChunkId, int Version)>>(Rows.Where(r => r.Value.Document == documentName && r.Value.Status == "retired").Select(r => (r.Key, r.Value.Version)).ToArray());
        public Task SaveSnapshotAsync(string snapshotId, IReadOnlyList<(string ChunkId, int Version)> pairs, string note, CancellationToken cancellationToken) { Snapshot = snapshotId; SnapshotCount = pairs.Count; return Task.CompletedTask; }

        /// <summary>The published set as an assessment reads it: what the hub's store answers for
        /// a snapshot, here for the set that is published now.</summary>
        public RequirementChunk[] Published() =>
            [.. Rows.Where(r => r.Value.Status == "published").OrderBy(r => r.Key, StringComparer.Ordinal)
                .Select(r => new RequirementChunk(r.Key, r.Value.Document, r.Value.Title, r.Value.Version, r.Value.Body, r.Value.SourceUrl)
                {
                    Role = r.Value.Role, AttachTo = r.Value.AttachTo ?? [], Kind = r.Value.Kind, Clause = r.Value.Clause,
                })];
    }

    /// <summary>What an assessment of a system with these instruments would read differently in
    /// the second set, printed the way the hub would name it.</summary>
    private static void PrintChange(string from, RequirementChunk[] before, string to, RequirementChunk[] after, IReadOnlyList<string> instruments)
    {
        var change = StandardsChange.Between(
            AssessmentPlan.Build([.. before.Where(c => instruments.Contains(c.Document))]),
            AssessmentPlan.Build([.. after.Where(c => instruments.Contains(c.Document))]));
        Console.WriteLine($"change {from} -> {to}: new {change.Count(ChangeKinds.New)}, changed {change.Count(ChangeKinds.Changed)}, retired {change.Count(ChangeKinds.Retired)}, instruments touched {change.Instruments.Count}");
        foreach (var instrument in change.Instruments)
        {
            Console.WriteLine($"  {instrument.Document}: new {instrument.Count(ChangeKinds.New)}, changed {instrument.Count(ChangeKinds.Changed)}, retired {instrument.Count(ChangeKinds.Retired)}");
            foreach (var item in instrument.Items.Take(8))
                Console.WriteLine($"    {item.Kind} {item.Part}: {item.Name} ({item.What})");
            if (instrument.Items.Count > 8) Console.WriteLine($"    ...and {instrument.Items.Count - 8} more");
        }
    }

    public static async Task<int> Run(string[] args)
    {
        var manifest = Manifest.Load(File.ReadAllText(args[1], Encoding.UTF8));
        var map = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(args[2], Encoding.UTF8))!;
        var world = new World(map);
        var slugs = manifest.Documents.ToDictionary(
            d => Chunker.Chunk(d.Name, "https://x.invalid", [new PolicySection(["a"], "b", null)])[0].Id.Split('/')[0], d => d.Name, StringComparer.Ordinal);
        using var evidence = JsonDocument.Parse(File.ReadAllText(args[3], Encoding.UTF8));
        foreach (var requirement in evidence.RootElement.GetProperty("requirements").EnumerateArray())
        {
            var id = requirement.GetProperty("id").GetString()!;
            world.Rows[id] = new Row(slugs[id.Split('/')[0]], requirement.GetProperty("text").GetString()!, "published", requirement.GetProperty("version").GetInt32())
            {
                Title = requirement.TryGetProperty("title", out var title) ? title.GetString() ?? "" : "",
                SourceUrl = requirement.TryGetProperty("citation", out var citation) ? citation.GetString() ?? "" : "",
            };
        }
        var live = StandardsSnapshot.ComputeId((await world.PublishedPairsAsync(default)).Select(p => (p.ChunkId, p.Version)));
        Console.WriteLine($"live set: {world.Rows.Count} published, snapshot {live} (the evidence file says {evidence.RootElement.GetProperty("snapshotId").GetString()})");

        var runner = new IndexRunner(world, world, world, world);

        // With "change" as the first word: no prediction of a dry run. The store is brought
        // through each publish named, and after each one the tool prints what a system with the
        // five mandatory instruments would read differently from the snapshot before.
        var showChange = args[0] == "change";
        var name = live;
        var set = world.Published();
        var (firstName, firstSet) = (name, set);

        // Optional: the role files of each publish made since the snapshot of the evidence file,
        // oldest first. The store is brought through those publishes one by one, so the
        // prediction starts from what the database holds today: a chunk whose role changed in
        // two publishes is two versions on. Each snapshot id printed must be the one published.
        for (var earlier = 6; earlier < args.Length; earlier++)
        {
            var before = Roles.Load(Directory.GetFiles(args[earlier], "*.json").Order(StringComparer.Ordinal).Select(File.ReadAllText), manifest);
            var last = await runner.RunAsync(manifest, before, publish: true, default);
            Console.WriteLine($"brought to the publish of {Path.GetFileName(args[earlier].TrimEnd('/'))}: snapshot {last.SnapshotId}, published rows {world.Rows.Count(r => r.Value.Status == "published")}, retired rows {world.Rows.Count(r => r.Value.Status == "retired")}");
            if (showChange)
            {
                var now = world.Published();
                PrintChange(name, set, last.SnapshotId!, now, AssessmentScope.Mandatory);
                (name, set) = (last.SnapshotId!, now);
            }
        }

        if (showChange)
        {
            var latest = Roles.Load(Directory.GetFiles(args[5], "*.json").Order(StringComparer.Ordinal).Select(File.ReadAllText), manifest);
            var final = await runner.RunAsync(manifest, latest, publish: true, default);
            Console.WriteLine($"brought to the publish of {Path.GetFileName(args[5].TrimEnd('/'))}: snapshot {final.SnapshotId}");
            PrintChange(name, set, final.SnapshotId!, world.Published(), AssessmentScope.Mandatory);
            if (args.Length > 6)
            {
                // Across all the publishes at once: what the hub names for a system whose
                // approval is on the first snapshot when the register is held against the last.
                Console.WriteLine("from the first snapshot to the last:");
                PrintChange(firstName, firstSet, final.SnapshotId!, world.Published(), AssessmentScope.Mandatory);
            }

            return 0;
        }

        var rolesFolder = args.Length > 5 ? args[5] : null;
        var roles = rolesFolder is null ? null : Roles.Load(Directory.GetFiles(rolesFolder, "*.json").Order(StringComparer.Ordinal).Select(File.ReadAllText), manifest);
        var dry = await runner.RunAsync(manifest, roles, publish: false, default);
        foreach (var d in dry.Documents)
            Console.WriteLine($"  {d.Name}: skipped {d.Skipped}, chunks {d.Chunks}, written {d.Written}, new {d.NewIds.Count}, retire {d.RetireIds.Count}, changed {d.ChangedIds.Count}, roles [{string.Join(", ", d.Roles.Select(r => r.Key + " " + r.Value))}], without a role {d.Unassigned.Count}, roles without a chunk {d.Orphans.Count}");
        Console.WriteLine($"dry run: total {dry.TotalChunks}, new {dry.Documents.Sum(d => d.NewIds.Count)}, retire {dry.Documents.Sum(d => d.RetireIds.Count)}, changed {dry.Documents.Sum(d => d.ChangedIds.Count)}, PredictedSnapshotId {dry.PredictedSnapshotId}");
        File.WriteAllText(args[4], JsonSerializer.Serialize(new
        {
            predictedSnapshotId = dry.PredictedSnapshotId,
            documents = dry.Documents.Select(d => new { d.Name, d.Chunks, d.NewIds, d.RetireIds, d.ChangedIds, d.Roles, d.Unassigned, d.Orphans }),
        }, new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }), Encoding.UTF8);

        var second = await runner.RunAsync(manifest, roles, publish: false, default);
        Console.WriteLine($"second dry run: all skipped {second.Documents.All(d => d.Skipped)}, same prediction {second.PredictedSnapshotId == dry.PredictedSnapshotId}");

        var published = await runner.RunAsync(manifest, roles, publish: true, default);
        Console.WriteLine($"publish: SnapshotId {published.SnapshotId}, equals the prediction {published.SnapshotId == dry.PredictedSnapshotId}, members {world.SnapshotCount}, " +
            $"published rows {world.Rows.Count(r => r.Value.Status == "published")}, retired rows {world.Rows.Count(r => r.Value.Status == "retired")}, drafts left {world.Rows.Count(r => r.Value.Status == "draft")}");
        var after = await runner.RunAsync(manifest, roles, publish: false, default);
        Console.WriteLine($"dry run after the publish: all skipped {after.Documents.All(d => d.Skipped)}, new {after.Documents.Sum(d => d.NewIds.Count)}, retire {after.Documents.Sum(d => d.RetireIds.Count)}, changed {after.Documents.Sum(d => d.ChangedIds.Count)}, same snapshot {after.PredictedSnapshotId == published.SnapshotId}");
        Console.WriteLine("roles published: " + string.Join(", ", world.Rows.Where(r => r.Value.Status == "published").GroupBy(r => r.Value.Role ?? "none").OrderBy(g => g.Key).Select(g => $"{g.Key}: {g.Count()}")));
        Console.WriteLine("versions published: " + string.Join(", ", world.Rows.Where(r => r.Value.Status == "published").GroupBy(r => r.Value.Version).OrderBy(g => g.Key).Select(g => $"v{g.Key}: {g.Count()}")));
        return 0;
    }
}

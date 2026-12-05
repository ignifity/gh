using System.Text.Json;
using System.Text.Json.Nodes;
using Gatehouse.Standards;
using Xunit;

namespace Gatehouse.Standards.Tests;

public class IndexRunnerTests
{
    private static string PageWithClause(string clause, string title = "Doc") =>
        $"<html><body><main><h1 id=\"top\">{title}</h1><h2 id=\"one\">1. One</h2><p>{clause}</p></main></body></html>";

    private const string PrinciplesUrl =
        "https://www.canada.ca/en/government/system/digital-government/digital-government-innovations/responsible-use-ai/ai-ethics-responsibilities/principles.html";

    private const string DepartmentalUrl =
        "https://www.canada.ca/en/government/system/digital-government/digital-government-innovations/guide-departmental-ai-responsibilities.html";

    private const string PrinciplesPage = """
        <html><body><main>
        <h1>Guiding principles for the use of AI in government</h1>
        <p>To ensure the effective and ethical use of AI, the government will:</p>
        <ol><li>Promoting openness about how, why, and when AI is used;</li>
        <li>Assessing and addressing the impacts of AI;</li>
        <li>Providing meaningful explanations about AI decision-making.</li></ol>
        <p>These principles guide every department.</p>
        </main></body></html>
        """;

    private static Manifest TwoDocuments() => Manifest.Load(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "fixtures", "manifest.json")));

    /// <summary>An invented document beside the ones of the repository, to add and to retire.</summary>
    private const string Tea = "Guide on Thoughtful Tea Brewing";

    private const string TeaUrl = "https://www.canada.ca/en/tea.html";
    private const string RetiredOn = "2026-11-13";
    private const string RetiredWhy = "The organization no longer assesses its systems against it.";

    /// <summary>The manifest of the repository with documents after its own, and with documents
    /// it lists as retired: the name, and the document that took its place when one did.</summary>
    private static Manifest With(string[]? more = null, (string Name, string? ReplacedBy)[]? retired = null)
    {
        var root = JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "fixtures", "manifest.json")))!.AsObject();
        foreach (var name in more ?? [])
        {
            root["documents"]!.AsArray().Add(new JsonObject
            {
                ["name"] = name, ["url"] = name == Tea ? TeaUrl : $"https://www.canada.ca/en/{Chunker.DocumentSlug(name)}.html", ["type"] = "guideline",
            });
        }

        if (retired is { Length: > 0 })
        {
            if (root["retired"] is not JsonArray list)
            {
                list = [];
                root["retired"] = list;
            }

            foreach (var (name, replacedBy) in retired)
            {
                var entry = new JsonObject { ["name"] = name, ["on"] = RetiredOn, ["why"] = RetiredWhy };
                if (replacedBy is not null)
                {
                    entry["replacedBy"] = replacedBy;
                }

                list.Add(entry);
            }
        }

        return Manifest.Load(root.ToJsonString());
    }

    /// <summary>How many documents a report has for a manifest: its documents, and after them
    /// the ones it lists as retired.</summary>
    private static int Reported(Manifest manifest) => manifest.Documents.Count + (manifest.Retired?.Count ?? 0);

    private sealed class Fakes
    {
        public Dictionary<string, byte[]> Pages { get; } = [];
        public List<(string Doc, string Lang)> Raw { get; } = [];
        public List<string> Embedded { get; } = [];
        public Dictionary<string, string?> Hashes { get; } = [];
        public List<EmbeddedChunk> Drafts { get; } = [];
        public Dictionary<string, Row> Rows { get; } = new(StringComparer.Ordinal);

        /// <summary>Ids the store fails to publish, to prove the check after a publish.</summary>
        public HashSet<string> Stuck { get; } = new(StringComparer.Ordinal);
        public bool Published { get; private set; }
        public (string Id, int Count)? Snapshot { get; private set; }

        /// <summary>The ids the last snapshot was saved over.</summary>
        public IReadOnlyList<string> SnapshotIds { get; private set; } = [];

        /// <summary>The note the last snapshot was saved with.</summary>
        public string SnapshotNote { get; private set; } = "";

        /// <summary>Every address that was fetched, in order.</summary>
        public List<string> Fetched { get; } = [];

        /// <summary>When set, every page answers different bytes around the same text: a script
        /// with a fresh value and a footer date, as canada.ca does on every fetch.</summary>
        public string? Noise { get; set; }

        public sealed record Row(string Document, string Body, string Status, string? Role = null, IReadOnlyList<string>? AttachTo = null);

        public IndexRunner Runner()
        {
            var source = new FakeSource(this);
            var raw = new FakeRaw(this);
            var embedder = new FakeEmbedder(this);
            var store = new FakeStore(this);
            return new IndexRunner(source, raw, embedder, store);
        }

        private sealed class FakeSource(Fakes fakes) : IDocumentSource
        {
            public Task<byte[]> FetchAsync(string url, CancellationToken cancellationToken)
            {
                fakes.Fetched.Add(url);
                var page = fakes.Pages.TryGetValue(url, out var bytes)
                    ? System.Text.Encoding.UTF8.GetString(bytes)
                    : PageWithClause("Default clause for " + url, "Doc " + url);
                if (fakes.Noise is not null)
                {
                    page = page.Replace("<body>",
                        $"<body><script>var nonce = \"{fakes.Noise}\";</script><footer><p>Date modified: {fakes.Noise}</p></footer>");
                }

                return Task.FromResult(System.Text.Encoding.UTF8.GetBytes(page));
            }
        }

        private sealed class FakeRaw(Fakes fakes) : IRawStore
        {
            public Task SaveAsync(string documentName, string language, string contentHash, byte[] content, CancellationToken cancellationToken)
            {
                fakes.Raw.Add((documentName, language));
                return Task.CompletedTask;
            }
        }

        private sealed class FakeEmbedder(Fakes fakes) : IEmbedder
        {
            public Task<IReadOnlyList<float[]>> EmbedAsync(IReadOnlyList<string> texts, CancellationToken cancellationToken)
            {
                fakes.Embedded.AddRange(texts);
                return Task.FromResult<IReadOnlyList<float[]>>(texts.Select(_ => new float[] { 1f }).ToArray());
            }
        }

        /// <summary>The store's rules in memory: drafts are refreshed, published and retired rows
        /// are never rewritten, a replace publishes drafts and retires what is not named.</summary>
        private sealed class FakeStore(Fakes fakes) : IStandardsStore
        {
            public Task<string?> GetContentHashAsync(string documentName, CancellationToken cancellationToken) =>
                Task.FromResult(fakes.Hashes.TryGetValue(documentName, out var hash) ? hash : null);

            public Task UpsertDocumentAsync(ManifestDocument document, string? contentHash, CancellationToken cancellationToken)
            {
                fakes.Hashes[document.Name] = contentHash;
                return Task.CompletedTask;
            }

            public Task<IReadOnlyDictionary<string, PublishedChunk>> PublishedChunksAsync(string documentName, CancellationToken cancellationToken) =>
                Task.FromResult<IReadOnlyDictionary<string, PublishedChunk>>(fakes.Rows
                    .Where(row => row.Value.Document == documentName && row.Value.Status == "published")
                    .ToDictionary(row => row.Key, row => new PublishedChunk(row.Value.Body, row.Value.Role, row.Value.AttachTo), StringComparer.Ordinal));

            public Task<int> WriteDraftsAsync(IReadOnlyList<EmbeddedChunk> chunks, CancellationToken cancellationToken)
            {
                var written = 0;
                foreach (var embedded in chunks)
                {
                    if (fakes.Rows.TryGetValue(embedded.Chunk.Id, out var row) && row.Status != "draft")
                    {
                        continue;
                    }

                    fakes.Rows[embedded.Chunk.Id] = new Row(embedded.Chunk.Document, embedded.Chunk.Body, "draft", embedded.Chunk.Role, embedded.Chunk.AttachTo);
                    fakes.Drafts.Add(embedded);
                    written++;
                }

                return Task.FromResult(written);
            }

            public Task<DocumentSetChange> ReplaceDocumentSetAsync(
                string documentName, IReadOnlyCollection<string> chunkIds, CancellationToken cancellationToken)
            {
                fakes.Published = true;
                var keep = chunkIds.ToHashSet(StringComparer.Ordinal);
                int published = 0, retired = 0;
                foreach (var (id, row) in fakes.Rows.Where(entry => entry.Value.Document == documentName).ToArray())
                {
                    if (row.Status == "draft" && keep.Contains(id) && !fakes.Stuck.Contains(id))
                    {
                        fakes.Rows[id] = row with { Status = "published" };
                        published++;
                    }
                    else if (row.Status == "published" && !keep.Contains(id))
                    {
                        fakes.Rows[id] = row with { Status = "retired" };
                        retired++;
                    }
                }

                return Task.FromResult(new DocumentSetChange(published, retired));
            }

            public Task<IReadOnlyList<(string, int)>> PublishedPairsAsync(CancellationToken cancellationToken) =>
                Task.FromResult<IReadOnlyList<(string, int)>>(fakes.Rows
                    .Where(row => row.Value.Status == "published")
                    .Select(row => (row.Key, VersionOf(row.Key)))
                    .ToArray());

            public Task<IReadOnlyList<(string, int)>> RetiredPairsAsync(string documentName, CancellationToken cancellationToken) =>
                Task.FromResult<IReadOnlyList<(string, int)>>(fakes.Rows
                    .Where(row => row.Value.Document == documentName && row.Value.Status == "retired")
                    .Select(row => (row.Key, VersionOf(row.Key)))
                    .ToArray());

            /// <summary>The store keeps the version in its own column; the fake reads it from the id.</summary>
            private static int VersionOf(string id) =>
                int.Parse(id[(id.LastIndexOf("/v", StringComparison.Ordinal) + 2)..], System.Globalization.CultureInfo.InvariantCulture);

            public Task SaveSnapshotAsync(string snapshotId, IReadOnlyList<(string, int)> pairs, string note, CancellationToken cancellationToken)
            {
                fakes.Snapshot = (snapshotId, pairs.Count);
                fakes.SnapshotIds = [.. pairs.Select(pair => pair.Item1)];
                fakes.SnapshotNote = note;
                return Task.CompletedTask;
            }
        }
    }

    [Fact]
    public async Task A_dry_run_writes_drafts_and_no_snapshot()
    {
        var fakes = new Fakes();

        var report = await fakes.Runner().RunAsync(TwoDocuments(), publish: false, CancellationToken.None);

        Assert.Null(report.SnapshotId);
        Assert.False(fakes.Published);
        Assert.Equal(Reported(TwoDocuments()), report.Documents.Count); // one report for each document of the manifest
        Assert.True(report.TotalChunks > 0);
        Assert.Equal(report.TotalChunks, fakes.Drafts.Count);
    }

    [Fact]
    public async Task Publish_publishes_and_saves_a_snapshot_over_the_published_set()
    {
        var fakes = new Fakes();

        var report = await fakes.Runner().RunAsync(TwoDocuments(), publish: true, CancellationToken.None);

        Assert.True(fakes.Published);
        Assert.NotNull(report.SnapshotId);
        Assert.StartsWith("snap-", report.SnapshotId);
        Assert.Equal(report.SnapshotId, fakes.Snapshot!.Value.Id);
        Assert.Equal(fakes.Drafts.Count, fakes.Snapshot.Value.Count);
    }

    [Fact]
    public async Task An_unchanged_document_is_skipped_whole()
    {
        var fakes = new Fakes();
        await fakes.Runner().RunAsync(TwoDocuments(), publish: false, CancellationToken.None);
        var embeddedFirst = fakes.Embedded.Count;

        var report = await fakes.Runner().RunAsync(TwoDocuments(), publish: false, CancellationToken.None);

        Assert.All(report.Documents, d => Assert.True(d.Skipped));
        Assert.Equal(embeddedFirst, fakes.Embedded.Count);
    }

    [Fact]
    public async Task French_pages_are_kept_as_evidence_but_not_chunked()
    {
        var fakes = new Fakes();

        await fakes.Runner().RunAsync(TwoDocuments(), publish: false, CancellationToken.None);

        Assert.Contains(fakes.Raw, entry => entry.Lang == "fr");
        Assert.DoesNotContain(fakes.Drafts, d => d.Chunk.Id.Contains("-fr"));
        Assert.All(fakes.Embedded, text => Assert.DoesNotContain("fra", text));
    }

    [Fact]
    public async Task Every_chunk_is_embedded_with_its_title_for_context()
    {
        var fakes = new Fakes();

        await fakes.Runner().RunAsync(TwoDocuments(), publish: false, CancellationToken.None);

        Assert.Equal(fakes.Drafts.Count, fakes.Embedded.Count);
        Assert.All(fakes.Embedded, text => Assert.Contains("\n", text));
    }

    [Fact]
    public async Task A_document_with_pages_is_chunked_from_every_page_each_cited_by_its_own_url()
    {
        var fakes = new Fakes();
        fakes.Pages[PrinciplesUrl] = System.Text.Encoding.UTF8.GetBytes(PrinciplesPage);

        var report = await fakes.Runner().RunAsync(TwoDocuments(), publish: false, CancellationToken.None);

        var ethics = fakes.Drafts.Select(d => d.Chunk).Where(c => c.Document == "AI ethics").ToArray();
        var principles = ethics.Where(c => c.SourceUrl == PrinciplesUrl).ToArray();
        Assert.Equal(4, principles.Length); // three principles, and the closing line under the heading
        Assert.Contains(principles, c => c.Id.Contains("item-01") && c.Body ==
            "To ensure the effective and ethical use of AI, the government will:\nPromoting openness about how, why, and when AI is used;");
        Assert.Contains(principles, c => c.Id.Contains("item-03") && c.Title.EndsWith("Item 03", StringComparison.Ordinal));
        Assert.Contains(principles, c => c.Body == "These principles guide every department.");
        Assert.Contains(ethics, c => c.SourceUrl.StartsWith(DepartmentalUrl, StringComparison.Ordinal));
        Assert.Equal(3, fakes.Raw.Count(entry => entry.Doc == "AI ethics" && entry.Lang == "en"));
        Assert.Equal(3, fakes.Raw.Count(entry => entry.Doc == "AI ethics" && entry.Lang == "fr"));
        Assert.Equal(ethics.Length, report.Documents.Single(d => d.Name == "AI ethics").Chunks);
    }

    [Fact]
    public void The_document_hash_covers_ids_titles_bodies_and_citations()
    {
        var chunk = new StandardsChunk("doc/one/v1", "Doc", "Doc > One", 1, "Keep the steep log.", "https://example.invalid/d#one");

        Assert.Equal(IndexRunner.DocumentHash([chunk]), IndexRunner.DocumentHash([chunk with { }]));
        Assert.NotEqual(IndexRunner.DocumentHash([chunk]), IndexRunner.DocumentHash([chunk with { Body = "Keep the steep log!" }]));
        Assert.NotEqual(IndexRunner.DocumentHash([chunk]), IndexRunner.DocumentHash([chunk with { Title = "Doc > Two" }]));
        Assert.NotEqual(IndexRunner.DocumentHash([chunk]), IndexRunner.DocumentHash([chunk with { Id = "doc/two/v1" }]));
        Assert.NotEqual(IndexRunner.DocumentHash([chunk]), IndexRunner.DocumentHash([chunk with { SourceUrl = "https://example.invalid/d#two" }]));
    }

    [Fact]
    public async Task Different_bytes_around_the_same_text_are_no_change()
    {
        // F7: canada.ca answers different bytes on every fetch; only the text counts.
        var fakes = new Fakes();
        await fakes.Runner().RunAsync(TwoDocuments(), publish: true, CancellationToken.None);
        var embedded = fakes.Embedded.Count;
        fakes.Noise = "2026-11-10 08:15";

        var report = await fakes.Runner().RunAsync(TwoDocuments(), publish: false, CancellationToken.None);

        Assert.All(report.Documents, d => Assert.True(d.Skipped, d.Name));
        Assert.All(report.Documents, d => Assert.Empty(d.NewIds));
        Assert.Equal(embedded, fakes.Embedded.Count);
    }

    private static byte[] Page(string url, string clause) =>
        System.Text.Encoding.UTF8.GetBytes(PageWithClause(clause, "Doc " + url));

    /// <summary>Review of 10 November, R3: a changed text kept its id, its version and the snapshot
    /// id, so nothing could tell that a requirement had changed. It is now the chunk's next version.</summary>
    [Fact]
    public async Task A_changed_text_becomes_the_next_version_and_the_published_one_is_never_rewritten()
    {
        var fakes = new Fakes();
        await fakes.Runner().RunAsync(TwoDocuments(), publish: true, CancellationToken.None);
        var url = TwoDocuments().Documents[0].Url;
        fakes.Pages[url] = Page(url, "A new obligation.");

        var report = await fakes.Runner().RunAsync(TwoDocuments(), publish: false, CancellationToken.None);

        var changed = report.Documents[0];
        Assert.False(changed.Skipped);
        var old = Assert.Single(changed.ChangedIds);
        Assert.EndsWith("/v1", old);
        var next = old[..^1] + "2";
        Assert.Equal("Default clause for " + url, fakes.Rows[old].Body);
        Assert.Equal("published", fakes.Rows[old].Status);
        Assert.Equal([next], changed.NewIds);
        Assert.Equal([old], changed.RetireIds);
        Assert.Equal("A new obligation.", fakes.Rows[next].Body);
        Assert.Equal("draft", fakes.Rows[next].Status);
        Assert.Equal(2, fakes.Drafts[^1].Chunk.Version);
    }

    [Fact]
    public async Task A_dry_run_shows_the_text_of_what_a_publish_would_add_and_of_nothing_else()
    {
        var fakes = new Fakes();
        var first = await fakes.Runner().RunAsync(TwoDocuments(), publish: true, CancellationToken.None);
        // Before anything is published every chunk is new, so every text is shown.
        Assert.All(first.Documents, document => Assert.Equal(document.NewIds, document.NewTexts.Select(text => text.Id)));
        var url = TwoDocuments().Documents[0].Url;
        fakes.Pages[url] = Page(url, "A new obligation.");

        var report = await fakes.Runner().RunAsync(TwoDocuments(), publish: false, CancellationToken.None);

        var changed = report.Documents[0];
        var shown = Assert.Single(changed.NewTexts);
        Assert.Equal(Assert.Single(changed.NewIds), shown.Id);
        Assert.EndsWith("/v2", shown.Id);
        Assert.Equal("A new obligation.", shown.Body);
        Assert.Equal(fakes.Drafts[^1].Chunk.Title, shown.Title);
        // A document whose pages give what is published shows no text.
        Assert.Empty(report.Documents[1].NewTexts);
    }

    [Fact]
    public async Task The_text_that_is_shown_carries_the_role_and_what_the_chunk_attaches_to()
    {
        var (fakes, manifest, slug) = ThreeSections();

        var report = await fakes.Runner().RunAsync(manifest, RolesFor(manifest, slug), publish: false, CancellationToken.None);

        var texts = report.Documents[0].NewTexts;
        Assert.Equal(report.Documents[0].NewIds, texts.Select(text => text.Id));
        var detail = texts.Single(text => text.Id == $"{slug}/doc-detail/v1");
        Assert.Equal("attach", detail.Role);
        Assert.Equal([$"{slug}/doc-rule"], detail.AttachTo);
        Assert.Equal(fakes.Rows[$"{slug}/doc-detail/v1"].Body, detail.Body);
        // A chunk the role file drops is not indexed, so its text is not shown.
        Assert.DoesNotContain(texts, text => text.Id.Contains("on-this-page", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_publish_of_a_new_version_retires_the_old_one_and_gives_a_new_snapshot()
    {
        var fakes = new Fakes();
        var first = await fakes.Runner().RunAsync(TwoDocuments(), publish: true, CancellationToken.None);
        var url = TwoDocuments().Documents[0].Url;
        fakes.Pages[url] = Page(url, "A new obligation.");
        var dryRun = await fakes.Runner().RunAsync(TwoDocuments(), publish: false, CancellationToken.None);
        var old = Assert.Single(dryRun.Documents[0].ChangedIds);
        var next = old[..^1] + "2";

        var second = await fakes.Runner().RunAsync(TwoDocuments(), publish: true, CancellationToken.None);

        Assert.Equal("retired", fakes.Rows[old].Status);
        Assert.Equal("published", fakes.Rows[next].Status);
        Assert.NotEqual(first.SnapshotId, second.SnapshotId);
        Assert.Equal(dryRun.PredictedSnapshotId, second.SnapshotId);
        Assert.Equal(second.TotalChunks, fakes.Snapshot!.Value.Count);
    }

    [Fact]
    public async Task An_unchanged_text_keeps_the_version_it_was_published_with()
    {
        var fakes = new Fakes();
        await fakes.Runner().RunAsync(TwoDocuments(), publish: true, CancellationToken.None);
        var url = TwoDocuments().Documents[0].Url;
        fakes.Pages[url] = Page(url, "A new obligation.");
        var second = await fakes.Runner().RunAsync(TwoDocuments(), publish: true, CancellationToken.None);

        var again = await fakes.Runner().RunAsync(TwoDocuments(), publish: false, CancellationToken.None);

        Assert.All(again.Documents, document =>
        {
            Assert.True(document.Skipped, document.Name);
            Assert.Empty(document.NewIds);
            Assert.Empty(document.ChangedIds);
            Assert.Empty(document.RetireIds);
        });
        Assert.Equal(second.SnapshotId, again.PredictedSnapshotId);
    }

    [Fact]
    public async Task A_text_that_changes_again_gets_the_version_after_the_newest()
    {
        var fakes = new Fakes();
        await fakes.Runner().RunAsync(TwoDocuments(), publish: true, CancellationToken.None);
        var url = TwoDocuments().Documents[0].Url;
        fakes.Pages[url] = Page(url, "A new obligation.");
        await fakes.Runner().RunAsync(TwoDocuments(), publish: true, CancellationToken.None);
        fakes.Pages[url] = Page(url, "A newer obligation.");

        var report = await fakes.Runner().RunAsync(TwoDocuments(), publish: true, CancellationToken.None);

        var second = Assert.Single(report.Documents[0].ChangedIds);
        Assert.EndsWith("/v2", second);
        var third = second[..^1] + "3";
        Assert.Equal("retired", fakes.Rows[second[..^1] + "1"].Status);
        Assert.Equal("retired", fakes.Rows[second].Status);
        Assert.Equal("published", fakes.Rows[third].Status);
        Assert.Equal("A newer obligation.", fakes.Rows[third].Body);
    }

    /// <summary>Review of 10 November, R4: a retired id could never be published again, so one
    /// heading that went away and came back stopped every later publish.</summary>
    [Fact]
    public async Task A_retired_chunk_the_pages_produce_again_comes_back_as_its_next_version()
    {
        var fakes = new Fakes();
        var first = await fakes.Runner().RunAsync(TwoDocuments(), publish: true, CancellationToken.None);
        var url = TwoDocuments().Documents[0].Url;
        var old = Assert.Single(first.Documents[0].NewIds);
        fakes.Pages[url] = System.Text.Encoding.UTF8.GetBytes(
            $"<html><body><main><h1 id=\"top\">Doc {url}</h1><h2 id=\"two\">2. Two</h2><p>Another section.</p></main></body></html>");
        await fakes.Runner().RunAsync(TwoDocuments(), publish: true, CancellationToken.None);
        Assert.Equal("retired", fakes.Rows[old].Status);
        fakes.Pages.Remove(url);

        var report = await fakes.Runner().RunAsync(TwoDocuments(), publish: true, CancellationToken.None);

        var next = old[..^1] + "2";
        Assert.Equal([next], report.Documents[0].NewIds);
        Assert.Empty(report.Documents[0].ChangedIds);
        Assert.Equal("retired", fakes.Rows[old].Status);
        Assert.Equal("published", fakes.Rows[next].Status);
        Assert.Equal("Default clause for " + url, fakes.Rows[next].Body);
        Assert.Equal(report.PredictedSnapshotId, report.SnapshotId);
    }

    [Fact]
    public async Task A_dry_run_shows_what_a_publish_would_change_and_changes_nothing_that_is_published()
    {
        var fakes = new Fakes();
        var document = TwoDocuments().Documents[0].Name;
        var old = Chunker.DocumentSlug(document) + "/section-part1/v1";
        fakes.Rows[old] = new Fakes.Row(document, "Two obligations in one chunk.", "published");

        var report = await fakes.Runner().RunAsync(TwoDocuments(), publish: false, CancellationToken.None);

        var first = report.Documents[0];
        Assert.Equal([old], first.RetireIds);
        Assert.Equal(first.Chunks, first.NewIds.Count);
        Assert.Equal("published", fakes.Rows[old].Status);
        Assert.All(first.NewIds, id => Assert.Equal("draft", fakes.Rows[id].Status));
        Assert.Null(report.SnapshotId);
        Assert.StartsWith("snap-", report.PredictedSnapshotId);
    }

    [Fact]
    public async Task Publish_retires_what_the_pages_no_longer_produce_and_snapshots_exactly_what_they_do()
    {
        var fakes = new Fakes();
        var document = TwoDocuments().Documents[0].Name;
        var old = Chunker.DocumentSlug(document) + "/section-part1/v1";
        fakes.Rows[old] = new Fakes.Row(document, "Two obligations in one chunk.", "published");
        var dryRun = await fakes.Runner().RunAsync(TwoDocuments(), publish: false, CancellationToken.None);

        var report = await fakes.Runner().RunAsync(TwoDocuments(), publish: true, CancellationToken.None);

        Assert.Equal("retired", fakes.Rows[old].Status);
        Assert.Equal(report.TotalChunks, fakes.Snapshot!.Value.Count);
        Assert.EndsWith(" published.", fakes.SnapshotNote); // a requirement was retired, and no document: the note names none
        Assert.Equal(dryRun.PredictedSnapshotId, report.SnapshotId);
        Assert.Equal(report.PredictedSnapshotId, report.SnapshotId);
        Assert.All(report.Documents, d => Assert.True(d.Skipped, d.Name)); // the dry run wrote everything
    }

    [Fact]
    public async Task A_draft_left_by_an_earlier_dry_run_is_rewritten_before_it_can_be_published()
    {
        var fakes = new Fakes();
        var url = TwoDocuments().Documents[0].Url;
        fakes.Pages[url] = System.Text.Encoding.UTF8.GetBytes(PageWithClause("First wording.", "Doc " + url));
        var first = await fakes.Runner().RunAsync(TwoDocuments(), publish: false, CancellationToken.None);
        var id = Assert.Single(first.Documents[0].NewIds);
        fakes.Pages[url] = System.Text.Encoding.UTF8.GetBytes(PageWithClause("Second wording.", "Doc " + url));

        await fakes.Runner().RunAsync(TwoDocuments(), publish: true, CancellationToken.None);

        Assert.Equal("Second wording.", fakes.Rows[id].Body);
        Assert.Equal("published", fakes.Rows[id].Status);
    }

    [Fact]
    public async Task A_produced_id_that_cannot_be_published_stops_before_the_snapshot()
    {
        var fakes = new Fakes();
        var first = await fakes.Runner().RunAsync(TwoDocuments(), publish: false, CancellationToken.None);
        var id = first.Documents[0].NewIds[0];
        fakes.Stuck.Add(id);

        var failure = await Assert.ThrowsAsync<InvalidOperationException>(
            () => fakes.Runner().RunAsync(TwoDocuments(), publish: true, CancellationToken.None));

        Assert.Contains(id, failure.Message);
        Assert.Null(fakes.Snapshot);
    }

    [Fact]
    public async Task A_page_that_yields_nothing_stops_the_run_before_anything_is_written()
    {
        var fakes = new Fakes();
        fakes.Pages[TwoDocuments().Documents[0].Url] = System.Text.Encoding.UTF8.GetBytes("<html><body><main><p>Service unavailable.</p></main></body></html>");

        var failure = await Assert.ThrowsAsync<InvalidOperationException>(
            () => fakes.Runner().RunAsync(TwoDocuments(), publish: true, CancellationToken.None));

        Assert.Contains(TwoDocuments().Documents[0].Name, failure.Message);
        Assert.Empty(fakes.Drafts);
        Assert.False(fakes.Published);
    }

    [Fact]
    public async Task A_document_that_splits_by_clause_gives_one_chunk_per_clause_from_its_main_page()
    {
        // F12: the manifest marks the Directive and the Policy "split": "clauses".
        var fakes = new Fakes();
        var directive = TwoDocuments().Documents.Single(d => d.Name == "Directive on Automated Decision-Making");
        Assert.True(directive.ClausesAreRequirements);
        fakes.Pages[directive.Url] = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "fixtures", "directive-tea-clauses.html"));

        var report = await fakes.Runner().RunAsync(TwoDocuments(), publish: false, CancellationToken.None);

        var ids = report.Documents.Single(d => d.Name == directive.Name).NewIds;
        Assert.Contains("directive-on-automated-decision-making/6-1-1/v1", ids);
        Assert.Contains("directive-on-automated-decision-making/6-1-2-2/v1", ids);
        Assert.Contains("directive-on-automated-decision-making/directive-on-thoughtful-tea-brewing-appendix-c-steeping-requirements-by-level-notice/v1", ids);
        Assert.DoesNotContain(ids, id => id.EndsWith("-6-requirements/v1", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Two_pages_that_give_the_same_chunk_id_stop_the_run_instead_of_dropping_one()
    {
        var fakes = new Fakes();
        var same = System.Text.Encoding.UTF8.GetBytes(PageWithClause("Same text", "Same page"));
        fakes.Pages[PrinciplesUrl] = same;
        fakes.Pages[DepartmentalUrl] = same;

        var failure = await Assert.ThrowsAsync<InvalidOperationException>(
            () => fakes.Runner().RunAsync(TwoDocuments(), publish: false, CancellationToken.None));

        Assert.Contains("AI ethics", failure.Message);
        Assert.DoesNotContain(fakes.Drafts, d => d.Chunk.Document == "AI ethics");
    }

    // ---- A whole document retired, and replaced (essential outcome 4A; 13 Nov 2026) ----

    /// <summary>A publish of the repository's documents and the invented one beside them. Answers
    /// the report, and the id of the one requirement the invented document has.</summary>
    private static async Task<(IndexReport Report, string TeaId)> PublishedWithTea(Fakes fakes)
    {
        var report = await fakes.Runner().RunAsync(With(more: [Tea]), publish: true, CancellationToken.None);
        var tea = report.Documents.Single(document => document.Name == Tea);
        return (report, Assert.Single(tea.NewIds));
    }

    [Fact]
    public async Task A_dry_run_names_what_a_publish_would_retire_of_a_retired_document_and_fetches_nothing_of_it()
    {
        var fakes = new Fakes();
        var (before, teaId) = await PublishedWithTea(fakes);
        Assert.StartsWith(Chunker.DocumentSlug(Tea) + "/", teaId);
        Assert.Contains(TeaUrl, fakes.Fetched);
        fakes.Fetched.Clear();
        fakes.Raw.Clear();
        var drafts = fakes.Drafts.Count;

        var manifest = With(retired: [(Tea, null)]);
        var report = await fakes.Runner().RunAsync(manifest, publish: false, CancellationToken.None);

        // The retired document is the last line of the report, after the documents of the manifest.
        Assert.Equal(Reported(manifest), report.Documents.Count);
        var tea = report.Documents[^1];
        Assert.Equal((Tea, RetiredOn, RetiredWhy), (tea.Name, tea.RetiredOn, tea.RetiredWhy));
        Assert.Null(tea.ReplacedBy);
        Assert.Equal([teaId], tea.RetireIds);
        Assert.Equal((0, 0, 0), (tea.Sections, tea.Chunks, tea.Written));
        Assert.False(tea.Skipped);
        Assert.Empty(tea.NewIds);
        Assert.Empty(tea.ChangedIds);
        Assert.Empty(tea.NewTexts);
        // A document the manifest lists is never reported as retired, whatever else the organization retired.
        Assert.All(
            report.Documents.Where(document => manifest.Documents.Any(listed => listed.Name == document.Name)),
            document => Assert.Null(document.RetiredOn));

        // Nothing of it was fetched, kept raw or written, and a dry run retires nothing.
        Assert.DoesNotContain(TeaUrl, fakes.Fetched);
        Assert.NotEmpty(fakes.Fetched);
        Assert.DoesNotContain(fakes.Raw, saved => saved.Doc == Tea);
        Assert.Equal(drafts, fakes.Drafts.Count);
        Assert.Equal("published", fakes.Rows[teaId].Status);
        Assert.Null(report.SnapshotId);

        // The snapshot a publish would save is the one of the documents that are left.
        var alone = await new Fakes().Runner().RunAsync(TwoDocuments(), publish: false, CancellationToken.None);
        Assert.Equal(alone.PredictedSnapshotId, report.PredictedSnapshotId);
        Assert.NotEqual(before.SnapshotId, report.PredictedSnapshotId);
    }

    [Fact]
    public async Task The_requirements_a_publish_would_retire_of_a_retired_document_are_named_in_the_order_of_their_ids()
    {
        var fakes = new Fakes();
        fakes.Pages[TeaUrl] = System.Text.Encoding.UTF8.GetBytes(
            "<html><body><main><h1 id=\"top\">Tea</h1><h2>Water</h2><p>The water is fresh.</p>" +
            "<h2>Kettle</h2><p>The kettle is clean.</p><h2>Cup</h2><p>The cup is warm.</p></main></body></html>");
        var before = await fakes.Runner().RunAsync(With(more: [Tea]), publish: true, CancellationToken.None);
        var ids = before.Documents.Single(document => document.Name == Tea).NewIds;
        Assert.Equal(3, ids.Count);
        Assert.NotEqual(ids.Order(StringComparer.Ordinal).ToArray(), ids.ToArray()); // the page gives them in another order

        var report = await fakes.Runner().RunAsync(With(retired: [(Tea, null)]), publish: false, CancellationToken.None);

        Assert.Equal(ids.Order(StringComparer.Ordinal).ToArray(), report.Documents[^1].RetireIds.ToArray());
    }

    [Fact]
    public async Task A_publish_retires_every_requirement_of_a_retired_document_and_deletes_none()
    {
        var fakes = new Fakes();
        var (before, teaId) = await PublishedWithTea(fakes);
        Assert.Contains(teaId, fakes.SnapshotIds);
        Assert.DoesNotContain("Retired by the manifest", fakes.SnapshotNote);
        var others = fakes.Rows.Where(row => row.Value.Status == "published" && row.Key != teaId).Select(row => row.Key).ToArray();
        var manifest = With(retired: [(Tea, null)]);

        var report = await fakes.Runner().RunAsync(manifest, publish: true, CancellationToken.None);

        Assert.Equal("retired", fakes.Rows[teaId].Status);
        Assert.Equal("Default clause for " + TeaUrl, fakes.Rows[teaId].Body); // retired, and still there to be read
        Assert.All(others, id => Assert.Equal("published", fakes.Rows[id].Status));
        Assert.Equal([teaId], report.Documents[^1].RetireIds);
        Assert.Equal(report.PredictedSnapshotId, report.SnapshotId);
        Assert.NotEqual(before.SnapshotId, report.SnapshotId);
        Assert.Equal(report.SnapshotId, fakes.Snapshot!.Value.Id);
        Assert.DoesNotContain(teaId, fakes.SnapshotIds);
        Assert.Equal(others.Order(StringComparer.Ordinal), fakes.SnapshotIds.Order(StringComparer.Ordinal));
        Assert.EndsWith($"1 retired, {others.Length} published. Retired by the manifest: {Tea}.", fakes.SnapshotNote);

        // The next run finds nothing left to retire, and the same snapshot.
        var again = await fakes.Runner().RunAsync(manifest, publish: false, CancellationToken.None);
        var tea = again.Documents[^1];
        Assert.Equal((Tea, RetiredOn), (tea.Name, tea.RetiredOn));
        Assert.True(tea.Skipped);
        Assert.Empty(tea.RetireIds);
        Assert.Equal(report.SnapshotId, again.PredictedSnapshotId);

        // A later publish retires nothing of it, and the note of its snapshot does not say that it did.
        await fakes.Runner().RunAsync(manifest, publish: true, CancellationToken.None);
        Assert.DoesNotContain("Retired by the manifest", fakes.SnapshotNote);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_document_that_is_only_gone_from_the_manifest_stops_the_run_before_anything_is_fetched_or_written(bool publish)
    {
        // Nobody said that the document was retired: its line is just not there. No run takes a
        // whole instrument out of the standards on that.
        var fakes = new Fakes();
        var (before, teaId) = await PublishedWithTea(fakes);
        fakes.Fetched.Clear();
        var drafts = fakes.Drafts.Count;

        var failure = await Assert.ThrowsAsync<InvalidOperationException>(
            () => fakes.Runner().RunAsync(TwoDocuments(), publish, CancellationToken.None));

        Assert.StartsWith("Nothing was written", failure.Message);
        Assert.Contains($"({Chunker.DocumentSlug(Tea)})", failure.Message);
        Assert.Contains("list it under \"retired\" in the manifest", failure.Message);
        Assert.Empty(fakes.Fetched);
        Assert.Equal(drafts, fakes.Drafts.Count);
        Assert.Equal("published", fakes.Rows[teaId].Status);
        Assert.Equal(before.SnapshotId, fakes.Snapshot!.Value.Id);
    }

    [Fact]
    public async Task A_retired_document_that_the_manifest_lists_again_comes_back_as_its_next_versions()
    {
        var fakes = new Fakes();
        var (first, teaId) = await PublishedWithTea(fakes);
        var without = await fakes.Runner().RunAsync(With(retired: [(Tea, null)]), publish: true, CancellationToken.None);

        var report = await fakes.Runner().RunAsync(With(more: [Tea]), publish: true, CancellationToken.None);

        // The same text under the same name: a retired row is never published again, so the
        // requirement is back as its next version, and the snapshot is a new one.
        var next = teaId[..^1] + "2";
        var tea = report.Documents.Single(document => document.Name == Tea);
        Assert.Null(tea.RetiredOn);
        Assert.False(tea.Skipped);
        Assert.Equal([next], tea.NewIds);
        Assert.Empty(tea.RetireIds);
        Assert.Equal("retired", fakes.Rows[teaId].Status);
        Assert.Equal("published", fakes.Rows[next].Status);
        Assert.Equal(fakes.Rows[teaId].Body, fakes.Rows[next].Body);
        Assert.Equal(report.PredictedSnapshotId, report.SnapshotId);
        Assert.NotEqual(first.SnapshotId, report.SnapshotId);
        Assert.NotEqual(without.SnapshotId, report.SnapshotId);
        Assert.Contains(next, fakes.SnapshotIds);
        Assert.DoesNotContain(teaId, fakes.SnapshotIds);
    }

    [Fact]
    public async Task A_document_that_takes_the_place_of_a_retired_one_is_indexed_under_its_own_name_and_the_report_says_which()
    {
        const string Newer = "Guide on Thoughtful Tea Brewing 2027";
        var fakes = new Fakes();
        var (_, teaId) = await PublishedWithTea(fakes);

        var report = await fakes.Runner().RunAsync(With(more: [Newer], retired: [(Tea, Newer)]), publish: true, CancellationToken.None);

        var old = report.Documents.Single(document => document.Name == Tea);
        var newer = report.Documents.Single(document => document.Name == Newer);
        Assert.Equal((Tea, RetiredOn, Newer), (old.Name, old.RetiredOn, old.ReplacedBy));
        Assert.Equal([teaId], old.RetireIds);
        Assert.Equal(Newer, newer.Name);
        Assert.Null(newer.RetiredOn);
        var newId = Assert.Single(newer.NewIds);
        Assert.StartsWith(Chunker.DocumentSlug(Newer) + "/", newId);
        Assert.Equal("retired", fakes.Rows[teaId].Status);
        Assert.Equal("published", fakes.Rows[newId].Status);
        Assert.Equal(Newer, fakes.Rows[newId].Document);
        Assert.Contains(newId, fakes.SnapshotIds);
        Assert.DoesNotContain(teaId, fakes.SnapshotIds);
    }

    [Fact]
    public async Task A_retired_document_that_was_changed_in_a_dry_run_before_leaves_its_draft_unpublished()
    {
        // The page of the document changed, a dry run wrote the new text as a draft, and then the
        // organization retired the document. The draft is of no produced document: it stays a draft.
        var fakes = new Fakes();
        var (_, teaId) = await PublishedWithTea(fakes);
        fakes.Pages[TeaUrl] = System.Text.Encoding.UTF8.GetBytes(PageWithClause("Another steeping time.", "Doc " + TeaUrl));
        var changed = await fakes.Runner().RunAsync(With(more: [Tea]), publish: false, CancellationToken.None);
        var draft = Assert.Single(changed.Documents.Single(document => document.Name == Tea).NewIds);
        Assert.Equal("draft", fakes.Rows[draft].Status);

        var report = await fakes.Runner().RunAsync(With(retired: [(Tea, null)]), publish: true, CancellationToken.None);

        Assert.Equal("retired", fakes.Rows[teaId].Status);
        Assert.Equal("draft", fakes.Rows[draft].Status);
        Assert.DoesNotContain(draft, fakes.SnapshotIds);
        Assert.Equal(report.PredictedSnapshotId, report.SnapshotId);
    }

    [Fact]
    public async Task A_retired_document_has_no_role_file_and_a_publish_with_roles_goes_through()
    {
        var (fakes, manifest, slug) = ThreeSections();
        await fakes.Runner().RunAsync(With(more: [Tea]), publish: true, CancellationToken.None);
        var teaId = fakes.Rows.Keys.Single(id => id.StartsWith(Chunker.DocumentSlug(Tea) + "/", StringComparison.Ordinal));
        var retiring = With(retired: [(Tea, null)]);

        var report = await fakes.Runner().RunAsync(retiring, RolesFor(retiring, slug), publish: true, CancellationToken.None);

        Assert.NotNull(report.SnapshotId);
        Assert.Equal("retired", fakes.Rows[teaId].Status);
        Assert.Empty(report.Documents[^1].Roles);
        Assert.Empty(report.Documents[^1].Unassigned);
        Assert.Equal(Reported(manifest) + 1, Reported(retiring)); // one more than the organization had retired before
        Assert.Equal(Reported(retiring), report.Documents.Count);
    }

    // ---- Roles (knowledge base design of 10 November, rules 2, 3 and 9) ----

    private static string RoleFile(string document, params (string Name, string Role, string? To)[] chunks) =>
        JsonSerializer.Serialize(new
        {
            document,
            chunks = chunks.Select(chunk => chunk.To is null
                ? (object)new { name = chunk.Name, role = chunk.Role }
                : new { name = chunk.Name, role = chunk.Role, to = new[] { chunk.To } }).ToArray(),
        });

    /// <summary>One page with three sections for the first document. The rest of the manifest
    /// answers its default pages.</summary>
    private static (Fakes Fakes, Manifest Manifest, string Slug) ThreeSections()
    {
        var fakes = new Fakes();
        var manifest = TwoDocuments();
        var url = manifest.Documents[0].Url;
        fakes.Pages[url] = System.Text.Encoding.UTF8.GetBytes(
            "<html><body><main><h1 id=\"top\">Doc</h1><h2>On this page</h2><p>A menu.</p>" +
            "<h2>Rule</h2><p>The steep time is set before the kettle boils.</p>" +
            "<h2>Detail</h2><p>For green tea, two minutes.</p></main></body></html>");
        return (fakes, manifest, Chunker.DocumentSlug(manifest.Documents[0].Name));
    }

    /// <summary>The chunk names a document's default pages give, so a role file can name them all.</summary>
    private static IEnumerable<string> DefaultNames(ManifestDocument document)
    {
        var prefix = Chunker.DocumentSlug(document.Name).Length + 1;
        var pages = new[] { (document.Url, document.ListItemsAreRequirements, document.ClausesAreRequirements) }
            .Concat((document.Pages ?? []).Select(page => (page.Url, page.ListItemsAreRequirements, page.ClausesAreRequirements)));
        foreach (var (url, list, clauses) in pages)
        {
            var sections = PolicyHtmlParser.Parse(PageWithClause("Default clause for " + url, "Doc " + url), list, clauses);
            foreach (var chunk in Chunker.Chunk(document.Name, url, sections))
            {
                yield return chunk.Id[prefix..^3];
            }
        }
    }

    /// <summary>Role files for the whole manifest: the three sections of the first document as
    /// asked, every default chunk of the rest as context.</summary>
    private static Roles RolesFor(Manifest manifest, string slug, string detailRole = "attach", bool nameTheMenu = true, bool dropAll = false)
    {
        var first = new List<(string, string, string?)>
        {
            ("doc-rule", dropAll ? "drop" : "judge", null),
            ("doc-detail", dropAll ? "drop" : detailRole, !dropAll && detailRole == "attach" ? slug + "/doc-rule" : null),
        };
        if (nameTheMenu)
        {
            first.Add(("doc-on-this-page", "drop", null));
        }

        var files = new List<string> { RoleFile(manifest.Documents[0].Name, [.. first]) };
        files.AddRange(manifest.Documents.Skip(1).Select(document =>
            RoleFile(document.Name, [.. DefaultNames(document).Select(name => (name, "context", (string?)null))])));
        return Roles.Load(files, manifest);
    }

    [Fact]
    public async Task A_chunk_gets_the_role_its_file_gives_it_and_a_dropped_chunk_is_not_indexed()
    {
        var (fakes, manifest, slug) = ThreeSections();

        var report = await fakes.Runner().RunAsync(manifest, RolesFor(manifest, slug), publish: false, CancellationToken.None);

        var first = report.Documents[0];
        Assert.Equal(2, first.Chunks);
        Assert.Equal([$"{slug}/doc-rule/v1", $"{slug}/doc-detail/v1"], first.NewIds);
        Assert.Equal("judge", fakes.Rows[$"{slug}/doc-rule/v1"].Role);
        Assert.Equal("attach", fakes.Rows[$"{slug}/doc-detail/v1"].Role);
        Assert.Equal([$"{slug}/doc-rule"], fakes.Rows[$"{slug}/doc-detail/v1"].AttachTo);
        Assert.False(fakes.Rows.ContainsKey($"{slug}/doc-on-this-page/v1"));
        Assert.Equal(1, first.Roles["drop"]);
        Assert.Equal(1, first.Roles["judge"]);
        Assert.Empty(first.Unassigned);
        Assert.Empty(first.Orphans);
    }

    [Fact]
    public async Task A_chunk_no_role_file_names_is_reported_and_a_publish_is_refused()
    {
        var (fakes, manifest, slug) = ThreeSections();
        var roles = RolesFor(manifest, slug, nameTheMenu: false);

        var dryRun = await fakes.Runner().RunAsync(manifest, roles, publish: false, CancellationToken.None);
        Assert.Equal(["doc-on-this-page"], dryRun.Documents[0].Unassigned);

        var refusal = await Assert.ThrowsAsync<InvalidOperationException>(
            () => fakes.Runner().RunAsync(manifest, roles, publish: true, CancellationToken.None));

        Assert.Contains("doc-on-this-page", refusal.Message);
        Assert.Null(fakes.Snapshot);
        Assert.False(fakes.Published);
    }

    [Fact]
    public async Task A_role_for_a_chunk_the_pages_do_not_produce_is_listed_and_stops_nothing()
    {
        var (fakes, manifest, slug) = ThreeSections();
        var url = manifest.Documents[0].Url;
        fakes.Pages[url] = System.Text.Encoding.UTF8.GetBytes(
            "<html><body><main><h1 id=\"top\">Doc</h1><h2>Rule</h2><p>The steep time is set before the kettle boils.</p>" +
            "<h2>Detail</h2><p>For green tea, two minutes.</p></main></body></html>");

        var report = await fakes.Runner().RunAsync(manifest, RolesFor(manifest, slug), publish: true, CancellationToken.None);

        Assert.Equal(["doc-on-this-page"], report.Documents[0].Orphans);
        Assert.NotNull(report.SnapshotId);
    }

    [Fact]
    public async Task A_changed_role_is_a_new_version_and_a_new_snapshot()
    {
        var (fakes, manifest, slug) = ThreeSections();
        var first = await fakes.Runner().RunAsync(manifest, RolesFor(manifest, slug), publish: true, CancellationToken.None);

        var second = await fakes.Runner().RunAsync(
            manifest, RolesFor(manifest, slug, detailRole: "context"), publish: true, CancellationToken.None);

        Assert.Equal([$"{slug}/doc-detail/v1"], second.Documents[0].ChangedIds);
        Assert.Equal("retired", fakes.Rows[$"{slug}/doc-detail/v1"].Status);
        Assert.Equal("published", fakes.Rows[$"{slug}/doc-detail/v2"].Status);
        Assert.Equal("context", fakes.Rows[$"{slug}/doc-detail/v2"].Role);
        Assert.Equal("published", fakes.Rows[$"{slug}/doc-rule/v1"].Status); // same text, same role: same version
        Assert.NotEqual(first.SnapshotId, second.SnapshotId);
    }

    [Fact]
    public async Task The_same_roles_twice_change_nothing()
    {
        var (fakes, manifest, slug) = ThreeSections();
        var first = await fakes.Runner().RunAsync(manifest, RolesFor(manifest, slug), publish: true, CancellationToken.None);

        var again = await fakes.Runner().RunAsync(manifest, RolesFor(manifest, slug), publish: false, CancellationToken.None);

        Assert.All(again.Documents, document => Assert.True(document.Skipped, document.Name));
        Assert.Equal(first.SnapshotId, again.PredictedSnapshotId);
    }

    [Fact]
    public async Task A_role_file_that_drops_every_chunk_of_a_document_stops_the_run()
    {
        var (fakes, manifest, slug) = ThreeSections();

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => fakes.Runner().RunAsync(manifest, RolesFor(manifest, slug, dropAll: true), publish: false, CancellationToken.None));
    }

    [Fact]
    public async Task Every_chunk_carries_its_kind_and_the_type_of_its_document()
    {
        var fakes = new Fakes();
        var manifest = TwoDocuments();
        var directive = manifest.Documents.Single(d => d.Name == "Directive on Automated Decision-Making");
        fakes.Pages[directive.Url] = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "fixtures", "directive-tea-page.html"));

        await fakes.Runner().RunAsync(manifest, publish: false, CancellationToken.None);

        var chunks = fakes.Drafts.Select(draft => draft.Chunk).Where(chunk => chunk.Document == directive.Name).ToArray();
        Assert.All(chunks, chunk => Assert.Equal(directive.Type, chunk.Type));
        Assert.Equal("clause", Assert.Single(chunks, chunk => chunk.Id.EndsWith("/6-2-1/v1", StringComparison.Ordinal)).Kind);
        Assert.Equal("6.2.1", Assert.Single(chunks, chunk => chunk.Id.EndsWith("/6-2-1/v1", StringComparison.Ordinal)).Clause);
        Assert.Equal("definition", Assert.Single(chunks, chunk => chunk.Title.EndsWith("> kettle", StringComparison.Ordinal)).Kind);
        Assert.Equal("row", Assert.Single(chunks, chunk => chunk.Title.EndsWith("> Level II", StringComparison.Ordinal)).Kind);
    }
}

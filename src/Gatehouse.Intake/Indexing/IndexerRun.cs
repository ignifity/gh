using Azure.AI.OpenAI;
using Azure.Core;
using Azure.Storage.Blobs;
using Gatehouse.Standards;

namespace Gatehouse.Intake.Indexing;

/// <summary>
/// One run of the indexer, for its two callers: the door (IndexStandardsFunction), which the
/// operator or the pipeline calls, and the daily timer (DailyWatchFunction), which only ever
/// asks for a dry run. The settings are read for each run and not at the start of the app, so
/// that a missing one fails that run with its name and the service hook keeps taking
/// deliveries. A run that the indexer itself refuses (a chunk without a role, a schema that is
/// behind, a manifest that is wrong) throws InvalidOperationException with the reason.
/// </summary>
public static class IndexerRun
{
    public static readonly IReadOnlyList<string> SettingNames =
    [
        "INDEXER_PG_HOST", "INDEXER_PG_USER", "INDEXER_OPENAI_ENDPOINT",
        "INDEXER_EMBED_DEPLOYMENT", "INDEXER_BLOB_ENDPOINT",
    ];

    /// <summary>The settings of the indexer as the app has them, and the names of those that are missing.</summary>
    public static (IReadOnlyDictionary<string, string?> Settings, IReadOnlyList<string> Missing) ReadSettings()
    {
        var settings = SettingNames.ToDictionary(name => name, Environment.GetEnvironmentVariable);
        return (settings, settings.Where(pair => string.IsNullOrWhiteSpace(pair.Value)).Select(pair => pair.Key).ToArray());
    }

    /// <summary>Fetches, chunks and compares, and publishes only when it is asked to.</summary>
    public static async Task<IndexReport> RunAsync(
        TokenCredential credential, IReadOnlyDictionary<string, string?> settings, bool publish, CancellationToken cancellationToken)
    {
        var manifestPath = Path.Combine(AppContext.BaseDirectory, "standards", "manifest.json");
        using var http = new HttpClient();
        http.DefaultRequestHeaders.UserAgent.ParseAdd("GatehouseIndexer/0.1");
        await using var store = new NpgsqlStandardsStore(
            settings["INDEXER_PG_HOST"]!, "standards", settings["INDEXER_PG_USER"]!, credential);
        var runner = new IndexRunner(
            new HttpDocumentSource(http),
            new BlobRawStore(new BlobServiceClient(new Uri(settings["INDEXER_BLOB_ENDPOINT"]!), credential)),
            new AzureOpenAIEmbedder(
                new AzureOpenAIClient(new Uri(settings["INDEXER_OPENAI_ENDPOINT"]!), credential),
                settings["INDEXER_EMBED_DEPLOYMENT"]!),
            store);

        // The role files travel with the manifest. No folder means no roles yet: every chunk is
        // indexed without one, as before. The manifest is read here, so that a manifest that is
        // wrong (a retired document without its day or its reason) is refused with the reason too.
        var manifest = Manifest.Load(await File.ReadAllTextAsync(manifestPath, cancellationToken));
        var rolesFolder = Path.Combine(AppContext.BaseDirectory, "standards", "roles");
        var roles = Directory.Exists(rolesFolder)
            ? Roles.Load(Directory.GetFiles(rolesFolder, "*.json").Order(StringComparer.Ordinal).Select(File.ReadAllText), manifest)
            : null;

        await store.EnsureSchemaAsync(cancellationToken);
        return await runner.RunAsync(manifest, roles, publish, cancellationToken);
    }
}

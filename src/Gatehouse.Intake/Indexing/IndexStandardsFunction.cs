using System.Net;
using System.Text.Json;
using Azure.Core;
using Gatehouse.Standards;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Gatehouse.Intake.Indexing;

/// <summary>
/// The indexer's door, HTTP trigger with Function key auth: the operator calls it, or the ops
/// workflow on a merged request (ops/indexer.json), and nothing else does. Settings are read per call, not at startup, on purpose: the service hook
/// must keep taking deliveries even when the indexer's settings lag behind a deploy, so
/// a missing indexer setting fails this request with its name instead of the whole app.
/// Default is a dry run (fetch, chunk, embed, write drafts); publish=true also publishes
/// and writes the snapshot, the deliberate step.
/// </summary>
public sealed class IndexStandardsFunction(TokenCredential credential, ILogger<IndexStandardsFunction> logger)
{
    [Function("IndexStandards")]
    public async Task<HttpResponseData> RunAsync(
        [HttpTrigger(AuthorizationLevel.Function, "post", Route = "index-standards")] HttpRequestData request,
        CancellationToken cancellationToken)
    {
        var (settings, missing) = IndexerRun.ReadSettings();
        if (missing.Count > 0)
        {
            var bad = request.CreateResponse(HttpStatusCode.InternalServerError);
            await bad.WriteStringAsync($"Missing app setting(s): {string.Join(", ", missing)}", cancellationToken);
            return bad;
        }

        var publish = string.Equals(
            System.Web.HttpUtility.ParseQueryString(request.Url.Query).Get("publish"),
            "true", StringComparison.OrdinalIgnoreCase);

        IndexReport report;
        try
        {
            report = await IndexerRun.RunAsync(credential, settings, publish, cancellationToken);
        }
        catch (InvalidOperationException refusal)
        {
            // The run's own refusals (a chunk without a role, a page that produced nothing, a
            // schema that is behind, a document with published requirements that the manifest
            // no longer names) answer with their reason, so the caller reads why.
            logger.LogWarning("Index run refused: {Reason}", refusal.Message);
            var refused = request.CreateResponse(HttpStatusCode.Conflict);
            await refused.WriteStringAsync(refusal.Message, cancellationToken);
            return refused;
        }
        catch (PostgresException database)
        {
            // The standards database refused a statement, for example because the role the
            // indexer signs in with may not write a table. The answer is still a 500, as it was,
            // and it now says the code, so the caller reads why and does not need the log.
            var said = IndexerFailures.Database(database.SqlState, database.MessageText);
            logger.LogError(database, "Index run stopped by the standards database: {Reason}", said);
            var stopped = request.CreateResponse(HttpStatusCode.InternalServerError);
            await stopped.WriteStringAsync(said, cancellationToken);
            return stopped;
        }

        logger.LogInformation(
            "Index run done: {Chunks} chunk(s) across {Documents} document(s), snapshot {Snapshot}.",
            report.TotalChunks, report.Documents.Count, report.SnapshotId ?? "not published");

        var response = request.CreateResponse(HttpStatusCode.OK);
        await response.WriteStringAsync(JsonSerializer.Serialize(report,
            new JsonSerializerOptions { WriteIndented = true }), cancellationToken);
        return response;
    }
}

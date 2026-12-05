using System.Net;
using Azure;
using Azure.Core;
using Azure.Storage.Blobs;
using Microsoft.Azure.Cosmos;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using Microsoft.Extensions.Logging;

namespace Gatehouse.Intake;

/// <summary>
/// The doors to read a run, HTTP triggers with Function key auth. GET runs/{workItemId}/{runId}
/// answers the run record as the hub stored it; with ?evidence=true it answers the evidence
/// file the record points at. GET systems/{workItemId}/assessment answers the latest assessment
/// of one system the same way, for a caller that knows the system and not the run; with
/// ?approved=true it is the newest one a person approved. Read only: reads in the runs
/// container and a download from the evidence container, all as the managed identity. The
/// rules are in RunReader; this class is the wiring.
/// </summary>
public sealed class ReadRunFunction(
    CosmosClient cosmos, TokenCredential credential, IEventPublisher publisher, ILogger<ReadRunFunction> logger)
{
    /// <summary>The note the caller gave of itself in its header, or null. Never a key.</summary>
    private static string? CallerOf(HttpRequestData request) =>
        request.Headers.TryGetValues(ReadLog.CallerHeader, out var values) ? values.FirstOrDefault() : null;

    /// <summary>Who signed in for this call, at a door that asks for a sign in, or null (DoorSignIn).</summary>
    private static string? SignedInOf(HttpRequestData request) => DoorSignIn.Of(request.FunctionContext.Items);

    private static DateTimeOffset Now() => DateTimeOffset.UtcNow;

    /// <summary>The hub's run records (infra/06-cosmos.bicep).</summary>
    public const string RunsContainer = "runs";

    [Function("ReadRun")]
    public async Task<HttpResponseData> RunAsync(
        [HttpTrigger(AuthorizationLevel.Function, "get", Route = "runs/{workItemId:long}/{runId}")] HttpRequestData request,
        long workItemId,
        string runId,
        CancellationToken cancellationToken)
    {
        var evidence = string.Equals(
            System.Web.HttpUtility.ParseQueryString(request.Url.Query).Get("evidence"),
            "true", StringComparison.OrdinalIgnoreCase);

        var reader = new RunReader(ReadRunAsync, ReadBlobAsync);
        var answer = await reader.ReadAsync(workItemId, runId, evidence, cancellationToken);
        // The read goes on the timeline before it is answered (ReadLog).
        answer = await ReadLog.AnswerAsync(
            answer, workItemId, "ReadRun", evidence, CallerOf(request), publisher, Now, cancellationToken, SignedInOf(request));
        logger.LogInformation(
            "Run read {Status}: work item {WorkItemId}, run {RunId}, evidence {Evidence}.",
            answer.Status, workItemId, RunReader.IsRunId(runId) ? runId : "(not a run id)", evidence);

        var response = request.CreateResponse((HttpStatusCode)answer.Status);
        if (answer.Json)
        {
            response.Headers.Add("Content-Type", "application/json; charset=utf-8");
        }

        await response.WriteStringAsync(answer.Body, cancellationToken);
        return response;
    }

    [Function("ReadLatestAssessment")]
    public async Task<HttpResponseData> LatestAsync(
        [HttpTrigger(AuthorizationLevel.Function, "get", Route = "systems/{workItemId:long}/assessment")] HttpRequestData request,
        long workItemId,
        CancellationToken cancellationToken)
    {
        var query = System.Web.HttpUtility.ParseQueryString(request.Url.Query);
        var approved = string.Equals(query.Get("approved"), "true", StringComparison.OrdinalIgnoreCase);
        var evidence = string.Equals(query.Get("evidence"), "true", StringComparison.OrdinalIgnoreCase);

        var reader = new RunReader(ReadRunAsync, ReadBlobAsync, ListRunsAsync);
        var answer = await reader.LatestAsync(workItemId, approved, evidence, cancellationToken);
        answer = await ReadLog.AnswerAsync(
            answer, workItemId, "ReadLatestAssessment", evidence, CallerOf(request), publisher, Now, cancellationToken, SignedInOf(request));
        logger.LogInformation(
            "Latest assessment read {Status}: work item {WorkItemId}, approved only {Approved}, evidence {Evidence}.",
            answer.Status, workItemId, approved, evidence);

        var response = request.CreateResponse((HttpStatusCode)answer.Status);
        if (answer.Json)
        {
            response.Headers.Add("Content-Type", "application/json; charset=utf-8");
        }

        await response.WriteStringAsync(answer.Body, cancellationToken);
        return response;
    }

    /// <summary>The runs of one work item, from one partition of the runs container.</summary>
    private async Task<IReadOnlyList<RunListing>> ListRunsAsync(long workItemId, CancellationToken cancellationToken)
    {
        var container = cosmos.GetContainer(IntakeSettings.CosmosDatabase, RunsContainer);
        var runs = new List<RunListing>();
        using var iterator = container.GetItemQueryStreamIterator(
            new QueryDefinition(RunReader.RunsOfQuery).WithParameter("@workItemId", workItemId),
            requestOptions: new QueryRequestOptions { PartitionKey = new PartitionKey(workItemId) });
        while (iterator.HasMoreResults)
        {
            using var page = await iterator.ReadNextAsync(cancellationToken);
            if (!page.IsSuccessStatusCode)
            {
                throw new InvalidOperationException($"The runs container answered {(int)page.StatusCode} for the runs of work item {workItemId}.");
            }

            using var text = new StreamReader(page.Content);
            runs.AddRange(RunReader.ReadListing(await text.ReadToEndAsync(cancellationToken)));
        }

        return runs;
    }

    /// <summary>The stored run document, or null when there is none. The partition key of the
    /// runs container is the work item id.</summary>
    private async Task<string?> ReadRunAsync(long workItemId, string runId, CancellationToken cancellationToken)
    {
        var container = cosmos.GetContainer(IntakeSettings.CosmosDatabase, RunsContainer);
        using var stored = await container.ReadItemStreamAsync(
            runId, new PartitionKey(workItemId), cancellationToken: cancellationToken);
        if (stored.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        if (!stored.IsSuccessStatusCode)
        {
            throw new InvalidOperationException($"The runs container answered {(int)stored.StatusCode} for run {runId}.");
        }

        using var text = new StreamReader(stored.Content);
        return await text.ReadToEndAsync(cancellationToken);
    }

    /// <summary>The evidence file as text, or null when the blob is gone.</summary>
    private async Task<string?> ReadBlobAsync(Uri location, CancellationToken cancellationToken)
    {
        try
        {
            var download = await new BlobClient(location, credential).DownloadContentAsync(cancellationToken);
            return download.Value.Content.ToString();
        }
        catch (RequestFailedException missing) when (missing.Status == 404)
        {
            return null;
        }
    }
}

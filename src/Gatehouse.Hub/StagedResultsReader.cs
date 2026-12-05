using System.Net;
using Gatehouse.Core;
using Microsoft.Azure.Cosmos;
using Microsoft.Extensions.Logging;

namespace Gatehouse.Hub;

/// <summary>
/// Where the hub fetches a results file the results door keeps for it (essential outcomes 2A
/// and 6C; 12 Nov 2026; docs/evidence-and-measures-design.md, section 4.10). The event of a
/// delivery names the file and never carries it, and this is the other half: the hub reads
/// the document of the delivery from the container of deliveries. It only reads. The door
/// puts the document, and the time to live of the container takes it away.
/// </summary>
public interface IStagedResultsReader
{
    /// <summary>The document with this id, or null when the store holds none.</summary>
    Task<StagedResults?> FindAsync(string id, CancellationToken cancellationToken);
}

/// <summary>
/// The container of deliveries, partition key /id, read by a point read.
///
/// The door wrote the document, and the hub is another client of the store. The account has
/// session consistency, and a client that did not write to a partition reads it as with
/// eventual consistency, from one replica (Microsoft Learn, Consistency levels in Azure Cosmos
/// DB, read 12 Nov 2026). So a document written a moment ago may not show at the first look.
/// The door keeps the file before it publishes the event, and the event takes its time through
/// the topic and the queue, so this is rare. When the store shows no document, the reader looks
/// again a few times before it says that there is none, and each look that found nothing is a
/// line in the log of the hub, with the id of the document and no content.
/// </summary>
public sealed class CosmosStagedResultsReader(
    Container container, ILogger<CosmosStagedResultsReader> logger, Func<TimeSpan, CancellationToken, Task>? pause = null) : IStagedResultsReader
{
    /// <summary>How often the reader looks before it says the store holds no such document.</summary>
    public const int Looks = 3;

    /// <summary>How long it waits between two looks.</summary>
    public static readonly TimeSpan Between = TimeSpan.FromSeconds(2);

    public Task<StagedResults?> FindAsync(string id, CancellationToken cancellationToken) =>
        LookAgainAsync(
            () => ReadAsync(id, cancellationToken), Looks, Between, pause ?? Task.Delay, cancellationToken,
            number => logger.LogWarning("The store of the results door showed no document {Id} at look {Look} of {Looks}.", id, number, Looks));

    /// <summary>Looks up to <paramref name="looks"/> times, with a pause in between, and stops
    /// at the first look that finds something. Each look that found nothing is told to
    /// <paramref name="nothing"/> with its number. A fault of the store is not a look that found
    /// nothing: it is thrown at once.</summary>
    public static async Task<StagedResults?> LookAgainAsync(
        Func<Task<StagedResults?>> look, int looks, TimeSpan between, Func<TimeSpan, CancellationToken, Task> pause,
        CancellationToken cancellationToken, Action<int>? nothing = null)
    {
        for (var number = 1; ; number++)
        {
            var found = await look();
            if (found is not null)
            {
                return found;
            }

            nothing?.Invoke(number);
            if (number >= looks)
            {
                return null;
            }

            await pause(between, cancellationToken);
        }
    }

    private async Task<StagedResults?> ReadAsync(string id, CancellationToken cancellationToken)
    {
        try
        {
            var response = await container.ReadItemAsync<StagedResults>(id, new PartitionKey(id), cancellationToken: cancellationToken);
            return response.Resource;
        }
        catch (CosmosException exception) when (exception.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }
    }
}

using System.Net;
using Microsoft.Azure.Cosmos;

namespace Gatehouse.Hub;

/// <summary>The timeline writes. Create is idempotent: the event id is the document id.</summary>
public interface ITraceabilityStore
{
    Task<CreateOutcome> TryCreateAsync(TimelineDoc doc, CancellationToken cancellationToken);
}

/// <summary>
/// Cosmos implementation, the same create with "if not exists" pattern as CosmosRunStore:
/// a redelivered event conflicts instead of writing a second timeline entry.
/// </summary>
public sealed class CosmosTraceabilityStore(Container container) : ITraceabilityStore
{
    public async Task<CreateOutcome> TryCreateAsync(TimelineDoc doc, CancellationToken cancellationToken)
    {
        try
        {
            await container.CreateItemAsync(
                doc,
                new PartitionKey(doc.requirementId),
                new ItemRequestOptions { EnableContentResponseOnWrite = false },
                cancellationToken);
            return CreateOutcome.Created;
        }
        catch (CosmosException exception) when (exception.StatusCode == HttpStatusCode.Conflict)
        {
            return CreateOutcome.AlreadyExists;
        }
    }
}

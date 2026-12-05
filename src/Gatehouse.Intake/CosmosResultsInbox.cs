using Gatehouse.Core;
using Microsoft.Azure.Cosmos;

namespace Gatehouse.Intake;

/// <summary>
/// The results door's side of the container of deliveries, partition key /id: one document
/// for one delivery of a results file, upserted so that the same delivery twice is the same
/// document. The container has a time to live, so a file the hub never took leaves on its own
/// (infra/06-cosmos.bicep; rules/data-rules.json, deliveryIds).
/// </summary>
public sealed class CosmosResultsInbox(Container container) : IResultsInbox
{
    public Task PutAsync(StagedResults file, CancellationToken cancellationToken) =>
        container.UpsertItemAsync(
            file,
            new PartitionKey(file.id),
            new ItemRequestOptions { EnableContentResponseOnWrite = false },
            cancellationToken);
}

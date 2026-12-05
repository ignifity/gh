using System.Net;
using Microsoft.Azure.Cosmos;

namespace Gatehouse.Intake;

/// <summary>
/// The deliveries container, partition key /id. A point read tells a new delivery from one seen
/// before; an upsert records it once its event is published (IntakeProcessor publishes first,
/// 9 Nov 2026). Redis is cut until after 22 December (plan of 1 November); this is the
/// replacement. The container has a TTL, so old delivery ids expire on their own.
/// </summary>
public sealed class CosmosDeliveryStore(Container container) : IDeliveryStore
{
    public async Task<DeliveryRecord?> FindAsync(string deliveryId, CancellationToken cancellationToken)
    {
        try
        {
            var response = await container.ReadItemAsync<DeliveryRecord>(
                deliveryId, new PartitionKey(deliveryId), cancellationToken: cancellationToken);
            return response.Resource;
        }
        catch (CosmosException exception) when (exception.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }
    }

    public Task RecordAsync(DeliveryRecord record, CancellationToken cancellationToken) =>
        container.UpsertItemAsync(
            record,
            new PartitionKey(record.id),
            new ItemRequestOptions { EnableContentResponseOnWrite = false },
            cancellationToken);
}

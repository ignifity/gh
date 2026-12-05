using Azure.Messaging;
using Azure.Messaging.EventGrid;

namespace Gatehouse.Intake;

/// <summary>
/// Sends one CloudEvent to the gatehouse-events topic as the managed identity.
/// The envelope the SDK writes matches OutboundEvent.ToEnvelopeJson, which the tests
/// prove against the Core parser.
/// </summary>
public sealed class EventGridEventPublisher(EventGridPublisherClient client) : IEventPublisher
{
    public async Task PublishAsync(OutboundEvent outboundEvent, CancellationToken cancellationToken)
    {
        var cloudEvent = new CloudEvent(outboundEvent.Source, outboundEvent.Type, outboundEvent.Data)
        {
            Id = outboundEvent.Id,
            Subject = outboundEvent.Subject,
            Time = DateTimeOffset.UtcNow,
        };

        await client.SendEventAsync(cloudEvent, cancellationToken);
    }
}

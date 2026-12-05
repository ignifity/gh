namespace Gatehouse.Intake;

/// <summary>
/// What the Intake keeps per service hook delivery: the id, when it was recorded, and what it
/// was published as, so a repeat can be told from a delivery that now means something else.
/// Records written before 9 Nov 2026 carry only id and seenAt.
/// </summary>
public sealed record DeliveryRecord(
    string id,
    DateTimeOffset seenAt,
    string? eventType = null,
    long? workItemId = null,
    int? revision = null,
    string? publishedId = null)
{
    /// <summary>True when this delivery was already published as the same event: a repeat. A
    /// record from before the content was kept cannot be compared and counts as a repeat, as it
    /// did when it was written.</summary>
    public bool Matches(OutboundEvent outbound) =>
        eventType is null
        || (eventType == outbound.Type && workItemId == outbound.Data.WorkItemId && revision == outbound.Data.Revision);
}

/// <summary>Remembers service hook deliveries.</summary>
public interface IDeliveryStore
{
    /// <summary>The record of this delivery id, or null when the id is new.</summary>
    Task<DeliveryRecord?> FindAsync(string deliveryId, CancellationToken cancellationToken);

    /// <summary>Creates or replaces the record of a delivery, once its event is published.</summary>
    Task RecordAsync(DeliveryRecord record, CancellationToken cancellationToken);
}

/// <summary>Publishes one event to the Event Grid topic.</summary>
public interface IEventPublisher
{
    Task PublishAsync(OutboundEvent outboundEvent, CancellationToken cancellationToken);
}

public enum IntakeOutcome
{
    /// <summary>The body could not be read; the caller should answer 400 with the reason.</summary>
    Refused,

    /// <summary>A work item update with no System.State change: nothing to act on or to audit.</summary>
    NotWork,

    /// <summary>This delivery was published before as the same event; nothing was published again.</summary>
    Duplicate,

    /// <summary>One event went to the topic.</summary>
    Published,

    /// <summary>A delivery id seen before now means a different event (the trigger rules changed
    /// between Azure DevOps' retries, or an operator replayed an id): it was published under a
    /// new event id, and the Function logs it as a warning.</summary>
    PublishedAgain,
}

public sealed record IntakeResult(IntakeOutcome Outcome, string Detail, OutboundEvent? Event = null);

/// <summary>
/// The whole job of the Intake Function: read the delivery, apply the trigger rules,
/// drop repeats, publish one event. A creation or state change that matches a rule
/// publishes that rule's work event; one that matches no rule still publishes an audit
/// only event (WorkItemCreated or StateChanged), because the timeline must hold every step
/// of a governed item's life, including the moves Gatehouse makes itself. Only an update
/// with no state change is dropped. It never calls a model and never writes to Azure
/// DevOps. The header check happens before this, in the Function.
/// </summary>
public sealed class IntakeProcessor(TriggerRuleSet rules, IDeliveryStore deliveries, IEventPublisher publisher)
{
    public async Task<IntakeResult> ProcessAsync(string? body, CancellationToken cancellationToken)
    {
        var parsed = ServiceHookParser.Parse(body);
        if (!parsed.Ok)
        {
            return new IntakeResult(IntakeOutcome.Refused, parsed.Error!);
        }

        var notification = parsed.Notification!;
        if (notification.NewState is null)
        {
            return new IntakeResult(IntakeOutcome.NotWork, "No state change.");
        }

        var rule = rules.Match(notification.WorkItemType, notification.NewState, notification.OldState);
        var outbound = rule is null
            ? OutboundEvent.Information(notification)
            : OutboundEvent.From(notification, rule);

        // Publish first, record second (findings list F2, 9 Nov 2026). Until then the delivery
        // was recorded first, so a publish that failed left it recorded, Azure DevOps' retry was
        // dropped as a duplicate and the event never reached the queues. Now a failure anywhere
        // before the record means the retry publishes again; a second copy is harmless, because
        // every consumer is idempotent on the event id (run id, timeline document, evidence name).
        var seen = await deliveries.FindAsync(notification.DeliveryId, cancellationToken);
        if (seen is not null && seen.Matches(outbound))
        {
            return new IntakeResult(IntakeOutcome.Duplicate, $"Delivery {notification.DeliveryId} was seen before.");
        }

        // A known id that now means a different event is a new event, so it gets a new id:
        // consumers may treat the same source and id as a duplicate (CloudEvents 1.0), and the
        // timeline would keep only the first.
        if (seen is not null)
        {
            outbound = outbound with { Id = $"{notification.DeliveryId}:{outbound.Type}:{notification.Revision}" };
        }

        await publisher.PublishAsync(outbound, cancellationToken);
        await deliveries.RecordAsync(
            new DeliveryRecord(
                notification.DeliveryId,
                DateTimeOffset.UtcNow,
                outbound.Type,
                notification.WorkItemId,
                notification.Revision,
                outbound.Id),
            cancellationToken);

        var what = $"{outbound.Type} for work item {notification.WorkItemId} revision {notification.Revision}";
        if (seen is not null)
        {
            return new IntakeResult(
                IntakeOutcome.PublishedAgain,
                $"Delivery {notification.DeliveryId} was seen before as {seen.eventType} revision {seen.revision}; " +
                $"published {what} as event {outbound.Id}.",
                outbound);
        }

        return new IntakeResult(IntakeOutcome.Published, what + (rule is null ? " (audit only)." : "."), outbound);
    }
}

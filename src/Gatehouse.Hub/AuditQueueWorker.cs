using Azure.Messaging.ServiceBus;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Gatehouse.Hub;

/// <summary>
/// Consumes gatehouse-audit. No sessions (the queue has none): order per work item is not
/// needed because every document carries the event's own time, and creates are idempotent
/// by event id, so redelivery and concurrency are both safe. One concurrent call keeps the
/// worker boring. A refused body is dead lettered with its reason instead of poison
/// looping. Logs are content free: outcomes, ids and sizes.
/// </summary>
public sealed class AuditQueueWorker(
    ServiceBusClient client,
    AuditProcessor processor,
    HubAudit audit,
    ILogger<AuditQueueWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await using var queue = client.CreateProcessor(
            HubSettings.AuditQueue,
            new ServiceBusProcessorOptions
            {
                MaxConcurrentCalls = 1,
                AutoCompleteMessages = false,
            });

        queue.ProcessMessageAsync += async args =>
        {
            var body = args.Message.Body.ToString();
            var result = await processor.HandleAsync(body, args.CancellationToken);

            logger.LogInformation(
                "Audit message {Outcome}: {Detail} (delivery {DeliveryCount}, {Bytes} bytes)",
                result.Outcome, result.Detail, args.Message.DeliveryCount, body.Length);

            if (result.Outcome == AuditOutcome.Refused)
            {
                // An event the timeline cannot read still leaves a mark on the timeline.
                await audit.EventRefusedAsync(
                    HubSettings.AuditQueue, body, args.Message.MessageId, result.Detail, args.CancellationToken);
                await args.DeadLetterMessageAsync(args.Message, "Refused", result.Detail, args.CancellationToken);
            }
            else
            {
                await args.CompleteMessageAsync(args.Message, args.CancellationToken);
            }
        };

        queue.ProcessErrorAsync += args =>
        {
            logger.LogError(
                "Audit queue error from {Source}: {ExceptionType} {Message}",
                args.ErrorSource, args.Exception.GetType().Name, args.Exception.Message);
            return Task.CompletedTask;
        };

        await queue.StartProcessingAsync(stoppingToken);
        try
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, stoppingToken);
        }
        catch (OperationCanceledException)
        {
            // Shutting down.
        }

        await queue.StopProcessingAsync(CancellationToken.None);
    }
}

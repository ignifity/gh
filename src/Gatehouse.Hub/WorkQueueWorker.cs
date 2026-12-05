using Azure.Messaging.ServiceBus;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Gatehouse.Hub;

/// <summary>
/// Consumes gatehouse-work. Sessions are on and the session id is the work item id, so one
/// run per work item is processed at a time; one concurrent session keeps the skeleton
/// simple (the concurrency setting is slice 2 work). A refused body is dead lettered with
/// its reason instead of poison looping. Logs are content free: outcomes, ids and sizes.
/// A message that throws is abandoned and delivered again. Its last delivery ends its run as
/// Failed, with the reason, before Service Bus sets the message aside (18 Nov 2026).
/// </summary>
public sealed class WorkQueueWorker(
    ServiceBusClient client,
    HubProcessor processor,
    HubAudit audit,
    ILogger<WorkQueueWorker> logger) : BackgroundService
{
    /// <summary>How long the hub may take to end the run of a failed last delivery. It is a time
    /// of its own: a delivery that was cut because the hub is being stopped has none left, and
    /// its run must still be ended. A container that is stopped is given 30 seconds (Microsoft
    /// Learn, Application lifecycle management in Azure Container Apps, read 18 Nov 2026).</summary>
    private static readonly TimeSpan TimeToEndARun = TimeSpan.FromSeconds(20);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await using var sessions = client.CreateSessionProcessor(
            HubSettings.WorkQueue,
            new ServiceBusSessionProcessorOptions
            {
                MaxConcurrentSessions = 1,
                MaxConcurrentCallsPerSession = 1,
                AutoCompleteMessages = false,
                // Release an empty session fast. The default holds it about a minute, which made
                // three waiting work items drain at one per minute on the first deploy (3 Nov).
                SessionIdleTimeout = TimeSpan.FromSeconds(5),
                // An assessment holds the message for minutes (a five framework card is 136
                // judge calls); the lock is renewed while the phase runs (architecture, section 3).
                MaxAutoLockRenewalDuration = TimeSpan.FromMinutes(30),
            });

        sessions.ProcessMessageAsync += async args =>
        {
            var body = args.Message.Body.ToString();
            HubResult result;
            try
            {
                result = await processor.HandleAsync(body, args.Message.DeliveryCount, args.CancellationToken);
            }
            catch (Exception exception)
            {
                // A failed assessment (model, Postgres, Azure DevOps) abandons the message:
                // a transient fault retries and resumes (findings are idempotent by id), and
                // a persistent one dead letters loudly after the delivery count runs out.
                logger.LogError(
                    "Work message failed and is abandoned: {ExceptionType} {Message} (session {SessionId}, delivery {DeliveryCount})",
                    exception.GetType().Name, exception.Message, args.Message.SessionId, args.Message.DeliveryCount);

                // The failure goes on the timeline before the abandon, with its reason and what
                // happens next. If the timeline write itself fails, the log line above still
                // holds the story and the abandon still happens, so a retry is never lost.
                try
                {
                    await audit.RunFailedAsync(
                        body, args.Message.MessageId, args.Message.DeliveryCount,
                        HubSettings.WorkQueueMaxDeliveryCount, exception, args.CancellationToken);
                }
                catch (Exception auditException)
                {
                    logger.LogError(
                        "Could not record the failure on the timeline: {ExceptionType} {Message}",
                        auditException.GetType().Name, auditException.Message);
                }

                // The processor is told of the failure. Before the last delivery it does nothing:
                // the message is tried again. The last delivery is the last try, because Service
                // Bus sets the message aside after it. So the processor then ends the run as
                // Failed, with the reason on its record and on the timeline, and says so on its
                // card: on 16 Nov 2026 fourteen runs whose judge was gone stayed as Drafting, and
                // a card in that state would wait with no word on it. Like the timeline write
                // above, this never stops the abandon: when it fails itself, the log holds it.
                try
                {
                    using var patience = new CancellationTokenSource(TimeToEndARun);
                    var ended = await processor.FailedAsync(body, args.Message.DeliveryCount, exception, patience.Token);
                    logger.LogInformation(
                        "After the failed delivery {Outcome}: {Detail} (session {SessionId}, delivery {DeliveryCount})",
                        ended.Outcome, ended.Detail, args.Message.SessionId, args.Message.DeliveryCount);
                }
                catch (Exception endException)
                {
                    logger.LogError(
                        "Could not end the run of the failed delivery: {ExceptionType} {Message}",
                        endException.GetType().Name, endException.Message);
                }

                await args.AbandonMessageAsync(args.Message, cancellationToken: args.CancellationToken);
                return;
            }

            logger.LogInformation(
                "Work message {Outcome}: {Detail} (session {SessionId}, delivery {DeliveryCount}, {Bytes} bytes)",
                result.Outcome, result.Detail, args.Message.SessionId, args.Message.DeliveryCount, body.Length);

            if (result.Outcome == HubOutcome.Refused)
            {
                await audit.EventRefusedAsync(
                    HubSettings.WorkQueue, body, args.Message.MessageId, result.Detail, args.CancellationToken);
                await args.DeadLetterMessageAsync(args.Message, "Refused", result.Detail, args.CancellationToken);
            }
            else
            {
                await args.CompleteMessageAsync(args.Message, args.CancellationToken);
            }
        };

        sessions.ProcessErrorAsync += args =>
        {
            logger.LogError(
                "Work queue error from {Source}: {ExceptionType} {Message}",
                args.ErrorSource, args.Exception.GetType().Name, args.Exception.Message);
            return Task.CompletedTask;
        };

        await sessions.StartProcessingAsync(stoppingToken);
        try
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, stoppingToken);
        }
        catch (OperationCanceledException)
        {
            // Shutting down.
        }

        await sessions.StopProcessingAsync(CancellationToken.None);
    }
}

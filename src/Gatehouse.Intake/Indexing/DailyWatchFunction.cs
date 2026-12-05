using Azure.Core;
using Gatehouse.Core;
using Gatehouse.Standards;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Gatehouse.Intake.Indexing;

/// <summary>
/// The timer of the daily check (DailyWatch has what it does and what it never does). The host
/// of the Functions starts it at its time: no door, no key, no caller. One instance runs it,
/// and a run that fails is not tried again before the next day (Microsoft Learn, Timer trigger
/// for Azure Functions, read 13 November 2026). So a failure is put on the record where it can
/// be: a watch that could not be done still asks for the check, and the record says why.
/// </summary>
public sealed class DailyWatchFunction(
    TokenCredential credential, IConfiguration configuration, IEventPublisher publisher, ILogger<DailyWatchFunction> logger)
{
    [Function("DailyWatch")]
    public async Task RunAsync([TimerTrigger(DailyWatch.Schedule)] TimerInfo timer, CancellationToken cancellationToken)
    {
        var day = DateOnly.FromDateTime(DateTime.UtcNow);
        if (timer.IsPastDue)
        {
            logger.LogWarning("The daily check of {Day} starts after its time: the host says the timer is past due.", day);
        }

        PagesWatch watch;
        try
        {
            var (settings, missing) = IndexerRun.ReadSettings();
            if (missing.Count > 0)
            {
                throw new InvalidOperationException($"Missing app setting(s): {string.Join(", ", missing)}");
            }

            watch = PagesWatcher.Of(await IndexerRun.RunAsync(credential, settings, publish: false, cancellationToken));
        }
        catch (Exception failure) when (failure is not OperationCanceledException)
        {
            // The watch is half of the check. The other half, the register against the pin, is
            // still asked for, and the record says that the pages were not held and why. The
            // whole failure goes to the log of the app. The record gets words that are ours:
            // the text of a failure of a library can hold a name, an id or an address.
            logger.LogError(failure, "The daily check of {Day} could not hold the official pages against what is published.", day);
            watch = PagesWatch.Failed(failure is PostgresException database
                ? IndexerFailures.Database(database.SqlState, database.MessageText)
                : IndexerFailures.Of(failure));
        }

        logger.LogInformation("Daily check of {Day}. {Said}", day, DailyWatch.Said(watch));

        var (ask, problem) = DailyWatch.AskOf(configuration[DailyWatch.PinKey], day, watch);
        if (ask is null)
        {
            logger.LogError("Daily check of {Day}. {Problem}", day, problem);
            throw new InvalidOperationException(problem);
        }

        await publisher.PublishAsync(OutboundEvent.ForReassessment(ask, DailyWatch.Source), cancellationToken);
        logger.LogInformation(
            "Daily check of {Day}: asked the hub for a preview of the register against {Snapshot}. Its record is {RunId} ({Label}).",
            day, ask.SnapshotId, ReassessmentAsks.RunId(ask), ask.Label);
    }
}

using System.Globalization;
using System.Text.Json;
using Gatehouse.Core;

namespace Gatehouse.Intake;

/// <summary>
/// The check the Intake starts by itself once a day, by a timer of the Functions host
/// (essential outcome 1, the word continuous; docs/spoke-design.md, decision 47; 13 Nov 2026).
/// The schedule of the pipeline started its daily checks about seven hours after their time on
/// 12 and 13 November: GitHub says a scheduled run can be delayed. A timer inside Azure does
/// not wait for another company's queue.
///
/// The timer does two things and asks for a third. It holds the official pages against what
/// is published, with a dry run of the indexer. It puts what it saw, names and counts, on a
/// request for a preview of the register against the snapshot the hub is pinned to. The hub
/// does that preview and keeps both on one record. So one record a day says, with its own
/// time, whether a page changed at its source and whether an approved system must be
/// assessed again.
///
/// What it never does: publish a snapshot, send a card back, or move a pin. Each of those is
/// asked for by a person, by pull request. The timer looks and leaves a record.
/// </summary>
public static class DailyWatch
{
    /// <summary>Every day at 09:30:00 UTC. Six fields, the first is seconds. The time is UTC: a
    /// Function app on the Flex Consumption plan takes no time zone (Microsoft Learn, Timer
    /// trigger for Azure Functions, read 13 November 2026). In Ottawa that is 04:30 in winter
    /// and 05:30 in summer, before a working day begins.</summary>
    public const string Schedule = "0 30 9 * * *";

    /// <summary>The key of App Configuration that names the snapshot the hub assesses against.
    /// The Intake loads it at its start with every key of Gatehouse (Program.cs).</summary>
    public const string PinKey = "Gatehouse:Assessment:SnapshotId";

    /// <summary>Who asked, as the record and the timeline show it. The door of a check takes this
    /// name from no caller (ReassessmentAsks.Parse), so a record that holds it was asked for here.</summary>
    public const string RequestedBy = "the timer of the Intake";

    /// <summary>The CloudEvents source of the event of the timer. A request of a caller names the
    /// door it came through. This one came through no door, and the timeline shows where from.</summary>
    public const string Source = "/gatehouse/intake/timer";

    /// <summary>How every label of the timer begins. The door of a check takes no label that
    /// begins so: nobody with a key of that door can make the record of a day before the timer does.</summary>
    public const string LabelPrefix = "timer/";

    /// <summary>The label of the check of one day. With the snapshot and the mode it makes the id
    /// of the record, so the check of a day is one record, and anybody can work out its id.</summary>
    public static string LabelOf(DateOnly day) => LabelPrefix + day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>
    /// The watch as the hub will read it. The hub refuses an event whose watch is half said, and
    /// an event that is refused leaves the day without a record. So the timer reads its own
    /// watch the way the hub does before it sends it. A watch the hub would refuse becomes a
    /// watch that was not done, with the reason: the check is still asked for, and the record
    /// says what went wrong. It is never silent.
    /// </summary>
    public static PagesWatch Sayable(PagesWatch watch)
    {
        ArgumentNullException.ThrowIfNull(watch);
        using var said = JsonSerializer.SerializeToDocument(WatchData.Of(watch));
        return PagesWatch.TryRead(said.RootElement, out _, out var problem)
            ? watch
            : PagesWatch.Failed($"The timer held the pages, and what it saw could not be put on a request. {problem}");
    }

    /// <summary>The request of one day: a preview of the register against the pin, with what
    /// the timer saw of the pages, as the hub will read it (Sayable). A pin that names no
    /// snapshot gives no request and the reason.</summary>
    public static (ReassessmentAsk? Ask, string? Problem) AskOf(string? pin, DateOnly day, PagesWatch watch)
    {
        ArgumentNullException.ThrowIfNull(watch);
        var snapshot = pin?.Trim();
        if (!PagesWatch.IsSnapshotId(snapshot))
        {
            return (null,
                $"The setting {PinKey} names no published snapshot, so the timer has nothing to hold the register against. " +
                "No check was asked for. The key is set in App Configuration (infra/05-appconfig.bicep), and the Intake reads it when it starts.");
        }

        return (new ReassessmentAsk(snapshot!, ReassessmentModes.Preview, LabelOf(day), RequestedBy, Sayable(watch)), null);
    }

    /// <summary>What the timer saw, as one line for the log of the app: names and counts.</summary>
    public static string Said(PagesWatch watch)
    {
        ArgumentNullException.ThrowIfNull(watch);
        if (watch.NotDone is not null)
        {
            return $"The official pages could not be held against what is published: {watch.NotDone}";
        }

        if (watch.AsPublished)
        {
            return $"The official pages give what is published: {watch.Chunks} chunks, snapshot {watch.PredictedSnapshotId}.";
        }

        var differs = string.Join("; ", watch.Documents.Select(document =>
            $"{document.Name}: {document.New} to add, {document.Retire} to retire, {document.Changed} of them changed"));
        return $"The official pages no longer give what is published. {differs}. A publish would make {watch.PredictedSnapshotId}. Nothing was published.";
    }
}

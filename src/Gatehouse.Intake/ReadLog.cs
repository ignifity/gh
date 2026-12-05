namespace Gatehouse.Intake;

/// <summary>
/// The log of who read what (essential outcome 3: access to governance information is
/// monitored; 11 Nov 2026). Every answer of a read door that gave a run record or its evidence
/// file is told to the timeline of the work item first, as one RecordRead event: which run,
/// which door, whether it was the evidence file, when, and the note the caller gave of itself.
/// The timeline is the store the hub can only add to, so a read cannot be taken off it.
///
/// A read that cannot be told is not answered: the door answers 503 and the caller asks again.
/// What was not read is not logged: a refusal, a run that is not there.
///
/// One entry stands for the reads of one run by one caller through one door in one hour. A
/// script that waits for a run reads its record every few seconds, and a line for each look
/// would bury the others. So the id of the event is made of the work item, the run, the door,
/// whether it was the evidence file, the caller and the hour, in UTC: the first read of the
/// hour makes the entry, and the timeline drops the ones that follow as the same event. Each
/// single read is still a line in the log of the Function app.
///
/// Who read is a note, not a proven identity, at a door that takes a key alone: the caller
/// says who it is in the header X-Gatehouse-Caller, and the entry shows it as written. At a
/// door that asks for a sign in with Microsoft Entra ID, the entry also holds who signed in,
/// as "principal" and twelve signs (DoorSignIn), and the note stays beside it.
/// </summary>
public static class ReadLog
{
    /// <summary>The CloudEvents source of a read: the doors it came through.</summary>
    public const string Source = "/gatehouse/intake/reads";

    /// <summary>The header in which a caller says who or what it is.</summary>
    public const string CallerHeader = "X-Gatehouse-Caller";

    public const int MaxCallerChars = 120;

    /// <summary>The note a caller gave of itself, or null when it gave none that can be kept:
    /// 1 to 120 characters, no control character.</summary>
    public static string? Caller(string? header)
    {
        var text = header?.Trim();
        return text is { Length: > 0 and <= MaxCallerChars } && !text.Any(char.IsControl) ? text : null;
    }

    /// <summary>
    /// What the door answers. An answer that gave no record is passed on as it is. An answer
    /// that gave one is passed on only once its read is published; when the publish fails, the
    /// door answers 503 with no part of the record.
    /// </summary>
    public static async Task<RunAnswer> AnswerAsync(
        RunAnswer answer, long workItemId, string door, bool evidence, string? callerHeader,
        IEventPublisher publisher, Func<DateTimeOffset> now, CancellationToken cancellationToken, string? signedIn = null)
    {
        if (answer.Status != 200 || answer.RunId is null)
        {
            return answer;
        }

        try
        {
            await publisher.PublishAsync(
                OutboundEvent.ForRead(workItemId, answer.RunId, door, evidence, Caller(callerHeader), now(), signedIn), cancellationToken);
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            return new RunAnswer(503, "The read could not be put on the timeline, so it is not answered. Ask again.");
        }

        return answer;
    }
}

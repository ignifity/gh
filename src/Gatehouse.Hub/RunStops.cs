using Gatehouse.Core;

namespace Gatehouse.Hub;

/// <summary>
/// A run of a card that stops short of a reviewer's decision says why on its own record
/// (finding F21, 12 Nov 2026). Until then the reason was on the card and on the timeline, and a
/// system that read the record through a door found a state and nothing more: on 12 November a
/// read expected an assessment, found a run that waited for a person, and could not say why.
/// The state and the reason are one write, so a record never says that a run stopped without
/// saying why, and never gives a reason for a run that is still judging. A run that did not
/// end, because its work message failed on its last delivery, is stopped the same way, as
/// Failed (FailureDesk, 18 Nov 2026).
/// </summary>
public static class RunStops
{
    /// <summary>
    /// Moves the run from one state to another and writes the reason beside it, in one write.
    /// Only when the run is in the state the caller found it in, and when the state machine
    /// allows the move: a second delivery finds the run moved already and changes nothing, so
    /// the first reason stands.
    /// </summary>
    public static Task<UpdateOutcome> StopAsync(
        this IRunStore runs, RunRecord run, RunState from, RunState to, string why, CancellationToken cancellationToken) =>
        runs.TryUpdateAsync(
            run.id, run.workItemId,
            record => record.state == from.ToString() && RunStateMachine.CanMove(from, to)
                ? record with { state = to.ToString(), stopped = Sentence(why) }
                : null,
            cancellationToken);

    /// <summary>How many characters of a reason a record keeps. A reason can quote a field of
    /// the card, which is as long as a person made it.</summary>
    public const int LongestReason = 2000;

    /// <summary>What stands at the end of a reason that was cut.</summary>
    public const string CutNote = " (cut here: the timeline of the work item holds all of it)";

    /// <summary>The reason as a sentence of its own: a capital letter at its start and a full
    /// stop at its end. The timeline holds the same words inside a longer line, and holds them
    /// whole when the record cuts them.</summary>
    public static string Sentence(string why)
    {
        var text = why.Trim();
        if (text.Length == 0)
        {
            return text;
        }

        text = char.ToUpperInvariant(text[0]) + text[1..];
        text = text[^1] is '.' or '!' or '?' ? text : text + ".";
        return text.Length <= LongestReason ? text : text[..LongestReason] + CutNote;
    }
}

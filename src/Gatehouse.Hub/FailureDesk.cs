using System.ClientModel;
using Gatehouse.Core;

namespace Gatehouse.Hub;

/// <summary>
/// What becomes of a run when its work message failed on its last delivery (18 Nov 2026).
///
/// A work message that throws is abandoned, and Service Bus delivers it again, at most
/// HubSettings.WorkQueueMaxDeliveryCount times in all. After the last delivery it sets the
/// message aside, and nothing delivers it again. Until now the run then stayed as it was. On
/// 16 November 2026 the deployment of a judge was deleted, and fourteen runs that were asked of
/// it stayed as Drafting on their records. The hub went on with the next message, as designed.
/// But a record that says Drafting says that the hub is at work on the run, and the card of
/// such a run would wait with no word on it.
///
/// So the last delivery ends the run as Failed. The state and the reason are one write. On a
/// run of a card the reason is the part named stopped. On an evaluation run it is in the part
/// of the evaluation, where such a run always said why it stopped. The timeline says the same.
/// Then the card of a run of a card gets one comment, which the hub writes as itself: the
/// assessment stopped, and a move of the card to New and then to Drafting starts a new one.
/// That is what the trigger rules do: a card is sent for an assessment when it comes into
/// Drafting, and a new sending is a new revision of the card, so it is a new run. An
/// evaluation run touches no card, here as everywhere.
///
/// The hub does not move the card, and it reads nothing of it. The reason is made from the
/// number of the deliveries and from the kind of the error, never from the text of the error:
/// a service wrote that text, and it can repeat what it was sent. So no word of the
/// registration, of a file or of a reviewer can reach the record or the comment. The text of
/// the error stays where it was: in the log of the hub, and its first words in the entry of
/// each failed delivery on the timeline.
///
/// Only a run that is still being assessed is ended: one in Preparing or in Drafting. A run
/// that waits for a person, that is in front of a reviewer or that ended is left as it is,
/// because there the failure came after the work of the run was done. The same failure told
/// twice ends the run once, and only the call that ended it writes on the card, so the card
/// gets one comment.
/// </summary>
public sealed class FailureDesk(IRunStore runs, IWorkItemGate gate, HubAudit audit)
{
    /// <summary>
    /// What happened at the last try, in words that hold no text of the error. An error of the
    /// client library of the judge is a call to the model that judges, with the HTTP status the
    /// model's service answered, or without one when no answer came: the judge is the only
    /// client of the hub from that library, and a test holds that. Every other error is named
    /// by its kind, which is a name in the code, with the HTTP status when the error carries
    /// one.
    /// </summary>
    public static string AtTheLastTry(Exception failure) => failure switch
    {
        ClientResultException { Status: > 0 } refused => $"a call to the model that judges failed with HTTP {refused.Status}",
        ClientResultException => "a call to the model that judges got no answer",
        HttpRequestException { StatusCode: { } status } => $"the hub met an error of the kind {failure.GetType().Name} (HTTP {(int)status})",
        _ => $"the hub met an error of the kind {failure.GetType().Name}",
    };

    /// <summary>
    /// Ends the run as Failed when it is still being assessed, says so on the timeline, and
    /// writes the comment on the card of a run of a card. <paramref name="tries"/> is how many
    /// times the message was delivered. The record first, then the timeline, then the card: a
    /// card that cannot be written leaves a record and a timeline that are true, and this call
    /// then throws, for the worker to log.
    /// </summary>
    public async Task<HubResult> EndAsync(string runId, long workItemId, int tries, Exception failure, CancellationToken cancellationToken)
    {
        var run = await runs.GetAsync(runId, workItemId, cancellationToken);
        if (run is null)
        {
            return new HubResult(
                HubOutcome.Acknowledged,
                $"The last delivery failed, and no record of run {runId} exists: the failure came before the run was made. Nothing was ended.",
                runId);
        }

        if (!Enum.TryParse<RunState>(run.state, out var from) || from is not (RunState.Preparing or RunState.Drafting))
        {
            return new HubResult(
                HubOutcome.Acknowledged,
                $"The last delivery failed, and run {run.id} is {run.state}: it is not being assessed any more, so it was left as it is.",
                run.id);
        }

        var atTheLastTry = AtTheLastTry(failure);
        var isEvaluation = run.evaluation is not null;
        var why = $"{(isEvaluation ? "the run" : "the assessment")} did not end in its {tries} tries, and at the last try {atTheLastTry}.";

        // The state and the reason are one write, so a record never says Failed without saying
        // why. Only a run that is still where it was found is ended, and only by a move the
        // state machine allows. An evaluation run that already says why it could not be judged
        // keeps that reason: it is the earlier one.
        var ended = isEvaluation
            ? await runs.TryUpdateAsync(
                run.id, run.workItemId,
                record => record.state == from.ToString() && RunStateMachine.CanMove(from, RunState.Failed) && record.evaluation is { } evaluation
                    ? record with { state = RunState.Failed.ToString(), evaluation = evaluation with { stopped = evaluation.stopped ?? why } }
                    : null,
                cancellationToken)
            : await runs.StopAsync(run, from, RunState.Failed, why, cancellationToken);
        if (ended != UpdateOutcome.Updated)
        {
            return new HubResult(
                HubOutcome.Acknowledged,
                $"The last delivery failed, and run {run.id} was no longer {from} when the hub came to end it. It was left as it is.",
                run.id);
        }

        await audit.RunStateChangedAsync(
            run, from, RunState.Failed,
            isEvaluation
                ? $"an evaluation run ({run.evaluation!.label}) did not end in its {tries} tries, and at the last try {atTheLastTry}. The card was not touched."
                : why,
            cancellationToken);
        if (isEvaluation)
        {
            // Nobody is asked: an evaluation run never writes on a card.
            return new HubResult(
                HubOutcome.Failed,
                $"Evaluation run {run.id} ended as Failed after {tries} tries; work item {run.workItemId} was not touched.",
                run.id);
        }

        await gate.AddCommentAsync(
            run.workItemId, AssessmentSummary.DidNotEnd(run.id, tries, atTheLastTry, run.findingItems), cancellationToken);
        await audit.CardCommentedForFailureAsync(run, cancellationToken);
        return new HubResult(
            HubOutcome.Failed,
            $"Run {run.id} ended as Failed after {tries} tries; work item {run.workItemId} says so, and it was not moved.",
            run.id);
    }
}

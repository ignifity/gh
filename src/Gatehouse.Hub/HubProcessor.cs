using Gatehouse.Core;
using Gatehouse.Hub.Drafting;

namespace Gatehouse.Hub;

public enum HubOutcome
{
    /// <summary>The body is not a valid Gatehouse event; the caller dead letters it with the reason.</summary>
    Refused,

    /// <summary>A valid event the hub takes no action on yet (gates, reminders, failures), or a
    /// replay of a run that already left Drafting.</summary>
    Acknowledged,

    /// <summary>A run record was created in Preparing and stopped there (the requirement
    /// object; its spoke arrives in version 2).</summary>
    Started,

    /// <summary>The run for this work item, revision, phase and prompt version already exists
    /// and is not resumable.</summary>
    Duplicate,

    /// <summary>The assessment spoke ran: every requirement has a finding and the card awaits approval.</summary>
    Assessed,

    /// <summary>The run stopped before any model call and waits for a person: Prompt Shields
    /// flagged the input, or the card cannot be assessed as written (a frameworks name the
    /// indexer does not know). The run waits in DecisionRequired, the card says why and what to
    /// do, and the message completes: retrying a decision that is a person's helps no one.
    /// Also an evaluation run that cannot be judged (a prompt version or a snapshot the hub does
    /// not have, a flagged input): it ends as Failed with its reason and asks nobody.</summary>
    Blocked,

    /// <summary>A person's decision on an assessment was checked and recorded: an approval that
    /// counts, or a rejection.</summary>
    Decided,

    /// <summary>A card was moved to Approved and the approval does not count (the wrong order,
    /// nothing waiting, a registration that changed). The card was taken back and says why.</summary>
    DecisionVoid,

    /// <summary>A check of the register against a snapshot of the standards ended: every system
    /// was held against it, and the record names the ones to assess again with what changed.
    /// Also a preview of a deletion: it named the run records of one system and deleted none.</summary>
    Checked,

    /// <summary>The run records of one system were deleted, on a request that carried the
    /// fingerprint of the preview that named them (essential outcome 3A). A preview of a
    /// deletion ends as Checked: it looked and deleted nothing.</summary>
    Deleted,

    /// <summary>A results file that came through the results door is on the card of its system:
    /// attached now, or there already (essential outcomes 2A and 6C).</summary>
    Attached,

    /// <summary>An assessment ended and is not in front of a reviewer, because a person moved
    /// the card while it was assessed. Either the card was no longer in Drafting: the hub moves
    /// a card to Awaiting approval only from Drafting, so the card was left where it was. Or the
    /// card was sent for an assessment again: the later assessment is the one a reviewer decides
    /// on. The card says which, and the run ended as Superseded.</summary>
    NotShown,

    /// <summary>A work message failed on its last delivery, and the run it had started was
    /// still being assessed: the run ended as Failed, with the reason on its record and on the
    /// timeline, and the card of a run of a card says so (18 Nov 2026). The message is abandoned
    /// like every failed one, and Service Bus sets it aside.</summary>
    Failed,

    /// <summary>The spoke of the intake made a draft registration for an evaluation run: the
    /// answer of the model was checked by code and is kept with what code found. No card was touched.</summary>
    Drafted,
}

public sealed record HubResult(HubOutcome Outcome, string Detail, string? RunId = null);

/// <summary>
/// The hub's decision for one message from gatehouse-work. An assessment start event
/// (AssessmentRequested, ReassessmentRequired) creates the run record in Preparing and
/// hands it to the assessment spoke; a redelivery of a run still in Preparing or Drafting
/// resumes it (findings are idempotent by id), and a replay of a finished run adds nothing.
/// An assessment start event that carries an evaluation request starts an evaluation run: its
/// own prompt version, snapshot and label, its own run id, and no change to the card.
/// A RequirementRequested still only creates its record: that spoke is version 2 work.
/// A RequirementRequested that carries a draft evaluation is about no card of the board: it
/// asks for a draft registration from a source of the test set in the image, as an
/// evaluation run, and the spoke of the intake makes it (slice 3 of docs/intake/plan.md).
/// A GateApproved or a DraftRejected is a person's decision on an assessment: the decision
/// desk checks it and records it, or takes back an approval that does not count.
/// A ReassessmentRequired that carries a check of the register holds every approved system
/// against a snapshot of the standards: the reassessment desk does it.
/// A RecordsDeletionRequested names the run records of one system or deletes them: the
/// deletion desk does it, and no spoke takes part.
/// The run id is the idempotency key throughout.
/// When a message throws, the worker tells the processor (FailedAsync). On the last delivery
/// of an assessment start event the failure desk ends the run as Failed and says so on the
/// card, so no run stays as Drafting when nothing will try it again.
/// </summary>
public sealed class HubProcessor(
    IRunStore runs, HubOptions options, IAssessmentSpoke spoke, HubAudit audit, IWorkItemGate gate, AssessmentStoreFactory stores,
    MeasureCatalog? measureCatalog = null, IStagedResultsReader? stagedResults = null, JudgeSet? judges = null,
    IRegistrationDraftSpoke? drafts = null)
{
    private readonly DecisionDesk _decisions = new(runs, gate, audit, options, stores, measureCatalog);
    private readonly ReassessmentDesk _reassessments = new(runs, gate, stores, options, audit, measureCatalog);
    private readonly DeletionDesk _deletions = new(runs, options, audit);
    private readonly ResultsDesk _results = new(runs, gate, options, audit, stagedResults);
    private readonly FailureDesk _failures = new(runs, gate, audit);

    public Task<HubResult> HandleAsync(string body, CancellationToken cancellationToken) =>
        HandleAsync(body, 1, cancellationToken);

    /// <summary>deliveryCount is Service Bus's count for this message (1 on the first try); it
    /// keeps one timeline entry per resume when the same message is retried.</summary>
    public async Task<HubResult> HandleAsync(string body, int deliveryCount, CancellationToken cancellationToken)
    {
        var parsed = GatehouseEventParser.Parse(body);
        if (!parsed.Ok)
        {
            return new HubResult(HubOutcome.Refused, parsed.Error!);
        }

        var gatehouseEvent = parsed.Event!;

        // A check of the register is about no single card: it has no run of a card to start.
        if (gatehouseEvent.Reassessment is not null)
        {
            return await _reassessments.CheckAsync(gatehouseEvent, cancellationToken);
        }

        // A deletion of the run records of one system starts no run of a card: it names the
        // records, or deletes the ones a preview named.
        if (gatehouseEvent.Deletion is not null)
        {
            return await _deletions.HandleAsync(gatehouseEvent, cancellationToken);
        }

        // Results a system sent through the results door start no run of a card either: the
        // hub attaches the file to the card, and the next assessment finds it there.
        if (gatehouseEvent.Results is not null)
        {
            return await _results.HandleAsync(gatehouseEvent, cancellationToken);
        }

        // A draft registration asked for as an evaluation run: a source of the test set in
        // the image, and no card of the board. A RequirementRequested without this part goes
        // on below as before, and stops at its record.
        if (gatehouseEvent.DraftEvaluation is { } draftAsked)
        {
            return await DraftEvaluationAsync(gatehouseEvent, draftAsked, deliveryCount, cancellationToken);
        }

        var isAssessment = StartsAnAssessment(gatehouseEvent);

        // An evaluation run names its own prompt version and snapshot, whatever is live.
        var evaluation = isAssessment ? gatehouseEvent.Evaluation : null;
        var promptVersion = isAssessment
            ? evaluation?.PromptVersion ?? options.AssessmentPromptVersion
            : gatehouseEvent.Type == EventTypes.RequirementRequested
                ? options.RequirementsPromptVersion
                : null;

        // A person moved a card to Approved or Rejected: the decision is checked and recorded.
        if (gatehouseEvent.Type is EventTypes.GateApproved or EventTypes.DraftRejected)
        {
            return await _decisions.DecideAsync(gatehouseEvent, cancellationToken);
        }

        if (promptVersion is null)
        {
            return new HubResult(
                HubOutcome.Acknowledged,
                $"{gatehouseEvent.Type} for work item {gatehouseEvent.WorkItemId}; the hub acts on it with the spokes.");
        }

        if (gatehouseEvent.Phase is not int phase)
        {
            return new HubResult(
                HubOutcome.Refused,
                $"{gatehouseEvent.Type} carries no phase, so no run id can be computed.");
        }

        var runId = isAssessment
            ? AssessmentRunId(gatehouseEvent, phase)
            : RunIdentity.ComputeRunId(gatehouseEvent.WorkItemId, gatehouseEvent.Revision, phase, promptVersion);
        var now = DateTimeOffset.UtcNow;
        var record = new RunRecord(
            runId,
            gatehouseEvent.WorkItemId,
            gatehouseEvent.Revision,
            phase,
            promptVersion,
            RunState.Preparing.ToString(),
            gatehouseEvent.Id,
            gatehouseEvent.RequestedById is null && gatehouseEvent.RequestedByName is null
                ? null
                : new RequestedByDoc(gatehouseEvent.RequestedById, gatehouseEvent.RequestedByName),
            now,
            now,
            // The model of a record is the deployment that judges. An evaluation run that names a
            // judge is judged by that judge's deployment. A name the hub cannot use judges
            // nothing: the spoke ends such a run with the reason, and its record names no model.
            model: !isAssessment ? null
                : evaluation?.Judge is { } asked ? (judges ?? JudgeSet.None).DeploymentOf(asked)
                : options.AssessmentModel,
            snapshotId: isAssessment ? evaluation?.SnapshotId ?? options.AssessmentSnapshotId : null,
            evaluation: evaluation is null ? null : new EvaluationDoc(evaluation.Label, entry: evaluation.Entry, judge: evaluation.Judge),
            hubCommit: options.Commit);

        var created = await runs.TryCreateAsync(record, cancellationToken);
        if (created == CreateOutcome.Created)
        {
            await audit.RunStartedAsync(record, gatehouseEvent.Type, cancellationToken);
        }

        if (!isAssessment)
        {
            if (created == CreateOutcome.Created)
            {
                return new HubResult(HubOutcome.Started, $"Run {runId} for work item {gatehouseEvent.WorkItemId} revision {gatehouseEvent.Revision} phase {phase}.", runId);
            }

            var existingRequirement = await runs.GetAsync(runId, gatehouseEvent.WorkItemId, cancellationToken);
            if (existingRequirement is not null)
            {
                await audit.ReplayIgnoredAsync(existingRequirement, gatehouseEvent.Id, cancellationToken);
            }

            return new HubResult(HubOutcome.Duplicate, $"Run {runId} exists; the event is a redelivery or a replay.", runId);
        }

        if (created == CreateOutcome.Created)
        {
            return await spoke.AssessAsync(record, cancellationToken);
        }

        var existing = await runs.GetAsync(runId, gatehouseEvent.WorkItemId, cancellationToken);
        if (existing is null)
        {
            return new HubResult(HubOutcome.Refused, $"Run {runId} conflicted on create but cannot be read.");
        }

        if (existing.state == RunState.Preparing.ToString() || existing.state == RunState.Drafting.ToString())
        {
            // A redelivery of an unfinished run resumes it; findings already persisted are
            // skipped by their id, so nothing doubles (spoke-design decision 9).
            await audit.RunResumedAsync(existing, gatehouseEvent.Id, deliveryCount, cancellationToken);
            return await spoke.AssessAsync(existing, cancellationToken);
        }

        await audit.ReplayIgnoredAsync(existing, gatehouseEvent.Id, cancellationToken);
        return new HubResult(
            HubOutcome.Acknowledged,
            $"Run {runId} is {existing.state}; the replayed event adds nothing.",
            runId);
    }

    /// <summary>The id of the run a draft evaluation names. Worked out in one place, so that a
    /// failed last delivery ends the very run the first delivery started.</summary>
    private static string DraftRunId(DraftEvaluationRequest asked) =>
        RunIdentity.ComputeDraftEvaluationRunId(DraftEvaluationRequest.Gate, asked.PromptVersion, asked.Label, asked.Source);

    /// <summary>
    /// Starts, resumes or passes over the evaluation run of one draft registration. The
    /// record is that of an evaluation run about no work item: it names the source of the test
    /// set as its entry, and no snapshot of the standards. A second delivery of an unfinished
    /// run asks the spoke again, and a replay of a finished run adds nothing.
    /// </summary>
    private async Task<HubResult> DraftEvaluationAsync(
        GatehouseEvent gatehouseEvent, DraftEvaluationRequest asked, int deliveryCount, CancellationToken cancellationToken)
    {
        if (drafts is null)
        {
            return new HubResult(HubOutcome.Refused, "This hub has no spoke for the intake, so it cannot make the draft the event asks for.");
        }

        var runId = DraftRunId(asked);
        var now = DateTimeOffset.UtcNow;
        var record = new RunRecord(
            runId,
            gatehouseEvent.WorkItemId,
            gatehouseEvent.Revision,
            DraftEvaluationRequest.Gate,
            asked.PromptVersion,
            RunState.Preparing.ToString(),
            gatehouseEvent.Id,
            gatehouseEvent.RequestedById is null && gatehouseEvent.RequestedByName is null
                ? null
                : new RequestedByDoc(gatehouseEvent.RequestedById, gatehouseEvent.RequestedByName),
            now,
            now,
            // The model of the record is the deployment that drafts. A name the hub cannot use
            // drafts nothing: the spoke ends such a run with the reason.
            model: asked.Judge is { } named ? (judges ?? JudgeSet.None).DeploymentOf(named) : options.AssessmentModel,
            evaluation: new EvaluationDoc(asked.Label, entry: asked.Source, judge: asked.Judge),
            hubCommit: options.Commit);

        var created = await runs.TryCreateAsync(record, cancellationToken);
        if (created == CreateOutcome.Created)
        {
            await audit.DraftRunStartedAsync(record, gatehouseEvent.Type, cancellationToken);
            return await drafts.DraftAsync(record, cancellationToken);
        }

        var existing = await runs.GetAsync(runId, gatehouseEvent.WorkItemId, cancellationToken);
        if (existing is null)
        {
            return new HubResult(HubOutcome.Refused, $"Run {runId} conflicted on create but cannot be read.");
        }

        if (existing.state == RunState.Preparing.ToString() || existing.state == RunState.Drafting.ToString())
        {
            await audit.DraftRunResumedAsync(existing, gatehouseEvent.Id, deliveryCount, cancellationToken);
            return await drafts.DraftAsync(existing, cancellationToken);
        }

        await audit.ReplayIgnoredAsync(existing, gatehouseEvent.Id, cancellationToken);
        return new HubResult(
            HubOutcome.Acknowledged,
            $"Run {runId} is {existing.state}; the replayed event adds nothing.",
            runId);
    }

    /// <summary>True for an event that starts an assessment: of a card, or an evaluation run.</summary>
    private static bool StartsAnAssessment(GatehouseEvent gatehouseEvent) =>
        gatehouseEvent.Type is EventTypes.AssessmentRequested or EventTypes.ReassessmentRequired;

    /// <summary>The id of the run an assessment start event names. An evaluation run names its
    /// own prompt version, snapshot and label, whatever is live. A run of a card is made with
    /// the prompt version the hub is configured with. It is worked out in one place, so that a
    /// failed last delivery ends the very run the first delivery started.</summary>
    private string AssessmentRunId(GatehouseEvent gatehouseEvent, int phase) =>
        gatehouseEvent.Evaluation is { } evaluation
            ? RunIdentity.ComputeEvaluationRunId(
                gatehouseEvent.WorkItemId, gatehouseEvent.Revision, phase,
                evaluation.PromptVersion, evaluation.SnapshotId, evaluation.Label, evaluation.Entry)
            : RunIdentity.ComputeRunId(gatehouseEvent.WorkItemId, gatehouseEvent.Revision, phase, options.AssessmentPromptVersion);

    /// <summary>
    /// What the hub does when a delivery of a work message failed: the worker calls it with the
    /// message, Service Bus's count of its deliveries and the error, after it wrote the failure
    /// on the timeline and before it abandons the message (18 Nov 2026).
    ///
    /// While another delivery follows, nothing is done: the message is tried again. On the last
    /// delivery, HubSettings.WorkQueueMaxDeliveryCount, nothing tries it again, so the run of an
    /// assessment start event is ended as Failed, with the reason, and the card of a run of a
    /// card gets one comment (FailureDesk). A message of another kind ends nothing here. A
    /// decision of a person has no run of its own. A check of the register, a deletion and a
    /// delivery of results keep a record of their own kind, which says in its own part why it
    /// stopped. The record of a Requirement rests in Preparing until its spoke exists.
    /// </summary>
    public async Task<HubResult> FailedAsync(string body, int deliveryCount, Exception failure, CancellationToken cancellationToken)
    {
        if (deliveryCount < HubSettings.WorkQueueMaxDeliveryCount)
        {
            return new HubResult(
                HubOutcome.Acknowledged,
                $"Delivery {deliveryCount} of {HubSettings.WorkQueueMaxDeliveryCount} failed, and Service Bus delivers the message again. Nothing was ended.");
        }

        var parsed = GatehouseEventParser.Parse(body);
        if (!parsed.Ok)
        {
            return new HubResult(HubOutcome.Acknowledged, "The last delivery failed, and the message is no Gatehouse event: it names no run to end.");
        }

        var gatehouseEvent = parsed.Event!;

        // The evaluation run of a draft registration ends as every evaluation run does: as Failed,
        // with the reason on its record, and with no word on any card.
        if (gatehouseEvent.DraftEvaluation is { } draftAsked)
        {
            return await _failures.EndAsync(DraftRunId(draftAsked), gatehouseEvent.WorkItemId, deliveryCount, failure, cancellationToken);
        }

        if (!StartsAnAssessment(gatehouseEvent) || gatehouseEvent.Reassessment is not null || gatehouseEvent.Phase is not int phase)
        {
            return new HubResult(
                HubOutcome.Acknowledged,
                $"The last delivery of {gatehouseEvent.Type} for work item {gatehouseEvent.WorkItemId} failed. It started no run of an assessment, so no run was ended.");
        }

        return await _failures.EndAsync(
            AssessmentRunId(gatehouseEvent, phase), gatehouseEvent.WorkItemId, deliveryCount, failure, cancellationToken);
    }
}

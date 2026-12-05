using Gatehouse.Core;
using Gatehouse.Intake;
using Gatehouse.Standards;
using Xunit;

namespace Gatehouse.Hub.Tests;

public class HubProcessorTests
{
    private static readonly HubOptions Options = new("assessment-v1", "0", "gatehouse-judge", "snap-test");

    private readonly FakeRunStore _runs = new();
    private readonly FakeAssessmentSpoke _spoke = new();
    private readonly FakeTraceabilityStore _timeline = new();
    private readonly HubProcessor _processor;

    public HubProcessorTests()
    {
        // The card behind these events is a Requirement: the hub records decisions for AISystem cards only.
        _processor = new HubProcessor(_runs, Options, _spoke, new HubAudit(_timeline),
            new FakeWorkItemGate(new Registration("A requirement", "", "", "", "", "", WorkItemType: "Requirement")),
            _ => Task.FromResult<IAssessmentStore>(new FakeSnapshots()));
    }

    /// <summary>The first real delivery of 3 November, as the Intake turned it into an event.</summary>
    private static string RealAssessmentEnvelope()
    {
        var notification = new ServiceHookNotification(
            "b7f4f097-cafe-43a2-8dd0-f762a14029fe",
            "workitem.updated",
            3,
            2,
            "AISystem",
            "Drafting",
            "New",
            null,
            "99999999-8888-7777-6666-555555555555",
            "R. Reviewer",
            "cloudagile-inc",
            "Gatehouse");
        var rule = new TriggerRule("AISystem", "Drafting", null, EventTypes.AssessmentRequested, 1);
        return OutboundEvent.From(notification, rule).ToEnvelopeJson();
    }

    [Fact]
    public async Task What_the_intake_publishes_starts_a_run_and_hands_it_to_the_spoke()
    {
        var result = await _processor.HandleAsync(RealAssessmentEnvelope(), CancellationToken.None);

        Assert.Equal(HubOutcome.Assessed, result.Outcome);
        var record = Assert.Single(_runs.Records.Values);
        Assert.Equal(RunIdentity.ComputeRunId(3, 2, 1, "assessment-v1"), record.id);
        Assert.Equal(3, record.workItemId);
        Assert.Equal(2, record.revision);
        Assert.Equal(1, record.phase);
        Assert.Equal(RunState.Preparing.ToString(), record.state);
        Assert.Equal("b7f4f097-cafe-43a2-8dd0-f762a14029fe", record.eventId);
        Assert.Equal("R. Reviewer", record.requestedBy!.name);
        Assert.Equal("gatehouse-judge", record.model);
        Assert.Equal("snap-test", record.snapshotId);
        Assert.Same(record, Assert.Single(_spoke.Runs));
    }

    [Fact]
    public async Task A_redelivery_of_an_unfinished_run_resumes_it()
    {
        await _processor.HandleAsync(RealAssessmentEnvelope(), CancellationToken.None);
        var second = await _processor.HandleAsync(RealAssessmentEnvelope(), CancellationToken.None);

        Assert.Equal(HubOutcome.Assessed, second.Outcome);
        Assert.Single(_runs.Records);
        Assert.Equal(2, _spoke.Runs.Count);
    }

    [Fact]
    public async Task A_replay_after_the_draft_is_pending_approval_adds_nothing()
    {
        _spoke.Effect = run => _runs.TryUpdateAsync(
            run.id, run.workItemId,
            record => record with { state = RunState.DraftPendingApproval.ToString() },
            CancellationToken.None);
        await _processor.HandleAsync(RealAssessmentEnvelope(), CancellationToken.None);

        var replay = await _processor.HandleAsync(RealAssessmentEnvelope(), CancellationToken.None);

        Assert.Equal(HubOutcome.Acknowledged, replay.Outcome);
        Assert.Contains(RunState.DraftPendingApproval.ToString(), replay.Detail);
        Assert.Single(_spoke.Runs);
    }

    [Fact]
    public async Task A_reassessment_is_handed_to_the_spoke_like_an_assessment()
    {
        var envelope = RealAssessmentEnvelope().Replace(EventTypes.AssessmentRequested, EventTypes.ReassessmentRequired);

        var result = await _processor.HandleAsync(envelope, CancellationToken.None);

        Assert.Equal(HubOutcome.Assessed, result.Outcome);
        Assert.Single(_spoke.Runs);
    }

    /// <summary>An evaluation request as a CloudEvent: an assessment start event for the card as
    /// it stands (revision 0) that names a prompt version, a snapshot and a label.</summary>
    private static string EvaluationEnvelope(string label = "batch-12/1", string id = "evaluation-0001") =>
        """
        {"specversion":"1.0","type":"AssessmentRequested","source":"/gatehouse/intake/evaluations",
         "subject":"workitems/3/revisions/0","id":"EVENT-ID","time":"2026-11-10T23:40:00Z",
         "data":{"workItemId":3,"revision":0,"phase":1,
                 "evaluation":{"promptVersion":"assessment-v9","snapshotId":"snap-candidate","label":"LABEL"}}}
        """.Replace("EVENT-ID", id).Replace("LABEL", label);

    [Fact]
    public async Task An_evaluation_request_starts_its_own_run_on_the_prompt_and_snapshot_it_names()
    {
        var result = await _processor.HandleAsync(EvaluationEnvelope(), CancellationToken.None);

        Assert.Equal(HubOutcome.Assessed, result.Outcome);
        var record = Assert.Single(_runs.Records.Values);
        Assert.Equal(RunIdentity.ComputeEvaluationRunId(3, 0, 1, "assessment-v9", "snap-candidate", "batch-12/1"), record.id);
        Assert.Equal("assessment-v9", record.promptVersion); // not the configured assessment-v1
        Assert.Equal("snap-candidate", record.snapshotId);   // not the configured snap-test
        Assert.Equal("batch-12/1", record.evaluation!.label);
        Assert.Equal(0, record.revision);
        Assert.Equal("gatehouse-judge", record.model);
        Assert.Same(record, Assert.Single(_spoke.Runs));
    }

    [Fact]
    public async Task What_the_intake_publishes_for_an_evaluation_is_the_run_the_hub_creates()
    {
        // Producer and consumer, held together: the id the door answers with is the id of the
        // record the hub creates, or the caller could never read its run.
        var ask = new EvaluationAsk(3, "assessment-v9", "snap-0123456789abcdef", "batch-12/1", "ops workflow, run 7");
        var envelope = OutboundEvent.ForEvaluation(ask).ToEnvelopeJson();

        var result = await _processor.HandleAsync(envelope, CancellationToken.None);

        Assert.Equal(HubOutcome.Assessed, result.Outcome);
        var record = Assert.Single(_runs.Records.Values);
        Assert.Equal(EvaluationAsks.RunId(ask), record.id);
        Assert.Equal("assessment-v9", record.promptVersion);
        Assert.Equal("snap-0123456789abcdef", record.snapshotId);
        Assert.Equal("batch-12/1", record.evaluation!.label);
        Assert.Equal("ops workflow, run 7", record.requestedBy!.name);
        Assert.Equal("evaluation-" + record.id, record.eventId);
    }

    [Fact]
    public async Task An_evaluation_of_a_register_entry_is_a_run_about_no_work_item_that_names_the_entry()
    {
        var ask = new EvaluationAsk(0, "assessment-v9", "snap-0123456789abcdef", "batch-12/kettle-watcher/1", "ops workflow, run 7", "kettle-watcher");

        var result = await _processor.HandleAsync(OutboundEvent.ForEvaluation(ask).ToEnvelopeJson(), CancellationToken.None);

        Assert.Equal(HubOutcome.Assessed, result.Outcome);
        var record = Assert.Single(_runs.Records.Values);
        Assert.Equal(EvaluationAsks.RunId(ask), record.id);
        Assert.Equal(0, record.workItemId);
        Assert.Equal("kettle-watcher", record.evaluation!.entry);
        Assert.Equal("batch-12/kettle-watcher/1", record.evaluation.label);
        Assert.Equal("assessment-v9", record.promptVersion);
        Assert.Same(record, Assert.Single(_spoke.Runs));
    }

    [Fact]
    public async Task Two_entries_asked_with_one_label_are_two_runs()
    {
        var one = new EvaluationAsk(0, "assessment-v9", "snap-0123456789abcdef", "batch-12/1", null, "kettle-watcher");

        await _processor.HandleAsync(OutboundEvent.ForEvaluation(one).ToEnvelopeJson(), CancellationToken.None);
        await _processor.HandleAsync(OutboundEvent.ForEvaluation(one with { Entry = "tea-brewer" }).ToEnvelopeJson(), CancellationToken.None);

        Assert.Equal(2, _runs.Records.Count);
        Assert.Equal(["kettle-watcher", "tea-brewer"], _runs.Records.Values.Select(record => record.evaluation!.entry).Order());
    }

    [Fact]
    public async Task An_evaluation_of_a_card_names_no_entry()
    {
        await _processor.HandleAsync(EvaluationEnvelope(), CancellationToken.None);

        Assert.Null(Assert.Single(_runs.Records.Values).evaluation!.entry);
    }

    [Fact]
    public async Task Each_label_is_its_own_run_and_none_is_the_live_run_of_the_card()
    {
        await _processor.HandleAsync(RealAssessmentEnvelope(), CancellationToken.None);
        await _processor.HandleAsync(EvaluationEnvelope("batch-12/1", "evaluation-0001"), CancellationToken.None);
        await _processor.HandleAsync(EvaluationEnvelope("batch-12/2", "evaluation-0002"), CancellationToken.None);

        Assert.Equal(3, _runs.Records.Count);
        var live = Assert.Single(_runs.Records.Values, record => record.evaluation is null);
        Assert.Equal(RunIdentity.ComputeRunId(3, 2, 1, "assessment-v1"), live.id);
        Assert.Equal("snap-test", live.snapshotId);
        Assert.Equal(
            ["batch-12/1", "batch-12/2"],
            _runs.Records.Values.Where(record => record.evaluation is not null).Select(record => record.evaluation!.label).Order());
    }

    [Fact]
    public async Task A_replayed_evaluation_request_adds_nothing_once_the_run_has_ended()
    {
        _spoke.Effect = run => _runs.TryUpdateAsync(
            run.id, run.workItemId,
            record => record with { state = RunState.Evaluated.ToString() },
            CancellationToken.None);
        await _processor.HandleAsync(EvaluationEnvelope(), CancellationToken.None);

        var replay = await _processor.HandleAsync(EvaluationEnvelope(), CancellationToken.None);

        Assert.Equal(HubOutcome.Acknowledged, replay.Outcome);
        Assert.Contains(RunState.Evaluated.ToString(), replay.Detail);
        Assert.Single(_spoke.Runs);
        Assert.Single(_runs.Records);
    }

    [Fact]
    public async Task The_start_of_an_evaluation_run_is_on_the_timeline_as_one()
    {
        await _processor.HandleAsync(EvaluationEnvelope(), CancellationToken.None);

        var started = Assert.Single(_timeline.Actions(HubActions.RunStarted));
        Assert.Contains("evaluation run", started.reason);
        Assert.Contains("The card is not touched", started.reason);
        Assert.Equal("batch-12/1", started.facts!["evaluation"]);
        Assert.Equal("assessment-v9", started.facts["promptVersion"]);
        Assert.Equal("snap-candidate", started.facts["snapshotId"]);
    }

    [Fact]
    public async Task A_requirement_event_never_becomes_an_evaluation_run()
    {
        // The evaluation request belongs to an assessment. On any other start event it is ignored.
        var envelope = EvaluationEnvelope().Replace(EventTypes.AssessmentRequested, EventTypes.RequirementRequested);

        var result = await _processor.HandleAsync(envelope, CancellationToken.None);

        Assert.Equal(HubOutcome.Started, result.Outcome);
        var record = Assert.Single(_runs.Records.Values);
        Assert.Null(record.evaluation);
        Assert.Equal(RunIdentity.ComputeRunId(3, 0, 1, "0"), record.id);
        Assert.Empty(_spoke.Runs);
    }

    [Fact]
    public async Task A_requirement_event_only_creates_its_record_because_that_spoke_is_version_2()
    {
        var notification = new ServiceHookNotification(
            "aaaaaaaa-1111-2222-3333-444444444444",
            "workitem.updated",
            9,
            1,
            "Requirement",
            "Drafting",
            "New",
            null,
            "99999999-8888-7777-6666-555555555555",
            "R. Reviewer",
            "cloudagile-inc",
            "Gatehouse");
        var rule = new TriggerRule("Requirement", "Drafting", null, EventTypes.RequirementRequested, 1);
        var envelope = OutboundEvent.From(notification, rule).ToEnvelopeJson();

        var result = await _processor.HandleAsync(envelope, CancellationToken.None);

        Assert.Equal(HubOutcome.Started, result.Outcome);
        Assert.Empty(_spoke.Runs);
        var record = Assert.Single(_runs.Records.Values);
        Assert.Null(record.model);
    }

    [Fact]
    public async Task Starting_a_run_is_on_the_timeline_with_the_event_that_started_it()
    {
        await _processor.HandleAsync(RealAssessmentEnvelope(), CancellationToken.None);

        var started = Assert.Single(_timeline.Actions(HubActions.RunStarted));
        var run = Assert.Single(_runs.Records.Values);
        Assert.Equal(run.id, started.runId);
        Assert.Equal(HubAudit.Actor, started.actor);
        Assert.Equal("3", started.requirementId);
        Assert.Equal("b7f4f097-cafe-43a2-8dd0-f762a14029fe", started.facts!["eventId"]);
        Assert.Equal(EventTypes.AssessmentRequested, started.facts["eventType"]);
        Assert.Contains(run.id, started.reason);
        Assert.Equal("R. Reviewer", started.requestedBy!.name);
    }

    [Fact]
    public async Task Each_delivery_that_resumes_a_run_is_its_own_timeline_entry()
    {
        // The live walk of 6 Nov: two retries of the same message left one resume entry.
        await _processor.HandleAsync(RealAssessmentEnvelope(), 1, CancellationToken.None);
        await _processor.HandleAsync(RealAssessmentEnvelope(), 2, CancellationToken.None);
        await _processor.HandleAsync(RealAssessmentEnvelope(), 3, CancellationToken.None);
        await _processor.HandleAsync(RealAssessmentEnvelope(), 3, CancellationToken.None);

        Assert.Single(_timeline.Actions(HubActions.RunStarted));
        var resumes = _timeline.Actions(HubActions.RunResumed);
        Assert.Equal(2, resumes.Count);
        Assert.Equal(["2", "3"], resumes.Select(r => r.facts!["deliveryCount"]).Order().ToArray());
        Assert.All(resumes, r => Assert.Contains("(delivery ", r.reason));
    }

    [Fact]
    public async Task An_ignored_replay_is_on_the_timeline_with_the_run_state()
    {
        _spoke.Effect = run => _runs.TryUpdateAsync(
            run.id, run.workItemId,
            record => record with { state = RunState.DraftPendingApproval.ToString() },
            CancellationToken.None);
        await _processor.HandleAsync(RealAssessmentEnvelope(), CancellationToken.None);

        await _processor.HandleAsync(RealAssessmentEnvelope(), CancellationToken.None);

        var ignored = Assert.Single(_timeline.Actions(HubActions.ReplayIgnored));
        Assert.Equal(RunState.DraftPendingApproval.ToString(), ignored.facts!["state"]);
        Assert.Empty(_timeline.Actions(HubActions.RunResumed));
    }

    [Fact]
    public async Task An_audit_only_event_is_acknowledged_and_starts_nothing()
    {
        var envelope = RealAssessmentEnvelope().Replace(EventTypes.AssessmentRequested, EventTypes.StateChanged);

        var result = await _processor.HandleAsync(envelope, CancellationToken.None);

        Assert.Equal(HubOutcome.Acknowledged, result.Outcome);
        Assert.Empty(_runs.Records);
        Assert.Empty(_timeline.Docs);
    }

    [Fact]
    public async Task A_gate_approval_of_a_card_that_is_not_an_AISystem_is_acknowledged_without_a_record()
    {
        var envelope = RealAssessmentEnvelope().Replace(EventTypes.AssessmentRequested, EventTypes.GateApproved);

        var result = await _processor.HandleAsync(envelope, CancellationToken.None);

        Assert.Equal(HubOutcome.Acknowledged, result.Outcome);
        Assert.Empty(_runs.Records);
    }

    [Fact]
    public async Task A_start_event_without_a_phase_is_refused()
    {
        var envelope = RealAssessmentEnvelope().Replace("\"phase\":1,", string.Empty);

        var result = await _processor.HandleAsync(envelope, CancellationToken.None);

        Assert.Equal(HubOutcome.Refused, result.Outcome);
        Assert.Contains("phase", result.Detail);
        Assert.Empty(_runs.Records);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("""{"specversion":"1.0"}""")]
    public async Task Garbage_is_refused_with_a_reason(string body)
    {
        var result = await _processor.HandleAsync(body, CancellationToken.None);

        Assert.Equal(HubOutcome.Refused, result.Outcome);
        Assert.False(string.IsNullOrWhiteSpace(result.Detail));
    }
}

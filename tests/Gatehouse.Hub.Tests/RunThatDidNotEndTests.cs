using System.ClientModel;
using System.Net;
using Gatehouse.Core;
using Gatehouse.Intake;
using Gatehouse.Standards;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Gatehouse.Hub.Tests;

/// <summary>
/// A run whose work message failed on its last delivery ends as Failed and says why (18 Nov
/// 2026). On 16 November the deployment of a judge was deleted while a batch of evaluation runs
/// was asked of it. Each run failed on every delivery, Service Bus set its message aside, and
/// the hub went on, as designed. But fourteen runs stayed as Drafting on their records: a
/// record that says the hub is at work on a run that nothing will try again. For a card that
/// would be a card that waits with no word on it.
///
/// These tests hold what the last delivery does now. The run ends as Failed, with the reason on
/// its record and on the timeline. The card of a run of a card gets one comment from the hub,
/// which says that the assessment stopped and what starts a new one. Nothing of the
/// registration and no text of the error is in the record or in the comment. The card is not
/// moved. An evaluation run says why in its own part, and no card is touched.
/// </summary>
public class RunThatDidNotEndTests
{
    private static readonly HubOptions Options = new("assessment-v1", "0", "gatehouse-judge", "snap-test");

    private const string Title = "Tamarack Shelf Sorter";
    private const string Description = "Error rates are sampled quarterly by the registrar's office.";

    private static readonly Registration Registration = new(
        Title,
        "Q. Operator",
        "Sorts returned books onto shelving carts. Staff decide every referral.",
        "Level I",
        "AI Strategy",
        Description,
        WorkItemType: AzureDevOpsWorkItemGate.AiSystemType);

    private static readonly IReadOnlyList<RequirementChunk> Chunks =
    [
        new("ai-strategy/adoption/v1", "AI Strategy", "Approach > Adoption", 1,
            "Uses of AI align with the organization's stated approach.", "https://standards.invalid/ai#adoption"),
        new("ai-strategy/people/v1", "AI Strategy", "Approach > People", 1,
            "People remain accountable for decisions.", "https://standards.invalid/ai#people"),
    ];

    /// <summary>The revision at which a person sent the card: it came into Drafting there.</summary>
    private const int Sent = 2;

    private const string Label = "ops-1.1/shelf-sorter/1";

    private static readonly RequestedByDoc Person = new("id-person", "Q. Operator");

    /// <summary>What the client library of the judge throws when the deployment is gone: an
    /// answer of HTTP 404. Its message is text a service wrote, and none of it may reach a
    /// record or a card.</summary>
    private sealed class DeploymentGone : ClientResultException
    {
        public const string Said = "DeploymentNotFound: the API deployment gatehouse-judge for this resource does not exist.";

        public DeploymentGone(int status = 404) : base(Said) => Status = status;
    }

    private readonly FakeRunStore _runs = new();
    private readonly FakeWorkItemGate _gate = new(Registration);
    private readonly FakeEvidenceStore _evidence = new();
    private readonly FakeTraceabilityStore _timeline = new();
    private readonly HubAudit _audit;
    private readonly HubProcessor _processor;

    /// <summary>What the judge throws when it is asked. Null: the judge answers.</summary>
    private Exception? _judgeFails = new DeploymentGone();

    public RunThatDidNotEndTests()
    {
        _audit = new HubAudit(_timeline);
        var judge = new FakeJudge(_ => _judgeFails is null
            ? FakeJudge.Answer("met", "Staff decide every referral.", "high", "People stay in charge.")
            : throw _judgeFails);
        var spoke = new AssessmentSpoke(
            _runs, _gate, judge, _evidence, new FakePromptShield(),
            _ => Task.FromResult<IAssessmentStore>(new FakeAssessmentStore(Chunks)),
            AssessmentPrompt.Parse(File.ReadAllText(Path.Combine(RepoFiles.Root, "prompts", "assessment-v1.md"))),
            Options, _audit, NullLogger<AssessmentSpoke>.Instance);
        _processor = new HubProcessor(
            _runs, Options, spoke, _audit, _gate,
            _ => Task.FromResult<IAssessmentStore>(new FakeAssessmentStore(Chunks)));

        // The card as a person sent it: it came into Drafting at revision 2.
        _gate.Save(AzureDevOpsWorkItemGate.Drafting, Person, revision: Sent);
    }

    /// <summary>The event of the card coming into Drafting at a revision, as the Intake publishes it.</summary>
    private static string CardEnvelope(int revision = Sent, string delivery = "b7f4f097-cafe-43a2-8dd0-f762a14029fe") =>
        OutboundEvent.From(
            new ServiceHookNotification(
                delivery, "workitem.updated", 5, revision, "AISystem", "Drafting", "New", null,
                "id-person", "Q. Operator", "cloudagile-inc", "Gatehouse"),
            new TriggerRule("AISystem", "Drafting", null, EventTypes.AssessmentRequested, 1)).ToEnvelopeJson();

    /// <summary>The event that asks for an evaluation run of the card, as the Intake publishes it.</summary>
    private static string EvaluationEnvelope() =>
        OutboundEvent.ForEvaluation(new EvaluationAsk(5, "assessment-v1", "snap-test", Label, "ops workflow, run 7")).ToEnvelopeJson();

    private static string RunId(int revision = Sent) => RunIdentity.ComputeRunId(5, revision, 1, "assessment-v1");

    private static string EvaluationRunId() => RunIdentity.ComputeEvaluationRunId(5, 0, 1, "assessment-v1", "snap-test", Label);

    /// <summary>What one delivery came to: what the processor answered, or the error it threw
    /// and what the processor did when it was told of that error.</summary>
    private sealed record Delivery(HubResult? Handled, Exception? Failure, HubResult? AfterFailure);

    /// <summary>One delivery of a work message, as the queue worker handles it: the processor is
    /// asked, and when it throws, the failure goes on the timeline and the processor is told of
    /// it, before the message is abandoned. A test below holds the worker to this order.</summary>
    private async Task<Delivery> DeliverAsync(string body, int delivery)
    {
        HubResult handled;
        try
        {
            handled = await _processor.HandleAsync(body, delivery, CancellationToken.None);
        }
        catch (Exception failure)
        {
            await _audit.RunFailedAsync(body, "msg-1", delivery, HubSettings.WorkQueueMaxDeliveryCount, failure, CancellationToken.None);
            return new Delivery(null, failure, await _processor.FailedAsync(body, delivery, failure, CancellationToken.None));
        }

        return new Delivery(handled, null, null);
    }

    /// <summary>Every delivery the queue gives a message, the last one included.</summary>
    private async Task<Delivery> DeliverUntilSetAsideAsync(string body)
    {
        var last = await DeliverAsync(body, 1);
        for (var delivery = 2; delivery <= HubSettings.WorkQueueMaxDeliveryCount; delivery++)
        {
            last = await DeliverAsync(body, delivery);
        }

        return last;
    }

    /// <summary>Every delivery but the last one.</summary>
    private async Task DeliverAllButTheLastAsync(string body)
    {
        for (var delivery = 1; delivery < HubSettings.WorkQueueMaxDeliveryCount; delivery++)
        {
            await DeliverAsync(body, delivery);
        }
    }

    private TimelineDoc EndedAsFailed() =>
        Assert.Single(_timeline.Actions(HubActions.RunStateChanged), entry => entry.toState == RunState.Failed.ToString());

    /// <summary>A store whose read of one run is behind its writes: it answers the run as it
    /// stood before another write moved it on. Everything else it passes on.</summary>
    private sealed class ReadsBehind(IRunStore inner, RunRecord asItStood) : IRunStore
    {
        public Task<CreateOutcome> TryCreateAsync(RunRecord record, CancellationToken cancellationToken) => inner.TryCreateAsync(record, cancellationToken);

        public Task<RunRecord?> GetAsync(string runId, long workItemId, CancellationToken cancellationToken) =>
            runId == asItStood.id ? Task.FromResult<RunRecord?>(asItStood) : inner.GetAsync(runId, workItemId, cancellationToken);

        public Task<MoveOutcome> TryMoveAsync(string runId, long workItemId, RunState to, CancellationToken cancellationToken) =>
            inner.TryMoveAsync(runId, workItemId, to, cancellationToken);

        public Task<UpdateOutcome> TryUpdateAsync(string runId, long workItemId, Func<RunRecord, RunRecord?> change, CancellationToken cancellationToken) =>
            inner.TryUpdateAsync(runId, workItemId, change, cancellationToken);

        public Task<IReadOnlyList<RunRecord>> RunsOfAsync(long workItemId, CancellationToken cancellationToken) => inner.RunsOfAsync(workItemId, cancellationToken);

        public Task<DeleteOutcome> TryDeleteAsync(string runId, long workItemId, string state, DateTimeOffset updatedAt, CancellationToken cancellationToken) =>
            inner.TryDeleteAsync(runId, workItemId, state, updatedAt, cancellationToken);
    }

    // ---- A run of a card ----

    [Fact]
    public async Task While_another_delivery_follows_a_run_that_failed_is_left_as_it_is()
    {
        var body = CardEnvelope();

        for (var delivery = 1; delivery < HubSettings.WorkQueueMaxDeliveryCount; delivery++)
        {
            var came = await DeliverAsync(body, delivery);

            Assert.True(came.Failure is DeploymentGone, $"delivery {delivery} did not fail the way this test set it up");
            Assert.Equal(HubOutcome.Acknowledged, came.AfterFailure!.Outcome);
            var run = _runs.Records[RunId()];
            Assert.Equal(RunState.Drafting.ToString(), run.state);
            Assert.Null(run.stopped);
            Assert.Empty(_gate.Comments);
        }

        Assert.Equal(HubSettings.WorkQueueMaxDeliveryCount - 1, _timeline.Actions(HubActions.RunFailed).Count);
        Assert.DoesNotContain(_timeline.Actions(HubActions.RunStateChanged), entry => entry.toState == RunState.Failed.ToString());
    }

    [Fact]
    public async Task The_last_delivery_ends_the_run_as_failed_and_its_record_says_why()
    {
        var last = await DeliverUntilSetAsideAsync(CardEnvelope());

        Assert.Equal(HubOutcome.Failed, last.AfterFailure!.Outcome);
        Assert.Equal(RunId(), last.AfterFailure.RunId);
        var run = _runs.Records[RunId()];
        Assert.Equal(RunState.Failed.ToString(), run.state);
        Assert.Equal(
            "The assessment did not end in its 5 tries, and at the last try a call to the model that judges failed with HTTP 404.",
            run.stopped);
        // The record of a run that failed is still what the published interface says a record is.
        Assert.Empty(InterfaceSchema.AgainstRecord(run));
    }

    [Fact]
    public async Task The_timeline_says_that_the_run_failed_and_why_and_that_the_card_was_told()
    {
        await DeliverUntilSetAsideAsync(CardEnvelope());

        // Each failed delivery is on the timeline, as before.
        Assert.Equal(HubSettings.WorkQueueMaxDeliveryCount, _timeline.Actions(HubActions.RunFailed).Count);

        var ended = EndedAsFailed();
        Assert.Equal(RunState.Drafting.ToString(), ended.fromState);
        Assert.Equal(RunId(), ended.runId);
        Assert.Equal(HubAudit.Actor, ended.actor);
        Assert.Equal(
            $"Run {RunId()} moved from Drafting to Failed: the assessment did not end in its 5 tries, " +
            "and at the last try a call to the model that judges failed with HTTP 404.",
            ended.reason);
        Assert.Equal("gatehouse-judge", ended.facts!["model"]);

        var told = Assert.Single(_timeline.Actions(HubActions.CardCommented));
        Assert.Equal(RunId(), told.runId);
        Assert.Equal(HubAudit.Actor, told.actor);
        Assert.Contains("the assessment stopped", told.reason);
        Assert.Contains("New and then to Drafting", told.reason);
    }

    [Fact]
    public async Task The_card_gets_one_comment_from_the_hub_that_says_what_starts_a_new_assessment()
    {
        await DeliverUntilSetAsideAsync(CardEnvelope());

        var note = Assert.Single(_gate.Comments);
        Assert.Contains("The assessment of this system stopped before it ended", note);
        Assert.Contains("no reviewer has an assessment in front of them", note);
        Assert.Contains($"Gatehouse tried run {RunId()} 5 times", note);
        Assert.Contains("at the last try a call to the model that judges failed with HTTP 404", note);
        Assert.Contains("To start a new assessment, move this card to New and then to Drafting.", note);
        Assert.Contains("Gatehouse does not start one by itself.", note);
        // A system wrote it, and it says so.
        Assert.Contains("Gatehouse wrote this note itself, as a system. No person wrote it.", note);

        // The hub never moves a card past a gate, and it does not move this one at all.
        Assert.Equal(0, _gate.Moves);
        Assert.Empty(_gate.TakenBack);
        Assert.Empty(_gate.Approvals);
        Assert.Equal(AzureDevOpsWorkItemGate.Drafting, _gate.State);
    }

    [Fact]
    public async Task Nothing_of_the_registration_and_no_text_of_the_error_is_on_the_record_on_the_card_or_in_what_the_timeline_says_of_the_end()
    {
        var body = CardEnvelope();
        await DeliverAllButTheLastAsync(body);
        var failure = await Assert.ThrowsAsync<DeploymentGone>(
            () => _processor.HandleAsync(body, HubSettings.WorkQueueMaxDeliveryCount, CancellationToken.None));
        var read = (_gate.RevisionsAsked.Count, _gate.CardsRead, _gate.AttachmentsAsked.Count, _gate.Downloads.Count, _gate.FindingLists);

        await _processor.FailedAsync(body, HubSettings.WorkQueueMaxDeliveryCount, failure, CancellationToken.None);

        // The hub reads nothing of the card to say that the run failed: no field, no file and no
        // comment of a reviewer can get into its words.
        Assert.Equal(read, (_gate.RevisionsAsked.Count, _gate.CardsRead, _gate.AttachmentsAsked.Count, _gate.Downloads.Count, _gate.FindingLists));

        var told = Assert.Single(_timeline.Actions(HubActions.CardCommented));
        foreach (var said in new[] { _runs.Records[RunId()].stopped!, Assert.Single(_gate.Comments), EndedAsFailed().reason!, told.reason! })
        {
            foreach (var word in new[] { Title, "Shelf Sorter", "Q. Operator", "Staff decide", "Level I", "AI Strategy", Description, "registrar" })
            {
                Assert.DoesNotContain(word, said);
            }

            // The error is named by its kind. What the service wrote in it stays in the log of the hub.
            Assert.DoesNotContain(DeploymentGone.Said, said);
            Assert.DoesNotContain("DeploymentNotFound", said);
            Assert.DoesNotContain("for this resource", said);
        }
    }

    [Fact]
    public async Task The_same_failure_told_twice_and_a_message_that_comes_back_add_nothing()
    {
        var body = CardEnvelope();
        var last = await DeliverUntilSetAsideAsync(body);
        var entries = _timeline.Docs.Count;

        // The processor is told of the same last delivery a second time.
        var again = await _processor.FailedAsync(body, HubSettings.WorkQueueMaxDeliveryCount, last.Failure!, CancellationToken.None);

        Assert.Equal(HubOutcome.Acknowledged, again.Outcome);
        Assert.Contains("is Failed", again.Detail);
        Assert.Single(_gate.Comments);
        Assert.Equal(entries, _timeline.Docs.Count);

        // Somebody puts the message back on the queue from where Service Bus set it aside. The
        // run is over: nothing is judged again, and the card gets no second comment.
        var back = await _processor.HandleAsync(body, 1, CancellationToken.None);

        Assert.Equal(HubOutcome.Acknowledged, back.Outcome);
        Assert.Single(_gate.Comments);
        Assert.Equal(RunState.Failed.ToString(), _runs.Records[RunId()].state);
        Assert.Single(_timeline.Actions(HubActions.ReplayIgnored));
    }

    [Fact]
    public async Task A_card_that_is_moved_to_new_and_then_to_drafting_is_assessed_by_a_new_run_and_the_failed_one_stays_as_it_ended()
    {
        await DeliverUntilSetAsideAsync(CardEnvelope());
        var failed = _runs.Records[RunId()];

        // What the note tells the owner to do, on a day the judge answers again.
        _judgeFails = null;
        _gate.Save(DecisionDesk.StateNew, Person);
        var sentAgain = _gate.Save(AzureDevOpsWorkItemGate.Drafting, Person);
        var result = await _processor.HandleAsync(
            CardEnvelope(sentAgain, "c1d2e3f4-0000-4000-8000-000000000001"), 1, CancellationToken.None);

        Assert.Equal(HubOutcome.Assessed, result.Outcome);
        Assert.NotEqual(RunId(), result.RunId);
        var assessed = _runs.Records[RunId(sentAgain)];
        Assert.Equal(RunState.DraftPendingApproval.ToString(), assessed.state);
        Assert.Equal(Chunks.Count, assessed.findings!.Count);
        Assert.Equal(1, _gate.Moves);
        // The summary of the new assessment follows the note of the one that stopped.
        Assert.Equal(2, _gate.Comments.Count);
        Assert.Contains("Gatehouse assessed this system", _gate.Comments[1]);

        // The run that failed is left as it ended: Failed is final.
        Assert.Equal(failed, _runs.Records[RunId()]);
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(HubSettings.WorkQueueMaxDeliveryCount - 1, false)]
    [InlineData(HubSettings.WorkQueueMaxDeliveryCount, true)]
    [InlineData(HubSettings.WorkQueueMaxDeliveryCount + 1, true)]
    public async Task Only_a_delivery_that_no_other_follows_ends_the_run(int delivery, bool ends)
    {
        var body = CardEnvelope();
        var failure = await Assert.ThrowsAsync<DeploymentGone>(() => _processor.HandleAsync(body, delivery, CancellationToken.None));

        var result = await _processor.FailedAsync(body, delivery, failure, CancellationToken.None);

        Assert.Equal(ends ? HubOutcome.Failed : HubOutcome.Acknowledged, result.Outcome);
        Assert.Equal((ends ? RunState.Failed : RunState.Drafting).ToString(), _runs.Records[RunId()].state);
        Assert.Equal(ends ? 1 : 0, _gate.Comments.Count);
    }

    [Fact]
    public async Task A_run_that_failed_before_it_began_to_judge_ends_as_failed_too()
    {
        var record = new RunRecord(
            RunId(), 5, Sent, 1, "assessment-v1", RunState.Preparing.ToString(), "evt-1", null, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch);
        _runs.Records[record.id] = record;

        var result = await _processor.FailedAsync(
            CardEnvelope(), HubSettings.WorkQueueMaxDeliveryCount, new TimeoutException("the store did not answer"), CancellationToken.None);

        Assert.Equal(HubOutcome.Failed, result.Outcome);
        var ended = _runs.Records[record.id];
        Assert.Equal(RunState.Failed.ToString(), ended.state);
        Assert.Equal(
            "The assessment did not end in its 5 tries, and at the last try the hub met an error of the kind TimeoutException.",
            ended.stopped);
        Assert.Equal(RunState.Preparing.ToString(), EndedAsFailed().fromState);
        Assert.Single(_gate.Comments);
    }

    [Theory]
    [InlineData(RunState.DecisionRequired)]
    [InlineData(RunState.DraftPendingApproval)]
    [InlineData(RunState.Approved)]
    [InlineData(RunState.Rejected)]
    [InlineData(RunState.Superseded)]
    public async Task A_run_that_is_no_longer_being_assessed_is_left_as_it_is(RunState state)
    {
        // The failure came after the work of the run was done: a write of the timeline, a
        // comment. The run waits for a person, is in front of a reviewer or ended.
        var record = new RunRecord(
            RunId(), 5, Sent, 1, "assessment-v1", state.ToString(), "evt-1", null, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch);
        _runs.Records[record.id] = record;

        var result = await _processor.FailedAsync(
            CardEnvelope(), HubSettings.WorkQueueMaxDeliveryCount, new TimeoutException("the store did not answer"), CancellationToken.None);

        Assert.Equal(HubOutcome.Acknowledged, result.Outcome);
        Assert.Equal(record, _runs.Records[record.id]);
        Assert.Empty(_gate.Comments);
        Assert.Empty(_timeline.Docs);
    }

    [Fact]
    public async Task When_the_card_cannot_be_written_the_record_and_the_timeline_still_say_that_the_run_failed()
    {
        var body = CardEnvelope();
        await DeliverAllButTheLastAsync(body);
        var failure = await Assert.ThrowsAsync<DeploymentGone>(
            () => _processor.HandleAsync(body, HubSettings.WorkQueueMaxDeliveryCount, CancellationToken.None));
        _gate.OnComment = () => throw new InvalidOperationException("Azure DevOps refused to comment on work item 5: 503");

        // The worker logs what the processor throws here, and abandons the message all the same.
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => _processor.FailedAsync(body, HubSettings.WorkQueueMaxDeliveryCount, failure, CancellationToken.None));

        var run = _runs.Records[RunId()];
        Assert.Equal(RunState.Failed.ToString(), run.state);
        Assert.NotNull(run.stopped);
        Assert.Equal(RunId(), EndedAsFailed().runId);
        // The timeline says that a card was written only when it was.
        Assert.Empty(_timeline.Actions(HubActions.CardCommented));
    }

    [Fact]
    public async Task A_run_that_was_moved_on_between_the_read_and_the_write_is_left_as_it_is_and_its_card_gets_no_comment()
    {
        // The hub reads the run as Drafting, and when it comes to write, the run waits for a
        // reviewer. One worker makes that unlikely. The write is held to the state all the
        // same, and only the call that ended a run writes on its card.
        var asItStood = new RunRecord(
            RunId(), 5, Sent, 1, "assessment-v1", RunState.Drafting.ToString(), "evt-1", null, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch);
        var movedOn = asItStood with { state = RunState.DraftPendingApproval.ToString() };
        _runs.Records[movedOn.id] = movedOn;
        var processor = new HubProcessor(
            new ReadsBehind(_runs, asItStood), Options, new FakeAssessmentSpoke(), _audit, _gate,
            _ => Task.FromResult<IAssessmentStore>(new FakeAssessmentStore(Chunks)));

        var result = await processor.FailedAsync(
            CardEnvelope(), HubSettings.WorkQueueMaxDeliveryCount, new TimeoutException("the store did not answer"), CancellationToken.None);

        Assert.Equal(HubOutcome.Acknowledged, result.Outcome);
        Assert.Equal(movedOn, _runs.Records[movedOn.id]);
        Assert.Empty(_gate.Comments);
        Assert.Empty(_timeline.Docs);
    }

    [Fact]
    public async Task A_run_that_had_written_its_summary_before_it_failed_has_both_comments_on_the_timeline()
    {
        // The summary was on the card and on the timeline, and then the move of the card failed
        // on every delivery. The entry of the note is one of its own: it is never taken for the
        // entry of the summary.
        var record = new RunRecord(
            RunId(), 5, Sent, 1, "assessment-v1", RunState.Drafting.ToString(), "evt-1", null, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch);
        _runs.Records[record.id] = record;
        await _audit.CardCommentedAsync(record, "assessments/the-evidence-file.json", CancellationToken.None);

        await _processor.FailedAsync(
            CardEnvelope(), HubSettings.WorkQueueMaxDeliveryCount,
            new InvalidOperationException("Azure DevOps refused to move work item 5: 409"), CancellationToken.None);

        Assert.Equal(2, _timeline.Actions(HubActions.CardCommented).Count);
        Assert.Single(_gate.Comments);
    }

    // ---- An evaluation run ----

    [Fact]
    public async Task An_evaluation_run_whose_judge_is_gone_ends_as_failed_with_the_reason_in_its_own_part_and_no_card_is_touched()
    {
        var last = await DeliverUntilSetAsideAsync(EvaluationEnvelope());

        Assert.Equal(HubOutcome.Failed, last.AfterFailure!.Outcome);
        var run = _runs.Records[EvaluationRunId()];
        Assert.Equal(RunState.Failed.ToString(), run.state);
        Assert.Equal(
            "the run did not end in its 5 tries, and at the last try a call to the model that judges failed with HTTP 404.",
            run.evaluation!.stopped);
        // An evaluation run says why it stopped in its own part, as it always did.
        Assert.Null(run.stopped);
        Assert.Empty(InterfaceSchema.AgainstRecord(run));

        // And it never touches the card: no comment, no move.
        Assert.Empty(_gate.Comments);
        Assert.Equal(0, _gate.Moves);
        Assert.Empty(_timeline.Actions(HubActions.CardCommented));

        var ended = EndedAsFailed();
        Assert.Equal(
            $"Run {EvaluationRunId()} moved from Drafting to Failed: an evaluation run ({Label}) did not end in its 5 tries, " +
            "and at the last try a call to the model that judges failed with HTTP 404. The card was not touched.",
            ended.reason);
        Assert.Equal(Label, ended.facts!["evaluation"]);
    }

    [Fact]
    public async Task An_evaluation_run_that_already_says_why_it_could_not_be_judged_keeps_that_reason()
    {
        const string first = "the register entry tea-brewer is not among the register files in this image.";
        var record = new RunRecord(
            EvaluationRunId(), 5, 0, 1, "assessment-v1", RunState.Drafting.ToString(), "evt-1", null, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch,
            evaluation: new EvaluationDoc(Label, first));
        _runs.Records[record.id] = record;

        await _processor.FailedAsync(
            EvaluationEnvelope(), HubSettings.WorkQueueMaxDeliveryCount, new TimeoutException("the store did not answer"), CancellationToken.None);

        var ended = _runs.Records[record.id];
        Assert.Equal(RunState.Failed.ToString(), ended.state);
        Assert.Equal(first, ended.evaluation!.stopped);
    }

    // ---- What is not a run of an assessment ----

    [Theory]
    [InlineData(EventTypes.GateApproved)]
    [InlineData(EventTypes.DraftRejected)]
    [InlineData(EventTypes.StateChanged)]
    public async Task A_failed_message_of_another_kind_about_the_same_card_ends_no_run(string type)
    {
        // A run of the same card and the same revision is at work. A decision that failed, or
        // any other message about that card, must never end it.
        var record = new RunRecord(
            RunId(), 5, Sent, 1, "assessment-v1", RunState.Drafting.ToString(), "evt-1", null, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch);
        _runs.Records[record.id] = record;
        var body = CardEnvelope().Replace(EventTypes.AssessmentRequested, type);

        var result = await _processor.FailedAsync(
            body, HubSettings.WorkQueueMaxDeliveryCount, new TimeoutException("Azure DevOps did not answer"), CancellationToken.None);

        Assert.Equal(HubOutcome.Acknowledged, result.Outcome);
        Assert.Equal(record, _runs.Records[record.id]);
        Assert.Empty(_gate.Comments);
        Assert.Empty(_timeline.Docs);
    }

    [Fact]
    public async Task The_record_of_a_requirement_rests_in_preparing_and_is_not_ended()
    {
        // A Requirement has no spoke yet: its record is made in Preparing and stays there.
        var body = CardEnvelope().Replace(EventTypes.AssessmentRequested, EventTypes.RequirementRequested);
        await _processor.HandleAsync(body, 1, CancellationToken.None);
        var record = Assert.Single(_runs.Records.Values);

        var result = await _processor.FailedAsync(
            body, HubSettings.WorkQueueMaxDeliveryCount, new TimeoutException("the store did not answer"), CancellationToken.None);

        Assert.Equal(HubOutcome.Acknowledged, result.Outcome);
        Assert.Equal(RunState.Preparing.ToString(), _runs.Records[record.id].state);
        Assert.Empty(_gate.Comments);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("""{"specversion":"1.0","type":"ReassessmentRequired","source":"/gatehouse/intake/reassessments","subject":"workitems/0/revisions/0","id":"reassessment-0001","time":"2026-11-18T19:00:00Z","data":{"workItemId":0,"revision":0,"reassessment":{"snapshotId":"snap-0123456789abcdef","mode":"preview","label":"ops-1/1"}}}""")]
    public async Task A_failed_message_that_names_no_run_of_an_assessment_ends_nothing(string body)
    {
        var result = await _processor.FailedAsync(
            body, HubSettings.WorkQueueMaxDeliveryCount, new TimeoutException("the store did not answer"), CancellationToken.None);

        Assert.Equal(HubOutcome.Acknowledged, result.Outcome);
        Assert.Empty(_runs.Records);
        Assert.Empty(_gate.Comments);
        Assert.Empty(_timeline.Docs);
    }

    // ---- The words ----

    [Fact]
    public void What_happened_at_the_last_try_is_said_by_its_kind_and_never_in_the_words_of_the_error()
    {
        Assert.Equal("a call to the model that judges failed with HTTP 404", FailureDesk.AtTheLastTry(new DeploymentGone()));
        Assert.Equal("a call to the model that judges failed with HTTP 429", FailureDesk.AtTheLastTry(new DeploymentGone(429)));
        // No answer came at all: the client library then gives the status 0.
        Assert.Equal(
            "a call to the model that judges got no answer",
            FailureDesk.AtTheLastTry(new ClientResultException("the connection was reset")));
        Assert.Equal(
            "the hub met an error of the kind HttpRequestException (HTTP 503)",
            FailureDesk.AtTheLastTry(new HttpRequestException("Prompt Shields answered 503: Tamarack", null, HttpStatusCode.ServiceUnavailable)));
        Assert.Equal(
            "the hub met an error of the kind HttpRequestException",
            FailureDesk.AtTheLastTry(new HttpRequestException("no route to host")));
        Assert.Equal(
            "the hub met an error of the kind InvalidOperationException",
            FailureDesk.AtTheLastTry(new InvalidOperationException("Azure DevOps refused to comment on work item 5: 400 Tamarack Shelf Sorter")));
        Assert.Equal(
            "the hub met an error of the kind TaskCanceledException",
            FailureDesk.AtTheLastTry(new TaskCanceledException("the hub was stopped")));
    }

    [Fact]
    public void The_note_names_the_finding_work_items_the_run_had_made_and_says_what_becomes_of_them()
    {
        var made = new FindingItemsDoc(onBoard: true, [new FindingItemRef("f-1", 501), new FindingItemRef("f-2", 502)], []);

        var note = AssessmentSummary.DidNotEnd("run-1", 5, "the hub met an error of the kind TimeoutException", made);

        Assert.Contains("Its Finding work items (work items 501 to 502) stay under this card", note);
        Assert.Contains("The next assessment closes them.", note);
        // A run that made none says nothing of them.
        Assert.DoesNotContain(
            "Finding work items", AssessmentSummary.DidNotEnd("run-1", 5, "the hub met an error of the kind TimeoutException"));
        Assert.DoesNotContain(
            "Finding work items",
            AssessmentSummary.DidNotEnd("run-1", 5, "the hub met an error of the kind TimeoutException", new FindingItemsDoc(onBoard: false, [], [])));
    }

    [Fact]
    public void Every_word_that_is_put_into_the_note_is_encoded()
    {
        // The id of a run and the kind of an error come from code. Nothing is ever written on a
        // card as HTML all the same.
        var note = AssessmentSummary.DidNotEnd("run-<b>1</b>", 5, "the hub met an error of the kind <i>Odd</i> & new");

        Assert.Contains(WebUtility.HtmlEncode("run-<b>1</b>"), note);
        Assert.Contains(WebUtility.HtmlEncode("<i>Odd</i> & new"), note);
        Assert.DoesNotContain("<b>", note);
        Assert.DoesNotContain("<i>", note);
    }

    // ---- The worker, and what the words rest on ----

    [Fact]
    public void The_queue_worker_tells_the_processor_of_a_failed_delivery_before_it_abandons_the_message()
    {
        // The worker needs Service Bus, so no test runs it. Its text is held instead: the order
        // the helper of these tests follows is the order of the worker.
        var worker = File.ReadAllText(Path.Combine(RepoFiles.Root, "src", "Gatehouse.Hub", "WorkQueueWorker.cs"));
        var caught = worker[worker.IndexOf("catch (Exception exception)", StringComparison.Ordinal)..];

        var onTheTimeline = caught.IndexOf("await audit.RunFailedAsync(", StringComparison.Ordinal);
        var told = caught.IndexOf("await processor.FailedAsync(body, args.Message.DeliveryCount, exception, ", StringComparison.Ordinal);
        var abandoned = caught.IndexOf("await args.AbandonMessageAsync(", StringComparison.Ordinal);

        Assert.True(onTheTimeline >= 0, "the worker does not write a failure on the timeline");
        Assert.True(told > onTheTimeline, "the worker does not tell the processor of a failure after it wrote the failure on the timeline");
        Assert.True(abandoned > told, "the worker does not abandon the message after it told the processor of the failure");

        // What the processor does then must never stop the abandon: it stands in a try of its own.
        var between = caught[told..abandoned];
        Assert.Contains("catch (Exception", between);
        Assert.DoesNotContain("return;", between);
    }

    [Fact]
    public void Only_the_judge_speaks_through_the_client_library_whose_error_is_read_as_a_call_to_the_model()
    {
        // FailureDesk reads a ClientResultException as a call to the model that judges. That is
        // true while the judge is the only client of the hub that comes from that library.
        var users = Directory.GetFiles(Path.Combine(RepoFiles.Root, "src", "Gatehouse.Hub"), "*.cs")
            .Where(file => File.ReadAllText(file).Contains("System.ClientModel", StringComparison.Ordinal))
            .Select(file => Path.GetFileName(file)!)
            .Order(StringComparer.Ordinal)
            .ToArray();

        Assert.Equal(["FailureDesk.cs", "Judge.cs", "RateLimitRetry.cs"], users);
    }
}

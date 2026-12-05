using Gatehouse.Core;
using Gatehouse.Intake;
using Xunit;

namespace Gatehouse.Hub.Tests;

public class AuditProcessorTests
{
    private readonly FakeTraceabilityStore _traceability = new();
    private readonly AuditProcessor _processor;

    public AuditProcessorTests()
    {
        _processor = new AuditProcessor(_traceability);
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
    public async Task What_the_intake_publishes_lands_on_the_timeline()
    {
        var result = await _processor.HandleAsync(RealAssessmentEnvelope(), CancellationToken.None);

        Assert.Equal(AuditOutcome.Recorded, result.Outcome);
        var doc = Assert.Single(_traceability.Docs.Values);
        Assert.Equal("b7f4f097-cafe-43a2-8dd0-f762a14029fe", doc.id);
        Assert.Equal("3", doc.requirementId);
        Assert.Equal(3, doc.workItemId);
        Assert.Equal(2, doc.revision);
        Assert.Equal(1, doc.phase);
        Assert.Equal(EventTypes.AssessmentRequested, doc.type);
        Assert.Equal("/azuredevops/cloudagile-inc/Gatehouse", doc.source);
        Assert.Equal("workitems/3/revisions/2", doc.subject);
        Assert.Equal("R. Reviewer", doc.requestedBy!.name);
        Assert.Equal(TimelineDoc.TimelineDocType, doc.docType);
        Assert.NotNull(doc.occurredAt); // the envelope's own time attribute, not the projection clock
    }

    [Fact]
    public async Task An_evaluation_request_is_on_the_timeline_as_one_and_not_as_a_person_moving_a_card()
    {
        const string envelope =
            """
            {"specversion":"1.0","type":"AssessmentRequested","source":"/gatehouse/intake/evaluations",
             "subject":"workitems/3/revisions/0","id":"evaluation-0001","time":"2026-11-10T23:40:00Z",
             "data":{"workItemId":3,"revision":0,"phase":1,
                     "evaluation":{"promptVersion":"assessment-v9","snapshotId":"snap-candidate","label":"batch-12/1"}}}
            """;

        var result = await _processor.HandleAsync(envelope, CancellationToken.None);

        Assert.Equal(AuditOutcome.Recorded, result.Outcome);
        var doc = Assert.Single(_traceability.Docs.Values);
        Assert.Equal(TimelineDoc.KindEvent, doc.kind);
        Assert.Contains("An evaluation run was asked for (batch-12/1)", doc.reason);
        Assert.Contains("No person moved the card", doc.reason);
        Assert.Equal("batch-12/1", doc.facts!["evaluation"]);
        Assert.Equal("assessment-v9", doc.facts["promptVersion"]);
        Assert.Equal("snap-candidate", doc.facts["snapshotId"]);
        Assert.Null(doc.fromState);
        Assert.Null(doc.toState);
    }

    [Fact]
    public async Task What_the_intake_publishes_for_an_evaluation_lands_on_the_timeline_as_one()
    {
        var ask = new EvaluationAsk(3, "assessment-v9", "snap-0123456789abcdef", "batch-12/1", "ops workflow, run 7");

        var result = await _processor.HandleAsync(OutboundEvent.ForEvaluation(ask).ToEnvelopeJson(), CancellationToken.None);

        Assert.Equal(AuditOutcome.Recorded, result.Outcome);
        var doc = Assert.Single(_traceability.Docs.Values);
        Assert.Equal("evaluation-" + EvaluationAsks.RunId(ask), doc.id);
        Assert.Equal(EvaluationAsks.Source, doc.source);
        Assert.Equal("batch-12/1", doc.facts!["evaluation"]);
        Assert.Equal("ops workflow, run 7", doc.requestedBy!.name);
        Assert.Contains("No person moved the card", doc.reason);
    }

    [Fact]
    public async Task A_live_assessment_request_carries_no_evaluation_note()
    {
        await _processor.HandleAsync(RealAssessmentEnvelope(), CancellationToken.None);

        var doc = Assert.Single(_traceability.Docs.Values);
        Assert.Null(doc.facts);
        Assert.True(doc.reason is null || !doc.reason.Contains("evaluation"), doc.reason);
    }

    private static string MoveEnvelope(string fromState, string toState, string? commentSha256 = null, int? commentLength = null)
    {
        var notification = new ServiceHookNotification(
            Guid.NewGuid().ToString(), "workitem.updated", 4, 9, "AISystem", toState, fromState, null,
            "99999999-8888-7777-6666-555555555555", "R. Reviewer", "cloudagile-inc", "Gatehouse",
            commentSha256, commentLength);
        return OutboundEvent.Information(notification).ToEnvelopeJson();
    }

    [Fact]
    public async Task A_move_with_a_comment_records_where_the_reason_is_and_its_fingerprint_never_the_text()
    {
        var sha = new string('a', 64);

        await _processor.HandleAsync(MoveEnvelope("Awaiting approval", "Drafting", sha, 68), CancellationToken.None);

        var doc = Assert.Single(_traceability.Docs.Values);
        Assert.Contains("With a comment (68 characters) saved in revision 9", doc.reason);
        Assert.Equal(sha, doc.facts!["commentSha256"]);
        Assert.Equal("68", doc.facts["commentLength"]);
        Assert.Equal("9", doc.facts["commentRevision"]);
    }

    [Theory]
    [InlineData("Drafting", "Sent back from Awaiting approval to Drafting with no comment.")]
    [InlineData("New", "Sent back from Awaiting approval to New with no comment.")]
    [InlineData("Rejected", "Rejected with no comment.")]
    [InlineData("Approved", null)]
    public async Task A_move_out_of_awaiting_approval_without_a_comment_says_so(string toState, string? reason)
    {
        await _processor.HandleAsync(MoveEnvelope("Awaiting approval", toState), CancellationToken.None);

        var doc = Assert.Single(_traceability.Docs.Values);
        Assert.Equal(reason, doc.reason);
        Assert.Null(doc.facts);
    }

    [Fact]
    public async Task An_entry_of_a_change_on_the_board_says_what_kind_of_work_item_it_is_about()
    {
        // The timeline holds every change of a state in the project, of a card and of a finding
        // under it. An entry named its work item by a number alone (finding F26, 12 Nov 2026).
        await _processor.HandleAsync(RealAssessmentEnvelope(), CancellationToken.None);

        var doc = Assert.Single(_traceability.Docs.Values);
        Assert.Equal("AISystem", doc.workItemType);
        // The type is a part of its own: the facts of the entry are what they were.
        Assert.Null(doc.facts);
    }

    [Fact]
    public async Task An_entry_of_the_close_of_a_finding_says_that_it_is_a_finding()
    {
        var notification = new ServiceHookNotification(
            "c0ffee00-0000-4000-8000-000000000440", "workitem.updated", 440, 2, "Finding", "Closed", "New", null,
            "5405488e-ec43-4af8-9e58-7a2dd8caf450", "gatehouseid", "cloudagile-inc", "Gatehouse");

        await _processor.HandleAsync(OutboundEvent.Information(notification).ToEnvelopeJson(), CancellationToken.None);

        var doc = Assert.Single(_traceability.Docs.Values);
        Assert.Equal("Finding", doc.workItemType);
        Assert.Equal(("New", "Closed"), (doc.fromState, doc.toState));
    }

    [Fact]
    public async Task An_entry_of_an_event_that_names_no_type_holds_none()
    {
        // An event from before events said the type, and an event that comes from a door.
        var before = RealAssessmentEnvelope().Replace(",\"workItemType\":\"AISystem\"", string.Empty);
        Assert.DoesNotContain("workItemType", before);

        await _processor.HandleAsync(before, CancellationToken.None);

        Assert.Null(Assert.Single(_traceability.Docs.Values).workItemType);
    }

    [Fact]
    public async Task The_same_event_twice_writes_one_timeline_entry()
    {
        await _processor.HandleAsync(RealAssessmentEnvelope(), CancellationToken.None);
        var second = await _processor.HandleAsync(RealAssessmentEnvelope(), CancellationToken.None);

        Assert.Equal(AuditOutcome.Duplicate, second.Outcome);
        Assert.Single(_traceability.Docs);
    }

    [Fact]
    public async Task A_gate_approval_without_a_phase_is_recorded()
    {
        // audit-sub has no type filter: events the work processor only acknowledges
        // still belong on the timeline, phase and all other optionals included or not.
        var envelope = RealAssessmentEnvelope()
            .Replace(EventTypes.AssessmentRequested, EventTypes.GateApproved)
            .Replace("\"phase\":1,", string.Empty);

        var result = await _processor.HandleAsync(envelope, CancellationToken.None);

        Assert.Equal(AuditOutcome.Recorded, result.Outcome);
        var doc = Assert.Single(_traceability.Docs.Values);
        Assert.Equal(EventTypes.GateApproved, doc.type);
        Assert.Null(doc.phase);
    }

    [Fact]
    public async Task An_event_entry_records_its_kind_and_the_state_change_behind_it()
    {
        await _processor.HandleAsync(RealAssessmentEnvelope(), CancellationToken.None);

        var doc = Assert.Single(_traceability.Docs.Values);
        Assert.Equal(TimelineDoc.KindEvent, doc.kind);
        Assert.Equal("New", doc.fromState);
        Assert.Equal("Drafting", doc.toState);
    }

    [Fact]
    public async Task An_audit_only_state_change_lands_on_the_timeline_with_who_moved_it()
    {
        // The hub's own move to Awaiting approval comes back from Azure DevOps as a state
        // change no rule acts on; the Intake publishes it as StateChanged, audit only.
        var notification = new ServiceHookNotification(
            "c0ffee00-0000-4000-8000-000000000004",
            "workitem.updated",
            6,
            5,
            "AISystem",
            "Awaiting approval",
            "Drafting",
            1,
            "5405488e-ec43-4af8-9e58-7a2dd8caf450",
            "gatehouseid",
            "cloudagile-inc",
            "Gatehouse");

        var result = await _processor.HandleAsync(OutboundEvent.Information(notification).ToEnvelopeJson(), CancellationToken.None);

        Assert.Equal(AuditOutcome.Recorded, result.Outcome);
        var doc = Assert.Single(_traceability.Docs.Values);
        Assert.Equal(EventTypes.StateChanged, doc.type);
        Assert.Equal("Drafting", doc.fromState);
        Assert.Equal("Awaiting approval", doc.toState);
        Assert.Equal("gatehouseid", doc.requestedBy!.name);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("""{"specversion":"1.0"}""")]
    public async Task Garbage_is_refused_with_a_reason(string body)
    {
        var result = await _processor.HandleAsync(body, CancellationToken.None);

        Assert.Equal(AuditOutcome.Refused, result.Outcome);
        Assert.False(string.IsNullOrWhiteSpace(result.Detail));
        Assert.Empty(_traceability.Docs);
    }
}

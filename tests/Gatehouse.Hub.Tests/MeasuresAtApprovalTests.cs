using Gatehouse.Core;
using Gatehouse.Intake;
using Gatehouse.Standards;
using Xunit;

namespace Gatehouse.Hub.Tests;

/// <summary>
/// An approval is held against the measures of the organization as they are when the person
/// approves (essential outcomes 5 and 6B; 11 Nov 2026). An assessment holds the measures of
/// its day. When a measure that is for the system was added, changed or retired while the
/// assessment waited, the approval does not count: the card goes back to New, as it does when
/// the standards changed, and the next assessment holds the measures in force. Every event
/// goes through the hub processor, as in the tests of the decision desk.
/// </summary>
public class MeasuresAtApprovalTests
{
    private const long Card = 5;
    private const string Awaiting = "Awaiting approval";
    private const string Evidence = "https://gatehouseevidence.blob.core.windows.net/evidence/assessments/run-a-0123456789ab.json";
    private const string EvidenceSha = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";
    private const string Snapshot = "snap-9f210ede3e89db07";
    private const string Directive = "Directive on Automated Decision-Making";

    private static readonly HubOptions Options = new("assessment-v9", "0", "gatehouse-judge", Snapshot);
    private static readonly RequestedByDoc Reviewer = new("id-reviewer", "R. Reviewer");
    private static readonly DateTimeOffset MovedOn = new(2026, 11, 11, 20, 30, 0, TimeSpan.Zero);

    private static readonly Registration Registered = new(
        "Tamarack Study Room Booking Suspender", "Q. Operator", "Suspends a booking right after three missed bookings.", "Level II",
        Directive, "A staff member reviews every suspension.", WorkItemType: "AISystem");

    private static readonly Measure Accuracy =
        new("test-set-accuracy", "Accuracy on the test set", "model", "accuracy", "percent", 90m, null, 180, null, null, null, null);

    private static readonly Measure Gap =
        new("outcome-gap", "Gap in outcomes between two groups", "output", "fairness", "points", null, 5m, 90, null, null, null, null);

    private readonly FakeRunStore _runs = new();
    private readonly FakeTraceabilityStore _timeline = new();
    private readonly FakeWorkItemGate _gate = new(Registered);
    private readonly FakeSnapshots _standards = new();

    private HubProcessor Processor(MeasureCatalog? catalog, string pinned = Snapshot) => new(
        _runs, Options with { AssessmentSnapshotId = pinned }, new FakeAssessmentSpoke(), new HubAudit(_timeline), _gate,
        _ => Task.FromResult<IAssessmentStore>(_standards), catalog);

    private static MeasureOutcomeDoc Held(Measure measure, string result = "met") => new(
        "f-" + measure.Id, measure.Id, measure.Fingerprint(), measure.Title, measure.Kind, measure.Criterion, measure.Unit,
        measure.AtLeast, measure.AtMost, measure.MaxAgeDays, measure.MaxChange, measure.Supports, result, "why",
        null, null, null, null, null, null, null, null);

    /// <summary>A run whose assessment ended at revision 21 and waits for a person. It judged
    /// one clause of the Directive, and it held the measures of a catalog, or none when the
    /// catalog is null: a run of a build from before the hub held measures.</summary>
    private RunRecord Waiting(MeasureCatalog? heldAgainst, params MeasureOutcomeDoc[] outcomes)
    {
        var run = new RunRecord(
            "run-a", Card, 21, 1, "assessment-v9", RunState.DraftPendingApproval.ToString(), "evt-assess",
            new RequestedByDoc("id-owner", "O. Owner"), DateTimeOffset.UtcNow.AddMinutes(-5), DateTimeOffset.UtcNow.AddMinutes(-4),
            model: "gatehouse-judge", snapshotId: Snapshot, evidenceBlob: Evidence);
        run = run with
        {
            binding = ApprovalBinding.Of(run, Registered, null, Evidence, EvidenceSha, Snapshot),
            measures = heldAgainst is null ? null : new MeasuresDoc(heldAgainst.Id, outcomes, [], null),
            findings =
            [
                new FindingDoc("f1", "directive-on-automated-decision-making/6-3-1/v1", Directive, "6.3.1", "https://standards.invalid/6-3-1", "met", "", "high", "why", null),
            ],
            scope = [],
        };
        _runs.Records[run.id] = run;
        return run;
    }

    private void Moved(string to = "Approved", int revision = 23)
    {
        _gate.Save(Awaiting, FakeWorkItemGate.Hub, revision - 1, kind: "");
        _gate.Save(to, Reviewer, revision, on: MovedOn);
    }

    private static string Approval(int revision = 23, string delivery = "delivery-1")
    {
        var notification = new ServiceHookNotification(
            delivery, "workitem.updated", Card, revision, "AISystem", "Approved", Awaiting, null, "id-reviewer", "R. Reviewer", "cloudagile-inc", "Gatehouse");
        return OutboundEvent.From(notification, new TriggerRule("AISystem", "Approved", null, EventTypes.GateApproved, null)).ToEnvelopeJson();
    }

    private Task<HubResult> Approve(MeasureCatalog? catalog, string pinned = Snapshot, string delivery = "delivery-1") =>
        Processor(catalog, pinned).HandleAsync(Approval(delivery: delivery), CancellationToken.None);

    private void AssertApproved(HubResult result)
    {
        Assert.Equal(HubOutcome.Decided, result.Outcome);
        Assert.Equal(RunState.Approved.ToString(), _runs.Records["run-a"].state);
        Assert.Equal(DecisionDoc.Approved, _runs.Records["run-a"].decision?.kind);
        Assert.Empty(_gate.TakenBack);
        Assert.Equal("Approved", _gate.State);
        Assert.Empty(_timeline.Actions(HubActions.ApprovalVoid));
    }

    [Fact]
    public async Task An_approval_under_the_measures_the_assessment_held_counts()
    {
        var catalog = new MeasureCatalog([Accuracy, Gap]);
        Waiting(catalog, Held(Accuracy), Held(Gap, "not met"));
        Moved();

        AssertApproved(await Approve(catalog));
    }

    [Fact]
    public async Task A_threshold_changed_while_the_assessment_waited_voids_the_approval_and_the_card_goes_back_to_new()
    {
        var then = new MeasureCatalog([Accuracy, Gap]);
        var now = new MeasureCatalog([Accuracy with { AtLeast = 95m }, Gap]);
        Waiting(then, Held(Accuracy), Held(Gap));
        Moved();

        var result = await Approve(now);

        Assert.Equal(HubOutcome.DecisionVoid, result.Outcome);
        var why =
            $"The measures of the organization changed since this assessment was made: it was held against {then.Id}, and the measures are now {now.Id}. " +
            "For this system: 1 changed (test-set-accuracy). The assessment is about the measures as they were.";
        Assert.EndsWith(why, result.Detail);

        // The card is back at the beginning, by the hub, with the reason; the run can no longer be approved.
        Assert.Equal([("Approved", "New")], _gate.TakenBack);
        Assert.Equal("New", _gate.State);
        Assert.Contains(why.Replace("\"", "&quot;"), Assert.Single(_gate.Comments));
        Assert.Empty(_gate.Approvals);
        var run = _runs.Records["run-a"];
        Assert.Equal(RunState.Superseded.ToString(), run.state);
        Assert.Null(run.decision);

        var entry = Assert.Single(_timeline.Actions(HubActions.ApprovalVoid));
        Assert.Equal("run-a", entry.facts!["runId"]);
        Assert.Equal("New", entry.facts["backTo"]);
        Assert.Contains("For this system: 1 changed (test-set-accuracy).", entry.reason);
        Assert.Empty(_timeline.Actions(HubActions.ApprovalRecorded));
    }

    [Fact]
    public async Task A_new_measure_and_a_retired_one_void_the_approval_when_they_are_for_the_system()
    {
        var then = new MeasureCatalog([Accuracy, Gap]);
        var underTheClause = Gap with { Id = "under-the-clause", Supports = "directive-on-automated-decision-making/6-3-1" };
        Waiting(then, Held(Accuracy), Held(Gap));
        Moved();

        var result = await Approve(new MeasureCatalog([Accuracy, underTheClause]));

        Assert.Equal(HubOutcome.DecisionVoid, result.Outcome);
        Assert.Contains("For this system: 1 new (under-the-clause), 1 retired (outcome-gap).", result.Detail);
        Assert.Equal([("Approved", "New")], _gate.TakenBack);
    }

    [Theory]
    [InlineData("tier")]
    [InlineData("card")]
    public async Task A_new_measure_that_names_the_risk_tier_or_the_card_of_the_system_voids_the_approval(string by)
    {
        // The card is work item 5 and says Level II.
        var named = by == "tier"
            ? Gap with { Id = "for-level-two", RiskTiers = ["Level II", "Level III"] }
            : Gap with { Id = "for-card-five", Systems = [Card] };
        Waiting(new MeasureCatalog([Accuracy]), Held(Accuracy));
        Moved();

        var result = await Approve(new MeasureCatalog([Accuracy, named]));

        Assert.Equal(HubOutcome.DecisionVoid, result.Outcome);
        Assert.Contains($"For this system: 1 new ({named.Id}).", result.Detail);
    }

    [Fact]
    public async Task A_change_to_a_measure_that_is_not_for_the_system_leaves_the_approval_alone()
    {
        // One measure is for another card, one for another risk tier (the card says Level II), one
        // under an instrument the assessment did not judge. Each one changes while the assessment waits.
        var other = Gap with { Id = "for-card-nine", Systems = [9] };
        var lower = Gap with { Id = "for-level-one", RiskTiers = ["Level I"] };
        var elsewhere = Gap with { Id = "under-another-instrument", Supports = "ai-strategy/people" };
        var then = new MeasureCatalog([Accuracy, other, lower, elsewhere]);
        var now = new MeasureCatalog([Accuracy, other with { AtMost = 3m }, lower with { AtMost = 3m }, elsewhere with { AtMost = 3m }]);
        Waiting(then, Held(Accuracy), Held(other, "not applicable"), Held(lower, "not applicable"), Held(elsewhere, "not applicable"));
        Moved();

        AssertApproved(await Approve(now));
    }

    [Fact]
    public async Task An_assessment_from_before_measures_were_held_cannot_be_approved_when_a_measure_is_for_the_system()
    {
        Waiting(heldAgainst: null);
        Moved();
        var now = new MeasureCatalog([Accuracy]);

        var result = await Approve(now);

        Assert.Equal(HubOutcome.DecisionVoid, result.Outcome);
        Assert.EndsWith(
            $"The measures of the organization changed since this assessment was made: it was held against no measure, and the measures are now {now.Id}. " +
            "For this system: 1 new (test-set-accuracy). The assessment is about the measures as they were.",
            result.Detail);
        Assert.Equal([("Approved", "New")], _gate.TakenBack);
    }

    [Fact]
    public async Task An_assessment_from_before_measures_were_held_is_approved_when_no_measure_is_for_the_system()
    {
        Waiting(heldAgainst: null);
        Moved();

        AssertApproved(await Approve(new MeasureCatalog([Gap with { Systems = [9] }])));
    }

    [Fact]
    public async Task A_hub_that_was_given_no_catalog_does_not_look_at_the_measures()
    {
        Waiting(new MeasureCatalog([Accuracy]), Held(Accuracy));
        Moved();

        AssertApproved(await Approve(catalog: null));
    }

    [Fact]
    public async Task A_change_of_the_standards_is_named_before_a_change_of_the_measures()
    {
        const string newer = "snap-bbbbbbbbbbbbbbbb";
        RequirementChunk Clause(string body, int version) => new(
            $"directive-on-automated-decision-making/6-3-1/v{version}", Directive, "Directive > 6.3.1", version, body, "https://standards.invalid/6-3-1")
        {
            Role = Roles.Judge,
        };
        _standards.Snapshots[Snapshot] = [Clause("Test the data before production.", 1)];
        _standards.Snapshots[newer] = [Clause("Test the data before production and every year after.", 2)];
        Waiting(new MeasureCatalog([Accuracy]), Held(Accuracy));
        Moved();

        var result = await Approve(new MeasureCatalog([Accuracy with { AtLeast = 95m }]), pinned: newer);

        Assert.Equal(HubOutcome.DecisionVoid, result.Outcome);
        Assert.Contains("The standards changed since this assessment was made", result.Detail);
        Assert.DoesNotContain("The measures of the organization", result.Detail);
    }

    [Fact]
    public async Task The_same_void_approval_delivered_again_adds_nothing()
    {
        Waiting(new MeasureCatalog([Accuracy]), Held(Accuracy));
        Moved();
        var now = new MeasureCatalog([Accuracy with { AtLeast = 95m }]);

        await Approve(now);
        var again = await Approve(now, delivery: "delivery-1");

        Assert.Equal(HubOutcome.Duplicate, again.Outcome);
        Assert.Single(_gate.TakenBack);
        Assert.Single(_gate.Comments);
        Assert.Single(_timeline.Actions(HubActions.ApprovalVoid));
    }
}

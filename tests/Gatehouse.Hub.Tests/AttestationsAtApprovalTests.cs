using Gatehouse.Core;
using Gatehouse.Intake;
using Gatehouse.Standards;
using Xunit;

namespace Gatehouse.Hub.Tests;

/// <summary>
/// An approval is held against the attestations of the assessment as they stand on the day the
/// person approves (essential outcomes 4D and 5; 12 Nov 2026). An assessment shows the word of
/// a person with the last day it holds. When that day passed while the assessment waited, the
/// approval does not count: the card goes back to New, as it does when the standards or the
/// measures changed, and the next assessment says that the attestation ended. Every event goes
/// through the hub processor, as in the tests of the decision desk.
/// </summary>
public class AttestationsAtApprovalTests
{
    private const long Card = 5;
    private const string Awaiting = "Awaiting approval";
    private const string Evidence = "https://gatehouseevidence.blob.core.windows.net/evidence/assessments/run-a-0123456789ab.json";
    private const string EvidenceSha = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";
    private const string Snapshot = "snap-9f210ede3e89db07";
    private const string Directive = "Directive on Automated Decision-Making";
    private const string Legal = "directive-on-automated-decision-making/6-3-12/v1";

    private static readonly HubOptions Options = new("assessment-v9", "0", "gatehouse-judge", Snapshot);
    private static readonly RequestedByDoc Reviewer = new("id-reviewer", "R. Reviewer");
    private static readonly RequestedByDoc Owner = new("id-owner", "O. Owner");

    /// <summary>The card was approved at half past eight in the evening of 11 November 2026, UTC.</summary>
    private static readonly DateTimeOffset MovedOn = new(2026, 11, 11, 20, 30, 0, TimeSpan.Zero);

    private static readonly Registration Registered = new(
        "Tamarack Study Room Booking Suspender", "Q. Operator", "Suspends a booking right after three missed bookings.", "Level II",
        Directive, "A staff member reviews every suspension.", WorkItemType: "AISystem");

    private readonly FakeRunStore _runs = new();
    private readonly FakeTraceabilityStore _timeline = new();
    private readonly FakeWorkItemGate _gate = new(Registered);
    private readonly FakeSnapshots _standards = new();

    private HubProcessor Processor(MeasureCatalog? catalog = null) => new(
        _runs, Options, new FakeAssessmentSpoke(), new HubAudit(_timeline), _gate,
        _ => Task.FromResult<IAssessmentStore>(_standards), catalog);

    private static AttestationDoc Attested(string validUntil, string? notCounted = null, string requirement = Legal) => new(
        "a-" + validUntil, "legal.attestation.json", new string('f', 64), requirement,
        "Legal services were consulted from the concept stage.", validUntil, Owner, "aad", MovedOn.AddDays(-20), 20, "f1", notCounted);

    /// <summary>A run whose assessment ended at revision 21 and waits for a person, with the
    /// attestations it read, or none when the list is null: a run of a build from before.</summary>
    private RunRecord Waiting(params AttestationDoc[]? attestations)
    {
        var run = new RunRecord(
            "run-a", Card, 21, 1, "assessment-v9", RunState.DraftPendingApproval.ToString(), "evt-assess",
            Owner, MovedOn.AddDays(-9), MovedOn.AddDays(-9),
            model: "gatehouse-judge", snapshotId: Snapshot, evidenceBlob: Evidence);
        run = run with
        {
            binding = ApprovalBinding.Of(run, Registered, null, Evidence, EvidenceSha, Snapshot),
            attestations = attestations,
            findings =
            [
                new FindingDoc("f1", Legal, Directive, "6.3.12", "https://standards.invalid/6-3-12", "unable to determine", "", "low", "why", null),
            ],
            scope = [],
        };
        _runs.Records[run.id] = run;
        return run;
    }

    private void Moved(int revision = 23, DateTimeOffset? on = null)
    {
        _gate.Save(Awaiting, FakeWorkItemGate.Hub, revision - 1, kind: "");
        _gate.Save("Approved", Reviewer, revision, on: on ?? MovedOn);
    }

    private static string Approval(int revision = 23, string delivery = "delivery-1")
    {
        var notification = new ServiceHookNotification(
            delivery, "workitem.updated", Card, revision, "AISystem", "Approved", Awaiting, null, "id-reviewer", "R. Reviewer", "cloudagile-inc", "Gatehouse");
        return OutboundEvent.From(notification, new TriggerRule("AISystem", "Approved", null, EventTypes.GateApproved, null)).ToEnvelopeJson();
    }

    private Task<HubResult> Approve(MeasureCatalog? catalog = null) =>
        Processor(catalog).HandleAsync(Approval(), CancellationToken.None);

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
    public async Task An_approval_while_every_attestation_holds_counts()
    {
        Waiting(Attested("2027-05-11"));
        Moved();

        AssertApproved(await Approve());
    }

    [Fact]
    public async Task An_approval_on_the_last_day_of_an_attestation_counts()
    {
        Waiting(Attested("2026-11-11"));
        Moved();

        AssertApproved(await Approve());
    }

    [Fact]
    public async Task An_attestation_that_ended_while_the_assessment_waited_voids_the_approval_and_the_card_goes_back_to_new()
    {
        Waiting(Attested("2026-11-10"), Attested("2027-05-11", requirement: "directive-on-automated-decision-making/6-3-1/v1"));
        Moved();

        var result = await Approve();

        Assert.Equal(HubOutcome.DecisionVoid, result.Outcome);
        var why =
            "1 attestation(s) that this assessment showed as counting reached their last day before the card was approved on 2026-11-11: " +
            $"the one for {Legal} held until 2026-11-10. The assessment is about the word of a person as it stood. " +
            "To attest again, a person attaches the statement again to the card.";
        Assert.EndsWith(why, result.Detail);

        // The card is back at the beginning, by the hub, with the reason; the run can no longer be approved.
        Assert.Equal([("Approved", "New")], _gate.TakenBack);
        Assert.Equal("New", _gate.State);
        Assert.Contains(why, Assert.Single(_gate.Comments));
        Assert.Empty(_gate.Approvals);
        var run = _runs.Records["run-a"];
        Assert.Equal(RunState.Superseded.ToString(), run.state);
        Assert.Null(run.decision);

        var entry = Assert.Single(_timeline.Actions(HubActions.ApprovalVoid));
        Assert.Equal("run-a", entry.facts!["runId"]);
        Assert.Equal("New", entry.facts["backTo"]);
        Assert.Contains("held until 2026-11-10", entry.reason);
        Assert.Empty(_timeline.Actions(HubActions.ApprovalRecorded));
    }

    [Fact]
    public async Task The_day_of_an_approval_is_its_day_in_UTC()
    {
        Waiting(Attested("2026-11-11"));
        // Half past eleven at night on 11 November in Ottawa is 12 November in UTC: the last day has passed.
        Moved(on: new DateTimeOffset(2026, 11, 11, 23, 30, 0, TimeSpan.FromHours(-5)));

        var result = await Approve();

        Assert.Equal(HubOutcome.DecisionVoid, result.Outcome);
        Assert.Contains("before the card was approved on 2026-11-12", result.Detail);
    }

    [Fact]
    public async Task An_attestation_that_did_not_count_at_the_assessment_voids_nothing()
    {
        Waiting(Attested("2026-01-01", notCounted: "It held until 2026-01-01, and the system was assessed on 2026-11-02."));
        Moved();

        AssertApproved(await Approve());
    }

    [Fact]
    public async Task A_run_from_before_attestations_were_read_is_approved_as_before()
    {
        Waiting(null);
        Moved();

        AssertApproved(await Approve());
    }

    [Fact]
    public async Task A_change_of_the_measures_is_named_before_the_end_of_an_attestation()
    {
        var accuracy = new Measure("test-set-accuracy", "Accuracy on the test set", "model", "accuracy", "percent", 90m, null, 180, null, null, null, null);
        var run = Waiting(Attested("2026-11-10"));
        _runs.Records[run.id] = run with { measures = new MeasuresDoc(new MeasureCatalog([accuracy]).Id, [], [], null) };
        Moved();

        // The measure is new for the system since the assessment, and the attestation ended too.
        var result = await Approve(new MeasureCatalog([accuracy with { AtLeast = 95m }]));

        Assert.Equal(HubOutcome.DecisionVoid, result.Outcome);
        Assert.Contains("The measures of the organization changed since this assessment was made", result.Detail);
        Assert.DoesNotContain("attestation", result.Detail);
    }
}

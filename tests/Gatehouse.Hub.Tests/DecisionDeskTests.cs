using Gatehouse.Core;
using Gatehouse.Intake;
using Gatehouse.Standards;
using Xunit;

namespace Gatehouse.Hub.Tests;

/// <summary>
/// A person's decision on an assessment (essential outcome 5; 10 Nov 2026). Every event here is
/// built the way the Intake builds it from a service hook, and goes through the hub processor,
/// so the path from "a person moved the card" to "the approval is recorded" is one piece. The
/// card is a list of revisions, as Azure DevOps keeps it: the hub reads the decision from them.
/// </summary>
public class DecisionDeskTests
{
    private const long Card = 5;
    private const string Awaiting = "Awaiting approval";
    private const string Evidence = "https://gatehouseevidence.blob.core.windows.net/evidence/assessments/run-a-0123456789ab.json";
    private const string EvidenceSha = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";
    private const string Snapshot = "snap-9f210ede3e89db07";

    private static readonly HubOptions Options = new("assessment-v9", "0", "gatehouse-judge", Snapshot);
    private static readonly RequestedByDoc Reviewer = new("id-reviewer", "R. Reviewer");
    private static readonly DateTimeOffset MovedOn = new(2026, 11, 10, 14, 30, 0, TimeSpan.Zero);

    private static readonly Registration Registered = new(
        "Tamarack Card Eligibility Screener", "Q. Operator", "Scores library card applications.", "Level II",
        "Directive on Automated Decision-Making", "A staff member makes every refusal decision.", WorkItemType: "AISystem");

    private readonly FakeRunStore _runs = new();
    private readonly FakeTraceabilityStore _timeline = new();
    private readonly FakeWorkItemGate _gate = new(Registered);
    private readonly FakeSnapshots _standards = new();
    private readonly HubProcessor _processor;

    public DecisionDeskTests()
    {
        _processor = new HubProcessor(
            _runs, Options, new FakeAssessmentSpoke(), new HubAudit(_timeline), _gate,
            _ => Task.FromResult<IAssessmentStore>(_standards));
    }

    /// <summary>A run whose assessment ended at revision 21 and waits for a person.</summary>
    private RunRecord Waiting(
        string id = "run-a", bool bound = true, EvaluationDoc? evaluation = null, DateTimeOffset? createdAt = null,
        RunState state = RunState.DraftPendingApproval, string snapshot = Snapshot, int revision = 21)
    {
        var run = new RunRecord(
            id, Card, revision, 1, "assessment-v9", state.ToString(), "evt-assess",
            new RequestedByDoc("id-owner", "O. Owner"), createdAt ?? DateTimeOffset.UtcNow.AddMinutes(-5), DateTimeOffset.UtcNow.AddMinutes(-4),
            model: "gatehouse-judge", snapshotId: snapshot, evidenceBlob: Evidence, evaluation: evaluation);
        run = run with { binding = bound ? ApprovalBinding.Of(run, Registered, null, Evidence, EvidenceSha, snapshot) : null };
        _runs.Records[run.id] = run;
        return run;
    }

    /// <summary>The card as Azure DevOps holds it around one move: the hub left it in a state at
    /// the revision before, and a person moved it at the revision the event names.</summary>
    private void Moved(string to, string from = Awaiting, int revision = 23)
    {
        _gate.Save(from, FakeWorkItemGate.Hub, revision - 1, kind: "");
        _gate.Save(to, Reviewer, revision, on: MovedOn);
    }

    /// <summary>What the Intake publishes when a card moves. Who and from where are what the
    /// service hook said: the hub does not take its word for them.</summary>
    private static string Event(
        string to, string from = Awaiting, int revision = 23, string delivery = "delivery-1",
        string? byId = "id-reviewer", string? byName = "R. Reviewer")
    {
        var notification = new ServiceHookNotification(
            delivery, "workitem.updated", Card, revision, "AISystem", to, from, null, byId, byName, "cloudagile-inc", "Gatehouse");
        var rule = new TriggerRule("AISystem", to, null, to == "Approved" ? EventTypes.GateApproved : EventTypes.DraftRejected, null);
        return OutboundEvent.From(notification, rule).ToEnvelopeJson();
    }

    private Task<HubResult> Handle(string envelope) => _processor.HandleAsync(envelope, CancellationToken.None);

    private string StateOf(string runId) => _runs.Records[runId].state;

    [Fact]
    public async Task An_approval_from_awaiting_approval_is_recorded_with_who_when_and_the_hash()
    {
        var run = Waiting();
        Moved("Approved");

        var result = await Handle(Event("Approved"));

        Assert.Equal(HubOutcome.Decided, result.Outcome);
        var approved = _runs.Records[run.id];
        Assert.Equal(RunState.Approved.ToString(), approved.state);
        Assert.Equal(
            new DecisionDoc(DecisionDoc.Approved, Reviewer, MovedOn, "delivery-1", 23, run.binding!.approvalHash, "aad", onCard: true),
            approved.decision);

        // The card: its approval fields, the snapshot among them, with the comment, and no move.
        var fields = Assert.Single(_gate.Approvals);
        Assert.Equal(new ApprovalFields(run.id, "R. Reviewer", MovedOn, Evidence, Snapshot, 1), fields);
        Assert.Empty(_gate.TakenBack);
        Assert.Equal("Approved", _gate.State);

        var comment = Assert.Single(_gate.Comments);
        Assert.Contains("Gatehouse recorded this approval. R. Reviewer approved the assessment at revision 23, on 10 November 2026 14:30 UTC.", comment);
        Assert.Contains(run.binding.approvalHash, comment);
        Assert.Contains(Snapshot, comment);

        var entry = Assert.Single(_timeline.Actions(HubActions.ApprovalRecorded));
        Assert.Equal(run.id, entry.runId);
        Assert.Equal(RunState.Approved.ToString(), entry.toState);
        Assert.Equal("R. Reviewer", entry.facts!["decidedByName"]);
        Assert.Equal("id-reviewer", entry.facts["decidedById"]);
        Assert.Equal("aad", entry.facts["identityKind"]);
        Assert.Equal("23", entry.facts["decidedAtRevision"]);
        Assert.Equal("2026-11-10T14:30:00.0000000Z", entry.facts["decidedAt"]);
        Assert.Equal("delivery-1", entry.facts["eventId"]);
        Assert.Equal(run.binding.approvalHash, entry.facts["approvalHash"]);
        Assert.Equal(run.binding.registrationSha256, entry.facts["registrationSha256"]);
        Assert.Equal(EvidenceSha, entry.facts["evidenceSha256"]);
        Assert.Equal(Snapshot, entry.facts["snapshotId"]);
    }

    [Fact]
    public async Task Who_approved_and_from_where_is_read_from_the_card_and_not_from_the_event()
    {
        var run = Waiting();
        Moved("Approved");

        // The event names somebody else and no state it came from. The card knows better.
        var result = await Handle(Event("Approved", from: "New", byId: "id-other", byName: "Somebody Else"));

        Assert.Equal(HubOutcome.Decided, result.Outcome);
        Assert.Equal(Reviewer, _runs.Records[run.id].decision!.by);
        Assert.Equal("R. Reviewer", Assert.Single(_gate.Approvals).ApprovedBy);
        Assert.DoesNotContain("Somebody Else", Assert.Single(_gate.Comments));
    }

    [Theory]
    [InlineData(Awaiting, Awaiting)]    // the card never moved to Approved at that revision
    [InlineData("Approved", "Approved")] // the card was in Approved already: that revision is no move
    public async Task An_event_the_card_does_not_bear_out_is_refused_and_nothing_is_recorded(string before, string at)
    {
        var run = Waiting();
        _gate.Save(before, FakeWorkItemGate.Hub, 22);
        _gate.Save(at, Reviewer, 23);

        var result = await Handle(Event("Approved"));

        Assert.Equal(HubOutcome.Refused, result.Outcome);
        Assert.Contains("The card does not bear it out", result.Detail);
        Assert.Equal(RunState.DraftPendingApproval.ToString(), StateOf(run.id));
        Assert.Null(_runs.Records[run.id].decision);
        Assert.Empty(_gate.Approvals);
        Assert.Empty(_gate.Comments);
        Assert.Empty(_gate.TakenBack);
        Assert.Empty(_timeline.Docs);
    }

    [Fact]
    public async Task The_same_approval_delivered_twice_is_recorded_once()
    {
        Waiting();
        Moved("Approved");
        await Handle(Event("Approved"));

        var again = await Handle(Event("Approved"));

        Assert.Equal(HubOutcome.Duplicate, again.Outcome);
        Assert.Single(_gate.Approvals);
        Assert.Single(_gate.Comments);
        Assert.Single(_timeline.Actions(HubActions.ApprovalRecorded));
        Assert.Empty(_gate.TakenBack);
    }

    [Fact]
    public async Task The_same_move_reported_by_a_second_event_is_one_decision()
    {
        // Two events with two ids for one move of the card. Keyed by the event, the second would
        // find no run waiting and take a good approval back.
        var run = Waiting();
        Moved("Approved");
        await Handle(Event("Approved"));

        var second = await Handle(Event("Approved", delivery: "delivery-2"));

        Assert.Equal(HubOutcome.Duplicate, second.Outcome);
        Assert.Equal(RunState.Approved.ToString(), StateOf(run.id));
        Assert.Equal("delivery-1", _runs.Records[run.id].decision!.eventId);
        Assert.Empty(_gate.TakenBack);
        Assert.Equal("Approved", _gate.State);
        Assert.Single(_gate.Comments);
        Assert.Empty(_timeline.Actions(HubActions.ApprovalVoid));
    }

    [Fact]
    public async Task A_crash_after_the_decision_was_saved_is_finished_by_the_second_delivery()
    {
        // The first delivery saved the decision on the run and died before the timeline and the card.
        var run = Waiting();
        Moved("Approved");
        _runs.Records[run.id] = run with
        {
            state = RunState.Approved.ToString(),
            decision = new DecisionDoc(DecisionDoc.Approved, Reviewer, MovedOn, "delivery-1", 23, run.binding!.approvalHash, "aad"),
        };

        var result = await Handle(Event("Approved"));

        Assert.Equal(HubOutcome.Decided, result.Outcome);
        Assert.Single(_gate.Approvals);
        Assert.Single(_gate.Comments);
        Assert.Single(_timeline.Actions(HubActions.ApprovalRecorded));
        Assert.True(_runs.Records[run.id].decision!.onCard);

        var third = await Handle(Event("Approved"));
        Assert.Equal(HubOutcome.Duplicate, third.Outcome);
        Assert.Single(_gate.Approvals);
        Assert.Single(_gate.Comments);
    }

    [Theory]
    [InlineData("New")]
    [InlineData("Drafting")]
    [InlineData("Rejected")]
    public async Task An_approval_from_another_state_does_not_count_and_the_card_goes_back_to_awaiting_approval(string from)
    {
        var run = Waiting();
        Moved("Approved", from);

        // The event claims the right order. The card says where it really came from.
        var result = await Handle(Event("Approved", from: Awaiting));

        Assert.Equal(HubOutcome.DecisionVoid, result.Outcome);
        Assert.Equal(RunState.DraftPendingApproval.ToString(), StateOf(run.id)); // still there to be approved the right way
        Assert.Null(_runs.Records[run.id].decision);
        Assert.Equal([("Approved", Awaiting)], _gate.TakenBack);
        Assert.Equal(Awaiting, _gate.State);
        Assert.Empty(_gate.Approvals);
        var comment = Assert.Single(_gate.Comments);
        Assert.Contains("This approval does not count.", comment);
        Assert.Contains($"moved to Approved from {from}", comment);
        Assert.Contains($"Gatehouse moved the card back to {Awaiting}.", comment);
        Assert.Contains($"move the card from {Awaiting} to Approved", comment);
        var entry = Assert.Single(_timeline.Actions(HubActions.ApprovalVoid));
        Assert.Equal(Awaiting, entry.facts!["backTo"]);
        Assert.Equal(from, entry.facts["fromState"]);
        Assert.Equal(run.id, entry.facts["runId"]);
        Assert.Equal("R. Reviewer", entry.facts["decidedByName"]);
        Assert.Equal("23", entry.facts["decidedAtRevision"]);
    }

    [Fact]
    public async Task A_card_created_in_approved_is_not_an_approval()
    {
        // The rare path: a card saved for the first time straight into Approved. Revision 1 has
        // nothing before it.
        _gate.Save("Approved", Reviewer, 1);

        var result = await Handle(Event("Approved", revision: 1));

        Assert.Equal(HubOutcome.DecisionVoid, result.Outcome);
        Assert.Equal([("Approved", "New")], _gate.TakenBack);
        Assert.Contains("The card was created in Approved. An approval counts only from Awaiting approval", Assert.Single(_gate.Comments));
        Assert.Equal("", Assert.Single(_timeline.Actions(HubActions.ApprovalVoid)).facts!["fromState"]);
    }

    [Fact]
    public async Task After_an_approval_was_taken_back_the_same_run_is_approved_the_right_way()
    {
        var run = Waiting();
        Moved("Approved", "New");
        await Handle(Event("Approved"));                       // void: the card is back in Awaiting approval at revision 24
        _gate.Save("Approved", Reviewer, 25, on: MovedOn);     // the reviewer reads the findings and approves

        var result = await Handle(Event("Approved", revision: 25, delivery: "delivery-2"));

        Assert.Equal(HubOutcome.Decided, result.Outcome);
        Assert.Equal(RunState.Approved.ToString(), StateOf(run.id));
        Assert.Equal(25, _runs.Records[run.id].decision!.revision);
        Assert.Equal("Approved", _gate.State);
        Assert.Single(_gate.TakenBack);
    }

    [Theory]
    [InlineData("title")]
    [InlineData("owner")]
    [InlineData("intended use")]
    [InlineData("risk tier")]
    [InlineData("frameworks")]
    [InlineData("description")]
    public async Task An_approval_after_the_registration_changed_does_not_count_and_the_draft_is_superseded(string field)
    {
        var run = Waiting();
        Moved("Approved");
        _gate.Card = field switch
        {
            "title" => Registered with { Title = "Tamarack Card Screener" },
            "owner" => Registered with { Owner = "Someone Else" },
            "intended use" => Registered with { IntendedUse = "Refuses library card applications on its own." },
            "risk tier" => Registered with { RiskTier = "Level I" },
            "frameworks" => Registered with { Frameworks = "AI Strategy" },
            _ => Registered with { Description = "Nobody reviews a refusal." },
        };

        var result = await Handle(Event("Approved"));

        Assert.Equal(HubOutcome.DecisionVoid, result.Outcome);
        Assert.Equal(RunState.Superseded.ToString(), StateOf(run.id));
        Assert.Null(_runs.Records[run.id].decision);
        Assert.Equal([("Approved", "New")], _gate.TakenBack);
        Assert.Empty(_gate.Approvals);
        var comment = Assert.Single(_gate.Comments);
        Assert.Contains("revision 21 was assessed and revision 23 was approved", comment);
        Assert.Contains("move the card to Drafting", comment);
        var superseded = Assert.Single(_timeline.Actions(HubActions.RunStateChanged));
        Assert.Equal(RunState.Superseded.ToString(), superseded.toState);
        Assert.Equal(run.id, superseded.runId);
        // The record of the draft says why it can no longer be decided, in the words of the timeline.
        Assert.Equal(
            "It can no longer be approved: The registration was changed after it was assessed: revision 21 was assessed and revision 23 " +
            "was approved. The findings are about a text that is no longer the one on the card.",
            _runs.Records[run.id].stopped);
        Assert.Contains("it can no longer be approved: The registration was changed after it was assessed", superseded.reason);
    }

    [Fact]
    public async Task A_change_that_is_not_part_of_the_registration_does_not_void_an_approval()
    {
        Waiting();
        Moved("Approved");
        _gate.Card = Registered with { Tags = "reviewed; pilot" };

        var result = await Handle(Event("Approved"));

        Assert.Equal(HubOutcome.Decided, result.Outcome);
    }

    /// <summary>The snapshot an older assessment was made against, before the hub was pinned to another.</summary>
    private const string Earlier = "snap-aaaaaaaaaaaaaaaa";

    private static RequirementChunk Clause(string name, string role, string body, int version = 1) =>
        new($"directive-on-automated-decision-making/{name}/v{version}", "Directive on Automated Decision-Making",
            "Directive > " + name, version, body, "https://standards.invalid/" + name)
        {
            Role = role,
        };

    /// <summary>Two snapshots of the standards: the earlier one, and the one the hub is pinned to,
    /// in which one chunk has another text.</summary>
    private void Standards(string changed, string role)
    {
        RequirementChunk[] earlier =
        [
            Clause("5-1", Roles.Gate, "The directive applies to automated decision systems."),
            Clause("6-3-1", Roles.Judge, "Test the data before production."),
            Clause("1-1", Roles.Context, "This directive takes effect on a date."),
        ];
        _standards.Snapshots[Earlier] = earlier;
        _standards.Snapshots[Snapshot] =
            [.. earlier.Select(chunk => chunk.Name.EndsWith("/" + changed, StringComparison.Ordinal) ? Clause(changed, role, chunk.Body + " More words.", 2) : chunk)];
    }

    [Fact]
    public async Task An_assessment_made_against_the_pinned_snapshot_asks_the_standards_nothing()
    {
        Waiting();
        Moved("Approved");

        await Handle(Event("Approved"));

        Assert.Empty(_standards.Reads);
    }

    [Fact]
    public async Task An_approval_of_findings_about_standards_that_changed_for_the_system_does_not_count()
    {
        // The assessment waited while the hub was pinned to a newer snapshot, in which a clause
        // the assessment judged has another text.
        Standards("6-3-1", Roles.Judge);
        var run = Waiting(snapshot: Earlier);
        Moved("Approved");

        var result = await Handle(Event("Approved"));

        Assert.Equal(HubOutcome.DecisionVoid, result.Outcome);
        Assert.Equal(RunState.Superseded.ToString(), StateOf(run.id));
        Assert.Null(_runs.Records[run.id].decision);
        Assert.Equal([("Approved", "New")], _gate.TakenBack);
        Assert.Empty(_gate.Approvals);
        var comment = Assert.Single(_gate.Comments);
        Assert.Contains($"made against snapshot {Earlier}, and Gatehouse now assesses against {Snapshot}", comment);
        Assert.Contains("0 new, 1 changed and 0 retired", comment);
        Assert.Contains("move the card to Drafting", comment);
    }

    [Fact]
    public async Task An_assessment_made_against_another_snapshot_is_approved_when_nothing_it_reads_changed()
    {
        // Only a paragraph of context differs: an assessment of the system reads the same things.
        Standards("1-1", Roles.Context);
        var run = Waiting(snapshot: Earlier);
        Moved("Approved");

        var result = await Handle(Event("Approved"));

        Assert.Equal(HubOutcome.Decided, result.Outcome);
        Assert.Equal(RunState.Approved.ToString(), StateOf(run.id));
        Assert.Equal(Earlier, Assert.Single(_gate.Approvals).SnapshotId); // the snapshot the findings were made against
        Assert.Empty(_gate.TakenBack);
    }

    [Fact]
    public async Task An_assessment_whose_snapshot_cannot_be_compared_with_the_pinned_one_is_not_approved()
    {
        // The snapshot the assessment was made against is not in the standards database any more.
        Standards("1-1", Roles.Context);
        _standards.Snapshots.Remove(Earlier);
        var run = Waiting(snapshot: Earlier);
        Moved("Approved");

        var result = await Handle(Event("Approved"));

        Assert.Equal(HubOutcome.DecisionVoid, result.Outcome);
        Assert.Equal(RunState.Superseded.ToString(), StateOf(run.id));
        Assert.Contains("could not be compared for this system", Assert.Single(_gate.Comments));
        Assert.Equal([("Approved", "New")], _gate.TakenBack);
    }

    // ---- An instrument beside the five (essential outcome 4B; 11 Nov 2026) ----

    private const string Guide = "Guide on the use of generative AI";

    /// <summary>Two snapshots that differ only in the guide, and an assessment that waits, made
    /// against the earlier one, of a card whose frameworks field is the one given.</summary>
    private RunRecord WaitingWhileTheGuideChanged(string frameworks, bool pinnedHoldsTheGuide = true)
    {
        RequirementChunk OfGuide(string body, int version) => new(
            $"guide-on-the-use-of-generative-ai/quality/v{version}", Guide, "Guide > Quality", version, body, "https://standards.invalid/guide#quality")
        {
            Role = Roles.Judge,
        };
        Standards("1-1", Roles.Context);
        _standards.Snapshots[Earlier] = [.. _standards.Snapshots[Earlier], OfGuide("Generated content is reviewed.", 1)];
        if (pinnedHoldsTheGuide)
        {
            _standards.Snapshots[Snapshot] = [.. _standards.Snapshots[Snapshot], OfGuide("Generated content is reviewed by a person before it is used.", 2)];
        }

        var card = Registered with { Frameworks = frameworks };
        _gate.Card = card;
        var run = Waiting(snapshot: Earlier);
        run = run with { binding = ApprovalBinding.Of(run, card, null, Evidence, EvidenceSha, Earlier) };
        _runs.Records[run.id] = run;
        Moved("Approved");
        return run;
    }

    [Fact]
    public async Task A_change_in_an_instrument_beside_the_five_voids_the_approval_of_a_card_that_names_it()
    {
        var run = WaitingWhileTheGuideChanged("Directive on Automated Decision-Making; " + Guide);

        var result = await Handle(Event("Approved"));

        Assert.Equal(HubOutcome.DecisionVoid, result.Outcome);
        Assert.Equal(RunState.Superseded.ToString(), StateOf(run.id));
        Assert.Contains("0 new, 1 changed and 0 retired", Assert.Single(_gate.Comments));
        Assert.Equal([("Approved", "New")], _gate.TakenBack);
    }

    [Fact]
    public async Task A_change_in_an_instrument_beside_the_five_leaves_the_approval_of_a_card_that_does_not_name_it()
    {
        var run = WaitingWhileTheGuideChanged("Directive on Automated Decision-Making");

        var result = await Handle(Event("Approved"));

        Assert.Equal(HubOutcome.Decided, result.Outcome);
        Assert.Equal(RunState.Approved.ToString(), StateOf(run.id));
        Assert.Empty(_gate.TakenBack);
    }

    [Fact]
    public async Task An_approval_of_a_card_that_names_an_instrument_the_pinned_snapshot_does_not_hold_does_not_count()
    {
        // The guide was taken out of the standards while the assessment waited.
        var run = WaitingWhileTheGuideChanged("Directive on Automated Decision-Making; " + Guide, pinnedHoldsTheGuide: false);

        var result = await Handle(Event("Approved"));

        Assert.Equal(HubOutcome.DecisionVoid, result.Outcome);
        Assert.Equal(RunState.Superseded.ToString(), StateOf(run.id));
        var comment = Assert.Single(_gate.Comments);
        Assert.Contains("could not be compared for this system", comment);
        Assert.Contains("the standards do not hold: Guide on the use of generative AI.", comment);
    }

    [Fact]
    public async Task An_approval_with_no_assessment_waiting_does_not_count()
    {
        Moved("Approved");

        var result = await Handle(Event("Approved"));

        Assert.Equal(HubOutcome.DecisionVoid, result.Outcome);
        Assert.Equal([("Approved", "New")], _gate.TakenBack);
        Assert.Contains("No assessment of this card is waiting for a decision.", Assert.Single(_gate.Comments));
        Assert.Equal("", Assert.Single(_timeline.Actions(HubActions.ApprovalVoid)).facts!["runId"]);
    }

    [Fact]
    public async Task An_assessment_from_before_approvals_were_bound_cannot_be_approved()
    {
        var run = Waiting(bound: false);
        Moved("Approved");

        var result = await Handle(Event("Approved"));

        Assert.Equal(HubOutcome.DecisionVoid, result.Outcome);
        Assert.Equal(RunState.Superseded.ToString(), StateOf(run.id));
        Assert.Equal([("Approved", "New")], _gate.TakenBack);
        Assert.Contains("before approvals were bound to their content", Assert.Single(_gate.Comments));
    }

    [Fact]
    public async Task An_evaluation_run_is_never_the_run_a_decision_is_about()
    {
        var evaluation = Waiting(evaluation: new EvaluationDoc("ops-1/5/1"));
        Moved("Approved");

        var result = await Handle(Event("Approved"));

        Assert.Equal(HubOutcome.DecisionVoid, result.Outcome);
        Assert.Contains("No assessment of this card is waiting", Assert.Single(_gate.Comments));
        Assert.Equal(RunState.DraftPendingApproval.ToString(), StateOf(evaluation.id)); // and it is left alone
    }

    [Fact]
    public async Task The_newest_assessment_is_the_one_a_decision_is_about_and_an_older_draft_is_superseded()
    {
        Waiting("run-old", createdAt: DateTimeOffset.UtcNow.AddHours(-3));
        var newest = Waiting("run-new", createdAt: DateTimeOffset.UtcNow.AddMinutes(-2));
        Moved("Approved");

        var result = await Handle(Event("Approved"));

        Assert.Equal(HubOutcome.Decided, result.Outcome);
        Assert.Equal(newest.id, result.RunId);
        Assert.Equal(RunState.Approved.ToString(), StateOf("run-new"));
        Assert.Equal(RunState.Superseded.ToString(), StateOf("run-old"));
        Assert.Contains("run-new", Assert.Single(_timeline.Actions(HubActions.RunStateChanged)).reason);
        // The record of the older draft says why nobody can decide on it any more, and the
        // record of the run that was approved holds no such sentence (finding F21).
        Assert.Equal("A newer assessment of this card exists (run run-new).", _runs.Records["run-old"].stopped);
        Assert.Null(_runs.Records["run-new"].stopped);
    }

    [Fact]
    public async Task The_assessment_a_decision_is_about_is_the_one_of_the_latest_sending_whatever_the_clock_of_the_hub_says()
    {
        // The card was sent at revision 19 and again at revision 21, and the two events reached
        // the hub out of their order: the record of the earlier sending was made last. That run
        // ended as Superseded, because the card was sent again (spoke-design decision 38), and
        // the run of revision 21 waits. By the clock of the hub the run of revision 19 is the
        // newer record, and no assessment would wait (finding F29, 12 Nov 2026).
        var earlier = Waiting("run-earlier", revision: 19, createdAt: DateTimeOffset.UtcNow.AddMinutes(-2), state: RunState.Superseded);
        var latest = Waiting("run-latest", revision: 21, createdAt: DateTimeOffset.UtcNow.AddMinutes(-3));
        Moved("Approved");

        var result = await Handle(Event("Approved"));

        Assert.Equal(HubOutcome.Decided, result.Outcome);
        Assert.Equal(latest.id, result.RunId);
        Assert.Equal(RunState.Approved.ToString(), StateOf(latest.id));
        Assert.Equal(RunState.Superseded.ToString(), StateOf(earlier.id));
        Assert.Empty(_gate.TakenBack);
        Assert.Equal(latest.id, Assert.Single(_gate.Approvals).RunId);
        // The run of the earlier sending had ended already: nothing more is said about it.
        Assert.Empty(_timeline.Actions(HubActions.RunStateChanged));
    }

    [Fact]
    public async Task A_draft_of_an_earlier_sending_that_still_waits_is_superseded_whenever_its_record_was_made()
    {
        var earlier = Waiting("run-earlier", revision: 19, createdAt: DateTimeOffset.UtcNow.AddMinutes(-2));
        var latest = Waiting("run-latest", revision: 21, createdAt: DateTimeOffset.UtcNow.AddMinutes(-3));
        Moved("Approved");

        var result = await Handle(Event("Approved"));

        Assert.Equal(HubOutcome.Decided, result.Outcome);
        Assert.Equal(latest.id, result.RunId);
        Assert.Equal(RunState.Approved.ToString(), StateOf(latest.id));
        Assert.Equal(RunState.Superseded.ToString(), StateOf(earlier.id));
        Assert.Contains("run-latest", Assert.Single(_timeline.Actions(HubActions.RunStateChanged)).reason);
    }

    [Fact]
    public async Task A_rejection_is_about_the_assessment_of_the_latest_sending_too()
    {
        var earlier = Waiting("run-earlier", revision: 19, createdAt: DateTimeOffset.UtcNow.AddMinutes(-2), state: RunState.Superseded);
        var latest = Waiting("run-latest", revision: 21, createdAt: DateTimeOffset.UtcNow.AddMinutes(-3));
        Moved("Rejected");

        var result = await Handle(Event("Rejected"));

        Assert.Equal(HubOutcome.Decided, result.Outcome);
        Assert.Equal(latest.id, result.RunId);
        Assert.Equal(RunState.Rejected.ToString(), StateOf(latest.id));
        Assert.Equal(RunState.Superseded.ToString(), StateOf(earlier.id));
    }

    [Fact]
    public void The_runs_of_a_card_are_in_the_order_of_its_sendings_and_an_evaluation_run_is_not_among_them()
    {
        var day = new DateTimeOffset(2026, 11, 12, 21, 0, 0, TimeSpan.Zero);
        RunRecord Run(string id, int revision, int minute, EvaluationDoc? evaluation = null) => new(
            id, Card, revision, 1, "assessment-v9", "Superseded", "evt", null, day.AddMinutes(minute), day.AddMinutes(minute), evaluation: evaluation);

        var ordered = RunOrder.LatestFirst(
        [
            Run("run-b", 23, 40),
            Run("run-e", 25, 10),
            // Two runs of one sending: the one whose record was made last comes first.
            Run("run-c", 23, 50),
            Run("run-d", 25, 5),
            // Made at the same moment for the same revision: by their ids, the same way every time.
            Run("run-0", 21, 0), Run("run-a", 21, 0),
            // An evaluation run of the newest revision of all is never the assessment of a card.
            Run("run-z", 99, 59, new EvaluationDoc("ops-1/5/1")),
        ]);

        Assert.Equal(["run-e", "run-d", "run-c", "run-b", "run-a", "run-0"], ordered.Select(run => run.id));
    }

    [Theory]
    [InlineData(RunState.Approved)]
    [InlineData(RunState.Rejected)]
    [InlineData(RunState.Failed)]
    [InlineData(RunState.DecisionRequired)]
    public async Task An_older_draft_is_not_brought_back_when_the_newest_assessment_is_not_waiting(RunState newest)
    {
        // The older draft fits the card word for word, and is still not the one in front of anyone.
        Waiting("run-old", createdAt: DateTimeOffset.UtcNow.AddHours(-3));
        Waiting("run-new", createdAt: DateTimeOffset.UtcNow.AddMinutes(-2), state: newest);
        Moved("Approved");

        var result = await Handle(Event("Approved"));

        Assert.Equal(HubOutcome.DecisionVoid, result.Outcome);
        Assert.Contains("No assessment of this card is waiting", Assert.Single(_gate.Comments));
        Assert.Equal([("Approved", "New")], _gate.TakenBack);
        Assert.Equal(RunState.Superseded.ToString(), StateOf("run-old"));
        Assert.Equal(newest.ToString(), StateOf("run-new"));
        Assert.Empty(_gate.Approvals);
    }

    [Fact]
    public async Task Only_a_person_approves()
    {
        var run = Waiting();
        _gate.Save(Awaiting, FakeWorkItemGate.Hub, 22, kind: "");
        _gate.Save("Approved", FakeWorkItemGate.Hub, 23, kind: "");

        // The event says a person did it. The card says it was Gatehouse's own identity.
        var result = await Handle(Event("Approved"));

        Assert.Equal(HubOutcome.DecisionVoid, result.Outcome);
        Assert.Equal(RunState.DraftPendingApproval.ToString(), StateOf(run.id));
        Assert.Equal([("Approved", Awaiting)], _gate.TakenBack);
        Assert.Contains("Only a person approves.", Assert.Single(_gate.Comments));

        // The timeline names who the card names, not who the event named.
        var entry = Assert.Single(_timeline.Actions(HubActions.ApprovalVoid));
        Assert.Equal(FakeWorkItemGate.Hub, entry.requestedBy);
        Assert.Equal(HubAudit.Actor, entry.facts!["decidedByName"]);
    }

    [Theory]
    [InlineData("Approved")]
    [InlineData("Rejected")]
    public async Task A_run_that_was_decided_while_the_move_was_being_read_is_not_decided_again(string to)
    {
        // Between the read of the runs and the write of the decision, another decision lands on
        // the run. One worker handles one card, so this should not happen; if it does, the
        // record as it stands is kept and nothing is added.
        var run = Waiting();
        Moved(to);
        var other = new DecisionDoc(DecisionDoc.Rejected, new RequestedByDoc("id-other", "O. Other"), MovedOn, "delivery-0", 30, onCard: true);
        _runs.AfterRunsOf = () => _runs.Records[run.id] = _runs.Records[run.id] with { state = RunState.Rejected.ToString(), decision = other };

        var result = await Handle(Event(to));

        Assert.Equal(HubOutcome.Duplicate, result.Outcome);
        Assert.Equal(RunState.Rejected.ToString(), StateOf(run.id));
        Assert.Equal(other, _runs.Records[run.id].decision);
        Assert.Empty(_gate.Approvals);
        Assert.Empty(_gate.Comments);
        Assert.Empty(_timeline.Docs);
    }

    [Fact]
    public async Task An_approval_that_names_nobody_does_not_count()
    {
        Waiting();
        _gate.Save(Awaiting, FakeWorkItemGate.Hub, 22, kind: "");
        _gate.Save("Approved", null, 23);

        var result = await Handle(Event("Approved"));

        Assert.Equal(HubOutcome.DecisionVoid, result.Outcome);
        Assert.Contains("must name the person who made it", Assert.Single(_gate.Comments));
    }

    [Fact]
    public async Task A_void_approval_delivered_twice_says_so_once_and_takes_back_once()
    {
        Waiting();
        Moved("Approved", "New");
        await Handle(Event("Approved"));

        var again = await Handle(Event("Approved"));
        var byAnotherEvent = await Handle(Event("Approved", delivery: "delivery-2"));

        Assert.Equal(HubOutcome.Duplicate, again.Outcome);
        Assert.Equal(HubOutcome.Duplicate, byAnotherEvent.Outcome);
        Assert.Single(_gate.Comments);
        Assert.Single(_gate.TakenBack);
        Assert.Single(_timeline.Actions(HubActions.ApprovalVoid));
    }

    [Fact]
    public async Task A_crash_after_the_finding_was_written_is_finished_by_the_next_delivery()
    {
        // The first delivery wrote that the approval is void and died before it touched the card.
        Waiting();
        Moved("Approved", "New");
        var envelope = Event("Approved");
        await new HubAudit(_timeline).ApprovalVoidAsync(
            GatehouseEventParser.Parse(envelope).Event!, Reviewer, "aad", "New", null, "cut short", Awaiting, CancellationToken.None);

        var result = await Handle(envelope);

        Assert.Equal(HubOutcome.DecisionVoid, result.Outcome);
        Assert.Equal([("Approved", Awaiting)], _gate.TakenBack);
        Assert.Contains("This approval does not count.", Assert.Single(_gate.Comments));
        Assert.Single(_timeline.Actions(HubActions.ApprovalVoid));
    }

    [Fact]
    public async Task A_card_that_a_person_moved_on_is_not_pulled_back()
    {
        // The approval does not count, and by the time the hub reads it the card is in Drafting again.
        Waiting();
        Moved("Approved", "New");
        _gate.Save("Drafting", Reviewer, 24);

        var result = await Handle(Event("Approved"));

        Assert.Equal(HubOutcome.DecisionVoid, result.Outcome);
        Assert.Empty(_gate.TakenBack);
        Assert.Equal("Drafting", _gate.State);
        Assert.Contains("The card has changed since that move, so Gatehouse left it where it is.", Assert.Single(_gate.Comments));
    }

    [Fact]
    public async Task A_card_moved_away_and_back_is_not_pulled_back_and_the_later_move_is_judged_on_its_own()
    {
        // Revision 23: to Approved from New, which does not count. Before the hub reads that
        // event the reviewer puts the card in Awaiting approval (24) and approves again (25).
        // The card is in Approved when the first event is read, and it is another Approved.
        var run = Waiting();
        Moved("Approved", "New");
        _gate.Save(Awaiting, Reviewer, 24);
        _gate.Save("Approved", Reviewer, 25, on: MovedOn);

        var first = await Handle(Event("Approved"));

        Assert.Equal(HubOutcome.DecisionVoid, first.Outcome);
        Assert.Empty(_gate.TakenBack);
        Assert.Equal("Approved", _gate.State);
        Assert.Equal(RunState.DraftPendingApproval.ToString(), StateOf(run.id));

        var second = await Handle(Event("Approved", revision: 25, delivery: "delivery-2"));

        Assert.Equal(HubOutcome.Decided, second.Outcome);
        Assert.Equal(RunState.Approved.ToString(), StateOf(run.id));
        Assert.Equal("Approved", _gate.State);
        Assert.Empty(_gate.TakenBack);
    }

    [Fact]
    public async Task An_older_move_that_arrives_after_a_later_decision_changes_nothing()
    {
        Waiting();
        Moved("Approved", "New", revision: 23);
        _gate.Save(Awaiting, Reviewer, 24);
        _gate.Save("Approved", Reviewer, 25, on: MovedOn);
        await Handle(Event("Approved", revision: 25, delivery: "delivery-2"));

        var late = await Handle(Event("Approved", revision: 23, delivery: "delivery-1"));

        Assert.Equal(HubOutcome.Duplicate, late.Outcome);
        Assert.Empty(_gate.TakenBack);
        Assert.Single(_gate.Comments);
        Assert.Empty(_timeline.Actions(HubActions.ApprovalVoid));
    }

    [Fact]
    public async Task A_rejection_from_awaiting_approval_is_recorded()
    {
        var run = Waiting();
        Moved("Rejected");

        var result = await Handle(Event("Rejected"));

        Assert.Equal(HubOutcome.Decided, result.Outcome);
        var rejected = _runs.Records[run.id];
        Assert.Equal(RunState.Rejected.ToString(), rejected.state);
        Assert.Equal(new DecisionDoc(DecisionDoc.Rejected, Reviewer, MovedOn, "delivery-1", 23, null, "aad", onCard: true), rejected.decision);
        Assert.Empty(_gate.Approvals);  // no approval fields for a rejection
        Assert.Empty(_gate.TakenBack);
        Assert.Contains("Gatehouse recorded this rejection. R. Reviewer rejected", Assert.Single(_gate.Comments));
        Assert.Equal(RunState.Rejected.ToString(), Assert.Single(_timeline.Actions(HubActions.RejectionRecorded)).toState);

        var again = await Handle(Event("Rejected"));
        Assert.Equal(HubOutcome.Duplicate, again.Outcome);
        Assert.Single(_gate.Comments);
    }

    [Theory]
    [InlineData("New", true, false)]      // a run is waiting, and the card did not come from Awaiting approval
    [InlineData(Awaiting, false, false)]  // from the right state, and nothing is waiting
    [InlineData(Awaiting, true, true)]    // everything in place, and it was Gatehouse's own identity
    public async Task A_rejection_with_nothing_in_front_of_a_person_is_acknowledged(string from, bool waiting, bool byTheHub)
    {
        if (waiting)
        {
            Waiting();
        }

        _gate.Save(from, FakeWorkItemGate.Hub, 22, kind: "");
        _gate.Save("Rejected", byTheHub ? FakeWorkItemGate.Hub : Reviewer, 23);

        var result = await Handle(Event("Rejected"));

        Assert.Equal(HubOutcome.Acknowledged, result.Outcome);
        Assert.Empty(_gate.Comments);
        Assert.Empty(_timeline.Docs);
        Assert.All(_runs.Records.Values, run => Assert.Equal(RunState.DraftPendingApproval.ToString(), run.state));
    }

    [Fact]
    public async Task A_name_on_the_card_cannot_write_html_in_the_comment()
    {
        Waiting();
        _gate.Save(Awaiting, FakeWorkItemGate.Hub, 22, kind: "");
        _gate.Save("Approved", new RequestedByDoc("id-x", "<b>R</b> & Co"), 23, on: MovedOn);

        await Handle(Event("Approved"));

        var comment = Assert.Single(_gate.Comments);
        Assert.Contains("&lt;b&gt;R&lt;/b&gt; &amp; Co approved", comment);
        Assert.DoesNotContain("<b>R</b>", comment);
    }

    [Fact]
    public void The_binding_is_the_hash_core_makes_from_what_the_reviewer_sees()
    {
        var run = Waiting();

        var registration = ApprovalBinding.RegistrationSha256(Registered);
        Assert.Equal(registration, run.binding!.registrationSha256);
        Assert.Equal(EvidenceSha, run.binding.evidenceSha256);
        Assert.Equal(
            RunIdentity.ComputeApprovalHash(Evidence, 1, EvidenceSha, "assessment-v9", Snapshot, registration),
            run.binding.approvalHash);
        Assert.True(ApprovalBinding.Holds(run, Registered));
        Assert.False(ApprovalBinding.Holds(run with { snapshotId = "snap-0000000000000000" }, Registered));
        Assert.False(ApprovalBinding.Holds(run with { promptVersion = "assessment-v8" }, Registered));
        Assert.False(ApprovalBinding.Holds(run with { evidenceBlob = Evidence + "x" }, Registered));
        Assert.False(ApprovalBinding.Holds(run with { phase = 2 }, Registered));
        Assert.False(ApprovalBinding.Holds(run with { binding = run.binding with { evidenceSha256 = new string('0', 64) } }, Registered));
        Assert.False(ApprovalBinding.Holds(run with { binding = null }, Registered));
    }

    [Fact]
    public void The_query_for_the_runs_of_a_card_reads_what_a_decision_needs_and_not_the_findings()
    {
        // The files of the card are needed: an approval is bound to them (11 Nov 2026).
        foreach (var field in new[] { "id", "workItemId", "revision", "phase", "promptVersion", "state", "createdAt", "snapshotId", "evidenceBlob", "evaluation", "binding", "decision", "artefacts" })
        {
            Assert.Contains("c." + field + ",", CosmosRunStore.RunsOfQuery.Replace(" FROM", ", FROM"));
        }

        Assert.DoesNotContain("c.findings", CosmosRunStore.RunsOfQuery);
        // Nor the work items of the findings: the desk that reads the reviewed results reads the
        // whole record of the one run it needs.
        Assert.DoesNotContain("c.findingItems", CosmosRunStore.RunsOfQuery);
        Assert.DoesNotContain("*", CosmosRunStore.RunsOfQuery);
        Assert.Contains("WHERE c.workItemId = @workItemId", CosmosRunStore.RunsOfQuery);
    }

    [Fact]
    public void The_fake_of_the_run_store_lists_a_run_with_the_parts_the_query_names_and_no_other()
    {
        var whole = new RunRecord(
            "run-1", 5, 2, 1, "assessment-v9", "Approved", "evt-1", new RequestedByDoc("id", "N. Name"),
            DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch, "model", "snap-1",
            [new FindingDoc("f", "r", "i", "t", "c", "met", "e", "high", "x", null)], UsageDoc.None, "blob", new EvaluationDoc("label"),
            [], new ApprovalBindingDoc("r", "e", "a", "f"), new DecisionDoc(DecisionDoc.Approved, null, DateTimeOffset.UnixEpoch, "evt-2", 3),
            new ReassessmentDoc("preview", "label", null, []), new FindingItemsDoc(true, [], []),
            [new ArtefactDoc("id", "a.txt", 1, "sha", "copy", null, null, null, null, null, null)],
            new MeasuresDoc("measures-0000000000000000", [], [], null), "21bb858",
            new DeletionDoc(5, DeletionModes.Preview, "label", null, null, [], []),
            [new AttestationDoc("id", "a.attestation.json", "sha", "i/r/v1", "s", "2027-01-01", null, null, null, null, null, null)],
            new ProvidedResultsDoc(5, "label", "door-2026-11-10-ffffffffffff.measures.json", "sha", 1, null, false, null),
            "It stopped because.");

        var listed = FakeRunStore.AsListed(whole);

        // Every part of a record is either in the query and kept, or not in it and gone.
        foreach (var part in typeof(RunRecord).GetConstructors().Single().GetParameters())
        {
            var property = typeof(RunRecord).GetProperty(part.Name!)!;
            var inQuery = CosmosRunStore.RunsOfQuery.Replace(" FROM", ", FROM").Contains("c." + part.Name + ",", StringComparison.Ordinal);
            Assert.True(inQuery ? Equals(property.GetValue(whole), property.GetValue(listed)) : property.GetValue(listed) is null, part.Name);
            Assert.NotNull(property.GetValue(whole));
        }

        Assert.Null(listed.findings);
        Assert.Null(listed.findingItems);
        // The measures are in the evidence file, which the approval hash covers, so a decision
        // does not need them from the list.
        Assert.Null(listed.measures);
        // The commit of the hub is on the record of a run. A decision does not need it from the list.
        Assert.Null(listed.hubCommit);
        // The record of a deletion lives under work item id 0. The list of the runs of a card never holds one.
        Assert.Null(listed.deletion);
        // The attestations are in the evidence file, which the approval hash covers, and each is
        // a file of the card, which the approval is bound to. A decision does not need them from the list.
        Assert.Null(listed.attestations);
        // The record of a delivery of results lives under work item id 0, like the record of a deletion.
        Assert.Null(listed.provided);
        Assert.NotNull(listed.artefacts);
        Assert.NotNull(listed.binding);
    }

    [Fact]
    public void Every_action_of_the_hub_is_in_the_list_of_its_actions()
    {
        var named = typeof(HubActions).GetFields()
            .Where(field => field.IsLiteral && field.FieldType == typeof(string))
            .Select(field => (string)field.GetRawConstantValue()!)
            .ToArray();

        Assert.NotEmpty(named);
        Assert.All(named, action => Assert.Contains(action, HubActions.All));
    }
}

using Gatehouse.Core;
using Gatehouse.Intake;
using Gatehouse.Standards;
using Xunit;

namespace Gatehouse.Hub.Tests;

/// <summary>
/// A reviewer may give one finding another result, on its Finding work item, with a reason
/// (essential outcome 5: modify; 11 Nov 2026; spoke-design decision 27). When a person approves,
/// the hub reads those work items: the approval covers each such finding with the reviewer's
/// result, and the record names who gave it. The reason stays in Azure DevOps; the record and the
/// timeline keep its fingerprint. A reviewed result that cannot be recorded as an override stops
/// the approval, and the card goes back in front of the reviewer.
/// </summary>
public class ReviewedResultTests
{
    private const long Card = 5;
    private const string Awaiting = "Awaiting approval";
    private const string Evidence = "https://gatehouseevidence.blob.core.windows.net/evidence/assessments/run-a-0123456789ab.json";
    private const string EvidenceSha = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";
    private const string Snapshot = "snap-9f210ede3e89db07";
    private const string Reason = "The notice is on the returns desk since March; I saw it myself.";

    private static readonly HubOptions Options = new("assessment-v9", "0", "gatehouse-judge", Snapshot);
    private static readonly RequestedByDoc Approver = new("id-reviewer", "R. Reviewer");
    private static readonly RequestedByDoc Specialist = new("id-specialist", "S. Specialist");
    private static readonly RequestedByDoc Editor = new("id-editor", "E. Editor");
    private static readonly DateTimeOffset MovedOn = new(2026, 11, 10, 14, 30, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset ReviewedOn = new(2026, 11, 10, 13, 5, 0, TimeSpan.Zero);

    private static readonly Registration Registered = new(
        "Tamarack Card Eligibility Screener", "Q. Operator", "Scores library card applications.", "Level II",
        "Directive on Automated Decision-Making", "A staff member makes every refusal decision.", WorkItemType: "AISystem");

    private static readonly FindingDoc Notice = new(
        "finding-notice", "directive-on-automated-decision-making/6-2-1/v1", "Directive on Automated Decision-Making",
        "Directive on Automated Decision-Making > 6.2 Transparency > 6.2.1", "https://standards.invalid/directive#6-2-1",
        FindingResults.NotMet, "", "medium", "The registration names no notice.", null);

    private static readonly FindingDoc Testing = new(
        "finding-testing", "directive-on-automated-decision-making/6-3-1/v1", "Directive on Automated Decision-Making",
        "Directive on Automated Decision-Making > 6.3 Quality assurance > 6.3.1", "https://standards.invalid/directive#6-3-1",
        FindingResults.PartiallyMet, "", "medium", "Error rates are sampled, bias is not tested.", null);

    private static readonly FindingDoc Recourse = new(
        "finding-recourse", "directive-on-automated-decision-making/6-4-1/v1", "Directive on Automated Decision-Making",
        "Directive on Automated Decision-Making > 6.4 Recourse > 6.4.1", "https://standards.invalid/directive#6-4-1",
        FindingResults.Met, "\"A staff member makes every refusal decision.\"", "high", "A person decides.", null);

    private readonly FakeRunStore _runs = new();
    private readonly FakeTraceabilityStore _timeline = new();
    private readonly FakeWorkItemGate _gate = new(Registered);
    private readonly FakeSnapshots _standards = new();
    private readonly HubProcessor _processor;

    public ReviewedResultTests()
    {
        _processor = new HubProcessor(
            _runs, Options, new FakeAssessmentSpoke(), new HubAudit(_timeline), _gate,
            _ => Task.FromResult<IAssessmentStore>(_standards));
    }

    /// <summary>A run that waits for a person, with three findings, two of them as Finding work
    /// items under the card (500 for the notice, 501 for the testing).</summary>
    private RunRecord Waiting()
    {
        var run = new RunRecord(
            "run-a", Card, 21, 1, "assessment-v9", RunState.DraftPendingApproval.ToString(), "evt-assess",
            new RequestedByDoc("id-owner", "O. Owner"), DateTimeOffset.UtcNow.AddMinutes(-5), DateTimeOffset.UtcNow.AddMinutes(-4),
            model: "gatehouse-judge", snapshotId: Snapshot, evidenceBlob: Evidence, findings: [Notice, Testing, Recourse]);
        var items = new List<FindingItemRef>();
        foreach (var finding in new[] { Notice, Testing })
        {
            var id = _gate.CreateFindingItemAsync(Card, FindingDesk.Draft(run, finding, Evidence, placement: null), CancellationToken.None).Result;
            items.Add(new FindingItemRef(finding.findingId, id));
        }

        run = run with
        {
            binding = ApprovalBinding.Of(run, Registered, null, Evidence, EvidenceSha, Snapshot),
            findingItems = new FindingItemsDoc(onBoard: true, items, []),
        };
        _runs.Records[run.id] = run;
        return run;
    }

    private void Moved(string to, int revision = 23)
    {
        _gate.Save(Awaiting, FakeWorkItemGate.Hub, revision - 1, kind: "");
        _gate.Save(to, Approver, revision, on: MovedOn);
    }

    private static string Event(string to, int revision = 23, string delivery = "delivery-1")
    {
        var notification = new ServiceHookNotification(
            delivery, "workitem.updated", Card, revision, "AISystem", to, Awaiting, null, "id-reviewer", "R. Reviewer", "cloudagile-inc", "Gatehouse");
        var rule = new TriggerRule("AISystem", to, null, to == "Approved" ? EventTypes.GateApproved : EventTypes.DraftRejected, null);
        return OutboundEvent.From(notification, rule).ToEnvelopeJson();
    }

    private Task<HubResult> Handle(string envelope) => _processor.HandleAsync(envelope, CancellationToken.None);

    private async Task<HubResult> Approve()
    {
        Moved("Approved");
        return await Handle(Event("Approved"));
    }

    // ---- An override that counts ----

    [Fact]
    public async Task A_reviewed_result_with_a_reason_is_recorded_with_the_approval()
    {
        var run = Waiting();
        var revision = _gate.Review(500, FindingResults.Met, Reason, Specialist, ReviewedOn).Revision;

        var result = await Approve();

        Assert.Equal(HubOutcome.Decided, result.Outcome);
        var approved = _runs.Records[run.id];
        Assert.Equal(RunState.Approved.ToString(), approved.state);
        var reviewed = Assert.Single(approved.decision!.overrides!);
        Assert.Equal(
            new OverrideDoc(
                Notice.findingId, Notice.requirementId, Notice.title, 500, revision, FindingResults.NotMet, FindingResults.Met,
                Specialist, ReviewedOn, RunIdentity.Fingerprint(Reason), "aad", Specialist),
            reviewed);
        // The approval itself is what it was: by the person who moved the card, bound to the same hash.
        Assert.Equal(Approver, approved.decision.by);
        Assert.Equal(run.binding!.approvalHash, approved.decision.approvalHash);
    }

    [Fact]
    public async Task The_reason_is_kept_as_a_fingerprint_and_its_text_is_nowhere_in_what_the_hub_keeps_or_writes()
    {
        var run = Waiting();
        _gate.Review(500, FindingResults.Met, Reason, Specialist, ReviewedOn);

        await Approve();

        Assert.DoesNotContain("returns desk", System.Text.Json.JsonSerializer.Serialize(_runs.Records[run.id]));
        Assert.All(_timeline.Docs, entry => Assert.DoesNotContain("returns desk", System.Text.Json.JsonSerializer.Serialize(entry)));
        Assert.All(_gate.Comments, comment => Assert.DoesNotContain("returns desk", comment));
        Assert.All(_gate.Findings.SelectMany(finding => finding.Comments), comment => Assert.DoesNotContain("returns desk", comment));
    }

    [Fact]
    public async Task The_timeline_has_one_entry_for_the_finding_with_who_gave_the_result_and_the_approval_counts_it()
    {
        var run = Waiting();
        var revision = _gate.Review(500, FindingResults.Met, Reason, Specialist, ReviewedOn).Revision;

        await Approve();

        var entry = Assert.Single(_timeline.Actions(HubActions.FindingOverridden));
        Assert.Equal(run.id, entry.runId);
        Assert.Equal(Notice.findingId, entry.facts!["findingId"]);
        Assert.Equal(Notice.requirementId, entry.facts["requirementId"]);
        Assert.Equal(FindingResults.NotMet, entry.facts["assessedResult"]);
        Assert.Equal(FindingResults.Met, entry.facts["reviewedResult"]);
        Assert.Equal("id-specialist", entry.facts["reviewedById"]);
        Assert.Equal("S. Specialist", entry.facts["reviewedByName"]);
        Assert.Equal("aad", entry.facts["reviewedByKind"]);
        Assert.Equal("id-specialist", entry.facts["reasonById"]);
        Assert.Equal("S. Specialist", entry.facts["reasonByName"]);
        Assert.Equal("2026-11-10T13:05:00.0000000Z", entry.facts["reviewedAt"]);
        Assert.Equal("500", entry.facts["findingWorkItemId"]);
        Assert.Equal(revision.ToString(), entry.facts["findingWorkItemRevision"]);
        Assert.Equal(RunIdentity.Fingerprint(Reason), entry.facts["reasonSha256"]);
        Assert.Equal("R. Reviewer", entry.facts["approvedByName"]);
        Assert.Contains("S. Specialist gave the finding on directive-on-automated-decision-making/6-2-1/v1 the result met, where the assessment gave not met.", entry.reason);
        Assert.Contains("The reason is on Finding work item 500. R. Reviewer approved the assessment with it.", entry.reason);

        var recorded = Assert.Single(_timeline.Actions(HubActions.ApprovalRecorded));
        Assert.Equal("1", recorded.facts!["overrides"]);
        Assert.Contains("It covers 1 finding(s) with the result a reviewer gave in place of the assessment's.", recorded.reason);
    }

    [Fact]
    public async Task The_card_names_each_finding_that_was_changed_who_changed_it_and_where_the_reason_is()
    {
        Waiting();
        _gate.Review(500, FindingResults.Met, Reason, Specialist, ReviewedOn);

        await Approve();

        var comment = Assert.Single(_gate.Comments);
        Assert.Contains("Gatehouse recorded this approval. R. Reviewer approved the assessment at revision 23", comment);
        Assert.Contains("The approval covers 1 finding(s) with the result a reviewer gave in place of the assessment's:", comment);
        Assert.Contains(
            "<li>Directive on Automated Decision-Making &gt; 6.2 Transparency &gt; 6.2.1: not met became met, by S. Specialist " +
            "(Finding work item 500, where the reason is).</li>", comment);
    }

    [Fact]
    public async Task The_finding_work_item_says_that_its_reviewed_result_was_recorded_and_by_which_approval()
    {
        var run = Waiting();
        var item = _gate.Review(500, FindingResults.Met, Reason, Specialist, ReviewedOn);
        var revision = item.Revision;

        await Approve();

        var comment = Assert.Single(item.Comments);
        Assert.Contains("Gatehouse recorded this reviewed result. S. Specialist gave the result met where the assessment gave not met.", comment);
        Assert.Contains($"R. Reviewer approved the assessment of run {run.id} with it, on 10 November 2026 14:30 UTC.", comment);
        Assert.Contains($"The approval covers this work item as it stood at revision {revision}.", comment);
        Assert.DoesNotContain("last saved the reason", comment);
        Assert.Contains("A change made here after that is not part of the approval.", comment);
        Assert.Empty(_gate.Findings.Single(finding => finding.Id == 501).Comments);
    }

    [Fact]
    public async Task Two_findings_changed_by_two_people_are_two_overrides_in_the_order_of_the_record()
    {
        var run = Waiting();
        _gate.Review(501, FindingResults.Met, "Bias was tested in June.", Approver, ReviewedOn.AddMinutes(10));
        _gate.Review(500, FindingResults.NotApplicable, Reason, Specialist, ReviewedOn);

        await Approve();

        var overrides = _runs.Records[run.id].decision!.overrides!;
        Assert.Equal([Notice.findingId, Testing.findingId], overrides.Select(reviewed => reviewed.findingId));
        Assert.Equal([FindingResults.NotApplicable, FindingResults.Met], overrides.Select(reviewed => reviewed.to));
        Assert.Equal([Specialist, Approver], overrides.Select(reviewed => reviewed.by));
        Assert.Equal(2, _timeline.Actions(HubActions.FindingOverridden).Count);
        Assert.Equal("2", Assert.Single(_timeline.Actions(HubActions.ApprovalRecorded)).facts!["overrides"]);
        Assert.Contains("The approval covers 2 finding(s)", Assert.Single(_gate.Comments));
    }

    // ---- What is not an override ----

    [Fact]
    public async Task An_approval_with_no_reviewed_result_is_recorded_as_before_and_says_so()
    {
        var run = Waiting();

        var result = await Approve();

        Assert.Equal(HubOutcome.Decided, result.Outcome);
        Assert.Null(_runs.Records[run.id].decision!.overrides);
        Assert.Empty(_timeline.Actions(HubActions.FindingOverridden));
        Assert.Equal("0", Assert.Single(_timeline.Actions(HubActions.ApprovalRecorded)).facts!["overrides"]);
        Assert.DoesNotContain("The approval covers", Assert.Single(_gate.Comments));
        Assert.All(_gate.Findings, finding => Assert.Empty(finding.Comments));
    }

    [Fact]
    public async Task A_reviewed_result_that_is_the_assessments_own_is_agreement_and_adds_nothing()
    {
        var run = Waiting();
        _gate.Review(500, FindingResults.NotMet, "", Specialist, ReviewedOn);
        _gate.Review(501, FindingResults.PartiallyMet, "I agree.", Specialist, ReviewedOn);

        var result = await Approve();

        Assert.Equal(HubOutcome.Decided, result.Outcome);
        Assert.Null(_runs.Records[run.id].decision!.overrides);
        Assert.Empty(_timeline.Actions(HubActions.FindingOverridden));
    }

    [Fact]
    public async Task A_finding_work_item_that_is_no_longer_under_the_card_holds_no_review_the_hub_can_read()
    {
        var run = Waiting();
        _gate.Review(500, FindingResults.Met, Reason, Specialist, ReviewedOn);
        _gate.Findings.RemoveAll(finding => finding.Id == 500);

        var result = await Approve();

        Assert.Equal(HubOutcome.Decided, result.Outcome);
        Assert.Null(_runs.Records[run.id].decision!.overrides);
    }

    [Fact]
    public async Task A_run_whose_board_had_no_finding_type_is_approved_without_looking_for_reviews()
    {
        var run = Waiting();
        _runs.Records[run.id] = run with { findingItems = new FindingItemsDoc(onBoard: false, [], []) };
        var lists = _gate.FindingLists;

        var result = await Approve();

        Assert.Equal(HubOutcome.Decided, result.Outcome);
        Assert.Equal(lists, _gate.FindingLists);
    }

    [Fact]
    public async Task A_rejection_does_not_read_the_reviewed_results()
    {
        var run = Waiting();
        _gate.Review(500, FindingResults.Met, Reason, Specialist, ReviewedOn);
        var lists = _gate.FindingLists;
        Moved("Rejected");

        var result = await Handle(Event("Rejected"));

        Assert.Equal(HubOutcome.Decided, result.Outcome);
        Assert.Equal(RunState.Rejected.ToString(), _runs.Records[run.id].state);
        Assert.Null(_runs.Records[run.id].decision!.overrides);
        Assert.Equal(lists, _gate.FindingLists);
        Assert.Empty(_timeline.Actions(HubActions.FindingOverridden));
    }

    [Fact]
    public async Task An_approval_that_does_not_count_for_another_reason_does_not_read_the_reviewed_results()
    {
        Waiting();
        _gate.Review(500, FindingResults.Met, Reason, Specialist, ReviewedOn);
        var lists = _gate.FindingLists;
        // The registration was edited after it was assessed.
        _gate.Card = Registered with { IntendedUse = "Scores and refuses library card applications." };

        var result = await Approve();

        Assert.Equal(HubOutcome.DecisionVoid, result.Outcome);
        Assert.Equal(lists, _gate.FindingLists);
    }

    // ---- A reviewed result that stops the approval ----

    private async Task<string> Stopped(RunRecord run)
    {
        var result = await Approve();

        Assert.Equal(HubOutcome.DecisionVoid, result.Outcome);
        // The run still waits and still fits the card, so the card goes back in front of the reviewer.
        Assert.Equal(RunState.DraftPendingApproval.ToString(), _runs.Records[run.id].state);
        Assert.Null(_runs.Records[run.id].decision);
        Assert.Equal(("Approved", Awaiting), Assert.Single(_gate.TakenBack));
        Assert.Empty(_gate.Approvals);
        Assert.Empty(_timeline.Actions(HubActions.ApprovalRecorded));
        Assert.Empty(_timeline.Actions(HubActions.FindingOverridden));
        Assert.Single(_timeline.Actions(HubActions.ApprovalVoid));
        var comment = Assert.Single(_gate.Comments);
        Assert.Contains("This approval does not count.", comment);
        Assert.Contains($"Gatehouse moved the card back to {Awaiting}.", comment);
        return comment;
    }

    [Fact]
    public async Task A_reviewed_result_without_a_reason_stops_the_approval_and_the_card_names_the_work_item()
    {
        var run = Waiting();
        _gate.Review(500, FindingResults.Met, "", Specialist, ReviewedOn);

        var comment = await Stopped(run);

        Assert.Contains("Finding work item 500 holds the reviewed result &quot;met&quot; and no reason.", comment);
        Assert.Contains("Give it on that work item, or clear the reviewed result, and approve again.", comment);
    }

    [Fact]
    public async Task Once_the_reason_is_given_the_same_reviewer_can_approve_and_the_override_is_recorded()
    {
        var run = Waiting();
        _gate.Review(500, FindingResults.Met, "", Specialist, ReviewedOn);
        await Stopped(run);

        _gate.Review(500, FindingResults.Met, Reason, Specialist, ReviewedOn.AddHours(1));
        var at = _gate.Save("Approved", Approver, on: MovedOn.AddHours(2));
        var result = await Handle(Event("Approved", revision: at, delivery: "delivery-2"));

        Assert.Equal(HubOutcome.Decided, result.Outcome);
        Assert.Equal(RunState.Approved.ToString(), _runs.Records[run.id].state);
        Assert.Equal(RunIdentity.Fingerprint(Reason), Assert.Single(_runs.Records[run.id].decision!.overrides!).reasonSha256);
    }

    [Fact]
    public async Task A_reviewed_result_that_is_not_one_of_the_five_stops_the_approval_and_its_text_is_not_repeated()
    {
        var run = Waiting();
        _gate.Review(500, "fine by me, signed S.", Reason, Specialist, ReviewedOn);

        var comment = await Stopped(run);

        Assert.Contains("Finding work item 500 holds a reviewed result that is not one of the five results.", comment);
        Assert.DoesNotContain("fine by me", comment);
        Assert.All(_timeline.Docs, entry => Assert.DoesNotContain("fine by me", System.Text.Json.JsonSerializer.Serialize(entry)));
    }

    [Fact]
    public async Task A_reviewed_result_whose_history_names_nobody_stops_the_approval()
    {
        var run = Waiting();
        _gate.Review(500, FindingResults.Met, Reason, by: null, ReviewedOn);

        var comment = await Stopped(run);

        Assert.Contains("Finding work item 500 holds the reviewed result &quot;met&quot;, and its history does not name a person who gave it and its reason.", comment);
        Assert.Contains("Set the reviewed result and the reason again on that work item, and approve again.", comment);
    }

    [Fact]
    public async Task A_reviewed_result_set_by_gatehouses_own_identity_stops_the_approval()
    {
        var run = Waiting();
        _gate.Review(500, FindingResults.Met, Reason, FakeWorkItemGate.Hub, ReviewedOn);

        var comment = await Stopped(run);

        Assert.Contains("its history does not name a person who gave it", comment);
    }

    [Fact]
    public async Task A_work_item_that_no_longer_names_the_finding_it_was_made_for_stops_the_approval()
    {
        var run = Waiting();
        var item = _gate.Review(500, FindingResults.Met, Reason, Specialist, ReviewedOn);
        item.Draft = item.Draft with { FindingId = "finding-other" };

        var comment = await Stopped(run);

        Assert.Contains($"Finding work item 500 no longer names the finding of run {run.id} it was made for.", comment);
    }

    [Fact]
    public async Task A_work_item_that_names_another_run_stops_the_approval()
    {
        var run = Waiting();
        var item = _gate.Review(500, FindingResults.Met, Reason, Specialist, ReviewedOn);
        item.Draft = item.Draft with { RunId = "run-b" };

        var comment = await Stopped(run);

        Assert.Contains("no longer names the finding of run", comment);
    }

    // ---- A reason that someone else saved last ----

    [Fact]
    public async Task A_reason_that_someone_else_saved_last_is_recorded_with_both_names()
    {
        var run = Waiting();
        _gate.Review(500, FindingResults.Met, "The notice is on the desk", Specialist, ReviewedOn);
        var item = _gate.Findings[0].Save(Editor, ReviewedOn.AddMinutes(20), reason: Reason);

        await Approve();

        var reviewed = Assert.Single(_runs.Records[run.id].decision!.overrides!);
        Assert.Equal(Specialist, reviewed.by);
        Assert.Equal(ReviewedOn, reviewed.at);
        Assert.Equal(Editor, reviewed.reasonBy);
        Assert.True(reviewed.ReasonByAnother());
        Assert.Equal(RunIdentity.Fingerprint(Reason), reviewed.reasonSha256);

        var entry = Assert.Single(_timeline.Actions(HubActions.FindingOverridden));
        Assert.Equal("id-specialist", entry.facts!["reviewedById"]);
        Assert.Equal("id-editor", entry.facts["reasonById"]);
        Assert.Equal("E. Editor", entry.facts["reasonByName"]);
        Assert.Contains("The reason is on Finding work item 500, as E. Editor last saved it. R. Reviewer approved the assessment with it.", entry.reason);
        Assert.Contains(
            "not met became met, by S. Specialist, with the reason as E. Editor last saved it (Finding work item 500, where the reason is).",
            Assert.Single(_gate.Comments));
        Assert.Contains(
            "S. Specialist gave the result met where the assessment gave not met. E. Editor last saved the reason.",
            Assert.Single(item.Comments));
    }

    [Theory]
    [InlineData("id-specialist", "S. Specialist", false)]
    [InlineData("id-specialist", "Specialist, S.", false)]
    [InlineData("id-editor", "S. Specialist", true)]
    [InlineData(null, "S. Specialist", false)]
    [InlineData(null, "s. specialist", false)]
    [InlineData(null, "E. Editor", true)]
    public void Two_people_are_told_apart_by_the_id_when_both_have_one_and_by_the_name_otherwise(string? id, string name, bool another)
    {
        var reviewed = new OverrideDoc(
            "f", "r", "t", 500, 2, FindingResults.NotMet, FindingResults.Met, Specialist, ReviewedOn, "sha", "aad", new RequestedByDoc(id, name));

        Assert.Equal(another, reviewed.ReasonByAnother());
    }

    [Fact]
    public void An_override_from_before_the_reason_had_a_name_says_nothing_about_another_person()
    {
        var reviewed = new OverrideDoc("f", "r", "t", 500, 2, FindingResults.NotMet, FindingResults.Met, Specialist, ReviewedOn, "sha");

        Assert.False(reviewed.ReasonByAnother());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_reason_whose_history_names_no_person_stops_the_approval(bool byGatehouse)
    {
        var run = Waiting();
        _gate.Review(500, FindingResults.Met, "The notice is on the desk", Specialist, ReviewedOn);
        _gate.Findings[0].Save(byGatehouse ? FakeWorkItemGate.Hub : null, ReviewedOn.AddMinutes(20), reason: Reason);

        var comment = await Stopped(run);

        Assert.Contains("its history does not name a person who gave it and its reason", comment);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_result_whose_history_names_no_person_stops_the_approval_even_when_a_person_saved_the_reason(bool byGatehouse)
    {
        var run = Waiting();
        _gate.Review(500, FindingResults.Met, "The notice is on the desk", byGatehouse ? FakeWorkItemGate.Hub : null, ReviewedOn);
        _gate.Findings[0].Save(Editor, ReviewedOn.AddMinutes(20), reason: Reason);

        var comment = await Stopped(run);

        Assert.Contains("its history does not name a person who gave it and its reason", comment);
    }

    // ---- What stood when the card was approved ----

    [Fact]
    public async Task A_finding_that_was_not_changed_after_the_approval_is_read_once_and_not_read_back()
    {
        Waiting();
        _gate.Review(500, FindingResults.Met, Reason, Specialist, ReviewedOn);

        await Approve();

        Assert.Equal(0, _gate.AsOfReads);
    }

    [Fact]
    public async Task A_reviewed_result_given_after_the_card_was_approved_is_not_part_of_the_approval()
    {
        var run = Waiting();
        // The hub comes to the approval late, and meanwhile someone gave a result.
        _gate.Review(500, FindingResults.Met, Reason, Specialist, MovedOn.AddMinutes(2));

        var result = await Approve();

        Assert.Equal(HubOutcome.Decided, result.Outcome);
        Assert.Null(_runs.Records[run.id].decision!.overrides);
        Assert.Empty(_timeline.Actions(HubActions.FindingOverridden));
        Assert.DoesNotContain("The approval covers", Assert.Single(_gate.Comments));
        Assert.Equal(1, _gate.AsOfReads);
    }

    [Fact]
    public async Task A_reviewed_result_changed_after_the_card_was_approved_is_recorded_as_it_stood_at_the_approval()
    {
        var run = Waiting();
        var before = _gate.Review(500, FindingResults.Met, Reason, Specialist, ReviewedOn).Revision;
        _gate.Review(500, FindingResults.NotApplicable, "Changed my mind.", Approver, MovedOn.AddMinutes(2));

        await Approve();

        var reviewed = Assert.Single(_runs.Records[run.id].decision!.overrides!);
        Assert.Equal(FindingResults.Met, reviewed.to);
        Assert.Equal(Specialist, reviewed.by);
        Assert.Equal(before, reviewed.itemRevision);
        Assert.Equal(RunIdentity.Fingerprint(Reason), reviewed.reasonSha256);
        Assert.Contains($"The approval covers this work item as it stood at revision {before}.", _gate.Findings[0].Comments.Single());
    }

    [Fact]
    public async Task A_reviewed_result_cleared_after_the_card_was_approved_is_still_what_was_approved()
    {
        var run = Waiting();
        _gate.Review(500, FindingResults.Met, Reason, Specialist, ReviewedOn);
        _gate.Review(500, "", "", Specialist, MovedOn.AddMinutes(2));

        await Approve();

        Assert.Equal(FindingResults.Met, Assert.Single(_runs.Records[run.id].decision!.overrides!).to);
    }

    [Fact]
    public async Task A_reason_edited_after_the_card_was_approved_is_not_the_reason_that_was_approved()
    {
        var run = Waiting();
        _gate.Review(500, FindingResults.Met, Reason, Specialist, ReviewedOn);
        _gate.Findings[0].Save(Editor, MovedOn.AddMinutes(2), reason: "Another text altogether.");

        await Approve();

        var reviewed = Assert.Single(_runs.Records[run.id].decision!.overrides!);
        Assert.Equal(RunIdentity.Fingerprint(Reason), reviewed.reasonSha256);
        Assert.Equal(Specialist, reviewed.reasonBy);
        Assert.False(reviewed.ReasonByAnother());
    }

    [Fact]
    public async Task A_finding_that_its_owner_only_moved_after_the_approval_keeps_its_review_at_the_revision_that_was_approved()
    {
        var run = Waiting();
        var before = _gate.Review(500, FindingResults.Met, Reason, Specialist, ReviewedOn).Revision;
        _gate.Findings[0].Save(FakeWorkItemGate.FakeFinding.Owner, MovedOn.AddMinutes(2), state: "In remediation");
        _gate.Findings[1].Save(FakeWorkItemGate.FakeFinding.Owner, MovedOn.AddMinutes(3), state: "In remediation");

        var result = await Approve();

        Assert.Equal(HubOutcome.Decided, result.Outcome);
        var reviewed = Assert.Single(_runs.Records[run.id].decision!.overrides!);
        Assert.Equal((500L, before, FindingResults.Met), (reviewed.workItemId, reviewed.itemRevision, reviewed.to));
    }

    [Fact]
    public async Task A_change_made_at_the_very_moment_of_the_approval_is_part_of_it()
    {
        var run = Waiting();
        _gate.Review(500, FindingResults.Met, Reason, Specialist, MovedOn);

        await Approve();

        Assert.Single(_runs.Records[run.id].decision!.overrides!);
        Assert.Equal(0, _gate.AsOfReads);
    }

    [Fact]
    public async Task A_finding_whose_history_does_not_show_how_it_stood_at_the_approval_stops_the_approval()
    {
        var run = Waiting();
        // No revision of the work item carries a time the hub can read.
        var item = _gate.Findings[0];
        var held = item.History.Select(revision => revision with { On = null }).ToArray();
        item.History.Clear();
        item.History.AddRange(held);
        item.Save(Specialist, on: null, reviewed: FindingResults.Met, reason: Reason);

        var comment = await Stopped(run);

        Assert.Contains("Finding work item 500 cannot be read as it stood when the card was approved: its history does not show it.", comment);
        Assert.Contains("Check its reviewed result, and approve again.", comment);
    }

    [Fact]
    public async Task A_later_approval_covers_what_was_changed_after_the_first_one()
    {
        var run = Waiting();
        _gate.Review(500, FindingResults.Met, "", Specialist, ReviewedOn);
        await Stopped(run);
        // After the approval that did not count, the reviewer gives the reason and another result.
        _gate.Review(500, FindingResults.NotApplicable, Reason, Specialist, MovedOn.AddHours(1));

        var at = _gate.Save("Approved", Approver, on: MovedOn.AddHours(2));
        var result = await Handle(Event("Approved", revision: at, delivery: "delivery-2"));

        Assert.Equal(HubOutcome.Decided, result.Outcome);
        Assert.Equal(FindingResults.NotApplicable, Assert.Single(_runs.Records[run.id].decision!.overrides!).to);
    }

    // ---- The same move again ----

    [Fact]
    public async Task The_same_approval_reported_twice_reads_the_work_items_once_and_writes_nothing_twice()
    {
        var run = Waiting();
        var item = _gate.Review(500, FindingResults.Met, Reason, Specialist, ReviewedOn);
        await Approve();
        var lists = _gate.FindingLists;
        // A reviewer changes the work item after the approval: the record does not follow it.
        _gate.Review(500, FindingResults.NotApplicable, "Changed my mind.", Approver, MovedOn.AddMinutes(5));

        var again = await Handle(Event("Approved", delivery: "delivery-1-again"));

        Assert.Equal(HubOutcome.Duplicate, again.Outcome);
        Assert.Equal(lists, _gate.FindingLists);
        Assert.Equal(FindingResults.Met, Assert.Single(_runs.Records[run.id].decision!.overrides!).to);
        Assert.Single(_timeline.Actions(HubActions.FindingOverridden));
        Assert.Single(item.Comments);
        Assert.Single(_gate.Comments);
    }

    [Fact]
    public async Task A_delivery_that_was_cut_after_the_decision_was_saved_is_finished_from_the_record()
    {
        var run = Waiting();
        var item = _gate.Review(500, FindingResults.Met, Reason, Specialist, ReviewedOn);
        await Approve();
        // As if the first delivery had stopped right after the decision: nothing on the card yet.
        _runs.Records[run.id] = _runs.Records[run.id] with { decision = _runs.Records[run.id].decision! with { onCard = false } };
        _gate.Comments.Clear();
        item.Comments.Clear();
        _gate.Approvals.Clear();
        _gate.Review(500, FindingResults.NotApplicable, "Changed my mind.", Approver, MovedOn.AddMinutes(5));

        var again = await Handle(Event("Approved", delivery: "delivery-1-again"));

        Assert.Equal(HubOutcome.Decided, again.Outcome);
        Assert.Single(_gate.Approvals);
        // What is written is what was approved, not what the work item holds now.
        Assert.Contains("not met became met, by S. Specialist", Assert.Single(_gate.Comments));
        Assert.Contains("S. Specialist gave the result met", Assert.Single(item.Comments));
        Assert.True(_runs.Records[run.id].decision!.onCard);
    }
}

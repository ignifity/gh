using Gatehouse.Core;
using Gatehouse.Standards;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Gatehouse.Hub.Tests;

/// <summary>
/// A finding that needs a person is a work item under the card of its system (essential outcomes
/// 4D and 5; 11 Nov 2026; spoke-design decision 27). The hub makes them when an assessment ends,
/// before the card goes in front of a reviewer, each one once, and closes the ones of an earlier
/// assessment. A project without the Finding type is assessed as before.
/// </summary>
public class FindingItemsTests
{
    private const string Evidence = "https://gatehouseevidence.blob.core.windows.net/evidence/assessments/";

    private static readonly HubOptions Options = new("assessment-v1", "0", "gatehouse-judge", "snap-test");

    private static readonly Registration Registration = new(
        "Tamarack Shelf Sorter",
        "Q. Operator",
        "Sorts returned books onto shelving carts. Staff decide every referral.",
        "Level I",
        "AI Strategy",
        "Error rates are sampled quarterly by the registrar's office.");

    // Five requirements, one for each result. The judge answers by the word in the text.
    private static readonly IReadOnlyList<RequirementChunk> Chunks =
    [
        new("ai-strategy/adoption/v1", "AI Strategy", "Approach > Adoption", 1,
            "Uses of AI align with the stated approach (answer: met).", "https://standards.invalid/ai#adoption"),
        new("ai-strategy/notice/v1", "AI Strategy", "Approach > Notice", 1,
            "People are told that a tool takes part (answer: not met).", "https://standards.invalid/ai#notice"),
        new("ai-strategy/people/v1", "AI Strategy", "Approach > People", 1,
            "People remain accountable for decisions (answer: partially met).", "https://standards.invalid/ai#people"),
        new("ai-strategy/review/v1", "AI Strategy", "Approach > Review", 1,
            "An outside review was done (answer: unable to determine).", "https://standards.invalid/ai#review"),
        new("ai-strategy/weapons/v1", "AI Strategy", "Approach > Weapons", 1,
            "Uses in defence follow the defence rules (answer: not applicable).", "https://standards.invalid/ai#weapons"),
    ];

    private readonly FakeRunStore _runs = new();
    private readonly FakeWorkItemGate _gate = new(Registration);
    private readonly FakeEvidenceStore _evidence = new();
    private readonly FakeTraceabilityStore _timeline = new();

    private static JudgeAnswer ByTheWord(string user)
    {
        foreach (var result in new[] { "partially met", "not met", "unable to determine", "not applicable" })
        {
            if (user.Contains($"(answer: {result})", StringComparison.Ordinal))
            {
                return FakeJudge.Answer(result, "", "medium", $"The registration says nothing that settles it <{result}>.");
            }
        }

        return FakeJudge.Answer("met", "Staff decide every referral.", "high", "People stay in charge.");
    }

    private RunRecord NewRun(string promptVersion = "assessment-v1", EvaluationDoc? evaluation = null, int revision = 2)
    {
        var record = new RunRecord(
            RunIdentity.ComputeRunId(5, revision, 1, promptVersion), 5, revision, 1, promptVersion,
            "Preparing", "evt-" + revision, null, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow,
            model: "gatehouse-judge", snapshotId: "snap-test", evaluation: evaluation);
        _runs.Records[record.id] = record;
        return record;
    }

    private AssessmentSpoke Spoke(Func<string, JudgeAnswer>? judge = null) =>
        new(
            _runs, _gate, new FakeJudge(judge ?? ByTheWord), _evidence, new FakePromptShield(),
            _ => Task.FromResult<IAssessmentStore>(new FakeAssessmentStore(Chunks)),
            AssessmentPrompt.Parse(File.ReadAllText(Path.Combine(RepoFiles.Root, "prompts", "assessment-v1.md"))),
            Options, new HubAudit(_timeline), NullLogger<AssessmentSpoke>.Instance);

    private FakeWorkItemGate.FakeFinding ItemFor(string requirementId) =>
        _gate.Findings.Single(finding => finding.Draft.RequirementId == requirementId);

    // ---- Which findings, and what the work item holds ----

    [Fact]
    public async Task Each_finding_that_needs_a_person_is_a_work_item_and_a_finding_that_is_met_or_not_applicable_is_not()
    {
        var run = NewRun();

        await Spoke().AssessAsync(run, CancellationToken.None);

        Assert.Equal(
            ["ai-strategy/notice/v1", "ai-strategy/people/v1", "ai-strategy/review/v1"],
            _gate.Findings.Select(finding => finding.Draft.RequirementId).Order(StringComparer.Ordinal));
        Assert.All(_gate.Findings, finding => Assert.Equal("New", finding.State));
    }

    [Theory]
    [InlineData(FindingResults.NotMet, true)]
    [InlineData(FindingResults.PartiallyMet, true)]
    [InlineData(FindingResults.UnableToDetermine, true)]
    [InlineData(FindingResults.Met, false)]
    [InlineData(FindingResults.NotApplicable, false)]
    public void A_finding_needs_a_person_when_something_is_missing_or_could_not_be_told(string result, bool needs)
    {
        var finding = new FindingDoc("f", "r", "AI Strategy", "Title", "https://standards.invalid/x", result, "", "low", "Why.", null);

        Assert.Equal(needs, FindingDesk.NeedsAPerson(finding));
    }

    [Fact]
    public void The_findings_that_are_made_work_items_are_the_ones_that_need_a_person_each_once_and_no_other()
    {
        FindingDoc Of(string result, int number) => new(
            $"f-{number}", $"r-{number}", number % 2 == 0 ? "AI Strategy" : "Directive on Automated Decision-Making", $"Requirement {number}",
            "https://standards.invalid/x", result, "", number % 3 == 0 ? "high" : "low", "Why.", null);
        var findings = FindingResults.All.SelectMany((result, index) => new[] { Of(result, index), Of(result, index + 10) }).ToArray();

        var made = FindingDesk.InOrder(findings);

        Assert.Equal(
            findings.Where(FindingDesk.NeedsAPerson).Select(finding => finding.findingId).Order(StringComparer.Ordinal),
            made.Select(finding => finding.findingId).Order(StringComparer.Ordinal));
        Assert.Equal(6, made.Count);
        // What could not be told comes after what the card lists.
        Assert.Equal(
            [FindingResults.UnableToDetermine, FindingResults.UnableToDetermine],
            made.Skip(4).Select(finding => finding.result));
    }

    [Fact]
    public async Task The_work_item_names_its_run_its_finding_its_requirement_and_the_result_the_assessment_gave()
    {
        var run = NewRun();

        await Spoke().AssessAsync(run, CancellationToken.None);

        var saved = _runs.Records[run.id].findings!.Single(finding => finding.requirementId == "ai-strategy/notice/v1");
        var draft = ItemFor("ai-strategy/notice/v1").Draft;
        Assert.Equal(run.id, draft.RunId);
        Assert.Equal(saved.findingId, draft.FindingId);
        Assert.Equal("AI Strategy", draft.Instrument);
        Assert.Equal(FindingResults.NotMet, draft.Result);
        Assert.Equal(saved.confidence, draft.Confidence);
        Assert.Equal("Not met: Approach > Notice", draft.Title);
    }

    [Fact]
    public async Task The_description_shows_the_requirement_as_a_link_the_proof_the_reason_and_where_the_finding_is_kept()
    {
        var run = NewRun();

        await Spoke().AssessAsync(run, CancellationToken.None);

        var description = ItemFor("ai-strategy/notice/v1").Draft.DescriptionHtml;
        Assert.Contains("<b>Not met</b>, with ", description);
        Assert.Contains("AI Strategy: <a href=\"https://standards.invalid/ai#notice\">Approach &gt; Notice</a>", description);
        Assert.Contains("Evidence: the registration holds nothing to quote for this requirement.", description);
        Assert.Contains($"From the assessment of work item 5, run {run.id}.", description);
        Assert.Contains(Assert.Single(_evidence.Saved).Key, description);
        Assert.Contains("set Reviewed Result and give the reason in Override Reason", description);
        Assert.Contains("The reason is never sent to the AI.", description);
    }

    [Fact]
    public async Task What_the_model_wrote_is_shown_as_text_and_never_as_markup()
    {
        var run = NewRun();

        await Spoke().AssessAsync(run, CancellationToken.None);

        var description = ItemFor("ai-strategy/notice/v1").Draft.DescriptionHtml;
        Assert.Contains("Reason: The registration says nothing that settles it &lt;not met&gt;.", description);
        Assert.DoesNotContain("<not met>", description);
    }

    [Fact]
    public void A_citation_that_is_no_https_address_is_shown_as_the_title_alone()
    {
        var run = NewRun();
        var finding = new FindingDoc(
            "f-1", "ai-strategy/notice/v1", "AI Strategy", "Approach > Notice", "javascript:alert(1)",
            FindingResults.NotMet, "\"Staff decide.\"", "high", "Nobody is told.", "confidence lowered: no quote <of the text>");

        var draft = FindingDesk.Draft(run, finding, "evidence.json", placement: null);

        Assert.DoesNotContain("href", draft.DescriptionHtml);
        Assert.Contains("AI Strategy: Approach &gt; Notice", draft.DescriptionHtml);
        Assert.Contains("Evidence: &quot;Staff decide.&quot;", draft.DescriptionHtml);
        Assert.Contains("Changed by Gatehouse's own rules: confidence lowered: no quote &lt;of the text&gt;", draft.DescriptionHtml);
        Assert.Null(draft.AssignTo);
    }

    [Fact]
    public async Task The_findings_are_made_in_the_order_the_card_lists_them_with_the_ones_that_could_not_be_told_last()
    {
        var run = NewRun();

        await Spoke().AssessAsync(run, CancellationToken.None);

        Assert.Equal(
            [FindingResults.NotMet, FindingResults.PartiallyMet, FindingResults.UnableToDetermine],
            _gate.Findings.OrderBy(finding => finding.Id).Select(finding => finding.Draft.Result));
    }

    // ---- The owner ----

    [Fact]
    public async Task Each_finding_is_assigned_to_the_owner_the_card_names_and_the_card_is_asked_once()
    {
        var run = NewRun();

        await Spoke().AssessAsync(run, CancellationToken.None);

        Assert.All(_gate.Findings, finding => Assert.Equal("owner@tamarack.example", finding.Draft.AssignTo));
        Assert.Equal(1, _gate.PlacementReads);
    }

    [Fact]
    public async Task Each_finding_sits_in_the_area_of_its_card_so_who_may_see_the_system_may_see_its_findings()
    {
        var run = NewRun();
        _gate.AreaPath = "Gatehouse\\Restricted systems";

        await Spoke().AssessAsync(run, CancellationToken.None);

        Assert.Equal(3, _gate.Findings.Count);
        Assert.All(_gate.Findings, finding => Assert.Equal("Gatehouse\\Restricted systems", finding.Draft.AreaPath));
        Assert.Equal(1, _gate.PlacementReads);
    }

    [Fact]
    public async Task A_card_that_names_no_owner_gets_findings_that_nobody_is_assigned_to()
    {
        var run = NewRun();
        _gate.OwnerAccount = null;

        await Spoke().AssessAsync(run, CancellationToken.None);

        Assert.Equal(3, _gate.Findings.Count);
        Assert.All(_gate.Findings, finding => Assert.Null(finding.Draft.AssignTo));
        // The area is still the card's.
        Assert.All(_gate.Findings, finding => Assert.Equal("Gatehouse\\Tamarack Public Library", finding.Draft.AreaPath));
    }

    [Fact]
    public async Task The_owner_is_kept_nowhere_but_on_the_work_item()
    {
        var run = NewRun();

        await Spoke().AssessAsync(run, CancellationToken.None);

        Assert.DoesNotContain("owner@tamarack.example", System.Text.Json.JsonSerializer.Serialize(_runs.Records[run.id]));
        Assert.DoesNotContain("owner@tamarack.example", Assert.Single(_evidence.Saved).Value);
        Assert.All(_gate.Comments, comment => Assert.DoesNotContain("owner@tamarack.example", comment));
        Assert.All(_timeline.Docs, entry => Assert.DoesNotContain("owner@tamarack.example", System.Text.Json.JsonSerializer.Serialize(entry)));
    }

    // ---- The order of the writes, and what the record and the card say ----

    [Fact]
    public async Task The_findings_are_on_the_board_before_the_card_is_commented_and_before_it_is_moved()
    {
        var run = NewRun();
        var seen = new List<(int Comments, int Moves)>();
        _gate.OnFindingCreated = _ => seen.Add((_gate.Comments.Count, _gate.Moves));

        await Spoke().AssessAsync(run, CancellationToken.None);

        Assert.Equal(3, seen.Count);
        Assert.All(seen, at => Assert.Equal((0, 0), at));
        Assert.Single(_gate.Comments);
        Assert.Equal(1, _gate.Moves);
    }

    [Fact]
    public async Task The_run_record_says_which_work_item_holds_which_finding()
    {
        var run = NewRun();

        await Spoke().AssessAsync(run, CancellationToken.None);

        var made = _runs.Records[run.id].findingItems!;
        Assert.True(made.onBoard);
        Assert.Empty(made.closed);
        Assert.Equal(3, made.items.Count);
        Assert.All(made.items, item => Assert.Equal(item.findingId, _gate.Findings.Single(finding => finding.Id == item.workItemId).Draft.FindingId));
    }

    [Fact]
    public async Task The_card_says_how_many_findings_need_a_person_where_they_are_and_how_to_give_another_result()
    {
        var run = NewRun();

        await Spoke().AssessAsync(run, CancellationToken.None);

        var comment = Assert.Single(_gate.Comments);
        Assert.Contains("3 finding(s) need a person. Each one is a Finding work item under this card (work items 500 to 502)", comment);
        Assert.Contains("set Reviewed Result and Override Reason on its Finding work item before you approve", comment);
        Assert.Contains("The reason is never sent to the AI.", comment);
        Assert.DoesNotContain("has no Finding work item type", comment);
    }

    [Fact]
    public async Task The_timeline_says_how_many_findings_were_made_work_items_and_which()
    {
        var run = NewRun();

        await Spoke().AssessAsync(run, CancellationToken.None);

        var entry = Assert.Single(_timeline.Actions(HubActions.FindingItemsMade));
        Assert.Equal(run.id, entry.runId);
        Assert.Equal("3", entry.facts!["findingItems"]);
        Assert.Equal("500, 501, 502", entry.facts["workItemIds"]);
        Assert.Equal("", entry.facts["closedWorkItemIds"]);
        Assert.Contains("3 finding(s) of run", entry.reason);
        Assert.Empty(_timeline.Actions(HubActions.FindingItemsSkipped));
    }

    [Theory]
    [InlineData(new long[0], "none")]
    [InlineData(new long[] { 7 }, "work item 7")]
    [InlineData(new long[] { 9, 7, 8 }, "work items 7 to 9")]
    [InlineData(new long[] { 7, 9, 12 }, "work items 7, 9, 12")]
    [InlineData(new long[] { 7, 7, 8 }, "work items 7 to 8")]
    public void Work_item_ids_are_named_as_a_person_reads_them(long[] ids, string expected)
    {
        Assert.Equal(expected, AssessmentSummary.WorkItems(ids));
    }

    [Fact]
    public async Task An_assessment_where_nothing_needs_a_person_makes_no_work_item_and_the_card_does_not_speak_of_any()
    {
        var run = NewRun();

        await Spoke(_ => FakeJudge.Answer("met", "Staff decide every referral.", "high", "People stay in charge."))
            .AssessAsync(run, CancellationToken.None);

        Assert.Empty(_gate.Findings);
        Assert.Equal(0, _gate.PlacementReads);
        var made = _runs.Records[run.id].findingItems!;
        Assert.True(made.onBoard);
        Assert.Empty(made.items);
        var comment = Assert.Single(_gate.Comments);
        Assert.DoesNotContain("need a person", comment);
        Assert.DoesNotContain("Reviewed Result", comment);
    }

    // ---- A pass that is cut, and a pass that is repeated ----

    [Fact]
    public async Task A_pass_that_is_cut_while_the_findings_are_made_leaves_the_card_alone_and_the_next_pass_makes_only_what_is_missing()
    {
        var run = NewRun();
        _gate.FailCreate = 2;

        await Assert.ThrowsAsync<InvalidOperationException>(() => Spoke().AssessAsync(run, CancellationToken.None));
        Assert.Single(_gate.Findings);
        Assert.Empty(_gate.Comments);
        Assert.Equal(0, _gate.Moves);
        Assert.Null(_runs.Records[run.id].findingItems);

        await Spoke().AssessAsync(_runs.Records[run.id], CancellationToken.None);

        Assert.Equal(3, _gate.Findings.Count);
        Assert.Equal(3, _gate.Findings.Select(finding => finding.Draft.FindingId).Distinct().Count());
        Assert.Equal(3, _runs.Records[run.id].findingItems!.items.Count);
        Assert.Single(_gate.Comments);
        Assert.Equal(1, _gate.Moves);
    }

    [Fact]
    public async Task The_same_findings_again_make_nothing_twice()
    {
        var run = NewRun();
        await Spoke().AssessAsync(run, CancellationToken.None);
        var first = _runs.Records[run.id];
        var desk = new FindingDesk(_runs, _gate, new HubAudit(_timeline));

        var again = await desk.EnsureAsync(first, first.findings!, first.evidenceBlob!, CancellationToken.None);

        Assert.Equal(3, _gate.Findings.Count);
        Assert.Equal(first.findingItems!.items, again.items);
        Assert.Equal(1, _gate.PlacementReads); // nothing was made, so the card was not asked for its owner again
        Assert.Single(_timeline.Actions(HubActions.FindingItemsMade));
    }

    [Fact]
    public async Task Two_work_items_for_one_finding_left_by_a_cut_pass_count_as_the_first_one()
    {
        var run = NewRun();
        await Spoke().AssessAsync(run, CancellationToken.None);
        var first = _runs.Records[run.id];
        var twin = _gate.Findings[0];
        await _gate.CreateFindingItemAsync(5, twin.Draft, CancellationToken.None);

        var again = await new FindingDesk(_runs, _gate, new HubAudit(_timeline))
            .EnsureAsync(first, first.findings!, first.evidenceBlob!, CancellationToken.None);

        Assert.Equal(4, _gate.Findings.Count);
        Assert.Equal(twin.Id, again.items.Single(item => item.findingId == twin.Draft.FindingId).workItemId);
    }

    [Fact]
    public async Task A_work_item_whose_run_was_changed_by_hand_is_not_this_runs_finding_even_when_it_names_the_same_finding()
    {
        var run = NewRun();
        await Spoke().AssessAsync(run, CancellationToken.None);
        var first = _runs.Records[run.id];
        // Someone edited the run on one of the work items. It no longer says it belongs to this run.
        var edited = _gate.Findings[0];
        edited.Draft = edited.Draft with { RunId = "run-edited-by-hand" };

        var again = await new FindingDesk(_runs, _gate, new HubAudit(_timeline))
            .EnsureAsync(first, first.findings!, first.evidenceBlob!, CancellationToken.None);

        // The finding gets a work item that does name this run, and the record points at that one.
        var made = _gate.Findings.Single(finding => finding.Draft.FindingId == edited.Draft.FindingId && finding.Draft.RunId == run.id);
        Assert.NotEqual(edited.Id, made.Id);
        Assert.Equal(made.Id, again.items.Single(item => item.findingId == edited.Draft.FindingId).workItemId);
        // The edited one is a finding of another run now, so it is closed like one.
        Assert.Equal([edited.Id], _gate.ClosedFindings);
    }

    // ---- The findings of an earlier assessment ----

    [Fact]
    public async Task The_open_findings_of_an_earlier_assessment_are_closed_with_a_comment_that_says_why()
    {
        var earlier = NewRun(revision: 2);
        await Spoke().AssessAsync(earlier, CancellationToken.None);
        var old = _gate.Findings.Select(finding => finding.Id).ToArray();
        _gate.Findings[1].State = "In remediation";

        var run = NewRun(revision: 4);
        await Spoke().AssessAsync(run, CancellationToken.None);

        Assert.Equal(6, _gate.Findings.Count);
        Assert.Equal(old, _gate.ClosedFindings);
        Assert.All(_gate.Findings.Where(finding => old.Contains(finding.Id)), finding =>
        {
            Assert.Equal("Closed", finding.State);
            var comment = Assert.Single(finding.Comments);
            Assert.Contains($"Gatehouse closed this finding. A newer assessment of this system ended (run {run.id})", comment);
            Assert.Contains($"this finding is from run {earlier.id}", comment);
        });
        Assert.All(_gate.Findings.Where(finding => !old.Contains(finding.Id)), finding => Assert.Equal("New", finding.State));
    }

    [Fact]
    public async Task What_was_closed_is_on_the_record_on_the_timeline_and_on_the_card()
    {
        var earlier = NewRun(revision: 2);
        await Spoke().AssessAsync(earlier, CancellationToken.None);
        var run = NewRun(revision: 4);

        await Spoke().AssessAsync(run, CancellationToken.None);

        Assert.Equal([500, 501, 502], _runs.Records[run.id].findingItems!.closed);
        Assert.Equal([503, 504, 505], _runs.Records[run.id].findingItems!.items.Select(item => item.workItemId).Order());
        var entry = _timeline.Actions(HubActions.FindingItemsMade).Single(found => found.runId == run.id);
        Assert.Equal("500, 501, 502", entry.facts!["closedWorkItemIds"]);
        Assert.Contains("3 Finding work item(s) of earlier assessments of this system were closed", entry.reason);
        Assert.Contains("3 Finding work item(s) of earlier assessments of this system were closed: this assessment took their place.", _gate.Comments[^1]);
        // The record of the earlier run is as it was: its findings were not judged again.
        Assert.Empty(_runs.Records[earlier.id].findingItems!.closed);
    }

    [Fact]
    public async Task A_finding_a_person_already_closed_is_left_as_it_is()
    {
        var earlier = NewRun(revision: 2);
        await Spoke().AssessAsync(earlier, CancellationToken.None);
        _gate.Findings[0].State = "Closed";
        var run = NewRun(revision: 4);

        await Spoke().AssessAsync(run, CancellationToken.None);

        Assert.Equal([501, 502], _gate.ClosedFindings);
        Assert.Empty(_gate.Findings[0].Comments);
        Assert.Equal([501, 502], _runs.Records[run.id].findingItems!.closed);
    }

    [Fact]
    public async Task A_pass_that_is_cut_while_the_earlier_findings_are_closed_still_names_them_all_on_the_record()
    {
        var earlier = NewRun(revision: 2);
        await Spoke().AssessAsync(earlier, CancellationToken.None);
        var run = NewRun(revision: 4);
        await Spoke().AssessAsync(run, CancellationToken.None);
        // As if the first pass had closed one of the three and stopped: two are open again.
        var first = _runs.Records[run.id];
        _gate.Findings[1].State = "New";
        _gate.Findings[2].State = "New";
        _gate.ClosedFindings.Clear();

        var again = await new FindingDesk(_runs, _gate, new HubAudit(_timeline))
            .EnsureAsync(first, first.findings!, first.evidenceBlob!, CancellationToken.None);

        Assert.Equal([501, 502], _gate.ClosedFindings);
        Assert.Equal([500, 501, 502], again.closed);
    }

    [Fact]
    public async Task A_child_of_the_card_that_is_not_a_finding_is_never_touched()
    {
        var run = NewRun();
        var task = new FakeWorkItemGate.FakeFinding(77, new FindingItemDraft("A task", "", "run-other", "", "", "", "", ""), made: null) { Type = "Task" };
        _gate.Findings.Add(task);

        await Spoke().AssessAsync(run, CancellationToken.None);

        Assert.Equal("New", task.State);
        Assert.Empty(task.Comments);
        Assert.Empty(_gate.ClosedFindings);
    }

    // ---- Where no work item is made ----

    [Fact]
    public async Task A_project_without_the_finding_type_is_assessed_as_before_and_the_card_says_that_no_finding_is_a_work_item()
    {
        var run = NewRun();
        _gate.HasFindingType = false;

        var result = await Spoke().AssessAsync(run, CancellationToken.None);

        Assert.Equal(HubOutcome.Assessed, result.Outcome);
        Assert.Empty(_gate.Findings);
        Assert.Equal(0, _gate.FindingLists);
        Assert.Equal(0, _gate.PlacementReads);
        Assert.Equal(1, _gate.Moves);
        var comment = Assert.Single(_gate.Comments);
        Assert.Contains("This project has no Finding work item type, so no finding is a work item: the findings are in this comment and in the evidence file.", comment);
        Assert.DoesNotContain("Reviewed Result", comment);
        var made = _runs.Records[run.id].findingItems!;
        Assert.False(made.onBoard);
        Assert.Empty(made.items);
        var skipped = Assert.Single(_timeline.Actions(HubActions.FindingItemsSkipped));
        Assert.Equal("Finding", skipped.facts!["workItemType"]);
        Assert.Contains($"The project has no Finding work item type, so no finding of run {run.id} was made a work item.", skipped.reason);
        Assert.Empty(_timeline.Actions(HubActions.FindingItemsMade));
    }

    [Fact]
    public async Task An_evaluation_run_never_looks_at_the_board_for_findings()
    {
        var run = NewRun(evaluation: new EvaluationDoc("ops-1/5/1"));

        var result = await Spoke().AssessAsync(run, CancellationToken.None);

        Assert.Equal(HubOutcome.Assessed, result.Outcome);
        Assert.Equal(0, _gate.TypeChecks);
        Assert.Empty(_gate.Findings);
        Assert.Null(_runs.Records[run.id].findingItems);
        Assert.Empty(_timeline.Actions(HubActions.FindingItemsMade));
        Assert.Empty(_timeline.Actions(HubActions.FindingItemsSkipped));
    }

    [Fact]
    public async Task A_card_that_left_drafting_still_has_its_findings_as_work_items_and_the_next_assessment_closes_them()
    {
        var run = NewRun();
        _gate.FoundIn = "New";

        var result = await Spoke().AssessAsync(run, CancellationToken.None);

        Assert.Equal(HubOutcome.NotShown, result.Outcome);
        Assert.Equal(3, _gate.Findings.Count);
        Assert.Equal(3, _runs.Records[run.id].findingItems!.items.Count);
        // The card says what becomes of them: nobody is left to wonder whether a reviewed result counts.
        var notShown = _gate.Comments[^1];
        Assert.Contains("This assessment is not in front of a reviewer.", notShown);
        Assert.Contains(
            "Its Finding work items (work items 500 to 502) stay under this card: they are what this assessment found. " +
            "A reviewed result on them is not read, because this run cannot be approved. The next assessment closes them.",
            notShown);

        // And the next assessment does close them.
        _gate.FoundIn = null;
        var next = NewRun(revision: 3);
        await Spoke().AssessAsync(next, CancellationToken.None);

        Assert.Equal([500, 501, 502], _gate.ClosedFindings);
        Assert.Equal(6, _gate.Findings.Count);
    }

    [Fact]
    public async Task A_card_that_left_drafting_on_a_board_without_the_finding_type_says_nothing_about_finding_work_items()
    {
        var run = NewRun();
        _gate.HasFindingType = false;
        _gate.FoundIn = "New";

        var result = await Spoke().AssessAsync(run, CancellationToken.None);

        Assert.Equal(HubOutcome.NotShown, result.Outcome);
        Assert.DoesNotContain("Finding work items", _gate.Comments[^1]);
        Assert.Contains("To assess this system again, move the card to Drafting.", _gate.Comments[^1]);
    }

    [Fact]
    public async Task The_findings_that_could_not_be_told_follow_in_the_order_of_their_instrument_and_then_of_their_requirement()
    {
        FindingDoc Unable(string instrument, string requirement) => new(
            "f-" + requirement, requirement, instrument, requirement, "https://standards.invalid/x",
            FindingResults.UnableToDetermine, "", "low", "Nothing settles it.", null);

        var ordered = FindingDesk.InOrder(
        [
            Unable("Directive on Automated Decision-Making", "b-2"), Unable("AI Strategy", "z-9"),
            Unable("Directive on Automated Decision-Making", "a-1"), Unable("AI Strategy", "c-3"),
        ]);

        Assert.Equal(["c-3", "z-9", "a-1", "b-2"], ordered.Select(finding => finding.requirementId));
    }
}

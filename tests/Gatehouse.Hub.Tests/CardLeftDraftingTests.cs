using System.Net;
using Gatehouse.Core;
using Gatehouse.Standards;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Gatehouse.Hub.Tests;

/// <summary>
/// The hub moves a card to Awaiting approval from Drafting and from no other state (11 Nov 2026).
/// A person can move the card while it is assessed. The hub then leaves it where the person put
/// it: nothing is in front of a reviewer, so the run ends as Superseded and the card says so.
/// The rules of the board hold the same order for everyone (process/aisystem.definition.json),
/// so a move from another state would be refused by Azure DevOps and retried without end.
/// </summary>
public class CardLeftDraftingTests
{
    private static readonly HubOptions Options = new("assessment-v1", "0", "gatehouse-judge", "snap-test");

    private static readonly Registration Registration = new(
        "Tamarack Shelf Sorter",
        "Q. Operator",
        "Sorts returned books onto shelving carts. Staff decide every referral.",
        "Level I",
        "AI Strategy",
        "Error rates are sampled quarterly by the registrar's office.");

    private static readonly IReadOnlyList<RequirementChunk> Chunks =
    [
        new("ai-strategy/adoption/v1", "AI Strategy", "Approach > Adoption", 1,
            "Uses of AI align with the organization's stated approach.", "https://standards.invalid/ai#adoption"),
        new("ai-strategy/people/v1", "AI Strategy", "Approach > People", 1,
            "People remain accountable for decisions.", "https://standards.invalid/ai#people"),
    ];

    private readonly FakeRunStore _runs = new();
    private readonly FakeWorkItemGate _gate = new(Registration);
    private readonly FakeEvidenceStore _evidence = new();
    private readonly FakeTraceabilityStore _timeline = new();

    private RunRecord NewRun()
    {
        var record = new RunRecord(
            RunIdentity.ComputeRunId(5, 2, 1, "assessment-v1"), 5, 2, 1, "assessment-v1",
            "Preparing", "evt-1", null, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow,
            model: "gatehouse-judge", snapshotId: "snap-test");
        _runs.Records[record.id] = record;
        return record;
    }

    private AssessmentSpoke Spoke() =>
        new(
            _runs, _gate, new FakeJudge(_ => FakeJudge.Answer("met", "Staff decide every referral.", "high", "People stay in charge.")),
            _evidence, new FakePromptShield(),
            _ => Task.FromResult<IAssessmentStore>(new FakeAssessmentStore(Chunks)),
            AssessmentPrompt.Parse(File.ReadAllText(Path.Combine(RepoFiles.Root, "prompts", "assessment-v1.md"))),
            Options, new HubAudit(_timeline), NullLogger<AssessmentSpoke>.Instance);

    [Fact]
    public async Task A_card_in_drafting_is_moved_as_before()
    {
        var run = NewRun();

        var result = await Spoke().AssessAsync(run, CancellationToken.None);

        Assert.Equal(HubOutcome.Assessed, result.Outcome);
        Assert.Equal(1, _gate.Moves);
        Assert.Single(_gate.Comments);
        Assert.Equal(RunState.DraftPendingApproval.ToString(), _runs.Records[run.id].state);
        Assert.Empty(_timeline.Actions(HubActions.CardLeftDrafting));
        // A run that went its whole way holds no reason for a stop.
        Assert.Null(_runs.Records[run.id].stopped);
    }

    [Theory]
    [InlineData("New")]
    [InlineData("Approved")]
    [InlineData("Rejected")]
    public async Task A_card_that_left_drafting_while_it_was_assessed_is_not_moved(string foundIn)
    {
        var run = NewRun();
        _gate.FoundIn = foundIn;

        var result = await Spoke().AssessAsync(run, CancellationToken.None);

        Assert.Equal(HubOutcome.NotShown, result.Outcome);
        Assert.Equal(run.id, result.RunId);
        Assert.Contains($"was in {foundIn}", result.Detail);
        Assert.Equal(0, _gate.Moves);
    }

    [Fact]
    public async Task The_run_ends_as_superseded_because_nobody_can_decide_it()
    {
        var run = NewRun();
        _gate.FoundIn = "New";

        await Spoke().AssessAsync(run, CancellationToken.None);

        var ended = _runs.Records[run.id];
        Assert.Equal(RunState.Superseded.ToString(), ended.state);
        // What was judged is kept: the findings and the evidence file are the record of the run.
        Assert.Equal(Chunks.Count, ended.findings!.Count);
        Assert.Single(_evidence.Saved);
        // And the record says why nobody can decide it (finding F21).
        Assert.Equal("The card was in New when the assessment ended, so no reviewer has the findings in front of them.", ended.stopped);
    }

    [Fact]
    public async Task The_card_shows_the_findings_and_then_says_that_no_reviewer_has_them()
    {
        var run = NewRun();
        _gate.FoundIn = "New";

        await Spoke().AssessAsync(run, CancellationToken.None);

        Assert.Equal(2, _gate.Comments.Count);
        Assert.Contains("Gatehouse assessed this system", _gate.Comments[0]);
        var note = _gate.Comments[1];
        Assert.Contains("not in front of a reviewer", note);
        Assert.Contains("The card was in New", note);
        Assert.Contains(run.id, note);
        Assert.Contains("only from Drafting", note);
        Assert.Contains("move the card to Drafting", note);
        Assert.Contains("cannot be approved", note);
    }

    [Fact]
    public void A_state_name_is_encoded_in_the_note()
    {
        // The state comes from the board. Nothing from outside is ever written as HTML.
        var note = AssessmentSummary.NotShown("run-1", "<b>Odd</b> & new");

        Assert.Contains(WebUtility.HtmlEncode("<b>Odd</b> & new"), note);
        Assert.DoesNotContain("<b>Odd</b>", note);
    }

    [Fact]
    public async Task The_timeline_says_why_the_card_was_not_moved_and_how_the_run_ended()
    {
        var run = NewRun();
        _gate.FoundIn = "Rejected";

        await Spoke().AssessAsync(run, CancellationToken.None);

        var left = Assert.Single(_timeline.Actions(HubActions.CardLeftDrafting));
        Assert.Equal(HubAudit.Actor, left.actor);
        Assert.Equal(run.id, left.runId);
        Assert.Contains("Rejected", left.reason);
        Assert.Contains("only from Drafting", left.reason);
        Assert.Equal("Rejected", left.facts!["foundIn"]);
        Assert.Equal(Chunks.Count.ToString(), left.facts["findings"]);
        Assert.Empty(_timeline.Actions(HubActions.CardMovedToAwaitingApproval));

        var ended = Assert.Single(_timeline.Actions(HubActions.RunStateChanged), entry => entry.toState == RunState.Superseded.ToString());
        Assert.Equal(RunState.Drafting.ToString(), ended.fromState);
        Assert.Contains("Rejected", ended.reason);
        Assert.DoesNotContain(_timeline.Actions(HubActions.RunStateChanged), entry => entry.toState == RunState.DraftPendingApproval.ToString());
    }

    [Fact]
    public async Task A_second_delivery_of_the_same_event_adds_nothing()
    {
        var run = NewRun();
        _gate.FoundIn = "New";
        await Spoke().AssessAsync(run, CancellationToken.None);
        var entries = _timeline.Docs.Count;

        var again = await Spoke().AssessAsync(run, CancellationToken.None);

        Assert.Equal(HubOutcome.Acknowledged, again.Outcome);
        Assert.Equal(2, _gate.Comments.Count);
        Assert.Equal(0, _gate.Moves);
        Assert.Equal(RunState.Superseded.ToString(), _runs.Records[run.id].state);
        Assert.Equal(entries, _timeline.Docs.Count);
    }

    [Fact]
    public void The_new_action_is_one_the_timeline_knows()
    {
        Assert.Contains(HubActions.CardLeftDrafting, HubActions.All);
    }
}

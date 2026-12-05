using System.Net;
using Gatehouse.Core;
using Gatehouse.Standards;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Gatehouse.Hub.Tests;

/// <summary>
/// A run shows its findings on the card only when it is the run of the latest sending of the
/// card (finding F27, 12 Nov 2026). On that day card 3 was moved to Drafting, back to New and to
/// Drafting again within four minutes. Two runs judged at the same time. The older one ended
/// first: it closed and made Finding work items, wrote its summary and moved the card, and for
/// two minutes a reviewer had findings in front of them that a newer run was about to replace.
/// The history of the card decides which run is the latest, not the clock of the hub: the event
/// of the later sending may not have reached the hub when the older run ends.
/// </summary>
public class CardSentAgainTests
{
    private static readonly HubOptions Options = new("assessment-v1", "0", "gatehouse-judge", "snap-test");

    private static readonly RequestedByDoc Person = new("id-owner", "O. Owner");

    private static readonly Registration Registration = new(
        "Tamarack Shelf Sorter",
        "Q. Operator",
        "Sorts returned books onto shelving carts. Staff decide every referral.",
        "Level I",
        "AI Strategy",
        "Error rates are sampled quarterly by the registrar's office.");

    // Five requirements, one for each result. The judge answers by the word in the text, so
    // three of the five findings need a person and become Finding work items.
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
                return FakeJudge.Answer(result, "", "medium", "The registration says nothing that settles it.");
            }
        }

        return FakeJudge.Answer("met", "Staff decide every referral.", "high", "People stay in charge.");
    }

    private RunRecord NewRun(int revision, EvaluationDoc? evaluation = null)
    {
        var record = new RunRecord(
            RunIdentity.ComputeRunId(5, revision, 1, "assessment-v1"), 5, revision, 1, "assessment-v1",
            "Preparing", "evt-" + revision, null, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow,
            model: "gatehouse-judge", snapshotId: "snap-test", evaluation: evaluation);
        _runs.Records[record.id] = record;
        return record;
    }

    private AssessmentSpoke Spoke() =>
        new(
            _runs, _gate, new FakeJudge(ByTheWord), _evidence, new FakePromptShield(),
            _ => Task.FromResult<IAssessmentStore>(new FakeAssessmentStore(Chunks)),
            AssessmentPrompt.Parse(File.ReadAllText(Path.Combine(RepoFiles.Root, "prompts", "assessment-v1.md"))),
            Options, new HubAudit(_timeline), NullLogger<AssessmentSpoke>.Instance);

    /// <summary>The card as it stood on 12 November: made, sent, taken back and sent again.
    /// Returns the revisions of the two sendings.</summary>
    private (int First, int Second) SentTwice()
    {
        _gate.Save("New", Person);
        var first = _gate.Save("Drafting", Person);
        _gate.Save("New", Person);
        var second = _gate.Save("Drafting", Person);
        return (first, second);
    }

    [Fact]
    public async Task A_run_whose_card_was_sent_again_while_it_judged_shows_nothing_and_ends_as_superseded()
    {
        var (first, second) = SentTwice();
        var run = NewRun(first);

        var result = await Spoke().AssessAsync(run, CancellationToken.None);

        Assert.Equal(HubOutcome.NotShown, result.Outcome);
        Assert.Equal(run.id, result.RunId);
        Assert.Contains($"was sent for an assessment again at revision {second}", result.Detail);
        Assert.Contains("the card was not moved", result.Detail);

        // Nothing of this run is on the card but one note: no move, no summary, and the board was
        // not even asked whether it has Finding work items.
        Assert.Equal(0, _gate.Moves);
        Assert.Empty(_gate.MovesAskedFor);
        Assert.Empty(_gate.Findings);
        Assert.Equal(0, _gate.TypeChecks);
        var note = Assert.Single(_gate.Comments);
        Assert.DoesNotContain("Gatehouse assessed this system", note);

        // What was judged is kept: the findings and the evidence file are the record of the run.
        var ended = _runs.Records[run.id];
        Assert.Equal(RunState.Superseded.ToString(), ended.state);
        Assert.Equal(Chunks.Count, ended.findings!.Count);
        Assert.Null(ended.findingItems);
        Assert.Single(_evidence.Saved);
        // And the record says why nobody can decide it (finding F21).
        Assert.Equal(
            $"The card was sent for an assessment again at revision {second}, after this run was started at revision {first}: " +
            "the later assessment is the one a reviewer decides on.",
            ended.stopped);
    }

    [Fact]
    public async Task The_note_names_both_revisions_and_the_assessment_a_reviewer_decides_on()
    {
        var (first, second) = SentTwice();
        var run = NewRun(first);

        await Spoke().AssessAsync(run, CancellationToken.None);

        var note = Assert.Single(_gate.Comments);
        Assert.Contains("This assessment is not in front of a reviewer.", note);
        Assert.Contains($"Run {run.id} assessed the card as it stood at revision {first}", note);
        Assert.Contains($"the card was moved to Drafting again at revision {second} while Gatehouse was assessing it", note);
        Assert.Contains($"The assessment of revision {second} is the one a reviewer decides on.", note);
        Assert.Contains("What this run found is kept with the run and is not shown here. It cannot be approved.", note);
        Assert.Contains("Nothing is to do for this run.", note);
        Assert.Contains($"If no assessment of revision {second} follows on this card, move the card to New and to Drafting again.", note);
        Assert.DoesNotContain("Finding work items", note);
    }

    [Fact]
    public async Task The_run_of_the_latest_sending_is_shown_as_before()
    {
        var (_, second) = SentTwice();
        var run = NewRun(second);

        var result = await Spoke().AssessAsync(run, CancellationToken.None);

        Assert.Equal(HubOutcome.Assessed, result.Outcome);
        Assert.Equal(1, _gate.Moves);
        Assert.Equal(3, _gate.Findings.Count);
        Assert.Contains("Gatehouse assessed this system", Assert.Single(_gate.Comments));
        Assert.Equal(RunState.DraftPendingApproval.ToString(), _runs.Records[run.id].state);
        Assert.Null(_runs.Records[run.id].stopped);
        Assert.Empty(_timeline.Actions(HubActions.CardSentAgain));

        // The history is held against the revision this run was started at: once before anything
        // is written on the card, and once more in the move itself.
        Assert.Equal([second], _gate.HistoryAsked);
        Assert.Equal([second], _gate.MovesAskedFor);
    }

    [Fact]
    public async Task A_card_that_was_only_edited_while_it_was_assessed_is_shown_as_before()
    {
        _gate.Save("New", Person);
        var sent = _gate.Save("Drafting", Person);
        // A save in Drafting: one more revision, and the card did not move.
        _gate.Save("Drafting", Person);
        var run = NewRun(sent);

        var result = await Spoke().AssessAsync(run, CancellationToken.None);

        Assert.Equal(HubOutcome.Assessed, result.Outcome);
        Assert.Equal(1, _gate.Moves);
        Assert.Equal(RunState.DraftPendingApproval.ToString(), _runs.Records[run.id].state);
    }

    [Fact]
    public async Task The_older_run_leaves_the_finding_work_items_of_the_assessment_before_for_the_later_run_to_close()
    {
        // An assessment that was shown, with its three Finding work items.
        _gate.Save("New", Person);
        var shown = NewRun(_gate.Save("Drafting", Person));
        await Spoke().AssessAsync(shown, CancellationToken.None);
        _gate.Save("Awaiting approval", FakeWorkItemGate.Hub, kind: "");
        Assert.Equal([500, 501, 502], _gate.Findings.Select(finding => finding.Id));

        // The card is taken back, sent, taken back and sent again.
        _gate.Save("New", Person);
        var older = NewRun(_gate.Save("Drafting", Person));
        _gate.Save("New", Person);
        var later = NewRun(_gate.Save("Drafting", Person));

        // The older run ends first. On 12 November it closed the work items of the assessment
        // before and made its own, which the later run then closed two minutes after: 62 changes
        // on the board, and as many events to a listener, for findings nobody was to read.
        var result = await Spoke().AssessAsync(older, CancellationToken.None);

        Assert.Equal(HubOutcome.NotShown, result.Outcome);
        Assert.Empty(_gate.ClosedFindings);
        Assert.Equal(3, _gate.Findings.Count);

        // The later run closes them and makes its own.
        await Spoke().AssessAsync(later, CancellationToken.None);

        Assert.Equal([500, 501, 502], _gate.ClosedFindings);
        Assert.Equal([503, 504, 505], _gate.Findings.Skip(3).Select(finding => finding.Id));
        Assert.Equal(RunState.DraftPendingApproval.ToString(), _runs.Records[later.id].state);
        Assert.Equal(RunState.Superseded.ToString(), _runs.Records[older.id].state);
    }

    [Fact]
    public async Task An_older_run_that_ends_after_the_later_one_was_shown_writes_its_note_and_touches_nothing_else()
    {
        var (first, second) = SentTwice();

        // The later run ends first and puts the card in front of a reviewer.
        var later = NewRun(second);
        await Spoke().AssessAsync(later, CancellationToken.None);
        _gate.Save("Awaiting approval", FakeWorkItemGate.Hub, kind: "");
        Assert.Equal(1, _gate.Moves);
        Assert.Equal(3, _gate.Findings.Count);

        // Then the older run ends. Before the mend it closed the work items of the later run,
        // made its own and wrote its summary under the later one: the reviewer then read the
        // findings of the older run, and an approval was recorded on the later one.
        var older = NewRun(first);
        var result = await Spoke().AssessAsync(older, CancellationToken.None);

        Assert.Equal(HubOutcome.NotShown, result.Outcome);
        Assert.Empty(_gate.ClosedFindings);
        Assert.Equal(3, _gate.Findings.Count);
        Assert.All(_gate.Findings, finding => Assert.Equal(later.id, finding.Draft.RunId));
        Assert.Equal(1, _gate.Moves);
        Assert.Equal(2, _gate.Comments.Count);
        Assert.Contains("Gatehouse assessed this system", _gate.Comments[0]);
        Assert.Contains(later.id, _gate.Comments[0]);
        Assert.Contains("This assessment is not in front of a reviewer.", _gate.Comments[1]);
        Assert.Contains(older.id, _gate.Comments[1]);

        // The later run still waits for the decision, and the older one cannot be decided.
        Assert.Equal(RunState.DraftPendingApproval.ToString(), _runs.Records[later.id].state);
        Assert.Equal(RunState.Superseded.ToString(), _runs.Records[older.id].state);
    }

    [Fact]
    public async Task A_card_that_is_sent_again_while_the_findings_are_written_is_not_moved()
    {
        _gate.Save("New", Person);
        var sent = _gate.Save("Drafting", Person);
        var run = NewRun(sent);
        // The card is in Drafting and was not sent again when the run comes to its end. The
        // person takes it back and sends it again while the hub makes the Finding work items.
        var sentAgain = 0;
        _gate.OnFindingCreated = _ =>
        {
            if (sentAgain == 0)
            {
                _gate.Save("New", Person);
                sentAgain = _gate.Save("Drafting", Person);
            }
        };

        var result = await Spoke().AssessAsync(run, CancellationToken.None);

        // The work items and the summary were written before the card was sent again. The move
        // holds the history too, so the card of the later sending is not put in front of anybody
        // with them.
        Assert.Equal(HubOutcome.NotShown, result.Outcome);
        Assert.Equal(0, _gate.Moves);
        Assert.Equal([sent], _gate.MovesAskedFor);
        Assert.Equal(3, _gate.Findings.Count);
        Assert.Equal(2, _gate.Comments.Count);
        Assert.Contains("Gatehouse assessed this system", _gate.Comments[0]);
        var note = _gate.Comments[1];
        Assert.Contains($"the card was moved to Drafting again at revision {sentAgain}", note);
        Assert.Contains("The findings above are kept with the run. They cannot be approved.", note);
        Assert.Contains(
            "Its Finding work items (work items 500 to 502) stay under this card until the assessment of the later revision closes them. " +
            "A reviewed result on them is not read, because this run cannot be approved.",
            note);
        Assert.Equal(RunState.Superseded.ToString(), _runs.Records[run.id].state);
        Assert.Equal(3, _runs.Records[run.id].findingItems!.items.Count);

        var entry = Assert.Single(_timeline.Actions(HubActions.CardSentAgain));
        Assert.Equal("summary", entry.facts!["written"]);
        Assert.Contains("were on the card before the card was sent again, and the later assessment replaces them", entry.reason);
    }

    [Fact]
    public async Task A_board_without_the_finding_type_gets_a_note_that_names_no_finding_work_items()
    {
        _gate.HasFindingType = false;
        _gate.Save("New", Person);
        var run = NewRun(_gate.Save("Drafting", Person));
        // The summary is the first write of this run on such a board: the card is sent again
        // right after it, before the move.
        _gate.OnMove = () => throw new InvalidOperationException("The card of a later sending was moved.");
        var comments = 0;
        _gate.OnComment = () =>
        {
            if (++comments == 1)
            {
                _gate.Save("New", Person);
                _gate.Save("Drafting", Person);
            }
        };

        var result = await Spoke().AssessAsync(run, CancellationToken.None);

        Assert.Equal(HubOutcome.NotShown, result.Outcome);
        Assert.Equal(2, _gate.Comments.Count);
        Assert.DoesNotContain("Finding work items", _gate.Comments[1]);
        Assert.Contains("The findings above are kept with the run.", _gate.Comments[1]);
    }

    [Fact]
    public async Task The_timeline_says_that_the_card_was_sent_again_and_how_the_run_ended()
    {
        var (first, second) = SentTwice();
        var run = NewRun(first);

        await Spoke().AssessAsync(run, CancellationToken.None);

        var sentAgain = Assert.Single(_timeline.Actions(HubActions.CardSentAgain));
        Assert.Equal(HubAudit.Actor, sentAgain.actor);
        Assert.Equal(run.id, sentAgain.runId);
        Assert.Contains($"as it stood at revision {first}", sentAgain.reason);
        Assert.Contains($"sent for an assessment again at revision {second}", sentAgain.reason);
        Assert.Contains("wrote no summary and no Finding work item for it", sentAgain.reason);
        Assert.Equal(first.ToString(), sentAgain.facts!["startedAt"]);
        Assert.Equal(second.ToString(), sentAgain.facts["sentAgainAt"]);
        Assert.Equal(Chunks.Count.ToString(), sentAgain.facts["findings"]);
        Assert.Equal("nothing", sentAgain.facts["written"]);

        // The timeline holds no step that did not happen.
        Assert.Empty(_timeline.Actions(HubActions.CardMovedToAwaitingApproval));
        Assert.Empty(_timeline.Actions(HubActions.CardCommented));
        Assert.Empty(_timeline.Actions(HubActions.FindingItemsMade));
        Assert.Empty(_timeline.Actions(HubActions.CardLeftDrafting));

        var ended = Assert.Single(_timeline.Actions(HubActions.RunStateChanged), entry => entry.toState == RunState.Superseded.ToString());
        Assert.Equal(RunState.Drafting.ToString(), ended.fromState);
        Assert.Contains($"sent for an assessment again at revision {second}", ended.reason);
        Assert.DoesNotContain(_timeline.Actions(HubActions.RunStateChanged), entry => entry.toState == RunState.DraftPendingApproval.ToString());
    }

    [Fact]
    public async Task A_second_delivery_of_the_same_event_adds_nothing()
    {
        var (first, _) = SentTwice();
        var run = NewRun(first);
        await Spoke().AssessAsync(run, CancellationToken.None);
        var entries = _timeline.Docs.Count;

        var again = await Spoke().AssessAsync(run, CancellationToken.None);

        Assert.Equal(HubOutcome.Acknowledged, again.Outcome);
        Assert.Single(_gate.Comments);
        Assert.Equal(0, _gate.Moves);
        Assert.Equal(RunState.Superseded.ToString(), _runs.Records[run.id].state);
        Assert.Equal(entries, _timeline.Docs.Count);
    }

    [Fact]
    public async Task A_card_that_left_drafting_after_it_was_sent_again_is_told_about_the_later_sending()
    {
        // Sent, taken back, sent again and taken back once more: the card is in New when the
        // older run ends. The later sending has its own run, and that one says where the card was.
        var (first, second) = SentTwice();
        _gate.Save("New", Person);
        var run = NewRun(first);

        var result = await Spoke().AssessAsync(run, CancellationToken.None);

        Assert.Equal(HubOutcome.NotShown, result.Outcome);
        Assert.Contains($"moved to Drafting again at revision {second}", Assert.Single(_gate.Comments));
        Assert.Empty(_timeline.Actions(HubActions.CardLeftDrafting));
    }

    [Fact]
    public async Task An_evaluation_run_never_asks_the_history_of_a_card()
    {
        SentTwice();
        var run = NewRun(0, new EvaluationDoc("ops-1/5/1"));

        var result = await Spoke().AssessAsync(run, CancellationToken.None);

        Assert.Equal(HubOutcome.Assessed, result.Outcome);
        Assert.Empty(_gate.HistoryAsked);
        Assert.Empty(_gate.MovesAskedFor);
        Assert.Empty(_gate.Comments);
    }

    [Fact]
    public void Nothing_from_outside_is_written_as_markup_in_the_note()
    {
        var note = AssessmentSummary.SentAgain("<b>run</b> & more", 2, 4);

        Assert.Contains(WebUtility.HtmlEncode("<b>run</b> & more"), note);
        Assert.DoesNotContain("<b>run</b>", note);
    }

    [Fact]
    public void The_new_action_is_one_the_timeline_knows()
    {
        Assert.Contains(HubActions.CardSentAgain, HubActions.All);
    }
}

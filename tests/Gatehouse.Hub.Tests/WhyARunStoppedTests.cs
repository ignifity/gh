using Gatehouse.Core;
using Xunit;

namespace Gatehouse.Hub.Tests;

/// <summary>
/// A run of a card that stops short of a reviewer's decision says why on its own record
/// (finding F21, 12 Nov 2026). On that day a card named an instrument by a short name. The hub
/// stopped the run before any model call and said why on the card and on the timeline. The
/// pipeline read the record through the door, found a run that waited for a person, and the
/// record did not say what for. These are the tests of the one write that holds the state and
/// the reason together. Each place that stops a run has its own test beside its other tests.
/// </summary>
public class WhyARunStoppedTests
{
    private readonly FakeRunStore _runs = new();

    private RunRecord Run(RunState state)
    {
        var record = new RunRecord(
            "run-1", 5, 2, 1, "assessment-v1", state.ToString(), "evt-1", null, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch);
        _runs.Records[record.id] = record;
        return record;
    }

    /// <summary>A store that counts its writes and passes each one on.</summary>
    private sealed class Counting(IRunStore inner) : IRunStore
    {
        public int Moves { get; private set; }
        public int Updates { get; private set; }

        public Task<CreateOutcome> TryCreateAsync(RunRecord record, CancellationToken cancellationToken) => inner.TryCreateAsync(record, cancellationToken);

        public Task<RunRecord?> GetAsync(string runId, long workItemId, CancellationToken cancellationToken) => inner.GetAsync(runId, workItemId, cancellationToken);

        public Task<MoveOutcome> TryMoveAsync(string runId, long workItemId, RunState to, CancellationToken cancellationToken)
        {
            Moves++;
            return inner.TryMoveAsync(runId, workItemId, to, cancellationToken);
        }

        public Task<UpdateOutcome> TryUpdateAsync(string runId, long workItemId, Func<RunRecord, RunRecord?> change, CancellationToken cancellationToken)
        {
            Updates++;
            return inner.TryUpdateAsync(runId, workItemId, change, cancellationToken);
        }

        public Task<IReadOnlyList<RunRecord>> RunsOfAsync(long workItemId, CancellationToken cancellationToken) => inner.RunsOfAsync(workItemId, cancellationToken);

        public Task<DeleteOutcome> TryDeleteAsync(string runId, long workItemId, string state, DateTimeOffset updatedAt, CancellationToken cancellationToken) =>
            inner.TryDeleteAsync(runId, workItemId, state, updatedAt, cancellationToken);
    }

    [Fact]
    public async Task The_state_and_the_reason_are_one_write()
    {
        var run = Run(RunState.Drafting);
        var store = new Counting(_runs);

        var outcome = await store.StopAsync(run, RunState.Drafting, RunState.DecisionRequired, "a person must check the text.", CancellationToken.None);

        Assert.Equal(UpdateOutcome.Updated, outcome);
        Assert.Equal((0, 1), (store.Moves, store.Updates));
        var stopped = _runs.Records[run.id];
        Assert.Equal(RunState.DecisionRequired.ToString(), stopped.state);
        Assert.Equal("A person must check the text.", stopped.stopped);
        // The record says that it was written: a reader that keeps the newest copy sees the change.
        Assert.True(stopped.updatedAt > run.updatedAt);
    }

    [Fact]
    public async Task A_run_that_is_not_in_the_state_it_was_found_in_is_left_alone()
    {
        // The run went on to wait for a reviewer while the caller still thought it was judging.
        var run = Run(RunState.DraftPendingApproval);

        var outcome = await _runs.StopAsync(run, RunState.Drafting, RunState.Superseded, "the card was in New.", CancellationToken.None);

        Assert.Equal(UpdateOutcome.NoChange, outcome);
        Assert.Equal(RunState.DraftPendingApproval.ToString(), _runs.Records[run.id].state);
        Assert.Null(_runs.Records[run.id].stopped);
    }

    [Fact]
    public async Task A_move_the_state_machine_does_not_allow_is_not_made_and_no_reason_is_written()
    {
        var run = Run(RunState.Approved);
        Assert.False(RunStateMachine.CanMove(RunState.Approved, RunState.DecisionRequired));

        var outcome = await _runs.StopAsync(run, RunState.Approved, RunState.DecisionRequired, "no reason.", CancellationToken.None);

        Assert.Equal(UpdateOutcome.NoChange, outcome);
        Assert.Equal(RunState.Approved.ToString(), _runs.Records[run.id].state);
        Assert.Null(_runs.Records[run.id].stopped);
    }

    [Fact]
    public async Task A_second_delivery_changes_nothing_and_the_first_reason_stands()
    {
        var run = Run(RunState.Drafting);
        await _runs.StopAsync(run, RunState.Drafting, RunState.Superseded, "the card was in New.", CancellationToken.None);

        var again = await _runs.StopAsync(run, RunState.Drafting, RunState.Superseded, "another reason.", CancellationToken.None);

        Assert.Equal(UpdateOutcome.NoChange, again);
        Assert.Equal("The card was in New.", _runs.Records[run.id].stopped);
    }

    [Fact]
    public async Task A_run_the_store_does_not_hold_is_said_as_such()
    {
        var gone = new RunRecord("run-gone", 5, 2, 1, "assessment-v1", "Drafting", "evt-1", null, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch);

        Assert.Equal(
            UpdateOutcome.NotFound,
            await _runs.StopAsync(gone, RunState.Drafting, RunState.Superseded, "the card was in New.", CancellationToken.None));
    }

    [Theory]
    [InlineData("the card was in New when the assessment ended", "The card was in New when the assessment ended.")]
    [InlineData("  a newer assessment of this card exists (run run-b).  ", "A newer assessment of this card exists (run run-b).")]
    [InlineData("Prompt Shields flagged Description; a person must check the text.", "Prompt Shields flagged Description; a person must check the text.")]
    [InlineData("is the card still there?", "Is the card still there?")]
    [InlineData("it stopped!", "It stopped!")]
    [InlineData("", "")]
    [InlineData("   ", "")]
    public void The_reason_on_the_record_is_a_sentence_of_its_own(string why, string expected)
    {
        Assert.Equal(expected, RunStops.Sentence(why));
    }

    [Fact]
    public void A_reason_that_is_longer_than_the_record_keeps_is_cut_and_says_where_the_rest_is()
    {
        // The frameworks field of a card is a text a person typed: a reason that quotes it can
        // be as long as that field.
        var why = "the frameworks field names instrument(s) the standards do not hold: " + new string('x', 5000) + ".";

        var kept = RunStops.Sentence(why);

        Assert.Equal(RunStops.LongestReason + RunStops.CutNote.Length, kept.Length);
        Assert.StartsWith("The frameworks field names instrument(s) the standards do not hold: xxxx", kept);
        Assert.EndsWith(RunStops.CutNote, kept);
        Assert.Equal(" (cut here: the timeline of the work item holds all of it)", RunStops.CutNote);

        // A reason of exactly the longest length is kept whole.
        var whole = "A" + new string('b', RunStops.LongestReason - 2) + ".";
        Assert.Equal(whole, RunStops.Sentence(whole));
    }
}

namespace Gatehouse.Core;

/// <summary>The states of one run. Every move is an ETag protected replace in Cosmos.</summary>
public enum RunState
{
    Preparing,
    Drafting,
    DecisionRequired,
    DraftPendingApproval,
    Approved,
    Published,
    Rejected,
    Superseded,
    Failed,

    /// <summary>An evaluation run that finished: its findings and evidence are saved and no card
    /// was touched. It is never a draft for approval, so it has no way to Approved.</summary>
    Evaluated,

    /// <summary>A check of the register against a snapshot of the standards that finished: every
    /// system was held against it and the record says what was found for each. It is not a
    /// draft, so it has no way to Approved either.</summary>
    Checked,
}

/// <summary>
/// Which moves are allowed. Design for review: Published, Rejected, Superseded, Failed, Evaluated and Checked are final.
/// A rejected draft starts a new run with a new id, and the old run becomes Superseded by it.
/// Failed is how an evaluation run, a check, a deletion and a delivery end when they cannot be
/// done, and, from 18 Nov 2026, how any run of an assessment ends when its work message failed
/// on its last delivery: the record then says why, and a card that is sent again is a new run.
/// </summary>
public static class RunStateMachine
{
    private static readonly Dictionary<RunState, RunState[]> Allowed = new()
    {
        [RunState.Preparing] = [RunState.Drafting, RunState.DecisionRequired, RunState.DraftPendingApproval, RunState.Superseded, RunState.Failed],
        // Drafting is the spoke at work: model calls in flight, findings landing one by one.
        // A run found here on a redelivery is resumed, never doubled (spoke-design decision 9).
        [RunState.Drafting] = [RunState.DraftPendingApproval, RunState.DecisionRequired, RunState.Superseded, RunState.Failed, RunState.Evaluated, RunState.Checked],
        [RunState.DecisionRequired] = [RunState.Superseded, RunState.Failed],
        [RunState.DraftPendingApproval] = [RunState.Approved, RunState.Rejected, RunState.Superseded, RunState.Failed],
        [RunState.Approved] = [RunState.Published, RunState.Failed],
        [RunState.Published] = [],
        [RunState.Rejected] = [],
        [RunState.Superseded] = [],
        [RunState.Failed] = [],
        [RunState.Evaluated] = [],
        [RunState.Checked] = [],
    };

    public static bool CanMove(RunState from, RunState to) => Allowed[from].Contains(to);

    public static bool IsFinal(RunState state) => Allowed[state].Length == 0;

    public static RunState Move(RunState from, RunState to) =>
        CanMove(from, to)
            ? to
            : throw new InvalidOperationException($"A run cannot move from {from} to {to}.");
}

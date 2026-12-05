using Gatehouse.Core;
using Xunit;

namespace Gatehouse.Core.Tests;

public class RunStateMachineTests
{
    [Theory]
    [InlineData(RunState.Preparing, RunState.Drafting)]
    [InlineData(RunState.Preparing, RunState.DraftPendingApproval)]
    [InlineData(RunState.Preparing, RunState.DecisionRequired)]
    [InlineData(RunState.Drafting, RunState.DraftPendingApproval)]
    [InlineData(RunState.Drafting, RunState.Failed)]
    [InlineData(RunState.DraftPendingApproval, RunState.Approved)]
    [InlineData(RunState.DraftPendingApproval, RunState.Rejected)]
    [InlineData(RunState.Approved, RunState.Published)]
    [InlineData(RunState.DecisionRequired, RunState.Superseded)]
    [InlineData(RunState.Drafting, RunState.Evaluated)]
    [InlineData(RunState.Drafting, RunState.Checked)]
    public void Allowed_moves_work(RunState from, RunState to)
    {
        Assert.True(RunStateMachine.CanMove(from, to));
        Assert.Equal(to, RunStateMachine.Move(from, to));
    }

    [Theory]
    [InlineData(RunState.Preparing, RunState.Approved)]
    [InlineData(RunState.Drafting, RunState.Approved)]
    [InlineData(RunState.DraftPendingApproval, RunState.Published)]
    [InlineData(RunState.Published, RunState.Approved)]
    [InlineData(RunState.Rejected, RunState.Preparing)]
    [InlineData(RunState.Failed, RunState.Preparing)]
    [InlineData(RunState.Preparing, RunState.Evaluated)]
    [InlineData(RunState.DraftPendingApproval, RunState.Evaluated)]
    [InlineData(RunState.Evaluated, RunState.DraftPendingApproval)]
    [InlineData(RunState.Evaluated, RunState.Drafting)]
    public void A_run_cannot_skip_a_gate_or_leave_a_final_state(RunState from, RunState to)
    {
        Assert.False(RunStateMachine.CanMove(from, to));
        Assert.Throws<InvalidOperationException>(() => RunStateMachine.Move(from, to));
    }

    [Fact]
    public void Nothing_moves_to_Approved_except_from_DraftPendingApproval()
    {
        foreach (var from in Enum.GetValues<RunState>())
        {
            var expected = from == RunState.DraftPendingApproval;
            Assert.Equal(expected, RunStateMachine.CanMove(from, RunState.Approved));
        }
    }

    [Fact]
    public void The_final_states_are_final()
    {
        foreach (var state in new[] { RunState.Published, RunState.Rejected, RunState.Superseded, RunState.Failed, RunState.Evaluated, RunState.Checked })
        {
            Assert.True(RunStateMachine.IsFinal(state));
        }
        Assert.False(RunStateMachine.IsFinal(RunState.Preparing));
    }

    [Fact]
    public void An_evaluated_run_is_never_a_draft_for_approval()
    {
        // The rule behind evaluation runs: nothing a person can approve comes out of one.
        foreach (var to in Enum.GetValues<RunState>())
        {
            Assert.False(RunStateMachine.CanMove(RunState.Evaluated, to));
        }
    }

    [Fact]
    public void A_check_of_the_register_is_never_a_draft_for_approval_and_only_a_run_at_work_ends_as_one()
    {
        foreach (var other in Enum.GetValues<RunState>())
        {
            Assert.False(RunStateMachine.CanMove(RunState.Checked, other));
            Assert.Equal(other == RunState.Drafting, RunStateMachine.CanMove(other, RunState.Checked));
        }
    }
}

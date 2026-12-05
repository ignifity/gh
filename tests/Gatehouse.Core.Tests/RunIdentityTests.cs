using Gatehouse.Core;
using Xunit;

namespace Gatehouse.Core.Tests;

public class RunIdentityTests
{
    [Fact]
    public void The_same_input_gives_the_same_run_id()
    {
        var first = RunIdentity.ComputeRunId(2, 5, 1, "assessment-v1");
        var second = RunIdentity.ComputeRunId(2, 5, 1, "assessment-v1");
        Assert.Equal(first, second);
        Assert.StartsWith("run-", first);
        Assert.Equal(20, first.Length);
    }

    [Theory]
    [InlineData(3, 5, 1, "assessment-v1")]
    [InlineData(2, 6, 1, "assessment-v1")]
    [InlineData(2, 5, 2, "assessment-v1")]
    [InlineData(2, 5, 1, "assessment-v2")]
    public void A_change_in_any_part_gives_a_different_run_id(long workItemId, int revision, int phase, string prompt)
    {
        Assert.NotEqual(
            RunIdentity.ComputeRunId(2, 5, 1, "assessment-v1"),
            RunIdentity.ComputeRunId(workItemId, revision, phase, prompt));
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public void A_prompt_version_is_required(string prompt)
    {
        Assert.Throws<ArgumentException>(() => RunIdentity.ComputeRunId(2, 5, 1, prompt));
    }

    [Fact]
    public void An_evaluation_run_is_never_the_live_run_of_the_same_card()
    {
        var live = RunIdentity.ComputeRunId(2, 5, 1, "assessment-v1");
        var evaluation = RunIdentity.ComputeEvaluationRunId(2, 5, 1, "assessment-v1", "snap-1", "batch-1/1");

        Assert.NotEqual(live, evaluation);
        Assert.StartsWith("run-", evaluation);
        Assert.Equal(20, evaluation.Length);
        Assert.Equal(evaluation, RunIdentity.ComputeEvaluationRunId(2, 5, 1, "assessment-v1", "snap-1", "batch-1/1"));
    }

    [Theory]
    [InlineData(3, 5, 1, "assessment-v1", "snap-1", "batch-1/1")]
    [InlineData(2, 6, 1, "assessment-v1", "snap-1", "batch-1/1")]
    [InlineData(2, 5, 2, "assessment-v1", "snap-1", "batch-1/1")]
    [InlineData(2, 5, 1, "assessment-v2", "snap-1", "batch-1/1")]
    [InlineData(2, 5, 1, "assessment-v1", "snap-2", "batch-1/1")]
    [InlineData(2, 5, 1, "assessment-v1", "snap-1", "batch-1/2")]
    public void A_change_in_any_part_gives_a_different_evaluation_run_id(
        long workItemId, int revision, int phase, string prompt, string snapshot, string label)
    {
        Assert.NotEqual(
            RunIdentity.ComputeEvaluationRunId(2, 5, 1, "assessment-v1", "snap-1", "batch-1/1"),
            RunIdentity.ComputeEvaluationRunId(workItemId, revision, phase, prompt, snapshot, label));
    }

    [Fact]
    public void A_label_is_never_read_as_part_of_a_snapshot_id()
    {
        Assert.NotEqual(
            RunIdentity.ComputeEvaluationRunId(2, 5, 1, "assessment-v1", "snap-1|a", "b"),
            RunIdentity.ComputeEvaluationRunId(2, 5, 1, "assessment-v1", "snap-1", "a|b"));
    }

    [Theory]
    [InlineData("", "snap-1", "a")]
    [InlineData("assessment-v1", " ", "a")]
    [InlineData("assessment-v1", "snap-1", "")]
    public void An_evaluation_run_id_needs_its_three_names(string prompt, string snapshot, string label)
    {
        Assert.Throws<ArgumentException>(() => RunIdentity.ComputeEvaluationRunId(2, 5, 1, prompt, snapshot, label));
    }

    [Fact]
    public void The_approval_hash_changes_when_the_artifact_changes_after_approval()
    {
        var approved = RunIdentity.ComputeApprovalHash("page v1", 1, "ctx", "assessment-v1", "snap-1", "in");
        var edited = RunIdentity.ComputeApprovalHash("page v2", 1, "ctx", "assessment-v1", "snap-1", "in");
        Assert.NotEqual(approved, edited);
    }

    [Fact]
    public void The_approval_hash_changes_when_the_standards_snapshot_changes()
    {
        var before = RunIdentity.ComputeApprovalHash("page", 1, "ctx", "assessment-v1", "snap-1", "in");
        var after = RunIdentity.ComputeApprovalHash("page", 1, "ctx", "assessment-v1", "snap-2", "in");
        Assert.NotEqual(before, after);
    }

    [Fact]
    public void A_fingerprint_does_not_confuse_where_the_parts_split()
    {
        Assert.NotEqual(RunIdentity.Fingerprint("ab", "c"), RunIdentity.Fingerprint("a", "bc"));
    }

    [Fact]
    public void A_check_of_the_register_has_its_own_id_by_snapshot_mode_and_label()
    {
        var check = RunIdentity.ComputeReassessmentRunId("snap-1", "preview", "ops-7/1");

        Assert.StartsWith("run-", check);
        Assert.Equal(20, check.Length);
        Assert.Equal(check, RunIdentity.ComputeReassessmentRunId("snap-1", "preview", "ops-7/1"));
        Assert.NotEqual(check, RunIdentity.ComputeReassessmentRunId("snap-2", "preview", "ops-7/1"));
        Assert.NotEqual(check, RunIdentity.ComputeReassessmentRunId("snap-1", "flag", "ops-7/1"));
        Assert.NotEqual(check, RunIdentity.ComputeReassessmentRunId("snap-1", "preview", "ops-7/2"));
        // The parts are joined with their lengths, so one can never be read as part of another.
        Assert.NotEqual(
            RunIdentity.ComputeReassessmentRunId("snap-1", "preview|a", "b"),
            RunIdentity.ComputeReassessmentRunId("snap-1", "preview", "a|b"));
        Assert.NotEqual(check, RunIdentity.ComputeEvaluationRunId(0, 0, 0, "reassessment", "snap-1", "ops-7/1"));
    }
}

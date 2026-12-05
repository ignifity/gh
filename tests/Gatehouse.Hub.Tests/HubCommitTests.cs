using Gatehouse.Core;
using Gatehouse.Intake;
using Gatehouse.Standards;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace Gatehouse.Hub.Tests;

/// <summary>
/// A run record names the commit of the code that made it (11 Nov 2026). The image of the hub
/// is built with the commit of main it was built from, the hub reads it from its environment,
/// and every record it creates carries it. So a record says which prompt, which snapshot of the
/// standards, which measures and which code.
/// </summary>
public class HubCommitTests
{
    private const string Commit = "21bb858f3a0c9d4e5f60718293a4b5c6d7e8f901";
    private const string Other = "0204ad0c1b2a3948576a5b4c3d2e1f0a9b8c7d6e";

    private static HubOptions Read(string? commit)
    {
        var values = new Dictionary<string, string?>
        {
            [HubOptions.AssessmentKey] = "assessment-v1",
            [HubOptions.RequirementsKey] = "0",
            [HubOptions.AssessmentModelKey] = "gatehouse-judge",
            [HubOptions.AssessmentSnapshotKey] = "snap-test",
        };
        if (commit is not null)
        {
            values[HubOptions.CommitName] = commit;
        }

        return HubOptions.Read(new ConfigurationBuilder().AddInMemoryCollection(values).Build());
    }

    [Theory]
    [InlineData(Commit)]
    [InlineData("21bb858")]
    [InlineData("0123456789abcdef")]
    public void The_commit_the_image_was_built_from_is_read_from_the_environment(string commit) =>
        Assert.Equal(commit, Read(commit).Commit);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("unknown")]
    [InlineData("main")]
    [InlineData("21BB858F3A0C9D4E5F60718293A4B5C6D7E8F901")]
    [InlineData("21bb85")]
    [InlineData("21bb858f3a0c9d4e5f60718293a4b5c6d7e8f9012")]
    [InlineData("21bb858 ")]
    [InlineData("21bb858\n")]
    [InlineData("21bb858g")]
    public void What_is_not_a_commit_is_not_kept(string? commit) => Assert.Null(Read(commit).Commit);

    [Fact]
    public void The_name_in_the_environment_is_the_one_the_image_sets()
    {
        Assert.Equal("GATEHOUSE_COMMIT", HubOptions.CommitName);
        var dockerfile = File.ReadAllText(Path.Combine(RepoFiles.Root, "src", "Gatehouse.Hub", "Dockerfile"));
        Assert.Contains($"ENV {HubOptions.CommitName}=$COMMIT", dockerfile);
    }

    private static string AssessmentEnvelope()
    {
        var notification = new ServiceHookNotification(
            "b7f4f097-cafe-43a2-8dd0-f762a14029fe", "workitem.updated", 3, 2, "AISystem", "Drafting", "New", null,
            "99999999-8888-7777-6666-555555555555", "R. Reviewer", "cloudagile-inc", "Gatehouse");
        return OutboundEvent.From(notification, new TriggerRule("AISystem", "Drafting", null, EventTypes.AssessmentRequested, 1)).ToEnvelopeJson();
    }

    private static HubProcessor Processor(FakeRunStore runs, string? commit) => new(
        runs, new HubOptions("assessment-v1", "0", "gatehouse-judge", "snap-test", commit), new FakeAssessmentSpoke(),
        new HubAudit(new FakeTraceabilityStore()),
        new FakeWorkItemGate(new Registration("A system", "", "", "", "", "")),
        _ => Task.FromResult<IAssessmentStore>(new FakeSnapshots()));

    [Fact]
    public async Task A_run_names_the_commit_of_the_hub_that_started_it()
    {
        var runs = new FakeRunStore();

        await Processor(runs, Commit).HandleAsync(AssessmentEnvelope(), CancellationToken.None);

        Assert.Equal(Commit, Assert.Single(runs.Records.Values).hubCommit);
    }

    [Fact]
    public async Task A_hub_that_does_not_know_its_commit_says_nothing_and_makes_none_up()
    {
        var runs = new FakeRunStore();

        await Processor(runs, null).HandleAsync(AssessmentEnvelope(), CancellationToken.None);

        Assert.Null(Assert.Single(runs.Records.Values).hubCommit);
    }

    [Fact]
    public async Task A_run_that_a_newer_hub_takes_up_again_keeps_the_commit_it_was_started_with()
    {
        var runs = new FakeRunStore();
        await Processor(runs, Commit).HandleAsync(AssessmentEnvelope(), CancellationToken.None);

        await Processor(runs, Other).HandleAsync(AssessmentEnvelope(), CancellationToken.None);

        Assert.Equal(Commit, Assert.Single(runs.Records.Values).hubCommit);
    }

    [Fact]
    public async Task A_check_of_the_register_names_the_commit_too()
    {
        const string envelope =
            """{"specversion":"1.0","type":"ReassessmentRequired","source":"/gatehouse/intake/reassessments","subject":"workitems/0/revisions/0","id":"delivery-1","time":"2026-11-10T22:40:00Z","data":{"workItemId":0,"revision":0,"requested_by":{"name":"ops run 7"},"reassessment":{"snapshotId":"snap-test","mode":"preview","label":"ops-7/1"}}}""";
        var runs = new FakeRunStore();

        var result = await Processor(runs, Commit).HandleAsync(envelope, CancellationToken.None);

        Assert.Equal(Commit, runs.Records[result.RunId!].hubCommit);
    }

    [Fact]
    public void The_interface_takes_a_commit_and_nothing_else_in_its_place()
    {
        var record = new RunRecord(
            "run-0123456789abcdef", 3, 2, 1, "assessment-v1", RunState.Preparing.ToString(), "evt-1", null,
            DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch, hubCommit: Commit);

        Assert.Empty(InterfaceSchema.AgainstRecord(record));
        Assert.Empty(InterfaceSchema.AgainstRecord(record with { hubCommit = "21bb858" }));
        Assert.Empty(InterfaceSchema.AgainstRecord(record with { hubCommit = null }));
        Assert.NotEmpty(InterfaceSchema.AgainstRecord(record with { hubCommit = "unknown" }));
        Assert.NotEmpty(InterfaceSchema.AgainstRecord(record with { hubCommit = "21BB858" }));
    }
}

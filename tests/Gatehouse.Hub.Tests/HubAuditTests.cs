using System.Text.RegularExpressions;
using Gatehouse.Core;
using Gatehouse.Intake;
using Xunit;

namespace Gatehouse.Hub.Tests;

public class HubAuditTests
{
    private readonly FakeTraceabilityStore _timeline = new();
    private readonly HubAudit _audit;

    public HubAuditTests()
    {
        _audit = new HubAudit(_timeline);
    }

    private static string Envelope()
    {
        var notification = new ServiceHookNotification(
            "b7f4f097-cafe-43a2-8dd0-f762a14029fe", "workitem.updated", 4, 3, "AISystem",
            "Drafting", "Awaiting approval", 1, "u-1", "Q. Operator", "cloudagile-inc", "Gatehouse");
        return OutboundEvent.From(
            notification, new TriggerRule("AISystem", "Drafting", null, EventTypes.AssessmentRequested, 1)).ToEnvelopeJson();
    }

    [Fact]
    public async Task A_failure_is_on_the_timeline_with_its_reason_and_what_happens_next()
    {
        await _audit.RunFailedAsync(
            Envelope(), "msg-1", 2, HubSettings.WorkQueueMaxDeliveryCount,
            new InvalidOperationException("Azure DevOps refused to read work item 4 revision 3: 401"),
            CancellationToken.None);

        var failed = Assert.Single(_timeline.Actions(HubActions.RunFailed));
        Assert.Equal("4", failed.requirementId);
        Assert.Equal(3, failed.revision);
        Assert.Equal(HubAudit.Actor, failed.actor);
        Assert.Contains("InvalidOperationException", failed.reason);
        Assert.Contains("401", failed.reason);
        Assert.Contains("retries", failed.reason);
        Assert.Equal("2", failed.facts!["deliveryCount"]);
        Assert.Equal(EventTypes.AssessmentRequested, failed.facts["eventType"]);
    }

    [Fact]
    public async Task The_last_failed_delivery_says_the_message_is_dead_lettered()
    {
        await _audit.RunFailedAsync(
            Envelope(), "msg-1", HubSettings.WorkQueueMaxDeliveryCount, HubSettings.WorkQueueMaxDeliveryCount,
            new TimeoutException("judge call timed out"), CancellationToken.None);

        Assert.Contains("dead letters", Assert.Single(_timeline.Actions(HubActions.RunFailed)).reason);
    }

    [Fact]
    public async Task Each_failed_delivery_is_its_own_entry_but_the_same_delivery_twice_is_one()
    {
        var error = new InvalidOperationException("boom");
        await _audit.RunFailedAsync(Envelope(), "msg-1", 1, 5, error, CancellationToken.None);
        await _audit.RunFailedAsync(Envelope(), "msg-1", 1, 5, error, CancellationToken.None);
        await _audit.RunFailedAsync(Envelope(), "msg-1", 2, 5, error, CancellationToken.None);

        Assert.Equal(2, _timeline.Actions(HubActions.RunFailed).Count);
    }

    [Fact]
    public async Task A_long_exception_message_is_cut_so_the_timeline_stays_small()
    {
        await _audit.RunFailedAsync(
            Envelope(), "msg-1", 1, 5, new InvalidOperationException(new string('x', 5000)), CancellationToken.None);

        Assert.True(Assert.Single(_timeline.Actions(HubActions.RunFailed)).reason!.Length < 450);
    }

    [Fact]
    public async Task A_refused_message_that_names_no_work_item_still_leaves_a_mark()
    {
        await _audit.EventRefusedAsync(HubSettings.WorkQueue, "not json", "msg-9", "The event body is not valid JSON.", CancellationToken.None);

        var refused = Assert.Single(_timeline.Actions(HubActions.EventRefused));
        Assert.Equal(HubAudit.UnparsedPartition, refused.requirementId);
        Assert.Equal(0, refused.workItemId);
        Assert.Contains("gatehouse-work", refused.reason);
        Assert.Contains("not valid JSON", refused.reason);
        Assert.Equal("msg-9", refused.facts!["messageId"]);
    }

    [Fact]
    public async Task A_refused_message_is_recorded_once_per_queue()
    {
        await _audit.EventRefusedAsync(HubSettings.WorkQueue, "x", "msg-9", "bad", CancellationToken.None);
        await _audit.EventRefusedAsync(HubSettings.WorkQueue, "x", "msg-9", "bad", CancellationToken.None);
        await _audit.EventRefusedAsync(HubSettings.AuditQueue, "x", "msg-9", "bad", CancellationToken.None);

        Assert.Equal(2, _timeline.Actions(HubActions.EventRefused).Count);
    }

    [Fact]
    public void Action_ids_never_collide_with_event_ids()
    {
        // Event entries use the event id (a GUID); action entries use "act-" plus 32 hex.
        var id = HubAudit.Key("run-1", HubActions.RunAssessed);

        Assert.Matches(new Regex("^act-[0-9a-f]{32}$"), id);
        Assert.False(Guid.TryParse(id, out _));
        Assert.NotEqual(id, HubAudit.Key("run-1", HubActions.CardCommented));
    }

    [Fact]
    public void The_work_queue_delivery_count_matches_the_bicep()
    {
        var bicep = File.ReadAllText(Path.Combine(RepoFiles.Root, "infra", "07-messaging.bicep"));
        var workQueue = bicep[bicep.IndexOf("name: 'gatehouse-work'", StringComparison.Ordinal)..];
        var match = Regex.Match(workQueue, @"maxDeliveryCount:\s*(\d+)");

        Assert.True(match.Success);
        Assert.Equal(HubSettings.WorkQueueMaxDeliveryCount, int.Parse(match.Groups[1].Value));
    }
}

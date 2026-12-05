using System.Text.RegularExpressions;
using Gatehouse.Core;
using Xunit;

namespace Gatehouse.Intake.Tests;

/// <summary>
/// The audit only events reach the timeline and never the hub's work path because of one line
/// of infrastructure: worker-sub's includedEventTypes in infra/07-messaging.bicep, while
/// audit-sub has no type filter. These tests read the bicep so the code and the routing cannot
/// drift apart without CI failing.
/// </summary>
public class AuditRoutingContractTests
{
    private static string Bicep() => File.ReadAllText(Path.Combine(RepoFiles.Root, "infra", "07-messaging.bicep"));

    private static string Subscription(string bicep, string name)
    {
        var start = bicep.IndexOf($"name: '{name}'", StringComparison.Ordinal);
        Assert.True(start >= 0, $"{name} is not in 07-messaging.bicep");
        var next = bicep.IndexOf("resource ", start, StringComparison.Ordinal);
        return next < 0 ? bicep[start..] : bicep[start..next];
    }

    private static IReadOnlySet<string> WorkerTypes()
    {
        var worker = Subscription(Bicep(), "worker-sub");
        var list = Regex.Match(worker, @"includedEventTypes:\s*\[(?<types>[^\]]*)\]");
        Assert.True(list.Success, "worker-sub has no includedEventTypes filter");
        return Regex.Matches(list.Groups["types"].Value, "'(?<t>[^']+)'").Select(m => m.Groups["t"].Value).ToHashSet();
    }

    [Fact]
    public void Audit_only_events_never_reach_the_work_queue()
    {
        var worker = WorkerTypes();

        foreach (var type in EventTypes.InformationOnly)
        {
            Assert.DoesNotContain(type, worker);
        }
    }

    [Fact]
    public void Every_event_a_trigger_rule_can_publish_reaches_the_work_queue()
    {
        var worker = WorkerTypes();

        foreach (var rule in TriggerRuleSet.Parse(Fixtures.SeededRules).Rules)
        {
            Assert.Contains(rule.EventType, worker);
        }
    }

    [Fact]
    public void Every_event_a_door_publishes_for_the_hub_reaches_the_work_queue()
    {
        // A door answers 202 once its event is published. If the subscription of the work queue
        // did not let the type through, the hub would never take it and nobody would be told.
        var worker = WorkerTypes();

        Assert.Contains(OutboundEvent.ForEvaluation(new EvaluationAsk(5, "assessment-v11", "snap-0dc5fea249299ab9", "a")).Type, worker);
        Assert.Contains(OutboundEvent.ForReassessment(new ReassessmentAsk("snap-0dc5fea249299ab9", "preview", "a")).Type, worker);
        // A request for a draft registration of the intake rides on the type of a Requirement card.
        Assert.Contains(OutboundEvent.ForDraftEvaluation(new DraftEvaluationAsk("registration-draft-v1", "a", "01-staffing-forecaster-chat")).Type, worker);
        Assert.Contains(OutboundEvent.ForDeletion(new DeletionAsk(14, "preview", "a")).Type, worker);
        Assert.Contains(EventTypes.RecordsDeletionRequested, worker);
        const string file = """{"measuredOn":"2026-11-11","producedBy":"p","results":[{"measure":"a","value":1}]}""";
        var sha = ResultsFile.Sha256Of(file);
        Assert.Contains(OutboundEvent.ForResults(new ResultsAsk(3, file, sha, ResultsFile.DoorName(new DateOnly(2026, 11, 11), sha), "a")).Type, worker);
        Assert.Contains(EventTypes.ResultsProvided, worker);
    }

    [Fact]
    public void The_work_queue_takes_no_type_the_code_does_not_know()
    {
        Assert.Subset(EventTypes.All.ToHashSet(), WorkerTypes().ToHashSet());
    }

    [Fact]
    public void The_audit_subscription_takes_every_event_type()
    {
        var audit = Subscription(Bicep(), "audit-sub");

        Assert.DoesNotContain("includedEventTypes", audit);
    }
}

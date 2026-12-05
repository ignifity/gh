using System.Text.Json;
using Gatehouse.Core;
using Xunit;

namespace Gatehouse.Intake.Tests;

/// <summary>
/// The door that asks for a check of the register against a snapshot of the standards
/// (essential outcome 1). It must turn a bad request away with the reason, publish exactly one
/// event for a good one, and answer with the id of the record the hub will write.
/// </summary>
public class ReassessmentAskTests
{
    private const string Good =
        """{"snapshotId":"snap-9f210ede3e89db07","mode":"preview","label":"ops-7/1","requestedBy":"reassessment workflow, run 7"}""";

    private sealed class Publisher : IEventPublisher
    {
        public List<OutboundEvent> Events { get; } = [];
        public Exception? Failure { get; init; }

        public Task PublishAsync(OutboundEvent outboundEvent, CancellationToken cancellationToken)
        {
            if (Failure is not null)
            {
                throw Failure;
            }

            Events.Add(outboundEvent);
            return Task.CompletedTask;
        }
    }

    [Fact]
    public void A_good_request_is_read_as_it_was_written()
    {
        var (ask, error) = ReassessmentAsks.Parse(Good);

        Assert.Null(error);
        Assert.Equal(new ReassessmentAsk("snap-9f210ede3e89db07", "preview", "ops-7/1", "reassessment workflow, run 7"), ask);
        Assert.Equal("flag", ReassessmentAsks.Parse(Good.Replace("preview", "flag")).Ask!.Mode);
        Assert.Null(ReassessmentAsks.Parse(Good.Replace(",\"requestedBy\":\"reassessment workflow, run 7\"", string.Empty)).Ask!.RequestedBy);
    }

    [Theory]
    [InlineData("", "empty")]
    [InlineData("not json", "not valid JSON")]
    [InlineData("[]", "JSON object")]
    [InlineData("""{"mode":"preview","label":"a"}""", "snapshotId")]
    [InlineData("""{"snapshotId":"snap-9F210EDE3E89DB07","mode":"preview","label":"a"}""", "snapshotId")]
    [InlineData("""{"snapshotId":"snap-9f21","mode":"preview","label":"a"}""", "snapshotId")]
    [InlineData("""{"snapshotId":"latest","mode":"preview","label":"a"}""", "snapshotId")]
    [InlineData("""{"snapshotId":"snap-9f210ede3e89db07","label":"a"}""", "mode")]
    [InlineData("""{"snapshotId":"snap-9f210ede3e89db07","mode":"apply","label":"a"}""", "mode")]
    [InlineData("""{"snapshotId":"snap-9f210ede3e89db07","mode":"Flag","label":"a"}""", "mode")]
    [InlineData("""{"snapshotId":"snap-9f210ede3e89db07","mode":true,"label":"a"}""", "mode")]
    [InlineData("""{"snapshotId":"snap-9f210ede3e89db07","mode":"preview"}""", "label")]
    [InlineData("""{"snapshotId":"snap-9f210ede3e89db07","mode":"preview","label":""}""", "label")]
    [InlineData("""{"snapshotId":"snap-9f210ede3e89db07","mode":"preview","label":"a|b"}""", "label")]
    [InlineData("""{"snapshotId":"snap-9f210ede3e89db07","mode":"preview","label":7}""", "label")]
    [InlineData("""{"snapshotId":"snap-9f210ede3e89db07","mode":"preview","label":"a","requestedBy":7}""", "requestedBy")]
    [InlineData("""{"snapshotId":"snap-9f210ede3e89db07","mode":"preview","label":"a","requestedBy":""}""", "requestedBy")]
    public void A_bad_request_is_turned_away_with_the_part_that_is_wrong(string body, string named)
    {
        var (ask, error) = ReassessmentAsks.Parse(body);

        Assert.Null(ask);
        Assert.Contains(named, error);
    }

    [Theory]
    [InlineData("snapshotId", "snap-9f210ede3e89db07")]
    [InlineData("label", "ops-7/1")]
    public void A_text_with_a_line_break_at_its_end_is_turned_away(string named, string value)
    {
        // The end mark of a pattern also stands before a last line break. The door holds each
        // text to its very end (11 Nov 2026).
        var body = Good.Replace($"\"{value}\"", $"\"{value}\\n\"");
        Assert.NotEqual(Good, body);

        var (ask, error) = ReassessmentAsks.Parse(body);

        Assert.Null(ask);
        Assert.Contains(named, error);
    }

    [Fact]
    public void A_label_or_a_body_that_is_too_long_is_turned_away()
    {
        Assert.Contains("label", ReassessmentAsks.Parse(Good.Replace("ops-7/1", new string('a', 81))).Error);
        Assert.Contains("longer than", ReassessmentAsks.Parse(Good.Replace("ops-7/1", new string('a', ReassessmentAsks.MaxBodyChars))).Error);
    }

    [Fact]
    public async Task A_good_request_publishes_one_event_and_answers_with_the_id_of_the_record()
    {
        var publisher = new Publisher();

        var answer = await ReassessmentAsks.HandleAsync(Good, publisher, CancellationToken.None);

        Assert.Equal(202, answer.Status);
        var sent = Assert.Single(publisher.Events);
        var expected = RunIdentity.ComputeReassessmentRunId("snap-9f210ede3e89db07", "preview", "ops-7/1");
        Assert.Equal(expected, answer.RunId);
        Assert.Equal("reassessment-" + expected, sent.Id);
        Assert.True(RunReader.IsRunId(expected)); // the read door takes it

        using var json = JsonDocument.Parse(answer.Body);
        Assert.Equal(expected, json.RootElement.GetProperty("runId").GetString());
        Assert.Equal("preview", json.RootElement.GetProperty("mode").GetString());
        Assert.Equal($"/api/runs/0/{expected}", json.RootElement.GetProperty("read").GetString());
    }

    [Fact]
    public async Task What_the_door_publishes_is_a_check_of_the_register_the_hub_accepts()
    {
        var publisher = new Publisher();
        await ReassessmentAsks.HandleAsync(Good, publisher, CancellationToken.None);

        var envelope = Assert.Single(publisher.Events).ToEnvelopeJson();
        var parsed = GatehouseEventParser.Parse(envelope);

        Assert.True(parsed.Ok, parsed.Error);
        Assert.Equal(EventTypes.ReassessmentRequired, parsed.Event!.Type);
        Assert.Equal(0, parsed.Event.WorkItemId); // about no single work item
        Assert.Equal(0, parsed.Event.Revision);
        Assert.Null(parsed.Event.Phase);
        Assert.Equal("workitems/0/revisions/0", parsed.Event.Subject);
        Assert.Equal(ReassessmentAsks.Source, parsed.Event.Source);
        Assert.Equal(new ReassessmentRequest("snap-9f210ede3e89db07", "preview", "ops-7/1"), parsed.Event.Reassessment);
        Assert.Null(parsed.Event.Evaluation);
        Assert.Equal("reassessment workflow, run 7", parsed.Event.RequestedByName);
        Assert.Null(parsed.Event.FromState); // no person moved a card

        // The session of the queue comes from data.workItemId, which must be a JSON number,
        // and the subject must begin as the queue's subscription asks.
        using var json = JsonDocument.Parse(envelope);
        Assert.Equal(JsonValueKind.Number, json.RootElement.GetProperty("data").GetProperty("workItemId").ValueKind);
        Assert.StartsWith("workitems/", json.RootElement.GetProperty("subject").GetString());
        Assert.False(json.RootElement.GetProperty("data").TryGetProperty("evaluation", out _));
    }

    [Fact]
    public async Task The_same_request_twice_is_the_same_event_and_another_label_or_mode_is_another_check()
    {
        var publisher = new Publisher();

        var first = await ReassessmentAsks.HandleAsync(Good, publisher, CancellationToken.None);
        var again = await ReassessmentAsks.HandleAsync(Good, publisher, CancellationToken.None);
        var relabelled = await ReassessmentAsks.HandleAsync(Good.Replace("ops-7/1", "ops-7/2"), publisher, CancellationToken.None);
        var flagging = await ReassessmentAsks.HandleAsync(Good.Replace("preview", "flag"), publisher, CancellationToken.None);

        Assert.Equal(first.RunId, again.RunId);
        Assert.Equal(publisher.Events[0].Id, publisher.Events[1].Id);
        Assert.NotEqual(first.RunId, relabelled.RunId);
        Assert.NotEqual(first.RunId, flagging.RunId);
    }

    [Fact]
    public async Task A_bad_request_publishes_nothing_and_a_publish_that_fails_is_not_answered_as_asked_for()
    {
        var publisher = new Publisher();

        var answer = await ReassessmentAsks.HandleAsync(Good.Replace("preview", "apply"), publisher, CancellationToken.None);

        Assert.Equal(400, answer.Status);
        Assert.Null(answer.RunId);
        Assert.Contains("mode", answer.Body);
        Assert.Empty(publisher.Events);

        await Assert.ThrowsAsync<InvalidOperationException>(() => ReassessmentAsks.HandleAsync(
            Good, new Publisher { Failure = new InvalidOperationException("Event Grid answered 503") }, CancellationToken.None));
    }

    [Fact]
    public async Task An_evaluation_request_carries_no_check_of_the_register()
    {
        var publisher = new Publisher();
        await EvaluationAsks.HandleAsync(
            """{"workItemId":5,"promptVersion":"assessment-v6","snapshotId":"snap-57f7ab55c8efe023","label":"batch-12/1"}""",
            publisher, CancellationToken.None);

        using var json = JsonDocument.Parse(Assert.Single(publisher.Events).ToEnvelopeJson());

        Assert.False(json.RootElement.GetProperty("data").TryGetProperty("reassessment", out _));
    }
}

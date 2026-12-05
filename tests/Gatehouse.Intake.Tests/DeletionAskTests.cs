using System.Text.Json;
using Gatehouse.Core;
using Xunit;

namespace Gatehouse.Intake.Tests;

/// <summary>
/// The door that asks for the run records of one system to be named or deleted (essential
/// outcome 3A; docs/data-control-design.md, section 7). It must turn a bad request away with
/// the reason, publish exactly one event for a good one, about the work item of the system,
/// and answer with the id of the record the hub will write. It deletes nothing itself.
/// </summary>
public class DeletionAskTests
{
    private const string Fingerprint = "del-0123456789abcdef";

    private const string Preview =
        """{"workItemId":14,"mode":"preview","label":"ops-7-1/preview","requestedBy":"deletion workflow, run 7"}""";

    private const string Delete =
        """{"workItemId":14,"mode":"delete","label":"ops-7-1/delete","expect":"del-0123456789abcdef","requestedBy":"deletion workflow, run 7"}""";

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
        var (preview, previewError) = DeletionAsks.Parse(Preview);
        var (delete, deleteError) = DeletionAsks.Parse(Delete);

        Assert.Null(previewError);
        Assert.Null(deleteError);
        Assert.Equal(new DeletionAsk(14, "preview", "ops-7-1/preview", null, "deletion workflow, run 7"), preview);
        Assert.Equal(new DeletionAsk(14, "delete", "ops-7-1/delete", Fingerprint, "deletion workflow, run 7"), delete);
        Assert.Null(DeletionAsks.Parse(Preview.Replace(",\"requestedBy\":\"deletion workflow, run 7\"", string.Empty)).Ask!.RequestedBy);
        Assert.Null(DeletionAsks.Parse(Preview.Replace("\"mode\"", "\"expect\":null,\"mode\"")).Ask!.Expect);
    }

    [Theory]
    [InlineData("", "empty")]
    [InlineData("not json", "not valid JSON")]
    [InlineData("[]", "JSON object")]
    [InlineData("""{"mode":"preview","label":"a"}""", "workItemId")]
    [InlineData("""{"workItemId":"14","mode":"preview","label":"a"}""", "workItemId")]
    [InlineData("""{"workItemId":0,"mode":"preview","label":"a"}""", "workItemId")]
    [InlineData("""{"workItemId":-14,"mode":"preview","label":"a"}""", "workItemId")]
    [InlineData("""{"workItemId":1.5,"mode":"preview","label":"a"}""", "workItemId")]
    [InlineData("""{"workItemId":true,"mode":"preview","label":"a"}""", "workItemId")]
    [InlineData("""{"workItemId":null,"mode":"preview","label":"a"}""", "workItemId")]
    [InlineData("""{"workItemId":99999999999999999999,"mode":"preview","label":"a"}""", "workItemId")]
    [InlineData("""{"workItemId":14,"label":"a"}""", "mode")]
    [InlineData("""{"workItemId":14,"mode":"purge","label":"a"}""", "mode")]
    [InlineData("""{"workItemId":14,"mode":"Delete","label":"a","expect":"del-0123456789abcdef"}""", "mode")]
    [InlineData("""{"workItemId":14,"mode":true,"label":"a"}""", "mode")]
    [InlineData("""{"workItemId":14,"mode":"preview"}""", "label")]
    [InlineData("""{"workItemId":14,"mode":"preview","label":""}""", "label")]
    [InlineData("""{"workItemId":14,"mode":"preview","label":"a|b"}""", "label")]
    [InlineData("""{"workItemId":14,"mode":"preview","label":7}""", "label")]
    [InlineData("""{"workItemId":14,"mode":"delete","label":"a"}""", "expect")]
    [InlineData("""{"workItemId":14,"mode":"delete","label":"a","expect":null}""", "expect")]
    [InlineData("""{"workItemId":14,"mode":"delete","label":"a","expect":7}""", "expect")]
    [InlineData("""{"workItemId":14,"mode":"delete","label":"a","expect":""}""", "expect")]
    [InlineData("""{"workItemId":14,"mode":"delete","label":"a","expect":"del-123"}""", "expect")]
    [InlineData("""{"workItemId":14,"mode":"delete","label":"a","expect":"del-0123456789ABCDEF"}""", "expect")]
    [InlineData("""{"workItemId":14,"mode":"delete","label":"a","expect":"run-0123456789abcdef"}""", "expect")]
    [InlineData("""{"workItemId":14,"mode":"preview","label":"a","expect":"del-0123456789abcdef"}""", "expect")]
    [InlineData("""{"workItemId":14,"mode":"preview","label":"a","requestedBy":7}""", "requestedBy")]
    [InlineData("""{"workItemId":14,"mode":"preview","label":"a","requestedBy":""}""", "requestedBy")]
    [InlineData("""{"workItemId":14,"mode":"delete","label":"a","expects":"del-0123456789abcdef"}""", "expects")]
    [InlineData("""{"workItemId":14,"mode":"preview","label":"a","force":true}""", "force")]
    public void A_bad_request_is_turned_away_with_the_part_that_is_wrong(string body, string named)
    {
        var (ask, error) = DeletionAsks.Parse(body);

        Assert.Null(ask);
        Assert.Contains(named, error);
    }

    [Theory]
    [InlineData("label", "ops-7-1/delete")]
    [InlineData("expect", "del-0123456789abcdef")]
    public void A_text_with_a_line_break_at_its_end_is_turned_away(string named, string value)
    {
        var body = Delete.Replace($"\"{value}\"", $"\"{value}\\n\"");
        Assert.NotEqual(Delete, body);

        var (ask, error) = DeletionAsks.Parse(body);

        Assert.Null(ask);
        Assert.Contains(named, error);
    }

    [Fact]
    public void A_label_or_a_body_that_is_too_long_is_turned_away()
    {
        Assert.Contains("label", DeletionAsks.Parse(Preview.Replace("ops-7-1/preview", new string('a', 81))).Error);
        Assert.NotNull(DeletionAsks.Parse(Preview.Replace("ops-7-1/preview", new string('a', 80))).Ask);
        Assert.Contains("longer than", DeletionAsks.Parse(Preview.Replace("ops-7-1/preview", new string('a', DeletionAsks.MaxBodyChars))).Error);
    }

    [Fact]
    public async Task A_good_request_publishes_one_event_and_answers_with_the_id_of_the_record()
    {
        var publisher = new Publisher();

        var answer = await DeletionAsks.HandleAsync(Delete, publisher, CancellationToken.None);

        Assert.Equal(202, answer.Status);
        var sent = Assert.Single(publisher.Events);
        var expected = RunIdentity.ComputeDeletionRunId(14, "delete", "ops-7-1/delete");
        Assert.Equal(expected, answer.RunId);
        Assert.Equal("deletion-" + expected, sent.Id);
        Assert.True(RunReader.IsRunId(expected)); // the read door takes it

        using var json = JsonDocument.Parse(answer.Body);
        Assert.Equal(expected, json.RootElement.GetProperty("runId").GetString());
        Assert.Equal(14, json.RootElement.GetProperty("workItemId").GetInt64());
        Assert.Equal("delete", json.RootElement.GetProperty("mode").GetString());
        Assert.Equal("ops-7-1/delete", json.RootElement.GetProperty("label").GetString());

        // The record of a deletion is not one of the records of the system: it is read under 0.
        Assert.Equal($"/api/runs/0/{expected}", json.RootElement.GetProperty("read").GetString());
        Assert.False(string.IsNullOrWhiteSpace(json.RootElement.GetProperty("note").GetString()));
    }

    [Fact]
    public async Task What_the_door_publishes_is_a_request_the_hub_accepts()
    {
        var publisher = new Publisher();
        await DeletionAsks.HandleAsync(Delete, publisher, CancellationToken.None);

        var envelope = Assert.Single(publisher.Events).ToEnvelopeJson();
        var parsed = GatehouseEventParser.Parse(envelope);

        Assert.True(parsed.Ok, parsed.Error);
        Assert.Equal(EventTypes.RecordsDeletionRequested, parsed.Event!.Type);
        Assert.Equal(14, parsed.Event.WorkItemId); // about the system, so it waits in the session of its work item
        Assert.Equal(0, parsed.Event.Revision);
        Assert.Null(parsed.Event.Phase);
        Assert.Equal("workitems/14/revisions/0", parsed.Event.Subject);
        Assert.Equal(DeletionAsks.Source, parsed.Event.Source);
        Assert.Equal(new DeletionRequest("delete", "ops-7-1/delete", Fingerprint), parsed.Event.Deletion);
        Assert.Null(parsed.Event.Evaluation);
        Assert.Null(parsed.Event.Reassessment);
        Assert.Equal("deletion workflow, run 7", parsed.Event.RequestedByName);
        Assert.Null(parsed.Event.FromState); // no person moved a card

        using var json = JsonDocument.Parse(envelope);
        var data = json.RootElement.GetProperty("data");
        Assert.Equal(JsonValueKind.Number, data.GetProperty("workItemId").ValueKind);
        Assert.StartsWith("workitems/", json.RootElement.GetProperty("subject").GetString());
        Assert.False(data.TryGetProperty("evaluation", out _));
        Assert.False(data.TryGetProperty("reassessment", out _));
    }

    [Fact]
    public async Task A_preview_is_published_without_a_fingerprint()
    {
        var publisher = new Publisher();
        await DeletionAsks.HandleAsync(Preview, publisher, CancellationToken.None);

        var envelope = Assert.Single(publisher.Events).ToEnvelopeJson();
        var parsed = GatehouseEventParser.Parse(envelope);

        Assert.True(parsed.Ok, parsed.Error);
        Assert.Equal(new DeletionRequest("preview", "ops-7-1/preview"), parsed.Event!.Deletion);
        using var json = JsonDocument.Parse(envelope);
        Assert.False(json.RootElement.GetProperty("data").GetProperty("deletion").TryGetProperty("expect", out _));
    }

    [Fact]
    public async Task The_same_request_twice_is_the_same_event_and_another_label_mode_or_system_is_another_record()
    {
        var publisher = new Publisher();

        var first = await DeletionAsks.HandleAsync(Preview, publisher, CancellationToken.None);
        var again = await DeletionAsks.HandleAsync(Preview, publisher, CancellationToken.None);
        var relabelled = await DeletionAsks.HandleAsync(Preview.Replace("ops-7-1/preview", "ops-7-2/preview"), publisher, CancellationToken.None);
        var deleting = await DeletionAsks.HandleAsync(Delete.Replace("ops-7-1/delete", "ops-7-1/preview"), publisher, CancellationToken.None);
        var other = await DeletionAsks.HandleAsync(Preview.Replace("\"workItemId\":14", "\"workItemId\":15"), publisher, CancellationToken.None);

        Assert.Equal(first.RunId, again.RunId);
        Assert.Equal(publisher.Events[0].Id, publisher.Events[1].Id);
        Assert.NotEqual(first.RunId, relabelled.RunId);
        Assert.NotEqual(first.RunId, deleting.RunId);
        Assert.NotEqual(first.RunId, other.RunId);
        Assert.Equal(5, publisher.Events.Count);
    }

    [Fact]
    public async Task A_bad_request_publishes_nothing_and_a_publish_that_fails_is_not_answered_as_asked_for()
    {
        var publisher = new Publisher();

        var answer = await DeletionAsks.HandleAsync(Delete.Replace(",\"expect\":\"del-0123456789abcdef\"", string.Empty), publisher, CancellationToken.None);

        Assert.Equal(400, answer.Status);
        Assert.Null(answer.RunId);
        Assert.Contains("expect", answer.Body);
        Assert.Empty(publisher.Events);

        await Assert.ThrowsAsync<InvalidOperationException>(() => DeletionAsks.HandleAsync(
            Delete, new Publisher { Failure = new InvalidOperationException("Event Grid answered 503") }, CancellationToken.None));
    }

    [Fact]
    public async Task The_other_doors_carry_no_deletion()
    {
        var publisher = new Publisher();
        await EvaluationAsks.HandleAsync(
            """{"workItemId":5,"promptVersion":"assessment-v6","snapshotId":"snap-57f7ab55c8efe023","label":"batch-12/1"}""",
            publisher, CancellationToken.None);
        await ReassessmentAsks.HandleAsync(
            """{"snapshotId":"snap-9f210ede3e89db07","mode":"preview","label":"ops-7/1"}""", publisher, CancellationToken.None);

        Assert.Equal(2, publisher.Events.Count);
        foreach (var sent in publisher.Events)
        {
            using var json = JsonDocument.Parse(sent.ToEnvelopeJson());
            Assert.False(json.RootElement.GetProperty("data").TryGetProperty("deletion", out _));
            Assert.NotEqual(EventTypes.RecordsDeletionRequested, sent.Type);
        }
    }

    [Fact]
    public void The_source_names_the_door()
    {
        Assert.Equal("/gatehouse/intake/deletions", DeletionAsks.Source);
    }
}

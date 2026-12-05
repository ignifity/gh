using System.Text.Json;
using Gatehouse.Core;
using Xunit;

namespace Gatehouse.Intake.Tests;

/// <summary>
/// The door that asks for an evaluation run. It must turn a bad request away with the reason,
/// publish exactly one event for a good one, and answer with the run id the hub will use, so
/// the caller can read the run.
/// </summary>
public class EvaluationAskTests
{
    private const string Good =
        """{"workItemId":5,"promptVersion":"assessment-v6","snapshotId":"snap-57f7ab55c8efe023","label":"batch-12/1","requestedBy":"ops workflow, run 7"}""";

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

    // ---- A register entry in place of a card (11 Nov 2026) ----

    private const string OfAnEntry =
        """{"entry":"kettle-watcher","promptVersion":"assessment-v10","snapshotId":"snap-9f210ede3e89db07","label":"ops-1.1/kettle-watcher/1"}""";

    [Fact]
    public void A_request_for_a_register_entry_is_about_no_work_item()
    {
        var (ask, error) = EvaluationAsks.Parse(OfAnEntry);

        Assert.Null(error);
        Assert.Equal(new EvaluationAsk(0, "assessment-v10", "snap-9f210ede3e89db07", "ops-1.1/kettle-watcher/1", null, "kettle-watcher"), ask);
    }

    [Theory]
    [InlineData("""{"workItemId":5,"entry":"kettle-watcher","promptVersion":"assessment-v10","snapshotId":"snap-9f210ede3e89db07","label":"a"}""")]
    [InlineData("""{"promptVersion":"assessment-v10","snapshotId":"snap-9f210ede3e89db07","label":"a"}""")]
    [InlineData("""{"workItemId":null,"entry":null,"promptVersion":"assessment-v10","snapshotId":"snap-9f210ede3e89db07","label":"a"}""")]
    public void A_request_names_a_card_or_an_entry_and_never_both_or_neither(string body)
    {
        var (ask, error) = EvaluationAsks.Parse(body);

        Assert.Null(ask);
        Assert.Contains("One of the two", error);
    }

    [Theory]
    [InlineData("\"../prompts/assessment-v4\"")]
    [InlineData("\"Kettle\"")]
    [InlineData("\"kettle watcher\"")]
    [InlineData("\"\"")]
    [InlineData("7")]
    public void An_entry_name_that_could_not_be_a_file_of_the_register_is_turned_away(string entry)
    {
        var body = OfAnEntry.Replace("\"kettle-watcher\",\"promptVersion\"", entry + ",\"promptVersion\"");

        var (ask, error) = EvaluationAsks.Parse(body);

        Assert.Null(ask);
        Assert.Contains("entry must be the name of a register entry", error);
    }

    [Fact]
    public void A_work_item_id_of_zero_is_still_turned_away_for_a_card()
    {
        var (ask, error) = EvaluationAsks.Parse(Good.Replace("\"workItemId\":5", "\"workItemId\":0"));

        Assert.Null(ask);
        Assert.Contains("above 0", error);
    }

    [Fact]
    public async Task The_event_for_an_entry_names_it_carries_no_content_and_is_what_the_hub_accepts()
    {
        var publisher = new Publisher();

        var answer = await EvaluationAsks.HandleAsync(OfAnEntry, publisher, CancellationToken.None);

        Assert.Equal(202, answer.Status);
        var published = Assert.Single(publisher.Events);
        Assert.Equal("workitems/0/revisions/0", published.Subject);
        Assert.Equal(0, published.Data.WorkItemId);
        Assert.Equal("kettle-watcher", published.Data.Evaluation!.Entry);

        // The envelope holds the name and nothing of the registration.
        var envelope = published.ToEnvelopeJson();
        using var json = JsonDocument.Parse(envelope);
        var evaluation = json.RootElement.GetProperty("data").GetProperty("evaluation");
        Assert.Equal(["promptVersion", "snapshotId", "label", "entry"], evaluation.EnumerateObject().Select(property => property.Name));

        // Producer and consumer held together: the hub's parser reads it, and the id the door
        // answered with is the id the hub's formula gives.
        var parsed = GatehouseEventParser.Parse(envelope);
        Assert.True(parsed.Ok, parsed.Error);
        Assert.Equal("kettle-watcher", parsed.Event!.Evaluation!.Entry);
        var id = RunIdentity.ComputeEvaluationRunId(
            0, 0, EvaluationAsks.AssessmentPhase, "assessment-v10", "snap-9f210ede3e89db07", "ops-1.1/kettle-watcher/1", "kettle-watcher");
        Assert.Equal(id, answer.RunId);
        Assert.Equal("evaluation-" + id, published.Id);
    }

    [Fact]
    public async Task The_answer_for_an_entry_says_where_to_read_the_run()
    {
        var answer = await EvaluationAsks.HandleAsync(OfAnEntry, new Publisher(), CancellationToken.None);

        using var json = JsonDocument.Parse(answer.Body);
        Assert.Equal("kettle-watcher", json.RootElement.GetProperty("entry").GetString());
        Assert.Equal(0, json.RootElement.GetProperty("workItemId").GetInt64());
        Assert.Equal($"/api/runs/0/{answer.RunId}", json.RootElement.GetProperty("read").GetString());
    }

    [Fact]
    public async Task The_event_for_a_card_has_no_entry_at_all()
    {
        var publisher = new Publisher();

        await EvaluationAsks.HandleAsync(Good, publisher, CancellationToken.None);

        using var json = JsonDocument.Parse(Assert.Single(publisher.Events).ToEnvelopeJson());
        Assert.False(json.RootElement.GetProperty("data").GetProperty("evaluation").TryGetProperty("entry", out _));
    }

    // ---- A judge named in place of the serving one (13 Nov 2026; essential outcome 3A) ----

    private const string OfAJudge =
        """{"entry":"kettle-watcher","promptVersion":"assessment-v11","snapshotId":"snap-0dc5fea249299ab9","label":"ops-1.1/kettle-watcher/1","judge":"canada-east-gpt-4o"}""";

    [Fact]
    public void A_request_may_name_the_judge_the_run_is_asked_of()
    {
        var (ask, error) = EvaluationAsks.Parse(OfAJudge);

        Assert.Null(error);
        Assert.Equal("canada-east-gpt-4o", ask!.Judge);
        Assert.Equal("kettle-watcher", ask.Entry);
        Assert.Null(EvaluationAsks.Parse(Good).Ask!.Judge);
        Assert.Null(EvaluationAsks.Parse(OfAJudge.Replace("\"canada-east-gpt-4o\"", "null")).Ask!.Judge);
    }

    [Theory]
    [InlineData("\"Canada-East\"")]
    [InlineData("\"canada east\"")]
    [InlineData("\"canada:east\"")]
    [InlineData("\"\"")]
    [InlineData("7")]
    [InlineData("{}")]
    [InlineData("true")]
    public void A_judge_that_is_not_a_name_is_turned_away_at_the_door(string judge)
    {
        // A request that tried to name a judge and failed must not be asked of another judge.
        var (ask, error) = EvaluationAsks.Parse(OfAJudge.Replace("\"canada-east-gpt-4o\"", judge));

        Assert.Null(ask);
        Assert.StartsWith("judge must be the name of a judge the hub is configured with", error);
    }

    [Fact]
    public async Task The_event_names_the_judge_and_is_what_the_hub_accepts()
    {
        var publisher = new Publisher();

        var answer = await EvaluationAsks.HandleAsync(OfAJudge, publisher, CancellationToken.None);

        Assert.Equal(202, answer.Status);
        var envelope = Assert.Single(publisher.Events).ToEnvelopeJson();
        using var json = JsonDocument.Parse(envelope);
        var evaluation = json.RootElement.GetProperty("data").GetProperty("evaluation");
        // The name of the judge and nothing of where it is: the hub holds that.
        Assert.Equal(["promptVersion", "snapshotId", "label", "entry", "judge"], evaluation.EnumerateObject().Select(property => property.Name));
        Assert.Equal("canada-east-gpt-4o", evaluation.GetProperty("judge").GetString());

        var parsed = GatehouseEventParser.Parse(envelope);
        Assert.True(parsed.Ok, parsed.Error);
        Assert.Equal("canada-east-gpt-4o", parsed.Event!.Evaluation!.Judge);

        using var said = JsonDocument.Parse(answer.Body);
        Assert.Equal("canada-east-gpt-4o", said.RootElement.GetProperty("judge").GetString());
    }

    [Fact]
    public async Task The_event_of_a_request_that_names_no_judge_has_no_judge_at_all()
    {
        var publisher = new Publisher();

        var answer = await EvaluationAsks.HandleAsync(OfAnEntry, publisher, CancellationToken.None);

        using var json = JsonDocument.Parse(Assert.Single(publisher.Events).ToEnvelopeJson());
        Assert.False(json.RootElement.GetProperty("data").GetProperty("evaluation").TryGetProperty("judge", out _));
        using var said = JsonDocument.Parse(answer.Body);
        Assert.Equal(JsonValueKind.Null, said.RootElement.GetProperty("judge").ValueKind);
    }

    [Fact]
    public void The_judge_is_no_part_of_the_id_of_a_run_and_the_label_keeps_two_runs_apart()
    {
        // The label of a run is new for every run of a batch, so two runs of two judges never
        // share an id, and an id from before a judge could be named is the id it always was.
        var (ask, _) = EvaluationAsks.Parse(OfAJudge);

        Assert.Equal(EvaluationAsks.RunId(ask! with { Judge = null }), EvaluationAsks.RunId(ask));
    }

    [Fact]
    public void Two_entries_asked_with_one_label_get_two_run_ids()
    {
        var one = new EvaluationAsk(0, "assessment-v10", "snap-9f210ede3e89db07", "batch/1", null, "kettle-watcher");

        Assert.NotEqual(EvaluationAsks.RunId(one), EvaluationAsks.RunId(one with { Entry = "tea-brewer" }));
    }

    [Fact]
    public void A_good_request_is_read_as_it_was_written()
    {
        var (ask, error) = EvaluationAsks.Parse(Good);

        Assert.Null(error);
        Assert.Equal(new EvaluationAsk(5, "assessment-v6", "snap-57f7ab55c8efe023", "batch-12/1", "ops workflow, run 7"), ask);
    }

    [Fact]
    public void Who_asked_is_optional()
    {
        var (ask, error) = EvaluationAsks.Parse(Good.Replace(",\"requestedBy\":\"ops workflow, run 7\"", string.Empty));

        Assert.Null(error);
        Assert.Null(ask!.RequestedBy);
    }

    [Theory]
    [InlineData("", "empty")]
    [InlineData("not json", "not valid JSON")]
    [InlineData("[]", "JSON object")]
    [InlineData("""{"promptVersion":"assessment-v6","snapshotId":"snap-57f7ab55c8efe023","label":"a"}""", "workItemId")]
    [InlineData("""{"workItemId":"5","promptVersion":"assessment-v6","snapshotId":"snap-57f7ab55c8efe023","label":"a"}""", "workItemId")]
    [InlineData("""{"workItemId":0,"promptVersion":"assessment-v6","snapshotId":"snap-57f7ab55c8efe023","label":"a"}""", "workItemId")]
    [InlineData("""{"workItemId":5.5,"promptVersion":"assessment-v6","snapshotId":"snap-57f7ab55c8efe023","label":"a"}""", "workItemId")]
    [InlineData("""{"workItemId":5,"snapshotId":"snap-57f7ab55c8efe023","label":"a"}""", "promptVersion")]
    [InlineData("""{"workItemId":5,"promptVersion":"../assessment-v6","snapshotId":"snap-57f7ab55c8efe023","label":"a"}""", "promptVersion")]
    [InlineData("""{"workItemId":5,"promptVersion":"assessment v6","snapshotId":"snap-57f7ab55c8efe023","label":"a"}""", "promptVersion")]
    [InlineData("""{"workItemId":5,"promptVersion":"assessment-v6","label":"a"}""", "snapshotId")]
    [InlineData("""{"workItemId":5,"promptVersion":"assessment-v6","snapshotId":"snap-57F7AB55C8EFE023","label":"a"}""", "snapshotId")]
    [InlineData("""{"workItemId":5,"promptVersion":"assessment-v6","snapshotId":"snap-57f7","label":"a"}""", "snapshotId")]
    [InlineData("""{"workItemId":5,"promptVersion":"assessment-v6","snapshotId":"latest","label":"a"}""", "snapshotId")]
    [InlineData("""{"workItemId":5,"promptVersion":"assessment-v6","snapshotId":"snap-57f7ab55c8efe023"}""", "label")]
    [InlineData("""{"workItemId":5,"promptVersion":"assessment-v6","snapshotId":"snap-57f7ab55c8efe023","label":""}""", "label")]
    [InlineData("""{"workItemId":5,"promptVersion":"assessment-v6","snapshotId":"snap-57f7ab55c8efe023","label":"a|b"}""", "label")]
    [InlineData("""{"workItemId":5,"promptVersion":"assessment-v6","snapshotId":"snap-57f7ab55c8efe023","label":7}""", "label")]
    [InlineData("""{"workItemId":5,"promptVersion":"assessment-v6","snapshotId":"snap-57f7ab55c8efe023","label":"a","requestedBy":7}""", "requestedBy")]
    [InlineData("""{"workItemId":5,"promptVersion":"assessment-v6","snapshotId":"snap-57f7ab55c8efe023","label":"a","requestedBy":""}""", "requestedBy")]
    public void A_bad_request_is_turned_away_with_the_part_that_is_wrong(string body, string named)
    {
        var (ask, error) = EvaluationAsks.Parse(body);

        Assert.Null(ask);
        Assert.Contains(named, error);
    }

    [Theory]
    [InlineData("promptVersion", "assessment-v6")]
    [InlineData("snapshotId", "snap-57f7ab55c8efe023")]
    [InlineData("label", "batch-12/1")]
    public void A_text_with_a_line_break_at_its_end_is_turned_away(string named, string value)
    {
        // The end mark of a pattern also stands before a last line break. The door holds each
        // text to its very end, so what it takes is what the published interface says (11 Nov 2026).
        var body = Good.Replace($"\"{value}\"", $"\"{value}\\n\"");
        Assert.NotEqual(Good, body);

        var (ask, error) = EvaluationAsks.Parse(body);

        Assert.Null(ask);
        Assert.Contains(named, error);
    }

    [Fact]
    public void A_label_longer_than_80_characters_is_turned_away()
    {
        var (ask, error) = EvaluationAsks.Parse(Good.Replace("batch-12/1", new string('a', 81)));

        Assert.Null(ask);
        Assert.Contains("label", error);
    }

    [Fact]
    public void A_body_that_is_too_long_is_turned_away_before_it_is_parsed()
    {
        var (ask, error) = EvaluationAsks.Parse(Good.Replace("batch-12/1", "b" + new string(' ', EvaluationAsks.MaxBodyChars)));

        Assert.Null(ask);
        Assert.Contains("longer than", error);
    }

    [Fact]
    public async Task A_good_request_publishes_one_event_and_answers_with_the_run_id()
    {
        var publisher = new Publisher();

        var answer = await EvaluationAsks.HandleAsync(Good, publisher, CancellationToken.None);

        Assert.Equal(202, answer.Status);
        var sent = Assert.Single(publisher.Events);
        var expectedRunId = RunIdentity.ComputeEvaluationRunId(5, 0, 1, "assessment-v6", "snap-57f7ab55c8efe023", "batch-12/1");
        Assert.Equal(expectedRunId, answer.RunId);
        Assert.Equal("evaluation-" + expectedRunId, sent.Id);

        using var json = JsonDocument.Parse(answer.Body);
        Assert.Equal(expectedRunId, json.RootElement.GetProperty("runId").GetString());
        Assert.Equal(5, json.RootElement.GetProperty("workItemId").GetInt64());
        Assert.Equal($"/api/runs/5/{expectedRunId}", json.RootElement.GetProperty("read").GetString());
    }

    [Fact]
    public async Task What_the_door_publishes_is_an_evaluation_request_the_hub_accepts()
    {
        var publisher = new Publisher();
        await EvaluationAsks.HandleAsync(Good, publisher, CancellationToken.None);

        var parsed = GatehouseEventParser.Parse(Assert.Single(publisher.Events).ToEnvelopeJson());

        Assert.True(parsed.Ok, parsed.Error);
        Assert.Equal(EventTypes.AssessmentRequested, parsed.Event!.Type);
        Assert.Equal(5, parsed.Event.WorkItemId);
        Assert.Equal(0, parsed.Event.Revision); // the card as it stands
        Assert.Equal(EvaluationAsks.AssessmentPhase, parsed.Event.Phase);
        Assert.Equal("workitems/5/revisions/0", parsed.Event.Subject);
        Assert.Equal(EvaluationAsks.Source, parsed.Event.Source);
        Assert.Equal(new EvaluationRequest("assessment-v6", "snap-57f7ab55c8efe023", "batch-12/1"), parsed.Event.Evaluation);
        Assert.Equal("ops workflow, run 7", parsed.Event.RequestedByName);
        Assert.Null(parsed.Event.RequestedById);
        Assert.Null(parsed.Event.FromState); // no person moved a card
        Assert.Null(parsed.Event.ToState);
    }

    [Fact]
    public async Task The_work_item_id_is_a_json_number_so_the_session_mapping_holds()
    {
        var publisher = new Publisher();
        await EvaluationAsks.HandleAsync(Good, publisher, CancellationToken.None);

        using var envelope = JsonDocument.Parse(Assert.Single(publisher.Events).ToEnvelopeJson());

        Assert.Equal(JsonValueKind.Number, envelope.RootElement.GetProperty("data").GetProperty("workItemId").ValueKind);
    }

    [Fact]
    public async Task The_same_request_twice_is_the_same_event_and_the_same_run()
    {
        var publisher = new Publisher();

        var first = await EvaluationAsks.HandleAsync(Good, publisher, CancellationToken.None);
        var second = await EvaluationAsks.HandleAsync(Good, publisher, CancellationToken.None);

        Assert.Equal(first.RunId, second.RunId);
        Assert.Equal(publisher.Events[0].Id, publisher.Events[1].Id);
    }

    [Fact]
    public async Task Another_label_is_another_run()
    {
        var publisher = new Publisher();

        var first = await EvaluationAsks.HandleAsync(Good, publisher, CancellationToken.None);
        var second = await EvaluationAsks.HandleAsync(Good.Replace("batch-12/1", "batch-12/2"), publisher, CancellationToken.None);

        Assert.NotEqual(first.RunId, second.RunId);
        Assert.NotEqual(publisher.Events[0].Id, publisher.Events[1].Id);
    }

    [Fact]
    public async Task A_bad_request_publishes_nothing()
    {
        var publisher = new Publisher();

        var answer = await EvaluationAsks.HandleAsync(Good.Replace("snap-57f7ab55c8efe023", "latest"), publisher, CancellationToken.None);

        Assert.Equal(400, answer.Status);
        Assert.Null(answer.RunId);
        Assert.Contains("snapshotId", answer.Body);
        Assert.Empty(publisher.Events);
    }

    [Fact]
    public async Task A_publish_that_fails_is_not_answered_as_asked_for()
    {
        var publisher = new Publisher { Failure = new InvalidOperationException("Event Grid answered 503") };

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => EvaluationAsks.HandleAsync(Good, publisher, CancellationToken.None));
    }

    [Fact]
    public void An_event_from_a_service_hook_carries_no_evaluation()
    {
        // The evaluation part is written only when it is asked for: a live event is unchanged.
        var notification = ServiceHookParser.Parse(Fixtures.AISystemEntersDrafting).Notification!;
        var rule = new TriggerRule("AISystem", "Drafting", null, EventTypes.AssessmentRequested, 1);

        var envelope = OutboundEvent.From(notification, rule).ToEnvelopeJson();

        Assert.DoesNotContain("evaluation", envelope);
    }
}

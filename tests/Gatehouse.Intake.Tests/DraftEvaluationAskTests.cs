using System.Text.Json;
using Gatehouse.Core;
using Xunit;

namespace Gatehouse.Intake.Tests;

/// <summary>
/// The evaluation door for a draft registration of the intake (slice 3 of docs/intake/plan.md):
/// a request that names a source of the test set. The door turns a bad request away with the
/// reason, publishes exactly one event for a good one, and answers with the run id the hub will
/// use. A request that names no source is read as it always was.
/// </summary>
public class DraftEvaluationAskTests
{
    private const string Good =
        """{"source":"01-staffing-forecaster-chat","promptVersion":"registration-draft-v1","label":"batch-1/01/1","requestedBy":"a workflow, run 7"}""";

    private const string OfAnAssessment =
        """{"workItemId":5,"promptVersion":"assessment-v6","snapshotId":"snap-57f7ab55c8efe023","label":"batch-12/1"}""";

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
        var (ask, error) = DraftEvaluationAsks.Parse(Good);

        Assert.Null(error);
        Assert.Equal(new DraftEvaluationAsk("registration-draft-v1", "batch-1/01/1", "01-staffing-forecaster-chat", "a workflow, run 7"), ask);
    }

    [Fact]
    public void Who_asked_and_the_judge_are_optional_and_a_judge_is_read()
    {
        var (plain, _) = DraftEvaluationAsks.Parse("""{"source":"10-meeting-notes-helper-chat","promptVersion":"registration-draft-v12","label":"a"}""");
        var (named, error) = DraftEvaluationAsks.Parse(
            """{"source":"10-meeting-notes-helper-chat","promptVersion":"registration-draft-v12","label":"a","judge":"drafter-canada","requestedBy":null}""");

        Assert.Equal(new DraftEvaluationAsk("registration-draft-v12", "a", "10-meeting-notes-helper-chat"), plain);
        Assert.Null(error);
        Assert.Equal("drafter-canada", named!.Judge);
        Assert.Null(named.RequestedBy);
    }

    [Theory]
    [InlineData("", "empty")]
    [InlineData("   ", "empty")]
    [InlineData("not json", "not valid JSON")]
    [InlineData("[]", "JSON object")]
    [InlineData("""{"promptVersion":"registration-draft-v1","label":"a"}""", "source must be")]
    [InlineData("""{"source":7,"promptVersion":"registration-draft-v1","label":"a"}""", "source must be")]
    [InlineData("""{"source":"../sources/01","promptVersion":"registration-draft-v1","label":"a"}""", "source must be")]
    [InlineData("""{"source":"01-staffing-forecaster-chat.txt","promptVersion":"registration-draft-v1","label":"a"}""", "source must be")]
    [InlineData("""{"source":"Staffing","promptVersion":"registration-draft-v1","label":"a"}""", "source must be")]
    [InlineData("""{"source":"01-staffing-forecaster-chat","label":"a"}""", "promptVersion must name")]
    [InlineData("""{"source":"01-staffing-forecaster-chat","promptVersion":"assessment-v15","label":"a"}""", "promptVersion must name")]
    [InlineData("""{"source":"01-staffing-forecaster-chat","promptVersion":"registration-draft-v","label":"a"}""", "promptVersion must name")]
    [InlineData("""{"source":"01-staffing-forecaster-chat","promptVersion":"registration-draft-v0","label":"a"}""", "promptVersion must name")]
    [InlineData("""{"source":"01-staffing-forecaster-chat","promptVersion":"registration-draft-v01","label":"a"}""", "promptVersion must name")]
    [InlineData("""{"source":"01-staffing-forecaster-chat","promptVersion":"registration-draft-v1x","label":"a"}""", "promptVersion must name")]
    [InlineData("""{"source":"01-staffing-forecaster-chat","promptVersion":"registration-draft-v1/../x","label":"a"}""", "promptVersion must name")]
    [InlineData("""{"source":"01-staffing-forecaster-chat","promptVersion":"registration-card-v1","label":"a"}""", "promptVersion must name")]
    [InlineData("""{"source":"01-staffing-forecaster-chat","promptVersion":"draft-v1","label":"a"}""", "promptVersion must name")]
    [InlineData("""{"card":"01-staffing-forecaster-chat","promptVersion":"registration-draft-v1","label":"a"}""", "holds source, promptVersion and label")]
    [InlineData("""{"source":"01-staffing-forecaster-chat","card":"01-staffing-forecaster-chat","promptVersion":"registration-draft-v1","label":"a"}""", "names no work item")]
    [InlineData("""{"source":"01-staffing-forecaster-chat","promptVersion":"registration-draft-v1"}""", "label must be")]
    [InlineData("""{"source":"01-staffing-forecaster-chat","promptVersion":"registration-draft-v1","label":""}""", "label must be")]
    [InlineData("""{"source":"01-staffing-forecaster-chat","promptVersion":"registration-draft-v1","label":"a|b"}""", "label must be")]
    [InlineData("""{"source":"01-staffing-forecaster-chat","promptVersion":"registration-draft-v1","label":7}""", "label must be")]
    [InlineData("""{"source":"01-staffing-forecaster-chat","promptVersion":"registration-draft-v1","label":"a","requestedBy":7}""", "requestedBy")]
    [InlineData("""{"source":"01-staffing-forecaster-chat","promptVersion":"registration-draft-v1","label":"a","requestedBy":""}""", "requestedBy")]
    [InlineData("""{"source":"01-staffing-forecaster-chat","promptVersion":"registration-draft-v1","label":"a","judge":"Not A Judge"}""", "judge must be")]
    [InlineData("""{"source":"01-staffing-forecaster-chat","promptVersion":"registration-draft-v1","label":"a","judge":7}""", "judge must be")]
    public void A_bad_request_is_turned_away_with_the_reason(string body, string reason)
    {
        var (ask, error) = DraftEvaluationAsks.Parse(body);

        Assert.Null(ask);
        Assert.Contains(reason, error);
    }

    [Theory]
    [InlineData("\"workItemId\":5")]
    [InlineData("\"entry\":\"kettle-watcher\"")]
    [InlineData("\"snapshotId\":\"snap-57f7ab55c8efe023\"")]
    [InlineData("\"description\":\"The text of a source.\"")]
    [InlineData("\"text\":\"The text of a source.\"")]
    [InlineData("\"title\":\"A title\"")]
    public void A_request_for_a_draft_takes_nothing_beside_its_five_parts(string part)
    {
        var (ask, error) = DraftEvaluationAsks.Parse(Good.Replace("}", "," + part + "}"));

        Assert.Null(ask);
        Assert.Contains("names no work item, no register entry and no snapshot", error);
        Assert.Contains("carries no text of a source", error);
    }

    [Fact]
    public void A_body_that_is_too_long_is_refused_before_it_is_read()
    {
        var body = Good.Replace("a workflow, run 7", new string('a', EvaluationAsks.MaxBodyChars));

        Assert.Contains("longer than", DraftEvaluationAsks.Parse(body).Error);
        Assert.False(DraftEvaluationAsks.Names(body));
    }

    [Theory]
    [InlineData(Good, true)]
    [InlineData("""{"source":""}""", true)]
    [InlineData("""{"source":7,"workItemId":5}""", true)]
    [InlineData(OfAnAssessment, false)]
    [InlineData("""{"entry":"kettle-watcher","promptVersion":"assessment-v10","snapshotId":"snap-9f210ede3e89db07","label":"a"}""", false)]
    [InlineData("""{"source":null,"workItemId":5}""", false)]
    [InlineData("""{"card":"01-staffing-forecaster-chat","promptVersion":"registration-draft-v1","label":"a"}""", false)]
    [InlineData("""["source"]""", false)]
    [InlineData("\"source\"", false)]
    [InlineData("not json", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Only_a_body_that_names_a_source_is_read_as_a_request_for_a_draft(string? body, bool names)
    {
        Assert.Equal(names, DraftEvaluationAsks.Names(body));
    }

    [Theory]
    [InlineData("registration-draft-v1", true)]
    [InlineData("registration-draft-v10", true)]
    [InlineData("registration-draft-v0", false)]
    [InlineData("registration-draft-v", false)]
    [InlineData("registration-draft-v1 ", false)]
    [InlineData("Registration-draft-v1", false)]
    [InlineData("assessment-v1", false)]
    public void A_prompt_of_the_intake_is_told_by_its_name(string name, bool isOne)
    {
        Assert.Equal(isOne, DraftEvaluationAsks.IsPromptOfTheIntake(name));
    }

    [Fact]
    public async Task The_evaluation_door_publishes_one_event_for_a_draft_and_answers_with_the_run_id_of_the_hub()
    {
        var publisher = new Publisher();

        var answer = await EvaluationAsks.HandleAsync(Good, publisher, CancellationToken.None);

        var runId = RunIdentity.ComputeDraftEvaluationRunId(1, "registration-draft-v1", "batch-1/01/1", "01-staffing-forecaster-chat");
        Assert.Equal(202, answer.Status);
        Assert.Equal(runId, answer.RunId);
        using var body = JsonDocument.Parse(answer.Body);
        Assert.Equal(runId, body.RootElement.GetProperty("runId").GetString());
        Assert.Equal("01-staffing-forecaster-chat", body.RootElement.GetProperty("source").GetString());
        Assert.Equal("registration-draft-v1", body.RootElement.GetProperty("promptVersion").GetString());
        Assert.Equal("batch-1/01/1", body.RootElement.GetProperty("label").GetString());
        Assert.Equal(JsonValueKind.Null, body.RootElement.GetProperty("judge").ValueKind);
        Assert.Equal("/api/runs/0/" + runId, body.RootElement.GetProperty("read").GetString());
        Assert.Contains("drafts from a source of the test set and touches no card of the board", body.RootElement.GetProperty("note").GetString());

        var published = Assert.Single(publisher.Events);
        Assert.Equal("draft-" + runId, published.Id);
        Assert.Equal(EventTypes.RequirementRequested, published.Type);
        Assert.Equal(EvaluationAsks.Source, published.Source);
        Assert.Equal("workitems/0/revisions/0", published.Subject);
        Assert.Equal(0, published.Data.WorkItemId);
        Assert.Equal(0, published.Data.Revision);
        Assert.Equal(1, published.Data.Phase);
        Assert.Equal(new RequestedBy(null, "a workflow, run 7"), published.Data.RequestedBy);
        Assert.Equal(new DraftEvaluationData("registration-draft-v1", "batch-1/01/1", "01-staffing-forecaster-chat"), published.Data.DraftEvaluation);
        Assert.Null(published.Data.Evaluation);
    }

    [Fact]
    public async Task What_the_door_publishes_is_an_event_the_hub_reads_as_that_request()
    {
        var publisher = new Publisher();
        var body = Good.Replace("}", ",\"judge\":\"drafter-canada\"}");

        var answer = await EvaluationAsks.HandleAsync(body, publisher, CancellationToken.None, signedIn: "principal0123456789ab");

        var envelope = Assert.Single(publisher.Events).ToEnvelopeJson();
        var parsed = GatehouseEventParser.Parse(envelope);
        Assert.True(parsed.Ok, parsed.Error);
        Assert.Equal(
            new DraftEvaluationRequest("registration-draft-v1", "batch-1/01/1", "01-staffing-forecaster-chat", "drafter-canada"), parsed.Event!.DraftEvaluation);
        Assert.Equal(0, parsed.Event.WorkItemId);
        Assert.Equal(1, parsed.Event.Phase);
        Assert.Equal("a workflow, run 7", parsed.Event.RequestedByName);
        Assert.Equal("principal0123456789ab", parsed.Event.RequestedById);
        // The id the door answers is the id the hub works out from the event.
        var asked = parsed.Event.DraftEvaluation!;
        Assert.Equal(answer.RunId, RunIdentity.ComputeDraftEvaluationRunId(DraftEvaluationRequest.Gate, asked.PromptVersion, asked.Label, asked.Source));
        // No text of a source can ride: the event names the source and holds nothing else of it.
        Assert.DoesNotContain("description", envelope);
        Assert.DoesNotContain("title", envelope);
        Assert.DoesNotContain("text", envelope);
    }

    [Fact]
    public async Task A_bad_request_for_a_draft_publishes_nothing_and_says_why()
    {
        var publisher = new Publisher();

        var answer = await EvaluationAsks.HandleAsync(Good.Replace("registration-draft-v1", "assessment-v15"), publisher, CancellationToken.None);

        Assert.Equal(400, answer.Status);
        Assert.Null(answer.RunId);
        Assert.Contains("promptVersion must name a prompt file of the intake", answer.Body);
        Assert.Empty(publisher.Events);
    }

    [Fact]
    public async Task A_request_that_names_a_source_and_a_work_item_is_refused_and_starts_no_assessment()
    {
        var publisher = new Publisher();
        var both = OfAnAssessment.Replace("}", ",\"source\":\"01-staffing-forecaster-chat\"}");

        var answer = await EvaluationAsks.HandleAsync(both, publisher, CancellationToken.None);

        Assert.Equal(400, answer.Status);
        Assert.Contains("names no work item", answer.Body);
        Assert.Empty(publisher.Events);
    }

    [Fact]
    public async Task A_request_that_names_a_card_as_the_kind_of_draft_before_did_is_no_request_for_a_draft_and_publishes_nothing()
    {
        var publisher = new Publisher();
        const string ofTheKindBefore = """{"card":"01-staffing-forecaster-chat","promptVersion":"registration-draft-v1","label":"a"}""";

        var answer = await EvaluationAsks.HandleAsync(ofTheKindBefore, publisher, CancellationToken.None);

        Assert.False(DraftEvaluationAsks.Names(ofTheKindBefore));
        Assert.Equal(400, answer.Status);
        Assert.Null(answer.RunId);
        Assert.Empty(publisher.Events);
        Assert.DoesNotContain("A request for a draft registration holds", answer.Body);
    }

    [Fact]
    public async Task A_request_that_names_no_source_is_an_evaluation_of_an_assessment_as_before()
    {
        var publisher = new Publisher();

        var answer = await EvaluationAsks.HandleAsync(OfAnAssessment, publisher, CancellationToken.None);

        Assert.Equal(202, answer.Status);
        var published = Assert.Single(publisher.Events);
        Assert.Equal(EventTypes.AssessmentRequested, published.Type);
        Assert.Null(published.Data.DraftEvaluation);
        Assert.Equal(new EvaluationData("assessment-v6", "snap-57f7ab55c8efe023", "batch-12/1"), published.Data.Evaluation);
        Assert.DoesNotContain("draftEvaluation", published.ToEnvelopeJson());
        Assert.Equal(RunIdentity.ComputeEvaluationRunId(5, 0, 1, "assessment-v6", "snap-57f7ab55c8efe023", "batch-12/1"), answer.RunId);
    }

    [Fact]
    public async Task A_publish_that_fails_throws_and_nothing_is_answered()
    {
        var publisher = new Publisher { Failure = new InvalidOperationException("the topic is away") };

        await Assert.ThrowsAsync<InvalidOperationException>(() => EvaluationAsks.HandleAsync(Good, publisher, CancellationToken.None));
    }

    [Fact]
    public void The_same_request_twice_is_the_same_event_and_two_labels_are_two()
    {
        var one = new DraftEvaluationAsk("registration-draft-v1", "batch/1", "01-staffing-forecaster-chat");

        Assert.Equal(OutboundEvent.ForDraftEvaluation(one).Id, OutboundEvent.ForDraftEvaluation(one with { RequestedBy = "another caller" }).Id);
        Assert.NotEqual(OutboundEvent.ForDraftEvaluation(one).Id, OutboundEvent.ForDraftEvaluation(one with { Label = "batch/2" }).Id);
        Assert.NotEqual(OutboundEvent.ForDraftEvaluation(one).Id, OutboundEvent.ForDraftEvaluation(one with { Source = "10-meeting-notes-helper-chat" }).Id);
    }

    // ---- The read door ----

    [Theory]
    [InlineData("https://gatehouseevidence.blob.core.windows.net/evidence/registration/drafts/run-0123456789abcdef-0123456789ab.json", true)]
    [InlineData("https://gatehouseevidence.blob.core.windows.net/evidence/assessments/run-0123456789abcdef-0123456789ab.json", true)]
    [InlineData("https://gatehouseevidence.blob.core.windows.net/evidence/registration/cards/run-0123456789abcdef-0123456789ab.json", false)]
    [InlineData("https://gatehouseevidence.blob.core.windows.net/evidence/registration/run-0123456789abcdef.json", false)]
    [InlineData("https://gatehouseevidence.blob.core.windows.net/other/registration/drafts/run-0123456789abcdef.json", false)]
    [InlineData("https://gatehouseevidence.blob.core.windows.net/evidence/registration/drafts/run-0123456789abcdef.txt", false)]
    [InlineData("https://gatehouseevidence.blob.core.windows.net/evidence/registration/drafts/run-0123456789abcdef.json?sig=x", false)]
    [InlineData("http://gatehouseevidence.blob.core.windows.net/evidence/registration/drafts/run-0123456789abcdef.json", false)]
    [InlineData("https://elsewhere.invalid/evidence/registration/drafts/run-0123456789abcdef.json", false)]
    [InlineData("https://gatehouseevidence.blob.core.windows.net/evidence/registration/drafts/../../other/run-0123456789abcdef.json", false)]
    [InlineData("https://gatehouseevidence.blob.core.windows.net/evidence/registration/draftsrun-0123456789abcdef.json", false)]
    public void The_read_door_follows_the_evidence_of_a_draft_and_no_other_address(string evidenceBlob, bool followed)
    {
        var stored = JsonSerializer.Serialize(new { id = "run-0123456789abcdef", evidenceBlob });

        Assert.Equal(followed, RunReader.TryEvidenceUri(stored, out var location, out var problem));
        Assert.Equal(followed, location is not null);
        Assert.Equal(followed, problem is null);
    }

    [Fact]
    public void The_read_door_follows_two_folders_and_the_folder_of_the_kind_of_draft_before_the_intake_is_none_of_them()
    {
        Assert.Equal(new[] { "/evidence/assessments/", "/evidence/registration/drafts/" }, RunReader.EvidenceFolders);
    }
}

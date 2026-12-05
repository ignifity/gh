using System.Text.Json;
using Gatehouse.Core;
using Xunit;

namespace Gatehouse.Intake.Tests;

/// <summary>
/// The door that takes the measured results of a system from its own pipeline (essential
/// outcomes 2A and 6C; docs/evidence-and-measures-design.md, section 4.10). It must turn away
/// what is not a results file, with the reason. For a good one it must keep the file in its
/// own store, publish exactly one event about the work item of the system that names the file
/// and does not carry it, and answer with the id of the record the hub will write. It writes
/// nothing on the board, in the run records or in the evidence store.
/// </summary>
public class ResultsAskTests
{
    private const string File =
        """{"measuredOn":"2026-11-11","producedBy":"The evaluation batches of 11 November","results":[{"measure":"gatehouse-wrong-findings","value":10.1,"sample":525}]}""";

    private const string Label = "ops-7.1";

    private static string Body(string file = File, string more = ",\"requestedBy\":\"evaluation workflow, run 7\"", string? label = Label) =>
        "{\"workItemId\":3," + (label is null ? "" : "\"label\":" + JsonSerializer.Serialize(label) + ",") + "\"results\":" + file + more + "}";

    /// <summary>What happened, in order, at the store and at the topic.</summary>
    private readonly List<string> _order = [];

    private sealed class Publisher(List<string>? order = null) : IEventPublisher
    {
        public List<OutboundEvent> Events { get; } = [];
        public Exception? Failure { get; set; }

        public Task PublishAsync(OutboundEvent outboundEvent, CancellationToken cancellationToken)
        {
            if (Failure is not null)
            {
                throw Failure;
            }

            order?.Add("published " + outboundEvent.Id);
            Events.Add(outboundEvent);
            return Task.CompletedTask;
        }
    }

    /// <summary>Stands in for the container of deliveries: one document for one id.</summary>
    private sealed class Inbox(List<string>? order = null) : IResultsInbox
    {
        public Dictionary<string, StagedResults> Kept { get; } = [];
        public int Puts { get; private set; }
        public Exception? Failure { get; init; }

        public Task PutAsync(StagedResults file, CancellationToken cancellationToken)
        {
            if (Failure is not null)
            {
                throw Failure;
            }

            Puts++;
            order?.Add("kept " + file.id);
            Kept[file.id] = file;
            return Task.CompletedTask;
        }
    }

    [Fact]
    public void A_good_delivery_is_read_with_the_file_as_it_was_written_its_hash_its_name_and_its_label()
    {
        var (ask, error) = ResultsAsks.Parse(Body());

        Assert.Null(error);
        var sha = ResultsFile.Sha256Of(File);
        Assert.Equal(new ResultsAsk(3, File, sha, $"door-2026-11-11-{sha[..12]}.measures.json", Label, "evaluation workflow, run 7"), ask);
        Assert.Null(ResultsAsks.Parse(Body(more: "")).Ask!.RequestedBy);
    }

    [Fact]
    public void The_file_is_the_text_the_caller_wrote_spaces_and_all()
    {
        var spaced = File.Replace("\":", "\": ").Replace(",\"", ", \"");

        var ask = ResultsAsks.Parse(Body(spaced)).Ask!;

        Assert.Equal(spaced, ask.Content);
        Assert.Equal(ResultsFile.Sha256Of(spaced), ask.Sha256);
        Assert.NotEqual(ResultsAsks.Parse(Body()).Ask!.Sha256, ask.Sha256);
    }

    [Theory]
    [InlineData("", "The request body is empty")]
    [InlineData("nothing", "not valid JSON")]
    [InlineData("[1]", "must be a JSON object")]
    [InlineData("""{"label":"a","results":{"measuredOn":"2026-11-11","producedBy":"p","results":[{"measure":"a","value":1}]}}""", "workItemId must be")]
    [InlineData("""{"workItemId":0,"label":"a","results":{"measuredOn":"2026-11-11","producedBy":"p","results":[{"measure":"a","value":1}]}}""", "workItemId must be")]
    [InlineData("""{"workItemId":"3","label":"a","results":{"measuredOn":"2026-11-11","producedBy":"p","results":[{"measure":"a","value":1}]}}""", "workItemId must be")]
    [InlineData("""{"workItemId":3,"results":{"measuredOn":"2026-11-11","producedBy":"p","results":[{"measure":"a","value":1}]}}""", "label must be 1 to 80 characters")]
    [InlineData("""{"workItemId":3,"label":"","results":{"measuredOn":"2026-11-11","producedBy":"p","results":[{"measure":"a","value":1}]}}""", "label must be 1 to 80 characters")]
    [InlineData("""{"workItemId":3,"label":7,"results":{"measuredOn":"2026-11-11","producedBy":"p","results":[{"measure":"a","value":1}]}}""", "label must be 1 to 80 characters")]
    [InlineData("""{"workItemId":3,"label":" a","results":{"measuredOn":"2026-11-11","producedBy":"p","results":[{"measure":"a","value":1}]}}""", "label must be 1 to 80 characters")]
    [InlineData("""{"workItemId":3,"label":"a<b>","results":{"measuredOn":"2026-11-11","producedBy":"p","results":[{"measure":"a","value":1}]}}""", "label must be 1 to 80 characters")]
    [InlineData("""{"workItemId":3,"label":"a\n","results":{"measuredOn":"2026-11-11","producedBy":"p","results":[{"measure":"a","value":1}]}}""", "label must be 1 to 80 characters")]
    [InlineData("""{"workItemId":3,"label":"a"}""", "results must be the results file")]
    [InlineData("""{"workItemId":3,"label":"a","results":"a file"}""", "results must be the results file")]
    [InlineData("""{"workItemId":3,"label":"a","results":[]}""", "results must be the results file")]
    [InlineData("""{"workItemId":3,"label":"a","results":{"producedBy":"p","results":[{"measure":"a","value":1}]}}""", "results is not a results file: it has no measuredOn")]
    [InlineData("""{"workItemId":3,"label":"a","results":{"measuredOn":"2026-11-11","producedBy":"p","results":[{"measure":"a","value":1}],"approved":true}}""", "results is not a results file: it has a part the hub does not know: approved.")]
    [InlineData("""{"workItemId":3,"label":"a","results":{"measuredOn":"2026-11-11","producedBy":"p","results":[{"measure":"a","value":1}]},"state":"Approved"}""", "a part this door does not know: state")]
    [InlineData("""{"workItemId":3,"label":"a","results":{"measuredOn":"2026-11-11","producedBy":"p","results":[{"measure":"a","value":1}]},"requestedBy":""}""", "requestedBy must be")]
    [InlineData("""{"workItemId":3,"label":"a","results":{"measuredOn":"2026-11-11","producedBy":"p","results":[{"measure":"a","value":1}]},"requestedBy":7}""", "requestedBy must be")]
    public void A_bad_delivery_is_turned_away_with_the_part_that_is_wrong(string body, string named)
    {
        var (ask, error) = ResultsAsks.Parse(body);

        Assert.Null(ask);
        Assert.Contains(named, error);
    }

    [Fact]
    public void A_file_or_a_note_that_is_too_long_is_turned_away()
    {
        static string Padded(int length) => File[..^1] + new string(' ', length - File.Length) + "}";

        Assert.NotNull(ResultsAsks.Parse(Body(Padded(ResultsFile.DoorCharsAtMost))).Ask);
        Assert.Contains($"results is longer than {ResultsFile.DoorCharsAtMost} characters", ResultsAsks.Parse(Body(Padded(ResultsFile.DoorCharsAtMost + 1), "")).Error);
        Assert.Contains("The request body is longer than", ResultsAsks.Parse(Body(Padded(ResultsAsks.MaxBodyChars), "")).Error);
        Assert.Contains("requestedBy", ResultsAsks.Parse(Body(more: ",\"requestedBy\":\"" + new string('x', 121) + "\"")).Error);
        Assert.NotNull(ResultsAsks.Parse(Body(more: ",\"requestedBy\":\"" + new string('x', 120) + "\"")).Ask);
        Assert.Contains("requestedBy", ResultsAsks.Parse(Body(more: ",\"requestedBy\":\"a\\nb\"")).Error);
        // The longest label is 80 signs, as at the other doors.
        Assert.NotNull(ResultsAsks.Parse(Body(label: new string('x', 80))).Ask);
        Assert.Contains("label must be 1 to 80 characters", ResultsAsks.Parse(Body(label: new string('x', 81))).Error);
    }

    [Fact]
    public async Task A_good_delivery_keeps_the_file_publishes_one_event_that_names_it_and_answers_with_the_id_of_the_record()
    {
        var publisher = new Publisher(_order);
        var inbox = new Inbox(_order);
        var before = DateTimeOffset.UtcNow;

        var answer = await ResultsAsks.HandleAsync(Body(), inbox, publisher, CancellationToken.None);

        var sha = ResultsFile.Sha256Of(File);
        var runId = RunIdentity.ComputeResultsRunId(3, sha, Label);
        Assert.Equal((202, runId), (answer.Status, answer.RunId));
        using var said = JsonDocument.Parse(answer.Body);
        Assert.Equal(runId, said.RootElement.GetProperty("runId").GetString());
        Assert.Equal(3, said.RootElement.GetProperty("workItemId").GetInt64());
        Assert.Equal(Label, said.RootElement.GetProperty("label").GetString());
        Assert.Equal($"door-2026-11-11-{sha[..12]}.measures.json", said.RootElement.GetProperty("name").GetString());
        Assert.Equal(sha, said.RootElement.GetProperty("sha256").GetString());
        Assert.Equal($"/api/runs/0/{runId}", said.RootElement.GetProperty("read").GetString());
        Assert.Contains("An approval of the card made before no longer covers it.", said.RootElement.GetProperty("note").GetString());
        Assert.Contains("Gatehouse holds the file for the hub, for 7 days at most.", said.RootElement.GetProperty("note").GetString());

        var sent = Assert.Single(publisher.Events);
        Assert.Equal(("results-" + runId, EventTypes.ResultsProvided, ResultsAsks.Source, "workitems/3/revisions/0"), (sent.Id, sent.Type, sent.Source, sent.Subject));

        // The file waits in the store of the door, as it was written, under the id of the event.
        var kept = Assert.Single(inbox.Kept.Values);
        Assert.Equal(
            new StagedResults("results-" + runId, "results", 3, Label, $"door-2026-11-11-{sha[..12]}.measures.json", sha, File, kept.storedAt),
            kept);
        Assert.Equal(StagedResults.IdOf(runId), kept.id);
        Assert.InRange(kept.storedAt, before, DateTimeOffset.UtcNow);
        // The file first, then the event that names it: the hub must find what an event names.
        Assert.Equal(["kept results-" + runId, "published results-" + runId], _order);
    }

    [Fact]
    public async Task The_event_names_the_file_and_never_carries_it()
    {
        var publisher = new Publisher();
        await ResultsAsks.HandleAsync(Body(), new Inbox(), publisher, CancellationToken.None);

        var envelope = Assert.Single(publisher.Events).ToEnvelopeJson();

        // No number, no measure and no line of the file: only its name, its hash and its size.
        Assert.DoesNotContain("10.1", envelope);
        Assert.DoesNotContain("gatehouse-wrong-findings", envelope);
        Assert.DoesNotContain("The evaluation batches", envelope);
        Assert.DoesNotContain("content", envelope);
        using var read = JsonDocument.Parse(envelope);
        Assert.Equal(
            ["label", "name", "sha256", "bytes"],
            read.RootElement.GetProperty("data").GetProperty("results").EnumerateObject().Select(part => part.Name));
        Assert.Equal(System.Text.Encoding.UTF8.GetByteCount(File), read.RootElement.GetProperty("data").GetProperty("results").GetProperty("bytes").GetInt64());
    }

    [Fact]
    public async Task The_size_in_the_event_is_of_the_bytes_and_not_of_the_signs()
    {
        var publisher = new Publisher();
        var accented = File.Replace("The evaluation batches of 11 November", "Les lots d'évaluation du 11 novembre");
        await ResultsAsks.HandleAsync(Body(accented), new Inbox(), publisher, CancellationToken.None);

        var parsed = GatehouseEventParser.Parse(Assert.Single(publisher.Events).ToEnvelopeJson());

        Assert.True(parsed.Ok, parsed.Error);
        Assert.Equal(System.Text.Encoding.UTF8.GetByteCount(accented), parsed.Event!.Results!.Bytes);
        Assert.NotEqual(accented.Length, parsed.Event.Results.Bytes);
    }

    [Fact]
    public async Task What_the_door_publishes_is_an_event_the_hub_accepts()
    {
        var publisher = new Publisher();
        await ResultsAsks.HandleAsync(Body(), new Inbox(), publisher, CancellationToken.None);

        var parsed = GatehouseEventParser.Parse(Assert.Single(publisher.Events).ToEnvelopeJson());

        Assert.True(parsed.Ok, parsed.Error);
        var sha = ResultsFile.Sha256Of(File);
        Assert.Equal(new SentResults($"door-2026-11-11-{sha[..12]}.measures.json", sha, System.Text.Encoding.UTF8.GetByteCount(File), Label), parsed.Event!.Results);
        Assert.Equal((3L, 0, "evaluation workflow, run 7"), (parsed.Event.WorkItemId, parsed.Event.Revision, parsed.Event.RequestedByName));
        Assert.Null(parsed.Event.Phase);
        Assert.Null(parsed.Event.Deletion);
    }

    [Fact]
    public async Task The_same_delivery_twice_is_the_same_event_and_another_file_system_or_label_is_another_record()
    {
        var publisher = new Publisher();
        var inbox = new Inbox();
        var first = await ResultsAsks.HandleAsync(Body(), inbox, publisher, CancellationToken.None);
        var again = await ResultsAsks.HandleAsync(Body(more: ",\"requestedBy\":\"another sender\""), inbox, publisher, CancellationToken.None);
        var other = await ResultsAsks.HandleAsync(Body(File.Replace("10.1", "10.2")), inbox, publisher, CancellationToken.None);
        var elsewhere = await ResultsAsks.HandleAsync(Body().Replace("\"workItemId\":3", "\"workItemId\":4"), inbox, publisher, CancellationToken.None);
        // The same file, sent again by a later run of the pipeline: a delivery of its own.
        var later = await ResultsAsks.HandleAsync(Body(label: "ops-8.1"), inbox, publisher, CancellationToken.None);

        Assert.Equal(first.RunId, again.RunId);
        Assert.Equal(publisher.Events[0].Id, publisher.Events[1].Id);
        Assert.NotEqual(first.RunId, other.RunId);
        Assert.NotEqual(first.RunId, elsewhere.RunId);
        Assert.NotEqual(first.RunId, later.RunId);
        Assert.NotEqual(publisher.Events[0].Id, publisher.Events[4].Id);
        // The file is the same file: the same name on the card.
        using var one = JsonDocument.Parse(first.Body);
        using var two = JsonDocument.Parse(later.Body);
        Assert.Equal(one.RootElement.GetProperty("name").GetString(), two.RootElement.GetProperty("name").GetString());
        // The same delivery twice is one document in the store. Five deliveries came, four differ.
        Assert.Equal((5, 4), (inbox.Puts, inbox.Kept.Count));
        Assert.All(publisher.Events, sent => Assert.Contains(sent.Id, inbox.Kept.Keys));
    }

    [Fact]
    public async Task A_bad_delivery_publishes_nothing_and_a_publish_that_fails_is_not_answered_as_taken()
    {
        var publisher = new Publisher();
        var inbox = new Inbox();
        var refused = await ResultsAsks.HandleAsync("""{"workItemId":3,"label":"a","results":{}}""", inbox, publisher, CancellationToken.None);

        Assert.Equal(400, refused.Status);
        Assert.Null(refused.RunId);
        Assert.Empty(publisher.Events);
        // A file the door turned away is not kept anywhere.
        Assert.Empty(inbox.Kept);

        var failing = new Publisher { Failure = new InvalidOperationException("the topic refused the event") };
        await Assert.ThrowsAsync<InvalidOperationException>(() => ResultsAsks.HandleAsync(Body(), inbox, failing, CancellationToken.None));
        // The file is kept and no event names it yet. The caller sends again: the same document, and now its event.
        Assert.Single(inbox.Kept);
        failing.Failure = null;
        var taken = await ResultsAsks.HandleAsync(Body(), inbox, failing, CancellationToken.None);
        Assert.Equal(202, taken.Status);
        Assert.Single(inbox.Kept);
        Assert.Equal(inbox.Kept.Keys.Single(), Assert.Single(failing.Events).Id);
    }

    [Fact]
    public async Task A_file_the_store_cannot_keep_is_not_named_by_any_event()
    {
        var publisher = new Publisher();
        var full = new Inbox { Failure = new InvalidOperationException("the store refused the document") };

        await Assert.ThrowsAsync<InvalidOperationException>(() => ResultsAsks.HandleAsync(Body(), full, publisher, CancellationToken.None));

        Assert.Empty(publisher.Events);
    }

    [Fact]
    public void The_other_doors_carry_no_results()
    {
        var deletion = OutboundEvent.ForDeletion(new DeletionAsk(14, "preview", "label")).ToEnvelopeJson();
        var read = OutboundEvent.ForRead(4, "run-0123456789abcdef", "ReadRun", false, null, DateTimeOffset.UnixEpoch).ToEnvelopeJson();

        Assert.DoesNotContain("\"results\"", deletion);
        Assert.DoesNotContain("\"results\"", read);
        Assert.Null(GatehouseEventParser.Parse(deletion).Event!.Results);
    }

    [Fact]
    public void The_source_names_the_door_and_the_function_is_its_wiring()
    {
        Assert.Equal("/gatehouse/intake/results", ResultsAsks.Source);
        var function = System.IO.File.ReadAllText(Path.Combine(RepoFiles.Root, "src", "Gatehouse.Intake", "ProvideResultsFunction.cs"));
        Assert.Contains("[Function(\"ProvideResults\")]", function);
        Assert.Contains("[HttpTrigger(AuthorizationLevel.Function, \"post\", Route = \"results\")]", function);
        Assert.Contains("await ResultsAsks.HandleAsync(body, inbox, publisher, cancellationToken, DoorSignIn.Of(request.FunctionContext.Items))", function);
        // The Function says how much came in, and never what.
        Assert.DoesNotContain("LogInformation(body", function);
        Assert.DoesNotContain("{Body}", function);
        // The store of the door is the container of deliveries, the Intake's own.
        var program = System.IO.File.ReadAllText(Path.Combine(RepoFiles.Root, "src", "Gatehouse.Intake", "Program.cs"));
        Assert.Contains("AddSingleton<IResultsInbox>", program);
        Assert.Contains("new CosmosResultsInbox(provider.GetRequiredService<CosmosClient>()", program);
        Assert.Equal(2, program.Split(".GetContainer(IntakeSettings.CosmosDatabase, IntakeSettings.DeliveriesContainer)").Length - 1);
    }

    [Fact]
    public void The_document_of_a_delivery_is_named_by_its_record_and_says_what_kind_it_is()
    {
        Assert.Equal("results-run-0123456789abcdef", StagedResults.IdOf("run-0123456789abcdef"));
        Assert.Equal("results", StagedResults.Results);
        // The days a file waits are the rule of the store, in rules/data-rules.json. The script
        // tests hold this number against that file (tests/process/test_ops_results.py), because
        // they run for a change of the rules and these tests do not.
        Assert.Equal(7, StagedResults.DaysKept);
    }
}

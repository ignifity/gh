using System.Text;
using System.Text.Json;
using Gatehouse.Core;
using Gatehouse.Intake;
using Gatehouse.Standards;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Gatehouse.Hub.Tests;

/// <summary>
/// Results a system sends through the results door (essential outcomes 2A and 6C; 12 Nov 2026;
/// docs/evidence-and-measures-design.md, section 4.10). The hub fetches the file from the
/// store of the door, attaches it to the card of the system, once, and says on the card and on
/// the timeline that a system sent it and not a signed in person. It trusts nothing the event
/// or the store says without checking it. Every delivery here goes through the door of the
/// Intake: the file it keeps and the event it publishes are what the hub acts on.
/// </summary>
public class ResultsDeskTests
{
    private const long Card = 5;
    private const string Commit = "21bb858f3a0c9d4e5f60718293a4b5c6d7e8f901";
    private const string Who = "evaluation workflow, run 7";
    private const string Label = "ops-7.1";

    private const string Content =
        """{"measuredOn":"2026-11-10","producedBy":"The test run of November","results":[{"measure":"test-set-accuracy","value":92.5,"sample":1200}]}""";

    private static readonly Registration Registered = new(
        "Tamarack Card Eligibility Screener", "Q. Operator", "Scores library card applications.", "Level II",
        "AI Strategy", "A staff member makes every refusal decision.", WorkItemType: "AISystem");

    private readonly FakeRunStore _runs = new();
    private readonly FakeTraceabilityStore _timeline = new();
    private readonly FakeWorkItemGate _card = new(Registered) { Id = Card };
    private readonly FakeResultsInbox _inbox = new();

    private HubProcessor Hub(IWorkItemGate? board = null, bool withTheStore = true) => new(
        _runs, new HubOptions("assessment-v11", "0", "gatehouse-judge", "snap-0dc5fea249299ab9", Commit), new FakeAssessmentSpoke(),
        new HubAudit(_timeline), board ?? _card, _ => Task.FromResult<IAssessmentStore>(new FakeSnapshots()),
        stagedResults: withTheStore ? _inbox : null);

    private static string Sha(string content) => ResultsFile.Sha256Of(content);

    private static string NameOf(string content, string day = "2026-11-10") => $"door-{day}-{Sha(content)[..12]}.measures.json";

    private sealed class Topic : IEventPublisher
    {
        public List<OutboundEvent> Published { get; } = [];

        public Task PublishAsync(OutboundEvent outboundEvent, CancellationToken cancellationToken)
        {
            Published.Add(outboundEvent);
            return Task.CompletedTask;
        }
    }

    /// <summary>A good delivery, through the door itself: the door keeps the file in its store,
    /// and this is the event it publishes.</summary>
    private string Delivery(string content = Content, long workItemId = Card, string? who = Who, string label = Label)
    {
        var topic = new Topic();
        var body = JsonSerializer.Serialize(new { workItemId, label, results = JsonDocument.Parse(content).RootElement, requestedBy = who });
        var answer = ResultsAsks.HandleAsync(body, _inbox, topic, CancellationToken.None).GetAwaiter().GetResult();
        Assert.Equal(202, answer.Status);
        return Assert.Single(topic.Published).ToEnvelopeJson();
    }

    /// <summary>A delivery as nobody's door would make it: any name, hash and content, in the
    /// store and in the event.</summary>
    private string Forged(string name, string sha256, string content, long workItemId = Card)
    {
        var ask = new ResultsAsk(workItemId, content, sha256, name, Label, Who);
        var id = StagedResults.IdOf(ResultsAsks.RunId(ask));
        _inbox.Kept[id] = new StagedResults(id, StagedResults.Results, workItemId, Label, name, sha256, content, DateTimeOffset.UtcNow);
        return OutboundEvent.ForResults(ask).ToEnvelopeJson();
    }

    private RunRecord RecordOf(string content = Content, long workItemId = Card, string label = Label) =>
        _runs.Records[RunIdentity.ComputeResultsRunId(workItemId, Sha(content), label)];

    [Fact]
    public async Task A_results_file_from_the_door_is_attached_to_the_card_once_and_everything_says_who_sent_it()
    {
        _card.Save("Approved", new RequestedByDoc("id-reviewer", "R. Reviewer"), 23);
        var envelope = Delivery();
        // The event names the file. No number of it rides along.
        Assert.DoesNotContain("92.5", envelope);

        var result = await Hub().HandleAsync(envelope, CancellationToken.None);

        Assert.Equal(HubOutcome.Attached, result.Outcome);
        // The hub fetched the file from the store of the door, by the id of the delivery.
        Assert.Equal([StagedResults.IdOf(result.RunId!)], _inbox.Asked);
        var name = NameOf(Content);
        Assert.Equal($"Delivery {result.RunId}: the file {name} is attached to the card of work item 5. The next assessment of the card holds it.", result.Detail);

        // On the card: the bytes of the file as it was sent, and a comment that says a system sent it.
        var (attachedName, comment, id) = Assert.Single(_card.Attached);
        Assert.Equal(name, attachedName);
        Assert.Equal(Content, Encoding.UTF8.GetString(_card.Files[id]));
        Assert.Equal(
            "From the results door of Gatehouse, not from a signed in person. Sender: evaluation workflow, run 7. Delivery: ops-7.1.",
            comment);
        // The hub moved no card: it is where it was, one revision on.
        Assert.Equal("Approved", _card.State);
        Assert.Empty(_card.TakenBack);
        Assert.Empty(_card.Comments);

        // The record, under work item 0, with no number of the file.
        var record = RecordOf();
        Assert.Equal(result.RunId, record.id);
        Assert.Equal((0L, "results", RunState.Checked.ToString(), Commit), (record.workItemId, record.promptVersion, record.state, record.hubCommit));
        Assert.Equal("results", ResultsDesk.Kind);
        Assert.Equal(new RequestedByDoc(null, Who), record.requestedBy);
        Assert.Equal(new ProvidedResultsDoc(Card, Label, name, Sha(Content), Encoding.UTF8.GetByteCount(Content), id, false, null), record.provided);
        Assert.DoesNotContain("92.5", JsonSerializer.Serialize(record));
        Assert.Empty(InterfaceSchema.AgainstRecord(record));

        // The timeline of the system, not of work item 0.
        var entry = Assert.Single(_timeline.Actions(HubActions.ResultsAttached));
        Assert.Equal(("5", Card, record.id), (entry.requirementId, entry.workItemId, entry.runId));
        Assert.Equal(
            $"The results file {name} came through the results door, and Gatehouse attached it to the card of work item 5. " +
            "A system sent it, not a signed in person. An approval made before it no longer covers the card.",
            entry.reason);
        Assert.Equal(
            (Label, name, Sha(Content), Encoding.UTF8.GetByteCount(Content).ToString(), "true", "false"),
            (entry.facts!["label"], entry.facts["file"], entry.facts["sha256"], entry.facts["bytes"], entry.facts["attached"], entry.facts["onCardAlready"]));
        Assert.Equal(new RequestedByDoc(null, Who), entry.requestedBy);
        Assert.DoesNotContain("92.5", JsonSerializer.Serialize(entry));
    }

    [Fact]
    public async Task The_same_delivery_arriving_again_adds_nothing()
    {
        var hub = Hub();
        var first = await hub.HandleAsync(Delivery(), CancellationToken.None);

        var again = await hub.HandleAsync(Delivery(), CancellationToken.None);

        Assert.Equal(HubOutcome.Acknowledged, again.Outcome);
        Assert.Equal(first.RunId, again.RunId);
        Assert.Single(_card.Attached);
        Assert.Single(_timeline.Actions(HubActions.ResultsAttached));
        Assert.Single(_timeline.Actions(HubActions.ReplayIgnored));
    }

    [Fact]
    public async Task The_same_file_under_a_new_label_is_a_delivery_of_its_own_and_its_record_says_the_file_was_there()
    {
        var hub = Hub();
        var first = await hub.HandleAsync(Delivery(), CancellationToken.None);

        // A later run of the pipeline sends the file it sent before.
        var later = await hub.HandleAsync(Delivery(label: "ops-8.1"), CancellationToken.None);

        Assert.Equal(HubOutcome.Attached, later.Outcome);
        Assert.NotEqual(first.RunId, later.RunId);
        Assert.Equal($"Delivery {later.RunId}: the file {NameOf(Content)} was on the card of work item 5 already. Nothing was attached twice.", later.Detail);
        // One file on the card, and two records: the first says it attached, the second that the file was there.
        Assert.Single(_card.Attached);
        var one = RecordOf();
        var two = RecordOf(label: "ops-8.1");
        Assert.Equal((RunState.Checked.ToString(), false), (one.state, one.provided!.onCardAlready));
        Assert.NotNull(one.provided.attachmentId);
        Assert.Equal(
            new ProvidedResultsDoc(Card, "ops-8.1", NameOf(Content), Sha(Content), Encoding.UTF8.GetByteCount(Content), null, true, null),
            two.provided);
        Assert.Equal(RunState.Checked.ToString(), two.state);
        Assert.Empty(InterfaceSchema.AgainstRecord(two));
        // Each delivery has its own entry on the timeline, and nothing was a replay.
        Assert.Equal(
            ["ops-7.1", "ops-8.1"],
            _timeline.Actions(HubActions.ResultsAttached).Select(entry => entry.facts!["label"]).Order(StringComparer.Ordinal).ToArray());
        Assert.Empty(_timeline.Actions(HubActions.ReplayIgnored));
    }

    [Fact]
    public async Task A_delivery_that_was_cut_after_it_attached_finds_the_file_on_the_card_and_ends()
    {
        var hub = Hub();
        await hub.HandleAsync(Delivery(), CancellationToken.None);
        // As if the hub had stopped right after the board took the file: the record never said so.
        var record = RecordOf();
        _runs.Records[record.id] = record with
        {
            state = RunState.Preparing.ToString(),
            provided = record.provided! with { attachmentId = null },
        };
        _timeline.Docs.Clear();

        var result = await hub.HandleAsync(Delivery(), CancellationToken.None);

        Assert.Equal(HubOutcome.Attached, result.Outcome);
        Assert.Contains("was on the card of work item 5 already. Nothing was attached twice.", result.Detail);
        Assert.Single(_card.Attached);
        Assert.Equal((null, true, RunState.Checked.ToString()), (RecordOf().provided!.attachmentId, RecordOf().provided!.onCardAlready, RecordOf().state));
        var entry = Assert.Single(_timeline.Actions(HubActions.ResultsAttached));
        Assert.StartsWith($"The results file {NameOf(Content)} came through the results door again. It was on the card of work item 5 already", entry.reason);
        Assert.Equal(("false", "true"), (entry.facts!["attached"], entry.facts["onCardAlready"]));
    }

    [Fact]
    public async Task A_write_the_board_refuses_throws_and_the_next_delivery_finishes()
    {
        _card.AttachFails = true;
        var hub = Hub();

        await Assert.ThrowsAsync<InvalidOperationException>(() => hub.HandleAsync(Delivery(), CancellationToken.None));

        // The record says that the delivery was taken up and not that it ended.
        Assert.Equal(RunState.Drafting.ToString(), RecordOf().state);
        Assert.Empty(_card.Attached);
        Assert.Empty(_timeline.Actions(HubActions.ResultsAttached));

        var result = await hub.HandleAsync(Delivery(), CancellationToken.None);
        Assert.Equal(HubOutcome.Attached, result.Outcome);
        Assert.Single(_card.Attached);
    }

    [Fact]
    public async Task A_sender_that_does_not_say_what_it_is_is_said_as_such()
    {
        await Hub().HandleAsync(Delivery(who: null), CancellationToken.None);

        Assert.Equal(
            "From the results door of Gatehouse, not from a signed in person. Sender: not said. Delivery: ops-7.1.",
            Assert.Single(_card.Attached).Comment);
        Assert.Null(RecordOf().requestedBy);
    }

    [Fact]
    public void The_comment_beside_the_file_stays_short_whatever_the_sender_wrote()
    {
        // The longest note of a sender the door takes, and the longest label.
        var comment = ResultsDesk.Comment(new string('s', 120), new string('l', 80));

        Assert.True(comment.Length <= ResultsDesk.CommentSignsAtMost, comment.Length.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Assert.Contains("Sender: " + new string('s', ResultsDesk.SenderSignsInComment) + ". ", comment);
        Assert.EndsWith("Delivery: " + new string('l', 80) + ".", comment);
        Assert.Contains("Sender: not said. ", ResultsDesk.Comment("  ", "a"));
    }

    private async Task<(HubResult Result, RunRecord Record)> Refused(string envelope, string content, IWorkItemGate? board = null, long workItemId = Card)
    {
        var result = await Hub(board).HandleAsync(envelope, CancellationToken.None);
        Assert.Equal(HubOutcome.Blocked, result.Outcome);
        var record = RecordOf(content, workItemId);
        Assert.Equal(RunState.Failed.ToString(), record.state);
        Assert.Null(record.provided!.attachmentId);
        Assert.Empty(_card.Attached);
        Assert.Empty(_timeline.Actions(HubActions.ResultsAttached));
        // The refusal is on the timeline of the system, with the reason of the record.
        var entry = Assert.Single(_timeline.Actions(HubActions.ResultsRefused));
        Assert.Equal((workItemId, record.provided.refused), (entry.workItemId, entry.reason));
        Assert.EndsWith(record.provided.refused!, result.Detail);
        return (result, record);
    }

    [Fact]
    public async Task A_delivery_whose_file_the_store_no_longer_holds_is_refused_and_says_to_send_it_again()
    {
        var envelope = Delivery();
        // As if the event had waited longer than the store keeps a file.
        _inbox.Kept.Clear();

        var (_, record) = await Refused(envelope, Content);

        Assert.Equal(
            "Gatehouse does not hold the file of this delivery. A file waits 7 days for the hub, and then it is gone. " +
            "Send it again, under a new label. Nothing was attached.",
            record.provided!.refused);
        // The record still names the file, by what the event said of it.
        Assert.Equal((NameOf(Content), Sha(Content), (long)Encoding.UTF8.GetByteCount(Content)), (record.provided.name, record.provided.sha256, record.provided.bytes));
    }

    [Fact]
    public async Task A_document_of_the_store_that_is_not_a_results_file_of_the_door_is_not_taken_for_one()
    {
        var envelope = Delivery();
        var id = _inbox.Kept.Keys.Single();
        // As the record of a service hook delivery would read, were it under this id: no kind and no content.
        _inbox.Kept[id] = new StagedResults(id, null!, 0, null!, null!, null!, null!, default);

        var (_, record) = await Refused(envelope, Content);

        Assert.Equal(ResultsDesk.NotHeld, record.provided!.refused);
    }

    [Fact]
    public async Task A_document_that_holds_the_very_file_and_says_it_is_of_another_kind_is_not_taken_either()
    {
        var envelope = Delivery();
        var id = _inbox.Kept.Keys.Single();
        // Everything fits but the kind: only the door writes a document of the kind results.
        _inbox.Kept[id] = _inbox.Kept[id] with { kind = "delivery" };

        var (_, record) = await Refused(envelope, Content);

        Assert.Equal(ResultsDesk.NotHeld, record.provided!.refused);
    }

    [Theory]
    [InlineData("workItemId")]
    [InlineData("label")]
    [InlineData("name")]
    [InlineData("sha256")]
    [InlineData("bytes")]
    public async Task A_file_in_the_store_that_is_not_the_one_the_event_names_is_refused(string differs)
    {
        var envelope = Delivery();
        var id = _inbox.Kept.Keys.Single();
        var kept = _inbox.Kept[id];
        _inbox.Kept[id] = differs switch
        {
            "workItemId" => kept with { workItemId = Card + 1 },
            "label" => kept with { label = "ops-6.1" },
            "name" => kept with { name = NameOf(Content, "2026-11-09") },
            "sha256" => kept with { sha256 = Sha(Content + " ") },
            // The same numbers, written with one more space: another size, and then another hash.
            _ => kept with { content = kept.content + " " },
        };

        var (_, record) = await Refused(envelope, Content);

        Assert.Equal(
            "The file Gatehouse holds for this delivery is not the one the event names: another system, label, name, hash or size. Nothing was attached.",
            record.provided!.refused);
    }

    // ---- The store answers another reader a moment late at times ----

    private static readonly StagedResults AFile = new("results-run-0123456789abcdef", StagedResults.Results, Card, Label, "n", "s", "c", DateTimeOffset.UnixEpoch);

    /// <summary>Looks as the reader of the store does, with answers a test gives in order, and
    /// keeps how long it was told to wait.</summary>
    private static async Task<(StagedResults? Found, int Looked, List<TimeSpan> Waited, List<int> Nothing)> Look(params StagedResults?[] answers)
    {
        var looked = 0;
        var waited = new List<TimeSpan>();
        var nothing = new List<int>();
        var found = await CosmosStagedResultsReader.LookAgainAsync(
            () => Task.FromResult(answers[Math.Min(looked++, answers.Length - 1)]),
            CosmosStagedResultsReader.Looks, CosmosStagedResultsReader.Between,
            (time, _) =>
            {
                waited.Add(time);
                return Task.CompletedTask;
            },
            CancellationToken.None,
            nothing.Add);
        return (found, looked, waited, nothing);
    }

    [Fact]
    public async Task A_file_the_store_shows_at_once_is_read_once_and_nobody_waits()
    {
        var (found, looked, waited, nothing) = await Look(AFile);

        Assert.Same(AFile, found);
        Assert.Equal(1, looked);
        Assert.Empty(waited);
        Assert.Empty(nothing);
    }

    [Fact]
    public async Task A_file_the_store_shows_a_moment_late_is_found_at_a_later_look()
    {
        var second = await Look(null, AFile);
        var third = await Look(null, null, AFile);

        Assert.Same(AFile, second.Found);
        Assert.Equal((2, 1), (second.Looked, second.Waited.Count));
        Assert.Same(AFile, third.Found);
        Assert.Equal((3, 2), (third.Looked, third.Waited.Count));
        Assert.All(third.Waited, time => Assert.Equal(TimeSpan.FromSeconds(2), time));
        // Each look that found nothing is told, with its number, so the log of the hub shows how late the store was.
        Assert.Equal([1], second.Nothing);
        Assert.Equal([1, 2], third.Nothing);
    }

    [Fact]
    public async Task A_file_the_store_never_shows_is_looked_for_three_times_and_then_there_is_none()
    {
        // The fourth answer is never asked for.
        var (found, looked, waited, nothing) = await Look(null, null, null, AFile);

        Assert.Null(found);
        Assert.Equal((3, 2), (looked, waited.Count));
        Assert.Equal([1, 2, 3], nothing);
        Assert.Equal((3, TimeSpan.FromSeconds(2)), (CosmosStagedResultsReader.Looks, CosmosStagedResultsReader.Between));
    }

    [Fact]
    public async Task A_fault_of_the_store_is_thrown_at_once_and_is_not_a_look_that_found_nothing()
    {
        var looked = 0;

        await Assert.ThrowsAsync<InvalidOperationException>(() => CosmosStagedResultsReader.LookAgainAsync(
            () =>
            {
                looked++;
                throw new InvalidOperationException("the store is busy");
            },
            CosmosStagedResultsReader.Looks, CosmosStagedResultsReader.Between, (_, _) => Task.CompletedTask, CancellationToken.None));

        Assert.Equal(1, looked);
    }

    [Fact]
    public void The_hub_is_given_the_store_of_the_door_and_only_reads_it()
    {
        var program = File.ReadAllText(Path.Combine(RepoFiles.Root, "src", "Gatehouse.Hub", "Program.cs"));
        Assert.Contains("AddSingleton<IStagedResultsReader>", program);
        Assert.Contains("new CosmosStagedResultsReader(", program);
        Assert.Contains("provider.GetRequiredService<CosmosClient>().GetContainer(HubSettings.CosmosDatabase, HubSettings.DeliveriesContainer),", program);
        Assert.Contains("provider.GetRequiredService<ILogger<CosmosStagedResultsReader>>()));", program);
        Assert.Equal("deliveries", HubSettings.DeliveriesContainer);
        Assert.Equal(Gatehouse.Intake.IntakeSettings.DeliveriesContainer, HubSettings.DeliveriesContainer);
        // What the hub can do with that store is what this interface holds: one read by id.
        Assert.Equal(["FindAsync"], typeof(IStagedResultsReader).GetMethods().Select(method => method.Name));
        var reader = File.ReadAllText(Path.Combine(RepoFiles.Root, "src", "Gatehouse.Hub", "StagedResultsReader.cs"));
        foreach (var write in new[] { "UpsertItemAsync", "CreateItemAsync", "ReplaceItemAsync", "DeleteItemAsync" })
        {
            Assert.DoesNotContain(write, reader);
        }
    }

    [Fact]
    public async Task A_hub_that_was_not_given_the_store_of_the_door_says_so_and_attaches_nothing()
    {
        var result = await Hub(withTheStore: false).HandleAsync(Delivery(), CancellationToken.None);

        Assert.Equal(HubOutcome.Blocked, result.Outcome);
        Assert.Equal("This hub was started without the store the door keeps its files in. Nothing was attached.", RecordOf().provided!.refused);
        Assert.Empty(_card.Attached);
    }

    [Fact]
    public async Task Content_that_does_not_have_the_hash_the_event_gives_is_refused()
    {
        var other = Content.Replace("92.5", "99.9");
        // The name and the hash of one file, and the content of another.
        var (_, record) = await Refused(Forged(NameOf(Content), Sha(Content), other), Content);

        Assert.Equal($"The content does not have the hash the event gives: it has {Sha(other)}. Nothing was attached.", record.provided!.refused);
    }

    [Fact]
    public async Task Content_that_is_not_a_results_file_is_refused_with_the_reason()
    {
        const string notOne = """{"measuredOn":"2026-11-10","producedBy":"p","results":[{"measure":"a","value":1}],"approved":true}""";

        var (_, record) = await Refused(Forged(NameOf(notOne), Sha(notOne), notOne), notOne);

        Assert.Equal("The content is not a results file: it has a part the hub does not know: approved. Nothing was attached.", record.provided!.refused);
    }

    [Fact]
    public async Task A_name_that_is_not_the_name_of_the_content_is_refused()
    {
        // The right hash in the name, and another day than the file says.
        var wrongDay = NameOf(Content, "2026-11-09");

        var (_, record) = await Refused(Forged(wrongDay, Sha(Content), Content), Content);

        Assert.Equal($"The event names the file {wrongDay}, and this content is {NameOf(Content)}. Nothing was attached.", record.provided!.refused);
    }

    [Fact]
    public async Task Results_for_a_work_item_the_board_does_not_have_are_refused()
    {
        var (_, record) = await Refused(Delivery(workItemId: 99), Content, new FakeBoard(_card), workItemId: 99);

        Assert.Equal("The board has no work item 99 that Gatehouse can read. Nothing was attached.", record.provided!.refused);
    }

    [Fact]
    public async Task Results_for_a_work_item_that_is_not_a_system_are_refused()
    {
        _card.Card = Registered with { WorkItemType = "Finding" };

        var (_, record) = await Refused(Delivery(), Content);

        Assert.Equal("Work item 5 is not the card of a system: its type is Finding. Nothing was attached.", record.provided!.refused);
    }

    [Fact]
    public async Task A_card_takes_twenty_files_from_the_door_and_no_more()
    {
        static string Numbered(int number) => Content.Replace("92.5", (50 + number).ToString(System.Globalization.CultureInfo.InvariantCulture));
        var hub = Hub();
        // A file a person attached does not count among them.
        _card.Attachments[1] = [new CardAttachment("p", "screener.measures.json", 10, "", new RequestedByDoc("id-owner", "O. Owner"), "aad", _card.Now, 1)];
        for (var number = 1; number <= ResultsDesk.DoorFilesAtMost; number++)
        {
            Assert.Equal(HubOutcome.Attached, (await hub.HandleAsync(Delivery(Numbered(number)), CancellationToken.None)).Outcome);
        }

        var one = Numbered(ResultsDesk.DoorFilesAtMost + 1);
        var result = await hub.HandleAsync(Delivery(one), CancellationToken.None);

        Assert.Equal(HubOutcome.Blocked, result.Outcome);
        Assert.Equal(ResultsDesk.DoorFilesAtMost, _card.Attached.Count);
        Assert.Equal(
            "The card of work item 5 holds 20 results files from the door, and 20 is the most. A person takes old ones away first. Nothing was attached.",
            RecordOf(one).provided!.refused);

        // The same delivery again is the same record: it stays refused, and nothing is tried.
        Assert.Equal(HubOutcome.Acknowledged, (await hub.HandleAsync(Delivery(one), CancellationToken.None)).Outcome);

        // A person takes an old file away, and the sender sends the file again as a new delivery.
        var files = _card.Attachments.Last().Value;
        var revision = _card.Save(_card.State, new RequestedByDoc("id-owner", "O. Owner"));
        _card.Attachments[revision] = [.. files.Where(file => file.Name != NameOf(Numbered(1)))];
        var again = await hub.HandleAsync(Delivery(one, label: "ops-8.1"), CancellationToken.None);

        Assert.Equal(HubOutcome.Attached, again.Outcome);
        Assert.Equal(ResultsDesk.DoorFilesAtMost + 1, _card.Attached.Count);
        // The first record still says what happened then, and the new one what happened now.
        Assert.Equal(RunState.Failed.ToString(), RecordOf(one).state);
        Assert.Equal(RunState.Checked.ToString(), RecordOf(one, label: "ops-8.1").state);
        Assert.NotNull(RecordOf(one, label: "ops-8.1").provided!.attachmentId);
    }

    [Fact]
    public async Task Results_about_no_system_are_refused_before_anything_is_written()
    {
        // The parser refuses the event itself: results belong to one system.
        var envelope = Delivery().Replace("workitems/5/", "workitems/0/").Replace("\"workItemId\":5", "\"workItemId\":0");

        var result = await Hub().HandleAsync(envelope, CancellationToken.None);

        Assert.Equal(HubOutcome.Refused, result.Outcome);
        Assert.Empty(_runs.Records);
        Assert.Empty(_card.Attached);
    }

    [Fact]
    public async Task The_request_itself_is_on_the_timeline_of_the_system_with_no_number_of_the_file()
    {
        var audit = new AuditProcessor(_timeline);

        await audit.HandleAsync(Delivery(), CancellationToken.None);

        var entry = Assert.Single(_timeline.Docs.Values);
        Assert.Equal((EventTypes.ResultsProvided, Card), (entry.type, entry.workItemId));
        Assert.Equal(
            $"The results file {NameOf(Content)} for this system came through the results door. The sender is named by its own note. " +
            "The door takes a key, so this is not a proven identity. No person moved the card.",
            entry.reason);
        Assert.Equal(
            (Label, NameOf(Content), Sha(Content), Encoding.UTF8.GetByteCount(Content).ToString()),
            (entry.facts!["label"], entry.facts["file"], entry.facts["sha256"], entry.facts["bytes"]));
        Assert.DoesNotContain("92.5", JsonSerializer.Serialize(entry));
        Assert.Contains("The sender did not say what it is.", AuditProcessor.ResultsReason(GatehouseEventParser.Parse(Delivery(who: null)).Event!));
    }

    // ---- From the door to an assessment ----

    private static readonly Measure Accuracy =
        new("test-set-accuracy", "Accuracy on the test set", "model", "accuracy", "percent", 90m, null, 180, null, null, null, null);

    [Fact]
    public async Task The_next_assessment_holds_the_file_from_the_door_against_the_measures_and_says_where_it_came_from()
    {
        _card.Save("New", new RequestedByDoc("id-owner", "O. Owner"), 1);
        await Hub().HandleAsync(Delivery(), CancellationToken.None);
        var revision = _card.Save("Drafting", new RequestedByDoc("id-owner", "O. Owner"));
        var evidence = new FakeEvidenceStore { At = "https://gatehouseevidence.invalid/evidence/" };
        var made = new DateTimeOffset(2026, 11, 11, 18, 0, 0, TimeSpan.Zero);
        var run = new RunRecord(
            RunIdentity.ComputeRunId(Card, revision, 1, "assessment-v1"), Card, revision, 1, "assessment-v1", "Preparing", "evt-1", null, made, made);
        _runs.Records[run.id] = run;
        var spoke = new AssessmentSpoke(
            _runs, _card, new FakeJudge(_ => FakeJudge.Answer("met", "\"A staff member makes every refusal decision.\"", "high", "A person decides.")),
            evidence, new FakePromptShield(),
            _ => Task.FromResult<IAssessmentStore>(new FakeAssessmentStore(
                [new RequirementChunk("ai-strategy/people/v3", "AI Strategy", "Approach > People", 3, "People remain accountable.", "https://standards.invalid/ai#people")])),
            AssessmentPrompt.Parse(File.ReadAllText(Path.Combine(RepoFiles.Root, "prompts", "assessment-v1.md"))),
            new HubOptions("assessment-v1", "0", "gatehouse-judge", "snap-test"), new HubAudit(_timeline), NullLogger<AssessmentSpoke>.Instance,
            measureCatalog: new MeasureCatalog([Accuracy]));

        await spoke.AssessAsync(run, CancellationToken.None);

        // The file is one of the files of the card: collected by its hash, with the hub as who attached it.
        var file = Assert.Single(_runs.Records[run.id].artefacts!);
        Assert.Equal((NameOf(Content), Sha(Content), HubAudit.Actor), (file.name, file.sha256, file.attachedBy!.name));
        Assert.StartsWith("From the results door of Gatehouse, not from a signed in person. Sender: evaluation workflow, run 7.", file.comment);
        // And its number is held against the threshold of the organization, in code.
        var outcome = Assert.Single(_runs.Records[run.id].measures!.outcomes);
        Assert.Equal(("met", 92.5m, NameOf(Content)), (outcome.result, outcome.value, outcome.fileName));
        // The card says that the file came through the door, not that a person attached it.
        var comment = _card.Comments.Single(text => text.StartsWith("Gatehouse assessed this system", StringComparison.Ordinal));
        Assert.Contains($"<li>{NameOf(Content)}, {Encoding.UTF8.GetByteCount(Content)} bytes, sent through the results door", comment);
        Assert.DoesNotContain("attached by gatehouseid", comment);
    }
}

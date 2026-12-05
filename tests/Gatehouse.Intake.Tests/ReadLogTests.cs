using System.Text.Json;
using Gatehouse.Core;
using Xunit;

namespace Gatehouse.Intake.Tests;

/// <summary>
/// The log of who read what (essential outcome 3; 11 Nov 2026). A read door tells the timeline
/// about a read before it answers it, and answers nothing it could not tell. What was not read
/// is not told.
/// </summary>
public class ReadLogTests
{
    private const string Run = "run-0123456789abcdef";
    private const string Record = """{"id":"run-0123456789abcdef","workItemId":4,"state":"Approved","findings":[{"evidence":"words of the registration"}]}""";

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

    private static readonly DateTimeOffset Noon = new(2026, 11, 12, 12, 0, 0, TimeSpan.Zero);

    private static Task<RunAnswer> Answer(
        RunAnswer answer, Publisher publisher, string? caller = "read workflow, run 7", bool evidence = false, long workItemId = 4,
        string door = "ReadRun", DateTimeOffset? at = null) =>
        ReadLog.AnswerAsync(answer, workItemId, door, evidence, caller, publisher, () => at ?? Noon, CancellationToken.None);

    [Fact]
    public async Task A_read_that_gave_a_record_is_told_once_and_answered_as_it_was()
    {
        var publisher = new Publisher();
        var read = new RunAnswer(200, Record, Json: true, RunId: Run);

        var answer = await Answer(read, publisher);

        Assert.Same(read, answer);
        var told = Assert.Single(publisher.Events);
        Assert.Equal(EventTypes.RecordRead, told.Type);
        Assert.Equal(ReadLog.Source, told.Source);
        Assert.Equal("workitems/4/revisions/0", told.Subject);
        Assert.StartsWith("read-", told.Id);

        var parsed = GatehouseEventParser.Parse(told.ToEnvelopeJson());
        Assert.True(parsed.Ok, parsed.Error);
        Assert.Equal(new ReadNote(Run, "ReadRun", false), parsed.Event!.Read);
        Assert.Equal(4, parsed.Event.WorkItemId);
        Assert.Equal("read workflow, run 7", parsed.Event.RequestedByName);
        Assert.Null(parsed.Event.RequestedById);

        // The event says that a record was read. It holds nothing of the record.
        Assert.DoesNotContain("words of the registration", told.ToEnvelopeJson());
        Assert.DoesNotContain("Approved", told.ToEnvelopeJson());
    }

    [Fact]
    public async Task A_read_of_the_evidence_file_and_of_a_record_of_the_register_say_so()
    {
        var publisher = new Publisher();

        await Answer(new RunAnswer(200, "{}", Json: true, RunId: Run), publisher, evidence: true, workItemId: 0);

        var parsed = GatehouseEventParser.Parse(Assert.Single(publisher.Events).ToEnvelopeJson());
        Assert.True(parsed.Ok, parsed.Error);
        Assert.True(parsed.Event!.Read!.Evidence);
        Assert.Equal(0, parsed.Event.WorkItemId);
        Assert.Equal("workitems/0/revisions/0", parsed.Event.Subject);
    }

    [Theory]
    [InlineData(400)]
    [InlineData(404)]
    [InlineData(500)]
    public async Task What_was_not_read_is_not_told(int status)
    {
        var publisher = new Publisher();
        var refused = new RunAnswer(status, "No run.");

        Assert.Same(refused, await Answer(refused, publisher));
        Assert.Empty(publisher.Events);

        // An answer of 200 that names no run gave no record either.
        var nameless = new RunAnswer(200, "{}", Json: true);
        Assert.Same(nameless, await Answer(nameless, publisher));
        Assert.Empty(publisher.Events);
    }

    [Fact]
    public async Task A_read_that_cannot_be_told_is_not_answered()
    {
        var publisher = new Publisher { Failure = new InvalidOperationException("Event Grid answered 503") };

        var answer = await Answer(new RunAnswer(200, Record, Json: true, RunId: Run), publisher);

        Assert.Equal(503, answer.Status);
        Assert.False(answer.Json);
        Assert.Null(answer.RunId);
        Assert.DoesNotContain("words of the registration", answer.Body);
        Assert.DoesNotContain(Run, answer.Body);
        Assert.Contains("timeline", answer.Body);
    }

    [Fact]
    public async Task The_reads_of_one_run_by_one_caller_in_one_hour_are_one_event()
    {
        // A script that waits for a run looks at its record every few seconds. Every look is
        // told, and the timeline keeps one entry for the hour: the same event id is the same entry.
        var publisher = new Publisher();
        var read = new RunAnswer(200, Record, Json: true, RunId: Run);

        await Answer(read, publisher);
        await Answer(read, publisher, at: Noon.AddMinutes(59).AddSeconds(59));
        await Answer(read, publisher, at: Noon.ToOffset(TimeSpan.FromHours(-5)));

        Assert.Equal(3, publisher.Events.Count);
        Assert.Single(publisher.Events.Select(told => told.Id).Distinct());
        Assert.Matches(@"\Aread-[0-9a-f]{32}\z", publisher.Events[0].Id);
    }

    [Fact]
    public async Task Another_hour_caller_door_run_system_or_file_is_another_event()
    {
        var publisher = new Publisher();
        var read = new RunAnswer(200, Record, Json: true, RunId: Run);

        await Answer(read, publisher);
        await Answer(read, publisher, at: Noon.AddHours(1));
        await Answer(read, publisher, at: Noon.AddDays(1));
        await Answer(read, publisher, caller: "another workflow, run 8");
        await Answer(read, publisher, caller: null);
        await Answer(read, publisher, door: "ReadLatestAssessment");
        await Answer(read, publisher, evidence: true);
        await Answer(read, publisher, workItemId: 5);
        await Answer(read with { RunId = "run-fedcba9876543210" }, publisher);

        Assert.Equal(9, publisher.Events.Count);
        Assert.Equal(9, publisher.Events.Select(told => told.Id).Distinct().Count());
    }

    [Theory]
    [InlineData("read workflow, run 7", "read workflow, run 7")]
    [InlineData("  a person at a desk  ", "a person at a desk")]
    [InlineData(null, null)]
    [InlineData("", null)]
    [InlineData("   ", null)]
    [InlineData("two\nlines", null)]
    [InlineData("a\ttab", null)]
    public void The_caller_is_the_note_it_gave_of_itself_or_nobody(string? header, string? kept) =>
        Assert.Equal(kept, ReadLog.Caller(header));

    [Fact]
    public void A_note_longer_than_the_timeline_keeps_is_not_kept()
    {
        Assert.Equal(new string('a', ReadLog.MaxCallerChars), ReadLog.Caller(new string('a', ReadLog.MaxCallerChars)));
        Assert.Null(ReadLog.Caller(new string('a', ReadLog.MaxCallerChars + 1)));
        Assert.Equal(120, ReadLog.MaxCallerChars);
    }

    [Fact]
    public async Task A_caller_that_did_not_name_itself_is_nobody_in_the_event()
    {
        var publisher = new Publisher();

        await Answer(new RunAnswer(200, Record, Json: true, RunId: Run), publisher, caller: null);

        using var json = JsonDocument.Parse(Assert.Single(publisher.Events).ToEnvelopeJson());
        Assert.False(json.RootElement.GetProperty("data").TryGetProperty("requested_by", out _));
    }

    [Fact]
    public async Task The_door_says_which_run_it_gave_and_only_when_it_gave_one()
    {
        var reader = new RunReader(
            (workItemId, runId, _) => Task.FromResult<string?>(runId == Run && workItemId == 4
                ? """{"id":"run-0123456789abcdef","evidenceBlob":"https://gatehouseevidence.blob.core.windows.net/evidence/assessments/run-0123456789abcdef-aaaaaaaaaaaa.json"}"""
                : null),
            (_, _) => Task.FromResult<string?>("""{"runId":"run-0123456789abcdef"}"""),
            (_, _) => Task.FromResult<IReadOnlyList<RunListing>>([new RunListing(Run, DateTimeOffset.UnixEpoch, "Approved", false)]));

        Assert.Equal(Run, (await reader.ReadAsync(4, Run, false, CancellationToken.None)).RunId);
        Assert.Equal(Run, (await reader.ReadAsync(4, Run, true, CancellationToken.None)).RunId);
        Assert.Equal(Run, (await reader.LatestAsync(4, false, false, CancellationToken.None)).RunId);
        Assert.Null((await reader.ReadAsync(5, Run, false, CancellationToken.None)).RunId);
        Assert.Null((await reader.ReadAsync(4, "not-a-run", false, CancellationToken.None)).RunId);
        Assert.Null((await reader.LatestAsync(0, false, false, CancellationToken.None)).RunId);
    }

    [Fact]
    public void The_two_read_doors_tell_the_timeline_before_they_answer()
    {
        // The Functions are compiled by CI only, so the wiring is held here by its text: each
        // door passes its answer through the log, with its own name, before it writes a response.
        var source = File.ReadAllText(Path.Combine(RepoFiles.Root, "src", "Gatehouse.Intake", "ReadRunFunction.cs"));

        foreach (var door in new[] { "ReadRun", "ReadLatestAssessment" })
        {
            var declared = source.IndexOf($"[Function(\"{door}\")]", StringComparison.Ordinal);
            var logged = source.IndexOf(
                $"answer, workItemId, \"{door}\", evidence, CallerOf(request), publisher, Now, cancellationToken, SignedInOf(request));",
                declared, StringComparison.Ordinal);
            var answered = source.IndexOf("request.CreateResponse(", declared, StringComparison.Ordinal);
            Assert.True(declared >= 0 && logged > declared && answered > logged, door);
        }

        Assert.Equal(2, source.Split("ReadLog.AnswerAsync(").Length - 1);
        Assert.Equal(2, source.Split("request.CreateResponse(").Length - 1);
        Assert.Contains("request.Headers.TryGetValues(ReadLog.CallerHeader, out var values)", source);
        Assert.Contains("private static DateTimeOffset Now() => DateTimeOffset.UtcNow;", source);
        // Who signed in, at a door that asks for a sign in, comes from the wiring in front of the door (DoorSignIn).
        Assert.Contains("private static string? SignedInOf(HttpRequestData request) => DoorSignIn.Of(request.FunctionContext.Items);", source);
    }
}

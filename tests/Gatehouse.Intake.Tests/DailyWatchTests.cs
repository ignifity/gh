using System.Text.Json;
using Gatehouse.Core;
using Xunit;

namespace Gatehouse.Intake.Tests;

/// <summary>
/// The check the Intake starts by itself once a day (essential outcome 1, the word continuous;
/// docs/spoke-design.md, decision 47). These tests hold what the timer asks the hub for: a
/// preview, against the pin, under a label that names the day, with what the timer saw of the
/// pages. They hold that the event it publishes is one the hub reads, and that the timer never
/// asks for a flag.
/// </summary>
public class DailyWatchTests
{
    private const string Pin = "snap-0dc5fea249299ab9";
    private const string Predicted = "snap-1111222233334444";
    private static readonly DateOnly Day = new(2026, 11, 14);
    private static readonly PagesWatch AsPublished = new(Pin, 381, []);
    private static readonly PagesWatch Differs = new(Predicted, 383,
        [new WatchedDocument("Directive on Automated Decision-Making", 2, 1, 3), new WatchedDocument("AI Strategy", 0, 0, 1)]);

    private static GatehouseEvent Published(ReassessmentAsk ask)
    {
        var made = OutboundEvent.ForReassessment(ask, DailyWatch.Source);
        var json = JsonSerializer.Serialize(new
        {
            specversion = "1.0", type = made.Type, source = made.Source, subject = made.Subject, id = made.Id,
            time = "2026-11-14T09:30:04Z", data = made.Data,
        });
        var result = GatehouseEventParser.Parse(json);
        Assert.True(result.Ok, result.Error);
        return result.Event!;
    }

    [Fact]
    public void The_timer_runs_once_a_day_at_half_past_nine_utc()
    {
        // Six fields, the first is seconds (Microsoft Learn, Timer trigger for Azure Functions).
        Assert.Equal("0 30 9 * * *", DailyWatch.Schedule);
    }

    [Fact]
    public void The_pin_is_the_key_the_hub_assesses_against()
    {
        var hub = File.ReadAllText(Path.Combine(RepoFiles.Root, "src", "Gatehouse.Hub", "HubSettings.cs"));

        Assert.Contains($"public const string AssessmentSnapshotKey = \"{DailyWatch.PinKey}\";", hub);
        Assert.StartsWith("Gatehouse:", DailyWatch.PinKey);
    }

    [Fact]
    public void The_check_of_a_day_is_a_preview_against_the_pin_under_the_label_of_the_day()
    {
        var (ask, problem) = DailyWatch.AskOf(Pin, Day, AsPublished);

        Assert.Null(problem);
        Assert.Equal(Pin, ask!.SnapshotId);
        Assert.Equal(ReassessmentModes.Preview, ask.Mode);
        Assert.Equal("timer/2026-11-14", ask.Label);
        Assert.Equal("the timer of the Intake", ask.RequestedBy);
        Assert.Same(AsPublished, ask.Watch);
    }

    [Fact]
    public void The_label_of_a_day_names_the_day_and_begins_as_every_label_of_the_timer()
    {
        Assert.Equal("timer/", DailyWatch.LabelPrefix);
        Assert.Equal("timer/2027-01-05", DailyWatch.LabelOf(new DateOnly(2027, 1, 5)));
        foreach (var day in new[] { Day, new DateOnly(2027, 1, 1), new DateOnly(2026, 12, 31) })
        {
            Assert.StartsWith(DailyWatch.LabelPrefix, DailyWatch.LabelOf(day));
            // The hub reads the event of that day.
            Assert.Equal(DailyWatch.LabelOf(day), Published(DailyWatch.AskOf(Pin, day, AsPublished).Ask!).Reassessment!.Label);
        }
    }

    [Theory]
    [InlineData("timer/2026-11-14")]
    [InlineData("timer/2027-01-01")]
    [InlineData("timer/anything")]
    [InlineData("timer/")]
    [InlineData("Timer/2026-11-14")]
    [InlineData("TIMER/2026-11-14")]
    public void The_door_takes_no_label_of_the_timer_from_a_caller(string label)
    {
        // A label already used is a replay. A caller that took the label of a day first would
        // leave the timer without its record, or put a record there that the timer did not make.
        var (asked, error) = ReassessmentAsks.Parse(JsonSerializer.Serialize(new { snapshotId = Pin, mode = "preview", label }));

        Assert.Null(asked);
        Assert.Contains("label cannot begin with timer/", error);
        Assert.Contains("the daily timer of the Intake", error);
    }

    [Theory]
    [InlineData("timer")]
    [InlineData("timers/2026-11-14")]
    [InlineData("a timer/2026-11-14")]
    [InlineData("ops-7/timer/1")]
    public void A_label_that_only_looks_like_one_of_the_timer_is_taken(string label)
    {
        var (asked, error) = ReassessmentAsks.Parse(JsonSerializer.Serialize(new { snapshotId = Pin, mode = "preview", label }));

        Assert.Null(error);
        Assert.Equal(label, asked!.Label);
    }

    [Theory]
    [InlineData("the timer of the Intake")]
    [InlineData("The Timer of the Intake")]
    [InlineData(" the timer of the Intake ")]
    public void The_door_takes_the_name_of_the_timer_from_no_caller(string name)
    {
        var (asked, error) = ReassessmentAsks.Parse(
            JsonSerializer.Serialize(new { snapshotId = Pin, mode = "preview", label = "by hand", requestedBy = name }));

        Assert.Null(asked);
        Assert.Contains("requestedBy cannot be the name of the daily timer", error);
    }

    [Fact]
    public void A_caller_that_names_the_timer_beside_other_words_is_taken_as_written()
    {
        var (asked, error) = ReassessmentAsks.Parse(JsonSerializer.Serialize(
            new { snapshotId = Pin, mode = "preview", label = "by hand", requestedBy = "a person, after the timer of the Intake was red" }));

        Assert.Null(error);
        Assert.Equal("a person, after the timer of the Intake was red", asked!.RequestedBy);
    }

    [Fact]
    public void The_id_of_the_record_of_a_day_is_the_one_the_pipeline_works_out()
    {
        // ops/run_reassessment.py works the id out again to read the record (check_id), and a
        // test of that script holds the same two ids. So the two languages agree, and not by chance.
        Assert.Equal("run-bd3f1bec244112f3", RunIdentity.ComputeReassessmentRunId("snap-0dc5fea249299ab9", "preview", "timer/2026-11-14"));
        Assert.Equal("run-31c29179913b061c", RunIdentity.ComputeReassessmentRunId("snap-aaaaaaaaaaaaaaaa", "preview", "nightly/1"));
        Assert.Equal("run-bd3f1bec244112f3", ReassessmentAsks.RunId(DailyWatch.AskOf("snap-0dc5fea249299ab9", Day, AsPublished).Ask!));
    }

    [Fact]
    public void Two_days_are_two_records_and_one_day_is_one()
    {
        var first = ReassessmentAsks.RunId(DailyWatch.AskOf(Pin, Day, AsPublished).Ask!);
        var again = ReassessmentAsks.RunId(DailyWatch.AskOf(Pin, Day, Differs).Ask!);
        var next = ReassessmentAsks.RunId(DailyWatch.AskOf(Pin, Day.AddDays(1), AsPublished).Ask!);

        // The id follows from the snapshot, the mode and the label. What the timer saw is not a
        // part of it: a second start on the same day finds the record of the first.
        Assert.Equal(first, again);
        Assert.NotEqual(first, next);
        Assert.Equal(RunIdentity.ComputeReassessmentRunId(Pin, "preview", "timer/2026-11-14"), first);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("snap-1")]
    [InlineData("assessment-v11")]
    [InlineData("snap-0DC5FEA249299AB9")]
    public void A_pin_that_names_no_snapshot_gives_no_request_and_says_why(string? pin)
    {
        var (ask, problem) = DailyWatch.AskOf(pin, Day, AsPublished);

        Assert.Null(ask);
        Assert.Contains("Gatehouse:Assessment:SnapshotId names no published snapshot", problem);
        Assert.Contains("No check was asked for", problem);
    }

    [Fact]
    public void A_pin_with_a_space_around_it_is_the_pin()
    {
        Assert.Equal(Pin, DailyWatch.AskOf($" {Pin}\n", Day, AsPublished).Ask!.SnapshotId);
    }

    [Fact]
    public void The_event_of_the_timer_is_one_the_hub_reads_with_what_the_timer_saw()
    {
        var read = Published(DailyWatch.AskOf(Pin, Day, Differs).Ask!);

        Assert.Equal(EventTypes.ReassessmentRequired, read.Type);
        Assert.Equal(0, read.WorkItemId);
        Assert.Equal("the timer of the Intake", read.RequestedByName);
        Assert.Equal("preview", read.Reassessment!.Mode);
        Assert.Equal("timer/2026-11-14", read.Reassessment.Label);
        Assert.Equal(Predicted, read.Reassessment.Watch!.PredictedSnapshotId);
        Assert.Equal(383, read.Reassessment.Watch.Chunks);
        Assert.Equal(Differs.Documents.ToArray(), read.Reassessment.Watch.Documents.ToArray());
        Assert.False(read.Reassessment.Watch.AsPublished);
    }

    [Fact]
    public void Pages_that_give_what_is_published_reach_the_hub_as_a_watch_with_no_document()
    {
        var read = Published(DailyWatch.AskOf(Pin, Day, AsPublished).Ask!);

        Assert.True(read.Reassessment!.Watch!.AsPublished);
        Assert.Equal(381, read.Reassessment.Watch.Chunks);
    }

    [Fact]
    public void A_watch_that_was_not_done_reaches_the_hub_with_its_reason_and_the_check_is_still_asked_for()
    {
        var failed = PagesWatch.Failed(IndexerFailures.Database("42501", "permission denied for table snapshots"));
        var read = Published(DailyWatch.AskOf(Pin, Day, failed).Ask!);

        Assert.Equal("preview", read.Reassessment!.Mode);
        Assert.Equal(failed.NotDone, read.Reassessment.Watch!.NotDone);
        Assert.False(read.Reassessment.Watch.AsPublished);
    }

    [Fact]
    public void The_event_of_the_timer_says_that_it_came_from_the_timer_and_through_no_door()
    {
        var ask = DailyWatch.AskOf(Pin, Day, AsPublished).Ask!;

        Assert.Equal("/gatehouse/intake/timer", DailyWatch.Source);
        Assert.Equal(DailyWatch.Source, OutboundEvent.ForReassessment(ask, DailyWatch.Source).Source);
        Assert.Equal(DailyWatch.Source, Published(ask).Source);
        // A request of the door keeps the source of the door.
        Assert.Equal(ReassessmentAsks.Source, OutboundEvent.ForReassessment(new ReassessmentAsk(Pin, "preview", "by hand")).Source);
        Assert.NotEqual(ReassessmentAsks.Source, DailyWatch.Source);
    }

    [Fact]
    public void The_event_of_the_timer_has_the_id_of_its_record_so_a_second_start_is_the_same_event()
    {
        var first = OutboundEvent.ForReassessment(DailyWatch.AskOf(Pin, Day, AsPublished).Ask!, DailyWatch.Source);
        var again = OutboundEvent.ForReassessment(DailyWatch.AskOf(Pin, Day, Differs).Ask!, DailyWatch.Source);

        Assert.Equal("reassessment-" + RunIdentity.ComputeReassessmentRunId(Pin, "preview", "timer/2026-11-14"), first.Id);
        Assert.Equal(first.Id, again.Id);
        Assert.Equal("workitems/0/revisions/0", first.Subject);
    }

    [Fact]
    public void A_watch_the_hub_would_refuse_is_sent_as_a_watch_that_was_not_done_and_the_check_is_still_asked_for()
    {
        // An event the hub refuses leaves the day without a record. The timer reads its own
        // watch the way the hub does, and says what was wrong in place of a watch that is lost.
        var general = "data.reassessment.watch must say what the timer saw";
        (PagesWatch Odd, string Named)[] cases =
        [
            (new PagesWatch(null, 381, []), general),
            (new PagesWatch("", 381, []), general),
            (new PagesWatch("snap-0DC5FEA249299AB9", 381, []), general),
            (new PagesWatch(Pin, -1, []), general),
            (new PagesWatch(Pin, 381, [new WatchedDocument("Directive", 0, 0, 0)]), "only a document that differs is named"),
            (new PagesWatch(Pin, 381, [new WatchedDocument("Directive", 1, 0, 0), new WatchedDocument("Directive", 0, 1, 0)]), "names a document twice"),
            (new PagesWatch(Pin, 381, [new WatchedDocument("", 1, 0, 0)]), general),
            (new PagesWatch(Pin, 381, [new WatchedDocument(new string('n', 201), 1, 0, 0)]), general),
            (new PagesWatch(Pin, 381, [new WatchedDocument("Directive\non two lines", 1, 0, 0)]), general),
            (new PagesWatch(Pin, 381, [new WatchedDocument("Directive", -1, 2, 0)]), general),
            (new PagesWatch(Pin, 381, Enumerable.Range(0, 51).Select(number => new WatchedDocument($"Document {number}", 1, 0, 0)).ToArray()),
                "names more than 50 documents"),
        ];

        foreach (var (odd, named) in cases)
        {
            var (ask, problem) = DailyWatch.AskOf(Pin, Day, odd);

            Assert.Null(problem);
            Assert.NotNull(ask!.Watch!.NotDone);
            Assert.StartsWith("The timer held the pages, and what it saw could not be put on a request. ", ask.Watch.NotDone);
            Assert.Contains(named, ask.Watch.NotDone);
            Assert.False(ask.Watch.AsPublished);
            Assert.Empty(ask.Watch.Documents);

            var read = Published(ask);
            Assert.Equal(ask.Watch.NotDone, read.Reassessment!.Watch!.NotDone);
            Assert.Equal("preview", read.Reassessment.Mode);
        }
    }

    [Fact]
    public void A_watch_the_hub_reads_is_sent_as_it_is()
    {
        var failed = PagesWatch.Failed("the page answered 503");

        Assert.Same(AsPublished, DailyWatch.Sayable(AsPublished));
        Assert.Same(Differs, DailyWatch.Sayable(Differs));
        Assert.Same(failed, DailyWatch.Sayable(failed));
        var full = new PagesWatch(Pin, 381, Enumerable.Range(0, 50).Select(number => new WatchedDocument($"Document {number}", 1, 0, 0)).ToArray());
        Assert.Same(full, DailyWatch.Sayable(full));
    }

    [Fact]
    public void The_event_carries_names_and_counts_and_nothing_else_of_the_watch()
    {
        var made = OutboundEvent.ForReassessment(DailyWatch.AskOf(Pin, Day, Differs).Ask!);
        using var data = JsonDocument.Parse(JsonSerializer.Serialize(made.Data));
        var watch = data.RootElement.GetProperty("reassessment").GetProperty("watch");

        Assert.Equal(new[] { "chunks", "documents", "predictedSnapshotId" }, watch.EnumerateObject().Select(part => part.Name).Order().ToArray());
        foreach (var document in watch.GetProperty("documents").EnumerateArray())
        {
            Assert.Equal(new[] { "changed", "name", "new", "retire" }, document.EnumerateObject().Select(part => part.Name).Order().ToArray());
        }
    }

    [Fact]
    public void A_request_of_the_door_carries_no_watch_and_its_event_names_none()
    {
        var (asked, _) = ReassessmentAsks.Parse(
            "{\"snapshotId\":\"" + Pin + "\",\"mode\":\"preview\",\"label\":\"by hand\",\"watch\":{\"predictedSnapshotId\":\"" + Pin + "\",\"chunks\":381,\"documents\":[]}}");

        // Only the timer saw the pages. A caller of the door cannot put a watch on a record.
        Assert.Null(asked!.Watch);
        using var data = JsonDocument.Parse(JsonSerializer.Serialize(OutboundEvent.ForReassessment(asked).Data));
        Assert.False(data.RootElement.GetProperty("reassessment").TryGetProperty("watch", out _));
    }

    [Fact]
    public void The_log_line_says_what_the_timer_saw()
    {
        Assert.Equal(
            $"The official pages give what is published: 381 chunks, snapshot {Pin}.", DailyWatch.Said(AsPublished));
        Assert.Equal(
            "The official pages no longer give what is published. Directive on Automated Decision-Making: 2 to add, 1 to retire, 3 of them changed; " +
            $"AI Strategy: 0 to add, 0 to retire, 1 of them changed. A publish would make {Predicted}. Nothing was published.",
            DailyWatch.Said(Differs));
        Assert.Equal(
            "The official pages could not be held against what is published: the page answered 503",
            DailyWatch.Said(PagesWatch.Failed("the page answered 503")));
    }

    [Fact]
    public void The_function_of_the_timer_asks_for_a_dry_run_and_never_for_a_publish_or_a_flag()
    {
        var function = File.ReadAllText(Path.Combine(RepoFiles.Root, "src", "Gatehouse.Intake", "Indexing", "DailyWatchFunction.cs"));

        Assert.Contains("[TimerTrigger(DailyWatch.Schedule)] TimerInfo timer", function);
        Assert.Contains("IndexerRun.RunAsync(credential, settings, publish: false, cancellationToken)", function);
        Assert.DoesNotContain("publish: true", function);
        Assert.DoesNotContain("ReassessmentModes.Flag", function);
        Assert.DoesNotContain("RunOnStartup", function);
        Assert.Contains("DailyWatch.AskOf(configuration[DailyWatch.PinKey], day, watch)", function);
        Assert.Contains("publisher.PublishAsync(OutboundEvent.ForReassessment(ask, DailyWatch.Source), cancellationToken)", function);
        Assert.Equal(1, function.Split("PublishAsync(").Length - 1);
        Assert.Contains("watch = PagesWatch.Failed(", function);
        // One timer, and nothing else in the app starts by a clock.
        var sources = Directory.GetFiles(Path.Combine(RepoFiles.Root, "src", "Gatehouse.Intake"), "*.cs", SearchOption.AllDirectories)
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"));
        Assert.Equal(1, sources.Sum(path => File.ReadAllText(path).Split("[TimerTrigger(").Length - 1));
    }

    [Fact]
    public void The_app_holds_the_package_of_the_timer_and_sets_no_time_zone()
    {
        var project = File.ReadAllText(Path.Combine(RepoFiles.Root, "src", "Gatehouse.Intake", "Gatehouse.Intake.csproj"));
        var template = File.ReadAllText(Path.Combine(RepoFiles.Root, "infra", "09-intake.bicep"));

        Assert.Contains("<PackageReference Include=\"Microsoft.Azure.Functions.Worker.Extensions.Timer\" Version=\"4.3.1\" />", project);
        // On the Flex Consumption plan a time zone setting is not supported and can break the app
        // (Microsoft Learn, Timer trigger for Azure Functions, read 13 November 2026).
        Assert.DoesNotContain("WEBSITE_TIME_ZONE", template);
        Assert.DoesNotContain("name: 'TZ'", template);
    }
}

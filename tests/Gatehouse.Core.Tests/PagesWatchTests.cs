using System.Text.Json;
using Xunit;

namespace Gatehouse.Core.Tests;

/// <summary>
/// What the daily timer saw of the official pages rides on the preview it asks for (essential
/// outcome 1, the word continuous; 13 Nov 2026). These tests hold what such an event may say:
/// names and counts, a watch that is whole or a reason that it was not done, on a preview and
/// on nothing else. A watch that is half said is refused, so no record shows one the timer
/// did not make.
/// </summary>
public class PagesWatchTests
{
    private const string Snapshot = "snap-0dc5fea249299ab9";
    private const string Predicted = "snap-1111222233334444";

    private static string Check(string mode, string watch) =>
        "{\"specversion\":\"1.0\",\"type\":\"ReassessmentRequired\",\"source\":\"/gatehouse/intake/reassessments\"," +
        "\"subject\":\"workitems/0/revisions/0\",\"id\":\"reassessment-run-aaaa\",\"time\":\"2026-11-14T09:30:04Z\"," +
        "\"data\":{\"workItemId\":0,\"revision\":0,\"requestedBy\":{\"displayName\":\"the timer of the Intake\"}," +
        "\"reassessment\":{\"snapshotId\":\"" + Snapshot + "\",\"mode\":\"" + mode + "\",\"label\":\"timer/2026-11-14\"" +
        (watch.Length == 0 ? "" : ",\"watch\":" + watch) + "}}}";

    private static string Whole(string documents) =>
        "{\"predictedSnapshotId\":\"" + Predicted + "\",\"chunks\":381,\"documents\":" + documents + "}";

    private static PagesWatch Read(string watch)
    {
        var result = GatehouseEventParser.Parse(Check("preview", watch));
        Assert.True(result.Ok, result.Error);
        return result.Event!.Reassessment!.Watch!;
    }

    private static string Refused(string mode, string watch)
    {
        var result = GatehouseEventParser.Parse(Check(mode, watch));
        Assert.False(result.Ok);
        return result.Error!;
    }

    [Fact]
    public void A_preview_without_a_watch_is_read_as_before()
    {
        var result = GatehouseEventParser.Parse(Check("preview", ""));

        Assert.True(result.Ok, result.Error);
        Assert.Null(result.Event!.Reassessment!.Watch);
        Assert.Equal("timer/2026-11-14", result.Event.Reassessment.Label);
    }

    [Fact]
    public void A_watch_whose_pages_give_what_is_published_names_no_document()
    {
        var watch = Read(Whole("[]"));

        Assert.True(watch.AsPublished);
        Assert.Equal(Predicted, watch.PredictedSnapshotId);
        Assert.Equal(381, watch.Chunks);
        Assert.Empty(watch.Documents);
        Assert.Null(watch.NotDone);
    }

    [Fact]
    public void A_watch_names_each_document_that_differs_with_its_three_counts()
    {
        var watch = Read(Whole(
            "[{\"name\":\"Directive on Automated Decision-Making\",\"new\":2,\"retire\":1,\"changed\":3}," +
            "{\"name\":\"AI Strategy\",\"new\":0,\"retire\":0,\"changed\":1}]"));

        Assert.False(watch.AsPublished);
        Assert.Equal(2, watch.Documents.Count);
        Assert.Equal(new WatchedDocument("Directive on Automated Decision-Making", 2, 1, 3), watch.Documents[0]);
        Assert.Equal(new WatchedDocument("AI Strategy", 0, 0, 1), watch.Documents[1]);
    }

    [Fact]
    public void A_watch_that_was_not_done_holds_the_reason_and_is_not_taken_as_unchanged()
    {
        var watch = Read("{\"notDone\":\"HttpRequestException: the page answered 503\"}");

        Assert.False(watch.AsPublished);
        Assert.Equal("HttpRequestException: the page answered 503", watch.NotDone);
        Assert.Null(watch.PredictedSnapshotId);
        Assert.Empty(watch.Documents);
    }

    [Fact]
    public void A_watch_that_was_not_done_may_say_no_chunks_and_no_documents_beside_the_reason()
    {
        var watch = Read("{\"notDone\":\"no page was read\",\"chunks\":0,\"documents\":[],\"predictedSnapshotId\":null}");

        Assert.Equal("no page was read", watch.NotDone);
    }

    [Theory]
    [InlineData("{\"notDone\":\"no page was read\",\"chunks\":381}")]
    [InlineData("{\"notDone\":\"no page was read\",\"predictedSnapshotId\":\"snap-1111222233334444\"}")]
    [InlineData("{\"notDone\":\"no page was read\",\"documents\":[{\"name\":\"AI Strategy\",\"new\":1,\"retire\":0,\"changed\":0}]}")]
    [InlineData("{\"notDone\":\"no page was read\",\"pages\":\"all\"}")]
    public void A_watch_that_was_not_done_says_nothing_else(string watch)
    {
        Assert.Contains("holds the reason and nothing more", Refused("preview", watch));
    }

    [Theory]
    [InlineData("{\"notDone\":\"\"}")]
    [InlineData("{\"notDone\":\"   \"}")]
    [InlineData("{\"notDone\":7}")]
    [InlineData("{\"notDone\":\"one line\\nand another\"}")]
    public void A_reason_is_one_line_that_says_something(string watch)
    {
        Assert.Contains("notDone must be a reason in one line", Refused("preview", watch));
    }

    [Fact]
    public void A_reason_longer_than_the_record_keeps_is_refused()
    {
        Assert.Contains("at most 400 characters", Refused("preview", "{\"notDone\":\"" + new string('x', 401) + "\"}"));
        Assert.Equal(400, Read("{\"notDone\":\"" + new string('x', 400) + "\"}").NotDone!.Length);
    }

    [Theory]
    [InlineData("\"as published\"")]
    [InlineData("[]")]
    [InlineData("7")]
    [InlineData("{}")]
    [InlineData("{\"chunks\":381,\"documents\":[]}")]
    [InlineData("{\"predictedSnapshotId\":\"snap-1111222233334444\",\"documents\":[]}")]
    [InlineData("{\"predictedSnapshotId\":\"snap-1111222233334444\",\"chunks\":381}")]
    [InlineData("{\"predictedSnapshotId\":\"snap-1\",\"chunks\":381,\"documents\":[]}")]
    [InlineData("{\"predictedSnapshotId\":\"snap-111122223333444G\",\"chunks\":381,\"documents\":[]}")]
    [InlineData("{\"predictedSnapshotId\":\"SNAP-1111222233334444\",\"chunks\":381,\"documents\":[]}")]
    [InlineData("{\"predictedSnapshotId\":7,\"chunks\":381,\"documents\":[]}")]
    [InlineData("{\"predictedSnapshotId\":\"snap-1111222233334444\",\"chunks\":-1,\"documents\":[]}")]
    [InlineData("{\"predictedSnapshotId\":\"snap-1111222233334444\",\"chunks\":\"381\",\"documents\":[]}")]
    [InlineData("{\"predictedSnapshotId\":\"snap-1111222233334444\",\"chunks\":3.5,\"documents\":[]}")]
    [InlineData("{\"predictedSnapshotId\":\"snap-1111222233334444\",\"chunks\":381,\"documents\":{}}")]
    [InlineData("{\"predictedSnapshotId\":\"snap-1111222233334444\",\"chunks\":381,\"documents\":[\"AI Strategy\"]}")]
    [InlineData("{\"predictedSnapshotId\":\"snap-1111222233334444\",\"chunks\":381,\"documents\":[{\"new\":1,\"retire\":0,\"changed\":0}]}")]
    [InlineData("{\"predictedSnapshotId\":\"snap-1111222233334444\",\"chunks\":381,\"documents\":[{\"name\":\"\",\"new\":1,\"retire\":0,\"changed\":0}]}")]
    [InlineData("{\"predictedSnapshotId\":\"snap-1111222233334444\",\"chunks\":381,\"documents\":[{\"name\":\"a\\tb\",\"new\":1,\"retire\":0,\"changed\":0}]}")]
    [InlineData("{\"predictedSnapshotId\":\"snap-1111222233334444\",\"chunks\":381,\"documents\":[{\"name\":\"AI Strategy\",\"retire\":0,\"changed\":0}]}")]
    [InlineData("{\"predictedSnapshotId\":\"snap-1111222233334444\",\"chunks\":381,\"documents\":[{\"name\":\"AI Strategy\",\"new\":1,\"changed\":0}]}")]
    [InlineData("{\"predictedSnapshotId\":\"snap-1111222233334444\",\"chunks\":381,\"documents\":[{\"name\":\"AI Strategy\",\"new\":1,\"retire\":0}]}")]
    [InlineData("{\"predictedSnapshotId\":\"snap-1111222233334444\",\"chunks\":381,\"documents\":[{\"name\":\"AI Strategy\",\"new\":-1,\"retire\":0,\"changed\":2}]}")]
    [InlineData("{\"predictedSnapshotId\":\"snap-1111222233334444\",\"chunks\":381,\"documents\":[{\"name\":\"AI Strategy\",\"new\":\"1\",\"retire\":0,\"changed\":0}]}")]
    public void A_watch_that_is_half_said_is_refused(string watch)
    {
        Assert.Contains("data.reassessment.watch must say what the timer saw", Refused("preview", watch));
    }

    [Fact]
    public void A_document_with_nothing_to_add_retire_or_change_is_not_named()
    {
        var error = Refused("preview", Whole("[{\"name\":\"AI Strategy\",\"new\":0,\"retire\":0,\"changed\":0}]"));

        Assert.Contains("only a document that differs is named", error);
    }

    [Fact]
    public void A_document_is_named_once()
    {
        var one = "{\"name\":\"AI Strategy\",\"new\":1,\"retire\":0,\"changed\":0}";

        Assert.Contains("names a document twice", Refused("preview", Whole("[" + one + "," + one + "]")));
    }

    [Fact]
    public void A_watch_names_at_most_fifty_documents_and_a_name_has_at_most_two_hundred_characters()
    {
        string Documents(int count) => "[" + string.Join(",", Enumerable.Range(1, count).Select(number =>
            "{\"name\":\"Document " + number + "\",\"new\":1,\"retire\":0,\"changed\":0}")) + "]";

        Assert.Equal(50, Read(Whole(Documents(50))).Documents.Count);
        Assert.Contains("more than 50 documents", Refused("preview", Whole(Documents(51))));
        Assert.Equal(200, Read(Whole("[{\"name\":\"" + new string('n', 200) + "\",\"new\":1,\"retire\":0,\"changed\":0}]")).Documents[0].Name.Length);
        Refused("preview", Whole("[{\"name\":\"" + new string('n', 201) + "\",\"new\":1,\"retire\":0,\"changed\":0}]"));
    }

    [Fact]
    public void A_watch_rides_on_a_preview_and_never_on_a_flag()
    {
        var error = Refused("flag", Whole("[]"));

        Assert.Contains("rides on a preview", error);
        Assert.Contains("a flag is asked for by a person", error);
    }

    [Fact]
    public void A_watch_that_is_null_is_no_watch()
    {
        var result = GatehouseEventParser.Parse(Check("flag", "null"));

        Assert.True(result.Ok, result.Error);
        Assert.Null(result.Event!.Reassessment!.Watch);
    }

    [Fact]
    public void A_failed_watch_keeps_one_line_of_at_most_four_hundred_characters()
    {
        Assert.Equal("the page answered 503", PagesWatch.Failed("  the page answered 503  ").NotDone);
        Assert.Equal("first second", PagesWatch.Failed("first\nsecond").NotDone);
        Assert.Equal(400, PagesWatch.Failed(new string('x', 900)).NotDone!.Length);
        Assert.Equal("no reason was given", PagesWatch.Failed("  ").NotDone);
        var failed = PagesWatch.Failed("x");
        Assert.False(failed.AsPublished);
        Assert.Null(failed.PredictedSnapshotId);
        Assert.Empty(failed.Documents);
    }

    [Fact]
    public void What_a_failed_watch_says_is_what_an_event_may_carry()
    {
        var failed = PagesWatch.Failed("HttpRequestException: " + new string('y', 900) + "\nsecond line");
        var json = JsonSerializer.Serialize(new { notDone = failed.NotDone });

        Assert.Equal(failed.NotDone, Read(json).NotDone);
    }

    [Theory]
    [InlineData("snap-0dc5fea249299ab9", true)]
    [InlineData("snap-0000000000000000", true)]
    [InlineData("snap-0dc5fea249299ab", false)]
    [InlineData("snap-0dc5fea249299ab99", false)]
    [InlineData("snap-0DC5FEA249299AB9", false)]
    [InlineData("snip-0dc5fea249299ab9", false)]
    [InlineData(" snap-0dc5fea249299ab9", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void The_id_of_a_snapshot_is_snap_and_sixteen_hexadecimal_characters(string? text, bool expected)
    {
        Assert.Equal(expected, PagesWatch.IsSnapshotId(text));
    }
}

using Gatehouse.Core;
using Xunit;

namespace Gatehouse.Standards.Tests;

/// <summary>
/// What a dry run of the indexer says about the official pages, as the daily timer puts it on
/// the record of its check: the snapshot a publish would make, the chunks, and each document
/// that differs with three counts. Names and counts, and no id of a chunk and no text.
/// </summary>
public class PagesWatcherTests
{
    private const string Predicted = "snap-1111222233334444";

    private static DocumentReport Document(string name, int chunks, int added = 0, int retired = 0, int changed = 0, string? retiredOn = null) =>
        new(name, added + retired + changed == 0, chunks, chunks, 0,
            Enumerable.Range(1, added).Select(number => $"{name}/new-{number}").ToArray(),
            Enumerable.Range(1, retired).Select(number => $"{name}/gone-{number}").ToArray(),
            Enumerable.Range(1, changed).Select(number => $"{name}/changed-{number}").ToArray())
        { RetiredOn = retiredOn };

    [Fact]
    public void Pages_that_give_what_is_published_name_no_document()
    {
        var watch = PagesWatcher.Of(new IndexReport(
            [Document("Policy on Service and Digital", 158), Document("AI Strategy", 71)], null, Predicted));

        Assert.True(watch.AsPublished);
        Assert.Equal(Predicted, watch.PredictedSnapshotId);
        Assert.Equal(229, watch.Chunks);
        Assert.Empty(watch.Documents);
        Assert.Null(watch.NotDone);
    }

    [Fact]
    public void Each_document_that_differs_is_named_with_what_a_publish_would_add_retire_and_change()
    {
        var watch = PagesWatcher.Of(new IndexReport(
            [Document("Policy on Service and Digital", 158), Document("Directive on Automated Decision-Making", 99, added: 2, retired: 1, changed: 3),
             Document("AI Strategy", 71, changed: 1)], null, Predicted));

        Assert.False(watch.AsPublished);
        Assert.Equal(
            new[] { new WatchedDocument("Directive on Automated Decision-Making", 2, 1, 3), new WatchedDocument("AI Strategy", 0, 0, 1) },
            watch.Documents.ToArray());
        Assert.Equal(328, watch.Chunks);
    }

    [Fact]
    public void One_kind_of_difference_is_enough()
    {
        foreach (var document in new[] { Document("A", 5, added: 1), Document("B", 5, retired: 1), Document("C", 5, changed: 1) })
        {
            Assert.False(PagesWatcher.Of(new IndexReport([document], null, Predicted)).AsPublished);
        }
    }

    [Fact]
    public void A_document_the_manifest_retired_whose_requirements_are_still_published_differs()
    {
        var watch = PagesWatcher.Of(new IndexReport(
            [Document("AI Strategy", 71), Document("Digital Standards", 0, retired: 11, retiredOn: "2026-11-13")], null, Predicted));

        Assert.Equal(new[] { new WatchedDocument("Digital Standards", 0, 11, 0) }, watch.Documents.ToArray());
    }

    [Fact]
    public void A_document_the_manifest_retired_with_nothing_published_does_not_differ()
    {
        var watch = PagesWatcher.Of(new IndexReport(
            [Document("AI Strategy", 71), Document("Digital Standards", 0, retiredOn: "2026-11-13")], null, Predicted));

        Assert.True(watch.AsPublished);
    }

    [Fact]
    public void The_watch_holds_no_id_of_a_chunk()
    {
        var watch = PagesWatcher.Of(new IndexReport([Document("AI Strategy", 71, added: 2, changed: 1)], null, Predicted));

        var said = System.Text.Json.JsonSerializer.Serialize(watch);
        Assert.DoesNotContain("new-1", said);
        Assert.DoesNotContain("changed-1", said);
    }

    [Fact]
    public void What_the_watch_says_is_what_an_event_may_carry()
    {
        // More documents than an event names, and a name longer than an event takes: the watch
        // is cut to what the hub reads, so the check of the day is not refused for its size.
        var many = Enumerable.Range(1, 60).Select(number => Document($"Document {number}", 1, added: 1)).ToList();
        many.Add(Document(new string('n', 300), 1, changed: 1));

        var watch = PagesWatcher.Of(new IndexReport(many, null, Predicted));

        Assert.Equal(PagesWatch.DocumentsAtMost, watch.Documents.Count);
        Assert.Equal("Document 1", watch.Documents[0].Name);
        var long_name = PagesWatcher.Of(new IndexReport([Document(new string('n', 300), 1, changed: 1)], null, Predicted));
        Assert.Equal(PagesWatch.NameCharsAtMost, long_name.Documents[0].Name.Length);
    }

    [Fact]
    public void A_dry_run_of_no_document_says_no_chunk_and_names_none()
    {
        var watch = PagesWatcher.Of(new IndexReport([], null, Predicted));

        Assert.True(watch.AsPublished);
        Assert.Equal(0, watch.Chunks);
    }
}

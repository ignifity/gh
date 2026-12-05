using Gatehouse.Core;

namespace Gatehouse.Standards;

/// <summary>
/// What a dry run of the indexer says about the official pages, as the daily timer puts it on
/// the record of its check (essential outcome 1, the word continuous; 13 Nov 2026): the
/// snapshot a publish would make now, how many chunks the pages give, and each document whose
/// pages no longer give what is published, with three counts. A document the manifest retired
/// whose requirements are still published is one of them: its publish has not followed.
///
/// Names and counts only. The texts a publish would add stay in the report of the dry run,
/// which the pipeline prints: content does not ride in an event.
/// </summary>
public static class PagesWatcher
{
    public static PagesWatch Of(IndexReport report)
    {
        ArgumentNullException.ThrowIfNull(report);
        var differs = report.Documents
            .Where(document => document.NewIds.Count + document.RetireIds.Count + document.ChangedIds.Count > 0)
            .Take(PagesWatch.DocumentsAtMost)
            .Select(document => new WatchedDocument(
                document.Name.Length <= PagesWatch.NameCharsAtMost ? document.Name : document.Name[..PagesWatch.NameCharsAtMost],
                document.NewIds.Count, document.RetireIds.Count, document.ChangedIds.Count))
            .ToArray();
        return new PagesWatch(report.PredictedSnapshotId, report.TotalChunks, differs);
    }
}

using System.Globalization;

namespace Gatehouse.Core;

/// <summary>
/// The snapshot id: a hash over the ordered (chunk id, version) pairs of the published
/// set. The same published set always gives the same id, whatever order the pairs
/// arrive in, so the indexer and the hub can compute it independently and agree.
/// The id travels into every run record and into Last assessed snapshot on the work
/// item; a newer snapshot is what raises ReassessmentRequired (outcome 1).
/// </summary>
public static class StandardsSnapshot
{
    public static string ComputeId(IEnumerable<(string ChunkId, int Version)> published)
    {
        ArgumentNullException.ThrowIfNull(published);
        var parts = published
            .Select(pair =>
            {
                ArgumentException.ThrowIfNullOrWhiteSpace(pair.ChunkId);
                return $"{pair.ChunkId}@{pair.Version.ToString(CultureInfo.InvariantCulture)}";
            })
            .OrderBy(part => part, StringComparer.Ordinal)
            .ToArray();
        if (parts.Length == 0)
        {
            throw new ArgumentException("A snapshot of nothing has no id; publish at least one chunk.", nameof(published));
        }

        return "snap-" + RunIdentity.Fingerprint(parts)[..16];
    }
}

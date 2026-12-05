using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Gatehouse.Core;

/// <summary>
/// Ids and hashes that make a run repeatable. The same input always gives the same id,
/// so a second delivery of the same event is dropped at the Cosmos "create if not exists".
/// </summary>
public static class RunIdentity
{
    /// <summary>Hash of work item id, revision, phase and prompt version.</summary>
    public static string ComputeRunId(long workItemId, int revision, int phase, string promptVersion)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(promptVersion);
        var text = string.Create(CultureInfo.InvariantCulture, $"{workItemId}|{revision}|{phase}|{promptVersion}");
        return "run-" + Hex(text)[..16];
    }

    /// <summary>The id of an evaluation run: the snapshot and the label join the prompt version,
    /// so each labelled run on a prompt and a snapshot is its own record and never the record of
    /// the live run of that card. The three texts are joined with their lengths (Fingerprint),
    /// so a label can never be read as part of a snapshot id.</summary>
    public static string ComputeEvaluationRunId(
        long workItemId, int revision, int phase, string promptVersion, string snapshotId, string label, string? entry = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(promptVersion);
        ArgumentException.ThrowIfNullOrWhiteSpace(snapshotId);
        ArgumentException.ThrowIfNullOrWhiteSpace(label);

        // A run of a register entry names the entry too: every such run has work item id 0, so
        // without it two entries asked with one label would be one record. A run of a card has
        // no entry, and its id is what it always was.
        var named = entry is null
            ? Fingerprint(promptVersion, snapshotId, label)
            : Fingerprint(promptVersion, snapshotId, label, entry);
        var text = string.Create(CultureInfo.InvariantCulture, $"{workItemId}|{revision}|{phase}|evaluation|{named}");
        return "run-" + Hex(text)[..16];
    }

    /// <summary>The id of a draft registration asked for as an evaluation run: the prompt
    /// version, the label and the source of the test set. Such a run is about no work item
    /// and no snapshot of the standards. The word in the middle keeps it apart from every
    /// evaluation run of an assessment, whatever the three texts are.</summary>
    public static string ComputeDraftEvaluationRunId(int gate, string promptVersion, string label, string source)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(promptVersion);
        ArgumentException.ThrowIfNullOrWhiteSpace(label);
        ArgumentException.ThrowIfNullOrWhiteSpace(source);

        var text = string.Create(CultureInfo.InvariantCulture, $"0|0|{gate}|draft-evaluation|{Fingerprint(promptVersion, label, source)}");
        return "run-" + Hex(text)[..16];
    }

    /// <summary>The id of a check of the register against a snapshot: the snapshot, whether it
    /// only looks or also flags, and the label. The same request twice is the same record, so a
    /// second delivery resumes the check and never starts a twin.</summary>
    public static string ComputeReassessmentRunId(string snapshotId, string mode, string label)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(snapshotId);
        ArgumentException.ThrowIfNullOrWhiteSpace(mode);
        ArgumentException.ThrowIfNullOrWhiteSpace(label);
        return "run-" + Hex("reassessment|" + Fingerprint(snapshotId, mode, label))[..16];
    }

    /// <summary>The id of the record of a deletion: the work item of the system, whether the
    /// request only names the records or also deletes them, and the label. The same request
    /// twice is the same record, so a second delivery resumes and never starts a twin.</summary>
    public static string ComputeDeletionRunId(long workItemId, string mode, string label)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(mode);
        ArgumentException.ThrowIfNullOrWhiteSpace(label);
        return "run-" + Hex("deletion|" + Fingerprint(workItemId.ToString(CultureInfo.InvariantCulture), mode, label))[..16];
    }

    /// <summary>The id of the record of a delivery of results: the work item of the system, the
    /// hash of the file and the label of the delivery. The same delivery twice is the same
    /// record, so a second arrival resumes and never starts a twin. The same file under another
    /// label is another delivery: its record says that the file was on the card already, or
    /// tries again what an earlier delivery was refused for.</summary>
    public static string ComputeResultsRunId(long workItemId, string sha256, string label)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sha256);
        ArgumentException.ThrowIfNullOrWhiteSpace(label);
        return "run-" + Hex("results|" + Fingerprint(workItemId.ToString(CultureInfo.InvariantCulture), sha256, label))[..16];
    }

    /// <summary>
    /// What the run records of one system are at one moment: the work item, how many records,
    /// and for each one its id, its state and the moment it was last written. A preview gives
    /// it, a delete carries it, and the hub deletes only when the records still give it. So a
    /// run that was added since the preview, or a record that changed, stops the delete. The
    /// order of the records does not matter, and a moment is the same moment in any offset.
    /// </summary>
    public static string ComputeDeletionFingerprint(
        long workItemId, IEnumerable<(string Id, string State, DateTimeOffset UpdatedAt)> records)
    {
        ArgumentNullException.ThrowIfNull(records);
        var sorted = records.OrderBy(record => record.Id, StringComparer.Ordinal).ToArray();
        if (sorted.Select(record => record.Id).Distinct(StringComparer.Ordinal).Count() != sorted.Length)
        {
            throw new ArgumentException("A record is named twice. The store holds each record once.", nameof(records));
        }

        var parts = new List<string>
        {
            "deletion",
            workItemId.ToString(CultureInfo.InvariantCulture),
            sorted.Length.ToString(CultureInfo.InvariantCulture),
        };
        foreach (var (id, state, updatedAt) in sorted)
        {
            parts.Add(id);
            parts.Add(state);
            parts.Add(updatedAt.UtcTicks.ToString(CultureInfo.InvariantCulture));
        }

        return DeletionFingerprintPrefix + Fingerprint([.. parts])[..16];
    }

    private const string DeletionFingerprintPrefix = "del-";

    /// <summary>True for del- and 16 lower case hexadecimal characters, and for nothing else.</summary>
    public static bool IsDeletionFingerprint(string? text) =>
        text is { Length: 20 }
        && text.StartsWith(DeletionFingerprintPrefix, StringComparison.Ordinal)
        && text.Skip(DeletionFingerprintPrefix.Length).All(sign => sign is (>= '0' and <= '9') or (>= 'a' and <= 'f'));

    /// <summary>
    /// Hash of exactly what the reviewer saw: artifact, phase, context hash, prompt version,
    /// standards snapshot id and input hash. A change after approval gives a different hash.
    /// </summary>
    public static string ComputeApprovalHash(
        string artifact, int phase, string contextHash, string promptVersion,
        string standardsSnapshotId, string inputHash)
    {
        return Fingerprint(
            artifact,
            phase.ToString(CultureInfo.InvariantCulture),
            contextHash,
            promptVersion,
            standardsSnapshotId,
            inputHash);
    }

    /// <summary>Joins the parts with a length prefix, so ("ab","c") and ("a","bc") never collide.</summary>
    public static string Fingerprint(params string[] parts)
    {
        ArgumentNullException.ThrowIfNull(parts);
        var builder = new StringBuilder();
        foreach (var part in parts)
        {
            ArgumentNullException.ThrowIfNull(part);
            builder.Append(part.Length.ToString(CultureInfo.InvariantCulture)).Append(':').Append(part).Append('\n');
        }
        return Hex(builder.ToString());
    }

    private static string Hex(string text) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant();
}

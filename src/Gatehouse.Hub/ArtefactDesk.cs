using System.Security.Cryptography;

namespace Gatehouse.Hub;

/// <summary>
/// The files a person attached to the card of a system, collected at an assessment (essential
/// outcome 4D; 11 Nov 2026; docs/evidence-and-measures-design.md, section 4.1). For each file
/// of the card at the revision that is assessed, the hub reads the bytes, works out their
/// SHA-256, keeps a copy in the evidence store under that hash, and says who attached the file
/// and when. Nothing in a file is run or read as text here: a file is bytes from outside.
///
/// A file the hub cannot hold a copy of is still named, with the reason: one without an address,
/// one larger than the limit for a file, one that would take the files of the card past the
/// limit for a card. Nothing is silent. A file that fits is collected even when one before it
/// did not, in the order of the names, so the same card gives the same list every time.
///
/// A download that fails is an error and not a file that is "not collected": the message is
/// tried again, and no record ever says that a file was looked at when it was not.
/// </summary>
public sealed class ArtefactDesk(IWorkItemGate gate, IEvidenceStore evidence)
{
    /// <summary>The largest file the hub keeps a copy of. Azure DevOps takes up to 60 MB.</summary>
    public const long FileBytesAtMost = 10 * 1024 * 1024;

    /// <summary>The most the hub keeps of the files of one card at one assessment.</summary>
    public const long CardBytesAtMost = 50 * 1024 * 1024;

    public const string NoAddress = "The card gives no address the hub can read this file from.";

    public static string TooLarge(long limit) =>
        $"The file is larger than the limit for one file ({limit} bytes).";

    public static string PastTheCard(long limit) =>
        $"With this file the files of the card would be larger than the limit for one card ({limit} bytes).";

    /// <summary>Where the copy of a file with this hash is kept in the evidence store.</summary>
    public static string BlobName(string sha256) => $"artefacts/{sha256}";

    public Task<IReadOnlyList<ArtefactDoc>> CollectAsync(long workItemId, int revision, CancellationToken cancellationToken) =>
        CollectAsync(workItemId, revision, FileBytesAtMost, CardBytesAtMost, cancellationToken);

    public async Task<IReadOnlyList<ArtefactDoc>> CollectAsync(
        long workItemId, int revision, long fileBytesAtMost, long cardBytesAtMost, CancellationToken cancellationToken)
    {
        var files = await gate.AttachmentsOfAsync(workItemId, revision, cancellationToken);
        var artefacts = new List<ArtefactDoc>(files.Count);
        long kept = 0;
        foreach (var file in files)
        {
            if (file.Id.Length == 0)
            {
                artefacts.Add(Named(file, NoAddress));
                continue;
            }

            if (file.Size > fileBytesAtMost)
            {
                artefacts.Add(Named(file, TooLarge(fileBytesAtMost)));
                continue;
            }

            if (kept + (file.Size ?? 0) > cardBytesAtMost)
            {
                artefacts.Add(Named(file, PastTheCard(cardBytesAtMost)));
                continue;
            }

            // The size the card gives is a claim. The limit is held on the bytes that are read.
            var bytes = await gate.DownloadAttachmentAsync(file.Id, fileBytesAtMost, cancellationToken);
            if (bytes is null)
            {
                artefacts.Add(Named(file, TooLarge(fileBytesAtMost)));
                continue;
            }

            if (kept + bytes.LongLength > cardBytesAtMost)
            {
                artefacts.Add(Named(file, PastTheCard(cardBytesAtMost)));
                continue;
            }

            var sha256 = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
            var copy = await evidence.SaveBytesAsync(BlobName(sha256), bytes, cancellationToken);
            kept += bytes.LongLength;
            artefacts.Add(Named(file, null) with { size = bytes.LongLength, sha256 = sha256, copy = copy });
        }

        return artefacts;
    }

    private static ArtefactDoc Named(CardAttachment file, string? notCollected) => new(
        file.Id,
        file.Name,
        file.Size,
        null,
        null,
        file.AttachedBy,
        file.AttachedBy is null && file.AttachedByKind.Length == 0 ? null : file.AttachedByKind,
        file.AttachedOn,
        file.AttachedAtRevision,
        file.Comment.Length == 0 ? null : file.Comment,
        notCollected);
}

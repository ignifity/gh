using Azure;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;

namespace Gatehouse.Hub;

/// <summary>The evidence copies the approval will point at. Live implementation is Blob.</summary>
public interface IEvidenceStore
{
    /// <summary>Saves one JSON evidence file under its name and returns where it lives (the blob
    /// URI in production, so a record names the account as well as the file). Never overwrites.</summary>
    Task<string> SaveAsync(string blobName, string json, CancellationToken cancellationToken);

    /// <summary>Saves the bytes of one file under its name, by the same rule: created once, and
    /// the same bytes under the same name count as saved. Returns where the copy lives.</summary>
    Task<string> SaveBytesAsync(string blobName, byte[] content, CancellationToken cancellationToken);

    /// <summary>The bytes of a file the store holds under this name. The hub reads its own copy
    /// of a results file this way (essential outcome 6): what is evaluated is what is kept.</summary>
    Task<byte[]> ReadBytesAsync(string blobName, CancellationToken cancellationToken);
}

/// <summary>
/// Write once evidence. The container carries a time based retention policy
/// (infra/14-evidence.bicep), so Azure refuses any overwrite or delete; this class makes the hub
/// agree with that rule instead of tripping over it. A save creates the blob only if the name is
/// free. If the name is taken, the bytes stored there are compared with the bytes being saved:
/// the same bytes are a retry of the run's tail (the name carries the content hash, so this is
/// the normal case) and count as saved; different bytes under the same name stop the run,
/// because evidence that does not match its own name is never accepted or replaced silently.
/// Until 6 Nov 2026 the hub wrote with overwrite on, which a retention policy would have turned
/// into a run that fails on every retry. The storage calls are functions, so the rule is tested
/// without Azure.
/// </summary>
public sealed class WriteOnceEvidenceStore(
    Func<string, BinaryData, CancellationToken, Task<bool>> tryCreate,
    Func<string, CancellationToken, Task<BinaryData>> read,
    Func<string, string> locate) : IEvidenceStore
{
    public Task<string> SaveAsync(string blobName, string json, CancellationToken cancellationToken) =>
        SaveAsync(blobName, BinaryData.FromString(json), cancellationToken);

    public Task<string> SaveBytesAsync(string blobName, byte[] content, CancellationToken cancellationToken) =>
        SaveAsync(blobName, BinaryData.FromBytes(content), cancellationToken);

    public async Task<byte[]> ReadBytesAsync(string blobName, CancellationToken cancellationToken) =>
        (await read(blobName, cancellationToken)).ToArray();

    private async Task<string> SaveAsync(string blobName, BinaryData content, CancellationToken cancellationToken)
    {
        if (!await tryCreate(blobName, content, cancellationToken))
        {
            var stored = await read(blobName, cancellationToken);
            if (!stored.ToMemory().Span.SequenceEqual(content.ToMemory().Span))
            {
                throw new InvalidOperationException(
                    $"Evidence {blobName} already exists with different content. Evidence is write once, " +
                    "so the run stops instead of replacing it; compare the stored copy with this run before anything else.");
            }
        }

        return locate(blobName);
    }
}

/// <summary>The live wiring: the evidence container in the evidence account.</summary>
public static class BlobEvidenceStore
{
    public const string ContainerName = "evidence";

    public static WriteOnceEvidenceStore Create(BlobServiceClient service)
    {
        var container = service.GetBlobContainerClient(ContainerName);
        return new WriteOnceEvidenceStore(
            async (name, content, token) =>
            {
                try
                {
                    // If-None-Match: * makes the upload a create: it fails rather than overwrite.
                    await container.GetBlobClient(name).UploadAsync(
                        content,
                        new BlobUploadOptions { Conditions = new BlobRequestConditions { IfNoneMatch = ETag.All } },
                        token);
                    return true;
                }
                catch (RequestFailedException exception) when (exception.Status == 409)
                {
                    return false; // the name is taken: BlobAlreadyExists, or immutable under the policy
                }
                catch (RequestFailedException exception) when (exception.Status == 404)
                {
                    // The container is infrastructure with its retention policy, so the hub never
                    // creates it: a container made here would have no protection at all.
                    throw new InvalidOperationException(
                        $"The evidence container is missing at {container.Uri}. It is created with its " +
                        "retention policy by infra/14-evidence.bicep, never by the hub.",
                        exception);
                }
            },
            async (name, token) => (await container.GetBlobClient(name).DownloadContentAsync(token)).Value.Content,
            name => container.GetBlobClient(name).Uri.ToString());
    }
}

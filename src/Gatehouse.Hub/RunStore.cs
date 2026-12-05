using System.Net;
using Gatehouse.Core;
using Microsoft.Azure.Cosmos;

namespace Gatehouse.Hub;

public enum CreateOutcome { Created, AlreadyExists }

public enum MoveOutcome { Moved, InvalidMove, Conflict, NotFound }

public enum UpdateOutcome { Updated, NoChange, NotFound }

/// <summary>What became of a delete. Changed means the record is there and is no longer what
/// the caller read: it was not deleted.</summary>
public enum DeleteOutcome { Deleted, NotFound, Changed }

/// <summary>The run records. Create is idempotent; every move and update is an ETag protected replace.</summary>
public interface IRunStore
{
    Task<CreateOutcome> TryCreateAsync(RunRecord record, CancellationToken cancellationToken);

    Task<RunRecord?> GetAsync(string runId, long workItemId, CancellationToken cancellationToken);

    Task<MoveOutcome> TryMoveAsync(string runId, long workItemId, RunState to, CancellationToken cancellationToken);

    /// <summary>
    /// Read, change, replace with IfMatch. The change function returns null to say "nothing
    /// to do" (for example, the finding is already there), which is how a redelivery stays
    /// idempotent. A concurrent replace re reads and re applies, so the change must be a
    /// pure function of the record it is given.
    /// </summary>
    Task<UpdateOutcome> TryUpdateAsync(
        string runId, long workItemId, Func<RunRecord, RunRecord?> change, CancellationToken cancellationToken);

    /// <summary>
    /// The runs of one card, without their findings, scope decisions and usage: what the hub
    /// needs to find the run a decision is about. One query inside the card's partition.
    /// </summary>
    Task<IReadOnlyList<RunRecord>> RunsOfAsync(long workItemId, CancellationToken cancellationToken);

    /// <summary>
    /// Deletes one run record, and only while it is still what the caller read: the state and
    /// the moment of its last write that the list gave. A record that changed since is left
    /// where it is and comes back as Changed; one that is not there comes back as NotFound.
    /// Only the deletion desk calls this, for a list a person asked to delete (essential
    /// outcome 3A; docs/data-control-design.md, section 7).
    /// </summary>
    Task<DeleteOutcome> TryDeleteAsync(
        string runId, long workItemId, string state, DateTimeOffset updatedAt, CancellationToken cancellationToken);
}

/// <summary>
/// Cosmos implementation. TryCreate uses create with "if not exists": the run id is the
/// document id, so a redelivered event conflicts instead of doubling. TryMove reads the
/// document with its ETag, asks the Core state machine whether the move is allowed, and
/// replaces with IfMatch; a concurrent writer turns the replace into a PreconditionFailed,
/// which comes back as Conflict for the caller to re read and decide.
/// </summary>
public sealed class CosmosRunStore(Container container) : IRunStore
{
    /// <summary>The fields a decision needs, and none of the large ones. The files of the card
    /// are among them (11 Nov 2026): an approval is bound to them, so the card is held against
    /// the files the run collected. The partition key is in the request options, so the query
    /// stays inside one card's partition (Microsoft Learn, query performance tips: on Linux the
    /// partition key always goes in the options).</summary>
    public const string RunsOfQuery =
        "SELECT c.id, c.workItemId, c.revision, c.phase, c.promptVersion, c.state, c.eventId, c.requestedBy, " +
        "c.createdAt, c.updatedAt, c.model, c.snapshotId, c.evidenceBlob, c.evaluation, c.binding, c.decision, c.artefacts " +
        "FROM c WHERE c.workItemId = @workItemId";

    public async Task<IReadOnlyList<RunRecord>> RunsOfAsync(long workItemId, CancellationToken cancellationToken)
    {
        var found = new List<RunRecord>();
        using var iterator = container.GetItemQueryIterator<RunRecord>(
            new QueryDefinition(RunsOfQuery).WithParameter("@workItemId", workItemId),
            requestOptions: new QueryRequestOptions { PartitionKey = new PartitionKey(workItemId) });
        while (iterator.HasMoreResults)
        {
            found.AddRange(await iterator.ReadNextAsync(cancellationToken));
        }

        return found;
    }

    /// <summary>A point read gives the record and its ETag. The record is held against what the
    /// caller read, and the delete carries the ETag, so a write that lands between the read and
    /// the delete turns it into a PreconditionFailed: the record stays, and the caller is told.</summary>
    public async Task<DeleteOutcome> TryDeleteAsync(
        string runId, long workItemId, string state, DateTimeOffset updatedAt, CancellationToken cancellationToken)
    {
        ItemResponse<RunRecord> current;
        try
        {
            current = await container.ReadItemAsync<RunRecord>(
                runId, new PartitionKey(workItemId), cancellationToken: cancellationToken);
        }
        catch (CosmosException exception) when (exception.StatusCode == HttpStatusCode.NotFound)
        {
            return DeleteOutcome.NotFound;
        }

        if (current.Resource.state != state || current.Resource.updatedAt != updatedAt)
        {
            return DeleteOutcome.Changed;
        }

        try
        {
            await container.DeleteItemAsync<RunRecord>(
                runId,
                new PartitionKey(workItemId),
                new ItemRequestOptions { IfMatchEtag = current.ETag, EnableContentResponseOnWrite = false },
                cancellationToken);
            return DeleteOutcome.Deleted;
        }
        catch (CosmosException exception) when (exception.StatusCode == HttpStatusCode.PreconditionFailed)
        {
            return DeleteOutcome.Changed;
        }
        catch (CosmosException exception) when (exception.StatusCode == HttpStatusCode.NotFound)
        {
            return DeleteOutcome.NotFound;
        }
    }

    public async Task<CreateOutcome> TryCreateAsync(RunRecord record, CancellationToken cancellationToken)
    {
        try
        {
            await container.CreateItemAsync(
                record,
                new PartitionKey(record.workItemId),
                new ItemRequestOptions { EnableContentResponseOnWrite = false },
                cancellationToken);
            return CreateOutcome.Created;
        }
        catch (CosmosException exception) when (exception.StatusCode == HttpStatusCode.Conflict)
        {
            return CreateOutcome.AlreadyExists;
        }
    }

    public async Task<RunRecord?> GetAsync(string runId, long workItemId, CancellationToken cancellationToken)
    {
        try
        {
            var response = await container.ReadItemAsync<RunRecord>(
                runId, new PartitionKey(workItemId), cancellationToken: cancellationToken);
            return response.Resource;
        }
        catch (CosmosException exception) when (exception.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }
    }

    public async Task<UpdateOutcome> TryUpdateAsync(
        string runId, long workItemId, Func<RunRecord, RunRecord?> change, CancellationToken cancellationToken)
    {
        // Bounded, because only this worker writes a run (sessions give one run per work
        // item); a conflict here is our own write landing, not a fight with someone else.
        for (var attempt = 0; attempt < 5; attempt++)
        {
            ItemResponse<RunRecord> current;
            try
            {
                current = await container.ReadItemAsync<RunRecord>(
                    runId, new PartitionKey(workItemId), cancellationToken: cancellationToken);
            }
            catch (CosmosException exception) when (exception.StatusCode == HttpStatusCode.NotFound)
            {
                return UpdateOutcome.NotFound;
            }

            var changed = change(current.Resource);
            if (changed is null)
            {
                return UpdateOutcome.NoChange;
            }

            try
            {
                await container.ReplaceItemAsync(
                    changed with { updatedAt = DateTimeOffset.UtcNow },
                    runId,
                    new PartitionKey(workItemId),
                    new ItemRequestOptions { IfMatchEtag = current.ETag, EnableContentResponseOnWrite = false },
                    cancellationToken);
                return UpdateOutcome.Updated;
            }
            catch (CosmosException exception) when (exception.StatusCode == HttpStatusCode.PreconditionFailed)
            {
                // Re read and re apply.
            }
        }

        throw new InvalidOperationException(
            $"Run {runId} could not be updated after five ETag conflicts; something else is writing it.");
    }

    public async Task<MoveOutcome> TryMoveAsync(string runId, long workItemId, RunState to, CancellationToken cancellationToken)
    {
        ItemResponse<RunRecord> current;
        try
        {
            current = await container.ReadItemAsync<RunRecord>(
                runId, new PartitionKey(workItemId), cancellationToken: cancellationToken);
        }
        catch (CosmosException exception) when (exception.StatusCode == HttpStatusCode.NotFound)
        {
            return MoveOutcome.NotFound;
        }

        if (!Enum.TryParse<RunState>(current.Resource.state, out var from) || !RunStateMachine.CanMove(from, to))
        {
            return MoveOutcome.InvalidMove;
        }

        var moved = current.Resource with { state = to.ToString(), updatedAt = DateTimeOffset.UtcNow };
        try
        {
            await container.ReplaceItemAsync(
                moved,
                runId,
                new PartitionKey(workItemId),
                new ItemRequestOptions { IfMatchEtag = current.ETag, EnableContentResponseOnWrite = false },
                cancellationToken);
            return MoveOutcome.Moved;
        }
        catch (CosmosException exception) when (exception.StatusCode == HttpStatusCode.PreconditionFailed)
        {
            return MoveOutcome.Conflict;
        }
    }
}

using Gatehouse.Core;

namespace Gatehouse.Hub;

/// <summary>
/// The deletion of the run records of one system (essential outcome 3A: the organization
/// manages the deletion of information without the vendor; 11 Nov 2026;
/// docs/data-control-design.md, section 7).
///
/// The hub is the only writer, so the hub deletes: no person holds a role that can remove a
/// record. A request is a preview or a delete. A preview lists the run records of the system
/// and gives the list a fingerprint: the ids, the states and the moment each record was last
/// written. A delete carries the fingerprint of the preview a person read, and is made only
/// when the records still give it. Each record is then deleted only while it is still what the
/// list read (the store holds it to its state, its last write and its ETag), so a record that
/// changes under the deletion stops it and stays.
///
/// The order of the writes is the audit. The record of the deletion is written with the list
/// before anything goes. The timeline of the system says that the deletion begins before the
/// first record goes, and that it ended after the last. A write that fails throws: the
/// message is retried, and the deletion resumes from the list in its record. It never reads
/// the store for a new list, so a deletion that was cut takes no record the preview did not
/// name.
///
/// The request is about the work item of the system, so it waits in the queue session of that
/// work item: an assessment that is at work ends first. A record found in Preparing or
/// Drafting therefore belongs to a run that was cut for good, and it is deleted like the
/// others.
///
/// What it does not touch: the evidence files (written once; the record lists where they are),
/// the timeline (the hub can only add to it), the card and its Finding work items (the
/// organization's own board), and the records of the checks of the register. The record of a
/// deletion lives under work item id 0, like the record of a check, and holds no content.
/// </summary>
public sealed class DeletionDesk(IRunStore runs, HubOptions options, HubAudit audit)
{
    /// <summary>What the record of a deletion holds where a run holds its prompt version. A
    /// deletion asks no model.</summary>
    public const string Kind = "deletion";

    /// <summary>The work item id of the record of a deletion. It is not one of the records of
    /// the system, so it is not in the partition that is emptied.</summary>
    public const long Register = 0;

    public async Task<HubResult> HandleAsync(GatehouseEvent asked, CancellationToken cancellationToken)
    {
        var request = asked.Deletion!;
        var system = asked.WorkItemId;
        if (system <= Register)
        {
            return new HubResult(HubOutcome.Refused, "A deletion names one system: a work item id above 0.");
        }

        var runId = RunIdentity.ComputeDeletionRunId(system, request.Mode, request.Label);
        var now = DateTimeOffset.UtcNow;
        var record = new RunRecord(
            runId, Register, 0, 0, Kind, RunState.Preparing.ToString(), asked.Id,
            asked.RequestedById is null && asked.RequestedByName is null ? null : new RequestedByDoc(asked.RequestedById, asked.RequestedByName),
            now, now,
            hubCommit: options.Commit,
            deletion: new DeletionDoc(system, request.Mode, request.Label, null, request.Expect, [], []));
        await runs.TryCreateAsync(record, cancellationToken);

        var current = await runs.GetAsync(runId, Register, cancellationToken) ?? record;
        if (current.deletion is null)
        {
            return new HubResult(HubOutcome.Refused, $"Record {runId} exists and is not the record of a deletion.");
        }

        if (current.state == RunState.Checked.ToString() || current.state == RunState.Failed.ToString())
        {
            await audit.RecordsDeletionReplayIgnoredAsync(current, asked.Id, cancellationToken);
            return new HubResult(HubOutcome.Acknowledged, $"The deletion {runId} is {current.state}; the replayed event adds nothing.", runId);
        }

        // The list is read once and saved before anything else happens. A second delivery
        // finds it in the record and goes on from there.
        if (current.deletion.fingerprint is null)
        {
            current = await ListAsync(current, cancellationToken);
        }

        if (current.state == RunState.Preparing.ToString())
        {
            await runs.TryMoveAsync(runId, Register, RunState.Drafting, cancellationToken);
        }

        var doc = current.deletion!;
        if (doc.stopped is not null)
        {
            // Stopped by a delivery that was cut before it could say so.
            return await EndStoppedAsync(current, cancellationToken);
        }

        if (doc.mode != DeletionModes.Delete)
        {
            await audit.RecordsDeletionPreviewedAsync(current, cancellationToken);
            await runs.TryMoveAsync(runId, Register, RunState.Checked, cancellationToken);
            return new HubResult(
                HubOutcome.Checked,
                $"Preview {runId} of a deletion of the run records of work item {system}: {doc.records.Count} record(s), " +
                $"fingerprint {doc.fingerprint}. Nothing was deleted.",
                runId);
        }

        if (!string.Equals(doc.expected, doc.fingerprint, StringComparison.Ordinal))
        {
            return await StopAsync(
                current,
                $"The run records of work item {system} give the fingerprint {doc.fingerprint} now, and the request expects {doc.expected}. " +
                "A run was added or a record changed since that preview, or the fingerprint is of another system. " +
                "Nothing was deleted. Ask for a new preview.",
                cancellationToken);
        }

        // The timeline says that the deletion begins before the first record goes. The write
        // throws when it fails, so no record is deleted without it.
        await audit.RecordsDeletionStartedAsync(current, cancellationToken);
        foreach (var one in doc.records.Where(one => !one.deleted))
        {
            var outcome = await runs.TryDeleteAsync(one.id, system, one.state, one.updatedAt, cancellationToken);
            if (outcome == DeleteOutcome.Changed)
            {
                var asItIs = await runs.GetAsync(runId, Register, cancellationToken) ?? current;
                var gone = asItIs.deletion?.records.Count(other => other.deleted) ?? 0;
                return await StopAsync(
                    asItIs,
                    $"Run record {one.id} of work item {system} changed while the deletion ran, so it was left where it is and the deletion stopped. " +
                    $"{gone} of {doc.records.Count} record(s) were deleted before that. Ask for a new preview.",
                    cancellationToken);
            }

            // Deleted, or not there. A record of the list that is not there was deleted by a
            // delivery that was cut before it could say so: it is gone either way.
            await MarkAsync(runId, one.id, cancellationToken);
        }

        var finished = await runs.GetAsync(runId, Register, cancellationToken) ?? current;
        await audit.RecordsDeletedAsync(finished, cancellationToken);
        await runs.TryMoveAsync(runId, Register, RunState.Checked, cancellationToken);
        return new HubResult(
            HubOutcome.Deleted,
            $"Deletion {runId}: {doc.records.Count} record(s) of work item {system} deleted (fingerprint {doc.fingerprint}). " +
            $"{doc.kept.Count} evidence file(s) stay under the write once rule of the evidence store.",
            runId);
    }

    /// <summary>Reads the run records of the system, once, and saves what it found in the
    /// record of the deletion: the fingerprint, one line for each record in the order they
    /// were made, and where the evidence files are that stay. Nothing of their content.</summary>
    private async Task<RunRecord> ListAsync(RunRecord current, CancellationToken cancellationToken)
    {
        var system = current.deletion!.workItemId;
        var found = await runs.RunsOfAsync(system, cancellationToken);
        var fingerprint = RunIdentity.ComputeDeletionFingerprint(system, found.Select(run => (run.id, run.state, run.updatedAt)));
        DeletedRecordDoc[] listed =
        [
            .. found
                .OrderBy(run => run.createdAt)
                .ThenBy(run => run.id, StringComparer.Ordinal)
                .Select(run => new DeletedRecordDoc(run.id, run.state, run.createdAt, run.updatedAt, run.evaluation?.label, run.decision?.kind)),
        ];
        string[] kept =
        [
            .. found
                .SelectMany(run => (run.artefacts ?? []).Select(file => file.copy).Append(run.evidenceBlob))
                .Where(location => !string.IsNullOrEmpty(location))
                .Select(location => location!)
                .Distinct(StringComparer.Ordinal)
                .OrderBy(location => location, StringComparer.Ordinal),
        ];

        await runs.TryUpdateAsync(
            current.id, Register,
            record => record.deletion is { fingerprint: null } doc
                ? record with { deletion = doc with { fingerprint = fingerprint, records = listed, kept = kept } }
                : null,
            cancellationToken);
        return await runs.GetAsync(current.id, Register, cancellationToken)
            ?? throw new InvalidOperationException($"The record {current.id} of the deletion cannot be read back.");
    }

    private Task<UpdateOutcome> MarkAsync(string runId, string deletedId, CancellationToken cancellationToken) =>
        runs.TryUpdateAsync(
            runId, Register,
            record => record.deletion is { } doc && doc.records.Any(one => one.id == deletedId && !one.deleted)
                ? record with
                {
                    deletion = doc with { records = [.. doc.records.Select(one => one.id == deletedId ? one with { deleted = true } : one)] },
                }
                : null,
            cancellationToken);

    private async Task<HubResult> StopAsync(RunRecord current, string why, CancellationToken cancellationToken)
    {
        await runs.TryUpdateAsync(
            current.id, Register,
            record => record.deletion is { stopped: null } doc ? record with { deletion = doc with { stopped = why } } : null,
            cancellationToken);
        var stopped = await runs.GetAsync(current.id, Register, cancellationToken)
            ?? current with { deletion = current.deletion! with { stopped = why } };
        return await EndStoppedAsync(stopped, cancellationToken);
    }

    /// <summary>The timeline says why first, then the record ends as Failed: a stop that the
    /// timeline cannot record is retried, and the record still says that it stopped.</summary>
    private async Task<HubResult> EndStoppedAsync(RunRecord stopped, CancellationToken cancellationToken)
    {
        await audit.RecordsDeletionStoppedAsync(stopped, cancellationToken);
        await runs.TryMoveAsync(stopped.id, Register, RunState.Failed, cancellationToken);
        return new HubResult(HubOutcome.Blocked, $"Deletion {stopped.id} stopped: {stopped.deletion!.stopped}", stopped.id);
    }
}

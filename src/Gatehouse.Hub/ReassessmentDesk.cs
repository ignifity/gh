using System.Globalization;
using System.Net;
using Gatehouse.Core;
using Gatehouse.Standards;

namespace Gatehouse.Hub;

/// <summary>
/// What an assessment of a system reads differently between two snapshots. It reads the chunks
/// of a snapshot for a set of instruments once and keeps them, so a check of many systems with
/// the same instruments asks the standards database twice, not twice for each system. Made for
/// one check and thrown away with it.
/// </summary>
public sealed class StandardsWatch(AssessmentStoreFactory stores)
{
    private readonly Dictionary<string, IReadOnlyList<RequirementChunk>> _read = new(StringComparer.Ordinal);

    public async Task<StandardsChange> ChangeAsync(
        IReadOnlyList<string> instruments, string fromSnapshot, string toSnapshot, CancellationToken cancellationToken) =>
        StandardsChange.Between(
            AssessmentPlan.Build(await ChunksAsync(fromSnapshot, instruments, cancellationToken)),
            AssessmentPlan.Build(await ChunksAsync(toSnapshot, instruments, cancellationToken)));

    /// <summary>The published chunks of a snapshot for these instruments. A snapshot the
    /// standards database does not hold throws SnapshotNotFoundException, as for a run.</summary>
    public async Task<IReadOnlyList<RequirementChunk>> ChunksAsync(
        string snapshotId, IReadOnlyList<string> instruments, CancellationToken cancellationToken)
    {
        var key = snapshotId + "\n" + string.Join("\n", instruments);
        if (_read.TryGetValue(key, out var known))
        {
            return known;
        }

        var store = await stores(cancellationToken);
        try
        {
            known = await store.PublishedChunksAsync(snapshotId, instruments, cancellationToken);
        }
        finally
        {
            if (store is IAsyncDisposable disposable)
            {
                await disposable.DisposeAsync();
            }
        }

        _read[key] = known;
        return known;
    }

    private readonly Dictionary<string, IReadOnlyList<string>> _instruments = new(StringComparer.Ordinal);

    /// <summary>The names of the instruments a snapshot holds: what a card may name in its
    /// frameworks field. Asked once for a snapshot.</summary>
    public async Task<IReadOnlyList<string>> InstrumentsAsync(string snapshotId, CancellationToken cancellationToken)
    {
        if (_instruments.TryGetValue(snapshotId, out var known))
        {
            return known;
        }

        var store = await stores(cancellationToken);
        try
        {
            known = await store.InstrumentsAsync(snapshotId, cancellationToken);
        }
        finally
        {
            if (store is IAsyncDisposable disposable)
            {
                await disposable.DisposeAsync();
            }
        }

        _instruments[snapshotId] = known;
        return known;
    }
}

/// <summary>
/// A check of the register against one snapshot of the standards (essential outcome 1: flag
/// systems for reassessment when requirements change; 10 Nov 2026).
///
/// The hub asks the board which AISystem cards there are, so no system is left out because
/// nobody listed it. Each card in Approved is held against the approval the hub has on record
/// for it: the newest assessment of the card, approved. Then, in this order: the registration
/// must still give the hash that approval was bound to; and what an assessment of the system
/// reads in the snapshot of the check must be what it read in the snapshot it was approved
/// against (StandardsChange: the judged clauses, their detail, their definitions and the scope
/// clauses of the system's own instruments). A system is named as affected with each line that
/// differs. A change where no assessment of it reads does not touch it.
///
/// Mode preview writes nothing on a card: the record of the check is the whole result, so the
/// effect of a new snapshot can be read before it is pinned. Mode flag is refused unless the
/// snapshot is the one the hub assesses against, because a flag must point at the standards a
/// new assessment will use. It then sends each system that is affected, whose registration,
/// files or measures changed, whose attestation ended, or that sits in Approved with no approval on record back to New, with a comment
/// that names what changed, in one write and only when the card is still as the check read
/// it. The approval stays on record; it no longer covers the system. A person starts the new
/// assessment: the hub never does, and never moves a card forward.
///
/// The record of the check is a run record under work item id 0, because it is about no single
/// work item. Each system is saved as it is checked, so a second delivery resumes.
/// </summary>
public sealed class ReassessmentDesk(
    IRunStore runs, IWorkItemGate gate, AssessmentStoreFactory stores, HubOptions options, HubAudit audit,
    MeasureCatalog? measureCatalog = null)
{
    /// <summary>What the record of a check holds where a run holds its prompt version. A check
    /// asks no model.</summary>
    public const string Kind = "reassessment";

    /// <summary>The work item id of the record of a check: it is about the whole register.</summary>
    public const long Register = 0;

    /// <summary>How many lines of a change the record keeps for one instrument. The counts are exact.</summary>
    public const int ItemsKept = 20;

    /// <summary>How the reason begins when the card names an instrument that the snapshot of the
    /// check does not hold and the snapshot of the approval held: the organization retired the
    /// instrument, or replaced it. The comment on a card that is sent back shows such a reason
    /// beside the list of what changed, and says what the owner does with the card.</summary>
    public const string TakenOut = "The card names ";

    private const int WhyLimit = 400;

    public async Task<HubResult> CheckAsync(GatehouseEvent asked, CancellationToken cancellationToken)
    {
        var request = asked.Reassessment!;
        var runId = RunIdentity.ComputeReassessmentRunId(request.SnapshotId, request.Mode, request.Label);
        var now = DateTimeOffset.UtcNow;
        var record = new RunRecord(
            runId, Register, 0, 0, Kind, RunState.Preparing.ToString(), asked.Id,
            asked.RequestedById is null && asked.RequestedByName is null ? null : new RequestedByDoc(asked.RequestedById, asked.RequestedByName),
            now, now,
            snapshotId: request.SnapshotId,
            reassessment: new ReassessmentDoc(request.Mode, request.Label, options.AssessmentSnapshotId, [], watch: WatchDoc.Of(request.Watch)),
            hubCommit: options.Commit);
        if (await runs.TryCreateAsync(record, cancellationToken) == CreateOutcome.Created)
        {
            await audit.RegisterCheckStartedAsync(record, asked.Type, cancellationToken);
        }

        var current = await runs.GetAsync(runId, Register, cancellationToken) ?? record;
        if (current.state == RunState.Checked.ToString() || current.state == RunState.Failed.ToString())
        {
            await audit.ReplayIgnoredAsync(current, asked.Id, cancellationToken);
            return new HubResult(HubOutcome.Acknowledged, $"The check {runId} is {current.state}; the replayed event adds nothing.", runId);
        }

        if (current.state == RunState.Preparing.ToString())
        {
            await runs.TryMoveAsync(runId, Register, RunState.Drafting, cancellationToken);
            await audit.RunStateChangedAsync(
                current, RunState.Preparing, RunState.Drafting,
                $"the check of the register against {request.SnapshotId} began ({request.Mode}).", cancellationToken);
        }

        var flagging = request.Mode == ReassessmentModes.Flag;
        if (flagging && request.SnapshotId != options.AssessmentSnapshotId)
        {
            return await StopAsync(
                current,
                $"The check asks to flag systems against {request.SnapshotId}, and the hub assesses against {options.AssessmentSnapshotId}. " +
                "A system is flagged only against the snapshot a new assessment will use. Pin that snapshot first, or ask for a preview.",
                cancellationToken);
        }

        var watch = new StandardsWatch(stores);
        try
        {
            await watch.ChunksAsync(request.SnapshotId, AssessmentScope.Mandatory, cancellationToken);
        }
        catch (SnapshotNotFoundException)
        {
            return await StopAsync(
                current, $"The snapshot {request.SnapshotId} is not in the standards database. Nothing was compared.", cancellationToken);
        }

        var done = (current.reassessment?.systems ?? []).ToDictionary(system => system.workItemId);
        foreach (var id in await gate.ListSystemsAsync(cancellationToken))
        {
            if (!done.TryGetValue(id, out var system))
            {
                // The day of the check is the day its record was made, so a check that is taken
                // up again holds every system against the same day.
                system = await CheckOneAsync(
                    id, request.SnapshotId, watch, DateOnly.FromDateTime(current.createdAt.UtcDateTime), cancellationToken);
                if (system is null)
                {
                    continue;
                }

                await SaveAsync(runId, system, cancellationToken);
            }

            if (flagging && SystemOutcomes.Flagged.Contains(system.outcome) && !system.flagged
                && await FlagAsync(current, system, request.SnapshotId, cancellationToken))
            {
                await SaveAsync(runId, system with { flagged = true }, cancellationToken);
            }
        }

        var finished = await runs.GetAsync(runId, Register, cancellationToken) ?? current;
        await runs.TryMoveAsync(runId, Register, RunState.Checked, cancellationToken);
        await audit.RegisterCheckedAsync(finished, cancellationToken);

        var systems = finished.reassessment?.systems ?? [];
        return new HubResult(
            HubOutcome.Checked,
            $"Check {runId} of the register against {request.SnapshotId} ({request.Mode}): {systems.Count} system(s), " +
            $"{systems.Count(system => SystemOutcomes.Flagged.Contains(system.outcome))} to assess again, {systems.Count(system => system.flagged)} sent back to New.",
            runId);
    }

    /// <summary>What the check finds for one card, or null when the card is not an AISystem.</summary>
    private async Task<SystemCheckDoc?> CheckOneAsync(
        long id, string target, StandardsWatch watch, DateOnly asOf, CancellationToken cancellationToken)
    {
        var card = await gate.GetCardAsync(id, 0, cancellationToken);
        if (card.Registration.WorkItemType != AzureDevOpsWorkItemGate.AiSystemType)
        {
            return null;
        }

        SystemCheckDoc Found(string outcome, string why, RunRecord? approved = null, StandardsChange? change = null) =>
            new(id, card.Registration.Title, card.State, card.Registration.Revision, outcome, Short(why),
                approved?.id, approved?.snapshotId, change is null ? null : Kept(change));

        if (card.State != DecisionDesk.StateApproved)
        {
            return Found(
                SystemOutcomes.NotApproved,
                $"The card is in {(card.State.Length == 0 ? "no state" : card.State)}. There is no approval to hold against the standards.");
        }

        // The approval on record is the hub's own: the newest assessment of the card, approved.
        // The fields on the card are not asked, because a person can edit them.
        var newest = RunOrder.LatestFirst(await runs.RunsOfAsync(id, cancellationToken)).FirstOrDefault();
        if (newest is null)
        {
            return Found(SystemOutcomes.NoApproval, "The card is in Approved and Gatehouse holds no assessment of it.");
        }

        if (newest.state != RunState.Approved.ToString() || newest.decision?.kind != DecisionDoc.Approved || newest.snapshotId is null)
        {
            return Found(
                SystemOutcomes.NoApproval,
                $"The card is in Approved, and its newest assessment, run {newest.id}, is {newest.state}: no approval of it is on record.");
        }

        // An approval that was bound to the files of its card is held against the files of the
        // card as it was just read: at the same revision, so both are of one moment.
        var filesNow = newest.binding?.artefactsSha256 is null
            ? null
            : await gate.AttachmentsOfAsync(id, card.Registration.Revision, cancellationToken);
        if (!ApprovalBinding.Holds(newest, card.Registration, filesNow))
        {
            return filesNow is not null && ApprovalBinding.RegistrationHolds(newest, card.Registration)
                ? Found(
                    SystemOutcomes.FilesChanged,
                    $"The files attached to the card were changed after run {newest.id} was approved: " +
                    $"{ApprovalBinding.FilesDifference(newest.artefacts ?? [], filesNow)}. The approval was bound to the files as they were.",
                    newest)
                : Found(
                    SystemOutcomes.RegistrationChanged,
                    $"The registration was changed after run {newest.id} was approved. The card no longer gives the approval hash that approval was bound to.",
                    newest);
        }

        // The measures of the organization (essential outcomes 6 and 6B): an approval made under
        // the measures as they were does not cover the system under the new ones, where the
        // change touches it. A change of the standards for this system is named first, because
        // the new assessment it leads to holds the measures of today anyway.
        var measuresMoved = await MeasuresMovedAsync(newest, card.Registration, cancellationToken);

        // The word of a person (essential outcome 4D): an attestation that counted when the
        // system was assessed and has reached its last day since no longer stands behind the
        // approval. It is named after the standards and the measures, for the same reason: the
        // new assessment they lead to reads the attestations of the card again anyway.
        var attestationsEnded = await AttestationsEndedAsync(newest, asOf, cancellationToken);
        if (newest.snapshotId == target)
        {
            return measuresMoved is not null
                ? Found(SystemOutcomes.MeasuresChanged, measuresMoved, newest)
                : attestationsEnded is not null
                    ? Found(SystemOutcomes.AttestationEnded, attestationsEnded, newest)
                    : Found(SystemOutcomes.Current, $"Approved against {target}.", newest);
        }

        // The names a card may give are the instruments of the snapshot a new assessment would use.
        var held = await watch.InstrumentsAsync(target, cancellationToken);
        string? takenOut = null;
        if (!AssessmentScope.TryResolve(card.Registration.Frameworks, held, out var instruments, out var problem))
        {
            // A name the snapshot of the check does not hold. When the snapshot of the approval
            // held it, this is no guess: the system was assessed against an instrument that the
            // standards of the check do not have, because the organization retired it or
            // replaced it (essential outcomes 1 and 4A; 13 Nov 2026). The system is affected,
            // and what it was judged against in that instrument counts as retired. A name that
            // neither snapshot holds cannot be compared, as before.
            IReadOnlyList<string> before;
            try
            {
                before = await watch.InstrumentsAsync(newest.snapshotId, cancellationToken);
            }
            catch (SnapshotNotFoundException)
            {
                return Found(SystemOutcomes.CannotCompare, problem!, newest);
            }

            if (!AssessmentScope.TryResolve(card.Registration.Frameworks, before, out instruments, out _))
            {
                return Found(SystemOutcomes.CannotCompare, problem!, newest);
            }

            var missing = instruments.Where(name => !held.Contains(name, StringComparer.Ordinal) && !AssessmentScope.Mandatory.Contains(name)).ToArray();
            takenOut =
                $"{TakenOut}{string.Join(", ", missing)}, which the standards in {target} do not hold. " +
                $"The approval was made against {newest.snapshotId}, which held {(missing.Length == 1 ? "it" : "them")}.";
        }

        StandardsChange change;
        try
        {
            change = await watch.ChangeAsync(instruments, newest.snapshotId, target, cancellationToken);
        }
        catch (SnapshotNotFoundException gone) when (gone.SnapshotId == newest.snapshotId)
        {
            return Found(
                SystemOutcomes.Affected,
                $"Approved against {newest.snapshotId}, which is no longer in the standards database. Every requirement counts as changed.",
                newest);
        }
        catch (InvalidOperationException broken)
        {
            // A snapshot that does not fit together for these instruments. Nothing is flagged on a guess.
            return Found(SystemOutcomes.CannotCompare, $"The two snapshots could not be compared for this system: {broken.Message}", newest);
        }

        // The counts are in the change the record keeps, so the reason stays one that fits.
        if (takenOut is not null)
        {
            return Found(SystemOutcomes.Affected, takenOut, newest, change.IsEmpty ? null : change);
        }

        return change.IsEmpty
            ? (measuresMoved is not null
                ? Found(SystemOutcomes.MeasuresChanged, measuresMoved, newest)
                : attestationsEnded is not null
                    ? Found(SystemOutcomes.AttestationEnded, attestationsEnded, newest)
                    : Found(
                        SystemOutcomes.NotAffected,
                        $"Approved against {newest.snapshotId}. Nothing an assessment of this system reads differs in {target}.",
                        newest))
            : Found(
                SystemOutcomes.Affected,
                $"Approved against {newest.snapshotId}. In {target} an assessment of this system reads {Lines(change)} differently: " +
                $"{change.Count(ChangeKinds.New)} new, {change.Count(ChangeKinds.Changed)} changed, {change.Count(ChangeKinds.Retired)} retired.",
                newest,
                change);
    }

    /// <summary>
    /// What changed in the measures of the organization for this system since its approval, in
    /// words, or null when nothing did. The approved run says which measures it was held against,
    /// each with the fingerprint of its definition and whether it was for the system; the hub
    /// holds the measures of today. A run from before measures were held was held against none,
    /// so every measure that is for the system today is new for it. The list of the runs of a
    /// card holds neither the measures nor the findings, so the whole record is read. A hub that
    /// was given no catalog does not look.
    /// </summary>
    private async Task<string?> MeasuresMovedAsync(RunRecord approved, Registration card, CancellationToken cancellationToken)
    {
        if (measureCatalog is null)
        {
            return null;
        }

        var whole = await runs.GetAsync(approved.id, approved.workItemId, cancellationToken);
        return whole is not null && MeasureDesk.MovedFor(whole, measureCatalog, card.RiskTier) is { } change
            ? $"The measures of the organization changed since run {approved.id} was approved " +
              $"(it was held against {MeasureDesk.HeldAgainst(whole)}, and the measures are now {measureCatalog.Id}). " +
              $"For this system: {change.InWords()}."
            : null;
    }

    /// <summary>
    /// Which attestations of the approved run have ended by the day of the check, in words, or
    /// null when none has: the ones that counted when the system was assessed and whose last
    /// day is before that day. The list of the runs of a card does not hold the attestations,
    /// so the whole record is read.
    /// </summary>
    private async Task<string?> AttestationsEndedAsync(RunRecord approved, DateOnly asOf, CancellationToken cancellationToken)
    {
        var whole = await runs.GetAsync(approved.id, approved.workItemId, cancellationToken);
        return whole is not null && AttestationDesk.EndedBy(whole, asOf) is { Count: > 0 } ended
            ? $"{ended.Count} attestation(s) that counted when run {approved.id} was assessed reached their last day since: " +
              $"{AttestationDesk.InWords(ended)}. The approval rested on the word of a person as it stood."
            : null;
    }

    /// <summary>The finding goes on the timeline first, then the card goes back to New with the
    /// comment, in one write and only when it is still as the check read it. True when the card
    /// is back in New by the hub's hand, by this delivery or by an earlier one that was cut
    /// before the record said so.</summary>
    private async Task<bool> FlagAsync(RunRecord check, SystemCheckDoc system, string target, CancellationToken cancellationToken)
    {
        await audit.ReassessmentNeededAsync(check, system, target, cancellationToken);
        if (await gate.TakeBackAsync(
            system.workItemId, system.revision, DecisionDesk.StateApproved, DecisionDesk.StateNew,
            ReassessmentComments.Flagged(system, target, check.id), cancellationToken))
        {
            return true;
        }

        var card = await gate.GetCardAsync(system.workItemId, 0, cancellationToken);
        return card.State == DecisionDesk.StateNew
            && string.Equals(card.ChangedBy?.name, HubAudit.Actor, StringComparison.OrdinalIgnoreCase);
    }

    private async Task<HubResult> StopAsync(RunRecord check, string why, CancellationToken cancellationToken)
    {
        await runs.TryUpdateAsync(check.id, Register,
            record => record.reassessment is { stopped: null } doc ? record with { reassessment = doc with { stopped = why } } : null,
            cancellationToken);
        await runs.TryMoveAsync(check.id, Register, RunState.Failed, cancellationToken);
        await audit.RunStateChangedAsync(check, RunState.Drafting, RunState.Failed, why, cancellationToken);
        return new HubResult(HubOutcome.Blocked, $"Check {check.id} stopped: {why}", check.id);
    }

    private Task<UpdateOutcome> SaveAsync(string runId, SystemCheckDoc system, CancellationToken cancellationToken) =>
        runs.TryUpdateAsync(runId, Register,
            record => record.reassessment is { } doc
                ? record with
                {
                    reassessment = doc with
                    {
                        systems = [.. doc.systems.Where(other => other.workItemId != system.workItemId).Append(system).OrderBy(other => other.workItemId)],
                    },
                }
                : null,
            cancellationToken);

    private static IReadOnlyList<InstrumentChangeDoc> Kept(StandardsChange change) =>
        [.. change.Instruments.Select(instrument => new InstrumentChangeDoc(
            instrument.Document,
            instrument.Count(ChangeKinds.New),
            instrument.Count(ChangeKinds.Changed),
            instrument.Count(ChangeKinds.Retired),
            [.. instrument.Items.Take(ItemsKept).Select(item => new ChangedItemDoc(
                item.Kind, item.Part, item.Name, item.Title, item.SourceUrl, item.Before, item.After, item.What))]))];

    private static string Lines(StandardsChange change)
    {
        var count = change.Instruments.Sum(instrument => instrument.Items.Count);
        return count == 1 ? "1 thing" : count.ToString(CultureInfo.InvariantCulture) + " things";
    }

    private static string Short(string text) => text.Length <= WhyLimit ? text : text[..WhyLimit] + "...";
}

/// <summary>What the hub writes on a card it sends back to New after a check of the register.
/// HTML, like every comment. Titles and reasons are encoded, and only an https address
/// becomes a link.</summary>
public static class ReassessmentComments
{
    /// <summary>How many lines of one instrument the comment shows. The record of the check has more.</summary>
    public const int LinesShown = 6;

    /// <summary>What the owner does with a card that names an instrument the organization took
    /// out of its standards. The hub does not know what took its place: the manifest of the
    /// standards says so, and the organization tells its owners.</summary>
    public const string ChangeTheCard =
        "Before the card goes to Drafting, take that name out of the Frameworks field of the card, or write the name of the " +
        "instrument that took its place. An assessment of a card that names an instrument the standards do not hold stops and says so.";

    public static string Flagged(SystemCheckDoc system, string target, string checkRunId)
    {
        var lines = new List<string>();
        switch (system.outcome)
        {
            case SystemOutcomes.Affected:
                lines.Add(
                    "<b>The standards changed since this system was approved.</b> " +
                    $"The approval of run {system.approvedRunId} was made against snapshot {Text(system.lastAssessedSnapshot)}. " +
                    $"Gatehouse now assesses against snapshot {Text(target)}.");
                // An instrument that was taken out of the standards: the owner must change the
                // card, so the reason is said before the list, and what to do after it.
                var takenOut = system.why.StartsWith(ReassessmentDesk.TakenOut, StringComparison.Ordinal);
                if (system.changes is { Count: > 0 } changes)
                {
                    if (takenOut)
                    {
                        lines.Add(WebUtility.HtmlEncode(system.why));
                    }

                    lines.Add("What an assessment of this system reads differently:" + List(changes));
                }
                else
                {
                    lines.Add(WebUtility.HtmlEncode(system.why));
                }

                if (takenOut)
                {
                    lines.Add(ChangeTheCard);
                }

                break;
            case SystemOutcomes.RegistrationChanged:
                lines.Add("<b>The registration of this system was changed after it was approved.</b> " + WebUtility.HtmlEncode(system.why));
                break;
            case SystemOutcomes.FilesChanged:
                lines.Add("<b>The files attached to this system were changed after it was approved.</b> " + WebUtility.HtmlEncode(system.why));
                break;
            case SystemOutcomes.MeasuresChanged:
                lines.Add("<b>The measures of the organization changed since this system was approved.</b> " + WebUtility.HtmlEncode(system.why));
                break;
            case SystemOutcomes.AttestationEnded:
                lines.Add("<b>An attestation this approval rested on reached its last day.</b> " + WebUtility.HtmlEncode(system.why));
                lines.Add("To attest again, a person attaches the statement again to this card. The file that ended can be taken away.");
                break;
            default:
                lines.Add("<b>This card is in Approved with no approval on record.</b> " + WebUtility.HtmlEncode(system.why));
                break;
        }

        lines.Add(
            "Gatehouse moved the card back to New. " +
            (system.approvedRunId is null
                ? ""
                : $"The approval of run {system.approvedRunId} stays on record for the registration{(system.outcome == SystemOutcomes.FilesChanged ? ", the files" : "")} " +
                  "and the standards it was made against. It no longer covers the system as it stands. ") +
            "To assess it again, move the card to Drafting.");
        lines.Add($"This comes from the check {checkRunId} of the register.");
        return string.Join("<br>", lines);
    }

    private static string List(IReadOnlyList<InstrumentChangeDoc> changes) =>
        "<ul>" + string.Concat(changes.Select(instrument =>
            $"<li><b>{Text(instrument.document)}</b>: {instrument.added} new, {instrument.changed} changed, {instrument.retired} retired." +
            "<ul>" +
            string.Concat(instrument.items.Take(LinesShown).Select(item =>
                $"<li>{Text(item.kind)} {Text(item.part)}: {Link(item)} ({Text(item.what)})</li>")) +
            (Total(instrument) > LinesShown ? $"<li>...and {Total(instrument) - LinesShown} more.</li>" : "") +
            "</ul></li>")) + "</ul>";

    private static int Total(InstrumentChangeDoc instrument) => instrument.added + instrument.changed + instrument.retired;

    private static string Link(ChangedItemDoc item) =>
        Uri.TryCreate(item.citation, UriKind.Absolute, out var address) && address.Scheme == Uri.UriSchemeHttps
            ? $"<a href=\"{WebUtility.HtmlEncode(address.AbsoluteUri)}\">{Text(item.title)}</a>"
            : Text(item.title);

    private static string Text(string? text) => WebUtility.HtmlEncode(text ?? "");
}

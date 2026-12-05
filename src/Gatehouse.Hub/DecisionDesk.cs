using System.Globalization;
using System.Net;
using Gatehouse.Core;
using Gatehouse.Standards;

namespace Gatehouse.Hub;

/// <summary>What an approval binds to, and whether a card still fits it.</summary>
public static class ApprovalBinding
{
    /// <summary>The fingerprint of the registration as the assessment read it: the six fields the
    /// judge sees, as plain text. A change to the words of any of them gives another
    /// fingerprint; a change of formatting alone does not, because the judge never saw it.</summary>
    public static string RegistrationSha256(Registration registration) => RunIdentity.Fingerprint(
        registration.Title, registration.Owner, registration.IntendedUse,
        registration.RiskTier, registration.Frameworks, registration.Description);

    /// <summary>The fingerprint of the files attached to a card: for each one the id of the
    /// attachment, the name and the hash of the content, in the order of the list. A file the
    /// hub holds no copy of has no hash, and its id and its name still count.</summary>
    public static string ArtefactsSha256(IReadOnlyList<ArtefactDoc> artefacts) =>
        FilesSha256(artefacts.Select(artefact => (artefact.attachmentId, artefact.name, artefact.sha256 ?? "")));

    private static string FilesSha256(IEnumerable<(string AttachmentId, string Name, string Sha256)> files) =>
        RunIdentity.Fingerprint([.. files.SelectMany(file => new[] { file.AttachmentId, file.Name, file.Sha256 })]);

    /// <summary>The binding of a run whose assessment just ended. artefacts is null when the run
    /// collected no list of files: an evaluation run, which is never approved.</summary>
    public static ApprovalBindingDoc Of(
        RunRecord run, Registration registration, IReadOnlyList<ArtefactDoc>? artefacts,
        string evidenceBlob, string evidenceSha256, string snapshotId)
    {
        var registrationSha256 = RegistrationSha256(registration);
        var artefactsSha256 = artefacts is null ? null : ArtefactsSha256(artefacts);
        return new ApprovalBindingDoc(
            registrationSha256,
            evidenceSha256,
            RunIdentity.ComputeApprovalHash(
                evidenceBlob, run.phase, evidenceSha256, run.promptVersion, snapshotId, WhatAPersonCanChange(registrationSha256, artefactsSha256)),
            artefactsSha256);
    }

    /// <summary>True when the card, as it is now, gives the approval hash the run was bound to.
    /// The evidence file is written once and the run record is the hub's own, so what can change
    /// under a reviewer is the registration and the files attached to the card. filesNow are the
    /// files of the card at the revision that was approved. They are looked at only for a run
    /// that was bound to its files.</summary>
    public static bool Holds(RunRecord run, Registration card, IReadOnlyList<CardAttachment>? filesNow = null) =>
        run.binding is { } binding
        && run.evidenceBlob is not null
        && run.snapshotId is not null
        && binding.approvalHash == RunIdentity.ComputeApprovalHash(
            run.evidenceBlob, run.phase, binding.evidenceSha256, run.promptVersion, run.snapshotId,
            WhatAPersonCanChange(
                RegistrationSha256(card),
                binding.artefactsSha256 is null ? null : FilesSha256(AsAssessed(run.artefacts ?? [], filesNow ?? []))));

    /// <summary>True when the registration on the card is still the one the run was bound to,
    /// whatever became of the files.</summary>
    public static bool RegistrationHolds(RunRecord run, Registration card) =>
        run.binding is { } binding && binding.registrationSha256 == RegistrationSha256(card);

    /// <summary>What differs between the files a run collected and the files of the card now, in
    /// counts: how many are on the card that the run did not collect, how many the run collected
    /// that are gone, and how many are still there under another name. A file that was replaced
    /// is a new attachment, so it counts as one added and one taken away. A file is told by the
    /// id of its attachment, and one without an id by its name.</summary>
    public static string FilesDifference(IReadOnlyList<ArtefactDoc> assessed, IReadOnlyList<CardAttachment> filesNow)
    {
        static string Key(string id, string name) => id.Length > 0 ? id : "name:" + name;
        var before = assessed.GroupBy(file => Key(file.attachmentId, file.name), StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First().name, StringComparer.Ordinal);
        var now = filesNow.GroupBy(file => Key(file.Id, file.Name), StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First().Name, StringComparer.Ordinal);
        var added = now.Keys.Count(key => !before.ContainsKey(key));
        var takenAway = before.Keys.Count(key => !now.ContainsKey(key));
        var renamed = now.Count(file => before.TryGetValue(file.Key, out var name) && name != file.Value);
        return string.Create(CultureInfo.InvariantCulture, $"{added} added, {takenAway} taken away, {renamed} renamed");
    }

    /// <summary>The part of the approval hash that stands for the card: the registration alone on
    /// a run from before files were collected, and the registration with the files after.</summary>
    private static string WhatAPersonCanChange(string registrationSha256, string? artefactsSha256) =>
        artefactsSha256 is null ? registrationSha256 : RunIdentity.Fingerprint(registrationSha256, artefactsSha256);

    /// <summary>The files of the card now, each with the hash the run has for the attachment of
    /// that id. The content of an attachment never changes under its id, so a file the run
    /// collected has the same hash now. An attachment the run does not know has none, and a file
    /// that was renamed has another name, so in both cases the fingerprint differs.</summary>
    private static IEnumerable<(string AttachmentId, string Name, string Sha256)> AsAssessed(
        IReadOnlyList<ArtefactDoc> assessed, IReadOnlyList<CardAttachment> filesNow) =>
        filesNow.Select(file => (
            file.Id,
            file.Name,
            assessed.FirstOrDefault(artefact => artefact.attachmentId == file.Id)?.sha256 ?? ""));
}

/// <summary>
/// The decision of a person on an assessment (essential outcome 5; 10 Nov 2026). A card moved
/// to Approved or Rejected reaches the hub as an event. Until now the hub only acknowledged it,
/// so an approval was a state on a board and nothing more. Here it is checked and recorded.
///
/// The event only says that something happened. What happened is read from the card itself, at
/// the revision the event names and the one before it: the state the card came from, who made
/// the move and when. An event that the card does not bear out is refused, so the value of the
/// service hook header cannot be used to record an approval nobody gave.
///
/// An approval counts when all of this holds: the card is an AISystem; the card names who made
/// the move, and it was not the hub's own identity; the move came from Awaiting approval; the
/// newest assessment of this card is waiting for a decision; that run is bound to its content;
/// the registration at the approved revision still gives the hash the run was bound to; and
/// the standards the run was made against still stand for this system (the snapshot the hub
/// assesses against, or one in which an assessment of the system reads the same things).
/// Then the run becomes Approved with who, when and the approval hash, and the card gets its
/// approval fields (the snapshot among them, which is what a later change of the standards is
/// held against) with a comment that says what the approval binds to.
///
/// An approval that does not count is taken back: the card goes back to Awaiting approval when
/// the waiting run still fits it, otherwise to New, with a comment that says why and what to
/// do, and a run that no longer fits the card becomes Superseded. Taking a card back is not
/// moving it past a gate: no card ever goes forward by the hub's hand. Only the very move that
/// was found void is taken back: a card that was moved on, or moved away and back, is left
/// where a person put it.
///
/// One move is one decision, found by the revision it was made at, so the same move reported
/// twice adds nothing, and a second delivery finishes what a crash may have cut.
/// </summary>
public sealed class DecisionDesk(
    IRunStore runs, IWorkItemGate gate, HubAudit audit, HubOptions options, AssessmentStoreFactory stores,
    MeasureCatalog? measureCatalog = null)
{
    public const string AiSystem = AzureDevOpsWorkItemGate.AiSystemType;
    public const string StateNew = "New";
    public const string StateApproved = "Approved";
    public const string StateRejected = "Rejected";

    /// <summary>One move of a card to Approved or Rejected, as the card records it.</summary>
    private sealed record CardMove(
        GatehouseEvent Event, int Revision, string? From, RequestedByDoc? By, string IdentityKind, DateTimeOffset On)
    {
        public long WorkItemId => Event.WorkItemId;

        /// <summary>Why this move is not a person's decision, or null when it is one.</summary>
        public string? NotAPerson =>
            By is null
                ? "The card does not say who made the move. An approval must name the person who made it."
            : string.Equals(By.name, HubAudit.Actor, StringComparison.OrdinalIgnoreCase)
                ? "The move was made by Gatehouse's own identity. Only a person approves."
            : null;
    }

    public async Task<HubResult> DecideAsync(GatehouseEvent decision, CancellationToken cancellationToken)
    {
        var approving = decision.Type == EventTypes.GateApproved;
        var to = approving ? StateApproved : StateRejected;

        var at = await gate.GetCardAsync(decision.WorkItemId, decision.Revision, cancellationToken);
        if (at.Registration.WorkItemType != AiSystem)
        {
            return new HubResult(
                HubOutcome.Acknowledged,
                $"{decision.Type} for work item {decision.WorkItemId}, which is not an AISystem; the hub records no decision for it yet.");
        }

        var before = decision.Revision > 1
            ? await gate.GetCardAsync(decision.WorkItemId, decision.Revision - 1, cancellationToken)
            : null;
        if (at.State != to || before?.State == to)
        {
            return new HubResult(
                HubOutcome.Refused,
                $"{decision.Type} says work item {decision.WorkItemId} was moved to {to} at revision {decision.Revision}. The card does not " +
                $"bear it out: it was in {Shown(before?.State)} before that revision and in {Shown(at.State)} at it. Nothing was recorded.");
        }

        var move = new CardMove(
            decision, decision.Revision, before?.State, at.ChangedBy, at.ChangedByKind,
            at.ChangedOn ?? decision.Time ?? DateTimeOffset.UtcNow);
        var ofCard = await runs.RunsOfAsync(decision.WorkItemId, cancellationToken);

        // The same move again: finish what may have been cut, add nothing.
        if (ofCard.FirstOrDefault(run => run.decision?.revision == move.Revision) is { } recorded)
        {
            return recorded.decision!.kind == DecisionDoc.Approved
                ? await FinishApprovalAsync(recorded, move, saved: false, cancellationToken)
                : await FinishRejectionAsync(recorded, saved: false, cancellationToken);
        }

        // An older move that arrives after a later decision was recorded changes nothing.
        if (ofCard.Any(run => run.decision is { } later && later.revision > move.Revision))
        {
            return new HubResult(
                HubOutcome.Duplicate,
                $"{decision.Type} for work item {decision.WorkItemId} revision {decision.Revision}: a later decision on this card is already recorded.");
        }

        // The assessment in front of the reviewer is the newest one of the card, and only while
        // it waits. The newest is the run of the latest sending of the card, by the revision it
        // was started at and not by the clock of the hub (RunOrder). An evaluation run is never
        // in front of anyone. An older draft that still says it waits was replaced by a newer
        // assessment, and its record now says so.
        var live = RunOrder.LatestFirst(ofCard);
        var waiting = live.Length > 0 && live[0].state == RunState.DraftPendingApproval.ToString() ? live[0] : null;
        foreach (var older in live.Skip(1).Where(run => run.state == RunState.DraftPendingApproval.ToString()))
        {
            await SupersedeAsync(older, $"a newer assessment of this card exists (run {live[0].id}).", cancellationToken);
        }

        return approving
            ? await ApproveAsync(move, at.Registration, waiting, cancellationToken)
            : await RejectAsync(move, waiting, cancellationToken);
    }

    private async Task<HubResult> ApproveAsync(
        CardMove move, Registration card, RunRecord? waiting, CancellationToken cancellationToken)
    {
        // A run that was bound to the files of its card is held against the files of the card
        // at the revision that was approved.
        var filesNow = waiting?.binding?.artefactsSha256 is null
            ? null
            : await gate.AttachmentsOfAsync(waiting.workItemId, move.Revision, cancellationToken);
        var fits = waiting is not null && ApprovalBinding.Holds(waiting, card, filesNow);
        var why =
            move.NotAPerson
            ?? (move.From != AzureDevOpsWorkItemGate.AwaitingApproval
                ? (move.From is null
                      ? $"The card was created in {StateApproved}. "
                      : $"The card was moved to {StateApproved} from {move.From}. ") +
                  $"An approval counts only from {AzureDevOpsWorkItemGate.AwaitingApproval}, when an assessment is in front of the reviewer."
            : waiting is null
                ? "No assessment of this card is waiting for a decision."
            : waiting.binding is null
                ? "The assessment that is waiting was made before approvals were bound to their content, so it cannot be approved."
            : !fits
                ? (ApprovalBinding.RegistrationHolds(waiting, card)
                    ? $"The files attached to the card were changed after it was assessed: revision {waiting.revision} was assessed and revision " +
                      $"{move.Revision} was approved. A file was added, replaced or taken away, and the assessment is about the files as they were."
                    : $"The registration was changed after it was assessed: revision {waiting.revision} was assessed and revision " +
                      $"{move.Revision} was approved. The findings are about a text that is no longer the one on the card.")
            : null);
        if (why is not null)
        {
            return await TakeBackAsync(move, waiting, fits, why, cancellationToken);
        }

        // The findings must be about the standards in force. An assessment made against another
        // snapshot than the one the hub assesses against now can still be approved when nothing
        // its own assessment reads has changed; otherwise it is about requirements that are no
        // longer the ones in force, and the system is assessed again.
        if (await StandardsMovedAsync(waiting!, card, cancellationToken) is { } moved)
        {
            return await TakeBackAsync(move, waiting, fits: false, moved, cancellationToken);
        }

        // The same for the measures of the organization (essential outcome 6B): an assessment
        // holds the measures of its day. When a measure that is for this system was added,
        // changed or retired while the assessment waited, the numbers were held against a rule
        // that is no longer the rule, and the system is assessed again. A change of the
        // standards is named first: the new assessment it leads to holds the measures of today.
        if (await MeasuresMovedAsync(waiting!, card, cancellationToken) is { } measuresMoved)
        {
            return await TakeBackAsync(move, waiting, fits: false, measuresMoved, cancellationToken);
        }

        // The same for the word of a person (essential outcome 4D): an assessment shows each
        // attestation with the last day it holds. When that day passed while the assessment
        // waited, what the reviewer has in front of them rests on a statement that no longer
        // stands, and the system is assessed again. The day is the day of the approval move.
        if (await AttestationsEndedAsync(waiting!, move.On, cancellationToken) is { } ended)
        {
            return await TakeBackAsync(move, waiting, fits: false, ended, cancellationToken);
        }

        // What the reviewers changed: a finding whose work item held another result than the
        // assessment gave when the card was approved. Each needs a reason and a person; one that
        // cannot be recorded as an override stops the approval, and the card goes back in front
        // of the reviewer.
        var (overrides, unreadable) = await new FindingDesk(runs, gate, audit).ReviewedAsync(waiting!, move.On, cancellationToken);
        if (unreadable is not null)
        {
            return await TakeBackAsync(move, waiting, fits: true, unreadable, cancellationToken);
        }

        // The decision and the run's new state are one write: a run never holds a decision and
        // still says it waits.
        var made = new DecisionDoc(
            DecisionDoc.Approved, move.By, move.On, move.Event.Id, move.Revision, waiting!.binding!.approvalHash, move.IdentityKind,
            overrides: overrides.Count == 0 ? null : overrides);
        var approved = RunStateMachine.Move(RunState.DraftPendingApproval, RunState.Approved).ToString();
        var saved = await runs.TryUpdateAsync(waiting.id, waiting.workItemId,
            record => record.decision is null && record.state == RunState.DraftPendingApproval.ToString()
                ? record with { decision = made, state = approved }
                : null,
            cancellationToken);
        if (saved != UpdateOutcome.Updated)
        {
            return Overtaken(waiting, move);
        }

        return await FinishApprovalAsync(waiting with { decision = made, state = approved }, move, saved: true, cancellationToken);
    }

    /// <summary>Why the standards the run was made against no longer stand for this system, or
    /// null when they do: the same snapshot, or another one in which an assessment of the system
    /// reads the same things. A comparison that cannot be made is a reason too: nothing is
    /// approved on a guess.</summary>
    private async Task<string?> StandardsMovedAsync(RunRecord waiting, Registration card, CancellationToken cancellationToken)
    {
        var pinned = options.AssessmentSnapshotId;
        if (waiting.snapshotId == pinned)
        {
            return null;
        }

        var lead = $"The standards changed since this assessment was made: it was made against snapshot {waiting.snapshotId}, and Gatehouse now assesses against {pinned}. ";
        var watch = new StandardsWatch(stores);
        StandardsChange change;
        try
        {
            // The names a card may give are the instruments of the snapshot in force.
            if (!AssessmentScope.TryResolve(
                card.Frameworks, await watch.InstrumentsAsync(pinned, cancellationToken), out var instruments, out var problem))
            {
                return lead + "The two could not be compared for this system: " + problem;
            }

            change = await watch.ChangeAsync(instruments, waiting.snapshotId!, pinned, cancellationToken);
        }
        catch (InvalidOperationException broken)
        {
            // A snapshot that is gone, or one that does not fit together for these instruments.
            return lead + "The two could not be compared for this system: " + broken.Message;
        }

        return change.IsEmpty
            ? null
            : lead + $"There an assessment of this system reads {change.Count(ChangeKinds.New)} new, {change.Count(ChangeKinds.Changed)} changed and " +
              $"{change.Count(ChangeKinds.Retired)} retired thing(s) differently. The findings are about requirements that are no longer the ones in force.";
    }

    /// <summary>Why the measures the run was held against no longer stand for this system, or
    /// null when they do. The waiting run comes from the list of the runs of the card, which
    /// holds neither the measures nor the findings, so the whole record is read. A hub that was
    /// given no catalog does not look.</summary>
    private async Task<string?> MeasuresMovedAsync(RunRecord waiting, Registration card, CancellationToken cancellationToken)
    {
        if (measureCatalog is null)
        {
            return null;
        }

        var whole = await runs.GetAsync(waiting.id, waiting.workItemId, cancellationToken);
        return whole is not null && MeasureDesk.MovedFor(whole, measureCatalog, card.RiskTier) is { } change
            ? $"The measures of the organization changed since this assessment was made: it was held against {MeasureDesk.HeldAgainst(whole)}, " +
              $"and the measures are now {measureCatalog.Id}. For this system: {change.InWords()}. The assessment is about the measures as they were."
            : null;
    }

    /// <summary>Why the attestations the run showed as counting no longer stand, or null when
    /// they do: the ones whose last day is before the day of the approval, in UTC. The waiting
    /// run comes from the list of the runs of the card, which does not hold the attestations,
    /// so the whole record is read.</summary>
    private async Task<string?> AttestationsEndedAsync(RunRecord waiting, DateTimeOffset approvedOn, CancellationToken cancellationToken)
    {
        var day = DateOnly.FromDateTime(approvedOn.UtcDateTime);
        var whole = await runs.GetAsync(waiting.id, waiting.workItemId, cancellationToken);
        return whole is not null && AttestationDesk.EndedBy(whole, day) is { Count: > 0 } ended
            ? $"{ended.Count} attestation(s) that this assessment showed as counting reached their last day before the card was approved on {AttestationDesk.Day(day)}: " +
              $"{AttestationDesk.InWords(ended)}. The assessment is about the word of a person as it stood. " +
              "To attest again, a person attaches the statement again to the card."
            : null;
    }

    /// <summary>Everything after the decision is on the run record, each step safe to repeat:
    /// the timeline entry, then the approval on the card (its fields and its comment in one
    /// write), then the mark on the run that the card holds it.</summary>
    private async Task<HubResult> FinishApprovalAsync(RunRecord run, CardMove move, bool saved, CancellationToken cancellationToken)
    {
        var made = run.decision!;
        var first = await audit.ApprovalRecordedAsync(run, move.From, cancellationToken);
        foreach (var reviewed in made.overrides ?? [])
        {
            // One entry for each finding a reviewer changed; the same finding again adds nothing.
            await audit.FindingOverriddenAsync(run, reviewed, cancellationToken);
        }

        var wrote = !made.onCard;
        if (wrote)
        {
            await gate.RecordApprovalAsync(
                run.workItemId,
                new ApprovalFields(run.id, made.by?.name ?? made.by?.id ?? "", made.at, run.evidenceBlob ?? "", run.snapshotId ?? "", run.phase),
                DecisionComments.Approved(run),
                cancellationToken);
            // The work items that hold a reviewed result say that it was recorded. A pass that is
            // cut here repeats these comments at worst: the card is marked last.
            await new FindingDesk(runs, gate, audit).MarkRecordedAsync(run, cancellationToken);
            await MarkOnCardAsync(run, cancellationToken);
        }

        return new HubResult(
            saved || first || wrote ? HubOutcome.Decided : HubOutcome.Duplicate,
            saved || first || wrote
                ? $"Run {run.id}: approved by {made.by?.name ?? made.by?.id} at revision {made.revision}; approval hash {made.approvalHash}."
                : $"Run {run.id}: the approval at revision {made.revision} is already recorded.",
            run.id);
    }

    private async Task<HubResult> TakeBackAsync(
        CardMove move, RunRecord? waiting, bool fits, string why, CancellationToken cancellationToken)
    {
        // Back to where a valid approval can start: the waiting assessment when it still fits
        // the card, otherwise the beginning. The finding goes on the timeline first, so a crash
        // after it is finished by the next delivery: the card is still where the move left it.
        var backTo = fits ? AzureDevOpsWorkItemGate.AwaitingApproval : StateNew;
        var first = await audit.ApprovalVoidAsync(
            move.Event, move.By, move.IdentityKind, move.From, waiting, why, backTo, cancellationToken);
        var moved = await gate.TakeBackAsync(
            move.WorkItemId, move.Revision, StateApproved, backTo,
            DecisionComments.Void(why, backTo, moved: true, waiting), cancellationToken);
        if (!moved && first)
        {
            await gate.AddCommentAsync(
                move.WorkItemId, DecisionComments.Void(why, backTo, moved: false, waiting), cancellationToken);
        }

        if (waiting is not null && !fits)
        {
            // Last, so a second delivery still finds the run and gives the same reason.
            await SupersedeAsync(waiting, "it can no longer be approved: " + why, cancellationToken);
        }

        return new HubResult(
            first || moved ? HubOutcome.DecisionVoid : HubOutcome.Duplicate,
            first || moved
                ? $"The approval of work item {move.WorkItemId} at revision {move.Revision} does not count: {why}"
                : $"The approval of work item {move.WorkItemId} at revision {move.Revision} was already found void.",
            waiting?.id);
    }

    private async Task<HubResult> RejectAsync(CardMove move, RunRecord? waiting, CancellationToken cancellationToken)
    {
        if (waiting is null || move.NotAPerson is not null || move.From != AzureDevOpsWorkItemGate.AwaitingApproval)
        {
            return new HubResult(
                HubOutcome.Acknowledged,
                $"{move.Event.Type} for work item {move.WorkItemId}: no assessment was in front of a person, so there is nothing to reject.");
        }

        var made = new DecisionDoc(
            DecisionDoc.Rejected, move.By, move.On, move.Event.Id, move.Revision, identityKind: move.IdentityKind);
        var rejected = RunStateMachine.Move(RunState.DraftPendingApproval, RunState.Rejected).ToString();
        var saved = await runs.TryUpdateAsync(waiting.id, waiting.workItemId,
            record => record.decision is null && record.state == RunState.DraftPendingApproval.ToString()
                ? record with { decision = made, state = rejected }
                : null,
            cancellationToken);
        if (saved != UpdateOutcome.Updated)
        {
            return Overtaken(waiting, move);
        }

        return await FinishRejectionAsync(waiting with { decision = made, state = rejected }, saved: true, cancellationToken);
    }

    private async Task<HubResult> FinishRejectionAsync(RunRecord run, bool saved, CancellationToken cancellationToken)
    {
        var made = run.decision!;
        var first = await audit.RejectionRecordedAsync(run, cancellationToken);
        var wrote = !made.onCard;
        if (wrote)
        {
            await gate.AddCommentAsync(run.workItemId, DecisionComments.Rejected(run), cancellationToken);
            await MarkOnCardAsync(run, cancellationToken);
        }

        return new HubResult(
            saved || first || wrote ? HubOutcome.Decided : HubOutcome.Duplicate,
            saved || first || wrote
                ? $"Run {run.id}: rejected by {made.by?.name ?? made.by?.id} at revision {made.revision}."
                : $"Run {run.id}: the rejection at revision {made.revision} is already recorded.",
            run.id);
    }

    private Task<UpdateOutcome> MarkOnCardAsync(RunRecord run, CancellationToken cancellationToken) =>
        runs.TryUpdateAsync(run.id, run.workItemId,
            record => record.decision is { onCard: false } made ? record with { decision = made with { onCard = true } } : null,
            cancellationToken);

    private async Task SupersedeAsync(RunRecord run, string why, CancellationToken cancellationToken)
    {
        // The record of the run says why it can no longer be decided, in the same write as its state.
        await runs.StopAsync(run, RunState.DraftPendingApproval, RunState.Superseded, why, cancellationToken);
        await audit.RunStateChangedAsync(run, RunState.DraftPendingApproval, RunState.Superseded, why, cancellationToken);
    }

    /// <summary>The run changed between the read and the write. One worker handles one card at a
    /// time, so this is not expected; nothing is added, and the record as it stands is the truth.</summary>
    private static HubResult Overtaken(RunRecord run, CardMove move) =>
        new(
            HubOutcome.Duplicate,
            $"Run {run.id} was decided while the move at revision {move.Revision} was being read; nothing was added.",
            run.id);

    private static string Shown(string? state) => string.IsNullOrEmpty(state) ? "no state" : state;
}

/// <summary>What the hub writes on the card about a decision. HTML, like every comment; every
/// name and reason is encoded.</summary>
public static class DecisionComments
{
    public static string Approved(RunRecord run)
    {
        var made = run.decision!;

        // What the hash covers is said as it is. A run that was bound to the files of its card
        // says so, also when the card held none: a file added later voids the approval. A run of
        // a build from before files were collected was bound to its registration alone.
        var boundToFiles = run.binding?.artefactsSha256 is not null;
        var files = run.artefacts?.Count ?? 0;
        var lines = new List<string>
        {
            $"Gatehouse recorded this approval. {Name(made.by)} approved the assessment at revision {made.revision}, on {When(made.at)}.",
            $"It binds to the findings of run {run.id} (evidence file {WebUtility.HtmlEncode(run.evidenceBlob ?? "")}), made against snapshot " +
            $"{WebUtility.HtmlEncode(run.snapshotId ?? "")}, " +
            (!boundToFiles
                ? "and to the registration as it was assessed"
                : files == 0
                    ? "to the registration as it was assessed and to the card holding no file"
                    : $"to the registration as it was assessed and to the {files.ToString(CultureInfo.InvariantCulture)} file(s) attached to the card") +
            $". Approval hash {made.approvalHash}.",
        };
        if (made.overrides is { Count: > 0 } overrides)
        {
            // What a reviewer changed is part of what was approved, so the card names each one.
            // The reason stays on the Finding work item.
            lines.Add(
                $"The approval covers {overrides.Count} finding(s) with the result a reviewer gave in place of the assessment's:<ul>" +
                string.Concat(overrides.Select(reviewed =>
                    $"<li>{WebUtility.HtmlEncode(reviewed.title)}: {WebUtility.HtmlEncode(reviewed.from)} became {WebUtility.HtmlEncode(reviewed.to)}, " +
                    $"by {Name(reviewed.by)}{(reviewed.ReasonByAnother() ? $", with the reason as {Name(reviewed.reasonBy)} last saved it" : "")} " +
                    $"(Finding work item {reviewed.workItemId}, where the reason is).</li>")) +
                "</ul>");
        }

        lines.Add(
            (boundToFiles
                ? "If the registration changes, or a file is added, replaced or taken away, this approval no longer covers the system: "
                : "If the registration changes, this approval no longer covers the system: ") +
            "move the card to Drafting to assess it again.");
        return string.Join("<br>", lines);
    }

    public static string Rejected(RunRecord run)
    {
        var made = run.decision!;
        return string.Join("<br>",
            $"Gatehouse recorded this rejection. {Name(made.by)} rejected the assessment of run {run.id} at revision {made.revision}, on {When(made.at)}.",
            "The reason belongs in a comment on this card; it is never sent to the AI. " +
            "To assess again, edit the registration and move the card to Drafting.");
    }

    public static string Void(string why, string backTo, bool moved, RunRecord? waiting) =>
        string.Join("<br>",
            "This approval does not count. " + WebUtility.HtmlEncode(why),
            moved
                ? $"Gatehouse moved the card back to {WebUtility.HtmlEncode(backTo)}."
                : "The card has changed since that move, so Gatehouse left it where it is.",
            backTo != AzureDevOpsWorkItemGate.AwaitingApproval
                ? "To get an assessment that can be approved, move the card to Drafting."
            : moved
                ? $"To approve, read the findings of run {waiting!.id} and move the card from {AzureDevOpsWorkItemGate.AwaitingApproval} to Approved."
                : $"The findings of run {waiting!.id} still wait: an approval counts when the card moves from {AzureDevOpsWorkItemGate.AwaitingApproval} to Approved.");

    private static string Name(RequestedByDoc? by) => WebUtility.HtmlEncode(by?.name ?? by?.id ?? "A person");

    private static string When(DateTimeOffset at) => at.UtcDateTime.ToString("d MMMM yyyy HH:mm", CultureInfo.InvariantCulture) + " UTC";
}

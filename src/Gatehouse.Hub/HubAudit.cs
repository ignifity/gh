using Gatehouse.Core;

namespace Gatehouse.Hub;

/// <summary>The things the hub itself does that the timeline records, each with its reason.</summary>
public static class HubActions
{
    public const string RunStarted = "RunStarted";
    public const string RunResumed = "RunResumed";
    public const string RunStateChanged = "RunStateChanged";
    public const string RunAssessed = "RunAssessed";
    public const string CardCommented = "CardCommented";
    public const string CardMovedToAwaitingApproval = "CardMovedToAwaitingApproval";
    public const string CardLeftDrafting = "CardLeftDrafting";
    public const string CardSentAgain = "CardSentAgain";
    public const string ReplayIgnored = "ReplayIgnored";
    public const string RunFailed = "RunFailed";
    public const string EventRefused = "EventRefused";
    public const string GuardrailChecked = "GuardrailChecked";
    public const string GuardrailBlocked = "GuardrailBlocked";
    public const string GuardrailReleased = "GuardrailReleased";
    public const string ScopeDecided = "ScopeDecided";
    public const string ApprovalRecorded = "ApprovalRecorded";
    public const string ApprovalVoid = "ApprovalVoid";
    public const string RejectionRecorded = "RejectionRecorded";
    public const string RegisterCheckStarted = "RegisterCheckStarted";
    public const string RegisterChecked = "RegisterChecked";
    public const string ReassessmentNeeded = "ReassessmentNeeded";
    public const string FindingItemsMade = "FindingItemsMade";
    public const string FindingItemsSkipped = "FindingItemsSkipped";
    public const string FindingOverridden = "FindingOverridden";
    public const string ArtefactsCollected = "ArtefactsCollected";
    public const string MeasuresEvaluated = "MeasuresEvaluated";
    public const string RecordsDeletionPreviewed = "RecordsDeletionPreviewed";
    public const string RecordsDeletionStarted = "RecordsDeletionStarted";
    public const string RecordsDeleted = "RecordsDeleted";
    public const string RecordsDeletionStopped = "RecordsDeletionStopped";
    public const string AttestationsRead = "AttestationsRead";
    public const string ResultsAttached = "ResultsAttached";
    public const string ResultsRefused = "ResultsRefused";

    /// <summary>The spoke that drafts made a draft and code checked it (27 Nov 2026).</summary>
    public const string RunDrafted = "RunDrafted";

    public static readonly IReadOnlySet<string> All = new HashSet<string>
    {
        RunStarted, RunResumed, RunStateChanged, RunAssessed, CardCommented,
        CardMovedToAwaitingApproval, CardLeftDrafting, CardSentAgain, ReplayIgnored, RunFailed, EventRefused,
        GuardrailChecked, GuardrailBlocked, GuardrailReleased, ScopeDecided,
        ApprovalRecorded, ApprovalVoid, RejectionRecorded,
        RegisterCheckStarted, RegisterChecked, ReassessmentNeeded,
        FindingItemsMade, FindingItemsSkipped, FindingOverridden, ArtefactsCollected, MeasuresEvaluated,
        RecordsDeletionPreviewed, RecordsDeletionStarted, RecordsDeleted, RecordsDeletionStopped,
        AttestationsRead, ResultsAttached, ResultsRefused, RunDrafted,
    };
}

/// <summary>
/// The hub's half of the audit timeline: every action the hub takes is written to the
/// traceability container with who (gatehouseid), what, when, the run it belongs to, and why.
/// The other half is the Intake's events (every creation and state change, by anyone), which
/// AuditProcessor projects from gatehouse-audit. Together they answer "who did what, when and
/// why" for every step of a governed item, including Gatehouse's own steps.
///
/// Every entry id is a fingerprint of the run and the step, so a retried or resumed step
/// conflicts on create and the timeline never doubles. A write that fails throws: the message
/// is abandoned and retried, so an action the timeline cannot record is not silently kept
/// (fail closed). Content free: counts, states, hashes and pointers only.
/// </summary>
public sealed partial class HubAudit(ITraceabilityStore traceability)
{
    /// <summary>The hub's managed identity, the actor of every hub action. Azure DevOps shows the
    /// same identity on the card writes since the PAT was retired (decisions, 5 Nov 2026).</summary>
    public const string Actor = "gatehouseid";

    public const string Source = "/gatehouse/hub";

    /// <summary>Partition for a refused message that names no readable work item.</summary>
    public const string UnparsedPartition = "unparsed";

    private const int ReasonLimit = 300;

    public Task RunStartedAsync(RunRecord run, string eventType, CancellationToken cancellationToken) =>
        WriteAsync(
            run,
            HubActions.RunStarted,
            Key(run.id, HubActions.RunStarted),
            run.evaluation is null
                ? $"{eventType} (event {run.eventId}) started run {run.id} for revision {run.revision}, phase {run.phase}, prompt {run.promptVersion}."
                : $"{eventType} (event {run.eventId}) started evaluation run {run.id} ({run.evaluation.label}) on the card as it stands, " +
                  $"phase {run.phase}, prompt {run.promptVersion}, snapshot {run.snapshotId}. The card is not touched.",
            Facts(run, ("eventId", run.eventId), ("eventType", eventType)),
            cancellationToken);

    /// <summary>One entry per delivery: a retried message carries the same event id, so keying on
    /// the event alone merged the second resume into the first (live walk, 6 Nov 2026).</summary>
    public Task RunResumedAsync(RunRecord run, string eventId, int deliveryCount, CancellationToken cancellationToken) =>
        WriteAsync(
            run,
            HubActions.RunResumed,
            Key(run.id, HubActions.RunResumed, eventId, deliveryCount.ToString()),
            $"Event {eventId} (delivery {deliveryCount}) found run {run.id} unfinished ({run.state}); resumed it, skipping findings already saved.",
            Facts(run, ("eventId", eventId), ("deliveryCount", deliveryCount.ToString()), ("stateAtResume", run.state)),
            cancellationToken);

    public Task ReplayIgnoredAsync(RunRecord run, string eventId, CancellationToken cancellationToken) =>
        WriteAsync(
            run,
            HubActions.ReplayIgnored,
            Key(run.id, HubActions.ReplayIgnored, eventId),
            $"Event {eventId} named run {run.id}, which is already {run.state}; nothing was redone.",
            Facts(run, ("eventId", eventId), ("state", run.state)),
            cancellationToken);

    public Task RunStateChangedAsync(RunRecord run, RunState from, RunState to, string why, CancellationToken cancellationToken) =>
        WriteAsync(
            run,
            HubActions.RunStateChanged,
            Key(run.id, HubActions.RunStateChanged, from.ToString(), to.ToString()),
            $"Run {run.id} moved from {from} to {to}: {why}",
            Facts(run),
            cancellationToken,
            fromState: from.ToString(),
            toState: to.ToString());

    public Task RunAssessedAsync(
        RunRecord run,
        IReadOnlyList<FindingDoc> findings,
        UsageDoc usage,
        string snapshotId,
        string model,
        string evidenceBlob,
        string evidenceSha256,
        CancellationToken cancellationToken)
    {
        var counts = FindingResults.All
            .Select(result => (result, count: findings.Count(f => f.result == result)))
            .ToArray();
        var instruments = findings.Select(f => f.instrument).Distinct().Count();
        var countText = string.Join(", ", counts.Select(c => $"{c.result} {c.count}"));

        var facts = Facts(
            run with { snapshotId = snapshotId, model = model },
            ("findings", findings.Count.ToString()),
            ("instruments", instruments.ToString()),
            ("calls", usage.calls.ToString()),
            ("inputTokens", usage.inputTokens.ToString()),
            ("outputTokens", usage.outputTokens.ToString()),
            ("rateLimitWaits", usage.rateLimitWaits.ToString()),
            ("highConfidence", findings.Count(f => f.confidence == ConfidenceLevels.High).ToString()),
            ("confidenceAdjusted", findings.Count(f => f.adjustedBecause is not null).ToString()),
            ("contentFiltered", findings.Count(f => f.adjustedBecause?.StartsWith(AssessmentSpoke.ContentFilterAdjustment, StringComparison.Ordinal) == true).ToString()),
            ("evidenceBlob", evidenceBlob),
            ("evidenceSha256", evidenceSha256));
        foreach (var (result, count) in counts)
        {
            facts[result] = count.ToString();
        }

        return WriteAsync(
            run,
            HubActions.RunAssessed,
            Key(run.id, HubActions.RunAssessed),
            $"Judged {findings.Count} requirement(s) across {instruments} instrument(s) at snapshot {snapshotId} with {model}: {countText}.",
            facts,
            cancellationToken);
    }

    public Task CardCommentedAsync(RunRecord run, string evidenceBlob, CancellationToken cancellationToken) =>
        WriteAsync(
            run,
            HubActions.CardCommented,
            Key(run.id, HubActions.CardCommented),
            $"Wrote the summary comment for run {run.id} on work item {run.workItemId}; full findings in {evidenceBlob}.",
            Facts(run, ("evidenceBlob", evidenceBlob)),
            cancellationToken);

    public Task CardMovedToAwaitingApprovalAsync(
        RunRecord run, int findingsCount, string evidenceBlob, CancellationToken cancellationToken) =>
        WriteAsync(
            run,
            HubActions.CardMovedToAwaitingApproval,
            Key(run.id, HubActions.CardMovedToAwaitingApproval),
            $"Every requirement in scope has a finding ({findingsCount}) and the evidence is saved ({evidenceBlob}), " +
            $"so run {run.id} hands the card to a person: approve or reject.",
            Facts(run, ("findings", findingsCount.ToString()), ("evidenceBlob", evidenceBlob)),
            cancellationToken,
            toState: AzureDevOpsWorkItemGate.AwaitingApproval);

    /// <summary>The assessment ended and the card was not in Drafting any more, so the hub did
    /// not move it. Says where the card was, and that the findings are kept.</summary>
    public Task CardLeftDraftingAsync(
        RunRecord run, string foundIn, int findingsCount, string evidenceBlob, CancellationToken cancellationToken) =>
        WriteAsync(
            run,
            HubActions.CardLeftDrafting,
            Key(run.id, HubActions.CardLeftDrafting),
            $"Run {run.id} ended with {findingsCount} finding(s), and work item {run.workItemId} was in {foundIn}: a person moved it " +
            $"while it was assessed. The hub moves a card to {AzureDevOpsWorkItemGate.AwaitingApproval} only from " +
            $"{AzureDevOpsWorkItemGate.Drafting}, so the card was left where it was. The findings are kept ({evidenceBlob}).",
            Facts(run, ("foundIn", foundIn), ("findings", findingsCount.ToString()), ("evidenceBlob", evidenceBlob)),
            cancellationToken);

    /// <summary>The assessment ended and the card had been sent for an assessment again since
    /// the run was started, so a later assessment is the one a reviewer decides on and the hub
    /// did not put this one in front of anybody. Says at which revisions, and what of this run
    /// is on the card: nothing, or the summary and the Finding work items it made when the card
    /// was sent again while they were being written.</summary>
    public Task CardSentAgainAsync(
        RunRecord run, int sentAgainAt, int findingsCount, string evidenceBlob, bool written, CancellationToken cancellationToken) =>
        WriteAsync(
            run,
            HubActions.CardSentAgain,
            Key(run.id, HubActions.CardSentAgain),
            $"Run {run.id} ended with {findingsCount} finding(s) about work item {run.workItemId} as it stood at revision {run.revision}, " +
            $"and the card was sent for an assessment again at revision {sentAgainAt}. The assessment of the later sending is the one a " +
            "reviewer decides on, so the hub did not move the card for this run" +
            (written
                ? ". Its summary, and its Finding work items when it made any, were on the card before the card was sent again, and the later assessment replaces them. "
                : " and wrote no summary and no Finding work item for it. ") +
            $"The findings are kept ({evidenceBlob}).",
            Facts(run,
                ("startedAt", run.revision.ToString()), ("sentAgainAt", sentAgainAt.ToString()),
                ("findings", findingsCount.ToString()), ("evidenceBlob", evidenceBlob), ("written", written ? "summary" : "nothing")),
            cancellationToken);

    /// <summary>The input passed Prompt Shields: proof the control ran, keyed by what was scanned,
    /// so a resumed pass over the same text adds nothing and an edited text gets its own entry.</summary>
    public Task GuardrailCheckedAsync(RunRecord run, ShieldVerdict verdict, CancellationToken cancellationToken) =>
        WriteAsync(
            run,
            HubActions.GuardrailChecked,
            Key(run.id, HubActions.GuardrailChecked, verdict.InputSha256),
            $"Prompt Shields found no hidden instructions in the registration ({verdict.Documents} documents, " +
            $"{verdict.Calls} calls) before any model call for run {run.id}.",
            ShieldFacts(run, verdict),
            cancellationToken);

    /// <summary>Prompt Shields flagged the input: no model call was made. Names the fields, never
    /// their text (content free).</summary>
    public Task GuardrailBlockedAsync(RunRecord run, ShieldVerdict verdict, CancellationToken cancellationToken) =>
        WriteAsync(
            run,
            HubActions.GuardrailBlocked,
            Key(run.id, HubActions.GuardrailBlocked, verdict.InputSha256),
            Truncate($"Prompt Shields flagged possible hidden instructions in {string.Join(", ", verdict.FlaggedFields)}, " +
                $"so run {run.id} stopped before any model call; a person must check the text."),
            ShieldFacts(run, verdict),
            cancellationToken);

    /// <summary>Prompt Shields flagged the input and a person released exactly that text with
    /// the review tag: the run goes on, and the record says who started it and which tag.</summary>
    public Task GuardrailReleasedAsync(RunRecord run, ShieldVerdict verdict, string releaseTag, CancellationToken cancellationToken)
    {
        var facts = ShieldFacts(run, verdict);
        facts["releaseTag"] = releaseTag;
        return WriteAsync(
            run,
            HubActions.GuardrailReleased,
            Key(run.id, HubActions.GuardrailReleased, verdict.InputSha256),
            Truncate($"Prompt Shields flagged {string.Join(", ", verdict.FlaggedFields)}; the card carries the review tag " +
                $"{releaseTag} for exactly this text, so run {run.id} went on, requested by {run.requestedBy?.name ?? "an unnamed person"}."),
            facts,
            cancellationToken);
    }

    /// <summary>One scope decision: which instruments, the answer, the clauses read and the one
    /// that decided. Content free like every entry: the evidence and the reason are text about
    /// the registration, and they stay on the run record and in the evidence file.</summary>
    public Task ScopeDecidedAsync(RunRecord run, ScopeDoc decision, CancellationToken cancellationToken) =>
        WriteAsync(
            run,
            HubActions.ScopeDecided,
            Key(run.id, HubActions.ScopeDecided, decision.id),
            Truncate($"The scope check answered \"{decision.applies}\" for {string.Join(" and ", decision.instruments)}, from " +
                $"{decision.gateIds.Count} scope clause(s)" +
                (decision.decidedBy is null ? "" : $"; {decision.decidedBy} decided") +
                (decision.applies == ScopeAnswers.Yes ? "; its requirements are judged."
                    : decision.RequirementsJudged() ? "; its requirements are judged all the same and it gets one finding that says so."
                    : "; its requirements are not judged and it gets one finding.")),
            Facts(
                run,
                ("scopeId", decision.id),
                ("instruments", string.Join("; ", decision.instruments)),
                ("applies", decision.applies),
                ("gateIds", string.Join("; ", decision.gateIds)),
                ("decidedBy", decision.decidedBy ?? ""),
                ("confidence", decision.confidence),
                ("votes", decision.clauses is null
                    ? string.Join("; ", decision.votes ?? [])
                    // Asked clause by clause: the answer of each clause with its votes, no text.
                    : string.Join("; ", decision.clauses.Select(clause => $"{clause.id} {clause.kind} {clause.answer} ({string.Join(", ", clause.votes)})"))),
                ("judged", decision.RequirementsJudged() ? "yes" : "no"),
                ("adjusted", decision.adjustedBecause is null ? "no" : "yes")),
            cancellationToken);

    /// <summary>The findings of a run that need a person are work items under the card. Says how
    /// many, which work items, and which ones of earlier assessments were closed.</summary>
    public Task FindingItemsMadeAsync(RunRecord run, FindingItemsDoc made, CancellationToken cancellationToken) =>
        WriteAsync(
            run,
            HubActions.FindingItemsMade,
            Key(run.id, HubActions.FindingItemsMade),
            Truncate($"{made.items.Count} finding(s) of run {run.id} need a person. Each one is a Finding work item under work item {run.workItemId}" +
                (made.closed.Count == 0
                    ? "."
                    : $", and {made.closed.Count} Finding work item(s) of earlier assessments of this system were closed: this assessment took their place.")),
            Facts(
                run,
                ("findingItems", made.items.Count.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                ("workItemIds", string.Join(", ", made.items.Select(item => item.workItemId))),
                ("closedWorkItemIds", string.Join(", ", made.closed))),
            cancellationToken);

    /// <summary>The files attached to the card were looked at when the assessment began. Says how
    /// many there are, how many the hub holds a copy of, and the hash of each copy. Said once for
    /// each run, also when the card holds no file, so the timeline shows that the hub looked.</summary>
    public Task ArtefactsCollectedAsync(RunRecord run, IReadOnlyList<ArtefactDoc> artefacts, CancellationToken cancellationToken)
    {
        var kept = artefacts.Where(artefact => artefact.notCollected is null).ToArray();
        return WriteAsync(
            run,
            HubActions.ArtefactsCollected,
            Key(run.id, HubActions.ArtefactsCollected),
            Truncate(artefacts.Count == 0
                ? $"No file was attached to work item {run.workItemId} at revision {run.revision}."
                : $"{artefacts.Count} file(s) were attached to work item {run.workItemId} at revision {run.revision}. " +
                  $"The hub holds a copy of {kept.Length} of them in the evidence store, each under the hash of its content" +
                  (kept.Length == artefacts.Count ? "." : $", and {artefacts.Count - kept.Length} could not be kept: the run record says why.")),
            Facts(
                run,
                ("artefacts", artefacts.Count.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                ("collected", kept.Length.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                ("sha256", string.Join(", ", kept.Select(artefact => artefact.sha256)))),
            cancellationToken);
    }

    /// <summary>The measures of the organization were held against the results on the card
    /// (essential outcome 6). Says which catalog of measures, how many are for this system and
    /// what they came to, and how many results files were read. Said once for each run, also
    /// when no measure is defined, so the timeline shows that the hub looked. No value and no
    /// name of a file is a fact of the timeline: the run record holds them.</summary>
    public Task MeasuresEvaluatedAsync(RunRecord run, MeasuresDoc measures, CancellationToken cancellationToken)
    {
        int Count(string result) => measures.outcomes.Count(outcome => outcome.result == result);
        string Number(int number) => number.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var notApplicable = Count(FindingResults.NotApplicable);
        var read = measures.files.Count(file => file.notRead is null);
        return WriteAsync(
            run,
            HubActions.MeasuresEvaluated,
            Key(run.id, HubActions.MeasuresEvaluated),
            Truncate(measures.outcomes.Count == 0
                ? $"The organization has defined no measure (catalog {measures.catalogId}), so none was held against work item {run.workItemId}."
                : $"{measures.outcomes.Count} measure(s) of the organization (catalog {measures.catalogId}) were held against the results on work item {run.workItemId}, " +
                  $"in code and without a model. {measures.outcomes.Count - notApplicable} are for this system: {Count(FindingResults.Met)} met, " +
                  $"{Count(FindingResults.NotMet)} not met, {Count(FindingResults.UnableToDetermine)} could not be determined. " +
                  $"{read} results file(s) were read" +
                  (read == measures.files.Count ? "." : $", and {measures.files.Count - read} could not be read: the run record says why.")),
            Facts(
                run,
                ("measuresCatalog", measures.catalogId),
                ("measures", Number(measures.outcomes.Count)),
                ("met", Number(Count(FindingResults.Met))),
                ("notMet", Number(Count(FindingResults.NotMet))),
                ("unableToDetermine", Number(Count(FindingResults.UnableToDetermine))),
                ("notApplicable", Number(notApplicable)),
                ("resultsFiles", Number(measures.files.Count)),
                ("resultsFilesRead", Number(read))),
            cancellationToken);
    }

    /// <summary>The attestations among the files of the card were read (essential outcome 4D).
    /// Says how many there are and how many count. Said once for each run that found one. No
    /// statement, no name of a person and no name of a file is a fact of the timeline: the run
    /// record holds them.</summary>
    public Task AttestationsReadAsync(RunRecord run, IReadOnlyList<AttestationDoc> attestations, CancellationToken cancellationToken)
    {
        string Number(int number) => number.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var counted = attestations.Count(attestation => attestation.notCounted is null);
        var not = attestations.Count - counted;
        return WriteAsync(
            run,
            HubActions.AttestationsRead,
            Key(run.id, HubActions.AttestationsRead),
            Truncate(
                $"{attestations.Count} attestation(s) on work item {run.workItemId} were read: {counted} counted" +
                (not == 0 ? ". " : $" and {not} did not, and the run record says why. ") +
                "Each is the word of the person who attached it, about one requirement. No model read them, and no result was changed by them."),
            Facts(
                run,
                ("attestations", Number(attestations.Count)),
                ("counted", Number(counted)),
                ("notCounted", Number(not))),
            cancellationToken);
    }

    /// <summary>The project has no Finding work item type, so the findings are in the card
    /// comment and the evidence file only. Said once for each run.</summary>
    public Task FindingItemsSkippedAsync(RunRecord run, CancellationToken cancellationToken) =>
        WriteAsync(
            run,
            HubActions.FindingItemsSkipped,
            Key(run.id, HubActions.FindingItemsSkipped),
            $"The project has no {AzureDevOpsWorkItemGate.FindingType} work item type, so no finding of run {run.id} was made a work item. " +
            "The findings are in the card comment and in the evidence file.",
            Facts(run, ("workItemType", AzureDevOpsWorkItemGate.FindingType)),
            cancellationToken);

    /// <summary>A reviewer gave one finding another result, and the approval covers the finding
    /// with that result. One entry for each such finding of a run. It names who gave the result
    /// and holds the fingerprint of the reason, never its text. True when the entry is new.</summary>
    public async Task<bool> FindingOverriddenAsync(RunRecord run, OverrideDoc reviewed, CancellationToken cancellationToken) =>
        await WriteAsync(
            run,
            HubActions.FindingOverridden,
            Key(run.id, HubActions.FindingOverridden, reviewed.findingId),
            Truncate($"{Name(reviewed.by)} gave the finding on {reviewed.requirementId} the result {reviewed.to}, where the assessment gave {reviewed.from}. " +
                $"The reason is on Finding work item {reviewed.workItemId}" +
                (reviewed.ReasonByAnother() ? $", as {Name(reviewed.reasonBy)} last saved it. " : ". ") +
                $"{Name(run.decision?.by)} approved the assessment with it."),
            Facts(
                run,
                ("findingId", reviewed.findingId),
                ("requirementId", reviewed.requirementId),
                ("assessedResult", reviewed.from),
                ("reviewedResult", reviewed.to),
                ("reviewedById", reviewed.by?.id ?? ""),
                ("reviewedByName", reviewed.by?.name ?? ""),
                ("reviewedByKind", reviewed.byKind ?? ""),
                ("reasonById", reviewed.reasonBy?.id ?? ""),
                ("reasonByName", reviewed.reasonBy?.name ?? ""),
                ("reviewedAt", reviewed.at?.UtcDateTime.ToString("o", System.Globalization.CultureInfo.InvariantCulture) ?? ""),
                ("findingWorkItemId", reviewed.workItemId.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                ("findingWorkItemRevision", reviewed.itemRevision.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                ("reasonSha256", reviewed.reasonSha256),
                ("approvedByName", run.decision?.by?.name ?? "")),
            cancellationToken) == CreateOutcome.Created;

    /// <summary>A person approved an assessment and the approval counts. One entry per run: a
    /// run is approved once, so the same move reported twice lands on the same entry. True
    /// when the entry is new.</summary>
    public async Task<bool> ApprovalRecordedAsync(RunRecord run, string? fromState, CancellationToken cancellationToken) =>
        await WriteAsync(
            run,
            HubActions.ApprovalRecorded,
            Key(run.id, HubActions.ApprovalRecorded),
            Truncate($"{Name(run.decision?.by)} approved the assessment at revision {run.decision?.revision}, from {fromState}. " +
                "The approval binds to the evidence file and to the registration as assessed, through the approval hash." +
                (run.decision?.overrides is { Count: > 0 } reviewed
                    ? $" It covers {reviewed.Count} finding(s) with the result a reviewer gave in place of the assessment's."
                    : "")),
            DecisionFacts(run),
            cancellationToken,
            fromState: RunState.DraftPendingApproval.ToString(),
            toState: RunState.Approved.ToString()) == CreateOutcome.Created;

    /// <summary>A person rejected an assessment. One entry per run. True when the entry is new.</summary>
    public async Task<bool> RejectionRecordedAsync(RunRecord run, CancellationToken cancellationToken) =>
        await WriteAsync(
            run,
            HubActions.RejectionRecorded,
            Key(run.id, HubActions.RejectionRecorded),
            Truncate($"{Name(run.decision?.by)} rejected the assessment at revision {run.decision?.revision}."),
            DecisionFacts(run),
            cancellationToken,
            fromState: RunState.DraftPendingApproval.ToString(),
            toState: RunState.Rejected.ToString()) == CreateOutcome.Created;

    /// <summary>A card was moved to Approved and the approval does not count. The entry is keyed
    /// by the card and the revision of the move, because there may be no run to hang it on and
    /// the same move may be reported twice. Who made the move is read from the card. It is
    /// written before the card is taken back, so it says what was found, not what was done
    /// about it. True when the entry is new.</summary>
    public async Task<bool> ApprovalVoidAsync(
        GatehouseEvent decision, RequestedByDoc? by, string identityKind, string? fromState,
        RunRecord? waiting, string why, string backTo, CancellationToken cancellationToken) =>
        await WriteForMessageAsync(
            decision with { RequestedById = by?.id, RequestedByName = by?.name },
            HubActions.ApprovalVoid,
            Key(HubActions.ApprovalVoid, decision.WorkItemId.ToString(System.Globalization.CultureInfo.InvariantCulture),
                decision.Revision.ToString(System.Globalization.CultureInfo.InvariantCulture)),
            Truncate($"The approval at revision {decision.Revision} does not count: {why}"),
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["runId"] = waiting?.id ?? "",
                ["fromState"] = fromState ?? "",
                ["backTo"] = backTo,
                ["decidedById"] = by?.id ?? "",
                ["decidedByName"] = by?.name ?? "",
                ["identityKind"] = identityKind,
                ["decidedAtRevision"] = decision.Revision.ToString(System.Globalization.CultureInfo.InvariantCulture),
            },
            cancellationToken) == CreateOutcome.Created;

    private static string Name(RequestedByDoc? by) => by?.name ?? by?.id ?? "A person";

    /// <summary>A check of the register against a snapshot began. The entry is under work item
    /// id 0, like the record of the check: it is about every system.</summary>
    public Task RegisterCheckStartedAsync(RunRecord check, string eventType, CancellationToken cancellationToken) =>
        WriteAsync(
            check,
            HubActions.RegisterCheckStarted,
            Key(check.id, HubActions.RegisterCheckStarted),
            $"{eventType} (event {check.eventId}) started check {check.id} of the register against snapshot {check.snapshotId} " +
            $"({check.reassessment?.mode}, {check.reassessment?.label}). The hub assesses against {check.reassessment?.pinnedSnapshotId}." +
            WatchSaid(check.reassessment?.watch),
            Facts(check, ("eventId", check.eventId), ("eventType", eventType), ("mode", check.reassessment?.mode ?? ""),
                ("label", check.reassessment?.label ?? ""), ("pinnedSnapshotId", check.reassessment?.pinnedSnapshotId ?? ""),
                ("watch", WatchWord(check.reassessment?.watch)),
                ("watchDocuments", (check.reassessment?.watch?.documents.Count ?? 0).ToString(System.Globalization.CultureInfo.InvariantCulture))),
            cancellationToken);

    /// <summary>What the daily timer saw of the official pages, in one word for the facts of the
    /// entry: none when the check carried no watch.</summary>
    public static string WatchWord(WatchDoc? watch) => watch switch
    {
        null => "none",
        { notDone: not null } => "not done",
        { asPublished: true } => "as published",
        _ => "differs",
    };

    /// <summary>The sentence the entry of the timeline adds for a check that carried a watch:
    /// counts, and no name of a document and no text of a page.</summary>
    public static string WatchSaid(WatchDoc? watch) => watch switch
    {
        null => "",
        { notDone: not null } => " The request says that the official pages could not be held against what is published.",
        { asPublished: true } => $" The request says that the official pages give what is published: {watch.chunks} chunks.",
        _ => $" The request says that the pages of {watch.documents.Count} document(s) no longer give what is published.",
    };

    /// <summary>A check of the register ended: how many systems, and how many of each outcome.</summary>
    public Task RegisterCheckedAsync(RunRecord check, CancellationToken cancellationToken)
    {
        var systems = check.reassessment?.systems ?? [];
        var facts = Facts(check,
            ("mode", check.reassessment?.mode ?? ""),
            ("label", check.reassessment?.label ?? ""),
            ("systems", systems.Count.ToString(System.Globalization.CultureInfo.InvariantCulture)),
            ("sentBackToNew", systems.Count(system => system.flagged).ToString(System.Globalization.CultureInfo.InvariantCulture)));
        foreach (var outcome in systems.GroupBy(system => system.outcome))
        {
            facts[outcome.Key] = outcome.Count().ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        return WriteAsync(
            check,
            HubActions.RegisterChecked,
            Key(check.id, HubActions.RegisterChecked),
            Truncate($"Check {check.id} held {systems.Count} system(s) against snapshot {check.snapshotId} ({check.reassessment?.mode}): " +
                string.Join(", ", systems.GroupBy(system => system.outcome).OrderBy(group => group.Key, StringComparer.Ordinal)
                    .Select(group => $"{group.Key} {group.Count()}")) +
                $". Sent back to New: {systems.Count(system => system.flagged)}."),
            facts,
            cancellationToken,
            fromState: RunState.Drafting.ToString(),
            toState: RunState.Checked.ToString());
    }

    /// <summary>A check found that a system must be assessed again. The entry is on the system's
    /// own timeline, keyed by the system, the snapshot, what was found and the approval it was
    /// held against, so the same finding is one entry however often it is found. It is written
    /// before the card is sent back, so it says what was found. True when the entry is new.</summary>
    public async Task<bool> ReassessmentNeededAsync(RunRecord check, SystemCheckDoc system, string target, CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        var number = system.workItemId.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var changes = system.changes ?? [];
        return await traceability.TryCreateAsync(
            new TimelineDoc(
                Key(HubActions.ReassessmentNeeded, number, target, system.outcome, system.approvedRunId ?? ""),
                number,
                system.workItemId,
                system.revision,
                null,
                HubActions.ReassessmentNeeded,
                Source,
                $"workitems/{number}/revisions/{system.revision}",
                check.requestedBy,
                now,
                now,
                TimelineDoc.TimelineDocType,
                kind: TimelineDoc.KindAction,
                actor: Actor,
                runId: check.id,
                reason: Truncate(system.why + " Gatehouse sends the card back to New, for a person to start the new assessment."),
                facts: new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["outcome"] = system.outcome,
                    ["snapshotId"] = target,
                    ["lastAssessedSnapshot"] = system.lastAssessedSnapshot ?? "",
                    ["approvedRunId"] = system.approvedRunId ?? "",
                    ["new"] = changes.Sum(instrument => instrument.added).ToString(System.Globalization.CultureInfo.InvariantCulture),
                    ["changed"] = changes.Sum(instrument => instrument.changed).ToString(System.Globalization.CultureInfo.InvariantCulture),
                    ["retired"] = changes.Sum(instrument => instrument.retired).ToString(System.Globalization.CultureInfo.InvariantCulture),
                    ["instruments"] = string.Join("; ", changes.Select(instrument => instrument.document)),
                    ["label"] = check.reassessment?.label ?? "",
                }),
            cancellationToken) == CreateOutcome.Created;
    }

    /// <summary>A preview of a deletion named the run records of a system. Nothing was deleted.
    /// Like every entry of a deletion it is on the timeline of the system itself, which stays
    /// when its records go, and it holds no content: counts, a fingerprint, the label.</summary>
    public Task RecordsDeletionPreviewedAsync(RunRecord deletion, CancellationToken cancellationToken)
    {
        var doc = Deletion(deletion);
        return WriteForSystemAsync(
            deletion,
            HubActions.RecordsDeletionPreviewed,
            Key(deletion.id, HubActions.RecordsDeletionPreviewed),
            $"A deletion of the run records of work item {doc.workItemId} was previewed ({doc.label}): " +
            $"{doc.records.Count} record(s), fingerprint {doc.fingerprint}. Nothing was deleted. The list is in record {deletion.id}.",
            cancellationToken);
    }

    /// <summary>The deletion of the run records of a system begins. Written before the first
    /// record goes, and a write that fails throws, so no record is deleted without this entry.</summary>
    public Task RecordsDeletionStartedAsync(RunRecord deletion, CancellationToken cancellationToken)
    {
        var doc = Deletion(deletion);
        return WriteForSystemAsync(
            deletion,
            HubActions.RecordsDeletionStarted,
            Key(deletion.id, HubActions.RecordsDeletionStarted),
            $"The deletion of the {doc.records.Count} run record(s) of work item {doc.workItemId} begins ({doc.label}). " +
            $"They are the records a preview named: fingerprint {doc.fingerprint}. The list is in record {deletion.id}.",
            cancellationToken);
    }

    /// <summary>Every run record on the list of a deletion is gone.</summary>
    public Task RecordsDeletedAsync(RunRecord deletion, CancellationToken cancellationToken)
    {
        var doc = Deletion(deletion);
        return WriteForSystemAsync(
            deletion,
            HubActions.RecordsDeleted,
            Key(deletion.id, HubActions.RecordsDeleted),
            $"Deleted {doc.records.Count(one => one.deleted)} run record(s) of work item {doc.workItemId} (fingerprint {doc.fingerprint}). " +
            $"{doc.kept.Count} evidence file(s) stay in the evidence store under its write once rule; record {deletion.id} lists them. " +
            "This timeline stays.",
            cancellationToken);
    }

    /// <summary>A deletion ended without its list being deleted: it was refused before a record
    /// went, or a record changed under it. The reason says which, and how many records had gone.</summary>
    public Task RecordsDeletionStoppedAsync(RunRecord deletion, CancellationToken cancellationToken) =>
        WriteForSystemAsync(
            deletion,
            HubActions.RecordsDeletionStopped,
            Key(deletion.id, HubActions.RecordsDeletionStopped),
            Deletion(deletion).stopped ?? "The deletion stopped.",
            cancellationToken);

    /// <summary>A request for a deletion that already ended came again. Nothing was redone.</summary>
    public Task RecordsDeletionReplayIgnoredAsync(RunRecord deletion, string eventId, CancellationToken cancellationToken) =>
        WriteForSystemAsync(
            deletion,
            HubActions.ReplayIgnored,
            Key(deletion.id, HubActions.ReplayIgnored, eventId),
            $"Event {eventId} named the deletion {deletion.id}, which is already {deletion.state}; nothing was redone.",
            cancellationToken,
            ("eventId", eventId), ("state", deletion.state));

    /// <summary>A results file that came through the results door is on the card of its
    /// system (essential outcomes 2A and 6C). Says the name of the file, its hash and its size,
    /// and what the sender calls itself. No number of the file is a fact of the timeline.</summary>
    public Task ResultsAttachedAsync(RunRecord delivery, CancellationToken cancellationToken)
    {
        var doc = Provided(delivery);
        return WriteForResultsAsync(
            delivery,
            HubActions.ResultsAttached,
            Key(delivery.id, HubActions.ResultsAttached),
            (doc.onCardAlready
                ? $"The results file {doc.name} came through the results door again. It was on the card of work item {doc.workItemId} already, so nothing was attached twice. "
                : $"The results file {doc.name} came through the results door, and Gatehouse attached it to the card of work item {doc.workItemId}. ") +
            "A system sent it, not a signed in person. An approval made before it no longer covers the card.",
            cancellationToken);
    }

    /// <summary>A delivery of results was refused, and nothing was attached. Says why.</summary>
    public Task ResultsRefusedAsync(RunRecord delivery, CancellationToken cancellationToken) =>
        WriteForResultsAsync(
            delivery,
            HubActions.ResultsRefused,
            Key(delivery.id, HubActions.ResultsRefused),
            Provided(delivery).refused ?? "The delivery of results was refused.",
            cancellationToken);

    /// <summary>A delivery of results that already ended came again. Nothing was redone.</summary>
    public Task ResultsReplayIgnoredAsync(RunRecord delivery, string eventId, CancellationToken cancellationToken) =>
        WriteForResultsAsync(
            delivery,
            HubActions.ReplayIgnored,
            Key(delivery.id, HubActions.ReplayIgnored, eventId),
            $"Event {eventId} named the delivery of results {delivery.id}, which is already {delivery.state}; nothing was redone.",
            cancellationToken,
            ("eventId", eventId), ("state", delivery.state));

    private static ProvidedResultsDoc Provided(RunRecord delivery) =>
        delivery.provided ?? throw new InvalidOperationException($"Record {delivery.id} is not the record of a delivery of results.");

    /// <summary>One entry of a delivery of results, on the timeline of the system the results
    /// are for and not on the timeline of work item 0, where the record of the delivery is kept.</summary>
    private Task<CreateOutcome> WriteForResultsAsync(
        RunRecord delivery, string action, string id, string reason, CancellationToken cancellationToken,
        params (string key, string value)[] extra)
    {
        var doc = Provided(delivery);
        var number = doc.workItemId.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var facts = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["label"] = doc.label,
            ["file"] = doc.name,
            ["sha256"] = doc.sha256,
            ["bytes"] = doc.bytes.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["attached"] = doc.attachmentId is null ? "false" : "true",
            ["onCardAlready"] = doc.onCardAlready ? "true" : "false",
            ["eventId"] = delivery.eventId,
        };
        foreach (var (key, value) in extra)
        {
            facts[key] = value;
        }

        var now = DateTimeOffset.UtcNow;
        return traceability.TryCreateAsync(
            new TimelineDoc(
                id,
                number,
                doc.workItemId,
                0,
                null,
                action,
                Source,
                $"workitems/{number}/revisions/0",
                delivery.requestedBy,
                now,
                now,
                TimelineDoc.TimelineDocType,
                kind: TimelineDoc.KindAction,
                actor: Actor,
                runId: delivery.id,
                reason: Truncate(reason),
                facts: facts),
            cancellationToken);
    }

    private static DeletionDoc Deletion(RunRecord deletion) =>
        deletion.deletion ?? throw new InvalidOperationException($"Record {deletion.id} is not the record of a deletion.");

    /// <summary>One entry of a deletion, on the timeline of the system whose records it is
    /// about and not on the timeline of work item 0, where the record of the deletion is kept.</summary>
    private Task<CreateOutcome> WriteForSystemAsync(
        RunRecord deletion, string action, string id, string reason, CancellationToken cancellationToken,
        params (string key, string value)[] extra)
    {
        var doc = Deletion(deletion);
        var number = doc.workItemId.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var facts = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["mode"] = doc.mode,
            ["label"] = doc.label,
            ["fingerprint"] = doc.fingerprint ?? "",
            ["records"] = doc.records.Count.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["deleted"] = doc.records.Count(one => one.deleted).ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["evidenceFilesKept"] = doc.kept.Count.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["eventId"] = deletion.eventId,
        };
        if (doc.expected is not null)
        {
            facts["expected"] = doc.expected;
        }

        foreach (var (key, value) in extra)
        {
            facts[key] = value;
        }

        var now = DateTimeOffset.UtcNow;
        return traceability.TryCreateAsync(
            new TimelineDoc(
                id,
                number,
                doc.workItemId,
                0,
                null,
                action,
                Source,
                $"workitems/{number}/revisions/0",
                deletion.requestedBy,
                now,
                now,
                TimelineDoc.TimelineDocType,
                kind: TimelineDoc.KindAction,
                actor: Actor,
                runId: deletion.id,
                reason: Truncate(reason),
                facts: facts),
            cancellationToken);
    }

    private static Dictionary<string, string> DecisionFacts(RunRecord run)
    {
        var facts = Facts(
            run,
            ("decision", run.decision?.kind ?? ""),
            ("decidedById", run.decision?.by?.id ?? ""),
            ("decidedByName", run.decision?.by?.name ?? ""),
            ("identityKind", run.decision?.identityKind ?? ""),
            ("decidedAt", run.decision?.at.UtcDateTime.ToString("o", System.Globalization.CultureInfo.InvariantCulture) ?? ""),
            ("decidedAtRevision", run.decision?.revision.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? ""),
            ("eventId", run.decision?.eventId ?? ""),
            ("approvalHash", run.decision?.approvalHash ?? ""),
            ("registrationSha256", run.binding?.registrationSha256 ?? ""),
            ("evidenceSha256", run.binding?.evidenceSha256 ?? ""),
            ("evidenceBlob", run.evidenceBlob ?? ""));
        if (run.decision?.kind == DecisionDoc.Approved)
        {
            // How many findings the approval covers with a reviewer's result; each has its own entry.
            facts["overrides"] = (run.decision.overrides?.Count ?? 0).ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        return facts;
    }

    /// <summary>The comment when a card cannot be assessed as written (a frameworks name the
    /// indexer does not know). The reason names the field, never the registration text.</summary>
    public Task CardCommentedForPersonAsync(RunRecord run, string why, CancellationToken cancellationToken) =>
        WriteAsync(
            run,
            HubActions.CardCommented,
            Key(run.id, HubActions.CardCommented, "person", why),
            Truncate($"Wrote a comment on work item {run.workItemId}: the card cannot be assessed as written. {why}"),
            Facts(run),
            cancellationToken);

    public Task CardCommentedForGuardrailAsync(RunRecord run, ShieldVerdict verdict, CancellationToken cancellationToken) =>
        WriteAsync(
            run,
            HubActions.CardCommented,
            Key(run.id, HubActions.CardCommented, HubActions.GuardrailBlocked, verdict.InputSha256),
            Truncate($"Wrote a comment on work item {run.workItemId} naming the flagged fields " +
                $"({string.Join(", ", verdict.FlaggedFields)}); the card stays in Drafting until a person checks them."),
            ShieldFacts(run, verdict),
            cancellationToken);

    /// <summary>The comment on the card of a run that ended as Failed because its work message
    /// failed on its last delivery (18 Nov 2026): the card says that the assessment stopped and
    /// what starts a new one. One entry for each run. It holds no word of the error and nothing
    /// of the card: the entry of the move to Failed says what kind of error it was.</summary>
    public Task CardCommentedForFailureAsync(RunRecord run, CancellationToken cancellationToken) =>
        WriteAsync(
            run,
            HubActions.CardCommented,
            Key(run.id, HubActions.CardCommented, HubActions.RunFailed),
            $"Wrote a comment on work item {run.workItemId}: the assessment stopped, no reviewer has it, and a move of the card to " +
            $"{DecisionDesk.StateNew} and then to {AzureDevOpsWorkItemGate.Drafting} starts a new one. The card was not moved.",
            Facts(run),
            cancellationToken);

    /// <summary>A work message that threw: the reason, the delivery count, and what happens next.
    /// Written before the message is abandoned, so a failure is on the timeline even when the
    /// retry later succeeds.</summary>
    public Task RunFailedAsync(
        string body, string messageId, int deliveryCount, int maxDeliveryCount, Exception exception, CancellationToken cancellationToken)
    {
        var parsed = GatehouseEventParser.Parse(body);
        var next = deliveryCount >= maxDeliveryCount
            ? "this was the last delivery, so Service Bus dead letters the message"
            : "the message is abandoned and Service Bus retries it";
        var reason = Truncate($"{exception.GetType().Name}: {exception.Message}") + $" (delivery {deliveryCount}; {next}).";

        return WriteForMessageAsync(
            parsed.Event,
            HubActions.RunFailed,
            Key(HubActions.RunFailed, messageId, deliveryCount.ToString()),
            reason,
            new Dictionary<string, string>
            {
                ["messageId"] = messageId,
                ["deliveryCount"] = deliveryCount.ToString(),
                ["exception"] = exception.GetType().Name,
            },
            cancellationToken);
    }

    /// <summary>A message a queue worker refused and dead lettered, with the parser's reason.</summary>
    public Task EventRefusedAsync(string queue, string body, string messageId, string why, CancellationToken cancellationToken) =>
        WriteForMessageAsync(
            GatehouseEventParser.Parse(body).Event,
            HubActions.EventRefused,
            Key(HubActions.EventRefused, queue, messageId),
            Truncate($"Refused on {queue} and dead lettered: {why}"),
            new Dictionary<string, string> { ["queue"] = queue, ["messageId"] = messageId },
            cancellationToken);

    private Task<CreateOutcome> WriteAsync(
        RunRecord run,
        string action,
        string id,
        string reason,
        Dictionary<string, string> facts,
        CancellationToken cancellationToken,
        string? fromState = null,
        string? toState = null)
    {
        var now = DateTimeOffset.UtcNow;
        return traceability.TryCreateAsync(
            new TimelineDoc(
                id,
                run.workItemId.ToString(),
                run.workItemId,
                run.revision,
                run.phase,
                action,
                Source,
                $"workitems/{run.workItemId}/revisions/{run.revision}",
                run.requestedBy,
                now,
                now,
                TimelineDoc.TimelineDocType,
                kind: TimelineDoc.KindAction,
                fromState: fromState,
                toState: toState,
                actor: Actor,
                runId: run.id,
                reason: reason,
                facts: facts),
            cancellationToken);
    }

    private Task<CreateOutcome> WriteForMessageAsync(
        GatehouseEvent? gatehouseEvent,
        string action,
        string id,
        string reason,
        Dictionary<string, string> facts,
        CancellationToken cancellationToken)
    {
        if (gatehouseEvent is not null)
        {
            facts["eventId"] = gatehouseEvent.Id;
            facts["eventType"] = gatehouseEvent.Type;
        }

        var now = DateTimeOffset.UtcNow;
        return traceability.TryCreateAsync(
            new TimelineDoc(
                id,
                gatehouseEvent?.WorkItemId.ToString() ?? UnparsedPartition,
                gatehouseEvent?.WorkItemId ?? 0,
                gatehouseEvent?.Revision ?? 0,
                gatehouseEvent?.Phase,
                action,
                Source,
                gatehouseEvent?.Subject ?? "unparsed",
                gatehouseEvent is null || (gatehouseEvent.RequestedById is null && gatehouseEvent.RequestedByName is null)
                    ? null
                    : new RequestedByDoc(gatehouseEvent.RequestedById, gatehouseEvent.RequestedByName),
                now,
                now,
                TimelineDoc.TimelineDocType,
                kind: TimelineDoc.KindAction,
                actor: Actor,
                reason: reason,
                facts: facts),
            cancellationToken);
    }

    private static Dictionary<string, string> Facts(RunRecord run, params (string key, string value)[] extra)
    {
        var facts = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["promptVersion"] = run.promptVersion,
        };
        if (run.model is not null) facts["model"] = run.model;
        if (run.snapshotId is not null) facts["snapshotId"] = run.snapshotId;
        // Every entry of an evaluation run says so, so the timeline never reads as a live run.
        if (run.evaluation is not null) facts["evaluation"] = run.evaluation.label;
        foreach (var (key, value) in extra)
        {
            facts[key] = value;
        }

        return facts;
    }

    /// <summary>A step's entry id: a fingerprint of its parts, so the same step twice is one entry.</summary>
    public static string Key(params string[] parts) => "act-" + RunIdentity.Fingerprint(parts)[..32];

    private static Dictionary<string, string> ShieldFacts(RunRecord run, ShieldVerdict verdict) =>
        Facts(
            run,
            ("guardrail", "Prompt Shields"),
            ("apiVersion", ContentSafetyPromptShield.ApiVersion),
            ("flaggedFields", string.Join(", ", verdict.FlaggedFields)),
            ("documents", verdict.Documents.ToString()),
            ("calls", verdict.Calls.ToString()),
            ("inputSha256", verdict.InputSha256));

    private static string Truncate(string text) => text.Length <= ReasonLimit ? text : text[..ReasonLimit] + "...";
}

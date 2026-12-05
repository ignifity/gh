using System.Globalization;
using System.Net;
using Gatehouse.Core;

namespace Gatehouse.Hub;

/// <summary>
/// The findings of an assessment that need a person, as work items of the board (essential
/// outcomes 4D and 5; 11 Nov 2026; spoke-design decision 27).
///
/// Until now a finding lived in the run record, the evidence file and the card comment. Nobody
/// owned what it asked for, and a reviewer who knew better could only reject the whole
/// assessment or edit the registration. Now each finding that is not met, partially met or
/// unable to determine is a Finding work item under the card of its system: it has an owner
/// and a state, and it is where a reviewer gives another result with a reason.
///
/// When an assessment ends, the hub makes the work items before the card goes in front of a
/// reviewer. It makes each one once: a second pass finds what the first made, by the run and
/// the finding they name, and makes only what is missing. The Finding work items of earlier
/// assessments of the same card that are still open are closed with a comment, because the new
/// assessment took their place; the hub closes a finding for no other reason, and it never
/// opens one again. A finding that is met or not applicable gets no work item.
///
/// When a person approves, the hub reads the reviewed result of each of these work items. A
/// reviewed result that differs from the assessment's is an override: it needs a reason and a
/// person who gave it, and then the approval covers the finding with that result. The reason
/// is a reviewer's text. It stays in Azure DevOps and is never sent to the model; the record
/// and the timeline keep its fingerprint. An override that cannot be recorded as one stops the
/// approval, and the card says which work item to look at: nothing is approved on a guess.
///
/// A project without the Finding work item type is assessed as before, and the card says so.
/// An evaluation run never comes here: it does not touch the board.
/// </summary>
public sealed class FindingDesk(IRunStore runs, IWorkItemGate gate, HubAudit audit)
{
    /// <summary>The findings a person must look at: something is missing, or could not be told.</summary>
    public static bool NeedsAPerson(FindingDoc finding) =>
        finding.result is FindingResults.NotMet or FindingResults.PartiallyMet or FindingResults.UnableToDetermine;

    /// <summary>The measures a person must look at (essential outcome 6): a threshold that was
    /// missed, or a measure without a result that counts. A measure that is met or that is not
    /// for this system gets no work item.</summary>
    public static bool NeedsAPerson(MeasureOutcomeDoc outcome) =>
        outcome.result is FindingResults.NotMet or FindingResults.UnableToDetermine;

    /// <summary>
    /// Makes the Finding work items of a run that just ended, closes the ones of earlier
    /// assessments of the card, and keeps on the run record which work item holds which
    /// finding. Safe to repeat: a pass that was cut is finished by the next one.
    /// </summary>
    public async Task<FindingItemsDoc> EnsureAsync(
        RunRecord run, IReadOnlyList<FindingDoc> findings, string evidenceBlob, CancellationToken cancellationToken,
        MeasuresDoc? measures = null, IReadOnlyList<AttestationDoc>? attestations = null)
    {
        if (!await gate.HasFindingTypeAsync(cancellationToken))
        {
            var none = new FindingItemsDoc(onBoard: false, [], []);
            await SaveAsync(run, none, cancellationToken);
            await audit.FindingItemsSkippedAsync(run, cancellationToken);
            return none;
        }

        var onCard = await gate.FindingItemsOfAsync(run.workItemId, cancellationToken);
        // The lowest id wins when a cut pass left two work items for one finding.
        var mine = onCard
            .Where(item => item.RunId == run.id && item.FindingId.Length > 0)
            .GroupBy(item => item.FindingId, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.Min(item => item.Id), StringComparer.Ordinal);

        var items = new List<FindingItemRef>();
        CardPlacement? placement = null;
        foreach (var finding in InOrder(findings))
        {
            if (!mine.TryGetValue(finding.findingId, out var id))
            {
                // The card is asked once, and only when something is made, who owns the system and where it sits.
                placement ??= await gate.CardPlacementAsync(run.workItemId, cancellationToken);
                id = await gate.CreateFindingItemAsync(run.workItemId, Draft(run, finding, evidenceBlob, placement, attestations), cancellationToken);
            }

            items.Add(new FindingItemRef(finding.findingId, id));
        }

        // The measures that need a person, after the findings of the judge and in the order of
        // the catalog. Each is a work item of the same type, so it has an owner and a state, and
        // a reviewer can give it another result with a reason: an exception a person accepts.
        foreach (var outcome in (measures?.outcomes ?? []).Where(NeedsAPerson))
        {
            if (!mine.TryGetValue(outcome.findingId, out var id))
            {
                placement ??= await gate.CardPlacementAsync(run.workItemId, cancellationToken);
                id = await gate.CreateFindingItemAsync(run.workItemId, DraftOfMeasure(run, outcome, evidenceBlob, placement), cancellationToken);
            }

            items.Add(new FindingItemRef(outcome.findingId, id));
        }

        // What this assessment replaces: the open findings of earlier runs of the card. The list
        // is saved before any of them is closed, so a pass that is cut between the two still
        // leaves a record that names them all.
        var stale = onCard
            .Where(item => item.RunId != run.id && !string.Equals(item.State, AzureDevOpsWorkItemGate.FindingClosed, StringComparison.OrdinalIgnoreCase))
            .ToArray();
        var before = (await runs.GetAsync(run.id, run.workItemId, cancellationToken))?.findingItems?.closed ?? [];
        var made = new FindingItemsDoc(
            onBoard: true, items, [.. before.Concat(stale.Select(item => item.Id)).Distinct().Order()]);
        await SaveAsync(run, made, cancellationToken);

        foreach (var item in stale)
        {
            await gate.CloseFindingItemAsync(item.Id, FindingComments.Replaced(run.id, item.RunId), cancellationToken);
        }

        await audit.FindingItemsMadeAsync(run, made, cancellationToken);
        return made;
    }

    /// <summary>
    /// The findings of a waiting run whose result a reviewer changed, as the work items stood
    /// when the card was approved, or why the approval cannot go on. A work item without a
    /// reviewed result, or with the result the assessment gave, is agreement and adds nothing.
    /// <paramref name="approvedOn"/> is the moment of the approval move: a work item that was
    /// changed after it is read as it stood then, from its own history, because a person
    /// approves what is in front of them and not what comes after.
    /// </summary>
    public async Task<(IReadOnlyList<OverrideDoc> Overrides, string? Problem)> ReviewedAsync(
        RunRecord run, DateTimeOffset approvedOn, CancellationToken cancellationToken)
    {
        // The whole record: the list of the runs of a card, which the approval path reads, holds
        // neither the findings nor the work items that hold them.
        var whole = await runs.GetAsync(run.id, run.workItemId, cancellationToken);
        if (whole?.findingItems is not { onBoard: true, items.Count: > 0 } made)
        {
            return ([], null);
        }

        var onCard = (await gate.FindingItemsOfAsync(run.workItemId, cancellationToken)).ToDictionary(item => item.Id);
        var overrides = new List<OverrideDoc>();
        foreach (var reference in made.items)
        {
            // A work item that is no longer under the card holds no review the hub can read.
            if (!onCard.TryGetValue(reference.workItemId, out var item))
            {
                continue;
            }

            if (item.ChangedOn is not { } changed || changed > approvedOn)
            {
                // Changed after the approval, or at a time that cannot be read: what counts is
                // how it stood at the approval.
                var then = await gate.FindingItemAsOfAsync(item.Id, item.Revision, approvedOn, cancellationToken);
                if (then is null)
                {
                    return ([], $"Finding work item {item.Id} cannot be read as it stood when the card was approved: its history does not show it. " +
                        "Check its reviewed result, and approve again.");
                }

                item = then;
            }

            if (item.ReviewedResult.Length == 0)
            {
                continue;
            }

            var finding = Assessed(whole, reference.findingId);
            if (finding is null || item.RunId != run.id || item.FindingId != reference.findingId)
            {
                return ([], $"Finding work item {item.Id} no longer names the finding of run {run.id} it was made for. " +
                    "Its reviewed result cannot be recorded. Clear the reviewed result on that work item, or move the card to Drafting to assess again.");
            }

            if (!FindingResults.All.Contains(item.ReviewedResult))
            {
                // What the field holds is a person's text when it is no result word, so it is not repeated here.
                return ([], $"Finding work item {item.Id} holds a reviewed result that is not one of the five results. " +
                    "Choose one of the five on that work item, or clear it, and approve again.");
            }

            if (item.ReviewedResult == finding.Result)
            {
                continue;
            }

            if (item.OverrideReason.Length == 0)
            {
                return ([], $"Finding work item {item.Id} holds the reviewed result \"{item.ReviewedResult}\" and no reason. " +
                    "A result that differs from the assessment's needs a reason. Give it on that work item, or clear the reviewed result, and approve again.");
            }

            var review = await gate.ReviewOfAsync(item.Id, item.Revision, item.ReviewedResult, item.OverrideReason, cancellationToken);
            if (!IsAPerson(review?.By) || !IsAPerson(review?.ReasonBy))
            {
                return ([], $"Finding work item {item.Id} holds the reviewed result \"{item.ReviewedResult}\", and its history does not name a person who gave it and its reason. " +
                    "Set the reviewed result and the reason again on that work item, and approve again.");
            }

            overrides.Add(new OverrideDoc(
                finding.FindingId, finding.RequirementId, finding.Title, item.Id, item.Revision,
                finding.Result, item.ReviewedResult, review!.By, review.On, RunIdentity.Fingerprint(item.OverrideReason),
                review.ByKind, review.ReasonBy));
        }

        return (overrides, null);
    }

    /// <summary>What a Finding work item stands for, by its finding id: a finding of the judge,
    /// or a measure of the organization as this run evaluated it. Null when the run has neither.</summary>
    private static Reviewable? Assessed(RunRecord whole, string findingId)
    {
        if ((whole.findings ?? []).FirstOrDefault(found => found.findingId == findingId) is { } finding)
        {
            return new Reviewable(finding.findingId, finding.requirementId, finding.title, finding.result);
        }

        return (whole.measures?.outcomes ?? []).FirstOrDefault(found => found.findingId == findingId) is { } outcome
            ? new Reviewable(outcome.findingId, MeasureOutcomeDoc.RequirementId(outcome.measureId), MeasureTitle(outcome), outcome.result)
            : null;
    }

    private sealed record Reviewable(string FindingId, string RequirementId, string Title, string Result);

    /// <summary>How a measure is named where a finding of the judge has the title of its requirement.</summary>
    public static string MeasureTitle(MeasureOutcomeDoc outcome) => "Measure: " + outcome.title;

    /// <summary>A named identity that is not Gatehouse's own: only a person reviews.</summary>
    private static bool IsAPerson(RequestedByDoc? by) =>
        by is not null && !string.Equals(by.name, HubAudit.Actor, StringComparison.OrdinalIgnoreCase);

    /// <summary>After an approval is recorded: each Finding work item whose reviewed result the
    /// approval covers gets a comment that says so.</summary>
    public async Task MarkRecordedAsync(RunRecord run, CancellationToken cancellationToken)
    {
        foreach (var reviewed in run.decision?.overrides ?? [])
        {
            await gate.AddCommentAsync(reviewed.workItemId, FindingComments.Recorded(run, reviewed), cancellationToken);
        }
    }

    private Task<UpdateOutcome> SaveAsync(RunRecord run, FindingItemsDoc made, CancellationToken cancellationToken) =>
        runs.TryUpdateAsync(run.id, run.workItemId, record => record with { findingItems = made }, cancellationToken);

    /// <summary>The findings that need a person, in the order the card comment lists them, with
    /// the ones the card does not list after them: the findings that could not be determined,
    /// by instrument and then by requirement. Which findings these are is said in one place,
    /// <see cref="NeedsAPerson"/>.</summary>
    public static IReadOnlyList<FindingDoc> InOrder(IReadOnlyList<FindingDoc> findings)
    {
        var listed = AssessmentSummary.AttentionOrder(findings).Where(NeedsAPerson).ToArray();
        var ids = listed.Select(finding => finding.findingId).ToHashSet(StringComparer.Ordinal);
        return
        [
            .. listed,
            .. findings
                .Where(finding => NeedsAPerson(finding) && !ids.Contains(finding.findingId))
                .OrderBy(finding => finding.instrument, StringComparer.Ordinal)
                .ThenBy(finding => finding.requirementId, StringComparer.Ordinal),
        ];
    }

    /// <summary>How many attestations the work item of one finding shows. The run record names every one.</summary>
    public const int AttestationLines = 5;

    /// <summary>One finding as a work item: the result in the title, and in the description the
    /// requirement as a link, the proof, the reason, and where the finding is kept. When a person
    /// attested to the requirement, the work item shows it, because this is where a reviewer
    /// decides: who attests and when, the statement, the last day it holds and the file, or why
    /// an attestation does not count. The result stays the assessment's own.</summary>
    public static FindingItemDraft Draft(
        RunRecord run, FindingDoc finding, string evidenceBlob, CardPlacement? placement,
        IReadOnlyList<AttestationDoc>? attestations = null)
    {
        var requirement = Uri.TryCreate(finding.citation, UriKind.Absolute, out var link) && link.Scheme == Uri.UriSchemeHttps
            ? $"<a href=\"{WebUtility.HtmlEncode(finding.citation)}\">{WebUtility.HtmlEncode(finding.title)}</a>"
            : WebUtility.HtmlEncode(finding.title);
        var lines = new List<string>
        {
            $"<b>{WebUtility.HtmlEncode(Capital(finding.result))}</b>, with {WebUtility.HtmlEncode(finding.confidence)} confidence. " +
            $"{WebUtility.HtmlEncode(finding.instrument)}: {requirement}",
            finding.evidence.Length > 0
                ? "Evidence: " + WebUtility.HtmlEncode(finding.evidence)
                : "Evidence: the registration holds nothing to quote for this requirement.",
            "Reason: " + WebUtility.HtmlEncode(finding.explanation),
        };
        if (finding.quotedFrom is { Count: > 0 } sources)
        {
            // Which file a quote comes from, worked out by the hub from the texts (essential
            // outcome 4D): the name of the file and the start of the hash of its content.
            lines.Insert(2, "Quoted from: " + WebUtility.HtmlEncode(string.Join("; ", sources)));
        }

        if (AssessmentSummary.NotWordForWord(finding) is { } notTheWords)
        {
            // A quote that is the words of no source is said where the owner of the finding
            // reads it (finding F32).
            lines.Add(notTheWords);
        }

        if (finding.adjustedBecause is not null)
        {
            lines.Add("Changed by Gatehouse's own rules: " + WebUtility.HtmlEncode(finding.adjustedBecause));
        }

        var attested = (attestations ?? []).Where(attestation => attestation.findingId == finding.findingId).ToArray();
        lines.AddRange(attested.Take(AttestationLines).Select(Attested));
        if (attested.Length > AttestationLines)
        {
            lines.Add($"The run record names {attested.Length - AttestationLines} more attestation(s) for this requirement.");
        }

        if (attested.Any(attestation => attestation.notCounted is null))
        {
            lines.Add(
                "An attestation is the word of a person. The AI did not read it, and the result above does not take it into account. " +
                "If you accept it, that is your decision: set Reviewed Result and give the reason.");
        }

        lines.Add(
            $"From the assessment of work item {run.workItemId}, run {run.id}. " +
            $"The findings in full: {WebUtility.HtmlEncode(evidenceBlob)}.");
        lines.Add(
            "The result above is the assessment's. If you decide it is another one, set Reviewed Result and give the reason in " +
            "Override Reason, on this work item, before the system is approved: the approval then covers this finding with your result. " +
            "The reason is never sent to the AI.");
        return new FindingItemDraft(
            $"{Capital(finding.result)}: {finding.title}", string.Join("<br>", lines),
            run.id, finding.findingId, finding.requirementId, finding.instrument, finding.result, finding.confidence,
            placement?.OwnerAccount, placement?.AreaPath);
    }

    /// <summary>One attestation on the work item of its requirement. Every text is from outside
    /// and is encoded.</summary>
    private static string Attested(AttestationDoc attestation)
    {
        var file = WebUtility.HtmlEncode(attestation.name.Length == 0 ? "(a file without a name)" : attestation.name);
        if (attestation.notCounted is not null)
        {
            return $"An attestation for this requirement is on the card and does not count ({file}): {WebUtility.HtmlEncode(attestation.notCounted)}";
        }

        var who = attestation.by?.name is { Length: > 0 } name ? WebUtility.HtmlEncode(name) : "a person the card names by id only";
        var when = attestation.at is { } at ? $" on {at.UtcDateTime.ToString("d MMMM yyyy HH:mm", CultureInfo.InvariantCulture)} UTC" : "";
        return
            $"Attested for this requirement by {who}{when}: &quot;{WebUtility.HtmlEncode(attestation.statement ?? "")}&quot; " +
            $"It holds until {WebUtility.HtmlEncode(attestation.validUntil ?? "")}. " +
            $"From the file {file} on the card, SHA-256 {WebUtility.HtmlEncode(attestation.sha256 ?? "")}.";
    }

    /// <summary>The confidence a measure has on its work item. The comparison of a number with a
    /// threshold is exact; whether the number is right is the claim of who provided the file.</summary>
    public const string MeasureConfidence = ConfidenceLevels.High;

    /// <summary>One measure as a work item (essential outcome 6): the result in the title, and in
    /// the description the measure, the numbers, the file they came from with who attached it,
    /// and that no AI took part. Every text from a file or from a person is encoded.</summary>
    public static FindingItemDraft DraftOfMeasure(RunRecord run, MeasureOutcomeDoc outcome, string evidenceBlob, CardPlacement? placement)
    {
        var lines = new List<string>
        {
            $"<b>{WebUtility.HtmlEncode(Capital(outcome.result))}</b>. Measure of the organization: {WebUtility.HtmlEncode(outcome.title)} " +
            $"({WebUtility.HtmlEncode(outcome.kind)}, {WebUtility.HtmlEncode(outcome.criterion)})." +
            (outcome.supports is null ? "" : $" It supports the requirement {WebUtility.HtmlEncode(outcome.supports)}."),
            WebUtility.HtmlEncode(outcome.why),
            outcome.fileName is null
                ? "No results file gave the value. A results file is a file whose name ends with " +
                  $"{WebUtility.HtmlEncode(ResultsFile.Suffix)}, attached to the card of the system."
                : $"From the results file {WebUtility.HtmlEncode(outcome.fileName)}" +
                  (outcome.providedBy?.name is { Length: > 0 } name
                      ? (string.Equals(name, HubAudit.Actor, StringComparison.OrdinalIgnoreCase)
                          ? ", sent through the results door by a system"
                          : $", attached by {WebUtility.HtmlEncode(name)}")
                      : "") +
                  (outcome.providedAt is { } at ? $" on {at.UtcDateTime.ToString("d MMMM yyyy HH:mm", CultureInfo.InvariantCulture)} UTC" : "") +
                  $"; SHA-256 {WebUtility.HtmlEncode(outcome.fileSha256 ?? "")}." +
                  (outcome.producedBy is null ? "" : $" The file says what produced the numbers: {WebUtility.HtmlEncode(outcome.producedBy)}."),
            "Gatehouse worked this out in code from the numbers of the file. No AI took part. The threshold is the organization's: " +
            $"measures/{WebUtility.HtmlEncode(outcome.measureId)}.json.",
            $"From the assessment of work item {run.workItemId}, run {run.id}. " +
            $"The findings in full: {WebUtility.HtmlEncode(evidenceBlob)}.",
            "The result above is the assessment's. If you decide it is another one, for example because an exception is accepted, " +
            "set Reviewed Result and give the reason in Override Reason, on this work item, before the system is approved: " +
            "the approval then covers this measure with your result. The reason is never sent to the AI.",
        };
        return new FindingItemDraft(
            $"{Capital(outcome.result)}: {outcome.title}", string.Join("<br>", lines),
            run.id, outcome.findingId, MeasureOutcomeDoc.RequirementId(outcome.measureId), MeasureOutcomeDoc.Instrument,
            outcome.result, MeasureConfidence, placement?.OwnerAccount, placement?.AreaPath);
    }

    private static string Capital(string text) =>
        text.Length == 0 ? text : char.ToUpper(text[0], CultureInfo.InvariantCulture) + text[1..];
}

/// <summary>What the hub writes on a Finding work item. HTML, like every comment.</summary>
public static class FindingComments
{
    public static string Replaced(string newRunId, string oldRunId) =>
        string.Join("<br>",
            $"Gatehouse closed this finding. A newer assessment of this system ended (run {WebUtility.HtmlEncode(newRunId)}), " +
            $"and this finding is from {(oldRunId.Length > 0 ? "run " + WebUtility.HtmlEncode(oldRunId) : "an earlier one")}.",
            "What the new assessment found is in its own Finding work items under the same card. " +
            "Nothing here was judged again: the record of the earlier run keeps this finding as it was.");

    public static string Recorded(RunRecord run, OverrideDoc reviewed)
    {
        var approved = run.decision!;
        return string.Join("<br>",
            $"Gatehouse recorded this reviewed result. {Name(reviewed.by)} gave the result {WebUtility.HtmlEncode(reviewed.to)} " +
            $"where the assessment gave {WebUtility.HtmlEncode(reviewed.from)}." +
            (reviewed.ReasonByAnother() ? $" {Name(reviewed.reasonBy)} last saved the reason." : ""),
            $"{Name(approved.by)} approved the assessment of run {run.id} with it, on {When(approved.at)}. " +
            $"The approval covers this work item as it stood at revision {reviewed.itemRevision}.",
            "A change made here after that is not part of the approval.");
    }

    private static string Name(RequestedByDoc? by) => WebUtility.HtmlEncode(by?.name ?? by?.id ?? "A person");

    private static string When(DateTimeOffset at) => at.UtcDateTime.ToString("d MMMM yyyy HH:mm", CultureInfo.InvariantCulture) + " UTC";
}

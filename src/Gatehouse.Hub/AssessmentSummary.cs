using System.Globalization;
using System.Net;
using Gatehouse.Core;

namespace Gatehouse.Hub;

/// <summary>
/// The card's summary comment: counts first, grouped by result, so the "not applicable"
/// noise of prose chunks stays readable (spoke-design decision 7), then the findings that
/// need a reviewer's eyes, each with its proof. Written as HTML because System.History is an
/// HTML field.
///
/// The proof (10 Nov 2026; essential outcome 4C, and item 5 of the review of 7 November: "the
/// reviewer cannot see the proof"). A reviewer approves the assessment on the card, so the card
/// must show what each finding rests on: the requirement as a link to the instrument, the words
/// of the registration the finding quotes, and the reason. The findings that are met get the
/// same, in their own list: a met is a claim, and the gradings of 10 November showed that most
/// wrong results at high confidence were a met. The link is the citation the code attached to
/// the chunk, never something the model wrote, and only an https one becomes a link. Every
/// word that came from the model is encoded, so it can never write HTML on the card. Long texts
/// are cut at a word; the evidence file holds them in full.
/// </summary>
public static class AssessmentSummary
{
    public const int AttentionLines = 15;

    /// <summary>How many met findings the comment lists with their proof.</summary>
    public const int MetLines = 15;

    /// <summary>The longest quote and the longest reason the comment shows, in characters.</summary>
    public const int QuoteLength = 400;
    public const int ReasonLength = 500;

    /// <summary>The longest passage that is not word for word the comment shows, in characters.</summary>
    public const int PassageLength = 160;

    /// <summary>What ends a text that was cut.</summary>
    public const string CutMark = " ... (cut; the evidence file has it in full)";

    /// <summary>
    /// The line of a scope decision whose clauses were asked one at a time. Yes: every condition
    /// holds. No: which clause leaves the instrument out, and why. Unable to determine: which
    /// condition the registration leaves open, that the requirements were judged all the same,
    /// and what to do. A clause whose three askings did not agree is always named, so the
    /// reviewer sees that the scope check did not agree with itself.
    /// </summary>
    private static string ScopeByClauseLine(string instruments, ScopeDoc decision)
    {
        var clauses = decision.clauses ?? [];
        var split = clauses
            .Where(clause => clause.votes.Distinct(StringComparer.Ordinal).Count() > 1)
            .Select(clause => $"{WebUtility.HtmlEncode(clause.Label())} was answered {WebUtility.HtmlEncode(string.Join(", ", clause.votes))}")
            .ToArray();
        var notAgreed = split.Length == 0 ? "" : $" The scope check did not agree with itself: {string.Join("; ", split)}. Please check.";
        var by = clauses.FirstOrDefault(clause => clause.id == decision.decidedBy);
        var decided = by is null ? "" : $"{WebUtility.HtmlEncode(by.Label())}: ";
        return decision.applies switch
        {
            ScopeAnswers.Yes =>
                $"Scope: {instruments}: covers this system ({decision.confidence}). Each condition of scope is met and no exclusion holds." + notAgreed,
            ScopeAnswers.No =>
                $"Scope: {instruments}: does not cover this system ({decision.confidence}), so its requirements were not judged. " +
                decided + WebUtility.HtmlEncode(decision.explanation) + notAgreed,
            _ =>
                $"Scope: {instruments}: the registration leaves open whether it covers this system. Its requirements were judged all the same, so nothing is hidden. " +
                decided + WebUtility.HtmlEncode(decision.explanation) + " Add the missing fact to the registration and assess again." + notAgreed,
        };
    }

    /// <summary>What the card says, after the summary, when it was not in Drafting any more at the
    /// end of its assessment: nobody has the findings in front of them, and what to do.</summary>
    public static string NotShown(string runId, string foundIn, FindingItemsDoc? findingItems = null)
    {
        var lines = new List<string>
        {
            $"This assessment is not in front of a reviewer. The card was in {WebUtility.HtmlEncode(foundIn)} when run " +
            $"{WebUtility.HtmlEncode(runId)} ended: it was moved while Gatehouse assessed it, and Gatehouse moves a card to " +
            $"{AzureDevOpsWorkItemGate.AwaitingApproval} only from {AzureDevOpsWorkItemGate.Drafting}.",
            "The findings above are kept with the run. They cannot be approved.",
        };
        if (findingItems is { onBoard: true, items.Count: > 0 })
        {
            // The work items were made before the card was found elsewhere. They say what this
            // assessment found, and nothing reads a reviewed result on them.
            lines.Add(
                $"Its Finding work items ({WorkItems(findingItems.items.Select(item => item.workItemId))}) stay under this card: they are what this " +
                "assessment found. A reviewed result on them is not read, because this run cannot be approved. The next assessment closes them.");
        }

        lines.Add($"To assess this system again, move the card to {AzureDevOpsWorkItemGate.Drafting}.");
        return string.Join("<br>", lines);
    }

    /// <summary>
    /// The note for a run whose card was sent for an assessment again while the run was judging
    /// (finding F27, 12 Nov 2026). The run shows nothing, and the note says which assessment a
    /// reviewer decides on. When the card was sent again while the summary and the Finding work
    /// items of this run were being written, they are on the card, and the note says what
    /// becomes of them.
    /// </summary>
    public static string SentAgain(string runId, int startedAt, int sentAgainAt, FindingItemsDoc? findingItems = null, bool written = false)
    {
        var lines = new List<string>
        {
            $"This assessment is not in front of a reviewer. Run {WebUtility.HtmlEncode(runId)} assessed the card as it stood at revision " +
            $"{startedAt}, and the card was moved to {AzureDevOpsWorkItemGate.Drafting} again at revision {sentAgainAt} while Gatehouse was " +
            $"assessing it. The assessment of revision {sentAgainAt} is the one a reviewer decides on.",
            written
                ? "The findings above are kept with the run. They cannot be approved."
                : "What this run found is kept with the run and is not shown here. It cannot be approved.",
        };
        if (findingItems is { onBoard: true, items.Count: > 0 })
        {
            lines.Add(
                $"Its Finding work items ({WorkItems(findingItems.items.Select(item => item.workItemId))}) stay under this card until the " +
                "assessment of the later revision closes them. A reviewed result on them is not read, because this run cannot be approved.");
        }

        lines.Add(
            $"Nothing is to do for this run. If no assessment of revision {sentAgainAt} follows on this card, move the card to " +
            $"{DecisionDesk.StateNew} and to {AzureDevOpsWorkItemGate.Drafting} again.");
        return string.Join("<br>", lines);
    }

    /// <summary>
    /// What the card says when its assessment did not end (18 Nov 2026): the work message of
    /// the run failed on its last delivery, and nothing tries it again. The note says that the
    /// assessment stopped, how many times it was tried and what happened at the last try, in
    /// words the hub made from the kind of the error (FailureDesk.AtTheLastTry): no text of the
    /// error and nothing of the registration is in it. Then it says what the owner does. A card
    /// is sent for an assessment when it comes into Drafting, from any state, so a move to New
    /// and then to Drafting starts a new one, wherever the card stands. The hub wrote the note
    /// and says so: no person did. It does not move the card. When the run had made Finding
    /// work items before it stopped, the note says what becomes of them.
    /// </summary>
    public static string DidNotEnd(string runId, int tries, string atTheLastTry, FindingItemsDoc? findingItems = null)
    {
        var lines = new List<string>
        {
            "The assessment of this system stopped before it ended, so no reviewer has an assessment in front of them. " +
            $"Gatehouse tried run {WebUtility.HtmlEncode(runId)} {tries} times, and at the last try {WebUtility.HtmlEncode(atTheLastTry)}.",
            "Nothing was approved or rejected, and Gatehouse did not move this card.",
        };
        if (findingItems is { onBoard: true, items.Count: > 0 })
        {
            lines.Add(
                $"Its Finding work items ({WorkItems(findingItems.items.Select(item => item.workItemId))}) stay under this card: they are what this " +
                "assessment had found when it stopped. A reviewed result on them is not read, because this run cannot be approved. " +
                "The next assessment closes them.");
        }

        lines.Add(
            $"To start a new assessment, move this card to {DecisionDesk.StateNew} and then to {AzureDevOpsWorkItemGate.Drafting}. " +
            "Gatehouse does not start one by itself.");
        lines.Add(
            "If the new assessment stops the same way, tell the person who operates Gatehouse and name this run: " +
            "the log of Gatehouse holds the error.");
        lines.Add("Gatehouse wrote this note itself, as a system. No person wrote it.");
        return string.Join("<br>", lines);
    }

    public static string Build(
        string runId, string promptVersion, string snapshotId, string evidenceBlob, IReadOnlyList<FindingDoc> findings, int revision,
        (IReadOnlyList<string> Fields, string Tag)? released = null,
        IReadOnlyList<ScopeDoc>? scope = null,
        string? approvalHash = null,
        FindingItemsDoc? findingItems = null,
        IReadOnlyList<ArtefactDoc>? artefacts = null,
        MeasuresDoc? measures = null,
        IReadOnlyList<AttestationDoc>? attestations = null)
    {
        var lines = new List<string>
        {
            $"Gatehouse assessed this system: {findings.Count} requirement(s) across " +
            $"{findings.Select(f => f.instrument).Distinct().Count()} instrument(s). " +
            $"Run {runId}, prompt {promptVersion}, snapshot {snapshotId}.",
            "Overall: " + Counts(findings) + ".",
        };

        foreach (var instrument in findings.GroupBy(f => f.instrument).OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            lines.Add($"{WebUtility.HtmlEncode(instrument.Key)}: {Counts([.. instrument], skipZero: true)}.");
        }

        // Scope first: which instruments cover this system, and why not when one does not.
        foreach (var decision in scope ?? [])
        {
            var instruments = WebUtility.HtmlEncode(string.Join(" and ", decision.instruments));
            if (decision.clauses is not null)
            {
                lines.Add(ScopeByClauseLine(instruments, decision));
                continue;
            }

            // Votes that do not agree are always shown, whatever the result: the reviewer must
            // see that the scope check did not agree with itself.
            var votes = decision.votes ?? [];
            var asked = votes.Distinct(StringComparer.Ordinal).Count() > 1
                ? $"The scope check was asked {votes.Count} times and answered {WebUtility.HtmlEncode(string.Join(", ", votes))}"
                : null;
            lines.Add(decision.applies switch
            {
                ScopeAnswers.Yes when asked is not null =>
                    $"Scope: {instruments}: treated as covering this system. {asked}, so every requirement was judged. " +
                    "Please check that this instrument covers the system.",
                ScopeAnswers.Yes when decision.adjustedBecause is not null && decision.explanation == AssessmentSpoke.ScopeNotDecided =>
                    $"Scope: {instruments}: the scope check gave no valid answer, so every requirement was judged. Please check that this instrument covers the system.",
                ScopeAnswers.Yes => $"Scope: {instruments}: covers this system ({decision.confidence}).",
                ScopeAnswers.No =>
                    $"Scope: {instruments}: does not cover this system ({decision.confidence}), so its requirements were not judged. {WebUtility.HtmlEncode(decision.explanation)}",
                _ =>
                    $"Scope: {instruments}: could not be decided from the registration, so its requirements were not judged. " +
                    (asked is null ? "" : asked + ". ") + WebUtility.HtmlEncode(decision.explanation),
            });
        }

        // A quote that is the words of no source comes before every list (finding F32): the
        // reviewer holds it against its source first, whatever the result of the finding is.
        var notTheWords = findings.Where(f => f.notWordForWord is { Count: > 0 }).ToArray();
        if (notTheWords.Length > 0)
        {
            lines.Add(
                $"{notTheWords.Length} finding(s) quote a passage that is not word for word in the registration or in a file that was read. " +
                "Gatehouse changed no result for it. Hold each quote against its source before you decide:" +
                "<ul>" + string.Concat(notTheWords.Take(AttentionLines).Select(f =>
                    $"<li>{WebUtility.HtmlEncode($"{f.instrument}: {WithoutInstrument(f)}")}: " +
                    WebUtility.HtmlEncode(string.Join("; ", f.notWordForWord!.Select(passage => $"\"{Shorten(passage, PassageLength)}\""))) + "</li>")) + "</ul>" +
                (notTheWords.Length > AttentionLines ? $"...and {notTheWords.Length - AttentionLines} more." : ""));
        }

        var attention = AttentionOrder(findings);
        if (attention.Count > 0)
        {
            lines.Add("Needs your eyes first:" + ProofList(attention.Take(AttentionLines))
                + (attention.Count > AttentionLines ? $"...and {attention.Count - AttentionLines} more." : ""));
        }

        var met = MetOrder(findings);
        if (met.Count > 0)
        {
            lines.Add($"Met, {met.Count} finding(s). A met is a claim: check each quote against its requirement." + ProofList(met.Take(MetLines))
                + (met.Count > MetLines ? $"...and {met.Count - MetLines} more." : ""));
        }

        var filtered = findings
            .Where(f => f.adjustedBecause?.StartsWith(AssessmentSpoke.ContentFilterAdjustment, StringComparison.Ordinal) == true)
            .ToArray();
        if (filtered.Length > 0)
        {
            lines.Add(
                $"{filtered.Length} requirement(s) were never judged: the model's content filter blocked the prompt, " +
                "so each is marked unable to determine for you to assess:");
            lines.AddRange(filtered.Take(AttentionLines).Select(f =>
                $"[{WebUtility.HtmlEncode(f.adjustedBecause!)}] {WebUtility.HtmlEncode(f.instrument)}: {WebUtility.HtmlEncode(f.title)}"));
        }

        if (released is { } release)
        {
            lines.Add(
                $"Prompt Shields flagged {WebUtility.HtmlEncode(string.Join(", ", release.Fields))}; a person released exactly " +
                $"this text with the tag {WebUtility.HtmlEncode(release.Tag)}, so the assessment went ahead.");
        }

        // The findings that need a person are work items of their own (11 Nov 2026).
        var reviewable = findingItems is { onBoard: true, items.Count: > 0 };
        if (reviewable)
        {
            lines.Add(
                $"{findingItems!.items.Count} finding(s) need a person. Each one is a Finding work item under this card " +
                $"({WorkItems(findingItems.items.Select(item => item.workItemId))}), with the requirement, the proof and the reason." +
                (findingItems.closed.Count > 0
                    ? $" {findingItems.closed.Count} Finding work item(s) of earlier assessments of this system were closed: this assessment took their place."
                    : ""));
        }
        else if (findingItems is { onBoard: false })
        {
            lines.Add(
                $"This project has no {AzureDevOpsWorkItemGate.FindingType} work item type, so no finding is a work item: " +
                "the findings are in this comment and in the evidence file.");
        }

        // Says what the AI read, so nobody expects a comment to change a finding (decisions, 6 Nov 2026).
        lines.Add(
            $"This run read the registration fields of revision {revision} only. Comments on this card are never sent to the AI: " +
            "to change a finding, edit the registration and move the card back to Drafting, or explain your decision in a comment." +
            (reviewable
                ? " To give one finding another result yourself, set Reviewed Result and Override Reason on its Finding work item before you approve: " +
                  "the approval then covers that finding with your result, and the record names you. The reason is never sent to the AI."
                : ""));
        lines.Add(
            "Review the findings and set the state to Approved or Rejected. " +
            $"Full findings: {WebUtility.HtmlEncode(evidenceBlob)}; run record {runId} in Cosmos runs.");
        if (artefacts is not null)
        {
            lines.Add(Files(artefacts));
        }

        if (measures is not null)
        {
            lines.Add(Measures(measures));
        }

        if (attestations is { Count: > 0 })
        {
            lines.Add(Attestations(attestations, findings));
        }

        if (approvalHash is not null)
        {
            // What an approval is, said before it is given (essential outcome 5).
            lines.Add(
                "An approval counts only from Awaiting approval. It binds to these findings and to the registration as it was assessed " +
                (artefacts is null ? "" : "and to the files attached to the card ") +
                $"(approval hash {approvalHash}). If the registration is edited first, " +
                (artefacts is null ? "" : "or a file is added, replaced or taken away, ") +
                "the approval does not count: " +
                "Gatehouse moves the card back to New, and a move to Drafting starts a new assessment.");
        }

        return string.Join("<br>", lines);
    }

    /// <summary>How many files the comment lists. The run record names every one.</summary>
    public const int FileLines = 20;

    /// <summary>The files attached to the card when it was assessed (essential outcome 4D): for
    /// each one its name, its size, who attached it and when, and the start of the hash of the
    /// copy the hub keeps, or why there is no copy. A name and a person are text from outside,
    /// so they are encoded. The comment a person wrote beside a file is not repeated here.</summary>
    public static string Files(IReadOnlyList<ArtefactDoc> artefacts)
    {
        if (artefacts.Count == 0)
        {
            return "No file was attached to this card when it was assessed.";
        }

        var kept = artefacts.Count(artefact => artefact.notCollected is null);
        var items = artefacts.Take(FileLines).Select(artefact =>
        {
            // The hub attaches a file only when it came through the results door: the card then
            // says that, and not that a person attached it.
            var who = artefact.attachedBy?.name is { Length: > 0 } name
                ? (string.Equals(name, HubAudit.Actor, StringComparison.OrdinalIgnoreCase)
                    ? "sent through the results door by a system, and attached by Gatehouse"
                    : $"attached by {WebUtility.HtmlEncode(name)}")
                : "the history of the card does not say who attached it";
            var when = artefact.attachedAt is { } at ? $" on {at.UtcDateTime.ToString("d MMM yyyy, HH:mm", CultureInfo.InvariantCulture)} UTC" : "";
            var size = artefact.size is { } bytes ? $", {bytes.ToString("N0", CultureInfo.InvariantCulture)} bytes" : "";
            var copy = artefact.notCollected is null
                ? $"SHA-256 {artefact.sha256![..12]}"
                : $"no copy was kept: {WebUtility.HtmlEncode(artefact.notCollected)}";
            // A prompt that reads files says for each file whether the judge was given its text.
            var asEvidence = artefact.read switch
            {
                true => "; read as evidence" + EvidenceFiles.WhatWasRead(artefact.name),
                false => $"; not read as evidence: {WebUtility.HtmlEncode(artefact.notRead ?? "the record does not say why")}",
                null => "",
            };
            return $"<li>{WebUtility.HtmlEncode(artefact.name.Length == 0 ? "(a file without a name)" : artefact.name)}{size}, {who}{when}; {copy}{asEvidence}</li>";
        });
        var readsFiles = artefacts.Any(artefact => artefact.read is not null);
        var readCount = artefacts.Count(artefact => artefact.read == true);
        var whatWasRead = !readsFiles
            ? "The findings above do not read them yet."
            : readCount == 0
                ? "The judge read none of them as evidence: each line says why."
                : $"The judge read the text of {readCount} of them as evidence, after the same scan as the registration. " +
                  "A finding that quotes a file names it. The scope was decided from the registration alone.";
        return
            $"{artefacts.Count} file(s) were attached to this card when it was assessed. " +
            $"Gatehouse keeps a copy of {kept} of them, each under the hash of its content. {whatWasRead}" +
            "<ul>" + string.Concat(items) + "</ul>" +
            (artefacts.Count > FileLines ? $"The run record names the other {artefacts.Count - FileLines}." : "");
    }

    /// <summary>How many attestations the comment lists. The run record names every one.</summary>
    public const int AttestationLines = 10;

    /// <summary>The attestations among the files of the card (essential outcome 4D): for each
    /// one that counts, the requirement with the result the assessment gave it, who attests and
    /// when, the statement, and the last day it holds; for each one that does not count, the
    /// file and the reason. It says that the AI did not read them and that none changed a
    /// result. A statement, a person and the name of a file are text from outside, so they are
    /// encoded.</summary>
    public static string Attestations(IReadOnlyList<AttestationDoc> attestations, IReadOnlyList<FindingDoc> findings)
    {
        var counted = attestations.Count(attestation => attestation.notCounted is null);
        var items = attestations.Take(AttestationLines).Select(attestation =>
        {
            var file = WebUtility.HtmlEncode(attestation.name.Length == 0 ? "(a file without a name)" : attestation.name);
            if (attestation.notCounted is not null)
            {
                return $"<li>{file}: does not count. {WebUtility.HtmlEncode(attestation.notCounted)}</li>";
            }

            var about = findings.FirstOrDefault(finding => finding.findingId == attestation.findingId) is { } finding
                ? $"{WebUtility.HtmlEncode(finding.instrument)}: {WebUtility.HtmlEncode(finding.title)} ({WebUtility.HtmlEncode(finding.result)})"
                : WebUtility.HtmlEncode(attestation.requirement ?? "");
            var who = attestation.by?.name is { Length: > 0 } name ? WebUtility.HtmlEncode(name) : "a person the card names by id only";
            var when = attestation.at is { } at ? $" on {at.UtcDateTime.ToString("d MMM yyyy, HH:mm", CultureInfo.InvariantCulture)} UTC" : "";
            return
                $"<li>{about}. Attested by {who}{when}: &quot;{WebUtility.HtmlEncode(attestation.statement ?? "")}&quot; " +
                $"It holds until {WebUtility.HtmlEncode(attestation.validUntil ?? "")}. From {file}.</li>";
        });
        return
            $"{attestations.Count} attestation(s) are on this card, and {counted} counted. " +
            "An attestation is the word of the person who attached it, about one requirement. " +
            "The AI did not read it, and no result above was changed by it. " +
            "A reviewer who accepts one gives the finding another result, with the reason, on its Finding work item." +
            "<ul>" + string.Concat(items) + "</ul>" +
            (attestations.Count > AttestationLines ? $"The run record names the other {attestations.Count - AttestationLines}." : "");
    }

    /// <summary>How many measures the comment lists. The run record holds every one.</summary>
    public const int MeasureLines = 20;

    /// <summary>The measures of the organization for this system (essential outcome 6): how many
    /// are for it and what they came to, then each one with its numbers and the file they came
    /// from, the ones that need a person first. Then what was wrong with a results file, a
    /// measure a file reports that nobody defined, and a file of measures/ that is not a
    /// measure. Nothing is left unsaid. Every text of a file or a person is encoded.</summary>
    public static string Measures(MeasuresDoc measures)
    {
        var lines = new List<string>();
        var applies = measures.outcomes.Where(outcome => outcome.result != FindingResults.NotApplicable).ToArray();
        if (measures.outcomes.Count == 0)
        {
            lines.Add("The organization has defined no measure, so none was held against this system.");
        }
        else
        {
            int Count(string result) => applies.Count(outcome => outcome.result == result);
            var listed = applies
                .OrderBy(outcome => outcome.result switch { FindingResults.NotMet => 0, FindingResults.UnableToDetermine => 1, _ => 2 })
                .ThenBy(outcome => outcome.measureId, StringComparer.Ordinal)
                .ToArray();
            lines.Add(
                $"Measures of the organization ({WebUtility.HtmlEncode(measures.catalogId)}): {applies.Length} of {measures.outcomes.Count} are for this system: " +
                $"{Count(FindingResults.Met)} met, {Count(FindingResults.NotMet)} not met, {Count(FindingResults.UnableToDetermine)} could not be determined. " +
                "Gatehouse held each one against the results files on this card, in code: no AI took part." +
                (listed.Length == 0
                    ? ""
                    : "<ul>" + string.Concat(listed.Take(MeasureLines).Select(outcome =>
                        $"<li>{WebUtility.HtmlEncode(Capital(outcome.result))}: {WebUtility.HtmlEncode(outcome.title)} " +
                        $"({WebUtility.HtmlEncode(outcome.kind)}, {WebUtility.HtmlEncode(outcome.criterion)}). {WebUtility.HtmlEncode(outcome.why)}" +
                        (outcome.fileName is null
                            ? ""
                            : $" From {WebUtility.HtmlEncode(outcome.fileName)}" +
                              (outcome.providedBy?.name is { Length: > 0 } name
                                  ? (string.Equals(name, HubAudit.Actor, StringComparison.OrdinalIgnoreCase)
                                      ? ", sent through the results door by a system"
                                      : $", attached by {WebUtility.HtmlEncode(name)}")
                                  : "") + ".") +
                        "</li>")) + "</ul>" +
                      (listed.Length > MeasureLines ? $"The run record holds the other {listed.Length - MeasureLines}." : "")));
        }

        foreach (var file in measures.files.Where(file => file.notRead is not null))
        {
            lines.Add($"The results file {WebUtility.HtmlEncode(file.name)} was not read. {WebUtility.HtmlEncode(file.notRead)}");
        }

        foreach (var file in measures.files.Where(file => file.unknown is { Count: > 0 }))
        {
            lines.Add(
                $"The results file {WebUtility.HtmlEncode(file.name)} reports {file.unknown!.Count} measure(s) the organization has not defined: " +
                $"{WebUtility.HtmlEncode(string.Join(", ", file.unknown))}. They were not held against anything.");
        }

        if (measures.unreadable is { Count: > 0 } unreadable)
        {
            lines.Add(
                $"{unreadable.Count} file(s) under measures/ are not a measure and were left out: " +
                $"{WebUtility.HtmlEncode(string.Join(" ", unreadable))}");
        }

        return string.Join("<br>", lines);
    }

    private static string Capital(string text) =>
        text.Length == 0 ? text : char.ToUpper(text[0], CultureInfo.InvariantCulture) + text[1..];

    /// <summary>The comment when the guardrail stops a run: which fields, what happens now, what
    /// to do. Never the flagged text itself; the person reads it on the card.</summary>
    public static string StoppedAtGuardrail(string runId, IReadOnlyList<string> flaggedFields, string releaseTag) =>
        string.Join("<br>",
            $"Gatehouse stopped before assessing this system. Prompt Shields flagged text that may be " +
            $"hidden instructions to the AI, in: {WebUtility.HtmlEncode(string.Join(", ", flaggedFields))}.",
            "No model saw the registration, and no finding was made. Run " + runId + " is waiting for a person.",
            "Please check that text. If it is fine as written, add the tag " + WebUtility.HtmlEncode(releaseTag) +
            " to this card, then move it to New and back to Drafting: the assessment goes ahead and the record keeps your release.",
            "If it is not fine, edit the registration first. The tag releases exactly the text that was checked, " +
            "so any edit needs a new check.");

    /// <summary>The comment when the card cannot be assessed as written, with what to fix.</summary>
    public static string CannotAssess(string runId, string why) =>
        string.Join("<br>",
            "Gatehouse cannot assess this system as written. " + WebUtility.HtmlEncode(why),
            "No model was called. Run " + runId + " is waiting for a person: fix the card, then move it to New and back to Drafting.");

    /// <summary>
    /// The findings that need a reviewer, in the order the card shows them: not met before
    /// partially met, high confidence before medium before low, and inside each of those tiers
    /// one finding per instrument in turn. Until 9 Nov 2026 the list kept the instrument order
    /// and was cut at 15 lines, so on card 4's run of 5 November thirteen AI Strategy lines
    /// filled it and the three Directive on ADM findings that name the contradiction fell under
    /// "...and 5 more" (findings list, F1). The cut stays; what it can hide is now the least
    /// severe finding of the instrument with the most lines.
    /// </summary>
    public static IReadOnlyList<FindingDoc> AttentionOrder(IReadOnlyList<FindingDoc> findings) =>
        findings
            .Where(f => f.result is FindingResults.NotMet or FindingResults.PartiallyMet)
            .GroupBy(f => (Result: f.result == FindingResults.NotMet ? 0 : 1, Confidence: ConfidenceRank(f.confidence)))
            .OrderBy(tier => tier.Key.Result)
            .ThenBy(tier => tier.Key.Confidence)
            .SelectMany(tier => InTurn(tier
                .GroupBy(f => f.instrument, StringComparer.Ordinal)
                .OrderBy(instrument => instrument.Key, StringComparer.Ordinal)
                .Select(instrument => instrument.OrderBy(f => f.requirementId, StringComparer.Ordinal).ToArray())
                .ToArray()))
            .ToArray();

    /// <summary>The met findings in the order the card shows them: high confidence first,
    /// because that is the claim the hub presents as settled, and inside each level one finding
    /// per instrument in turn.</summary>
    public static IReadOnlyList<FindingDoc> MetOrder(IReadOnlyList<FindingDoc> findings) =>
        findings
            .Where(f => f.result == FindingResults.Met)
            .GroupBy(f => ConfidenceRank(f.confidence))
            .OrderBy(level => level.Key)
            .SelectMany(level => InTurn(level
                .GroupBy(f => f.instrument, StringComparer.Ordinal)
                .OrderBy(instrument => instrument.Key, StringComparer.Ordinal)
                .Select(instrument => instrument.OrderBy(f => f.requirementId, StringComparer.Ordinal).ToArray())
                .ToArray()))
            .ToArray();

    /// <summary>Work item ids as a person reads them: one, a few, or the first to the last when
    /// they follow each other, as the ones the hub makes in one pass do.</summary>
    public static string WorkItems(IEnumerable<long> ids)
    {
        var sorted = ids.Distinct().Order().ToArray();
        return sorted.Length switch
        {
            0 => "none",
            1 => $"work item {sorted[0]}",
            _ when sorted[^1] - sorted[0] == sorted.Length - 1 => $"work items {sorted[0]} to {sorted[^1]}",
            _ => "work items " + string.Join(", ", sorted),
        };
    }

    private static string ProofList(IEnumerable<FindingDoc> findings) =>
        "<ul>" + string.Concat(findings.Select(Proof)) + "</ul>";

    /// <summary>What a finding says when it quotes a passage that is the words of no source
    /// (finding F32), as one line of HTML, or null when every quote is word for word. The
    /// same line stands in the comment of the card and on the Finding work item, so that a
    /// reviewer holds that quote against its source before deciding.</summary>
    public static string? NotWordForWord(FindingDoc finding)
    {
        if (finding.notWordForWord is not { Count: > 0 } passages)
        {
            return null;
        }

        var quoted = string.Join("; ", passages.Select(passage => $"\"{Shorten(passage, PassageLength)}\""));
        return "Not word for word in the registration or in a file that was read: " + WebUtility.HtmlEncode(quoted) +
               ". Hold " + (passages.Count == 1 ? "this quote" : "these quotes") + " against the source before you decide.";
    }

    /// <summary>One finding with what it rests on: result and confidence, the requirement as a
    /// link, the quote, the reason, and why the hub changed the confidence when it did.</summary>
    private static string Proof(FindingDoc finding)
    {
        var where = WebUtility.HtmlEncode($"{finding.instrument}: {WithoutInstrument(finding)}");
        var parts = new List<string>
        {
            $"<b>{WebUtility.HtmlEncode(finding.result)}</b> ({WebUtility.HtmlEncode(finding.confidence)} confidence): " +
            (IsHttps(finding.citation) ? $"<a href=\"{WebUtility.HtmlEncode(finding.citation)}\">{where}</a>" : where),
            string.IsNullOrWhiteSpace(finding.evidence)
                ? "No quote from the registration."
                : "Quote: " + WebUtility.HtmlEncode(Shorten(finding.evidence, QuoteLength)),
        };
        if (finding.quotedFrom is { Count: > 0 } sources)
        {
            parts.Add("Quoted from: " + WebUtility.HtmlEncode(string.Join("; ", sources)));
        }

        if (!string.IsNullOrWhiteSpace(finding.explanation))
        {
            parts.Add("Why: " + WebUtility.HtmlEncode(Shorten(finding.explanation, ReasonLength)));
        }

        if (!string.IsNullOrWhiteSpace(finding.adjustedBecause))
        {
            parts.Add("Confidence set by Gatehouse: " + WebUtility.HtmlEncode(Shorten(finding.adjustedBecause, ReasonLength)));
        }

        return "<li>" + string.Join("<br>", parts) + "</li>";
    }

    /// <summary>The heading path of the requirement without the instrument's name in front, so
    /// the line names the instrument once.</summary>
    private static string WithoutInstrument(FindingDoc finding)
    {
        var prefix = finding.instrument + " > ";
        return finding.title.StartsWith(prefix, StringComparison.Ordinal) ? finding.title[prefix.Length..] : finding.title;
    }

    /// <summary>A citation becomes a link only when it is an absolute https address. The
    /// citations come from the standards database, not from a model; this holds anyway.</summary>
    private static bool IsHttps(string? citation) =>
        Uri.TryCreate(citation, UriKind.Absolute, out var address) && address.Scheme == Uri.UriSchemeHttps;

    /// <summary>One line of text, cut at a word when it is longer than the comment shows.</summary>
    private static string Shorten(string text, int longest)
    {
        var line = string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (line.Length <= longest)
        {
            return line;
        }

        var cut = line.LastIndexOf(' ', longest);
        return line[..(cut > 0 ? cut : longest)] + CutMark;
    }

    private static int ConfidenceRank(string confidence) => confidence switch
    {
        ConfidenceLevels.High => 0,
        ConfidenceLevels.Medium => 1,
        _ => 2,
    };

    /// <summary>The first of each group, then the second of each, and so on.</summary>
    private static IEnumerable<FindingDoc> InTurn(IReadOnlyList<FindingDoc[]> groups)
    {
        var longest = groups.Count == 0 ? 0 : groups.Max(group => group.Length);
        for (var position = 0; position < longest; position++)
        {
            foreach (var group in groups)
            {
                if (position < group.Length)
                {
                    yield return group[position];
                }
            }
        }
    }

    private static string Counts(IReadOnlyList<FindingDoc> findings, bool skipZero = false)
    {
        var parts = FindingResults.All
            .Select(result => (result, count: findings.Count(f => f.result == result)))
            .Where(pair => !skipZero || pair.count > 0)
            .Select(pair => $"{pair.result} {pair.count}");
        return string.Join(" · ", parts);
    }
}

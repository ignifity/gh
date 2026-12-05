using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Gatehouse.Core;
using Gatehouse.Standards;
using Microsoft.Extensions.Logging;

namespace Gatehouse.Hub;

/// <summary>Builds a fresh retrieval store per run, so the Entra token behind it is never
/// stale. The live factory fetches the token for <see cref="NpgsqlAssessmentStore.TokenAudience"/>.</summary>
public delegate Task<IAssessmentStore> AssessmentStoreFactory(CancellationToken cancellationToken);

public interface IAssessmentSpoke
{
    Task<HubResult> AssessAsync(RunRecord run, CancellationToken cancellationToken);
}

/// <summary>
/// The assessment spoke: one card, every published requirement of its frameworks at the
/// pinned snapshot, one finding per requirement (spoke-design, 5 Nov 2026). The spoke
/// proposes; this hub code is the only writer. Order of writes: findings on the run record
/// as they land, the evidence copy to Blob, usage on the record, then the summary comment,
/// then the card to Awaiting approval, and only then the run to DraftPendingApproval, so a
/// crash anywhere resumes from Drafting and redoes only idempotent steps. The card moves
/// only after every finding is persisted (gate semantics, decision 14).
///
/// On a snapshot whose chunks have reviewed roles the run goes by role (AssessmentPlan):
/// first one scope decision for each group of instruments that share scope clauses, saved on
/// the run record before any judging; an instrument the decision does not cover gets one
/// finding and none of its requirements is judged; then only the judge chunks are judged,
/// each with the detail attached to it and the definitions its text uses. A snapshot without
/// roles is judged chunk by chunk, as before. A prompt without a scope part makes no scope
/// decision.
///
/// An evaluation run (the run record carries an evaluation label) goes the same way up to the
/// evidence and stops there: it judges with the prompt version its record names, taken from
/// the prompt files in the image, against the snapshot its record names, and it never comments
/// on the card or moves it. That is how a new prompt or snapshot is graded before it goes live.
/// </summary>
public sealed class AssessmentSpoke(
    IRunStore runs,
    IWorkItemGate gate,
    IJudge judge,
    IEvidenceStore evidence,
    IPromptShield shield,
    AssessmentStoreFactory storeFactory,
    AssessmentPrompt prompt,
    HubOptions options,
    HubAudit audit,
    ILogger<AssessmentSpoke> logger,
    IReadOnlyDictionary<string, AssessmentPrompt>? prompts = null,
    RegisterEntries? entries = null,
    MeasureCatalog? measureCatalog = null,
    JudgeSet? judges = null,
    IDocumentReader? documents = null) : IAssessmentSpoke
{
    public const int MaxConcurrentJudgeCalls = 4;

    private static readonly JsonSerializerOptions EvidenceJson = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
    };

    public async Task<HubResult> AssessAsync(RunRecord run, CancellationToken cancellationToken)
    {
        var current = await runs.GetAsync(run.id, run.workItemId, cancellationToken) ?? run;
        if (current.state == RunState.Preparing.ToString())
        {
            await runs.TryMoveAsync(current.id, current.workItemId, RunState.Drafting, cancellationToken);
        }
        else if (current.state != RunState.Drafting.ToString())
        {
            return new HubResult(
                HubOutcome.Acknowledged,
                $"Run {current.id} is {current.state}; the redelivered event adds nothing.",
                current.id);
        }

        // Written on every pass, not only when the move happens on this pass: the id is
        // idempotent, so a resume after a crash between the move and this write fills the gap
        // instead of leaving the timeline without the step.
        await audit.RunStateChangedAsync(
            current, RunState.Preparing, RunState.Drafting, "the assessment spoke started judging.", cancellationToken);

        var snapshotId = current.snapshotId ?? options.AssessmentSnapshotId;

        // An evaluation run may name the judge it is asked of, in place of the judge the hub
        // serves with (essential outcome 3A): a deployment the operator named in the
        // configuration, so that a model is graded before it serves a card. A name the hub
        // cannot use judges nothing, so the run ends as Failed with the reason.
        var judgeAsked = current.evaluation?.judge;
        if (judgeAsked is not null && !(judges ?? JudgeSet.None).TryGet(judgeAsked, out _))
        {
            return await EndEvaluationAsync(current, (judges ?? JudgeSet.None).WhyNot(judgeAsked), cancellationToken);
        }

        // The model a record and its evidence name is the deployment that judges.
        var model = judgeAsked is not null
            ? (judges ?? JudgeSet.None).DeploymentOf(judgeAsked)!
            : current.model ?? options.AssessmentModel;

        // An evaluation run judges with the prompt its record names. A version that is not among
        // the prompt files cannot be judged at all, so the run ends as Failed with the reason:
        // retrying the message would never find the file.
        var isEvaluation = current.evaluation is not null;
        var promptInUse = prompt;
        if (isEvaluation && current.promptVersion != prompt.Version)
        {
            if (prompts is null || !prompts.TryGetValue(current.promptVersion, out var named))
            {
                return await EndEvaluationAsync(
                    current,
                    $"the prompt version {current.promptVersion} is not among the prompt files in this image.",
                    cancellationToken);
            }

            promptInUse = named;
        }

        // An evaluation run may name a register entry in place of a card. The registration is then
        // the entry's file in this image, and the board is never asked: there is no card. An entry
        // that is not among the files cannot be judged, so the run ends as Failed with the reason.
        Registration registration;
        if (current.evaluation?.entry is { } entryName)
        {
            if (entries is null || !entries.TryGet(entryName, out registration!))
            {
                return await EndEvaluationAsync(
                    current,
                    $"the register entry {entryName} is not among the register files in this image.",
                    cancellationToken);
            }
        }
        else
        {
            registration = await gate.GetRegistrationAsync(current.workItemId, current.revision, cancellationToken);
        }

        // The files a person attached to the card, as they stood at the revision that is assessed
        // (essential outcome 4D): each is copied into the evidence store under the hash of its
        // content, with who attached it. They are collected once, and a run that is resumed finds
        // them on its record. An evaluation run is about a prompt and keeps no file.
        IReadOnlyList<ArtefactDoc>? artefacts = null;
        if (!isEvaluation)
        {
            artefacts = current.artefacts;
            if (artefacts is null)
            {
                var collected = await new ArtefactDesk(gate, evidence).CollectAsync(current.workItemId, current.revision, cancellationToken);
                await runs.TryUpdateAsync(current.id, current.workItemId,
                    record => record.artefacts is null ? record with { artefacts = collected } : null,
                    cancellationToken);
                artefacts = collected;
            }

            // Said on every pass, under one key for the run, so the timeline holds it once: a pass
            // that was cut after the record was written and before the timeline is finished here.
            await audit.ArtefactsCollectedAsync(current, artefacts, cancellationToken);
        }

        // The files of the card, for a prompt that reads them as evidence (essential outcome 4D;
        // assessment-v15 on): the text files, and the text the hub takes out of a Word file and
        // of a PDF file. Each file says on the record whether it was read, and why not when it
        // was not. An evaluation run reads the files of its register entry by the same rules;
        // an entry is a test, so a file of it that is not read ends the run with the reason.
        IReadOnlyList<EvidenceFileInput> files = [];
        if (promptInUse.ReadsFiles)
        {
            if (isEvaluation)
            {
                if (current.evaluation?.entry is { } named && entries is not null)
                {
                    var (entryFiles, problem) = EvidenceFiles.OfEntry(entries.FilesOf(named));
                    if (problem is not null)
                    {
                        return await EndEvaluationAsync(current, problem, cancellationToken);
                    }

                    files = entryFiles;
                    if (files.Count > 0 && current.evaluation.files is null)
                    {
                        var namedFiles = files.Select(QuoteSources.File).ToArray();
                        await runs.TryUpdateAsync(current.id, current.workItemId,
                            record => record.evaluation is null || record.evaluation.files is not null
                                ? null
                                : record with { evaluation = record.evaluation with { files = namedFiles } },
                            cancellationToken);
                    }
                }
            }
            else if (artefacts is not null)
            {
                var (said, read) = await EvidenceFiles.ReadAsync(artefacts, evidence, cancellationToken, documents: documents);
                files = read;
                if (artefacts.Any(artefact => artefact.read is null))
                {
                    await runs.TryUpdateAsync(current.id, current.workItemId,
                        record => record.artefacts is not null && record.artefacts.All(artefact => artefact.read is not null)
                            ? null
                            : record with { artefacts = said },
                        cancellationToken);
                }

                artefacts = said;
            }
        }

        // The guardrail at the input point: everything people wrote is scanned for hidden
        // instructions before any of it reaches the judge, the text of each file that is read
        // among it. Fail closed: a scan that cannot run throws, and the message retries like any
        // other failure.
        var shieldVerdict = await shield.CheckAsync(
        [
            new UntrustedText("Title", registration.Title),
            new UntrustedText("Owner", registration.Owner),
            new UntrustedText("Intended use", registration.IntendedUse),
            new UntrustedText("Risk tier", registration.RiskTier),
            new UntrustedText("Frameworks", registration.Frameworks),
            new UntrustedText("Description", registration.Description),
            .. files.Select(file => new UntrustedText($"File {file.Name}", file.Text)),
        ], cancellationToken);
        string? releasedWith = null;
        if (shieldVerdict.AttackDetected)
        {
            // A person who checked the flagged text releases it with a tag that carries the
            // fingerprint of exactly that text, so any later edit needs a fresh review.
            var releaseTag = GuardrailRelease.Tag(shieldVerdict);
            if (!GuardrailRelease.IsReleased(registration.Tags, releaseTag))
            {
                return await StopAtGuardrailAsync(current, shieldVerdict, releaseTag, cancellationToken);
            }

            releasedWith = releaseTag;
            await audit.GuardrailReleasedAsync(current, shieldVerdict, releaseTag, cancellationToken);
        }
        else
        {
            await audit.GuardrailCheckedAsync(current, shieldVerdict, cancellationToken);
        }

        // The instruments a card may name are the ones the snapshot holds (essential outcome 4B):
        // the five of the floor, and what the organization indexed beside them.
        IReadOnlyList<string> indexed;
        try
        {
            indexed = await LoadInstrumentsAsync(snapshotId, cancellationToken);
        }
        catch (SnapshotNotFoundException noSnapshot) when (isEvaluation)
        {
            // The snapshot an evaluation names may not exist. That is the request's mistake and
            // no retry mends it, so the run ends with the reason instead of five deliveries.
            return await EndEvaluationAsync(current, noSnapshot.Message, cancellationToken);
        }

        // A frameworks field that names an instrument the standards do not hold is the person's
        // to fix: stop and say so on the card, instead of failing five deliveries in silence
        // (8 Nov 2026).
        if (!AssessmentScope.TryResolve(registration.Frameworks, indexed, out var scope, out var scopeProblem))
        {
            return await StopForPersonAsync(
                current,
                scopeProblem!,
                AssessmentSummary.CannotAssess(current.id, scopeProblem!),
                cancellationToken);
        }

        var chunks = await LoadChunksAsync(snapshotId, scope, cancellationToken);

        if (chunks.Count == 0 && isEvaluation)
        {
            return await EndEvaluationAsync(
                current,
                $"no published requirements exist for [{string.Join("; ", scope)}] at snapshot {snapshotId}.",
                cancellationToken);
        }

        if (chunks.Count == 0)
        {
            throw new InvalidOperationException(
                $"No published requirements exist for [{string.Join("; ", scope)}] at snapshot {snapshotId}. " +
                "An assessment against nothing must be loud, never an empty approval.");
        }

        // The registration's own words, the only corpus a verbatim quote can come from.
        var quoteCorpus = string.Join("\n",
            registration.Title, registration.Owner, registration.IntendedUse,
            registration.RiskTier, registration.Frameworks, registration.Description);
        var registrationInput = new RegistrationInput(
            registration.Title, registration.Owner, registration.IntendedUse,
            registration.RiskTier, registration.Frameworks, registration.Description);

        // A finding that is judged with files may quote a file too. The scope is decided from
        // the registration alone, so its quotes are held against the registration alone.
        var findingCorpus = files.Count == 0 ? quoteCorpus : string.Join("\n", files.Select(file => file.Text).Prepend(quoteCorpus));

        // What this run does with the chunks, decided from their reviewed roles. A snapshot
        // without roles gives the old plan: every chunk judged alone. One that does not fit
        // together stops here; for an evaluation that is the request's mistake.
        AssessmentPlan plan;
        try
        {
            plan = AssessmentPlan.Build(chunks);
        }
        catch (InvalidOperationException unusable) when (isEvaluation)
        {
            return await EndEvaluationAsync(current, unusable.Message, cancellationToken);
        }

        var alreadyPersisted = (current.findings ?? []).Select(f => f.findingId).ToHashSet(StringComparer.Ordinal);
        using var throttle = new SemaphoreSlim(MaxConcurrentJudgeCalls);
        using var writeLock = new SemaphoreSlim(1, 1);

        // Scope first: one decision for each group of instruments that share scope clauses. An
        // instrument the decision does not cover gets one finding, and none of its requirements
        // is judged. The decisions are few, so they are made one after the other.
        var decisions = new List<(ScopeGroup Group, ScopeDoc Decision)>();
        var notCovered = new HashSet<string>(StringComparer.Ordinal);
        var scopeFindingIds = new List<string>();
        if (plan.ByRole && promptInUse.HasScope)
        {
            foreach (var group in plan.ScopeGroups)
            {
                var decision = (current.scope ?? []).FirstOrDefault(saved => saved.id == ScopeId(current.id, group))
                    ?? await DecideScopeAsync(current, group, promptInUse, registrationInput, quoteCorpus, writeLock, cancellationToken);
                decisions.Add((group, decision));

                // Written on every pass, like the first state change: the id is idempotent, so a
                // resume after a crash between the save and this write fills the gap.
                await audit.ScopeDecidedAsync(current, decision, cancellationToken);
                if (decision.applies == ScopeAnswers.Yes)
                {
                    continue;
                }

                // No leaves the instrument out. Unable to determine did so too until the scope
                // was asked clause by clause; since then it says so in one finding, and the
                // requirements are judged all the same, so a missing fact hides nothing.
                foreach (var finding in ScopeFindings(current.id, group, decision))
                {
                    if (!decision.RequirementsJudged())
                    {
                        notCovered.Add(finding.instrument);
                    }

                    scopeFindingIds.Add(finding.requirementId);
                    if (!alreadyPersisted.Contains(finding.findingId))
                    {
                        await runs.TryUpdateAsync(current.id, current.workItemId,
                            record => (record.findings ?? []).Any(f => f.findingId == finding.findingId)
                                ? null
                                : record with { findings = [.. record.findings ?? [], finding] },
                            cancellationToken);
                    }
                }
            }
        }

        var toJudge = plan.Requirements.Where(requirement => !notCovered.Contains(requirement.Chunk.Document)).ToArray();
        var work = toJudge
            .Where(requirement => !alreadyPersisted.Contains(FindingId(current.id, requirement.Chunk.Id)))
            .Select(requirement => JudgeAndPersistAsync(
                current, requirement, promptInUse, registrationInput, findingCorpus, quoteCorpus, files, throttle, writeLock, cancellationToken))
            .ToArray();
        await Task.WhenAll(work);

        var finished = await runs.GetAsync(current.id, current.workItemId, cancellationToken)
            ?? throw new InvalidOperationException($"Run {current.id} disappeared while drafting.");
        var findings = (finished.findings ?? [])
            .OrderBy(f => f.instrument, StringComparer.Ordinal)
            .ThenBy(f => f.requirementId, StringComparer.Ordinal)
            .ToArray();

        var expected = toJudge.Select(requirement => requirement.Chunk.Id).Concat(scopeFindingIds).ToArray();
        var missing = expected.Where(id => findings.All(f => f.requirementId != id)).ToArray();
        if (missing.Length > 0)
        {
            throw new InvalidOperationException(
                $"{missing.Length} requirement(s) have no finding (first: {missing[0]}); the gate stays closed.");
        }

        // Every pass added its calls with its findings, so the record holds the true total.
        var totalUsage = finished.usage ?? UsageDoc.None;

        // The measures of the organization, held against the results files on the card (essential
        // outcome 6). It is arithmetic in the hub, after the judge and apart from it: a measure
        // that supports a requirement is for this system when that requirement was judged. Every
        // pass works it out again from the copies the hub keeps, so it gives the same answers.
        // An evaluation run is about a prompt: it has no card, no file and no measure.
        MeasuresDoc? measures = null;
        if (!isEvaluation)
        {
            var judged = toJudge
                .Select(requirement => MeasureEvaluation.RequirementName(requirement.Chunk.Id))
                .ToHashSet(StringComparer.Ordinal);
            measures = await new MeasureDesk(evidence, measureCatalog ?? MeasureCatalog.None, runs)
                .EvaluateAsync(current, registration, artefacts ?? [], judged, cancellationToken);
            await runs.TryUpdateAsync(current.id, current.workItemId, record => record with { measures = measures }, cancellationToken);
            await audit.MeasuresEvaluatedAsync(current, measures, cancellationToken);
        }

        // The attestations among the files of the card (essential outcome 4D): the word of a
        // person about one requirement. The hub reads them after the judge and apart from it.
        // No model reads one and none changes a result: each is shown where a reviewer decides.
        // Every pass works them out again, from the copies the hub keeps and from the card at
        // the revisions the files were attached, so it gives the same answers. An evaluation
        // run has no card and no file.
        IReadOnlyList<AttestationDoc>? attestations = null;
        if (!isEvaluation)
        {
            var findingOf = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var requirement in toJudge)
            {
                findingOf.TryAdd(requirement.Chunk.Id, FindingId(current.id, requirement.Chunk.Id));
            }

            attestations = await new AttestationDesk(gate, evidence)
                .ReadAsync(current, registration, artefacts ?? [], findingOf, cancellationToken);
            await runs.TryUpdateAsync(current.id, current.workItemId, record => record with { attestations = attestations }, cancellationToken);
            if (attestations.Count > 0)
            {
                await audit.AttestationsReadAsync(current, attestations, cancellationToken);
            }
        }

        var evidenceJson = JsonSerializer.Serialize(new
        {
            runId = current.id,
            workItemId = current.workItemId,
            // The revision that was read. A live run asks for the event's revision and gets it;
            // an evaluation run asks for the card as it stands and records what that was.
            revision = registration.Revision > 0 ? registration.Revision : current.revision,
            promptVersion = current.promptVersion,
            model,
            snapshotId,
            evaluation = current.evaluation?.label,
            // The register entry the run judged in place of a card, when it named one.
            entry = current.evaluation?.entry,
            // The files attached to the card, each with its hash, who attached it and where the
            // copy is. Null on an evaluation run, which collects none.
            artefacts,
            // The measures of the organization as this run held them against the results files of
            // the card, each with its numbers and the file they came from. Null on an evaluation run.
            measures,
            // The attestations among the files of the card: what each says, who attached it and
            // when, and whether it counts. Null on an evaluation run.
            attestations,
            // The files the judge was given as evidence, each named with the start of its hash:
            // the text files of the card that were read, or the files of the register entry.
            // Null for a prompt that reads no file.
            filesRead = promptInUse.ReadsFiles ? files.Select(QuoteSources.File).ToArray() : null,
            // The text of each of those files as the judge was given it, word for word and in
            // the same order: the text of a text file, and for a Word file or a PDF file the
            // text the hub took out of it, which stands nowhere else. Each with the count of its
            // characters and the SHA-256 of the text in UTF-8, so that another reading of the
            // same file can be held against this one. Null for a prompt that reads no file.
            fileTexts = promptInUse.ReadsFiles
                ? files.Select(file => new { file = QuoteSources.File(file), characters = file.Text.Length, sha256 = Hash(file.Text), text = file.Text }).ToArray()
                : null,
            registration,
            inputGuardrail = new
            {
                name = "Prompt Shields",
                apiVersion = ContentSafetyPromptShield.ApiVersion,
                attackDetected = shieldVerdict.AttackDetected,
                flaggedFields = shieldVerdict.FlaggedFields,
                releasedWithTag = releasedWith,
                documents = shieldVerdict.Documents,
                calls = shieldVerdict.Calls,
                inputSha256 = shieldVerdict.InputSha256,
            },
            // The scope decisions, each with the clauses and the definitions it was made from.
            scope = decisions.Select(made => new
            {
                made.Decision.id,
                made.Decision.instruments,
                made.Decision.applies,
                made.Decision.decidedBy,
                made.Decision.evidence,
                made.Decision.confidence,
                made.Decision.explanation,
                made.Decision.adjustedBecause,
                made.Decision.votes,
                // True when the requirements of these instruments were judged after the decision.
                judged = made.Decision.RequirementsJudged(),
                // Each clause with the kind people gave it: a gate covers, an exclusion leaves out.
                // When the clauses were asked one at a time, each has its own answer and votes,
                // and the detail that was read beside it.
                clauses = made.Group.Gates.Select(gate => new
                {
                    id = gate.Id,
                    version = gate.Version,
                    role = gate.Role,
                    title = gate.Title,
                    citation = gate.SourceUrl,
                    text = gate.Body,
                    attached = made.Group.AttachedTo(gate).Select(Read).ToArray(),
                    asked = made.Decision.clauses?.FirstOrDefault(clause => clause.id == gate.Id),
                }).ToArray(),
                definitions = made.Group.Definitions.Select(Read).ToArray(),
            }).ToArray(),
            findings,
            // What the judge read, word for word: each requirement as it stood in the pinned
            // snapshot, with the detail attached to it and the definitions sent with it. The
            // evidence file is then complete on its own, and a reviewer or the grader can check
            // a quote from a requirement without the standards database (F15).
            requirements = toJudge.Select(requirement => new
            {
                id = requirement.Chunk.Id,
                version = requirement.Chunk.Version,
                title = requirement.Chunk.Title,
                citation = requirement.Chunk.SourceUrl,
                text = requirement.Chunk.Body,
                attached = requirement.Attached.Select(Read).ToArray(),
                definitions = requirement.Definitions.Select(Read).ToArray(),
            }).ToArray(),
            usage = totalUsage,
        }, EvidenceJson);
        var evidenceSha256 = Hash(evidenceJson);
        var blobName = $"assessments/{current.id}-{evidenceSha256[..12]}.json";
        // Write once: a retried tail finds the same bytes under the same name and goes on. The
        // location is the blob URI, so the record names the evidence account too.
        var evidenceAt = await evidence.SaveAsync(blobName, evidenceJson, cancellationToken);

        // What an approval of this run will bind to: the registration as it was read, the
        // evidence file, the prompt and the snapshot. An evaluation run is never approved.
        var binding = isEvaluation ? null : ApprovalBinding.Of(current, registration, artefacts, evidenceAt, evidenceSha256, snapshotId);
        await runs.TryUpdateAsync(current.id, current.workItemId,
            record => record with { evidenceBlob = evidenceAt, model = model, snapshotId = snapshotId, binding = binding },
            cancellationToken);
        await audit.RunAssessedAsync(
            current, findings, totalUsage, snapshotId, model, evidenceAt, evidenceSha256, cancellationToken);

        if (isEvaluation)
        {
            // An evaluation run ends here: the record and the evidence are the result. No comment
            // and no move on the card, so what a reviewer sees there is still the live run.
            await runs.TryMoveAsync(current.id, current.workItemId, RunState.Evaluated, cancellationToken);
            await audit.RunStateChangedAsync(
                current, RunState.Drafting, RunState.Evaluated,
                $"an evaluation run ({current.evaluation!.label}) on prompt {current.promptVersion} at snapshot {snapshotId}: " +
                "the findings and the evidence are saved, and the card was not touched.",
                cancellationToken);
            logger.LogInformation(
                "Evaluation run {RunId} ({Label}): {Findings} finding(s), {Calls} judge call(s), {InputTokens} in / {OutputTokens} out tokens ({ReasoningTokens} of them reasoning), {Waits} rate limit wait(s).",
                current.id, current.evaluation.label, findings.Length,
                totalUsage.calls, totalUsage.inputTokens, totalUsage.outputTokens, totalUsage.reasoningTokens, totalUsage.rateLimitWaits);
            return new HubResult(
                HubOutcome.Assessed,
                $"Evaluation run {current.id}: {findings.Length} finding(s); work item {current.workItemId} was not touched.",
                current.id);
        }

        // A card that was sent for an assessment again while this run was judging has a later
        // assessment: under way, or about to start when its event arrives. That one is the one a
        // reviewer decides on, so this run shows nothing on the card: no Finding work item, no
        // summary and no move (finding F27, 12 Nov 2026). The history of the card decides, not
        // the clock of the hub. What was judged stays on the record and in the evidence file.
        if (await gate.SentAgainAfterAsync(current.workItemId, current.revision, cancellationToken) is { } sentAgainAt)
        {
            return await SentAgainAsync(current, sentAgainAt, findings.Length, evidenceAt, written: false, cancellationToken);
        }

        // Each finding that needs a person becomes a work item under the card, before the card
        // goes in front of a reviewer, so the reviewer finds them there (decision 27).
        var findingItems = await new FindingDesk(runs, gate, audit).EnsureAsync(current, findings, evidenceAt, cancellationToken, measures, attestations);

        var summary = AssessmentSummary.Build(
            current.id, current.promptVersion, snapshotId, evidenceAt, findings, current.revision,
            releasedWith is null ? null : (shieldVerdict.FlaggedFields, releasedWith),
            decisions.Select(made => made.Decision).ToArray(),
            binding?.approvalHash,
            findingItems,
            artefacts,
            measures,
            attestations);
        await gate.AddCommentAsync(current.workItemId, summary, cancellationToken);
        await audit.CardCommentedAsync(current, evidenceAt, cancellationToken);
        // The move is made for this run and for no other: the gate holds the history of the card
        // against the revision this run was started at, in the same step as the write. A card
        // that was sent again in the seconds the findings and the summary were written is not
        // moved either.
        var handover = await gate.MoveToAwaitingApprovalAsync(current.workItemId, current.revision, cancellationToken);
        if (handover.SentAgainAt is { } sentAgainLate)
        {
            return await SentAgainAsync(current, sentAgainLate, findings.Length, evidenceAt, written: true, cancellationToken);
        }

        if (handover.FoundIn is { } foundIn)
        {
            return await LeftDraftingAsync(current, foundIn, findings.Length, evidenceAt, findingItems, cancellationToken);
        }

        await audit.CardMovedToAwaitingApprovalAsync(current, findings.Length, evidenceAt, cancellationToken);
        await runs.TryMoveAsync(current.id, current.workItemId, RunState.DraftPendingApproval, cancellationToken);
        await audit.RunStateChangedAsync(
            current, RunState.Drafting, RunState.DraftPendingApproval,
            "every finding is saved and the card waits for a person.", cancellationToken);

        logger.LogInformation(
            "Run {RunId}: {Findings} finding(s) across {Instruments} instrument(s), {Calls} judge call(s), {InputTokens} in / {OutputTokens} out tokens ({ReasoningTokens} of them reasoning), {Waits} rate limit wait(s).",
            current.id, findings.Length, findings.Select(f => f.instrument).Distinct().Count(),
            totalUsage.calls, totalUsage.inputTokens, totalUsage.outputTokens, totalUsage.reasoningTokens, totalUsage.rateLimitWaits);

        return new HubResult(
            HubOutcome.Assessed,
            $"Run {current.id}: {findings.Length} finding(s); work item {current.workItemId} awaits approval.",
            current.id);
    }

    /// <summary>
    /// The card was not in Drafting when its assessment ended: a person moved it while the run
    /// was judging. The hub moves a card to Awaiting approval from Drafting and from no other
    /// state, so the card stays where the person put it. Nothing is in front of a reviewer, so
    /// nobody can decide this run: it ends as Superseded, and the card says what happened and how
    /// to assess again. The findings stay on the run record and in the evidence file. The timeline
    /// entry goes first; a delivery that is cut after it is finished by the next one, which
    /// repeats the two comments at worst.
    /// </summary>
    private async Task<HubResult> LeftDraftingAsync(
        RunRecord current, string foundIn, int findingsCount, string evidenceBlob, FindingItemsDoc findingItems, CancellationToken cancellationToken)
    {
        await audit.CardLeftDraftingAsync(current, foundIn, findingsCount, evidenceBlob, cancellationToken);
        await gate.AddCommentAsync(current.workItemId, AssessmentSummary.NotShown(current.id, foundIn, findingItems), cancellationToken);
        var why = $"the card was in {foundIn} when the assessment ended, so no reviewer has the findings in front of them.";
        await runs.StopAsync(current, RunState.Drafting, RunState.Superseded, why, cancellationToken);
        await audit.RunStateChangedAsync(current, RunState.Drafting, RunState.Superseded, why, cancellationToken);

        logger.LogWarning(
            "Run {RunId}: {Findings} finding(s), and work item {WorkItemId} was in {State}, not in Drafting. The card was not moved.",
            current.id, findingsCount, current.workItemId, foundIn);
        return new HubResult(
            HubOutcome.NotShown,
            $"Run {current.id}: {findingsCount} finding(s); work item {current.workItemId} was in {foundIn}, not in Drafting, and was not moved.",
            current.id);
    }

    /// <summary>
    /// The card was sent for an assessment again after this run was started: a person moved it
    /// away from Drafting and back while the run was judging. The later sending has its own run,
    /// and that one is the one a reviewer decides on, so this run ends as Superseded and the card
    /// says so in one note. When the card was sent again before anything of this run was on the
    /// card, nothing but the note is written. When it was sent again while the Finding work items
    /// and the summary were being written, they are there, the note says what becomes of them,
    /// and the later run closes the work items. The findings stay on the run record and in the
    /// evidence file. The timeline entry goes first; a delivery that is cut after it is finished
    /// by the next one, which repeats the note at worst.
    /// </summary>
    private async Task<HubResult> SentAgainAsync(
        RunRecord current, int sentAgainAt, int findingsCount, string evidenceBlob, bool written, CancellationToken cancellationToken)
    {
        await audit.CardSentAgainAsync(current, sentAgainAt, findingsCount, evidenceBlob, written, cancellationToken);
        // The work items this run made, if it made any: read from the record, so that a run that
        // was cut after it made them and is resumed still names them.
        var findingItems = (await runs.GetAsync(current.id, current.workItemId, cancellationToken))?.findingItems;
        await gate.AddCommentAsync(
            current.workItemId, AssessmentSummary.SentAgain(current.id, current.revision, sentAgainAt, findingItems, written), cancellationToken);
        var why =
            $"the card was sent for an assessment again at revision {sentAgainAt}, after this run was started at revision {current.revision}: " +
            "the later assessment is the one a reviewer decides on.";
        await runs.StopAsync(current, RunState.Drafting, RunState.Superseded, why, cancellationToken);
        await audit.RunStateChangedAsync(current, RunState.Drafting, RunState.Superseded, why, cancellationToken);

        logger.LogWarning(
            "Run {RunId}: {Findings} finding(s), and work item {WorkItemId} was sent again at revision {SentAgainAt} after revision {StartedAt}. The card was not moved.",
            current.id, findingsCount, current.workItemId, sentAgainAt, current.revision);
        return new HubResult(
            HubOutcome.NotShown,
            $"Run {current.id}: {findingsCount} finding(s); work item {current.workItemId} was sent for an assessment again at revision " +
            $"{sentAgainAt}, so this run was not shown and the card was not moved.",
            current.id);
    }

    /// <summary>
    /// The guardrail said no: nothing reaches the judge. The order keeps a crash safe: the
    /// detection goes on the timeline first, then the card comment, then the run moves to
    /// DecisionRequired, so a redelivery before the move repeats only the comment at worst and
    /// one after it is ignored as a replay. The card stays in Drafting; a person checks the text,
    /// edits the registration, and moves the card to New and back to Drafting for a new run.
    /// </summary>
    private async Task<HubResult> StopAtGuardrailAsync(
        RunRecord current, ShieldVerdict verdict, string releaseTag, CancellationToken cancellationToken)
    {
        var fields = string.Join(", ", verdict.FlaggedFields);
        await audit.GuardrailBlockedAsync(current, verdict, cancellationToken);
        if (current.evaluation is not null)
        {
            // Nobody is asked: the card gets no comment, and the run ends with the reason.
            return await EndEvaluationAsync(
                current, $"Prompt Shields flagged {fields}; no model call was made.", cancellationToken);
        }

        await gate.AddCommentAsync(
            current.workItemId, AssessmentSummary.StoppedAtGuardrail(current.id, verdict.FlaggedFields, releaseTag), cancellationToken);
        await audit.CardCommentedForGuardrailAsync(current, verdict, cancellationToken);

        // The reason names the fields and never repeats their text, on the record as on the card.
        var why = $"Prompt Shields flagged {fields}; no model call was made and a person must check the text.";
        await runs.StopAsync(current, RunState.Drafting, RunState.DecisionRequired, why, cancellationToken);
        await audit.RunStateChangedAsync(current, RunState.Drafting, RunState.DecisionRequired, why, cancellationToken);

        logger.LogWarning(
            "Run {RunId} for work item {WorkItemId} stopped at the guardrail: Prompt Shields flagged {Fields}.",
            current.id, current.workItemId, fields);
        return new HubResult(
            HubOutcome.Blocked,
            $"Run {current.id} stopped before any model call: Prompt Shields flagged {fields}.",
            current.id);
    }

    /// <summary>The card cannot be assessed as written (a frameworks name the indexer does not
    /// know): comment, then DecisionRequired, then the timeline, the same crash safe order as the
    /// guardrail stop. A person fixes the card and starts a new run.</summary>
    private async Task<HubResult> StopForPersonAsync(
        RunRecord current, string why, string commentHtml, CancellationToken cancellationToken)
    {
        if (current.evaluation is not null)
        {
            return await EndEvaluationAsync(current, why, cancellationToken);
        }

        await gate.AddCommentAsync(current.workItemId, commentHtml, cancellationToken);
        await audit.CardCommentedForPersonAsync(current, why, cancellationToken);
        await runs.StopAsync(current, RunState.Drafting, RunState.DecisionRequired, why, cancellationToken);
        await audit.RunStateChangedAsync(current, RunState.Drafting, RunState.DecisionRequired, why, cancellationToken);

        logger.LogWarning(
            "Run {RunId} for work item {WorkItemId} stopped for a person: {Why}", current.id, current.workItemId, why);
        return new HubResult(HubOutcome.Blocked, $"Run {current.id} stopped for a person: {why}", current.id);
    }

    /// <summary>
    /// An evaluation run that cannot be judged ends here: the reason goes on the run record,
    /// the run moves to Failed, the timeline says why, and the message completes. Where a live
    /// run would write on the card and wait for a person, an evaluation run asks nobody, so it
    /// never waits and the card is never touched.
    /// </summary>
    private async Task<HubResult> EndEvaluationAsync(RunRecord current, string why, CancellationToken cancellationToken)
    {
        await runs.TryUpdateAsync(current.id, current.workItemId,
            record => record.evaluation is null ? null : record with { evaluation = record.evaluation with { stopped = why } },
            cancellationToken);
        await runs.TryMoveAsync(current.id, current.workItemId, RunState.Failed, cancellationToken);
        await audit.RunStateChangedAsync(
            current, RunState.Drafting, RunState.Failed,
            $"an evaluation run ({current.evaluation?.label}) could not be judged: {why} The card was not touched.",
            cancellationToken);

        logger.LogWarning(
            "Evaluation run {RunId} for work item {WorkItemId} ended without findings: {Why}",
            current.id, current.workItemId, why);
        return new HubResult(HubOutcome.Blocked, $"Evaluation run {current.id} ended without findings: {why}", current.id);
    }

    private async Task<IReadOnlyList<string>> LoadInstrumentsAsync(string snapshotId, CancellationToken cancellationToken)
    {
        var store = await storeFactory(cancellationToken);
        try
        {
            return await store.InstrumentsAsync(snapshotId, cancellationToken);
        }
        finally
        {
            if (store is IAsyncDisposable disposable)
            {
                await disposable.DisposeAsync();
            }
        }
    }

    private async Task<IReadOnlyList<RequirementChunk>> LoadChunksAsync(
        string snapshotId, IReadOnlyList<string> scope, CancellationToken cancellationToken)
    {
        var store = await storeFactory(cancellationToken);
        try
        {
            return await store.PublishedChunksAsync(snapshotId, scope, cancellationToken);
        }
        finally
        {
            if (store is IAsyncDisposable disposable)
            {
                await disposable.DisposeAsync();
            }
        }
    }

    private async Task JudgeAndPersistAsync(
        RunRecord run,
        JudgedRequirement requirement,
        AssessmentPrompt promptInUse,
        RegistrationInput registration,
        string quoteCorpus,
        string registrationCorpus,
        IReadOnlyList<EvidenceFileInput> files,
        SemaphoreSlim throttle,
        SemaphoreSlim writeLock,
        CancellationToken cancellationToken)
    {
        var chunk = requirement.Chunk;
        await throttle.WaitAsync(cancellationToken);
        try
        {
            // The detail and the definitions are empty for a snapshot without roles, and a
            // prompt from before them has no place for them, so its message is as it always was.
            var detail = string.Join("\n\n", requirement.Attached.Select(attached => $"[{attached.Title}]\n{attached.Body}"));
            var definitions = string.Join("\n", requirement.Definitions.Select(definition => definition.Body));
            // With a file that was read, the prompt's messages for files; with none, the two
            // messages of every prompt before, word for word.
            var user = promptInUse.RenderUser(
                new RequirementInput(chunk.Document, chunk.Title, chunk.Body, detail, definitions), registration, files);

            // A not applicable finding may quote the instrument's own words: the requirement,
            // or the detail attached to it.
            var instrumentText = string.Join("\n", requirement.Attached.Select(attached => attached.Body).Prepend(chunk.Body));

            // A prompt that asks for an answer by part gets the parts of the requirement, and
            // the result is worked out here from the registration's own words. Every prompt
            // before names the result itself.
            Func<string?, ByPartRead> read = promptInUse.AnswerByPart
                ? text => FindingByPart.Read(text, quoteCorpus, instrumentText)
                : text =>
                {
                    var parsed = ModelFindingParser.Parse(text);
                    return new ByPartRead(parsed.Finding, parsed.Error, 0, null);
                };
            var (answered, chunkUsage, filteredBy) = await JudgeWithOneRetryAsync(
                JudgeOf(run), chunk.Id, AnswerSchema.FindingOf(promptInUse), promptInUse.DeveloperMessageFor(files), user, read, cancellationToken);
            var enforced = FindingByPart.Enforce(answered, quoteCorpus, instrumentText);

            // A finding that was judged with files says where its quotes come from. The hub works
            // that out from the texts: the model is never asked which file it read.
            var withFiles = files.Count > 0 && promptInUse.ReadsFiles;
            var judged = enforced.Finding;
            var adjusted = withFiles && enforced.AdjustedBecause == ConfidenceRules.NotVerbatim
                ? ConfidenceRules.NotVerbatimWithFiles
                : enforced.AdjustedBecause;

            // With files a high stands only when each quoted passage is the words of one source.
            // A passage put together from the registration and a file, or from two files, is the
            // words of neither: the hub could not say where it comes from, so it is no quote.
            if (withFiles && judged.Confidence == ConfidenceLevels.High
                && !QuoteSources.EveryPassageHasOneSource(judged.Evidence, registrationCorpus, files, instrumentText))
            {
                judged = judged with { Confidence = ConfidenceLevels.Medium };
                adjusted = ConfidenceRules.NotVerbatimWithFiles;
            }

            IReadOnlyList<string>? quotedFrom = withFiles
                ? QuoteSources.Of(judged.Evidence, registrationCorpus, files)
                : null;

            // A quote that is the words of no source is said on the finding, at every confidence
            // (finding F32). A high never stood on one. At medium and low nothing said so, and a
            // reviewer read a changed sentence as the words of a file. Nothing is lowered here.
            // The files are the ones that were read: none for a prompt that reads no file.
            var notWordForWord = QuoteSources.NotWordForWord(judged.Evidence, registrationCorpus, files, instrumentText);

            var doc = new FindingDoc(
                FindingId(run.id, chunk.Id),
                chunk.Id,
                chunk.Document,
                chunk.Title,
                chunk.SourceUrl,
                judged.Result,
                judged.Evidence,
                judged.Confidence,
                judged.Explanation,
                filteredBy is null ? adjusted : ContentFilterAdjustment + filteredBy,
                quotedFrom,
                notWordForWord);

            await writeLock.WaitAsync(cancellationToken);
            try
            {
                // The finding and the usage that produced it land in one ETag protected write,
                // so the totals can never miss a saved finding's calls. A finding already saved
                // (a race; sessions make it unlikely) is not added twice, but its calls were
                // still made and billed, so they still count.
                await runs.TryUpdateAsync(run.id, run.workItemId,
                    record => (record.findings ?? []).Any(f => f.findingId == doc.findingId)
                        ? record with { usage = UsageDoc.Plus(record.usage, chunkUsage) }
                        : record with
                        {
                            findings = [.. record.findings ?? [], doc],
                            usage = UsageDoc.Plus(record.usage, chunkUsage),
                        },
                    cancellationToken);
            }
            finally
            {
                writeLock.Release();
            }
        }
        finally
        {
            throttle.Release();
        }
    }

    /// <summary>Marks a finding the content filter forced: adjustedBecause starts with this.</summary>
    public const string ContentFilterAdjustment = "content filter: ";

    /// <summary>The judge a run is asked of: the one its evaluation names, or the one the hub
    /// serves with. A run that names a judge the hub cannot use was ended before any call, so
    /// reaching this with such a name is a fault of the code: it throws, because a run must
    /// never be judged by another deployment than its record names.</summary>
    private IJudge JudgeOf(RunRecord run)
    {
        if (run.evaluation?.judge is not { } name)
        {
            return judge;
        }

        return (judges ?? JudgeSet.None).TryGet(name, out var named)
            ? named.Judge
            : throw new InvalidOperationException($"Run {run.id} names the judge {name}, which this hub cannot use, and it was not ended before a call.");
    }

    private async Task<(ByPartRead Read, UsageDoc Usage, string? FilteredBy)> JudgeWithOneRetryAsync(
        IJudge askedJudge, string requirementId, AnswerSchema schema, string developerMessage, string userMessage,
        Func<string?, ByPartRead> read, CancellationToken cancellationToken)
    {
        var usage = UsageDoc.None;
        string? filteredBy = null;
        for (var attempt = 1; attempt <= 2; attempt++)
        {
            var answer = await askedJudge.AskAsync(schema, developerMessage, userMessage, cancellationToken);
            usage = UsageDoc.Plus(usage, UsageDoc.Of(answer));

            if (answer.ContentFilter is not null)
            {
                // The filter can be inconsistent on the same prompt, so one more try; twice
                // blocked is recorded for a person, never dropped and never a dead letter.
                filteredBy = answer.ContentFilter;
                logger.LogWarning(
                    "The content filter blocked the prompt for requirement {RequirementId} (attempt {Attempt}): {Categories}.",
                    requirementId, attempt, answer.ContentFilter);
                continue;
            }

            filteredBy = null;
            if (answer.Refusal is not null)
            {
                logger.LogWarning("Judge refused requirement {RequirementId} (attempt {Attempt}).", requirementId, attempt);
                continue;
            }

            var parsed = read(answer.Text);
            if (parsed.Ok)
            {
                return (parsed, usage, null);
            }

            logger.LogWarning(
                "Judge answer invalid for requirement {RequirementId} (attempt {Attempt}): {Error}",
                requirementId, attempt, parsed.Error);
        }

        if (filteredBy is not null)
        {
            return (new ByPartRead(ModelFindingParser.ContentFilterFallback(filteredBy), null, 0, null), usage, filteredBy);
        }

        // Retried once, still invalid: recorded, never silently dropped (decision 8).
        return (new ByPartRead(ModelFindingParser.InvalidOutputFallback, null, 0, null), usage, null);
    }

    /// <summary>What a scope decision records when the model gave no valid answer twice.</summary>
    public const string ScopeNotDecided =
        "The scope check gave no valid answer, so the instrument is treated as covering this system: " +
        "a fault of the model must never hide requirements.";

    /// <summary>How many times the scope question is asked for one decision.</summary>
    public const int ScopeVotes = 3;

    /// <summary>What one vote records when the model gave no valid answer twice.</summary>
    public const string NoValidAnswer = "no valid answer";

    /// <summary>
    /// One scope decision. The numbered scope clauses, the definitions their terms need and the
    /// registration go to the model with the scope part of the prompt, three times, because one
    /// answer decides a whole instrument and the first grading showed the same question
    /// answered yes and no on the same card (10 Nov 2026). The votes are put together by a rule
    /// that leans one way on purpose: leaving an instrument out hides its requirements from the
    /// reviewer, judging one too many only adds findings. So the instrument is left out only
    /// when no vote says yes; a vote with no valid answer counts as yes. The decision, its
    /// votes and the calls it cost are saved in one write, before anything is judged, so a
    /// resumed run finds it and never decides twice.
    ///
    /// The question has two forms, and the prompt says which. A prompt that shows the clauses in
    /// one block asks for the decision (assessment-v7 and v8). A prompt that shows the covering
    /// clauses and the exclusions in two blocks asks two questions, is the system of the kind
    /// covered and is it inside an exclusion, and the decision is worked out here from the two
    /// answers and from the kinds people gave the clauses (assessment-v9 on): votes could not
    /// mend a model that read the Policy's one exclusion backwards 8 times of 9.
    /// </summary>
    private async Task<ScopeDoc> DecideScopeAsync(
        RunRecord run,
        ScopeGroup group,
        AssessmentPrompt promptInUse,
        RegistrationInput registration,
        string quoteCorpus,
        SemaphoreSlim writeLock,
        CancellationToken cancellationToken)
    {
        if (promptInUse.ScopeAskedByClause)
        {
            return await DecideScopeByClauseAsync(run, group, promptInUse, registration, quoteCorpus, writeLock, cancellationToken);
        }

        var instruments = string.Join("\n", group.Instruments.Select(instrument =>
            instrument.Pointer is null ? instrument.Document : $"{instrument.Document} (its scope follows the scope clauses below)"));
        // One numbering for every scope clause, whichever block shows it, so a number in an
        // answer always names one chunk.
        var numbered = group.Gates
            .Select((gate, index) => (Exclusion: gate.Role == Roles.Exclusion, Line: $"[{index + 1}] ({gate.Title}) {gate.Body}"))
            .ToArray();
        var clauses = string.Join("\n", numbered.Select(clause => clause.Line));
        var covering = string.Join("\n", numbered.Where(clause => !clause.Exclusion).Select(clause => clause.Line));
        var exclusions = string.Join("\n", numbered.Where(clause => clause.Exclusion).Select(clause => clause.Line));
        var definitions = string.Join("\n", group.Definitions.Select(definition => definition.Body));
        var user = promptInUse.RenderScope(new ScopeInput(instruments, clauses, definitions, covering, exclusions), registration);
        var names = string.Join(", ", group.Instruments.Select(instrument => instrument.Document));

        // The form of the question follows the prompt. In two questions the model never says
        // whether the instrument applies: ScopeParts works that out from the kinds of the clauses.
        var kinds = numbered.Select(clause => clause.Exclusion).ToArray();
        var schema = AnswerSchema.ScopeOf(promptInUse);
        Func<string?, ScopeParse> read = promptInUse.ScopeInTwoQuestions ? ReadTwoQuestions : ModelScopeParser.Parse;

        ScopeParse ReadTwoQuestions(string? text)
        {
            var parsed = ModelScopePartsParser.Parse(text);
            return parsed.Ok ? ScopeParts.Combine(parsed.Parts!, kinds) : new ScopeParse(null, parsed.Error);
        }

        var asked = await Task.WhenAll(Enumerable.Range(1, ScopeVotes)
            .Select(vote => AskScopeWithOneRetryAsync(JudgeOf(run), names, vote, schema, read, promptInUse.ScopeDeveloperMessage!, user, cancellationToken)));
        var usage = asked.Aggregate(UsageDoc.None, (total, vote) => UsageDoc.Plus(total, vote.Usage));
        var decision = CombineScopeVotes(
            ScopeId(run.id, group), group, asked.Select(vote => (vote.Answer, vote.Fault)).ToArray(), quoteCorpus);

        await writeLock.WaitAsync(cancellationToken);
        try
        {
            await runs.TryUpdateAsync(run.id, run.workItemId,
                record => (record.scope ?? []).Any(saved => saved.id == decision.id)
                    ? record with { usage = UsageDoc.Plus(record.usage, usage) }
                    : record with { scope = [.. record.scope ?? [], decision], usage = UsageDoc.Plus(record.usage, usage) },
                cancellationToken);
        }
        finally
        {
            writeLock.Release();
        }

        return decision;
    }

    /// <summary>
    /// One scope decision with each clause asked alone (assessment-v11 on). The first grading
    /// with reasoning (11 Nov 2026) showed votes that read two conditions of one instrument as a
    /// choice: a system bought in 2016 was judged because "clause 5.1 is enough". So each clause
    /// is asked on its own, three times, with the detail people attached to it and the
    /// definitions its words need, and the application puts the answers together
    /// (<see cref="ScopeByClause"/>): every condition must hold and no exclusion may. The
    /// instrument is left out only on a showing. When a condition is left open the decision is
    /// unable to determine, the requirements are judged, and the reason names the fact that is
    /// missing. The decision, the answer of each clause with its votes and the calls they cost
    /// are saved in one write, before anything is judged.
    /// </summary>
    private async Task<ScopeDoc> DecideScopeByClauseAsync(
        RunRecord run,
        ScopeGroup group,
        AssessmentPrompt promptInUse,
        RegistrationInput registration,
        string quoteCorpus,
        SemaphoreSlim writeLock,
        CancellationToken cancellationToken)
    {
        var instruments = string.Join("\n", group.Instruments.Select(instrument =>
            instrument.Pointer is null ? instrument.Document : $"{instrument.Document} (its scope follows this clause)"));
        var names = string.Join(", ", group.Instruments.Select(instrument => instrument.Document));
        var schema = AnswerSchema.ScopeClauseOf(promptInUse);

        using var few = new SemaphoreSlim(MaxConcurrentJudgeCalls);
        var asked = await Task.WhenAll(group.Gates.Select(async gate =>
        {
            var exclusion = gate.Role == Roles.Exclusion;
            var attached = group.AttachedTo(gate);
            // The definitions this clause needs: the ones whose term stands in its own words or
            // in the detail read beside it, and no other clause's.
            var read = attached.Select(detail => detail.Body).Prepend(gate.Body).Prepend(gate.Title).ToArray();
            var definitions = group.Definitions
                .Where(definition => read.Any(text => AssessmentPlan.Occurs(AssessmentPlan.TermOf(definition), text)));
            var user = promptInUse.RenderScopeClause(
                new ScopeClauseInput(
                    instruments,
                    gate.Title + "\n" + gate.Body,
                    // Each piece under its own heading, as the detail beside a requirement is shown:
                    // with several sections of guidance, the heading says what a list is a list of.
                    string.Join("\n\n", attached.Select(detail => $"[{detail.Title}]\n{detail.Body}")),
                    string.Join("\n", definitions.Select(definition => definition.Body))),
                registration);
            var developer = exclusion ? promptInUse.ScopeExclusionMessage! : promptInUse.ScopeConditionMessage!;
            var votes = await Task.WhenAll(Enumerable.Range(1, ScopeVotes).Select(async vote =>
            {
                await few.WaitAsync(cancellationToken);
                try
                {
                    return await AskScopeClauseWithOneRetryAsync(JudgeOf(run), names, gate.Id, vote, schema, developer, user, cancellationToken);
                }
                finally
                {
                    few.Release();
                }
            }));
            return (Gate: gate, Votes: votes);
        }));

        var usage = asked.SelectMany(clause => clause.Votes).Aggregate(UsageDoc.None, (total, vote) => UsageDoc.Plus(total, vote.Usage));
        var decision = CombineScopeClauses(
            ScopeId(run.id, group), group,
            asked.Select(clause => (clause.Gate, (IReadOnlyList<(ModelScopeClauseAnswer? Answer, string? Fault)>)
                [.. clause.Votes.Select(vote => (vote.Answer, vote.Fault))])).ToArray(),
            quoteCorpus);

        await writeLock.WaitAsync(cancellationToken);
        try
        {
            await runs.TryUpdateAsync(run.id, run.workItemId,
                record => (record.scope ?? []).Any(saved => saved.id == decision.id)
                    ? record with { usage = UsageDoc.Plus(record.usage, usage) }
                    : record with { scope = [.. record.scope ?? [], decision], usage = UsageDoc.Plus(record.usage, usage) },
                cancellationToken);
        }
        finally
        {
            writeLock.Release();
        }

        return decision;
    }

    /// <summary>One vote on one scope clause: asked once, with one retry on an answer that is
    /// not valid, a refusal or a content filter block. No answer after that is a fault.</summary>
    private async Task<(ModelScopeClauseAnswer? Answer, string? Fault, UsageDoc Usage)> AskScopeClauseWithOneRetryAsync(
        IJudge askedJudge, string instruments, string clauseId, int vote, AnswerSchema schema,
        string developerMessage, string userMessage, CancellationToken cancellationToken)
    {
        var usage = UsageDoc.None;
        string? fault = null;
        for (var attempt = 1; attempt <= 2; attempt++)
        {
            var reply = await askedJudge.AskAsync(schema, developerMessage, userMessage, cancellationToken);
            usage = UsageDoc.Plus(usage, UsageDoc.Of(reply));
            if (reply.ContentFilter is not null)
            {
                fault = ContentFilterAdjustment + reply.ContentFilter;
            }
            else if (reply.Refusal is not null)
            {
                fault = "the model refused";
            }
            else
            {
                var parsed = ModelScopeClauseParser.Parse(reply.Text);
                if (parsed.Ok)
                {
                    return (parsed.Answer, null, usage);
                }

                fault = "model output invalid";
                logger.LogWarning("The answer about the scope clause {Clause} is not valid: {Reason}", clauseId, parsed.Error);
            }

            logger.LogWarning(
                "The scope check for {Instruments} gave no valid answer about {Clause} (vote {Vote}, attempt {Attempt}): {Fault}.",
                instruments, clauseId, vote, attempt, fault);
        }

        return (null, fault, usage);
    }

    /// <summary>What the decision says when every condition is met and no exclusion holds.</summary>
    public const string ScopeAllHold = "Each condition of scope is met by the registration, and no exclusion holds.";

    /// <summary>
    /// Puts the answers about the clauses of one scope decision together. Each clause first
    /// (<see cref="ScopeByClause.Vote"/>): its answer from its votes, with the evidence and the
    /// reason of the first vote that gave that answer, and the confidence rules of a finding.
    /// Votes that do not agree are said so, and the clause is then never better than low
    /// confidence. Then the instrument (<see cref="ScopeByClause.Decide"/>). A decision that is
    /// no or unable to determine takes its evidence, its reason and its confidence from the
    /// clause that decided; one that is yes says that every condition holds, quotes what the
    /// conditions rest on, and is as confident as its least confident clause.
    /// </summary>
    public static ScopeDoc CombineScopeClauses(
        string id,
        ScopeGroup group,
        IReadOnlyList<(RequirementChunk Gate, IReadOnlyList<(ModelScopeClauseAnswer? Answer, string? Fault)> Votes)> asked,
        string quoteCorpus)
    {
        var documents = group.Instruments.Select(instrument => instrument.Document).ToArray();
        var gateIds = group.Gates.Select(gate => gate.Id).ToArray();

        var clauses = asked.Select(clause =>
        {
            var exclusion = clause.Gate.Role == Roles.Exclusion;
            var votes = clause.Votes.Select(vote => vote.Answer?.Answer ?? NoValidAnswer).ToArray();
            var answer = ScopeByClause.Vote(exclusion, [.. clause.Votes.Select(vote => vote.Answer?.Answer)]);
            var unanimous = votes.Distinct(StringComparer.Ordinal).Count() == 1;
            var disagreed = unanimous ? null : $"the votes were {string.Join(", ", votes)}";
            // The vote the answer rests on. For an exclusion that does not hold because one vote
            // did not see it, that is the first vote that did not say yes.
            var chosen = clause.Votes.FirstOrDefault(vote => vote.Answer?.Answer == answer).Answer
                ?? (exclusion ? clause.Votes.FirstOrDefault(vote => vote.Answer is not null && vote.Answer.Answer != ScopeAnswers.Yes).Answer : null);
            if (chosen is null)
            {
                // No vote gave this answer in words: a vote had no valid answer, and the rule
                // never hides requirements on a fault.
                var fault = clause.Votes.First(vote => vote.Answer is null).Fault;
                return new ScopeClauseDoc(
                    clause.Gate.Id, exclusion ? ScopeClauseDoc.Exclusion : ScopeClauseDoc.Condition, answer, votes, "",
                    ConfidenceLevels.Low,
                    exclusion
                        ? "The scope check gave no valid answer about this exclusion, so it is treated as not holding: a fault of the model must never hide requirements."
                        : "The scope check gave no valid answer about this condition, so it is treated as met: a fault of the model must never hide requirements.",
                    disagreed is null ? fault : $"{fault}; {disagreed}",
                    clause.Gate.Title);
            }

            // The same rules as a finding: high needs the registration's own words, and an
            // answer that rests on the clause may quote the clause.
            var leavesOut = exclusion ? answer == ScopeAnswers.Yes : answer == ScopeAnswers.No;
            var asFinding = new ModelFinding(
                answer == ScopeAnswers.UnableToDetermine ? FindingResults.UnableToDetermine
                    : leavesOut ? FindingResults.NotApplicable
                    : FindingResults.Met,
                chosen.Evidence, chosen.Confidence, chosen.Explanation);
            var enforced = ConfidenceRules.Enforce(asFinding, quoteCorpus, clause.Gate.Body);
            return new ScopeClauseDoc(
                clause.Gate.Id, exclusion ? ScopeClauseDoc.Exclusion : ScopeClauseDoc.Condition, answer, votes,
                enforced.Finding.Evidence,
                unanimous ? enforced.Finding.Confidence : ConfidenceLevels.Low,
                enforced.Finding.Explanation,
                (enforced.AdjustedBecause, disagreed) switch
                {
                    (null, null) => null,
                    (null, _) => disagreed,
                    (_, null) => enforced.AdjustedBecause,
                    _ => $"{enforced.AdjustedBecause}; {disagreed}",
                },
                clause.Gate.Title);
        }).ToArray();

        var (applies, decidedBy) = ScopeByClause.Decide(
            [.. clauses.Select(clause => (clause.kind == ScopeClauseDoc.Exclusion, clause.answer))]);
        var judged = ScopeByClause.Judged(applies);
        if (decidedBy is { } index)
        {
            var decided = clauses[index];
            return new ScopeDoc(
                id, documents, gateIds, applies, decided.id, decided.evidence, decided.confidence, decided.explanation,
                decided.adjustedBecause, votes: null, clauses, judged);
        }

        // Yes: every condition holds. The proof is what the conditions rest on, and the decision
        // is as sure as the least sure of its clauses.
        var conditions = clauses.Where(clause => clause.kind == ScopeClauseDoc.Condition).ToArray();
        var least = clauses.Select(clause => clause.confidence)
            .OrderBy(confidence => Array.IndexOf([ConfidenceLevels.Low, ConfidenceLevels.Medium, ConfidenceLevels.High], confidence))
            .FirstOrDefault() ?? ConfidenceLevels.High;
        var adjusted = clauses.Where(clause => clause.adjustedBecause is not null)
            .Select(clause => $"{clause.Label()}: {clause.adjustedBecause}").ToArray();
        return new ScopeDoc(
            id, documents, gateIds, applies, null,
            string.Join(" ", conditions.Select(clause => clause.evidence).Where(evidence => evidence.Length > 0).Distinct(StringComparer.Ordinal)),
            least, ScopeAllHold,
            adjusted.Length == 0 ? null : string.Join("; ", adjusted),
            votes: null, clauses, judged);
    }

    /// <summary>One vote: the scope question asked once, with one retry on an answer that is not
    /// valid, a refusal or a content filter block. No answer after that is a fault, not a no.</summary>
    private async Task<(ModelScopeAnswer? Answer, string? Fault, UsageDoc Usage)> AskScopeWithOneRetryAsync(
        IJudge askedJudge, string instruments, int vote, AnswerSchema schema, Func<string?, ScopeParse> read,
        string developerMessage, string userMessage, CancellationToken cancellationToken)
    {
        var usage = UsageDoc.None;
        string? fault = null;
        for (var attempt = 1; attempt <= 2; attempt++)
        {
            var reply = await askedJudge.AskAsync(schema, developerMessage, userMessage, cancellationToken);
            usage = UsageDoc.Plus(usage, UsageDoc.Of(reply));
            if (reply.ContentFilter is not null)
            {
                fault = ContentFilterAdjustment + reply.ContentFilter;
            }
            else if (reply.Refusal is not null)
            {
                fault = "the model refused";
            }
            else
            {
                var parsed = read(reply.Text);
                if (parsed.Ok)
                {
                    return (parsed.Answer, null, usage);
                }

                fault = "model output invalid";
                logger.LogWarning("The scope answer for {Instruments} is not valid: {Reason}", instruments, parsed.Error);
            }

            logger.LogWarning(
                "The scope check for {Instruments} gave no valid answer (vote {Vote}, attempt {Attempt}): {Fault}.",
                instruments, vote, attempt, fault);
        }

        return (null, fault, usage);
    }

    /// <summary>
    /// Puts the votes of one scope decision together. Any yes, or any vote with no valid answer,
    /// gives yes: the requirements are judged. Otherwise any unable to determine gives unable
    /// to determine. Only when every vote says no is the instrument left out. The evidence, the
    /// clause and the reason come from the first vote that gave the result. Votes that do not
    /// agree are said so, and the decision is then never better than low confidence. The
    /// confidence rules of a finding hold here too: high needs the source's own words, and a no
    /// may quote the clause, as a not applicable finding may.
    /// </summary>
    public static ScopeDoc CombineScopeVotes(
        string id, ScopeGroup group, IReadOnlyList<(ModelScopeAnswer? Answer, string? Fault)> asked, string quoteCorpus)
    {
        var documents = group.Instruments.Select(instrument => instrument.Document).ToArray();
        var gateIds = group.Gates.Select(gate => gate.Id).ToArray();
        var votes = asked.Select(vote => vote.Answer?.Applies ?? NoValidAnswer).ToArray();

        var result = votes.Any(vote => vote is ScopeAnswers.Yes or NoValidAnswer) ? ScopeAnswers.Yes
            : votes.Any(vote => vote == ScopeAnswers.UnableToDetermine) ? ScopeAnswers.UnableToDetermine
            : ScopeAnswers.No;
        var unanimous = votes.Distinct(StringComparer.Ordinal).Count() == 1;
        var chosen = asked.FirstOrDefault(vote => vote.Answer?.Applies == result).Answer;

        if (chosen is null)
        {
            // Yes only because a vote had no valid answer, and no vote said yes in words.
            var fault = asked.First(vote => vote.Answer is null).Fault;
            return new ScopeDoc(
                id, documents, gateIds, ScopeAnswers.Yes, null, "", ConfidenceLevels.Low, ScopeNotDecided,
                unanimous ? fault : $"{fault}; the votes were {string.Join(", ", votes)}", votes);
        }

        var asFinding = new ModelFinding(
            result switch
            {
                ScopeAnswers.No => FindingResults.NotApplicable,
                ScopeAnswers.UnableToDetermine => FindingResults.UnableToDetermine,
                _ => FindingResults.Met,
            },
            chosen.Evidence, chosen.Confidence, chosen.Explanation);
        var enforced = ConfidenceRules.Enforce(asFinding, quoteCorpus, string.Join("\n", group.Gates.Select(gate => gate.Body)));
        var decidedBy = chosen.DecidedBy >= 1 && chosen.DecidedBy <= group.Gates.Count ? group.Gates[chosen.DecidedBy - 1].Id : null;
        if (unanimous)
        {
            return new ScopeDoc(
                id, documents, gateIds, result, decidedBy,
                enforced.Finding.Evidence, enforced.Finding.Confidence, enforced.Finding.Explanation, enforced.AdjustedBecause, votes);
        }

        return new ScopeDoc(
            id, documents, gateIds, result, decidedBy, enforced.Finding.Evidence, ConfidenceLevels.Low, enforced.Finding.Explanation,
            result == ScopeAnswers.Yes
                ? $"the votes were {string.Join(", ", votes)}: not all yes, so the instrument is treated as covering this system and a person should check"
                : $"the votes were {string.Join(", ", votes)}: no vote said yes, and not all said no",
            votes);
    }

    /// <summary>
    /// The findings of a scope decision that is no or unable to determine: one for each
    /// instrument of the group, not applicable or unable to determine, with the decision's
    /// evidence and reason. An instrument with gates of its own cites the clause the answer
    /// named, or its first one; an instrument that follows another cites its own chunk that
    /// says so. Identity fields come from the chunk, never from the model.
    /// </summary>
    public static IReadOnlyList<FindingDoc> ScopeFindings(string runId, ScopeGroup group, ScopeDoc decision)
    {
        var result = decision.applies == ScopeAnswers.No ? FindingResults.NotApplicable : FindingResults.UnableToDetermine;
        var owner = group.Instruments.FirstOrDefault(instrument => instrument.Pointer is null)?.Document
            ?? group.Gates[0].Document;
        return group.Instruments
            .Select(instrument =>
            {
                var cited = instrument.Pointer
                    ?? group.Gates.FirstOrDefault(gate => gate.Id == decision.decidedBy)
                    ?? group.Gates.FirstOrDefault(gate => gate.Document == instrument.Document)
                    ?? group.Gates[0];
                var explanation = instrument.Pointer is null
                    ? decision.explanation
                    : $"The scope of this instrument follows the scope clauses of the {owner}. {decision.explanation}";
                return new FindingDoc(
                    FindingId(runId, cited.Id), cited.Id, instrument.Document, cited.Title, cited.SourceUrl,
                    result, decision.evidence, decision.confidence, explanation, decision.adjustedBecause);
            })
            .ToArray();
    }

    /// <summary>The id of a scope decision: the run and the gate chunks that decide.</summary>
    public static string ScopeId(string runId, ScopeGroup group) =>
        "scope-" + RunIdentity.Fingerprint([runId, .. group.Gates.Select(gate => gate.Id)])[..16];

    /// <summary>A chunk as the evidence file keeps it: what was read, word for word.</summary>
    private static object Read(RequirementChunk chunk) => new
    {
        id = chunk.Id,
        version = chunk.Version,
        title = chunk.Title,
        citation = chunk.SourceUrl,
        text = chunk.Body,
    };

    public static string FindingId(string runId, string requirementId) =>
        RunIdentity.Fingerprint(runId + "|" + requirementId);

    private static string Hash(string text) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant();

}

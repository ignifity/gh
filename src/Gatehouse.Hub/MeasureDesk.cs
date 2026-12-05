using System.Globalization;
using System.Security.Cryptography;
using Gatehouse.Core;

namespace Gatehouse.Hub;

/// <summary>
/// The measures of the organization, held against the results on the card of a system at an
/// assessment (essential outcome 6; 11 Nov 2026; docs/evidence-and-measures-design.md, step E3).
///
/// The organization defines its measures as files in measures/, by pull request, and the hub
/// holds them as a catalog. The owner of a system attaches a results file to its card: a file
/// whose name ends with ".measures.json". It is collected like every other file of the card,
/// so it has a hash, a copy in the evidence store, and a person who attached it.
///
/// This desk reads the hub's own copy of each results file, never the card again: what is
/// evaluated is what is kept, and anyone can evaluate it again from the evidence store. A copy
/// that no longer has the hash of its name stops the run. A file that cannot be read as a
/// results file is named with the reason and gives no value. Then the evaluation is arithmetic
/// (<see cref="MeasureEvaluation"/>): no model takes part.
/// </summary>
public sealed class MeasureDesk(IEvidenceStore evidence, MeasureCatalog catalog, IRunStore? runs = null)
{
    /// <summary>How many approved assessments of a card the desk reads to find the baselines,
    /// the newest first.</summary>
    public const int BaselineRunsAtMost = 10;

    /// <summary>
    /// The baseline of each measure for the card of this run (essential outcome 6A): the value
    /// the measure had in the newest assessment of the card that a person approved. It comes
    /// from the hub's own records, so nobody maintains it and it is exactly what a person
    /// accepted, also when that value missed its threshold and was approved all the same. An
    /// approved assessment that holds no value that counted for a measure leaves that measure
    /// to the approved one before it. An evaluation run, a run that waits, and a run that was
    /// rejected or replaced set no baseline. The first approved assessment sets it.
    /// </summary>
    public async Task<IReadOnlyDictionary<string, MeasureBaseline>> BaselinesAsync(RunRecord run, CancellationToken cancellationToken)
    {
        var baselines = new Dictionary<string, MeasureBaseline>(StringComparer.Ordinal);
        if (runs is null)
        {
            return baselines;
        }

        var approved = (await runs.RunsOfAsync(run.workItemId, cancellationToken))
            .Where(other => other.id != run.id && other.evaluation is null
                && other.state == RunState.Approved.ToString() && other.decision is { kind: DecisionDoc.Approved })
            .OrderByDescending(other => other.decision!.at)
            .ThenByDescending(other => other.id, StringComparer.Ordinal)
            .Take(BaselineRunsAtMost);
        foreach (var listed in approved)
        {
            // The list of the runs of a card does not hold the measures: the whole record does.
            var whole = await runs.GetAsync(listed.id, listed.workItemId, cancellationToken);
            foreach (var outcome in whole?.measures?.outcomes ?? [])
            {
                if (outcome.value is { } value && outcome.result is FindingResults.Met or FindingResults.NotMet)
                {
                    baselines.TryAdd(outcome.measureId, new MeasureBaseline(value, listed.id));
                }
            }
        }

        return baselines;
    }

    public static string NoCopy(string? why) =>
        "The hub holds no copy of this file, so it was not read." + (string.IsNullOrEmpty(why) ? "" : " " + why);

    public static string FromTheFuture(DateOnly measuredOn, DateOnly asOf) =>
        $"It says it was measured on {Day(measuredOn)}, a day that had not come when the system was assessed on {Day(asOf)}.";

    /// <summary>
    /// What the measures say for the system of this run. judgedRequirements are the names of the
    /// requirements the run judged, without their versions: a measure that supports a requirement
    /// applies where that requirement is judged. The day of the assessment is the day the run was
    /// made, by the clock of the hub in UTC, so a run that is resumed gives the same answers.
    /// </summary>
    public async Task<MeasuresDoc> EvaluateAsync(
        RunRecord run, Registration registration, IReadOnlyList<ArtefactDoc> artefacts,
        IReadOnlySet<string> judgedRequirements, CancellationToken cancellationToken)
    {
        var asOf = DateOnly.FromDateTime(run.createdAt.UtcDateTime);
        var known = catalog.Measures.Select(measure => measure.Id).ToHashSet(StringComparer.Ordinal);
        var files = new List<ResultsFileDoc>();
        var provided = new List<ProvidedResults>();
        var from = new Dictionary<string, ArtefactDoc>(StringComparer.Ordinal);
        foreach (var artefact in artefacts.Where(artefact => ResultsFile.IsResultsFile(artefact.name)))
        {
            if (artefact.sha256 is null)
            {
                files.Add(NotRead(artefact, NoCopy(artefact.notCollected)));
                continue;
            }

            var bytes = await evidence.ReadBytesAsync(ArtefactDesk.BlobName(artefact.sha256), cancellationToken);
            var hash = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
            if (hash != artefact.sha256)
            {
                throw new InvalidOperationException(
                    $"The copy of {artefact.name} in the evidence store, {ArtefactDesk.BlobName(artefact.sha256)}, has the hash {hash}. " +
                    "A copy that does not have the hash of its name is never read: compare it with the file on the card before anything else.");
            }

            var (file, problem) = ResultsFile.Parse(bytes);
            if (file is null)
            {
                files.Add(NotRead(artefact, Capital(problem!)));
                continue;
            }

            if (MeasureEvaluation.IsFromTheFuture(file, asOf))
            {
                files.Add(NotRead(artefact, FromTheFuture(file.MeasuredOn, asOf)));
                continue;
            }

            var unknown = file.Results.Select(result => result.Measure).Where(id => !known.Contains(id)).ToArray();
            files.Add(new ResultsFileDoc(
                artefact.attachmentId, artefact.name, artefact.sha256, Day(file.MeasuredOn), file.ProducedBy,
                [.. file.Results.Select(result => new MeasuredValueDoc(result.Measure, result.Value, result.Sample))],
                unknown.Length == 0 ? null : unknown,
                null));
            // The same content attached two times is one set of results, named by the first file.
            if (from.TryAdd(artefact.sha256, artefact))
            {
                provided.Add(new ProvidedResults(artefact.sha256, artefact.attachedAt, file));
            }
        }

        var verdicts = MeasureEvaluation.Evaluate(
            catalog.Measures, run.workItemId, registration.RiskTier, judgedRequirements, provided, asOf,
            await BaselinesAsync(run, cancellationToken));
        return new MeasuresDoc(
            catalog.Id,
            [.. verdicts.Select(verdict => Outcome(run, verdict, verdict.File is null ? null : from[verdict.File.Key]))],
            files,
            catalog.Unreadable.Count == 0 ? null : catalog.Unreadable);
    }

    /// <summary>
    /// The names of the requirements a run judged, from its own record: the requirement of each
    /// finding, without its version, less the findings of the instruments a scope decision left
    /// out (each of those has one finding, which stands for the scope clause and not for a
    /// requirement that was judged). It is the set an assessment gives to its measures, read
    /// back later for the check of the register.
    /// </summary>
    public static IReadOnlySet<string> JudgedOf(RunRecord run)
    {
        var leftOut = (run.scope ?? [])
            .Where(decision => !decision.RequirementsJudged())
            .SelectMany(decision => decision.instruments)
            .ToHashSet(StringComparer.Ordinal);
        return (run.findings ?? [])
            .Where(finding => !leftOut.Contains(finding.instrument))
            .Select(finding => MeasureEvaluation.RequirementName(finding.requirementId))
            .ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>
    /// What changed in the measures of the organization for the system of a run since the run
    /// held them, or null when nothing did (essential outcome 6B). The run says which measures
    /// it was held against, each with the fingerprint of its definition and whether it was for
    /// the system. A run from before measures were held was held against none, so every measure
    /// that is for the system now is new for it. The record must be the whole one: the list of
    /// the runs of a card holds neither the measures nor the findings.
    /// </summary>
    public static MeasureChange? MovedFor(RunRecord whole, MeasureCatalog now, string riskTier)
    {
        var then = (whole.measures?.outcomes ?? [])
            .Select(outcome => new MeasureThen(outcome.measureId, outcome.definitionSha256, outcome.result != FindingResults.NotApplicable))
            .ToArray();
        var change = MeasureChanges.Between(then, now.Measures, whole.workItemId, riskTier, JudgedOf(whole));
        return change.IsEmpty ? null : change;
    }

    /// <summary>The catalog a run was held against, in words: its id, or "no measure" for a run
    /// from before measures were held.</summary>
    public static string HeldAgainst(RunRecord whole) => whole.measures?.catalogId ?? "no measure";

    private static MeasureOutcomeDoc Outcome(RunRecord run, MeasureVerdict verdict, ArtefactDoc? file)
    {
        var measure = verdict.Measure;
        return new MeasureOutcomeDoc(
            AssessmentSpoke.FindingId(run.id, MeasureOutcomeDoc.RequirementId(measure.Id)),
            measure.Id, measure.Fingerprint(), measure.Title, measure.Kind, measure.Criterion, measure.Unit,
            measure.AtLeast, measure.AtMost, measure.MaxAgeDays, measure.MaxChange, measure.Supports,
            verdict.Result, verdict.Why,
            verdict.From?.Value, verdict.From?.Sample,
            verdict.File is null ? null : Day(verdict.File.File.MeasuredOn),
            verdict.File?.File.ProducedBy,
            file?.name, file?.sha256, file?.attachedBy, file?.attachedAt,
            verdict.Baseline?.Value, verdict.Baseline?.RunId, verdict.Change);
    }

    private static ResultsFileDoc NotRead(ArtefactDoc artefact, string why) =>
        new(artefact.attachmentId, artefact.name, artefact.sha256, null, null, null, null, why);

    private static string Day(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string Capital(string text) =>
        text.Length == 0 ? text : char.ToUpper(text[0], CultureInfo.InvariantCulture) + text[1..];
}

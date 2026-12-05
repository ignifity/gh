using Gatehouse.Core;
using Gatehouse.Core.Drafting;
using Gatehouse.Core.Registration;

namespace Gatehouse.Hub;

/// <summary>What the timeline keeps of a draft registration of the intake (slice 3 of
/// docs/intake/plan.md). Content free, as every entry of the hub: names, counts, codes and
/// hashes, and never a word of a source or of a draft.</summary>
public sealed partial class HubAudit
{
    /// <summary>A draft registration was asked for as an evaluation run, and the record exists.</summary>
    public Task DraftRunStartedAsync(RunRecord run, string eventType, CancellationToken cancellationToken) =>
        WriteAsync(
            run,
            HubActions.RunStarted,
            Key(run.id, HubActions.RunStarted),
            $"{eventType} (event {run.eventId}) started evaluation run {run.id} ({run.evaluation?.label}): a draft registration " +
            $"from the source {run.evaluation?.entry} of the test set, prompt {run.promptVersion}. No card of the board is touched.",
            Facts(run, ("eventId", run.eventId), ("eventType", eventType), ("gate", run.phase.ToString()), ("source", run.evaluation?.entry ?? "")),
            cancellationToken);

    /// <summary>A second delivery found the run of a draft unfinished. The model is asked again:
    /// a draft is one answer, and nothing of an earlier try is kept as the result.</summary>
    public Task DraftRunResumedAsync(RunRecord run, string eventId, int deliveryCount, CancellationToken cancellationToken) =>
        WriteAsync(
            run,
            HubActions.RunResumed,
            Key(run.id, HubActions.RunResumed, eventId, deliveryCount.ToString()),
            $"Event {eventId} (delivery {deliveryCount}) found run {run.id} unfinished ({run.state}); the draft is asked for again.",
            Facts(run, ("eventId", eventId), ("deliveryCount", deliveryCount.ToString()), ("stateAtResume", run.state)),
            cancellationToken);

    /// <summary>The text of the source went through Prompt Shields before the model call. A
    /// flagged source of the test set does not stop an evaluation run: the entry says that it
    /// was flagged and that the draft was asked for all the same, and why.</summary>
    public Task DraftGuardrailCheckedAsync(RunRecord run, ShieldVerdict verdict, CancellationToken cancellationToken)
    {
        var facts = ShieldFacts(run, verdict);
        facts["attackDetected"] = verdict.AttackDetected ? "true" : "false";
        return WriteAsync(
            run,
            HubActions.GuardrailChecked,
            Key(run.id, HubActions.GuardrailChecked, verdict.InputSha256),
            verdict.AttackDetected
                ? $"Prompt Shields flagged the {string.Join(", ", verdict.FlaggedFields)} ({verdict.Documents} documents, {verdict.Calls} calls) " +
                  $"before the model call for run {run.id}. The source is a file of the test set, which a person merged, and an evaluation run writes on no card and has no tool: " +
                  "the draft is asked for all the same, so that the prompt is graded on such a source."
                : $"Prompt Shields found no hidden instructions in the source ({verdict.Documents} documents, " +
                  $"{verdict.Calls} calls) before the model call for run {run.id}.",
            facts,
            cancellationToken);
    }

    /// <summary>The model answered and code checked the answer: the outcome, how many fields
    /// the draft gives as stated, which problems by their code, and where the evidence is. The entry is named by the run
    /// and by the hash of the evidence: a run that was asked again after a failure has one
    /// entry for each answer that was kept, and each says the truth about its own file. It also
    /// says whether the model was asked a second time for refused quotes, and whether that
    /// second answer was taken: two words, and never why, which is in the evidence.</summary>
    public Task RunDraftedAsync(
        RunRecord run, string model, string? outcome, int stated, IReadOnlyList<DraftProblem> problems, UsageDoc usage,
        string answerSha256, string evidenceBlob, string evidenceSha256, bool secondAsked, bool secondTaken,
        CancellationToken cancellationToken)
    {
        var codes = problems.Select(problem => problem.Code).Distinct(StringComparer.Ordinal).OrderBy(code => code, StringComparer.Ordinal).ToArray();
        return WriteAsync(
            run,
            HubActions.RunDrafted,
            Key(run.id, HubActions.RunDrafted, evidenceSha256),
            $"Drafted a registration from the source {run.evaluation?.entry} with {model}: " +
            (outcome is null ? "the answer could not be read as a draft" : $"outcome {outcome}, {stated} field(s) stated") +
            (problems.Count == 0 ? ", and code has nothing against it." : $", and code found {problems.Count} problem(s): {string.Join(", ", codes)}.") +
            (!secondAsked ? string.Empty
                : secondTaken ? " The model was asked once more for the quotes code refused, and the second answer was taken."
                : " The model was asked once more for the quotes code refused, and the second answer was not taken: the first stands."),
            Facts(
                run with { model = model },
                ("gate", run.phase.ToString()),
                ("source", run.evaluation?.entry ?? ""),
                ("outcome", outcome ?? ""),
                ("stated", stated.ToString()),
                ("problems", problems.Count.ToString()),
                ("problemCodes", string.Join(", ", codes)),
                ("calls", usage.calls.ToString()),
                ("secondAsk", secondAsked ? "true" : "false"),
                ("secondAskTaken", secondTaken ? "true" : "false"),
                ("inputTokens", usage.inputTokens.ToString()),
                ("outputTokens", usage.outputTokens.ToString()),
                ("reasoningTokens", usage.reasoningTokens.ToString()),
                ("rateLimitWaits", usage.rateLimitWaits.ToString()),
                ("answerSha256", answerSha256),
                ("evidenceBlob", evidenceBlob),
                ("evidenceSha256", evidenceSha256)),
            cancellationToken);
    }
}

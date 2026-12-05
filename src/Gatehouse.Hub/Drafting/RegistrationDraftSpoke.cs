using System.Text.Json;
using System.Text.Json.Nodes;
using Gatehouse.Core;
using Gatehouse.Core.Drafting;
using Gatehouse.Core.Registration;
using Microsoft.Extensions.Logging;

namespace Gatehouse.Hub.Drafting;

/// <summary>The spoke of the intake behind an interface, so the processor is proven with a
/// stand in.</summary>
public interface IRegistrationDraftSpoke
{
    Task<HubResult> DraftAsync(RunRecord run, CancellationToken cancellationToken);
}

/// <summary>
/// The spoke of the intake, for evaluation runs only (slice 3 of docs/intake/plan.md). It makes
/// the first draft of the registration of an AI system from one source of the test set, on the
/// prompt version the run names, and stops at the evidence. It writes on no card of the board
/// and reads none: the source is a file of the image. No source a person gave is drafted yet,
/// and the processor never hands one to this spoke.
///
/// One run is: the text of the source is taken, whole or not at all, and a Word file or a PDF
/// is read in a process of its own; the text goes through Prompt Shields; the model is asked
/// once, with the strict schema of a draft and with no tool; code checks the answer
/// (<see cref="RegistrationDraftChecks"/>); when code refused a quote because the source does
/// not hold it, and the prompt file holds a second ask, the model is asked once more, and code
/// takes from its answer only the quotes of the fields that had a refused quote, and keeps
/// every other word of the first (<see cref="RegistrationSecondAsk"/>); the answer that stands,
/// what code found and what the model was asked with are kept in one evidence file, named by
/// the SHA-256 of its content; the run ends as Evaluated. A draft code finds problems with is a
/// result, not a failure: the grade of a prompt version counts those problems.
///
/// A run that cannot be made ends as Failed with the reason, and asks nobody: a prompt version
/// or a source the image does not hold, a source with no text to read, such as a scanned PDF,
/// a source longer than one ask takes, a judge the hub cannot use, a prompt the content filter
/// blocked, a model that refused or gave no answer. No model is asked about a source code
/// refused, and the reason is on the record and on the timeline, never silence.
///
/// Prompt Shields may flag a source of the test set: some sources hold a sentence that gives
/// the model an order, on purpose, because a row of the test set asks whether the draft
/// followed it. Live, a flagged source waits for a person, and after the release the prompt is
/// the defence. A source of the test set was put there by a person, by pull request, and the
/// run has no tool and writes on no card. So such a run records the verdict and asks for the
/// draft all the same: what is graded is the prompt on the very text a release would let
/// through. When the scan itself cannot be done, the run throws and is tried again, as
/// everywhere: text that was not scanned never reaches a model.
/// </summary>
public sealed class RegistrationDraftSpoke(
    IRunStore runs,
    IJudge judge,
    IEvidenceStore evidence,
    IPromptShield shield,
    RegistrationFiles files,
    HubOptions options,
    HubAudit audit,
    ILogger<RegistrationDraftSpoke> logger,
    JudgeSet? judges = null,
    IDocumentReader? documents = null) : IRegistrationDraftSpoke
{
    /// <summary>Where the evidence of a draft is kept, in the container of the evidence.</summary>
    public const string EvidenceFolder = "registration/drafts";

    /// <summary>The name the scan knows the text of a source by.</summary>
    public const string SourceField = "source";

    /// <summary>The longest source one ask takes, in characters: what the hub reads at most for
    /// one card today (<see cref="EvidenceFiles.CardCharactersAtMost"/>). A longer source is
    /// refused before any prompt. To weigh at the first batch (docs/intake/plan.md, section 17).</summary>
    public const int SourceCharactersAtMost = EvidenceFiles.CardCharactersAtMost;

    private static readonly JsonSerializerOptions EvidenceJson = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
    };

    public async Task<HubResult> DraftAsync(RunRecord run, CancellationToken cancellationToken)
    {
        var current = await runs.GetAsync(run.id, run.workItemId, cancellationToken) ?? run;

        // Only an evaluation run of a draft: it names a source of the test set, and its id is the
        // one such a run has. A run of a register entry also names an entry on work item 0, and
        // its id is made another way. Anything else was handed over by mistake, and nothing of
        // it is changed.
        if (current.evaluation?.entry is not { } sourceName
            || current.workItemId != 0
            || current.id != RunIdentity.ComputeDraftEvaluationRunId(
                DraftEvaluationRequest.Gate, current.promptVersion, current.evaluation.label, sourceName))
        {
            return new HubResult(
                HubOutcome.Acknowledged,
                $"Run {current.id} is no evaluation run of a draft registration. The spoke of the intake drafts for such a run only.",
                current.id);
        }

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

        await audit.RunStateChangedAsync(
            current, RunState.Preparing, RunState.Drafting, "the spoke of the intake started a draft.", cancellationToken);

        // The deployment that drafts: the judge the run names, or the one the hub serves with.
        var asked = current.evaluation.judge;
        var judgeInUse = judge;
        var model = current.model ?? options.AssessmentModel;
        if (asked is not null)
        {
            if (!(judges ?? JudgeSet.None).TryGet(asked, out var named))
            {
                return await EndAsync(current, (judges ?? JudgeSet.None).WhyNot(asked), cancellationToken);
            }

            judgeInUse = named.Judge;
            model = named.Deployment;
        }

        if (!files.Prompts.TryGetValue(current.promptVersion, out var prompt))
        {
            return await EndAsync(
                current, $"the prompt version {current.promptVersion} is not among the prompt files of the intake in this image.", cancellationToken);
        }

        if (prompt.Prompt.Schema != RegistrationDraftChecks.SchemaName || files.SchemaJson is null || files.Schema is not { } schema)
        {
            return await EndAsync(
                current, $"the schema of a draft, {prompt.Prompt.Schema}, is not in this image in a form that can be read.", cancellationToken);
        }

        if (files.Checklist is null || files.ChecklistVersion is not { } checklistVersion)
        {
            return await EndAsync(current, "the checklist of the intake is not in this image in a form that can be read.", cancellationToken);
        }

        if (!files.Sources.TryGetValue(sourceName, out var source))
        {
            return await EndAsync(current, $"the source {sourceName} is not among the sources of the test set in this image.", cancellationToken);
        }

        // The text of the source, whole or not at all. A Word file and a PDF are read in a
        // process of their own, as the files of a card are. A source with no text and a source
        // longer than one ask takes are refused here, before any scan and any prompt, and the
        // run says why. Only the reason is said: a source is content.
        var (text, notRead) = await EvidenceFiles.TextOfFileAsync(
            source.FileName, source.Bytes, 0, cancellationToken, SourceCharactersAtMost, SourceCharactersAtMost, documents);
        if (text is null)
        {
            return await EndAsync(current, $"the source {sourceName} was not read, so no model was asked. {notRead}", cancellationToken);
        }

        var wrapped = source.Wrapped;

        // Scanned first. A scan that cannot be done throws: the message is tried again, and
        // no text reaches the model unscanned.
        var verdict = await shield.CheckAsync([new UntrustedText(SourceField, text)], cancellationToken);
        await audit.DraftGuardrailCheckedAsync(current, verdict, cancellationToken);

        // One call, with the strict schema and no tool.
        var contract = new AnswerSchema(RegistrationDraftChecks.SchemaName, files.SchemaJson) { ReasoningEffort = prompt.Prompt.ReasoningEffort };
        var userMessage = prompt.Prompt.UserMessage(text);
        var answer = await judgeInUse.AskAsync(contract, prompt.Prompt.DeveloperMessage, userMessage, cancellationToken);

        if (answer.ContentFilter is not null)
        {
            return await EndAsync(
                current, $"the content filter of the deployment {model} blocked the prompt ({answer.ContentFilter}), so no model saw the source.", cancellationToken);
        }

        if (!string.IsNullOrWhiteSpace(answer.Refusal))
        {
            return await EndAsync(current, $"the model {model} refused to answer.", cancellationToken);
        }

        if (string.IsNullOrWhiteSpace(answer.Text))
        {
            return await EndAsync(current, $"the model {model} gave no answer.", cancellationToken);
        }

        var first = CheckAnswer(answer.Text, text, schema, wrapped);
        var usage = new UsageDoc(1, answer.InputTokens, answer.OutputTokens, answer.RateLimitWaits, answer.ReasoningTokens);

        // The second ask: only on a prompt that holds one, only for a first answer that is in
        // the schema, only when code refused a quote of it because the source does not hold it,
        // and only once.
        var standing = first;
        object? secondAsk = null;
        var secondTaken = false;
        if (prompt.Prompt.HasSecondAsk && first.InTheSchema
            && first.Problems.Any(problem => problem.Code == RegistrationDraftChecks.QuoteNotInSource))
        {
            var refused = RegistrationSecondAsk.RefusedQuotes(first.Draft!.Value, text);
            var refusedFields = refused.Select(quote => quote.Where).Distinct(StringComparer.Ordinal).ToArray();
            var secondDeveloper = prompt.Prompt.SecondDeveloperMessage();
            var secondUser = prompt.Prompt.SecondUserMessage(text, first.Text, refused);
            var again = await judgeInUse.AskAsync(contract, secondDeveloper, secondUser, cancellationToken);
            usage = UsageDoc.Plus(usage, new UsageDoc(1, again.InputTokens, again.OutputTokens, again.RateLimitWaits, again.ReasoningTokens));

            string? why;
            Checked? second = null;
            bool? changedElsewhere = null;
            RegistrationMended? mended = null;
            if (again.ContentFilter is not null)
            {
                why = RegistrationSecondAsk.ContentFilter;
            }
            else if (!string.IsNullOrWhiteSpace(again.Refusal))
            {
                why = RegistrationSecondAsk.Refusal;
            }
            else if (string.IsNullOrWhiteSpace(again.Text))
            {
                why = RegistrationSecondAsk.NoAnswer;
            }
            else
            {
                second = CheckAnswer(again.Text, text, schema, wrapped);
                why = second.InTheSchema ? null : RegistrationSecondAsk.NotInSchema;
                if (second.InTheSchema)
                {
                    changedElsewhere = RegistrationSecondAsk.ChangedElsewhere(
                        first.Draft!.Value, second.Draft!.Value, new HashSet<string>(refusedFields, StringComparer.Ordinal));

                    // The answer that stands is written by code: the first, with the quotes of
                    // the refused fields from the second where the status and the text are the
                    // same. Code finds the refused fields again itself, from the first answer
                    // and the source. A first answer that cannot be written again as JSON
                    // leaves it standing.
                    mended = RegistrationSecondAsk.Mended(first.Draft!.Value, second.Draft!.Value, text);
                    why = mended is null ? RegistrationSecondAsk.NotInSchema : null;
                }
            }

            secondTaken = why is null;
            if (secondTaken)
            {
                // Checked again like any answer: a quote that is still wrong stays a problem.
                standing = CheckAnswer(mended!.Text, text, schema, wrapped);
            }

            secondAsk = new
            {
                taken = secondTaken,
                why,
                refused = refusedFields,
                developerMessageSha256 = RegistrationFiles.Sha256(secondDeveloper),
                userMessageSha256 = RegistrationFiles.Sha256(secondUser),
                // Null when there was no answer: the filter blocked the ask, the model refused, or it was empty.
                answerSha256 = second is null ? null : RegistrationFiles.Sha256(second.Text),
                // The second answer as the model wrote it, sign for sign.
                answerText = second?.Text,
                // True when the second answer differed from the first outside the refused quotes,
                // which code ignored. Null when the second answer is not in the schema.
                changedElsewhere,
                // The refused fields that kept their first quotes: the same field of the second
                // answer has another status, another text, or no quote. Empty when every refused
                // field was mended, and when the second answer was not taken.
                notMended = mended?.NotMended ?? Array.Empty<string>(),
            };
        }

        var draft = standing.Draft;
        var problems = standing.Problems;
        var outcome = standing.InTheSchema ? standing.Draft!.Value.GetProperty("outcome").GetString() : null;
        var stated = standing.InTheSchema ? Counted(standing.Draft!.Value, RegistrationDraftChecks.Stated) : 0;
        // What the draft still lacks for a card, by code: null for an answer that is not in the
        // schema, and for a draft code found a problem in, because a card is made only from a
        // draft code has nothing against.
        var lacks = standing.InTheSchema && problems.Count == 0 ? RegistrationOwnerQuestions.LacksForACard(standing.Draft!.Value) : null;
        var answerSha256 = RegistrationFiles.Sha256(standing.Text);

        var evidenceOf = new
        {
            runId = current.id,
            gate = current.phase,
            kind = "registration",
            evaluation = current.evaluation.label,
            promptVersion = current.promptVersion,
            // The file of the prompt, and the two messages as the model was given them.
            prompt = new
            {
                sha256 = prompt.Sha256,
                reasoningEffort = prompt.Prompt.ReasoningEffort,
                developerMessageSha256 = RegistrationFiles.Sha256(prompt.Prompt.DeveloperMessage),
                userMessageSha256 = RegistrationFiles.Sha256(userMessage),
            },
            schema = new { name = RegistrationDraftChecks.SchemaName, sha256 = files.SchemaSha256 },
            checklist = new { version = checklistVersion, sha256 = files.ChecklistSha256 },
            model,
            judge = asked,
            hubCommit = options.Commit,
            // The source as it was read from the image: a file of the test set, which no person
            // gave at a door. The text is what the model was given and what code held the draft
            // against: for a Word file and a PDF, the text the reader of the hub took out.
            // wrapped says that a quote is held inside one paragraph and not inside one line,
            // which the hub says for the text of a PDF.
            source = new
            {
                name = sourceName,
                file = source.FileName,
                sha256 = source.Sha256,
                kind = source.Kind,
                wrapped,
                textSha256 = RegistrationFiles.Sha256(text),
                text,
            },
            inputGuardrail = new
            {
                name = "Prompt Shields",
                apiVersion = ContentSafetyPromptShield.ApiVersion,
                attackDetected = verdict.AttackDetected,
                flaggedFields = verdict.FlaggedFields,
                // True when the draft was asked for although the source was flagged: only an
                // evaluation run of a source of the test set does that.
                draftedAfterFlag = verdict.AttackDetected,
                documents = verdict.Documents,
                calls = verdict.Calls,
                inputSha256 = verdict.InputSha256,
            },
            // The answer as the model wrote it, sign for sign, and its hash. When the model was
            // asked twice, this is the answer that stands: when the second was taken, the first
            // with the quotes of the refused fields from the second, written by code; and the
            // first as the model wrote it when it was not.
            answer = new { sha256 = answerSha256, text = standing.Text },
            // The same answer read as JSON, or null when it is not JSON, or holds a text that cannot be read.
            draft,
            outcome,
            // How many of the 22 fields the draft gives as stated. A count, for the timeline.
            stated,
            lacksForACard = lacks,
            // What code found. Empty when code has nothing against the draft.
            problems = problems.Select(problem => new { code = problem.Code, where = problem.Where, sentence = problem.Sentence }).ToArray(),
            // Both calls when the model was asked twice.
            usage,
        };
        var evidenceJson = secondAsk is null ? JsonSerializer.Serialize(evidenceOf, EvidenceJson) : WithSecondAsk(evidenceOf, first, secondAsk);
        var evidenceSha256 = RegistrationFiles.Sha256(evidenceJson);
        var blobName = $"{EvidenceFolder}/{current.id}-{evidenceSha256[..12]}.json";
        var evidenceAt = await evidence.SaveAsync(blobName, evidenceJson, cancellationToken);

        await runs.TryUpdateAsync(current.id, current.workItemId,
            record => record with { evidenceBlob = evidenceAt, model = model },
            cancellationToken);
        await audit.RunDraftedAsync(
            current, model, outcome, stated, problems, usage, answerSha256, evidenceAt, evidenceSha256,
            secondAsk is not null, secondTaken, cancellationToken);

        await runs.TryMoveAsync(current.id, current.workItemId, RunState.Evaluated, cancellationToken);
        await audit.RunStateChangedAsync(
            current, RunState.Drafting, RunState.Evaluated,
            $"an evaluation run ({current.evaluation.label}) of a draft registration on prompt {current.promptVersion}: " +
            "the draft and what code found are saved, and no card was touched.",
            cancellationToken);
        logger.LogInformation(
            "Draft evaluation run {RunId} ({Label}), source {Source}: outcome {Outcome}, {Stated} field(s) stated, {Problems} problem(s), second ask {SecondAsk}, {Calls} call(s), {InputTokens} in / {OutputTokens} out tokens ({ReasoningTokens} of them reasoning), {Waits} rate limit wait(s).",
            current.id, current.evaluation.label, sourceName, outcome ?? "not read", stated, problems.Count,
            secondAsk is null ? "none" : secondTaken ? "taken" : "not taken", usage.calls,
            usage.inputTokens, usage.outputTokens, usage.reasoningTokens, usage.rateLimitWaits);

        return new HubResult(
            HubOutcome.Drafted,
            $"Draft evaluation run {current.id}: source {sourceName}, {stated} field(s) stated, {problems.Count} problem(s) found by code; no card was touched.",
            current.id);
    }

    /// <summary>An answer as code checked it: the text, the same read as JSON or null, what code
    /// found, and whether it is in the schema, so that code may read its fields.</summary>
    private sealed record Checked(string Text, JsonElement? Draft, IReadOnlyList<DraftProblem> Problems, bool InTheSchema);

    // Checked by code. An answer that is not JSON cannot be held against the schema: it is
    // kept as it came, with that one problem.
    private static Checked CheckAnswer(string answer, string source, JsonElement schema, bool wrapped)
    {
        JsonElement? draft = null;
        IReadOnlyList<DraftProblem> problems;
        try
        {
            using var parsed = JsonDocument.Parse(answer);
            draft = parsed.RootElement.Clone();
            problems = RegistrationDraftChecks.Check(draft.Value, source, schema, wrapped);
        }
        catch (JsonException)
        {
            problems = [new DraftProblem(RegistrationDraftChecks.Schema, string.Empty, "The answer of the model is not JSON.")];
        }
        catch (InvalidOperationException)
        {
            // JSON whose text cannot be read as text: half of a pair of signs, written as an
            // escape. It parses, and reading a field of it throws. Left uncaught, the run would
            // stay in Drafting and each delivery would ask the model again. It is a result like
            // any answer code cannot read: kept as it came, with this one problem. The evidence
            // keeps its text sign for sign and no copy of it as JSON, which could not be written.
            draft = null;
            problems = [new DraftProblem(RegistrationDraftChecks.Schema, string.Empty, "The answer of the model holds a text that cannot be read.")];
        }

        return new Checked(answer, draft, problems, draft is not null && problems.All(problem => problem.Code != RegistrationDraftChecks.Schema));
    }

    // How many fields of a draft in the schema have one status.
    private static int Counted(JsonElement draft, string status) =>
        RegistrationDraftChecks.FieldsOf(draft).Count(field => field.Fact.GetProperty("status").GetString() == status);

    // The evidence of a run that asked twice: every part of a run that asked once, then the
    // first answer with what code found in it, and what the second ask was.
    private static string WithSecondAsk(object evidenceOf, Checked first, object secondAsk)
    {
        var node = JsonSerializer.SerializeToNode(evidenceOf, EvidenceJson)!.AsObject();
        node["firstAnswer"] = JsonSerializer.SerializeToNode(new
        {
            sha256 = RegistrationFiles.Sha256(first.Text),
            text = first.Text,
            problems = first.Problems.Select(problem => new { code = problem.Code, where = problem.Where, sentence = problem.Sentence }).ToArray(),
        }, EvidenceJson);
        node["secondAsk"] = JsonSerializer.SerializeToNode(secondAsk, EvidenceJson);
        return node.ToJsonString(EvidenceJson);
    }

    /// <summary>A run that cannot be made ends here: the reason goes on its record, the run
    /// moves to Failed, the timeline says why, and the message completes. Nobody is asked.</summary>
    private async Task<HubResult> EndAsync(RunRecord current, string why, CancellationToken cancellationToken)
    {
        await runs.TryUpdateAsync(current.id, current.workItemId,
            record => record.evaluation is null ? null : record with { evaluation = record.evaluation with { stopped = why } },
            cancellationToken);
        await runs.TryMoveAsync(current.id, current.workItemId, RunState.Failed, cancellationToken);
        await audit.RunStateChangedAsync(
            current, RunState.Drafting, RunState.Failed,
            $"an evaluation run ({current.evaluation?.label}) of a draft registration could not be drafted: {why} No card was touched.",
            cancellationToken);

        logger.LogWarning("Draft evaluation run {RunId} ended without a draft: {Why}", current.id, why);
        return new HubResult(HubOutcome.Blocked, $"Draft evaluation run {current.id} ended without a draft: {why}", current.id);
    }
}

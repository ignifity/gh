using System.Text.Json;
using System.Text.RegularExpressions;
using Gatehouse.Core;

namespace Gatehouse.Intake;

/// <summary>What a caller asks for: one evaluation run of one card, or of one register entry
/// that ships with the hub and is not on the board (then Entry names it and WorkItemId is 0).
/// RequestedBy is a note of who or what asked (a workflow run, a person's name). It is not a
/// proven identity: the timeline shows it as written, beside who signed in when the door asks
/// for a sign in (DoorSignIn). Judge
/// names the judge the run is asked of, in place of the one the hub serves with: a deployment
/// the operator named in the configuration of the hub (13 Nov 2026; essential outcome 3A).</summary>
public sealed record EvaluationAsk(
    long WorkItemId, string PromptVersion, string SnapshotId, string Label, string? RequestedBy = null, string? Entry = null,
    string? Judge = null);

/// <summary>What the evaluation door answers: an HTTP status and a body, JSON when it is 202.</summary>
public sealed record EvaluationAnswer(int Status, string Body, string? RunId = null);

/// <summary>
/// The evaluation door, without its Function: read the request, refuse a bad one with the
/// reason, publish the event, answer with the id of the run the hub will create. The id is the
/// hub's own formula (RunIdentity.ComputeEvaluationRunId), so the caller can read the run with
/// it. Nothing here touches a card or a store: the hub does the run.
/// </summary>
public static partial class EvaluationAsks
{
    /// <summary>The assessment phase, the same number the trigger rule gives an AISystem that
    /// enters Drafting.</summary>
    public const int AssessmentPhase = 1;

    /// <summary>The CloudEvents source of an evaluation request. A service hook event names
    /// Azure DevOps here; this one names the door it came through.</summary>
    public const string Source = "/gatehouse/intake/evaluations";

    public const int MaxBodyChars = 2000;

    // Each pattern ends with \z, the very end of the text. A $ also stands before a last line
    // break, so it would take a text with a line break at its end.
    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9._-]{0,63}\z", RegexOptions.CultureInvariant)]
    private static partial Regex PromptVersionPattern();

    [GeneratedRegex(@"^snap-[0-9a-f]{16}\z", RegexOptions.CultureInvariant)]
    private static partial Regex SnapshotPattern();

    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9 ._/:#-]{0,79}\z", RegexOptions.CultureInvariant)]
    private static partial Regex LabelPattern();

    /// <summary>The run id the hub gives this request.</summary>
    public static string RunId(EvaluationAsk ask) => RunIdentity.ComputeEvaluationRunId(
        ask.WorkItemId, 0, AssessmentPhase, ask.PromptVersion, ask.SnapshotId, ask.Label, ask.Entry);

    /// <summary>Reads a request body. Every part is checked here, so a request the hub would
    /// refuse or could not run is turned away at the door with the reason.</summary>
    public static (EvaluationAsk? Ask, string? Error) Parse(string? body)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return (null, "The request body is empty. Send JSON: workItemId or entry, promptVersion, snapshotId, label.");
        }

        if (body.Length > MaxBodyChars)
        {
            return (null, $"The request body is longer than {MaxBodyChars} characters.");
        }

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(body);
        }
        catch (JsonException)
        {
            return (null, "The request body is not valid JSON.");
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return (null, "The request must be a JSON object.");
            }

            // A card or a register entry, one of the two. An entry is about no work item, so the
            // run it starts has work item id 0.
            var hasCard = root.TryGetProperty("workItemId", out var idElement) && idElement.ValueKind != JsonValueKind.Null;
            var hasEntry = root.TryGetProperty("entry", out var entryElement) && entryElement.ValueKind != JsonValueKind.Null;
            if (hasCard == hasEntry)
            {
                return (null, "Send workItemId, the id of an AISystem work item, or entry, the name of a register entry that is not on the board. One of the two, not both.");
            }

            long workItemId = 0;
            string? entry = null;
            if (hasCard)
            {
                if (idElement.ValueKind != JsonValueKind.Number || !idElement.TryGetInt64(out workItemId) || workItemId <= 0)
                {
                    return (null, "workItemId must be a whole number above 0: the id of the AISystem work item.");
                }
            }
            else
            {
                entry = entryElement.ValueKind == JsonValueKind.String ? entryElement.GetString() : null;
                if (!EvaluationRequest.IsEntryName(entry))
                {
                    return (null, "entry must be the name of a register entry, without the .json: lower case letters, digits and hyphens.");
                }
            }

            if (!Text(root, "promptVersion", out var promptVersion) || !PromptVersionPattern().IsMatch(promptVersion))
            {
                return (null, "promptVersion must name a prompt file under prompts/, without the .md: for example assessment-v6.");
            }

            if (!Text(root, "snapshotId", out var snapshotId) || !SnapshotPattern().IsMatch(snapshotId))
            {
                return (null, "snapshotId must be a published snapshot id: snap- and 16 hexadecimal characters.");
            }

            if (!Text(root, "label", out var label) || !LabelPattern().IsMatch(label))
            {
                return (null, "label must be 1 to 80 characters: letters, digits, space and . _ / : # -, starting with a letter or a digit. A label already used is a replay, so each run needs a new one.");
            }

            string? requestedBy = null;
            if (root.TryGetProperty("requestedBy", out var byElement) && byElement.ValueKind != JsonValueKind.Null)
            {
                if (byElement.ValueKind != JsonValueKind.String
                    || byElement.GetString() is not { Length: > 0 and <= 120 } by
                    || by.Any(char.IsControl))
                {
                    return (null, "requestedBy must be a text of 1 to 120 characters when it is present.");
                }

                requestedBy = by;
            }

            // Optional: the judge the run is asked of. The door checks the form of the name. Whether
            // the hub knows a judge of that name is the hub's to say: the run then ends with the reason.
            string? judge = null;
            if (root.TryGetProperty("judge", out var judgeElement) && judgeElement.ValueKind != JsonValueKind.Null)
            {
                judge = judgeElement.ValueKind == JsonValueKind.String ? judgeElement.GetString() : null;
                if (!EvaluationRequest.IsJudgeName(judge))
                {
                    return (null, "judge must be the name of a judge the hub is configured with when it is present: lower case letters, digits and hyphens, at most 32.");
                }
            }

            return (new EvaluationAsk(workItemId, promptVersion, snapshotId, label, requestedBy, entry, judge), null);
        }
    }

    /// <summary>The whole door: parse, publish, answer. 400 with the reason for a bad request,
    /// 202 with the run id once the event is published. A publish that fails throws, and the
    /// Function answers 500: nothing was asked for.</summary>
    /// <remarks>signedIn is who signed in at the door, when the door asks for a sign in
    /// (DoorSignIn). It rides on the event beside the note of the caller.</remarks>
    public static async Task<EvaluationAnswer> HandleAsync(
        string? body, IEventPublisher publisher, CancellationToken cancellationToken, string? signedIn = null)
    {
        // A request that names a source of the test set of the intake asks for a draft
        // registration, and has rules of its own (DraftEvaluationAsks). Every other request is
        // read as before.
        if (DraftEvaluationAsks.Names(body))
        {
            return await DraftEvaluationAsks.HandleAsync(body, publisher, cancellationToken, signedIn);
        }

        var (ask, error) = Parse(body);
        if (ask is null)
        {
            return new EvaluationAnswer(400, error!);
        }

        await publisher.PublishAsync(OutboundEvent.ForEvaluation(ask, signedIn), cancellationToken);

        var runId = RunId(ask);
        var answer = JsonSerializer.Serialize(new
        {
            runId,
            workItemId = ask.WorkItemId,
            entry = ask.Entry,
            judge = ask.Judge,
            promptVersion = ask.PromptVersion,
            snapshotId = ask.SnapshotId,
            label = ask.Label,
            read = $"/api/runs/{ask.WorkItemId}/{runId}",
            note = "Asked for. The hub creates the run when it takes the event; until then the read answers 404.",
        });
        return new EvaluationAnswer(202, answer, runId);
    }

    private static bool Text(JsonElement parent, string name, out string value)
    {
        value = "";
        if (!parent.TryGetProperty(name, out var element) || element.ValueKind != JsonValueKind.String)
        {
            return false;
        }

        value = element.GetString() ?? "";
        return value.Length > 0;
    }
}

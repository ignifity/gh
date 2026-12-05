using System.Text.Json;
using Gatehouse.Core;
using Gatehouse.Core.Registration;

namespace Gatehouse.Intake;

/// <summary>What a caller asks for at the evaluation door when it asks for a draft registration
/// of the intake: one source of the test set that ships with the hub, on a named prompt version
/// of the intake. RequestedBy is a note of who or what asked, as for every door. Judge names the
/// deployment that drafts, in place of the one the hub serves with.</summary>
public sealed record DraftEvaluationAsk(
    string PromptVersion, string Label, string Source, string? RequestedBy = null, string? Judge = null);

/// <summary>
/// The evaluation door for a draft registration of the intake (slice 3 of
/// docs/intake/plan.md): a request that names a source of the test set, and no work item, no
/// register entry and no snapshot. The door reads the request, refuses a bad one with the
/// reason, publishes the event and answers with the id of the run the hub will create. The id
/// is the hub's own formula (RunIdentity.ComputeDraftEvaluationRunId). The request carries the
/// name of a source and never its text: the hub reads the source from its own files. Nothing
/// here touches a card of the board or a store.
/// </summary>
public static class DraftEvaluationAsks
{
    private static readonly string[] Parts = ["source", "promptVersion", "label", "judge", "requestedBy"];

    /// <summary>True for a request body that names a source of the test set: the evaluation door
    /// then reads it as a request for a draft. A body that is not a JSON object, or that names
    /// no source, is an evaluation of an assessment or a bad request, and is read as before.</summary>
    public static bool Names(string? body)
    {
        if (string.IsNullOrWhiteSpace(body) || body.Length > EvaluationAsks.MaxBodyChars)
        {
            return false;
        }

        try
        {
            using var document = JsonDocument.Parse(body);
            return document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty("source", out var source)
                && source.ValueKind != JsonValueKind.Null;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    /// <summary>The run id the hub gives this request.</summary>
    public static string RunId(DraftEvaluationAsk ask) =>
        RunIdentity.ComputeDraftEvaluationRunId(DraftEvaluationRequest.Gate, ask.PromptVersion, ask.Label, ask.Source);

    /// <summary>Reads a request body. Every part is held to its rule here, so a request the
    /// hub would refuse is turned away at the door with the reason.</summary>
    public static (DraftEvaluationAsk? Ask, string? Error) Parse(string? body)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return (null, "The request body is empty. Send JSON: source, promptVersion, label.");
        }

        if (body.Length > EvaluationAsks.MaxBodyChars)
        {
            return (null, $"The request body is longer than {EvaluationAsks.MaxBodyChars} characters.");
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

            // The shape is closed. A request for a draft names no work item, no register entry
            // and no snapshot of the standards, and it carries no text of a source.
            foreach (var part in root.EnumerateObject())
            {
                if (Array.IndexOf(Parts, part.Name) < 0)
                {
                    return (null,
                        "A request for a draft registration holds source, promptVersion and label, and may hold judge and requestedBy. " +
                        "It names no work item, no register entry and no snapshot, and it carries no text of a source.");
                }
            }

            var source = Text(root, "source");
            if (!DraftEvaluationRequest.IsSourceName(source))
            {
                return (null, "source must be the name of a source of the test set of the intake, without the ending of its file: lower case letters, digits and hyphens.");
            }

            var promptVersion = Text(root, "promptVersion");
            if (!DraftEvaluationRequest.IsPromptVersion(promptVersion) || !IsPromptOfTheIntake(promptVersion!))
            {
                return (null, $"promptVersion must name a prompt file of the intake under prompts/, without the .md: {RegistrationPrompt.VersionPrefix} and a number.");
            }

            var label = Text(root, "label");
            if (!DraftEvaluationRequest.IsLabel(label))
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

            string? judge = null;
            if (root.TryGetProperty("judge", out var judgeElement) && judgeElement.ValueKind != JsonValueKind.Null)
            {
                judge = judgeElement.ValueKind == JsonValueKind.String ? judgeElement.GetString() : null;
                if (!EvaluationRequest.IsJudgeName(judge))
                {
                    return (null, "judge must be the name of a judge the hub is configured with when it is present: lower case letters, digits and hyphens, at most 32.");
                }
            }

            return (new DraftEvaluationAsk(promptVersion!, label!, source!, requestedBy, judge), null);
        }
    }

    /// <summary>The whole door for a draft: parse, publish, answer. 400 with the reason for a
    /// bad request, 202 with the run id once the event is published. A publish that fails
    /// throws, and the Function answers 500: nothing was asked for.</summary>
    public static async Task<EvaluationAnswer> HandleAsync(
        string? body, IEventPublisher publisher, CancellationToken cancellationToken, string? signedIn = null)
    {
        var (ask, error) = Parse(body);
        if (ask is null)
        {
            return new EvaluationAnswer(400, error!);
        }

        await publisher.PublishAsync(OutboundEvent.ForDraftEvaluation(ask, signedIn), cancellationToken);

        var runId = RunId(ask);
        var answer = JsonSerializer.Serialize(new
        {
            runId,
            source = ask.Source,
            judge = ask.Judge,
            promptVersion = ask.PromptVersion,
            label = ask.Label,
            read = $"/api/runs/0/{runId}",
            note = "Asked for. The hub creates the run when it takes the event; until then the read answers 404. The run drafts from a source of the test set and touches no card of the board.",
        });
        return new EvaluationAnswer(202, answer, runId);
    }

    /// <summary>The name of a prompt of the intake: its prefix and a number that does not start
    /// with 0, as the reader of a prompt file holds a heading to (RegistrationPrompt).</summary>
    public static bool IsPromptOfTheIntake(string promptVersion)
    {
        if (!promptVersion.StartsWith(RegistrationPrompt.VersionPrefix, StringComparison.Ordinal))
        {
            return false;
        }

        var number = promptVersion[RegistrationPrompt.VersionPrefix.Length..];
        return number.Length > 0 && number[0] != '0' && number.All(char.IsAsciiDigit);
    }

    private static string? Text(JsonElement parent, string name) =>
        parent.TryGetProperty(name, out var element) && element.ValueKind == JsonValueKind.String ? element.GetString() : null;
}

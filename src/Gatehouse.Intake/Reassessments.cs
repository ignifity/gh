using System.Text.Json;
using System.Text.RegularExpressions;
using Gatehouse.Core;

namespace Gatehouse.Intake;

/// <summary>What a caller asks for: a check of the whole register against one snapshot of the
/// standards. Mode is preview (nothing is written on a card) or flag. RequestedBy is a note of
/// who or what asked. It is not a proven identity: the door is a Function key, and the timeline
/// shows it as written. Watch is what the daily timer saw of the official pages: only the timer
/// gives one, and the door reads none from a caller.</summary>
public sealed record ReassessmentAsk(string SnapshotId, string Mode, string Label, string? RequestedBy = null, PagesWatch? Watch = null);

/// <summary>What the door answers: an HTTP status and a body, JSON when it is 202.</summary>
public sealed record ReassessmentAnswer(int Status, string Body, string? RunId = null);

/// <summary>
/// The door that asks for a check of the register, without its Function: read the request,
/// refuse a bad one with the reason, publish one event, answer with the id of the record the
/// hub will write. The id is the hub's own formula (RunIdentity.ComputeReassessmentRunId), so
/// the caller can read the record with it. Nothing here touches a card or a store: the hub does
/// the check (docs/spoke-design.md, decision 22).
/// </summary>
public static partial class ReassessmentAsks
{
    /// <summary>The CloudEvents source of a check. A service hook event names Azure DevOps
    /// here; this one names the door it came through.</summary>
    public const string Source = "/gatehouse/intake/reassessments";

    /// <summary>The work item id of a check and of its record: it is about the whole register.</summary>
    public const long Register = 0;

    public const int MaxBodyChars = 2000;

    // Each pattern ends with \z, the very end of the text: a $ also stands before a last line break.
    [GeneratedRegex(@"^snap-[0-9a-f]{16}\z", RegexOptions.CultureInvariant)]
    private static partial Regex SnapshotPattern();

    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9 ._/:#-]{0,79}\z", RegexOptions.CultureInvariant)]
    private static partial Regex LabelPattern();

    /// <summary>The id of the record the hub writes for this request.</summary>
    public static string RunId(ReassessmentAsk ask) =>
        RunIdentity.ComputeReassessmentRunId(ask.SnapshotId, ask.Mode, ask.Label);

    /// <summary>Reads a request body. Every part is checked here, so a request the hub would
    /// refuse is turned away at the door with the reason.</summary>
    public static (ReassessmentAsk? Ask, string? Error) Parse(string? body)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return (null, "The request body is empty. Send JSON: snapshotId, mode, label.");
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

            if (!Text(root, "snapshotId", out var snapshotId) || !SnapshotPattern().IsMatch(snapshotId))
            {
                return (null, "snapshotId must be a published snapshot id: snap- and 16 hexadecimal characters.");
            }

            if (!Text(root, "mode", out var mode) || !ReassessmentModes.All.Contains(mode))
            {
                return (null, "mode must be preview (nothing is written on a card) or flag (each system to assess again goes back to New).");
            }

            if (!Text(root, "label", out var label) || !LabelPattern().IsMatch(label))
            {
                return (null, "label must be 1 to 80 characters: letters, digits, space and . _ / : # -, starting with a letter or a digit. A label already used is a replay, so each check needs a new one.");
            }

            // The labels of the daily timer are its own. A label already used is a replay, so a
            // caller that took the label of a day first would leave the timer without its record.
            if (label.StartsWith(DailyWatch.LabelPrefix, StringComparison.OrdinalIgnoreCase))
            {
                return (null, $"label cannot begin with {DailyWatch.LabelPrefix}: those labels belong to the daily timer of the Intake, which asks by itself and through no door.");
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

                if (string.Equals(by.Trim(), DailyWatch.RequestedBy, StringComparison.OrdinalIgnoreCase))
                {
                    return (null, "requestedBy cannot be the name of the daily timer of the Intake: the timer asks by itself and through no door.");
                }

                requestedBy = by;
            }

            return (new ReassessmentAsk(snapshotId, mode, label, requestedBy), null);
        }
    }

    /// <summary>The whole door: parse, publish, answer. 400 with the reason for a bad request,
    /// 202 with the record id once the event is published. A publish that fails throws, and the
    /// Function answers 500: nothing was asked for.</summary>
    /// <remarks>signedIn is who signed in at the door, when the door asks for a sign in
    /// (DoorSignIn). It rides on the event beside the note of the caller.</remarks>
    public static async Task<ReassessmentAnswer> HandleAsync(
        string? body, IEventPublisher publisher, CancellationToken cancellationToken, string? signedIn = null)
    {
        var (ask, error) = Parse(body);
        if (ask is null)
        {
            return new ReassessmentAnswer(400, error!);
        }

        await publisher.PublishAsync(OutboundEvent.ForReassessment(ask, signedIn: signedIn), cancellationToken);

        var runId = RunId(ask);
        var answer = JsonSerializer.Serialize(new
        {
            runId,
            snapshotId = ask.SnapshotId,
            mode = ask.Mode,
            label = ask.Label,
            read = $"/api/runs/{Register}/{runId}",
            note = "Asked for. The hub writes the record when it takes the event; until then the read answers 404.",
        });
        return new ReassessmentAnswer(202, answer, runId);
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

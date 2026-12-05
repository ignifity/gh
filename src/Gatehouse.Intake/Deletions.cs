using System.Text.Json;
using System.Text.RegularExpressions;
using Gatehouse.Core;

namespace Gatehouse.Intake;

/// <summary>What a caller asks for: the run records of one system, named (preview) or deleted
/// (delete). A delete carries Expect, the fingerprint a preview gave. RequestedBy is a note of
/// who or what asked. It is not a proven identity: the door is a Function key, and the timeline
/// shows it as written.</summary>
public sealed record DeletionAsk(long WorkItemId, string Mode, string Label, string? Expect = null, string? RequestedBy = null);

/// <summary>What the door answers: an HTTP status and a body, JSON when it is 202.</summary>
public sealed record DeletionAnswer(int Status, string Body, string? RunId = null);

/// <summary>
/// The door that asks for a deletion of the run records of one system, without its Function
/// (essential outcome 3A; docs/data-control-design.md, section 7): read the request, refuse a
/// bad one with the reason, publish one event about the work item of the system, answer with
/// the id of the record the hub will write. Nothing here reads or deletes a record: the hub
/// does, because the hub is the only writer. The id is the hub's own formula
/// (RunIdentity.ComputeDeletionRunId), so the caller can read the record with it.
///
/// The door is strict, because what it starts cannot be taken back: a part it does not know
/// is refused and not passed over, a delete without the fingerprint of a preview is refused,
/// and so is a preview that carries one.
/// </summary>
public static partial class DeletionAsks
{
    /// <summary>The CloudEvents source of a deletion request: the door it came through.</summary>
    public const string Source = "/gatehouse/intake/deletions";

    /// <summary>The work item id the record of a deletion is kept under. It is not one of the
    /// records of the system, so it is not in the partition that is emptied.</summary>
    public const long Register = 0;

    public const int MaxBodyChars = 2000;

    private static readonly IReadOnlySet<string> Known =
        new HashSet<string>(StringComparer.Ordinal) { "workItemId", "mode", "label", "expect", "requestedBy" };

    // The pattern ends with \z, the very end of the text: a $ also stands before a last line break.
    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9 ._/:#-]{0,79}\z", RegexOptions.CultureInvariant)]
    private static partial Regex LabelPattern();

    /// <summary>The id of the record the hub writes for this request.</summary>
    public static string RunId(DeletionAsk ask) => RunIdentity.ComputeDeletionRunId(ask.WorkItemId, ask.Mode, ask.Label);

    /// <summary>Reads a request body. Every part is checked here, so a request the hub would
    /// refuse is turned away at the door with the reason.</summary>
    public static (DeletionAsk? Ask, string? Error) Parse(string? body)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return (null, "The request body is empty. Send JSON: workItemId, mode, label, and for a delete expect.");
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

            var unknown = root.EnumerateObject().Select(part => part.Name).Where(name => !Known.Contains(name)).ToArray();
            if (unknown.Length > 0)
            {
                return (null, $"The request holds a part this door does not know: {string.Join(", ", unknown)}. " +
                    "It takes workItemId, mode, label, expect and requestedBy, and nothing else.");
            }

            if (!root.TryGetProperty("workItemId", out var idElement)
                || idElement.ValueKind != JsonValueKind.Number
                || !idElement.TryGetInt64(out var workItemId)
                || workItemId <= 0)
            {
                return (null, "workItemId must be the id of the work item of one system: a whole number above 0.");
            }

            if (!Text(root, "mode", out var mode) || !DeletionModes.All.Contains(mode))
            {
                return (null, "mode must be preview (the records are named and nothing is deleted) or delete.");
            }

            if (!Text(root, "label", out var label) || !LabelPattern().IsMatch(label))
            {
                return (null, "label must be 1 to 80 characters: letters, digits, space and . _ / : # -, starting with a letter or a digit. A label already used is a replay, so each request needs a new one.");
            }

            string? expect = null;
            if (root.TryGetProperty("expect", out var expectElement) && expectElement.ValueKind != JsonValueKind.Null)
            {
                if (expectElement.ValueKind != JsonValueKind.String || !RunIdentity.IsDeletionFingerprint(expectElement.GetString()))
                {
                    return (null, "expect must be the fingerprint a preview gave: del- and 16 hexadecimal characters.");
                }

                expect = expectElement.GetString();
            }

            if (mode == DeletionModes.Delete && expect is null)
            {
                return (null, "A delete needs expect: the fingerprint of the preview a person read. Ask for a preview first and copy it. Nothing is deleted without it.");
            }

            if (mode == DeletionModes.Preview && expect is not null)
            {
                return (null, "A preview holds no expect: it deletes nothing, so it has nothing to be held against.");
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

            return (new DeletionAsk(workItemId, mode, label, expect, requestedBy), null);
        }
    }

    /// <summary>The whole door: parse, publish, answer. 400 with the reason for a bad request,
    /// 202 with the record id once the event is published. A publish that fails throws, and the
    /// Function answers 500: nothing was asked for.</summary>
    /// <remarks>signedIn is who signed in at the door, when the door asks for a sign in
    /// (DoorSignIn). It rides on the event beside the note of the caller.</remarks>
    public static async Task<DeletionAnswer> HandleAsync(
        string? body, IEventPublisher publisher, CancellationToken cancellationToken, string? signedIn = null)
    {
        var (ask, error) = Parse(body);
        if (ask is null)
        {
            return new DeletionAnswer(400, error!);
        }

        await publisher.PublishAsync(OutboundEvent.ForDeletion(ask, signedIn), cancellationToken);

        var runId = RunId(ask);
        var answer = JsonSerializer.Serialize(new
        {
            runId,
            workItemId = ask.WorkItemId,
            mode = ask.Mode,
            label = ask.Label,
            read = $"/api/runs/{Register}/{runId}",
            note = "Asked for. The hub writes the record when it takes the event, in turn behind the assessments of the same work item; until then the read answers 404.",
        });
        return new DeletionAnswer(202, answer, runId);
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

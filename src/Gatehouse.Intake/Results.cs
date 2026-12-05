using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Gatehouse.Core;

namespace Gatehouse.Intake;

/// <summary>What a caller sends: one results file for one system. Content is the file as the
/// caller wrote it, Sha256 the hash of its bytes in UTF-8, and Name the name the file gets on
/// the card. Label is what the caller calls this delivery, as the run of its pipeline: a label
/// already used for the same file is a replay. RequestedBy is a note of who or what sent it.
/// It is not a proven identity: the door is a Function key, and the card and the timeline show
/// it as written.</summary>
public sealed record ResultsAsk(long WorkItemId, string Content, string Sha256, string Name, string Label, string? RequestedBy = null);

/// <summary>What the door answers: an HTTP status and a body, JSON when it is 202.</summary>
public sealed record ResultsAnswer(int Status, string Body, string? RunId = null);

/// <summary>Where the results door keeps a file until the hub takes it: the container of
/// deliveries, the Intake's own store. A document there leaves by itself after the time to
/// live of the container. The door only puts. The hub only reads.</summary>
public interface IResultsInbox
{
    /// <summary>Creates or replaces the document of a delivery. The same delivery twice is the
    /// same document.</summary>
    Task PutAsync(StagedResults file, CancellationToken cancellationToken);
}

/// <summary>
/// The door that takes the measured results of a system from its own pipeline, without its
/// Function (essential outcomes 2A and 6C; docs/evidence-and-measures-design.md, section 4.10):
/// read the request, refuse a bad one with the reason, keep the file for the hub, publish one
/// event about the work item of the system that names the file, answer with the id of the
/// record the hub will write. Content never rides in an event, so the file waits in the
/// Intake's own store, the container of deliveries, and the event names it by its hash
/// (<see cref="StagedResults"/>). Nothing here writes on the board, in the run records or in
/// the evidence store: the hub does. The id is the hub's own formula
/// (RunIdentity.ComputeResultsRunId), so the caller can read the record with it.
///
/// Every delivery has a label, as every request at the other doors has. The record of a
/// delivery is named by the system, the file and the label. So a delivery that arrives twice
/// is one record, and the same file sent again under a new label is a new delivery: its record
/// says that the file was on the card already, or the hub tries again what it refused before.
///
/// The door is strict. What it lets through is attached to a card, and a file on a card is part
/// of what an approval is bound to. So the file must be a results file, in the closed shape the
/// hub reads (ResultsFile.Parse), and a part the door does not know is refused, not passed over.
/// </summary>
public static partial class ResultsAsks
{
    /// <summary>The CloudEvents source of a delivery of results: the door it came through.</summary>
    public const string Source = "/gatehouse/intake/results";

    /// <summary>The work item id the record of a delivery is kept under.</summary>
    public const long Register = 0;

    /// <summary>The longest request body: the longest file the door takes, and room for the rest.</summary>
    public const int MaxBodyChars = ResultsFile.DoorCharsAtMost + 1000;

    private static readonly IReadOnlySet<string> Known =
        new HashSet<string>(StringComparer.Ordinal) { "workItemId", "results", "label", "requestedBy" };

    // The same labels as the other doors take. The pattern ends with \z, the very end of the
    // text: a $ also stands before a last line break.
    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9 ._/:#-]{0,79}\z", RegexOptions.CultureInvariant)]
    private static partial Regex LabelPattern();

    /// <summary>The id of the record the hub writes for this delivery.</summary>
    public static string RunId(ResultsAsk ask) => RunIdentity.ComputeResultsRunId(ask.WorkItemId, ask.Sha256, ask.Label);

    /// <summary>Reads a request body. Every part is checked here, so a delivery the hub would
    /// refuse for its shape is turned away at the door with the reason.</summary>
    public static (ResultsAsk? Ask, string? Error) Parse(string? body)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return (null, "The request body is empty. Send JSON: workItemId, label and results, the results file of the system.");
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
                    "It takes workItemId, results, label and requestedBy, and nothing else.");
            }

            if (!root.TryGetProperty("workItemId", out var idElement)
                || idElement.ValueKind != JsonValueKind.Number
                || !idElement.TryGetInt64(out var workItemId)
                || workItemId <= 0)
            {
                return (null, "workItemId must be the id of the work item of one system: a whole number above 0.");
            }

            if (!root.TryGetProperty("label", out var labelElement) || labelElement.ValueKind != JsonValueKind.String
                || labelElement.GetString() is not { } label || !LabelPattern().IsMatch(label))
            {
                return (null, "label must be 1 to 80 characters: letters, digits, space and . _ / : # -, starting with a letter or a digit. " +
                    "It names this delivery, as the run of the pipeline that sends it. A label already used for the same file is a replay.");
            }

            if (!root.TryGetProperty("results", out var resultsElement) || resultsElement.ValueKind != JsonValueKind.Object)
            {
                return (null, "results must be the results file of the system, as a JSON object: measuredOn, producedBy and results.");
            }

            // The file is the text of that part as the caller wrote it. It is what the hash is
            // of, what waits for the hub, and what the hub attaches to the card.
            var content = resultsElement.GetRawText();
            if (content.Length > ResultsFile.DoorCharsAtMost)
            {
                return (null, $"results is longer than {ResultsFile.DoorCharsAtMost} characters. A larger results file is attached to the card by a person.");
            }

            var (file, problem) = ResultsFile.Parse(Encoding.UTF8.GetBytes(content));
            if (file is null)
            {
                return (null, $"results is not a results file: {problem}");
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

            var sha256 = ResultsFile.Sha256Of(content);
            return (new ResultsAsk(workItemId, content, sha256, ResultsFile.DoorName(file.MeasuredOn, sha256), label, requestedBy), null);
        }
    }

    /// <summary>The whole door: parse, keep, publish, answer. 400 with the reason for a bad
    /// request, 202 with the record id once the event is published. The file is kept before the
    /// event that names it goes out, so the hub always finds what an event names. A write or a
    /// publish that fails throws, and the Function answers 500: the caller sends again, and the
    /// same delivery is the same document and the same event.</summary>
    /// <remarks>signedIn is who signed in at the door, when the door asks for a sign in
    /// (DoorSignIn). It rides on the event beside the note of the caller.</remarks>
    public static async Task<ResultsAnswer> HandleAsync(
        string? body, IResultsInbox inbox, IEventPublisher publisher, CancellationToken cancellationToken, string? signedIn = null)
    {
        var (ask, error) = Parse(body);
        if (ask is null)
        {
            return new ResultsAnswer(400, error!);
        }

        var runId = RunId(ask);
        await inbox.PutAsync(
            new StagedResults(
                StagedResults.IdOf(runId), StagedResults.Results, ask.WorkItemId, ask.Label, ask.Name, ask.Sha256, ask.Content, DateTimeOffset.UtcNow),
            cancellationToken);
        await publisher.PublishAsync(OutboundEvent.ForResults(ask, signedIn), cancellationToken);

        var answer = JsonSerializer.Serialize(new
        {
            runId,
            workItemId = ask.WorkItemId,
            label = ask.Label,
            name = ask.Name,
            sha256 = ask.Sha256,
            read = $"/api/runs/{Register}/{runId}",
            note = $"Taken. Gatehouse holds the file for the hub, for {StagedResults.DaysKept} days at most. The hub attaches it to the card of the system " +
                   "when it takes the event, in turn behind the assessments of the same work item; until then the read answers 404. " +
                   "The next assessment of the card holds the file against the measures of the organization. " +
                   "An approval of the card made before no longer covers it.",
        });
        return new ResultsAnswer(202, answer, runId);
    }
}

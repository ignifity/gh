using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Gatehouse.Intake;

/// <summary>What the run door answers: an HTTP status, a body, and whether the body is JSON.</summary>
/// <summary>RunId is the run whose record or evidence file the body holds: set on an answer that
/// gave one, and on no other. The log of reads is made from it.</summary>
public sealed record RunAnswer(int Status, string Body, bool Json = false, string? RunId = null);

/// <summary>One run of a work item as the list of its runs gives it: enough to choose the one
/// to read. Evaluation is true for a run that tested a prompt or a snapshot. Revision is the
/// revision of the card the run was started at, 0 when the record does not say.</summary>
public sealed record RunListing(string Id, DateTimeOffset? CreatedAt, string State, bool Evaluation, int Revision = 0);

/// <summary>
/// The run door, without its Function: one run record as the hub stored it, or the evidence
/// file the record points at. Read only. The two reads are functions, so the rules are tested
/// without Azure: readRun returns the stored document or null when there is none, readBlob
/// returns the blob's text or null when it is gone.
///
/// The record of a check of the register against a snapshot of the standards is read the same
/// way, under work item id 0: which systems must be assessed again, and what changed for each.
///
/// This is the interface another system reads an assessment through (essential outcome 2A):
/// the findings with their requirement, evidence, result and confidence, the snapshot, the
/// prompt version, where the evidence file is, and the decision of the reviewer: who approved
/// or rejected, when, bound to which content, and each finding the reviewer gave another
/// result. A caller that knows a system and not a run asks for the latest assessment of the
/// system (11 Nov 2026): the newest run of its work item that is not an evaluation run. The
/// newest is the run of the latest sending of the card: the one that was started at the highest
/// revision, as in the hub (finding F29, 12 Nov 2026).
/// </summary>
public sealed partial class RunReader(
    Func<long, string, CancellationToken, Task<string?>> readRun,
    Func<Uri, CancellationToken, Task<string?>> readBlob,
    Func<long, CancellationToken, Task<IReadOnlyList<RunListing>>>? listRuns = null)
{
    /// <summary>The state of a run a person approved (the hub's RunState.Approved).</summary>
    public const string Approved = "Approved";

    /// <summary>The query that lists the runs of one work item: only what is needed to choose one.</summary>
    public const string RunsOfQuery = "SELECT c.id, c.revision, c.createdAt, c.state, c.evaluation FROM c WHERE c.workItemId = @workItemId";

    /// <summary>
    /// The latest assessment of one system: the newest run of its work item that is not an
    /// evaluation run, in whatever state it is, so a caller sees an assessment that still waits
    /// for a person as well as one that was decided. The newest is the run that was started at
    /// the highest revision of the card: the card was sent for that assessment last, whenever
    /// the hub made the record. Two runs of one revision are told apart by the moment their
    /// record was made. With <paramref name="approved"/> it is the newest run a person approved.
    /// The record of an approval stays when the registration or
    /// the standards change afterwards; whether it still covers the system is the state of the
    /// card, which this door does not read.
    /// </summary>
    public async Task<RunAnswer> LatestAsync(long workItemId, bool approved, bool evidence, CancellationToken cancellationToken)
    {
        if (workItemId <= 0)
        {
            return new RunAnswer(400, "A system is a work item, so its id is a whole number above 0. The records of the register are read at the run door, under work item id 0.");
        }

        if (listRuns is null)
        {
            throw new InvalidOperationException("This reader was made without the list of the runs of a work item.");
        }

        // An evaluation run tested a prompt or a snapshot. It was never in front of a reviewer,
        // so it is never the assessment of a system.
        var newest = (await listRuns(workItemId, cancellationToken))
            .Where(run => !run.Evaluation && IsRunId(run.Id) && (!approved || run.State == Approved))
            .OrderByDescending(run => run.Revision)
            .ThenByDescending(run => run.CreatedAt ?? DateTimeOffset.MinValue)
            .ThenByDescending(run => run.Id, StringComparer.Ordinal)
            .FirstOrDefault();
        if (newest is null)
        {
            return new RunAnswer(404, approved
                ? $"No approved assessment of work item {workItemId} is on record."
                : $"No assessment of work item {workItemId} is on record. A system is assessed when its card is moved to Drafting.");
        }

        return await ReadAsync(workItemId, newest.Id, evidence, cancellationToken);
    }

    /// <summary>
    /// The runs in one page of a query answer of the runs container, read from its JSON: the
    /// documents are under "Documents", each with its id, the revision of the card it was started
    /// at, when it was made, its state, and its evaluation label when it has one. A document
    /// without an id is passed over.
    /// </summary>
    public static IReadOnlyList<RunListing> ReadListing(string pageJson)
    {
        using var page = JsonDocument.Parse(pageJson);
        if (!page.RootElement.TryGetProperty("Documents", out var documents) || documents.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var runs = new List<RunListing>();
        foreach (var document in documents.EnumerateArray())
        {
            if (document.ValueKind != JsonValueKind.Object
                || !document.TryGetProperty("id", out var id) || id.ValueKind != JsonValueKind.String)
            {
                continue;
            }

            var made = document.TryGetProperty("createdAt", out var createdAt) && createdAt.ValueKind == JsonValueKind.String
                && DateTimeOffset.TryParse(
                    createdAt.GetString(), System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.AssumeUniversal | System.Globalization.DateTimeStyles.AdjustToUniversal, out var parsed)
                ? parsed
                : (DateTimeOffset?)null;
            var state = document.TryGetProperty("state", out var held) && held.ValueKind == JsonValueKind.String ? held.GetString()! : "";
            var evaluation = document.TryGetProperty("evaluation", out var label)
                && label.ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined);
            var revision = document.TryGetProperty("revision", out var startedAt) && startedAt.ValueKind == JsonValueKind.Number
                && startedAt.TryGetInt32(out var number) ? number : 0;
            runs.Add(new RunListing(id.GetString()!, made, state, evaluation, revision));
        }

        return runs;
    }

    // \z is the very end of the text: a $ also stands before a last line break.
    [GeneratedRegex(@"^run-[0-9a-f]{16}\z", RegexOptions.CultureInvariant)]
    private static partial Regex RunIdPattern();

    public static bool IsRunId(string? text) => text is not null && RunIdPattern().IsMatch(text);

    public async Task<RunAnswer> ReadAsync(long workItemId, string? runId, bool evidence, CancellationToken cancellationToken)
    {
        // 0 is the register: the record of a check of every system is about no single work item.
        if (workItemId < 0)
        {
            return new RunAnswer(400, "The work item id must be a whole number, 0 for a check of the register.");
        }

        if (!IsRunId(runId))
        {
            return new RunAnswer(400, "The run id must look like run- and 16 hexadecimal characters.");
        }

        var stored = await readRun(workItemId, runId!, cancellationToken);
        if (stored is null)
        {
            return new RunAnswer(404, $"No run {runId} for work item {workItemId}. A run that was just asked for appears when the hub takes its event.");
        }

        if (!evidence)
        {
            return new RunAnswer(200, Clean(stored), Json: true, RunId: runId);
        }

        if (!TryEvidenceUri(stored, out var location, out var problem))
        {
            return new RunAnswer(404, $"Run {runId} has no evidence file to read: {problem}");
        }

        var file = await readBlob(location!, cancellationToken);
        return file is null
            ? new RunAnswer(404, $"The evidence file of run {runId} is not at {location}.")
            : new RunAnswer(200, file, Json: true, RunId: runId);
    }

    /// <summary>The stored run record without the store's own properties (_rid, _self, _etag,
    /// _attachments, _ts): what the hub wrote, nothing else.</summary>
    public static string Clean(string storedJson)
    {
        using var document = JsonDocument.Parse(storedJson);
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = true }))
        {
            writer.WriteStartObject();
            foreach (var property in document.RootElement.EnumerateObject())
            {
                if (!property.Name.StartsWith('_'))
                {
                    property.WriteTo(writer);
                }
            }

            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.ToArray());
    }

    /// <summary>The two folders of the evidence container this door reads a file from: the
    /// files of assessments, and the files of draft registrations of the intake. The files of
    /// the drafts of the kind that was there before the intake stay in the container, and this
    /// door no longer reads them.</summary>
    public static readonly IReadOnlyList<string> EvidenceFolders = ["/evidence/assessments/", "/evidence/registration/drafts/"];

    /// <summary>
    /// Where the record says its evidence file is. Only a location that is an evidence file is
    /// followed: https, a blob endpoint of a storage account, the evidence container, an
    /// assessments file or the file of a draft registration.
    /// Anything else is refused with the reason, so this door can never be made to read another
    /// address with the identity's token.
    /// </summary>
    public static bool TryEvidenceUri(string storedJson, out Uri? location, out string? problem)
    {
        location = null;
        using var document = JsonDocument.Parse(storedJson);
        if (!document.RootElement.TryGetProperty("evidenceBlob", out var element)
            || element.ValueKind != JsonValueKind.String
            || element.GetString() is not { Length: > 0 } text)
        {
            problem = "the run has not saved one. It is saved when every requirement has a finding.";
            return false;
        }

        if (!Uri.TryCreate(text, UriKind.Absolute, out var parsed))
        {
            problem = "the record holds a file name, not a location. Runs from before 6 November 2026 kept only the name.";
            return false;
        }

        if (parsed.Scheme != Uri.UriSchemeHttps
            || !parsed.Host.EndsWith(".blob.core.windows.net", StringComparison.OrdinalIgnoreCase)
            || !EvidenceFolders.Any(folder => parsed.AbsolutePath.StartsWith(folder, StringComparison.Ordinal))
            || !parsed.AbsolutePath.EndsWith(".json", StringComparison.Ordinal)
            || parsed.Query.Length > 0)
        {
            problem = "the location in the record is not an evidence file in an evidence container.";
            return false;
        }

        location = parsed;
        problem = null;
        return true;
    }
}

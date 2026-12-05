using System.Text.Json;
using System.Text.RegularExpressions;

namespace Gatehouse.Core;

/// <summary>The event types in version 1. See the architecture, section 3.</summary>
public static class EventTypes
{
    public const string AssessmentRequested = "AssessmentRequested";
    public const string ReassessmentRequired = "ReassessmentRequired";
    public const string RequirementRequested = "RequirementRequested";
    public const string GateApproved = "GateApproved";
    public const string DraftRejected = "DraftRejected";
    public const string DraftReady = "DraftReady";
    public const string RunFailed = "RunFailed";
    public const string GateReminder = "GateReminder";

    /// <summary>A governed work item was created in a state no trigger rule acts on. Audit only.</summary>
    public const string WorkItemCreated = "WorkItemCreated";

    /// <summary>A governed work item changed state and no trigger rule acts on it (for example
    /// Drafting to Awaiting approval, or back to New). Audit only.</summary>
    public const string StateChanged = "StateChanged";

    /// <summary>The run records of one system are to be previewed for a deletion, or deleted
    /// (essential outcome 3A; 11 Nov 2026). It comes from a door of the Intake, never from a
    /// card: no move on the board deletes a record.</summary>
    public const string RecordsDeletionRequested = "RecordsDeletionRequested";

    /// <summary>A run record, or its evidence file, was read through a door of the Intake
    /// (essential outcome 3: access is monitored; 11 Nov 2026). Audit only: the timeline of the
    /// work item keeps which run was read, through which door and when, and the note the caller
    /// gave of itself. The hub never acts on it.</summary>
    public const string RecordRead = "RecordRead";

    /// <summary>A system sent its measured results through a door of the Intake (essential
    /// outcomes 2A and 6C; 12 Nov 2026). The event carries the results file itself, because the
    /// file has no other home yet: the hub attaches it to the card of the system, where the
    /// next assessment finds it like a file a person attached.</summary>
    public const string ResultsProvided = "ResultsProvided";

    public static readonly IReadOnlySet<string> All = new HashSet<string>
    {
        AssessmentRequested, ReassessmentRequired, RequirementRequested, GateApproved,
        DraftRejected, DraftReady, RunFailed, GateReminder, WorkItemCreated, StateChanged,
        RecordsDeletionRequested, RecordRead, ResultsProvided,
    };

    /// <summary>
    /// Events that exist only so the audit timeline has the full story: every creation and every
    /// state change, by a person or by Gatehouse. worker-sub's type filter excludes them, so the
    /// hub never acts on them; audit-sub has no filter, so every one lands on the timeline. A
    /// contract test keeps this list and the worker-sub filter in infra/07-messaging.bicep apart.
    /// </summary>
    public static readonly IReadOnlySet<string> InformationOnly = new HashSet<string>
    {
        WorkItemCreated, StateChanged, RecordRead,
    };
}

/// <summary>A CloudEvent as Gatehouse uses it. Content never rides in the event; the hub fetches the
/// work item. FromState and ToState are the state change behind the event when there was one (an
/// update), or the starting state with no FromState (a creation); they are metadata, not content.</summary>
public sealed record GatehouseEvent(
    string Id,
    string Type,
    string Source,
    string Subject,
    long WorkItemId,
    int Revision,
    int? Phase,
    string? RequestedById,
    string? RequestedByName,
    DateTimeOffset? Time,
    string? FromState = null,
    string? ToState = null,
    string? CommentSha256 = null,
    int? CommentLength = null,
    EvaluationRequest? Evaluation = null,
    ReassessmentRequest? Reassessment = null,
    DeletionRequest? Deletion = null,
    ReadNote? Read = null,
    SentResults? Results = null,
    // The type the board gives the work item, on an event that reports a change of one (12 Nov
    // 2026; finding F26): AISystem for the card of a system, Finding for a finding under it. It
    // is there for a system that listens, so that it can tell one from the other. The hub does
    // not take the word of an event for it: what a card is, it reads from the card.
    string? WorkItemType = null,
    DraftEvaluationRequest? DraftEvaluation = null);

/// <summary>
/// A draft registration of the intake asked for as an evaluation run (slice 3 of
/// docs/intake/plan.md; the form is the one built on 27 Nov 2026 for another kind of draft):
/// one source of the test set that ships with the hub, on a named prompt version. It stands on
/// a RequirementRequested event about no work item, so its work item id is 0 and its phase is
/// 1, the first gate: the name of that event is older than the intake, and the intake gets an
/// event of its own when it goes live (plan, section 17). The event carries no content: it
/// names the source, and the hub reads the source from its own files. The run writes a record
/// and its evidence and touches no card of the board, so a prompt of the intake is graded
/// before it is live. The label keeps two runs of one source on one prompt apart. Judge names
/// the deployment that drafts, by the name the configuration of the hub gives it, in place of
/// the one the hub serves with. A RequirementRequested event without this part is a
/// Requirement card of the board, and the hub does with it what it did before.
/// </summary>
public sealed record DraftEvaluationRequest(string PromptVersion, string Label, string Source, string? Judge = null)
{
    /// <summary>The gate a draft evaluation is about, as the phase of its event.</summary>
    public const int Gate = 1;

    /// <summary>The name of a source of the test set: the name of its file without the ending,
    /// by the rule of the name of a register entry. Nothing that could walk out of the folder.</summary>
    public static bool IsSourceName(string? name) => EvaluationRequest.IsEntryName(name);

    /// <summary>The name of a prompt file without its ending, by the rule the evaluation door
    /// holds a prompt version to: the hub looks a file up with it.</summary>
    public static bool IsPromptVersion(string? name) =>
        name is { Length: >= 1 and <= 64 }
        && char.IsAsciiLetterOrDigit(name[0])
        && name.All(character => char.IsAsciiLetterOrDigit(character) || character is '.' or '_' or '-');

    /// <summary>A label, by the rule the evaluation door holds one to: 1 to 80 signs, letters,
    /// digits, space and . _ / : # -, starting with a letter or a digit.</summary>
    public static bool IsLabel(string? label) =>
        label is { Length: >= 1 and <= 80 }
        && char.IsAsciiLetterOrDigit(label[0])
        && label.All(character => char.IsAsciiLetterOrDigit(character) || character is ' ' or '.' or '_' or '/' or ':' or '#' or '-');
}

/// <summary>
/// One results file a system sent through the results door, named on a ResultsProvided event
/// about the work item of that system (essential outcomes 2A and 6C; 12 Nov 2026). Content
/// never rides in an event, and a results file is content. So the door keeps the file in its
/// own store (<see cref="StagedResults"/>), and the event only names it. Name is the name the
/// file gets on the card: door-, the day the numbers were measured, the first twelve signs of
/// the hash, and the ending of a results file. Sha256 is the hash of its bytes in UTF-8, and
/// Bytes is how many they are. Label is what the sender calls this delivery: a label already
/// used for the same file is a replay, and the same file under a new label is a new delivery
/// with its own record. The hub fetches the file by the id of the delivery and holds it
/// against the hash before it uses it.
/// </summary>
public sealed record SentResults(string Name, string Sha256, long Bytes, string Label);

/// <summary>
/// An assessment asked for as an evaluation run: one card on a named prompt version and a named
/// snapshot, whatever is live. It writes a run record and its evidence and never touches the
/// card, so a new prompt or snapshot is graded before it goes live. The label keeps two runs of
/// the same card, prompt and snapshot apart ("run 1", "run 2"), which is how agreement between
/// runs is measured.
///
/// Entry names a register entry in place of a card (11 Nov 2026): a file of the register that
/// ships with the hub, as the prompt files do. A prompt is tested on systems it has never seen,
/// and such test systems need not stand on the board. The event still carries no content: it
/// names the entry, and the hub reads the registration from its own files. Such a request is
/// about no work item, so its work item id is 0.
///
/// Judge names the judge the run is asked of, in place of the one the hub serves with (13 Nov
/// 2026; essential outcome 3A): a deployment the operator named in the configuration of the
/// hub, for example one that processes in Canada. So a model is graded on the register before
/// it serves a card. The event names the judge and nothing more: the hub holds where it is.
/// </summary>
public sealed record EvaluationRequest(string PromptVersion, string SnapshotId, string Label, string? Entry = null, string? Judge = null)
{
    /// <summary>The name of a register entry: the file name without its extension, lower case
    /// letters, digits and hyphens. Nothing that could walk out of the register folder.</summary>
    public static bool IsEntryName(string? name) =>
        name is { Length: >= 1 and <= 64 }
        && (char.IsAsciiLetterLower(name[0]) || char.IsAsciiDigit(name[0]))
        && name.All(character => char.IsAsciiLetterLower(character) || char.IsAsciiDigit(character) || character == '-');

    /// <summary>The name of a judge, as the configuration of the hub names it: lower case
    /// letters, digits and hyphens, at most 32. It is a part of a configuration key.</summary>
    public static bool IsJudgeName(string? name) =>
        name is { Length: >= 1 and <= 32 }
        && (char.IsAsciiLetterLower(name[0]) || char.IsAsciiDigit(name[0]))
        && name.All(character => char.IsAsciiLetterLower(character) || char.IsAsciiDigit(character) || character == '-');
}

/// <summary>
/// A check of the whole register against one snapshot of the standards, carried by a
/// ReassessmentRequired event: every approved system is held against the snapshot, and the ones
/// whose assessment would read something else are named with what changed. Mode "preview" only
/// looks and writes nothing on a card. Mode "flag" also sends each of those systems back to New
/// with the reason, for a person to start the new assessment. The event is about no single
/// work item, so its work item id is 0. The label keeps two checks of one snapshot apart.
/// </summary>
public sealed record ReassessmentRequest(string SnapshotId, string Mode, string Label, PagesWatch? Watch = null);

/// <summary>
/// What the daily timer saw when it held the official pages against what is published
/// (essential outcome 1, the word continuous; 13 Nov 2026). It rides on the preview the timer
/// asks for, so that one record a day says both things with one time: whether a page changed
/// at its source, and whether an approved system must be assessed again.
///
/// It holds names and counts, and never a text of a page: content does not ride in an event.
/// PredictedSnapshotId is the snapshot a publish would make now, and Chunks how many chunks the
/// pages give. Documents names each document whose pages no longer give what is published,
/// with how many requirements a publish would add, retire and change. It is empty when every
/// page gives what is published. NotDone says why the pages could not be held against it: then
/// nothing else is said, and the record shows that the watch was not done. It is never silent.
/// </summary>
public sealed record PagesWatch(string? PredictedSnapshotId, int Chunks, IReadOnlyList<WatchedDocument> Documents, string? NotDone = null)
{
    public const int DocumentsAtMost = 50;
    public const int NameCharsAtMost = 200;
    public const int NotDoneCharsAtMost = 400;

    /// <summary>True when the watch was done and every page gives what is published.</summary>
    public bool AsPublished => NotDone is null && Documents.Count == 0;

    /// <summary>A watch that could not be done, with the reason cut to what a record keeps.</summary>
    public static PagesWatch Failed(string why)
    {
        var text = new string((string.IsNullOrWhiteSpace(why) ? "no reason was given" : why.Trim())
            .Select(letter => char.IsControl(letter) ? ' ' : letter).ToArray());
        return new PagesWatch(null, 0, [], text.Length <= NotDoneCharsAtMost ? text : text[..NotDoneCharsAtMost]);
    }

    /// <summary>
    /// Reads the watch of an event. Every part is held: a watch that is half said is refused
    /// with the reason, so that a record never shows a watch the timer did not make.
    /// </summary>
    public static bool TryRead(JsonElement element, out PagesWatch? watch, out string? problem)
    {
        watch = null;
        problem = "data.reassessment.watch must say what the timer saw: predictedSnapshotId, chunks and documents (each with name, new, retire, changed), or notDone with the reason.";
        if (element.ValueKind != JsonValueKind.Object)
        {
            return false;
        }

        if (element.TryGetProperty("notDone", out var notDone) && notDone.ValueKind != JsonValueKind.Null)
        {
            if (notDone.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(notDone.GetString())
                || notDone.GetString()!.Length > NotDoneCharsAtMost || notDone.GetString()!.Any(char.IsControl))
            {
                problem = $"data.reassessment.watch.notDone must be a reason in one line of at most {NotDoneCharsAtMost} characters.";
                return false;
            }

            // A watch that was not done says nothing else: no count stands beside the reason.
            if (element.EnumerateObject().Any(property => property.Name != "notDone" && property.Value.ValueKind != JsonValueKind.Null
                    && !(property.Name == "chunks" && property.Value.ValueKind == JsonValueKind.Number && property.Value.TryGetInt32(out var none) && none == 0)
                    && !(property.Name == "documents" && property.Value.ValueKind == JsonValueKind.Array && property.Value.GetArrayLength() == 0)))
            {
                problem = "data.reassessment.watch says notDone and something else: a watch that was not done holds the reason and nothing more.";
                return false;
            }

            watch = new PagesWatch(null, 0, [], notDone.GetString());
            problem = null;
            return true;
        }

        if (!element.TryGetProperty("predictedSnapshotId", out var predicted) || predicted.ValueKind != JsonValueKind.String
            || !IsSnapshotId(predicted.GetString())
            || !element.TryGetProperty("chunks", out var chunks) || chunks.ValueKind != JsonValueKind.Number
            || !chunks.TryGetInt32(out var chunkCount) || chunkCount < 0
            || !element.TryGetProperty("documents", out var documents) || documents.ValueKind != JsonValueKind.Array)
        {
            return false;
        }

        if (documents.GetArrayLength() > DocumentsAtMost)
        {
            problem = $"data.reassessment.watch.documents names more than {DocumentsAtMost} documents.";
            return false;
        }

        var named = new List<WatchedDocument>();
        foreach (var document in documents.EnumerateArray())
        {
            if (document.ValueKind != JsonValueKind.Object
                || !document.TryGetProperty("name", out var name) || name.ValueKind != JsonValueKind.String
                || string.IsNullOrWhiteSpace(name.GetString()) || name.GetString()!.Length > NameCharsAtMost || name.GetString()!.Any(char.IsControl)
                || !Count(document, "new", out var added) || !Count(document, "retire", out var retired) || !Count(document, "changed", out var changed))
            {
                return false;
            }

            if (added + retired + changed == 0)
            {
                problem = "data.reassessment.watch.documents names a document with nothing to add, to retire or to change: only a document that differs is named.";
                return false;
            }

            if (named.Any(one => one.Name == name.GetString()))
            {
                problem = "data.reassessment.watch.documents names a document twice.";
                return false;
            }

            named.Add(new WatchedDocument(name.GetString()!, added, retired, changed));
        }

        watch = new PagesWatch(predicted.GetString(), chunkCount, named);
        problem = null;
        return true;
    }

    private static bool Count(JsonElement document, string name, out int count)
    {
        count = 0;
        return document.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number
            && value.TryGetInt32(out count) && count >= 0;
    }

    /// <summary>The form of the id of a published snapshot: snap- and 16 hexadecimal characters.</summary>
    public static bool IsSnapshotId(string? text) =>
        text is { Length: 21 } && text.StartsWith("snap-", StringComparison.Ordinal)
        && text.AsSpan(5).ToString().All(letter => letter is (>= '0' and <= '9') or (>= 'a' and <= 'f'));
}

/// <summary>One document whose pages no longer give what is published: how many requirements
/// a publish would add, retire and change. A name and three counts, and no text.</summary>
public sealed record WatchedDocument(string Name, int New, int Retire, int Changed);

public static class ReassessmentModes
{
    public const string Preview = "preview";
    public const string Flag = "flag";

    public static readonly IReadOnlySet<string> All = new HashSet<string> { Preview, Flag };
}

/// <summary>
/// The run records of one system, to be named or to be deleted, carried by a
/// RecordsDeletionRequested event about the work item of that system (essential outcome 3A;
/// docs/data-control-design.md, section 7). Mode "preview" names the records and deletes
/// nothing. Mode "delete" deletes them, and only when they are still what a preview named:
/// Expect is the fingerprint that preview gave (RunIdentity.ComputeDeletionFingerprint), and a
/// delete without one is not a request. The label keeps two requests about one system apart.
/// The event is about the work item, so it waits its turn in the queue session of that work
/// item, behind its assessments.
/// </summary>
public sealed record DeletionRequest(string Mode, string Label, string? Expect = null);

/// <summary>
/// What a RecordRead event says: which run was read, through which door of the Intake, and
/// whether it was the evidence file of the run that was answered. No content of the record
/// rides in it. Who read is the note in requested_by: the doors take a key today, so it is what
/// the caller says of itself and not a proven identity.
/// </summary>
public sealed record ReadNote(string RunId, string Door, bool Evidence);

public static class DeletionModes
{
    public const string Preview = "preview";
    public const string Delete = "delete";

    public static readonly IReadOnlySet<string> All = new HashSet<string> { Preview, Delete };
}

public readonly record struct ParseResult(GatehouseEvent? Event, string? Error)
{
    public bool Ok => Event is not null;
}

/// <summary>
/// Reads and checks one CloudEvent. A bad event is refused with a reason, because Service Bus
/// would otherwise dead letter it later with no explanation. The rule from the 1 November
/// decision: data.workItemId must be a number.
/// </summary>
public static class GatehouseEventParser
{
    private static readonly Regex SubjectPattern =
        new(@"^workitems/(?<id>\d+)/revisions/(?<rev>\d+)\z", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    public static ParseResult Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return Fail("The event body is empty.");
        }

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json);
        }
        catch (JsonException)
        {
            return Fail("The event body is not valid JSON.");
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return Fail("The event must be a JSON object.");
            }

            if (!TryString(root, "specversion", out var specVersion) || specVersion != "1.0")
            {
                return Fail("specversion must be \"1.0\".");
            }

            if (!TryString(root, "id", out var id)) return Fail("id is missing.");
            if (!TryString(root, "source", out var source)) return Fail("source is missing.");
            if (!TryString(root, "type", out var type)) return Fail("type is missing.");
            if (!EventTypes.All.Contains(type)) return Fail($"The event type \"{type}\" is not known.");
            if (!TryString(root, "subject", out var subject)) return Fail("subject is missing.");

            var match = SubjectPattern.Match(subject);
            if (!match.Success)
            {
                return Fail("subject must look like workitems/{id}/revisions/{revision}.");
            }

            if (!root.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Object)
            {
                return Fail("data is missing.");
            }

            if (!data.TryGetProperty("workItemId", out var idElement)
                || idElement.ValueKind != JsonValueKind.Number
                || !idElement.TryGetInt64(out var workItemId))
            {
                return Fail("data.workItemId must be a number.");
            }

            if (!data.TryGetProperty("revision", out var revisionElement)
                || revisionElement.ValueKind != JsonValueKind.Number
                || !revisionElement.TryGetInt32(out var revision))
            {
                return Fail("data.revision must be a number.");
            }

            int? phase = null;
            if (data.TryGetProperty("phase", out var phaseElement))
            {
                if (phaseElement.ValueKind != JsonValueKind.Number || !phaseElement.TryGetInt32(out var phaseValue))
                {
                    return Fail("data.phase must be a number when it is present.");
                }
                phase = phaseValue;
            }

            if (!long.TryParse(match.Groups["id"].Value, out var subjectId) || subjectId != workItemId)
            {
                return Fail("The work item id in subject does not match data.workItemId.");
            }

            if (!int.TryParse(match.Groups["rev"].Value, out var subjectRevision) || subjectRevision != revision)
            {
                return Fail("The revision in subject does not match data.revision.");
            }

            // Optional: the CloudEvents time attribute. The Intake writes it; the audit
            // projection records it as the moment the thing happened. Present but
            // unreadable refuses the event, like every other malformed field.
            DateTimeOffset? time = null;
            if (root.TryGetProperty("time", out var timeElement))
            {
                if (timeElement.ValueKind != JsonValueKind.String
                    || !timeElement.TryGetDateTimeOffset(out var timeValue))
                {
                    return Fail("time must be an RFC 3339 timestamp when it is present.");
                }
                time = timeValue;
            }

            // Optional: who asked, as {id, name} per the 1 November convention.
            string? requestedById = null;
            string? requestedByName = null;
            if (data.TryGetProperty("requested_by", out var requestedBy) && requestedBy.ValueKind == JsonValueKind.Object)
            {
                if (requestedBy.TryGetProperty("id", out var byId) && byId.ValueKind == JsonValueKind.String)
                {
                    requestedById = byId.GetString();
                }
                if (requestedBy.TryGetProperty("name", out var byName) && byName.ValueKind == JsonValueKind.String)
                {
                    requestedByName = byName.GetString();
                }
            }

            // Optional: the state change behind the event. Present but not a string refuses it.
            if (!TryOptionalString(data, "workItemType", out var workItemType)) return Fail("data.workItemType must be a string when it is present.");
            if (!TryOptionalString(data, "fromState", out var fromState)) return Fail("data.fromState must be a string when it is present.");
            if (!TryOptionalString(data, "toState", out var toState)) return Fail("data.toState must be a string when it is present.");

            // Optional: the fingerprint of a comment saved with the change (never its text).
            if (!TryOptionalString(data, "commentSha256", out var commentSha256)) return Fail("data.commentSha256 must be a string when it is present.");
            if (!TryOptionalInt(data, "commentLength", out var commentLength)) return Fail("data.commentLength must be a whole number when it is present.");

            // Optional: an evaluation run. The three texts together name the run, so all are needed.
            EvaluationRequest? evaluation = null;
            if (data.TryGetProperty("evaluation", out var evaluationElement) && evaluationElement.ValueKind != JsonValueKind.Null)
            {
                if (evaluationElement.ValueKind != JsonValueKind.Object
                    || !TryString(evaluationElement, "promptVersion", out var evaluationPrompt)
                    || !TryString(evaluationElement, "snapshotId", out var evaluationSnapshot)
                    || !TryString(evaluationElement, "label", out var evaluationLabel))
                {
                    return Fail("data.evaluation must hold promptVersion, snapshotId and label, each a text that is not empty.");
                }

                // Optional: a register entry in place of a card. The name is checked here, because
                // the hub makes a file name from it.
                if (!TryOptionalString(evaluationElement, "entry", out var evaluationEntry)
                    || (evaluationEntry is not null && !EvaluationRequest.IsEntryName(evaluationEntry)))
                {
                    return Fail("data.evaluation.entry must be the name of a register entry when it is present: lower case letters, digits and hyphens.");
                }

                // One or the other, never both and never neither: a card has an id above 0, and an
                // entry is about no work item. Only an assessment can be an evaluation of an entry.
                if (evaluationEntry is not null && (workItemId != 0 || type != EventTypes.AssessmentRequested))
                {
                    return Fail("data.evaluation.entry belongs on an AssessmentRequested event with work item id 0: a register entry is not a work item.");
                }

                // Optional: the judge the run is asked of. The name is checked here, because the
                // hub looks a configuration key up with it.
                if (!TryOptionalString(evaluationElement, "judge", out var evaluationJudge)
                    || (evaluationJudge is not null && !EvaluationRequest.IsJudgeName(evaluationJudge)))
                {
                    return Fail("data.evaluation.judge must be the name of a judge when it is present: lower case letters, digits and hyphens, at most 32.");
                }

                evaluation = new EvaluationRequest(evaluationPrompt, evaluationSnapshot, evaluationLabel, evaluationEntry, evaluationJudge);
            }

            // Optional: a draft registration as an evaluation run. The shape is closed, so no
            // text of a source can ride along, and each name is held to its rule here: the hub
            // looks a file of its image up by the source and by the prompt version, and writes
            // both on the timeline. It stands on a RequirementRequested event about no work
            // item at phase 1, and never beside an evaluation of an assessment.
            DraftEvaluationRequest? draftEvaluation = null;
            if (data.TryGetProperty("draftEvaluation", out var draftElement) && draftElement.ValueKind != JsonValueKind.Null)
            {
                if (draftElement.ValueKind != JsonValueKind.Object
                    || draftElement.EnumerateObject().Any(part => part.Name is not ("promptVersion" or "label" or "source" or "judge"))
                    || !TryString(draftElement, "promptVersion", out var draftPrompt)
                    || !TryString(draftElement, "label", out var draftLabel)
                    || !TryString(draftElement, "source", out var draftSource)
                    || !DraftEvaluationRequest.IsPromptVersion(draftPrompt)
                    || !DraftEvaluationRequest.IsLabel(draftLabel)
                    || !DraftEvaluationRequest.IsSourceName(draftSource))
                {
                    return Fail(
                        "data.draftEvaluation must hold promptVersion (the name of a prompt file), label (1 to 80 signs) and source " +
                        "(the name of a source of the test set: lower case letters, digits and hyphens), and beside them only judge.");
                }

                if (!TryOptionalString(draftElement, "judge", out var draftJudge)
                    || (draftJudge is not null && !EvaluationRequest.IsJudgeName(draftJudge)))
                {
                    return Fail("data.draftEvaluation.judge must be the name of a judge when it is present: lower case letters, digits and hyphens, at most 32.");
                }

                if (type != EventTypes.RequirementRequested || workItemId != 0 || revision != 0
                    || phase != DraftEvaluationRequest.Gate || evaluation is not null)
                {
                    return Fail(
                        "data.draftEvaluation belongs on a RequirementRequested event with work item id 0, revision 0 and phase 1, " +
                        "that asks for nothing else: a source of the test set is not a work item.");
                }

                draftEvaluation = new DraftEvaluationRequest(draftPrompt, draftLabel, draftSource, draftJudge);
            }

            // Optional: a check of the register. A half named one is refused, and so is one on an
            // event of another type or about one work item: it must never be read as an assessment.
            ReassessmentRequest? reassessment = null;
            if (data.TryGetProperty("reassessment", out var reassessmentElement) && reassessmentElement.ValueKind != JsonValueKind.Null)
            {
                if (reassessmentElement.ValueKind != JsonValueKind.Object
                    || !TryString(reassessmentElement, "snapshotId", out var reassessmentSnapshot)
                    || !TryString(reassessmentElement, "mode", out var reassessmentMode)
                    || !ReassessmentModes.All.Contains(reassessmentMode)
                    || !TryString(reassessmentElement, "label", out var reassessmentLabel))
                {
                    return Fail("data.reassessment must hold snapshotId, mode (preview or flag) and label, each a text that is not empty.");
                }

                if (type != EventTypes.ReassessmentRequired || workItemId != 0 || evaluation is not null)
                {
                    return Fail("data.reassessment belongs on a ReassessmentRequired event with work item id 0 and no evaluation: it is about the whole register.");
                }

                // Optional: what the daily timer saw of the official pages. It rides on a preview
                // and on nothing else: a flag is asked for by a person and carries no watch.
                PagesWatch? watch = null;
                if (reassessmentElement.TryGetProperty("watch", out var watchElement) && watchElement.ValueKind != JsonValueKind.Null)
                {
                    if (!PagesWatch.TryRead(watchElement, out watch, out var watchProblem))
                    {
                        return Fail(watchProblem!);
                    }

                    if (reassessmentMode != ReassessmentModes.Preview)
                    {
                        return Fail("data.reassessment.watch rides on a preview: a flag is asked for by a person and carries no watch.");
                    }
                }

                reassessment = new ReassessmentRequest(reassessmentSnapshot, reassessmentMode, reassessmentLabel, watch);
            }

            // An evaluation about no work item must say what it judges. Asked after the check of
            // the register is read, so an event that is both is refused as that, with its reason.
            if (evaluation is { Entry: null } && workItemId == 0)
            {
                return Fail("An evaluation with work item id 0 must name a register entry in data.evaluation.entry.");
            }

            // Optional: a deletion of the run records of one system. Every part is checked, and
            // so is where it stands: it must never be read as an assessment, a decision or a
            // check, and an event of its type that asks for nothing is not an event.
            DeletionRequest? deletion = null;
            if (data.TryGetProperty("deletion", out var deletionElement) && deletionElement.ValueKind != JsonValueKind.Null)
            {
                const string shape =
                    "data.deletion must hold mode (preview or delete) and label, each a text that is not empty. " +
                    "A delete also holds expect, the fingerprint of the preview it follows: del- and 16 hexadecimal characters. A preview holds no expect.";
                if (deletionElement.ValueKind != JsonValueKind.Object
                    || !TryString(deletionElement, "mode", out var deletionMode)
                    || !DeletionModes.All.Contains(deletionMode)
                    || !TryString(deletionElement, "label", out var deletionLabel)
                    || !TryOptionalString(deletionElement, "expect", out var deletionExpect))
                {
                    return Fail(shape);
                }

                if (deletionMode == DeletionModes.Delete ? !RunIdentity.IsDeletionFingerprint(deletionExpect) : deletionExpect is not null)
                {
                    return Fail(shape);
                }

                if (type != EventTypes.RecordsDeletionRequested || workItemId <= 0 || evaluation is not null || reassessment is not null)
                {
                    return Fail(
                        "data.deletion belongs on a RecordsDeletionRequested event about one work item, with an id above 0, " +
                        "and with no evaluation and no check of the register: it names the system whose records are deleted.");
                }

                deletion = new DeletionRequest(deletionMode, deletionLabel, deletionExpect);
            }

            if (type == EventTypes.RecordsDeletionRequested && deletion is null)
            {
                return Fail("A RecordsDeletionRequested event must say what it asks in data.deletion: mode and label.");
            }

            // Optional: the note of a read. It stands on a RecordRead event and on no other, and
            // such an event without it says nothing.
            ReadNote? read = null;
            if (data.TryGetProperty("read", out var readElement) && readElement.ValueKind != JsonValueKind.Null)
            {
                if (readElement.ValueKind != JsonValueKind.Object
                    || !TryString(readElement, "runId", out var readRun)
                    || !TryString(readElement, "door", out var readDoor)
                    || !readElement.TryGetProperty("evidence", out var readEvidence)
                    || readEvidence.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                {
                    return Fail("data.read must hold runId and door, each a text that is not empty, and evidence, true or false.");
                }

                // A check of the register and a deletion were already held to their own types above.
                if (type != EventTypes.RecordRead || evaluation is not null)
                {
                    return Fail("data.read belongs on a RecordRead event that asks for nothing: it says that a run record was read.");
                }

                read = new ReadNote(readRun, readDoor, readEvidence.GetBoolean());
            }

            if (type == EventTypes.RecordRead && read is null)
            {
                return Fail("A RecordRead event must say what was read in data.read: runId, door and evidence.");
            }

            // Optional: the name of one results file from the results door. It stands on a
            // ResultsProvided event about one system and on no other, and such an event without
            // it says nothing. The shape is closed, so the file itself can never ride along.
            SentResults? results = null;
            if (data.TryGetProperty("results", out var resultsElement) && resultsElement.ValueKind != JsonValueKind.Null)
            {
                if (resultsElement.ValueKind != JsonValueKind.Object
                    || resultsElement.EnumerateObject().Any(part => part.Name is not ("label" or "name" or "sha256" or "bytes"))
                    || !TryString(resultsElement, "label", out var resultsLabel)
                    || !TryString(resultsElement, "name", out var resultsName)
                    || !TryString(resultsElement, "sha256", out var resultsSha)
                    || !resultsElement.TryGetProperty("bytes", out var resultsSize)
                    || resultsSize.ValueKind != JsonValueKind.Number
                    || !resultsSize.TryGetInt64(out var resultsBytes)
                    || resultsBytes is < 1 or > ResultsFile.BytesAtMost
                    || !ResultsFile.IsDoorName(resultsName)
                    || !ResultsFile.IsSha256(resultsSha)
                    || !resultsName.Contains("-" + resultsSha[..ResultsFile.DoorHashSigns] + ".", StringComparison.Ordinal))
                {
                    return Fail(
                        "data.results must hold label (a text that is not empty), name (door-, a day, the first twelve signs of the hash and .measures.json), " +
                        $"sha256 (64 hexadecimal signs in small letters) and bytes (the size of the file, a whole number from 1 to {ResultsFile.BytesAtMost}), " +
                        "and nothing else. The file itself never rides in an event.");
                }

                // A check of the register, a deletion and the note of a read were already held to
                // their own types above, so none of them can stand beside results here.
                if (type != EventTypes.ResultsProvided || workItemId <= 0 || evaluation is not null)
                {
                    return Fail("data.results belongs on a ResultsProvided event about one work item, with an id above 0, that asks for nothing else.");
                }

                results = new SentResults(resultsName, resultsSha, resultsBytes, resultsLabel);
            }

            if (type == EventTypes.ResultsProvided && results is null)
            {
                return Fail("A ResultsProvided event must name the file in data.results: label, name, sha256 and bytes.");
            }

            return new ParseResult(
                new GatehouseEvent(
                    id, type, source, subject, workItemId, revision, phase, requestedById, requestedByName, time,
                    fromState, toState, commentSha256, commentLength, evaluation, reassessment, deletion, read, results,
                    string.IsNullOrWhiteSpace(workItemType) ? null : workItemType, draftEvaluation),
                null);
        }
    }

    private static bool TryString(JsonElement element, string name, out string value)
    {
        value = string.Empty;
        if (!element.TryGetProperty(name, out var property) || property.ValueKind != JsonValueKind.String)
        {
            return false;
        }

        var text = property.GetString();
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        value = text;
        return true;
    }

    /// <summary>Absent or null is fine (value null); a string is read; anything else is refused.</summary>
    private static bool TryOptionalString(JsonElement element, string name, out string? value)
    {
        value = null;
        if (!element.TryGetProperty(name, out var property) || property.ValueKind == JsonValueKind.Null)
        {
            return true;
        }

        if (property.ValueKind != JsonValueKind.String)
        {
            return false;
        }

        value = property.GetString();
        return true;
    }

    /// <summary>Absent or null is fine (value null); a whole number is read; anything else is refused.</summary>
    private static bool TryOptionalInt(JsonElement element, string name, out int? value)
    {
        value = null;
        if (!element.TryGetProperty(name, out var property) || property.ValueKind == JsonValueKind.Null)
        {
            return true;
        }

        if (property.ValueKind != JsonValueKind.Number || !property.TryGetInt32(out var number))
        {
            return false;
        }

        value = number;
        return true;
    }

    private static ParseResult Fail(string error) => new(null, error);
}

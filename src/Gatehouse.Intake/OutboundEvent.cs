using System.Text.Json;
using System.Text.Json.Serialization;
using Gatehouse.Core;

namespace Gatehouse.Intake;

/// <summary>Who asked, as {id, name}. On an event of a card it is taken from the service hook:
/// the person who moved the card, never the service itself. On an event of a door the name is
/// the note the caller gave of itself, and the id is who signed in at the door, as "principal"
/// and twelve signs (DoorSignIn), or null at a door that asks for no sign in.</summary>
public sealed record RequestedBy(
    [property: JsonPropertyName("id")] string? Id,
    [property: JsonPropertyName("name")] string? Name);

/// <summary>An evaluation request as it rides in the event data: the prompt version, the
/// snapshot and the label the hub's evaluation run uses (Gatehouse.Core, EvaluationRequest).</summary>
public sealed record EvaluationData(
    [property: JsonPropertyName("promptVersion")] string PromptVersion,
    [property: JsonPropertyName("snapshotId")] string SnapshotId,
    [property: JsonPropertyName("label")] string Label,
    [property: JsonPropertyName("entry"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Entry = null,
    [property: JsonPropertyName("judge"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Judge = null);

/// <summary>A request for a draft registration as it rides in the event data: the prompt
/// version, the label and the name of the source of the test set (Gatehouse.Core,
/// DraftEvaluationRequest). The name of the source, never its text.</summary>
public sealed record DraftEvaluationData(
    [property: JsonPropertyName("promptVersion")] string PromptVersion,
    [property: JsonPropertyName("label")] string Label,
    [property: JsonPropertyName("source")] string Source,
    [property: JsonPropertyName("judge"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Judge = null);

/// <summary>A check of the register as it rides in the event data: the snapshot, the mode and
/// the label (Gatehouse.Core, ReassessmentRequest).</summary>
public sealed record ReassessmentData(
    [property: JsonPropertyName("snapshotId")] string SnapshotId,
    [property: JsonPropertyName("mode")] string Mode,
    [property: JsonPropertyName("label")] string Label,
    [property: JsonPropertyName("watch"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] WatchData? Watch = null);

/// <summary>What the daily timer saw of the official pages, as it rides on its preview
/// (Gatehouse.Core, PagesWatch): names and counts, and no text of a page. A watch that was not
/// done holds the reason and nothing else.</summary>
public sealed record WatchData(
    [property: JsonPropertyName("predictedSnapshotId"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? PredictedSnapshotId,
    [property: JsonPropertyName("chunks"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Chunks,
    [property: JsonPropertyName("documents"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<WatchedDocumentData>? Documents,
    [property: JsonPropertyName("notDone"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? NotDone = null)
{
    public static WatchData? Of(PagesWatch? watch) => watch switch
    {
        null => null,
        { NotDone: not null } => new WatchData(null, null, null, watch.NotDone),
        _ => new WatchData(
            watch.PredictedSnapshotId, watch.Chunks,
            watch.Documents.Select(document => new WatchedDocumentData(document.Name, document.New, document.Retire, document.Changed)).ToArray()),
    };
}

public sealed record WatchedDocumentData(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("new")] int New,
    [property: JsonPropertyName("retire")] int Retire,
    [property: JsonPropertyName("changed")] int Changed);

/// <summary>A deletion of the run records of one system as it rides in the event data: the
/// mode, the label and, for a delete, the fingerprint of the preview it follows
/// (Gatehouse.Core, DeletionRequest).</summary>
public sealed record DeletionData(
    [property: JsonPropertyName("mode")] string Mode,
    [property: JsonPropertyName("label")] string Label,
    [property: JsonPropertyName("expect"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Expect = null);

/// <summary>The note of a read as it rides in the event data: the run, the door and whether the
/// evidence file was answered (Gatehouse.Core, ReadNote).</summary>
/// <summary>The name of one results file from the results door: the label of the delivery,
/// the name the file gets on the card, the hash of its content and its size. The file itself
/// waits in the store of the door: content never rides in an event.</summary>
public sealed record ResultsData(
    [property: JsonPropertyName("label")] string Label,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("sha256")] string Sha256,
    [property: JsonPropertyName("bytes")] long Bytes);

public sealed record ReadData(
    [property: JsonPropertyName("runId")] string RunId,
    [property: JsonPropertyName("door")] string Door,
    [property: JsonPropertyName("evidence")] bool Evidence);

/// <summary>
/// The data of one published CloudEvent, per the 1 November convention. workItemId must
/// serialize as a JSON number: worker-sub maps the Service Bus SessionId from it, and a
/// string there dead letters the delivery.
/// </summary>
public sealed record OutboundEventData(
    [property: JsonPropertyName("workItemId")] long WorkItemId,
    [property: JsonPropertyName("revision")] int Revision,
    [property: JsonPropertyName("phase"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Phase,
    [property: JsonPropertyName("requested_by"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] RequestedBy? RequestedBy,
    [property: JsonPropertyName("fromState"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? FromState = null,
    [property: JsonPropertyName("toState"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ToState = null,
    [property: JsonPropertyName("commentSha256"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? CommentSha256 = null,
    [property: JsonPropertyName("commentLength"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? CommentLength = null,
    [property: JsonPropertyName("evaluation"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] EvaluationData? Evaluation = null,
    [property: JsonPropertyName("reassessment"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ReassessmentData? Reassessment = null,
    [property: JsonPropertyName("deletion"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DeletionData? Deletion = null,
    [property: JsonPropertyName("read"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ReadData? Read = null,
    [property: JsonPropertyName("results"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ResultsData? Results = null,
    // The type the board gives the work item, on an event that reports a change of one (12 Nov
    // 2026; finding F26). A system that listens can then tell the card of a system from a
    // finding under it without asking a door. Absent on an event that comes from a door.
    [property: JsonPropertyName("workItemType"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? WorkItemType = null,
    [property: JsonPropertyName("draftEvaluation"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DraftEvaluationData? DraftEvaluation = null);

/// <summary>
/// One event ready to publish. The id is the service hook delivery id, so the same delivery
/// republished keeps the same event id end to end.
/// </summary>
public sealed record OutboundEvent(
    string Id,
    string Type,
    string Source,
    string Subject,
    OutboundEventData Data)
{
    public static OutboundEvent From(ServiceHookNotification notification, TriggerRule rule) =>
        Build(notification, rule.EventType, rule.Phase ?? notification.Phase);

    /// <summary>
    /// The audit only event for a creation or a state change no trigger rule acts on, so the
    /// timeline has every step of a governed item's life, including the moves Gatehouse makes
    /// itself (Drafting to Awaiting approval, by gatehouseid). worker-sub never receives it.
    /// </summary>
    public static OutboundEvent Information(ServiceHookNotification notification) =>
        Build(
            notification,
            notification.EventType == "workitem.created" ? EventTypes.WorkItemCreated : EventTypes.StateChanged,
            notification.Phase);

    /// <summary>
    /// The event that asks the hub for an evaluation run: an assessment start event for the card
    /// as it stands (revision 0) that names a prompt version, a snapshot and a label. The id is
    /// made from the run id, so the same request sent twice is the same event and the same run.
    /// It does not come from a service hook: no person moved a card. A request for a register
    /// entry names the entry and has work item id 0; the event still carries no content.
    /// </summary>
    public static OutboundEvent ForEvaluation(EvaluationAsk ask, string? signedIn = null) => new(
        "evaluation-" + EvaluationAsks.RunId(ask),
        EventTypes.AssessmentRequested,
        EvaluationAsks.Source,
        $"workitems/{ask.WorkItemId}/revisions/0",
        new OutboundEventData(
            ask.WorkItemId,
            0,
            EvaluationAsks.AssessmentPhase,
            AtADoor(ask.RequestedBy, signedIn),
            Evaluation: new EvaluationData(ask.PromptVersion, ask.SnapshotId, ask.Label, ask.Entry, ask.Judge)));

    /// <summary>
    /// The event that asks the hub for a draft registration as an evaluation run: a
    /// RequirementRequested event about no work item, at revision 0 and phase 1, that names a
    /// source of the test set, a prompt version and a label. So worker-sub gives it the session
    /// "0". The id is made from the run id, so the same request sent twice is the same event
    /// and the same run. It does not come from a service hook: no person moved a card.
    /// </summary>
    public static OutboundEvent ForDraftEvaluation(DraftEvaluationAsk ask, string? signedIn = null) => new(
        "draft-" + DraftEvaluationAsks.RunId(ask),
        EventTypes.RequirementRequested,
        EvaluationAsks.Source,
        "workitems/0/revisions/0",
        new OutboundEventData(
            0,
            0,
            DraftEvaluationRequest.Gate,
            AtADoor(ask.RequestedBy, signedIn),
            DraftEvaluation: new DraftEvaluationData(ask.PromptVersion, ask.Label, ask.Source, ask.Judge)));

    /// <summary>
    /// The event that asks the hub for a check of the register against a snapshot of the
    /// standards. It is about no single work item, so the work item id and the revision are 0,
    /// and worker-sub gives it the session "0". The id is made from the id of the record, so the
    /// same request sent twice is the same event and the same check. It does not come from a
    /// service hook: no person moved a card. The source is the door of a check, or the source
    /// the daily timer gives, which asks through no door.
    /// </summary>
    public static OutboundEvent ForReassessment(ReassessmentAsk ask, string? source = null, string? signedIn = null) => new(
        "reassessment-" + ReassessmentAsks.RunId(ask),
        EventTypes.ReassessmentRequired,
        source ?? ReassessmentAsks.Source,
        $"workitems/{ReassessmentAsks.Register}/revisions/0",
        new OutboundEventData(
            ReassessmentAsks.Register,
            0,
            null,
            AtADoor(ask.RequestedBy, signedIn),
            Reassessment: new ReassessmentData(ask.SnapshotId, ask.Mode, ask.Label, WatchData.Of(ask.Watch))));

    /// <summary>
    /// The event that asks the hub to name or to delete the run records of one system. It is
    /// about the work item of that system, at revision 0, so worker-sub gives it the session
    /// of that work item and it waits its turn behind the assessments of the system. The id is
    /// made from the id of the record, so the same request sent twice is the same event and
    /// the same record. It does not come from a service hook: no move of a card deletes a record.
    /// </summary>
    public static OutboundEvent ForDeletion(DeletionAsk ask, string? signedIn = null) => new(
        "deletion-" + DeletionAsks.RunId(ask),
        EventTypes.RecordsDeletionRequested,
        DeletionAsks.Source,
        $"workitems/{ask.WorkItemId}/revisions/0",
        new OutboundEventData(
            ask.WorkItemId,
            0,
            null,
            AtADoor(ask.RequestedBy, signedIn),
            Deletion: new DeletionData(ask.Mode, ask.Label, ask.Expect)));

    /// <summary>
    /// The event that names one results file a system sent through the results door. It is
    /// about the work item of the system, so it waits in the queue session of that work item.
    /// The id is made of the system, the hash of the file and the label of the delivery: the
    /// same delivery twice is the same event, and the timeline and the hub take it once.
    /// </summary>
    public static OutboundEvent ForResults(ResultsAsk ask, string? signedIn = null) => new(
        "results-" + ResultsAsks.RunId(ask),
        EventTypes.ResultsProvided,
        ResultsAsks.Source,
        $"workitems/{ask.WorkItemId}/revisions/0",
        new OutboundEventData(
            ask.WorkItemId,
            0,
            null,
            AtADoor(ask.RequestedBy, signedIn),
            Results: new ResultsData(ask.Label, ask.Name, ask.Sha256, System.Text.Encoding.UTF8.GetByteCount(ask.Content))));

    /// <summary>
    /// The event that says a run record, or its evidence file, was read through a door. It is
    /// audit only: the audit queue takes it and the work queue does not. The id is made of what
    /// was read, through which door, by whom and in which hour (UTC), so the reads of one run by
    /// one caller in one hour are one event and one entry on the timeline (ReadLog). It is about
    /// the work item the run belongs to, 0 for a record of the register. At a door that asks
    /// for a sign in, who signed in is part of the id too: two identities that give the same
    /// note are two callers, and each has its entry. Without a sign in the id is made as before.
    /// </summary>
    public static OutboundEvent ForRead(
        long workItemId, string runId, string door, bool evidence, string? caller, DateTimeOffset at, string? signedIn = null) => new(
        "read-" + RunIdentity.Fingerprint(ReadParts(workItemId, runId, door, evidence, caller, at, signedIn))[..32],
        EventTypes.RecordRead,
        ReadLog.Source,
        $"workitems/{workItemId}/revisions/0",
        new OutboundEventData(
            workItemId,
            0,
            null,
            AtADoor(caller, signedIn),
            Read: new ReadData(runId, door, evidence)));

    private static string[] ReadParts(
        long workItemId, string runId, string door, bool evidence, string? caller, DateTimeOffset at, string? signedIn)
    {
        string[] parts =
        [
            workItemId.ToString(System.Globalization.CultureInfo.InvariantCulture), runId, door, evidence ? "evidence" : "record",
            caller ?? string.Empty, at.UtcDateTime.ToString("yyyyMMddHH", System.Globalization.CultureInfo.InvariantCulture),
        ];
        return signedIn is null ? parts : [.. parts, signedIn];
    }

    /// <summary>Who asked at a door: the note the caller gave of itself as the name and, at a
    /// door that asks for a sign in, who signed in as the id. Null when there is neither.</summary>
    private static RequestedBy? AtADoor(string? note, string? signedIn) =>
        note is null && signedIn is null ? null : new RequestedBy(signedIn, note);

    private static OutboundEvent Build(ServiceHookNotification notification, string type, int? phase) => new(
        notification.DeliveryId,
        type,
        $"/azuredevops/{notification.Organization}/{notification.Project}",
        $"workitems/{notification.WorkItemId}/revisions/{notification.Revision}",
        new OutboundEventData(
            notification.WorkItemId,
            notification.Revision,
            phase,
            notification.RequestedById is null && notification.RequestedByName is null
                ? null
                : new RequestedBy(notification.RequestedById, notification.RequestedByName),
            notification.OldState,
            notification.NewState,
            notification.CommentSha256,
            notification.CommentLength,
            WorkItemType: string.IsNullOrWhiteSpace(notification.WorkItemType) ? null : notification.WorkItemType));

    /// <summary>
    /// The CloudEvents envelope as JSON. The tests feed this to Gatehouse.Core's parser,
    /// so what the Intake publishes is proven to be what the hub accepts.
    /// </summary>
    public string ToEnvelopeJson() => JsonSerializer.Serialize(new Envelope(
        "1.0",
        Id,
        Type,
        Source,
        Subject,
        DateTimeOffset.UtcNow,
        Data));

    private sealed record Envelope(
        [property: JsonPropertyName("specversion")] string SpecVersion,
        [property: JsonPropertyName("id")] string Id,
        [property: JsonPropertyName("type")] string Type,
        [property: JsonPropertyName("source")] string Source,
        [property: JsonPropertyName("subject")] string Subject,
        [property: JsonPropertyName("time")] DateTimeOffset Time,
        [property: JsonPropertyName("data")] OutboundEventData Data);
}

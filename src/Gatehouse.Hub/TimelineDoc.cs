namespace Gatehouse.Hub;

/// <summary>
/// One timeline entry in the Cosmos "traceability" container. Property names are lowercase on
/// purpose, like RunRecord. The container's partition key path is /requirementId (the registered
/// object at the root of a trace); requirementId carries the work item id as a string, so one
/// object's whole timeline is one partition, in one query.
///
/// Two kinds of entry, one shape (kind tells them apart):
/// * "event": something reported to Gatehouse, one CloudEvent from gatehouse-audit. The id is the
///   event id, so a redelivery conflicts on create and never doubles. Every creation and every
///   state change of a governed item lands here, by a person or by Gatehouse (requestedBy says
///   who), with fromState and toState.
/// * "action": something the hub itself did, and why. actor is gatehouseid, runId ties it to the
///   run record, reason says why in words, facts carries the evidence pointers (prompt version,
///   model, snapshot, finding counts, evidence blob and its SHA-256). The id is a fingerprint of
///   the run and the action, so a retry of the same step writes nothing new.
///
/// Content free by rule: ids, states, counts, hashes and pointers, never registration text or
/// finding text. The defaults keep entries written by earlier builds readable.
/// </summary>
public sealed record TimelineDoc(
    string id,
    string requirementId,
    long workItemId,
    int revision,
    int? phase,
    string type,
    string source,
    string subject,
    RequestedByDoc? requestedBy,
    DateTimeOffset? occurredAt,
    DateTimeOffset recordedAt,
    string docType,
    string? kind = null,
    string? fromState = null,
    string? toState = null,
    string? actor = null,
    string? runId = null,
    string? reason = null,
    IReadOnlyDictionary<string, string>? facts = null,
    // The type the board gives the work item, on an entry of an event that names it (12 Nov
    // 2026; finding F26): AISystem for the card of a system, Finding for a finding under it.
    // Null on an entry from before, on an action of the hub and on an event from a door.
    string? workItemType = null)
{
    public const string TimelineDocType = "timeline";
    public const string KindEvent = "event";
    public const string KindAction = "action";
}

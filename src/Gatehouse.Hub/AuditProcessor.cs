using Gatehouse.Core;

namespace Gatehouse.Hub;

public enum AuditOutcome
{
    /// <summary>The body is not a valid Gatehouse event; the caller dead letters it with the reason.</summary>
    Refused,

    /// <summary>A timeline document was written.</summary>
    Recorded,

    /// <summary>A timeline document with this event id already exists; the message is a redelivery.</summary>
    Duplicate,
}

public sealed record AuditResult(AuditOutcome Outcome, string Detail);

/// <summary>
/// The audit projection: every event from gatehouse-audit becomes one timeline document in
/// the traceability container (architecture, sections 2 and 6). audit-sub has no type
/// filter, so every event type lands here, including the ones the work processor only
/// acknowledges; that is the point, the timeline is the full story. The event id is the
/// idempotency key, exactly like the run id in HubProcessor.
/// </summary>
public sealed class AuditProcessor(ITraceabilityStore traceability)
{
    public async Task<AuditResult> HandleAsync(string body, CancellationToken cancellationToken)
    {
        var parsed = GatehouseEventParser.Parse(body);
        if (!parsed.Ok)
        {
            return new AuditResult(AuditOutcome.Refused, parsed.Error!);
        }

        var gatehouseEvent = parsed.Event!;
        var doc = new TimelineDoc(
            gatehouseEvent.Id,
            gatehouseEvent.WorkItemId.ToString(),
            gatehouseEvent.WorkItemId,
            gatehouseEvent.Revision,
            gatehouseEvent.Phase,
            gatehouseEvent.Type,
            gatehouseEvent.Source,
            gatehouseEvent.Subject,
            gatehouseEvent.RequestedById is null && gatehouseEvent.RequestedByName is null
                ? null
                : new RequestedByDoc(gatehouseEvent.RequestedById, gatehouseEvent.RequestedByName),
            gatehouseEvent.Time,
            DateTimeOffset.UtcNow,
            TimelineDoc.TimelineDocType,
            kind: TimelineDoc.KindEvent,
            fromState: gatehouseEvent.FromState,
            toState: gatehouseEvent.ToState,
            reason: EvaluationReason(gatehouseEvent) ?? DraftEvaluationReason(gatehouseEvent) ?? DeletionReason(gatehouseEvent)
                ?? ReadReason(gatehouseEvent) ?? ResultsReason(gatehouseEvent) ?? CommentReason(gatehouseEvent),
            facts: EvaluationFacts(gatehouseEvent) ?? DraftEvaluationFacts(gatehouseEvent) ?? DeletionFacts(gatehouseEvent)
                ?? ReadFacts(gatehouseEvent) ?? ResultsFacts(gatehouseEvent) ?? CommentFacts(gatehouseEvent),
            workItemType: gatehouseEvent.WorkItemType);

        var created = await traceability.TryCreateAsync(doc, cancellationToken);
        return created == CreateOutcome.Created
            ? new AuditResult(AuditOutcome.Recorded, $"{gatehouseEvent.Type} for work item {gatehouseEvent.WorkItemId} revision {gatehouseEvent.Revision}.")
            : new AuditResult(AuditOutcome.Duplicate, $"Event {gatehouseEvent.Id} is already on the timeline.");
    }

    /// <summary>
    /// The "why" of a person's move, when they gave one: a comment saved with the change. The
    /// timeline is content free, so it keeps where the comment is (this revision of the work
    /// item, in Azure DevOps) and its fingerprint, never the text. A card sent back from Awaiting
    /// approval without a comment says so, because a send back with no reason is itself a fact.
    /// </summary>
    public static string? CommentReason(GatehouseEvent gatehouseEvent)
    {
        if (gatehouseEvent.CommentSha256 is not null)
        {
            return $"With a comment ({gatehouseEvent.CommentLength} characters) saved in revision {gatehouseEvent.Revision}; " +
                "the text stays in the work item history in Azure DevOps.";
        }

        if (gatehouseEvent.FromState != AzureDevOpsWorkItemGate.AwaitingApproval || gatehouseEvent.ToState is null)
        {
            return null;
        }

        return gatehouseEvent.ToState switch
        {
            "Approved" => null,
            "Rejected" => "Rejected with no comment.",
            var back => $"Sent back from {AzureDevOpsWorkItemGate.AwaitingApproval} to {back} with no comment.",
        };
    }

    /// <summary>An evaluation request is not a person moving a card: the entry says so, with the
    /// prompt version, the snapshot and the label it asked for.</summary>
    public static string? EvaluationReason(GatehouseEvent gatehouseEvent) =>
        gatehouseEvent.Evaluation is not { } evaluation
            ? null
            : $"An evaluation run was asked for ({evaluation.Label}) on prompt {evaluation.PromptVersion} at snapshot " +
              $"{evaluation.SnapshotId}. No person moved the card and the run does not touch it.";

    public static IReadOnlyDictionary<string, string>? EvaluationFacts(GatehouseEvent gatehouseEvent) =>
        gatehouseEvent.Evaluation is not { } evaluation
            ? null
            : new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["evaluation"] = evaluation.Label,
                ["promptVersion"] = evaluation.PromptVersion,
                ["snapshotId"] = evaluation.SnapshotId,
            };

    /// <summary>A draft registration asked for as an evaluation run is no Requirement card that
    /// entered Drafting: the entry says so, with the source of the test set, the prompt version
    /// and the label it asked for.</summary>
    public static string? DraftEvaluationReason(GatehouseEvent gatehouseEvent) =>
        gatehouseEvent.DraftEvaluation is not { } draft
            ? null
            : $"A draft registration was asked for as an evaluation run ({draft.Label}), from the source {draft.Source} " +
              $"of the test set on prompt {draft.PromptVersion}. It is about no card of the board, and the run touches none.";

    public static IReadOnlyDictionary<string, string>? DraftEvaluationFacts(GatehouseEvent gatehouseEvent) =>
        gatehouseEvent.DraftEvaluation is not { } draft
            ? null
            : new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["evaluation"] = draft.Label,
                ["promptVersion"] = draft.PromptVersion,
                ["source"] = draft.Source,
                ["gate"] = DraftEvaluationRequest.Gate.ToString(),
            };

    /// <summary>A request about the run records of the system: the entry says what was asked,
    /// so the request is on the timeline whatever the hub does with it.</summary>
    public static string? DeletionReason(GatehouseEvent gatehouseEvent) =>
        gatehouseEvent.Deletion is not { } deletion
            ? null
            : deletion.Mode == DeletionModes.Delete
                ? $"The run records of this system were asked to be deleted ({deletion.Label}), as the preview with fingerprint " +
                  $"{deletion.Expect} named them. No person moved the card."
                : $"The run records of this system were asked to be previewed for a deletion ({deletion.Label}). " +
                  "Nothing is deleted by a preview. No person moved the card.";

    /// <summary>A read of a run record through a door of the Intake (essential outcome 3). The
    /// entry says which run, through which door, and what the caller is: a note of its own, not
    /// a proven identity, because the door takes a key.</summary>
    public static string? ReadReason(GatehouseEvent gatehouseEvent) =>
        gatehouseEvent.Read is not { } read
            ? null
            : $"{(read.Evidence ? "The evidence file" : "The record")} of run {read.RunId} was read through the door {read.Door}, once or more in this hour. " +
              (gatehouseEvent.RequestedByName is null
                  ? "The caller did not say who it is. "
                  : "The caller is named by its own note. ") +
              "The door takes a key, so this is not a proven identity.";

    /// <summary>Results a system sent through the results door (essential outcomes 2A and 6C).
    /// The entry says that a file came, by its name and its hash, so the delivery is on the
    /// timeline whatever the hub does with it. The content of the file is not a fact of the
    /// timeline.</summary>
    public static string? ResultsReason(GatehouseEvent gatehouseEvent) =>
        gatehouseEvent.Results is not { } results
            ? null
            : $"The results file {results.Name} for this system came through the results door. " +
              (gatehouseEvent.RequestedByName is null
                  ? "The sender did not say what it is. "
                  : "The sender is named by its own note. ") +
              "The door takes a key, so this is not a proven identity. No person moved the card.";

    public static IReadOnlyDictionary<string, string>? ResultsFacts(GatehouseEvent gatehouseEvent) =>
        gatehouseEvent.Results is not { } results
            ? null
            : new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["label"] = results.Label,
                ["file"] = results.Name,
                ["sha256"] = results.Sha256,
                ["bytes"] = results.Bytes.ToString(System.Globalization.CultureInfo.InvariantCulture),
            };

    public static IReadOnlyDictionary<string, string>? ReadFacts(GatehouseEvent gatehouseEvent) =>
        gatehouseEvent.Read is not { } read
            ? null
            : new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["runId"] = read.RunId,
                ["door"] = read.Door,
                ["evidence"] = read.Evidence ? "true" : "false",
            };

    public static IReadOnlyDictionary<string, string>? DeletionFacts(GatehouseEvent gatehouseEvent)
    {
        if (gatehouseEvent.Deletion is not { } deletion)
        {
            return null;
        }

        var facts = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["deletion"] = deletion.Mode,
            ["label"] = deletion.Label,
        };
        if (deletion.Expect is not null)
        {
            facts["expected"] = deletion.Expect;
        }

        return facts;
    }

    public static IReadOnlyDictionary<string, string>? CommentFacts(GatehouseEvent gatehouseEvent) =>
        gatehouseEvent.CommentSha256 is null
            ? null
            : new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["commentSha256"] = gatehouseEvent.CommentSha256,
                ["commentLength"] = gatehouseEvent.CommentLength?.ToString() ?? "",
                ["commentRevision"] = gatehouseEvent.Revision.ToString(),
            };
}

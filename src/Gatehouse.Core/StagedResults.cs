namespace Gatehouse.Core;

/// <summary>
/// One results file that came through the results door and waits for the hub (essential
/// outcomes 2A and 6C; 12 Nov 2026; docs/evidence-and-measures-design.md, section 4.10).
///
/// Content never rides in an event (decision of 1 Nov 2026), and a results file is content.
/// So the door keeps the file in its own store, the container of deliveries, and its event
/// names the file and does not carry it. This is the Claim Check pattern (Microsoft Learn,
/// Azure Architecture Center, read 12 Nov 2026): the messaging system never sees or stores the
/// payload, and the store applies its own access rules and its own time to live. The topic,
/// the queues and their dead letter stores hold a name, a hash and a size, as for every other
/// event. The hub fetches the file by the id of the delivery, holds it against the hash the
/// event gives, and attaches it to the card. A file that was never taken leaves the store
/// with the time to live of the container.
///
/// The names are spelled as the store holds them. id is the id of the document, and of the
/// event of the delivery. kind tells the document from the record of a service hook delivery,
/// which lives in the same container.
/// </summary>
public sealed record StagedResults(
    string id, string kind, long workItemId, string label, string name, string sha256, string content, DateTimeOffset storedAt)
{
    /// <summary>What kind holds for a results file.</summary>
    public const string Results = "results";

    /// <summary>The days the store keeps a document: the time to live of the container of
    /// deliveries (infra/06-cosmos.bicep), which is the rule deliveryIds of rules/data-rules.json.</summary>
    public const int DaysKept = 7;

    /// <summary>The id of the document of a delivery: "results-" and the id of its record.</summary>
    public static string IdOf(string runId) => "results-" + runId;
}

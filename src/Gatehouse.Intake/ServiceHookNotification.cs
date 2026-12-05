using System.Text.Json;

namespace Gatehouse.Intake;

/// <summary>
/// One Azure DevOps service hook delivery, reduced to what the trigger rules need.
/// NewState is null when the update did not change System.State.
/// </summary>
public sealed record ServiceHookNotification(
    string DeliveryId,
    string EventType,
    long WorkItemId,
    int Revision,
    string WorkItemType,
    string? NewState,
    string? OldState,
    int? Phase,
    string? RequestedById,
    string? RequestedByName,
    string Organization,
    string Project,
    string? CommentSha256 = null,
    int? CommentLength = null);

public readonly record struct ServiceHookParseResult(ServiceHookNotification? Notification, string? Error)
{
    public bool Ok => Notification is not null;
}

/// <summary>
/// Reads a workitem.updated or workitem.created service hook payload. The shape is the one
/// Microsoft documents for the Web Hooks consumer: the top level id is the delivery id;
/// for workitem.updated, resource.id is the update id, resource.workItemId is the work item,
/// resource.fields holds oldValue and newValue per changed field, and resource.revision is
/// the full snapshot after the change. For workitem.created, resource is the work item itself.
/// Verified against the public sample on 3 November 2026; the first real hook from
/// cloudagile-inc must be captured as a fixture to confirm (to check: revisedBy shape).
/// </summary>
public static class ServiceHookParser
{
    private const string Updated = "workitem.updated";
    private const string Created = "workitem.created";
    private const string PhaseField = "Custom.GatehousePhase";

    public static ServiceHookParseResult Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return Fail("The body is empty.");
        }

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json);
        }
        catch (JsonException)
        {
            return Fail("The body is not valid JSON.");
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return Fail("The body must be a JSON object.");
            }

            if (!TryString(root, "id", out var deliveryId))
            {
                return Fail("id (the delivery id) is missing.");
            }

            if (!TryString(root, "eventType", out var eventType))
            {
                return Fail("eventType is missing.");
            }

            if (eventType is not (Updated or Created))
            {
                return Fail($"The event type \"{eventType}\" is not one Gatehouse subscribes to.");
            }

            if (!root.TryGetProperty("resource", out var resource) || resource.ValueKind != JsonValueKind.Object)
            {
                return Fail("resource is missing.");
            }

            return eventType == Updated
                ? ParseUpdated(root, resource, deliveryId)
                : ParseCreated(root, resource, deliveryId);
        }
    }

    private static ServiceHookParseResult ParseUpdated(JsonElement root, JsonElement resource, string deliveryId)
    {
        if (!resource.TryGetProperty("revision", out var revision) || revision.ValueKind != JsonValueKind.Object)
        {
            return Fail("resource.revision is missing.");
        }

        // The public sample carries workItemId 0 on an update; the revision id is the work item.
        var fromResource = TryNumber(resource, "workItemId");
        var workItemId = fromResource > 0 ? fromResource.Value : TryNumber(revision, "id") ?? 0;
        if (workItemId <= 0)
        {
            return Fail("Neither resource.workItemId nor resource.revision.id names the work item.");
        }

        var revisionNumber = (int?)(TryNumber(resource, "rev") ?? TryNumber(revision, "rev"));
        if (revisionNumber is null or <= 0)
        {
            return Fail("resource.rev is missing.");
        }

        if (!revision.TryGetProperty("fields", out var snapshot) || snapshot.ValueKind != JsonValueKind.Object)
        {
            return Fail("resource.revision.fields is missing.");
        }

        var workItemType = FlatString(snapshot, "System.WorkItemType");
        if (workItemType is null)
        {
            return Fail("System.WorkItemType is missing from the revision.");
        }

        string? newState = null;
        string? oldState = null;
        if (resource.TryGetProperty("fields", out var changes) && changes.ValueKind == JsonValueKind.Object
            && changes.TryGetProperty("System.State", out var stateChange) && stateChange.ValueKind == JsonValueKind.Object)
        {
            newState = FlatString(stateChange, "newValue");
            oldState = FlatString(stateChange, "oldValue");
        }

        var (requestedById, requestedByName) = ReadIdentity(resource, "revisedBy");
        requestedByName ??= FlatString(snapshot, "System.ChangedBy");

        // A comment saved with this change arrives as System.History's newValue. Its text never
        // leaves the Intake: the event carries a fingerprint, the text stays in Azure DevOps.
        string? comment = null;
        if (changes.ValueKind == JsonValueKind.Object
            && changes.TryGetProperty("System.History", out var history) && history.ValueKind == JsonValueKind.Object)
        {
            comment = FlatString(history, "newValue");
        }

        var (commentSha256, commentLength) = CommentFingerprint(comment);

        return new ServiceHookParseResult(new ServiceHookNotification(
            deliveryId,
            Updated,
            workItemId,
            revisionNumber.Value,
            workItemType,
            newState,
            oldState,
            (int?)ReadPhase(snapshot),
            requestedById,
            requestedByName,
            ReadOrganization(root),
            FlatString(snapshot, "System.TeamProject") ?? "unknown",
            commentSha256,
            commentLength), null);
    }

    private static ServiceHookParseResult ParseCreated(JsonElement root, JsonElement resource, string deliveryId)
    {
        var workItemId = TryNumber(resource, "id") ?? 0;
        if (workItemId <= 0)
        {
            return Fail("resource.id does not name the work item.");
        }

        var revisionNumber = (int?)TryNumber(resource, "rev");
        if (revisionNumber is null or <= 0)
        {
            return Fail("resource.rev is missing.");
        }

        if (!resource.TryGetProperty("fields", out var fields) || fields.ValueKind != JsonValueKind.Object)
        {
            return Fail("resource.fields is missing.");
        }

        var workItemType = FlatString(fields, "System.WorkItemType");
        if (workItemType is null)
        {
            return Fail("System.WorkItemType is missing.");
        }

        // Read like revisedBy, not as raw text: the creator arrives as "Name <email>" in a plain
        // string, or as an identity object, and the timeline keeps the name and the id only.
        var (createdById, createdByName) = ReadIdentity(fields, "System.CreatedBy");
        var (commentSha256, commentLength) = CommentFingerprint(FlatString(fields, "System.History"));

        return new ServiceHookParseResult(new ServiceHookNotification(
            deliveryId,
            Created,
            workItemId,
            revisionNumber.Value,
            workItemType,
            FlatString(fields, "System.State"),
            null,
            (int?)ReadPhase(fields),
            createdById,
            createdByName,
            ReadOrganization(root),
            FlatString(fields, "System.TeamProject") ?? "unknown",
            commentSha256,
            commentLength), null);
    }

    /// <summary>
    /// SHA-256 (lowercase hex of the UTF-8 bytes) and length of a comment exactly as Azure DevOps
    /// stores it in System.History for that revision, so anyone can recompute it from the work
    /// item history and know which comment the timeline means. Null for no comment or a blank one.
    /// </summary>
    public static (string? Sha256, int? Length) CommentFingerprint(string? stored)
    {
        if (string.IsNullOrWhiteSpace(stored))
        {
            return (null, null);
        }

        var hash = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(stored));
        return (Convert.ToHexString(hash).ToLowerInvariant(), stored.Length);
    }

    /// <summary>The phase field is an integer in the process, but a hook may carry it as text.</summary>
    private static long? ReadPhase(JsonElement fields)
    {
        if (!fields.TryGetProperty(PhaseField, out var phase))
        {
            return null;
        }

        return phase.ValueKind switch
        {
            JsonValueKind.Number when phase.TryGetInt64(out var number) => number,
            JsonValueKind.String when long.TryParse(phase.GetString(), out var parsed) => parsed,
            _ => null,
        };
    }

    /// <summary>
    /// An identity (revisedBy, System.CreatedBy) is an object in current payloads and a plain
    /// "Name &lt;email or id&gt;" string in others (System.CreatedBy on a creation still is).
    /// Either way the timeline keeps one consistent display name: the live walk of 6 Nov 2026
    /// found the same person stored as "qussai khader &lt;qkhader81@hotmail.com&gt;" on a
    /// creation and "qussai khader" on an update, and the managed identity as
    /// "gatehouseid &lt;guid&gt;", so a search by name missed rows. The stable id travels beside
    /// the name when the payload carries one (a creation's plain string does not).
    /// </summary>
    private static (string? Id, string? Name) ReadIdentity(JsonElement parent, string name)
    {
        if (!parent.TryGetProperty(name, out var identity))
        {
            return (null, null);
        }

        return identity.ValueKind switch
        {
            JsonValueKind.String => (null, DisplayName(identity.GetString())),
            JsonValueKind.Object => (
                FlatString(identity, "id"),
                DisplayName(FlatString(identity, "displayName") ?? FlatString(identity, "name") ?? FlatString(identity, "uniqueName"))),
            _ => (null, null),
        };
    }

    /// <summary>"Name &lt;anything&gt;" becomes "Name"; a bare value is kept as it is. A person
    /// whose Azure DevOps display name is their email (a guest with no name set) keeps it,
    /// because an audit trail must say who acted; what this removes is the second, different
    /// spelling of the same person.</summary>
    public static string? DisplayName(string? raw)
    {
        var text = raw?.Trim();
        if (string.IsNullOrEmpty(text))
        {
            return null;
        }

        var bracket = text.LastIndexOf(" <", StringComparison.Ordinal);
        if (bracket > 0 && text.EndsWith('>'))
        {
            text = text[..bracket].Trim();
        }

        return text.Length == 0 ? null : text;
    }

    /// <summary>The organization is the first path segment of the collection base URL on dev.azure.com.</summary>
    private static string ReadOrganization(JsonElement root)
    {
        if (root.TryGetProperty("resourceContainers", out var containers) && containers.ValueKind == JsonValueKind.Object
            && containers.TryGetProperty("collection", out var collection) && collection.ValueKind == JsonValueKind.Object)
        {
            var baseUrl = FlatString(collection, "baseUrl");
            if (baseUrl is not null && Uri.TryCreate(baseUrl, UriKind.Absolute, out var uri))
            {
                var segment = uri.AbsolutePath.Trim('/');
                if (segment.Length > 0)
                {
                    return segment.Split('/')[0];
                }

                // The old style is {organization}.visualstudio.com with an empty path.
                var host = uri.Host;
                var dot = host.IndexOf('.');
                if (dot > 0)
                {
                    return host[..dot];
                }
            }
        }

        return "unknown";
    }

    private static string? FlatString(JsonElement element, string name) =>
        element.TryGetProperty(name, out var property) && property.ValueKind == JsonValueKind.String
            ? property.GetString()
            : null;

    private static long? TryNumber(JsonElement element, string name) =>
        element.TryGetProperty(name, out var property)
        && property.ValueKind == JsonValueKind.Number
        && property.TryGetInt64(out var value)
            ? value
            : null;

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

    private static ServiceHookParseResult Fail(string error) => new(null, error);
}

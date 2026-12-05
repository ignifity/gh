using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Azure.Core;

namespace Gatehouse.Hub;

/// <summary>The registration as the spoke judges it, read from the AISystem work item at
/// the revision the event named. Content never rides in the event (decision, 1 Nov 2026).
/// Revision is the revision Azure DevOps answered with: the one asked for, or the latest when
/// an evaluation run asked for revision 0.</summary>
public sealed record Registration(
    string Title, string Owner, string IntendedUse, string RiskTier, string Frameworks, string Description,
    string Tags = "", int Revision = 0, string WorkItemType = "");

/// <summary>
/// The card as it stood at one revision: the registration, the state, and who made that
/// revision and when. The hub reads a person's decision from here and never from the event:
/// the event only says that something happened, and the card is the record of what happened.
/// ChangedByKind is the part of the identity's descriptor before its first dot ("aad" for a
/// Microsoft Entra user in Microsoft's samples), empty when the answer carries none. It is
/// recorded with a decision, not judged yet (to check on the first live approval).
/// </summary>
public sealed record CardRevision(
    Registration Registration, string State, RequestedByDoc? ChangedBy, string ChangedByKind, DateTimeOffset? ChangedOn);

/// <summary>
/// One file attached to a card at a revision (essential outcome 4D; 11 Nov 2026). Id is the id
/// of the attachment in Azure DevOps, empty when the card gives no address the hub can read a
/// file from. Size is null when the card does not give it. AttachedBy, AttachedByKind and
/// AttachedAtRevision come from the history of the card: the change that added the file. They
/// are empty when the history does not show that change, because nobody is named on a guess.
/// AttachedOn is the date the card gives for the file. Only the name of a person is kept,
/// never the email.
/// </summary>
public sealed record CardAttachment(
    string Id, string Name, long? Size, string Comment,
    RequestedByDoc? AttachedBy = null, string AttachedByKind = "", DateTimeOffset? AttachedOn = null, int? AttachedAtRevision = null);

/// <summary>One change of the history of a card that added a file.</summary>
public sealed record AttachmentChange(int Revision, string Id, RequestedByDoc? By, string Kind);

/// <summary>One change of the history of a card that moved it: the revision the change made,
/// the state the card came from, empty when the change made the card, and the state it came into.</summary>
public sealed record StateChange(int Revision, string From, string To);

/// <summary>
/// What the hub found when it came to put a card in front of a reviewer for one run
/// (finding F27, 12 Nov 2026). Neither part set: the card is in Awaiting approval for that run,
/// moved now or there already. FoundIn: the card is in a state the hub does not move it from,
/// because a person moved it while it was assessed. SentAgainAt: the card was sent for an
/// assessment again, at this revision, after the run was started, so a later assessment is the
/// one a reviewer decides on. In both of these nothing was written.
/// </summary>
public sealed record Handover(string? FoundIn = null, int? SentAgainAt = null)
{
    public bool Shown => FoundIn is null && SentAgainAt is null;
}

/// <summary>What the hub writes on a card when an approval is recorded: the run that was
/// approved, who approved and when, the evidence file, the standards snapshot the findings were
/// made against (the field a later change of the standards is compared with), and the phase.</summary>
public sealed record ApprovalFields(
    string RunId, string ApprovedBy, DateTimeOffset ApprovedOn, string Artifact, string SnapshotId, int Phase);

/// <summary>One Finding work item of the board, as the hub reads it: where it stands, the run and
/// the finding it belongs to, and what a reviewer wrote on it (essential outcomes 4D and 5).</summary>
public sealed record FindingItem(
    long Id, int Revision, string State, string RunId, string FindingId,
    string ReviewedResult = "", string OverrideReason = "", DateTimeOffset? ChangedOn = null);

/// <summary>What the hub writes when it makes a Finding work item. AssignTo is the owner the
/// card names, in the form Azure DevOps gave it; it goes from the card to the new work item
/// and the hub keeps it nowhere. AreaPath is the area of the card: a finding quotes the
/// registration, so it sits where its system sits and is seen by who may see the system.</summary>
public sealed record FindingItemDraft(
    string Title, string DescriptionHtml, string RunId, string FindingId,
    string RequirementId, string Instrument, string Result, string Confidence,
    string? AssignTo = null, string? AreaPath = null);

/// <summary>What a Finding work item takes over from the card it is made under: the owner the
/// card names, in the form Azure DevOps takes for an identity field, and the area the card is
/// in. Either is null when the card does not say.</summary>
public sealed record CardPlacement(string? OwnerAccount, string? AreaPath);

/// <summary>Who gave a Finding work item its reviewed result, when, and at which revision of
/// that work item, and who saved the reason as it stands, which is the same person unless
/// someone edited the reason later. Read from the work item's own history, like a decision on
/// a card.</summary>
public sealed record FindingReview(
    RequestedByDoc? By, string ByKind, DateTimeOffset? On, int Revision, RequestedByDoc? ReasonBy = null);

/// <summary>
/// Everything the spoke does against Azure DevOps, behind an interface so the spoke is
/// proven with a fake and the live calls happen only in the PR D runs. Reads the card,
/// writes the summary comment, moves the card to Awaiting approval, and, for a decision a
/// person made, writes the approval on the card or takes back an approval that does not
/// count. Nothing else: the hub is the only writer and these are its only Azure DevOps writes.
/// </summary>
public interface IWorkItemGate
{
    /// <summary>Reads the card at a revision. Revision 0 reads it as it stands now.</summary>
    Task<Registration> GetRegistrationAsync(long workItemId, int revision, CancellationToken cancellationToken);

    Task AddCommentAsync(long workItemId, string html, CancellationToken cancellationToken);

    /// <summary>Puts the card in front of a reviewer: from Drafting to Awaiting approval, for the
    /// run that was started at <paramref name="startedAtRevision"/> and for no other. The hub
    /// makes this move from Drafting and from no other state. Shown when the card is in Awaiting
    /// approval after the call: it was moved now, or it was there already, so a resumed run never
    /// patches the state twice. A card that was sent for an assessment again after that revision
    /// is not moved and the answer names the revision: the later assessment is the one a
    /// reviewer decides on. Otherwise the state the card was found in: a person moved it while
    /// it was assessed. In both of these nothing is written.</summary>
    Task<Handover> MoveToAwaitingApprovalAsync(long workItemId, int startedAtRevision, CancellationToken cancellationToken);

    /// <summary>The revision at which the card was last sent for an assessment after
    /// <paramref name="revision"/>: the newest one after it at which the card came into Drafting
    /// from another state. Null when the history of the card shows none. The history of the card
    /// decides which assessment is the latest, not the clock of the hub: the event of the later
    /// sending may still be on its way when this is asked.</summary>
    Task<int?> SentAgainAfterAsync(long workItemId, int revision, CancellationToken cancellationToken);

    /// <summary>Reads the card at a revision with its state and who made that revision.
    /// Revision 0 reads it as it stands now.</summary>
    Task<CardRevision> GetCardAsync(long workItemId, int revision, CancellationToken cancellationToken);

    /// <summary>The files attached to the card at a revision, each with who attached it, in the
    /// order of their names. Revision 0 reads the card as it stands now. Nothing is downloaded.</summary>
    Task<IReadOnlyList<CardAttachment>> AttachmentsOfAsync(long workItemId, int revision, CancellationToken cancellationToken);

    /// <summary>The bytes of one attachment, or null when it is larger than the limit. A file
    /// that says it is larger is never read, and one that does not say is read no further than
    /// the limit.</summary>
    Task<byte[]?> DownloadAttachmentAsync(string attachmentId, long maxBytes, CancellationToken cancellationToken);

    /// <summary>Attaches one file to the card, with a comment beside it, and returns the id of
    /// the attachment. The hub attaches a file only for a results file that came through the
    /// results door (essential outcomes 2A and 6C): it is then on the card like a file a person
    /// attached, with the hub's own identity as who attached it.</summary>
    Task<string> AttachFileAsync(long workItemId, string name, byte[] content, string comment, CancellationToken cancellationToken);

    /// <summary>The ids of every AISystem work item of the project, in order. The register is
    /// the board: a check of the register asks the board which systems there are, so no system
    /// is left out because nobody listed it.</summary>
    Task<IReadOnlyList<long>> ListSystemsAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Takes back one move of a card: the card goes from the state that move put it in to an
    /// earlier one, with a comment that says why, in one write. Only when the card is exactly
    /// where that move left it: still in <paramref name="from"/>, and in it at every revision
    /// since <paramref name="movedAtRevision"/>. A card that a person moved on, or moved away and
    /// back, is left alone: that later move is judged on its own. Returns true when the card
    /// was moved. This never moves a card forward past a gate.
    /// </summary>
    Task<bool> TakeBackAsync(
        long workItemId, int movedAtRevision, string from, string to, string html, CancellationToken cancellationToken);

    /// <summary>Writes the approval fields on the card with the comment that explains them, in
    /// one write, so the card never shows one without the other.</summary>
    Task RecordApprovalAsync(long workItemId, ApprovalFields fields, string html, CancellationToken cancellationToken);

    /// <summary>True when the project has the Finding work item type. A board whose process
    /// does not have it yet is assessed as before, and the card says that it has none.</summary>
    Task<bool> HasFindingTypeAsync(CancellationToken cancellationToken);

    /// <summary>The Finding work items that are children of the card, in the order of their ids.</summary>
    Task<IReadOnlyList<FindingItem>> FindingItemsOfAsync(long cardId, CancellationToken cancellationToken);

    /// <summary>The owner the card names and the area the card is in, for the findings made
    /// under it. The owner is only to assign those findings: it is never stored and never logged.</summary>
    Task<CardPlacement> CardPlacementAsync(long cardId, CancellationToken cancellationToken);

    /// <summary>Makes one Finding work item as a child of the card and returns its id. When the
    /// owner cannot be assigned, the work item is made without one.</summary>
    Task<long> CreateFindingItemAsync(long cardId, FindingItemDraft draft, CancellationToken cancellationToken);

    /// <summary>Closes a Finding work item with a comment that says why, in one write. The hub
    /// closes a finding only when a newer assessment of the same system took its place.</summary>
    Task CloseFindingItemAsync(long itemId, string html, CancellationToken cancellationToken);

    /// <summary>The Finding work item as it stood at a moment: the newest of its revisions, at or
    /// before <paramref name="revision"/>, that was made at or before <paramref name="asOf"/>.
    /// Null when its history does not show it.</summary>
    Task<FindingItem?> FindingItemAsOfAsync(long itemId, int revision, DateTimeOffset asOf, CancellationToken cancellationToken);

    /// <summary>Who gave the Finding work item the reviewed result it holds at
    /// <paramref name="revision"/>, and who saved the reason it holds there: for each of the two
    /// fields, the revision at which it took that value, read back through the work item's own
    /// revisions. Null when either cannot be found.</summary>
    Task<FindingReview?> ReviewOfAsync(
        long itemId, int revision, string reviewedResult, string overrideReason, CancellationToken cancellationToken);
}

/// <summary>Azure DevOps answered 404 for a work item, or for one revision of it: the board
/// has none with this id that the identity of the hub can read. It is an answer and not a
/// fault of the moment: asking again gives the same.</summary>
public sealed class WorkItemNotFoundException(long workItemId, int revision = 0)
    : InvalidOperationException(revision > 0
        ? $"Azure DevOps has no revision {revision} of work item {workItemId} that Gatehouse can read: 404"
        : $"Azure DevOps has no work item {workItemId} that Gatehouse can read: 404")
{
    public long WorkItemId { get; } = workItemId;

    /// <summary>The revision that was asked for. 0 is the card as it stands now.</summary>
    public int Revision { get; } = revision;
}

/// <summary>
/// The live gate over the Azure DevOps REST API, authenticated as the hub's own managed
/// identity (gatehouseid), which is a member of the organization with Basic access and
/// Project Contributor on Gatehouse. No PAT and no secret: every write shows as gatehouseid,
/// so the work item history separates the AI's drafts from a person's approval (outcomes
/// 4d and 5). This replaced the Work Items PAT of spoke-design decision 13 on 5 Nov 2026,
/// once the "two directories" belief was checked and found wrong: the subscription and the
/// organization share one tenant. A fresh Entra token for the Azure DevOps resource rides
/// on every request (the credential caches and renews it). api-version 7.1 throughout; the
/// comment is written through System.History, the GA path. Work item writes demand
/// application/json-patch+json (4 Nov lesson).
/// </summary>
public sealed class AzureDevOpsWorkItemGate : IWorkItemGate
{
    public const string AwaitingApproval = "Awaiting approval";

    /// <summary>The state a person puts a card in to ask for an assessment, and the only state
    /// the hub moves a card to Awaiting approval from.</summary>
    public const string Drafting = "Drafting";

    /// <summary>The Azure DevOps resource, the same id the process scripts use for az tokens.</summary>
    public const string AzureDevOpsScope = "499b84ac-1321-427f-aa17-267ca6975798/.default";

    private const string ApiVersion = "7.1";

    private static readonly Regex Tags = new("<[^>]+>", RegexOptions.Compiled);

    private readonly HttpClient _http;
    private readonly TokenCredential _credential;
    private readonly string _baseUrl;
    private readonly string _organizationUrl;

    public AzureDevOpsWorkItemGate(HttpClient http, string organizationUrl, string project, TokenCredential credential)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(organizationUrl);
        ArgumentException.ThrowIfNullOrWhiteSpace(project);
        ArgumentNullException.ThrowIfNull(credential);

        _http = http;
        _credential = credential;
        _organizationUrl = organizationUrl.TrimEnd('/');
        _baseUrl = $"{_organizationUrl}/{Uri.EscapeDataString(project)}/_apis/wit";
    }

    private async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var token = await _credential.GetTokenAsync(new TokenRequestContext([AzureDevOpsScope]), cancellationToken);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.Token);
        return await _http.SendAsync(request, cancellationToken);
    }

    public async Task<Registration> GetRegistrationAsync(long workItemId, int revision, CancellationToken cancellationToken) =>
        (await GetCardAsync(workItemId, revision, cancellationToken)).Registration;

    public async Task<CardRevision> GetCardAsync(long workItemId, int revision, CancellationToken cancellationToken)
    {
        // Revision 0 is "as it stands now": an evaluation run is asked for by work item id only.
        var url = revision > 0
            ? $"{_baseUrl}/workitems/{workItemId}/revisions/{revision}?api-version={ApiVersion}"
            : $"{_baseUrl}/workitems/{workItemId}?api-version={ApiVersion}";
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        using var response = await SendAsync(request, cancellationToken);
        if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            throw new WorkItemNotFoundException(workItemId, revision);
        }

        await EnsureSuccess(response, $"read work item {workItemId} revision {revision}", cancellationToken);

        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
        return ReadCard(json.RootElement, revision);
    }

    public async Task<string> AttachFileAsync(long workItemId, string name, byte[] content, string comment, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        // Attachments, Create (Microsoft Learn, api-version 7.1, read 12 Nov 2026): the bytes go
        // up as application/octet-stream with the name in the query, and the answer holds the id
        // of the attachment and its address.
        var upload = $"{_baseUrl}/attachments?fileName={Uri.EscapeDataString(name)}&api-version={ApiVersion}";
        string id, address;
        using (var body = new ByteArrayContent(content))
        {
            body.Headers.ContentType = new MediaTypeHeaderValue(OctetStream);
            using var request = new HttpRequestMessage(HttpMethod.Post, upload) { Content = body };
            using var response = await SendAsync(request, cancellationToken);
            await EnsureSuccess(response, $"upload the file {name} for work item {workItemId}", cancellationToken);
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
            id = json.RootElement.TryGetProperty("id", out var given) ? given.GetString() ?? "" : "";
            address = json.RootElement.TryGetProperty("url", out var where) ? where.GetString() ?? "" : "";
        }

        // The answer gives the address with the name of the file as a query. The relation of a
        // work item names an attachment by its address alone, ending with its id: that is the
        // form Work Items, Update shows, and the form the hub reads the id back from.
        var query = address.IndexOf('?', StringComparison.Ordinal);
        var plain = query < 0 ? address : address[..query];
        if (!Guid.TryParse(id, out _) || !plain.EndsWith("/" + id, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"Azure DevOps answered the upload of {name} without the id and the address of an attachment.");
        }

        // Work Items, Update (Microsoft Learn, api-version 7.1): a file is on a work item as a
        // relation of the type AttachedFile, with the address of the attachment, and its name and
        // its comment among the attributes.
        await PatchAsync(
            workItemId,
            [new { op = "add", path = "/relations/-", value = new { rel = AttachedFile, url = plain, attributes = new { name, comment } } }],
            $"attach the file {name} to work item {workItemId}",
            cancellationToken);
        return id;
    }

    /// <summary>The relation type of a file attached to a work item (Microsoft Learn, Work Items, Update).</summary>
    public const string AttachedFile = "AttachedFile";

    /// <summary>The media type the hub asks an attachment in: the bytes as they are.</summary>
    public const string OctetStream = "application/octet-stream";

    /// <summary>How many changes of a card one request for its history asks for.</summary>
    public const int UpdatesPage = 200;

    /// <summary>How many such requests the hub makes for one card. A card with a longer history
    /// keeps its files, and a file whose change was not reached has nobody named.</summary>
    public const int UpdatesPagesAtMost = 25;

    public async Task<IReadOnlyList<CardAttachment>> AttachmentsOfAsync(long workItemId, int revision, CancellationToken cancellationToken)
    {
        // Revisions, Get and Work Items, Get Work Item (Microsoft Learn, api-version 7.1): with
        // $expand=relations the answer holds the relations of the work item. A file is one of them.
        var url = revision > 0
            ? $"{_baseUrl}/workitems/{workItemId}/revisions/{revision}?$expand=relations&api-version={ApiVersion}"
            : $"{_baseUrl}/workitems/{workItemId}?$expand=relations&api-version={ApiVersion}";
        IReadOnlyList<CardAttachment> files;
        int upTo;
        using (var request = new HttpRequestMessage(HttpMethod.Get, url))
        using (var response = await SendAsync(request, cancellationToken))
        {
            await EnsureSuccess(response, $"read the attachments of work item {workItemId} revision {revision}", cancellationToken);
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
            files = ReadAttachments(json.RootElement);
            upTo = json.RootElement.TryGetProperty("rev", out var rev) && rev.ValueKind == JsonValueKind.Number && rev.TryGetInt32(out var answered)
                ? answered
                : revision;
        }

        if (files.Count == 0)
        {
            return files;
        }

        // Updates, List (Microsoft Learn, api-version 7.1): the changes of the work item, each
        // with who made it and the relations it added, a page at a time.
        var changes = new List<AttachmentChange>();
        for (var page = 0; page < UpdatesPagesAtMost; page++)
        {
            var history = $"{_baseUrl}/workItems/{workItemId}/updates?$top={UpdatesPage}&$skip={page * UpdatesPage}&api-version={ApiVersion}";
            using var request = new HttpRequestMessage(HttpMethod.Get, history);
            using var response = await SendAsync(request, cancellationToken);
            await EnsureSuccess(response, $"read the history of work item {workItemId}", cancellationToken);
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
            if (ReadAttachmentChanges(json.RootElement, changes) < UpdatesPage)
            {
                break;
            }
        }

        return WithWhoAttached(files, changes, upTo > 0 ? upTo : int.MaxValue);
    }

    public async Task<byte[]?> DownloadAttachmentAsync(string attachmentId, long maxBytes, CancellationToken cancellationToken)
    {
        if (!Guid.TryParseExact(attachmentId, "D", out var id))
        {
            throw new ArgumentException($"\"{attachmentId}\" is not the id of an attachment.", nameof(attachmentId));
        }

        ArgumentOutOfRangeException.ThrowIfNegative(maxBytes);

        // Attachments, Get (Microsoft Learn, api-version 7.1): the content of the attachment, as
        // application/octet-stream, the media type the reference gives for the bytes as they are.
        using var request = new HttpRequestMessage(HttpMethod.Get, $"{_baseUrl}/attachments/{id:D}?api-version={ApiVersion}");
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(OctetStream));
        var token = await _credential.GetTokenAsync(new TokenRequestContext([AzureDevOpsScope]), cancellationToken);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.Token);
        // The headers first, so a file that says it is too large is never read.
        using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        await EnsureSuccess(response, $"download attachment {id:D}", cancellationToken);
        if (response.Content.Headers.ContentLength is { } length && length > maxBytes)
        {
            return null;
        }

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var kept = new MemoryStream();
        var buffer = new byte[81920];
        int read;
        while ((read = await stream.ReadAsync(buffer, cancellationToken)) > 0)
        {
            if (kept.Length + read > maxBytes)
            {
                return null;
            }

            kept.Write(buffer, 0, read);
        }

        return kept.ToArray();
    }

    /// <summary>The files among the relations of a work item answer, in the order of their names
    /// and then of their ids, without who attached them.</summary>
    public static IReadOnlyList<CardAttachment> ReadAttachments(JsonElement workItem)
    {
        if (!workItem.TryGetProperty("relations", out var relations) || relations.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        return [.. relations.EnumerateArray()
            .Where(IsAttachedFile)
            .Select(relation =>
            {
                var has = relation.TryGetProperty("attributes", out var attributes) && attributes.ValueKind == JsonValueKind.Object;
                return new CardAttachment(
                    AttachmentId(relation),
                    has ? Plain(attributes, "name") : "",
                    has && attributes.TryGetProperty("resourceSize", out var size) && size.ValueKind == JsonValueKind.Number && size.TryGetInt64(out var bytes) ? bytes : null,
                    has ? Plain(attributes, "comment") : "",
                    AttachedOn: has ? Date(attributes, "authorizedDate") : null);
            })
            .OrderBy(file => file.Name, StringComparer.Ordinal)
            .ThenBy(file => file.Id, StringComparer.Ordinal)];
    }

    /// <summary>Adds to the list each change of one page of a history that added a file. Returns
    /// how many changes the page holds, whatever they changed. A change that took a file away is
    /// not kept: a file that is on the card was added after it was last taken away, so the
    /// newest change that added it is the one that counts.</summary>
    public static int ReadAttachmentChanges(JsonElement updates, List<AttachmentChange> into)
    {
        if (!updates.TryGetProperty("value", out var value) || value.ValueKind != JsonValueKind.Array)
        {
            return 0;
        }

        var count = 0;
        foreach (var update in value.EnumerateArray())
        {
            count++;
            if (!update.TryGetProperty("rev", out var rev) || rev.ValueKind != JsonValueKind.Number || !rev.TryGetInt32(out var revision)
                || !update.TryGetProperty("relations", out var relations) || relations.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            if (!relations.TryGetProperty("added", out var added) || added.ValueKind != JsonValueKind.Array)
            {
                continue;
            }

            var (by, kind) = update.TryGetProperty("revisedBy", out var person) ? Who(person) : (null, "");
            foreach (var relation in added.EnumerateArray().Where(IsAttachedFile))
            {
                if (AttachmentId(relation) is { Length: > 0 } id)
                {
                    into.Add(new AttachmentChange(revision, id, by, kind));
                }
            }
        }

        return count;
    }

    /// <summary>Each file with who attached it: the newest change, not later than the revision,
    /// that added the file.</summary>
    public static IReadOnlyList<CardAttachment> WithWhoAttached(
        IReadOnlyList<CardAttachment> files, IEnumerable<AttachmentChange> changes, int upToRevision)
    {
        var newest = changes
            .Where(change => change.Revision <= upToRevision)
            .GroupBy(change => change.Id, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.MaxBy(change => change.Revision)!, StringComparer.Ordinal);

        return [.. files.Select(file => file.Id.Length > 0 && newest.TryGetValue(file.Id, out var change)
            ? file with { AttachedBy = change.By, AttachedByKind = change.Kind, AttachedAtRevision = change.Revision }
            : file)];
    }

    private static bool IsAttachedFile(JsonElement relation) =>
        relation.ValueKind == JsonValueKind.Object
        && relation.TryGetProperty("rel", out var rel) && rel.ValueKind == JsonValueKind.String
        && rel.GetString() == AttachedFile;

    /// <summary>The id of an attachment from the address of its relation: the last part of an
    /// address under "attachments", when it is an id. Anything else gives no id, so the hub
    /// never asks for a file at an address it does not know the form of.</summary>
    private static string AttachmentId(JsonElement relation)
    {
        if (!relation.TryGetProperty("url", out var url) || url.ValueKind != JsonValueKind.String
            || !Uri.TryCreate(url.GetString(), UriKind.Absolute, out var address))
        {
            return "";
        }

        var parts = address.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length >= 2
            && string.Equals(parts[^2], "attachments", StringComparison.OrdinalIgnoreCase)
            && Guid.TryParseExact(parts[^1], "D", out var id)
                ? id.ToString("D")
                : "";
    }

    /// <summary>A text of an answer as it is, trimmed. A name of a file is not markup.</summary>
    private static string Plain(JsonElement fields, string name) =>
        fields.TryGetProperty(name, out var field) && field.ValueKind == JsonValueKind.String ? field.GetString()!.Trim() : "";

    /// <summary>The work item type of a registered system, as the trigger rules name it.</summary>
    public const string AiSystemType = "AISystem";

    /// <summary>The query behind the register: every work item of that type in the project.</summary>
    public const string SystemsQuery =
        "Select [System.Id] From WorkItems Where [System.TeamProject] = @project " +
        "And [System.WorkItemType] = '" + AiSystemType + "' Order By [System.Id]";

    public async Task<IReadOnlyList<long>> ListSystemsAsync(CancellationToken cancellationToken)
    {
        // Wiql, Query By Wiql (Microsoft Learn, api-version 7.1): the answer holds workItems,
        // each with its id. The project is in the address, so @project is this project.
        var url = $"{_baseUrl}/wiql?api-version={ApiVersion}";
        using var content = new StringContent(JsonSerializer.Serialize(new { query = SystemsQuery }), Encoding.UTF8, "application/json");
        using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = content };
        using var response = await SendAsync(request, cancellationToken);
        await EnsureSuccess(response, "list the AISystem work items", cancellationToken);

        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
        return ReadSystems(json.RootElement);
    }

    /// <summary>The ids in a query answer, in order and once each.</summary>
    public static IReadOnlyList<long> ReadSystems(JsonElement answer) =>
        answer.TryGetProperty("workItems", out var items) && items.ValueKind == JsonValueKind.Array
            ? [.. items.EnumerateArray()
                .Where(item => item.TryGetProperty("id", out var id) && id.ValueKind == JsonValueKind.Number)
                .Select(item => item.GetProperty("id").GetInt64())
                .Distinct()
                .Order()]
            : [];

    /// <summary>One work item answer from Azure DevOps to the card at that revision: the
    /// registration, System.State, and System.ChangedBy and System.ChangedDate, which on a
    /// revision are who made it and when.</summary>
    public static CardRevision ReadCard(JsonElement workItem, int revisionAsked)
    {
        var fields = workItem.GetProperty("fields");
        var (changedBy, kind) = Changer(fields);
        return new CardRevision(
            ReadRegistration(workItem, revisionAsked),
            Text(fields, "System.State"),
            changedBy,
            kind,
            Date(fields, "System.ChangedDate"));
    }

    /// <summary>One work item answer from Azure DevOps to a registration. "rev" at the root is
    /// the revision answered; an answer without it keeps the revision asked for.</summary>
    public static Registration ReadRegistration(JsonElement workItem, int revisionAsked)
    {
        var fields = workItem.GetProperty("fields");
        var revision = workItem.TryGetProperty("rev", out var rev)
            && rev.ValueKind == JsonValueKind.Number
            && rev.TryGetInt32(out var answered)
                ? answered
                : revisionAsked;

        return new Registration(
            Text(fields, "System.Title"),
            Identity(fields, "Custom.GatehouseSystemOwner"),
            Text(fields, "Custom.GatehouseIntendedUse"),
            Text(fields, "Custom.GatehouseRiskTier"),
            Text(fields, "Custom.GatehouseFrameworks"),
            Text(fields, "System.Description"),
            Text(fields, "System.Tags"),
            revision,
            Text(fields, "System.WorkItemType"));
    }

    public async Task AddCommentAsync(long workItemId, string html, CancellationToken cancellationToken)
    {
        await PatchAsync(
            workItemId,
            [new { op = "add", path = "/fields/System.History", value = html }],
            $"comment on work item {workItemId}",
            cancellationToken);
    }

    public async Task<Handover> MoveToAwaitingApprovalAsync(long workItemId, int startedAtRevision, CancellationToken cancellationToken)
    {
        var now = await GetCardAsync(workItemId, 0, cancellationToken);

        // In Drafting is not enough, and neither is in Awaiting approval already: a card that
        // was moved away and sent again since the run was started has a later assessment, and
        // that one is the one a reviewer decides on. The history is read after the card, and the
        // write below holds the revision of the card as it was read, so a sending that lands in
        // between fails the write and is seen on the retry.
        if (await SentAgainAfterAsync(workItemId, startedAtRevision, cancellationToken) is { } sentAgainAt)
        {
            return new Handover(SentAgainAt: sentAgainAt);
        }

        if (now.State == AwaitingApproval)
        {
            return new Handover();
        }

        if (now.State != Drafting)
        {
            return new Handover(FoundIn: now.State);
        }

        // The test on /rev makes the write fail when the card changed after it was read, so the
        // move is made from Drafting or not at all. A failed write throws, the message is
        // retried, and the card is read again.
        await PatchAsync(
            workItemId,
            [
                new { op = "test", path = "/rev", value = (object)now.Registration.Revision },
                new { op = "add", path = "/fields/System.State", value = (object)AwaitingApproval },
            ],
            $"move work item {workItemId} from {Drafting} to {AwaitingApproval}",
            cancellationToken);
        return new Handover();
    }

    public async Task<int?> SentAgainAfterAsync(long workItemId, int revision, CancellationToken cancellationToken)
    {
        // A run that names no revision of its card has nothing to hold the history against.
        if (revision <= 0)
        {
            return null;
        }

        // Updates, List (Microsoft Learn, api-version 7.1): the changes of the work item, a page
        // at a time. A change that moved the card holds System.State with the old and the new
        // value, and rev is the revision the change made. A card with a longer history than the
        // pages read here is answered from what was read.
        var changes = new List<StateChange>();
        for (var page = 0; page < UpdatesPagesAtMost; page++)
        {
            var history = $"{_baseUrl}/workItems/{workItemId}/updates?$top={UpdatesPage}&$skip={page * UpdatesPage}&api-version={ApiVersion}";
            using var request = new HttpRequestMessage(HttpMethod.Get, history);
            using var response = await SendAsync(request, cancellationToken);
            await EnsureSuccess(response, $"read the history of work item {workItemId}", cancellationToken);
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
            if (ReadStateChanges(json.RootElement, changes) < UpdatesPage)
            {
                break;
            }
        }

        return SentAgainAfter(changes, revision);
    }

    /// <summary>Adds to the list each change of one page of a history that moved the card.
    /// Returns how many changes the page holds, whatever they changed.</summary>
    public static int ReadStateChanges(JsonElement updates, List<StateChange> into)
    {
        if (!updates.TryGetProperty("value", out var value) || value.ValueKind != JsonValueKind.Array)
        {
            return 0;
        }

        var count = 0;
        foreach (var update in value.EnumerateArray())
        {
            count++;
            if (!update.TryGetProperty("rev", out var rev) || rev.ValueKind != JsonValueKind.Number || !rev.TryGetInt32(out var revision)
                || !update.TryGetProperty("fields", out var fields) || fields.ValueKind != JsonValueKind.Object
                || !fields.TryGetProperty("System.State", out var state) || state.ValueKind != JsonValueKind.Object
                || !state.TryGetProperty("newValue", out var to) || to.ValueKind != JsonValueKind.String)
            {
                continue;
            }

            var from = state.TryGetProperty("oldValue", out var old) && old.ValueKind == JsonValueKind.String ? old.GetString()! : "";
            into.Add(new StateChange(revision, from, to.GetString()!));
        }

        return count;
    }

    /// <summary>The newest revision after the one named at which the card came into Drafting
    /// from another state, or null when no change says so.</summary>
    public static int? SentAgainAfter(IEnumerable<StateChange> changes, int revision) =>
        changes
            .Where(change => change.Revision > revision && change.To == Drafting && change.From != Drafting)
            .Select(change => (int?)change.Revision)
            .Max();

    /// <summary>How many revisions after a move the hub reads to be sure the card has stayed
    /// where the move left it. More than this has happened: the card is left to a person.</summary>
    public const int TakeBackLookBehind = 20;

    public async Task<bool> TakeBackAsync(
        long workItemId, int movedAtRevision, string from, string to, string html, CancellationToken cancellationToken)
    {
        var now = await GetCardAsync(workItemId, 0, cancellationToken);
        var latest = now.Registration.Revision;
        if (now.State != from || latest < movedAtRevision || latest - movedAtRevision > TakeBackLookBehind)
        {
            return false;
        }

        // In the same state now is not enough: a card moved away and back since is a later
        // move, with its own event, and taking it back here would undo a move nobody judged.
        for (var revision = movedAtRevision + 1; revision < latest; revision++)
        {
            if ((await GetCardAsync(workItemId, revision, cancellationToken)).State != from)
            {
                return false;
            }
        }

        // The test on /rev makes the write fail when the card changed after it was read
        // (Microsoft Learn, Work Items - Update: the examples open with it). A failed write
        // throws, the message is retried, and the decision is made again on the card as it is.
        await PatchAsync(
            workItemId,
            [
                new { op = "test", path = "/rev", value = (object)latest },
                new { op = "add", path = "/fields/System.State", value = (object)to },
                new { op = "add", path = "/fields/System.History", value = (object)html },
            ],
            $"take work item {workItemId} back from {from} to {to}",
            cancellationToken);
        return true;
    }

    public async Task RecordApprovalAsync(long workItemId, ApprovalFields fields, string html, CancellationToken cancellationToken)
    {
        await PatchAsync(
            workItemId,
            [
                new { op = "add", path = "/fields/Custom.GatehouseLastAssessedSnapshot", value = (object)fields.SnapshotId },
                new { op = "add", path = "/fields/Custom.GatehouseRunID", value = (object)fields.RunId },
                new { op = "add", path = "/fields/Custom.GatehouseApprovedBy", value = (object)Short(fields.ApprovedBy) },
                new { op = "add", path = "/fields/Custom.GatehouseApprovedOn", value = (object)fields.ApprovedOn.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", System.Globalization.CultureInfo.InvariantCulture) },
                new { op = "add", path = "/fields/Custom.GatehouseArtifact", value = (object)fields.Artifact },
                new { op = "add", path = "/fields/Custom.GatehousePhase", value = (object)fields.Phase },
                new { op = "add", path = "/fields/System.History", value = (object)html },
            ],
            $"write the approval on work item {workItemId}",
            cancellationToken);
    }

    /// <summary>The work item type of one finding that needs a person (process/finding.definition.json).</summary>
    public const string FindingType = "Finding";

    /// <summary>The final state of a Finding work item.</summary>
    public const string FindingClosed = "Closed";

    /// <summary>The link from a parent work item to a child, and from a child to its parent
    /// (Microsoft Learn, Reference guide for link types).</summary>
    public const string ChildLink = "System.LinkTypes.Hierarchy-Forward";
    public const string ParentLink = "System.LinkTypes.Hierarchy-Reverse";

    /// <summary>Work Items, Get Work Items Batch takes at most 200 ids (Microsoft Learn).</summary>
    public const int BatchLimit = 200;

    /// <summary>How many revisions of a Finding work item the hub reads back to find who gave
    /// it its reviewed result. More than this has happened since: nobody is named, and the
    /// approval does not count until a person looks.</summary>
    public const int ReviewLookBehind = 30;

    public static readonly IReadOnlyList<string> FindingFields =
    [
        "System.WorkItemType", "System.State", "System.ChangedDate", "Custom.GatehouseRunID", "Custom.GatehouseFindingID",
        "Custom.GatehouseReviewedResult", "Custom.GatehouseOverrideReason",
    ];

    public async Task<bool> HasFindingTypeAsync(CancellationToken cancellationToken)
    {
        // Work Item Types, List (Microsoft Learn, api-version 7.1): every type of the project.
        // The list is asked, not the one type, so a project without it is an answer and not an error.
        using var request = new HttpRequestMessage(HttpMethod.Get, $"{_baseUrl}/workitemtypes?api-version={ApiVersion}");
        using var response = await SendAsync(request, cancellationToken);
        await EnsureSuccess(response, "list the work item types", cancellationToken);

        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
        return ReadTypeNames(json.RootElement).Contains(FindingType, StringComparer.OrdinalIgnoreCase);
    }

    public static IReadOnlyList<string> ReadTypeNames(JsonElement answer) =>
        answer.TryGetProperty("value", out var types) && types.ValueKind == JsonValueKind.Array
            ? [.. types.EnumerateArray()
                .Where(type => type.TryGetProperty("name", out var name) && name.ValueKind == JsonValueKind.String)
                .Select(type => type.GetProperty("name").GetString()!)]
            : [];

    public async Task<IReadOnlyList<FindingItem>> FindingItemsOfAsync(long cardId, CancellationToken cancellationToken)
    {
        // The children of the card are its links of the child type; the link holds the address
        // of the child, which ends with its id.
        using var request = new HttpRequestMessage(HttpMethod.Get, $"{_baseUrl}/workitems/{cardId}?$expand=relations&api-version={ApiVersion}");
        using var response = await SendAsync(request, cancellationToken);
        await EnsureSuccess(response, $"read the links of work item {cardId}", cancellationToken);
        long[] children;
        using (var card = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken)))
        {
            children = [.. ReadChildren(card.RootElement)];
        }

        var items = new List<FindingItem>();
        foreach (var ids in children.Chunk(BatchLimit))
        {
            using var content = new StringContent(
                JsonSerializer.Serialize(new { ids, fields = FindingFields }), Encoding.UTF8, "application/json");
            using var batch = new HttpRequestMessage(HttpMethod.Post, $"{_baseUrl}/workitemsbatch?api-version={ApiVersion}") { Content = content };
            using var answer = await SendAsync(batch, cancellationToken);
            await EnsureSuccess(answer, $"read the child work items of work item {cardId}", cancellationToken);
            using var json = JsonDocument.Parse(await answer.Content.ReadAsStringAsync(cancellationToken));
            items.AddRange(ReadFindingItems(json.RootElement));
        }

        return [.. items.OrderBy(item => item.Id)];
    }

    /// <summary>The ids of the children in one work item answer that was asked with its relations.</summary>
    public static IReadOnlyList<long> ReadChildren(JsonElement workItem)
    {
        var ids = new List<long>();
        if (!workItem.TryGetProperty("relations", out var relations) || relations.ValueKind != JsonValueKind.Array)
        {
            return ids;
        }

        foreach (var relation in relations.EnumerateArray())
        {
            if (relation.TryGetProperty("rel", out var rel) && rel.ValueKind == JsonValueKind.String
                && rel.GetString() == ChildLink
                && relation.TryGetProperty("url", out var url) && url.ValueKind == JsonValueKind.String
                && long.TryParse(url.GetString()!.TrimEnd('/').Split('/')[^1], out var id))
            {
                ids.Add(id);
            }
        }

        return [.. ids.Distinct().Order()];
    }

    /// <summary>The Finding work items in one batch answer. A child of another type is not one.</summary>
    public static IReadOnlyList<FindingItem> ReadFindingItems(JsonElement answer)
    {
        var items = new List<FindingItem>();
        if (!answer.TryGetProperty("value", out var value) || value.ValueKind != JsonValueKind.Array)
        {
            return items;
        }

        foreach (var workItem in value.EnumerateArray())
        {
            if (ReadFindingItem(workItem) is { } item)
            {
                items.Add(item);
            }
        }

        return items;
    }

    private static FindingItem? ReadFindingItem(JsonElement workItem)
    {
        if (!workItem.TryGetProperty("fields", out var fields)
            || !workItem.TryGetProperty("id", out var id) || !id.TryGetInt64(out var number)
            || !string.Equals(Text(fields, "System.WorkItemType"), FindingType, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var revision = workItem.TryGetProperty("rev", out var rev) && rev.TryGetInt32(out var answered) ? answered : 0;
        return new FindingItem(
            number, revision, Text(fields, "System.State"),
            Text(fields, "Custom.GatehouseRunID"), Text(fields, "Custom.GatehouseFindingID"),
            Text(fields, "Custom.GatehouseReviewedResult"), Text(fields, "Custom.GatehouseOverrideReason"),
            Date(fields, "System.ChangedDate"));
    }

    public async Task<CardPlacement> CardPlacementAsync(long cardId, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(
            HttpMethod.Get, $"{_baseUrl}/workitems/{cardId}?fields=Custom.GatehouseSystemOwner,System.AreaPath&api-version={ApiVersion}");
        using var response = await SendAsync(request, cancellationToken);
        await EnsureSuccess(response, $"read the owner and the area of work item {cardId}", cancellationToken);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
        return new CardPlacement(ReadOwnerAccount(json.RootElement), ReadAreaPath(json.RootElement));
    }

    /// <summary>The area path of a work item, as it stands: a path is a name, so no character of it is changed.</summary>
    public static string? ReadAreaPath(JsonElement workItem) =>
        workItem.TryGetProperty("fields", out var fields)
        && fields.TryGetProperty("System.AreaPath", out var area) && area.ValueKind == JsonValueKind.String
        && !string.IsNullOrWhiteSpace(area.GetString())
            ? area.GetString()
            : null;

    /// <summary>The owner as Azure DevOps takes an identity in a write: the unique name of the
    /// identity object, or the older "Display Name &lt;account&gt;" text as it stands.</summary>
    public static string? ReadOwnerAccount(JsonElement workItem)
    {
        if (!workItem.TryGetProperty("fields", out var fields)
            || !fields.TryGetProperty("Custom.GatehouseSystemOwner", out var owner))
        {
            return null;
        }

        var account = owner.ValueKind switch
        {
            JsonValueKind.Object when owner.TryGetProperty("uniqueName", out var unique) && unique.ValueKind == JsonValueKind.String
                => unique.GetString(),
            JsonValueKind.String => owner.GetString(),
            _ => null,
        };
        return string.IsNullOrWhiteSpace(account) ? null : account.Trim();
    }

    public async Task<long> CreateFindingItemAsync(long cardId, FindingItemDraft draft, CancellationToken cancellationToken)
    {
        // Work Items, Create (Microsoft Learn, api-version 7.1): POST .../workitems/${type} with a
        // JSON patch document. The parent is a link of the new work item to the card.
        var url = $"{_baseUrl}/workitems/${FindingType}?api-version={ApiVersion}";
        var withOwner = draft.AssignTo is not null;
        using var first = await PostPatchAsync(url, FindingOperations(cardId, draft, withOwner), cancellationToken);
        if (first.IsSuccessStatusCode)
        {
            return await ReadIdAsync(first, cancellationToken);
        }

        if (!withOwner || (int)first.StatusCode != 400)
        {
            await EnsureSuccess(first, $"create a Finding work item under work item {cardId}", cancellationToken);
        }

        // The owner of the card may be an identity a work item cannot be assigned to. The finding
        // matters more than its first owner: it is made without one, and a person assigns it.
        using var second = await PostPatchAsync(url, FindingOperations(cardId, draft, withOwner: false), cancellationToken);
        await EnsureSuccess(second, $"create a Finding work item under work item {cardId}", cancellationToken);
        return await ReadIdAsync(second, cancellationToken);
    }

    /// <summary>The patch document of a new Finding work item, as Azure DevOps takes it.</summary>
    public object[] FindingOperations(long cardId, FindingItemDraft draft, bool withOwner)
    {
        var operations = new List<object>
        {
            new { op = "add", path = "/fields/System.Title", value = (object)Short(draft.Title) },
            new { op = "add", path = "/fields/System.Description", value = (object)draft.DescriptionHtml },
            new { op = "add", path = "/fields/Custom.GatehouseRunID", value = (object)draft.RunId },
            new { op = "add", path = "/fields/Custom.GatehouseFindingID", value = (object)draft.FindingId },
            new { op = "add", path = "/fields/Custom.GatehouseRequirement", value = (object)Short(draft.RequirementId) },
            new { op = "add", path = "/fields/Custom.GatehouseInstrument", value = (object)Short(draft.Instrument) },
            new { op = "add", path = "/fields/Custom.GatehouseResult", value = (object)draft.Result },
            new { op = "add", path = "/fields/Custom.GatehouseConfidence", value = (object)draft.Confidence },
            new
            {
                op = "add",
                path = "/relations/-",
                value = (object)new { rel = ParentLink, url = $"{_organizationUrl}/_apis/wit/workItems/{cardId}" },
            },
        };
        if (draft.AreaPath is not null)
        {
            operations.Add(new { op = "add", path = "/fields/System.AreaPath", value = (object)draft.AreaPath });
        }

        if (withOwner && draft.AssignTo is not null)
        {
            operations.Add(new { op = "add", path = "/fields/System.AssignedTo", value = (object)draft.AssignTo });
        }

        return [.. operations];
    }

    private async Task<HttpResponseMessage> PostPatchAsync(string url, object[] operations, CancellationToken cancellationToken)
    {
        using var content = new StringContent(JsonSerializer.Serialize(operations), Encoding.UTF8, "application/json-patch+json");
        using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = content };
        return await SendAsync(request, cancellationToken);
    }

    private static async Task<long> ReadIdAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
        return json.RootElement.TryGetProperty("id", out var id) && id.TryGetInt64(out var number)
            ? number
            : throw new InvalidOperationException("Azure DevOps created a work item and its answer holds no id.");
    }

    public async Task CloseFindingItemAsync(long itemId, string html, CancellationToken cancellationToken)
    {
        await PatchAsync(
            itemId,
            [
                new { op = "add", path = "/fields/System.State", value = (object)FindingClosed },
                new { op = "add", path = "/fields/System.History", value = (object)html },
            ],
            $"close Finding work item {itemId}",
            cancellationToken);
    }

    public async Task<FindingItem?> FindingItemAsOfAsync(long itemId, int revision, DateTimeOffset asOf, CancellationToken cancellationToken)
    {
        // Back from the revision that was read to the newest one that is not later than the
        // moment asked for. A revision without a date cannot be placed, so it is passed over.
        for (var number = revision; number >= 1 && number > revision - ReviewLookBehind; number--)
        {
            using var json = await RevisionAsync(itemId, number, cancellationToken);
            if (json.RootElement.TryGetProperty("fields", out var fields)
                && Date(fields, "System.ChangedDate") is { } changed && changed <= asOf)
            {
                return ReadFindingItem(json.RootElement) is { } item ? item with { Revision = number } : null;
            }
        }

        return null;
    }

    public async Task<FindingReview?> ReviewOfAsync(
        long itemId, int revision, string reviewedResult, string overrideReason, CancellationToken cancellationToken)
    {
        // Back from the revision that was read, for each of the two fields, to the revision
        // where it took the value it holds: the revision before it held another value, or there
        // is none before it. The two are followed in one pass, and each stops on its own.
        (RequestedByDoc? By, string Kind, DateTimeOffset? On, int Revision)? result = null;
        RequestedByDoc? reasonBy = null;
        var reasonFound = false;
        var resultOpen = true;
        var reasonOpen = true;
        var number = revision;
        for (; number >= 1 && number > revision - ReviewLookBehind && (resultOpen || reasonOpen); number--)
        {
            using var json = await RevisionAsync(itemId, number, cancellationToken);
            var fields = json.RootElement.GetProperty("fields");
            var (by, kind) = Changer(fields);
            if (resultOpen)
            {
                if (Text(fields, "Custom.GatehouseReviewedResult") == reviewedResult)
                {
                    result = (by, kind, Date(fields, "System.ChangedDate"), number);
                }
                else
                {
                    resultOpen = false;
                }
            }

            if (reasonOpen)
            {
                if (Text(fields, "Custom.GatehouseOverrideReason") == overrideReason)
                {
                    reasonBy = by;
                    reasonFound = true;
                }
                else
                {
                    reasonOpen = false;
                }
            }

            // The revision that was asked about does not hold one of the two values: nothing to follow.
            if ((!resultOpen && result is null) || (!reasonOpen && !reasonFound))
            {
                return null;
            }
        }

        // A field that still held its value where the reading stopped: at revision 1 whoever made
        // the work item set it. Short of revision 1 the look behind ran out, and nobody is named.
        if ((resultOpen || reasonOpen) && number >= 1)
        {
            return null;
        }

        return result is { } found && reasonFound
            ? new FindingReview(found.By, found.Kind, found.On, found.Revision, reasonBy)
            : null;
    }

    private async Task<JsonDocument> RevisionAsync(long itemId, int number, CancellationToken cancellationToken)
    {
        // Revisions, Get (Microsoft Learn, api-version 7.1): the work item as it stood at one revision.
        using var request = new HttpRequestMessage(
            HttpMethod.Get, $"{_baseUrl}/workitems/{itemId}/revisions/{number}?api-version={ApiVersion}");
        using var response = await SendAsync(request, cancellationToken);
        await EnsureSuccess(response, $"read Finding work item {itemId} revision {number}", cancellationToken);
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
    }

    private async Task PatchAsync(long workItemId, object[] operations, string doing, CancellationToken cancellationToken)
    {
        var url = $"{_baseUrl}/workitems/{workItemId}?api-version={ApiVersion}";
        using var content = new StringContent(JsonSerializer.Serialize(operations), Encoding.UTF8, "application/json-patch+json");
        using var request = new HttpRequestMessage(HttpMethod.Patch, url) { Content = content };
        using var response = await SendAsync(request, cancellationToken);
        await EnsureSuccess(response, doing, cancellationToken);
    }

    private static async Task EnsureSuccess(HttpResponseMessage response, string doing, CancellationToken cancellationToken)
    {
        if (response.IsSuccessStatusCode)
        {
            return;
        }

        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        throw new InvalidOperationException(
            $"Azure DevOps refused to {doing}: {(int)response.StatusCode} {Truncate(body)}");
    }

    private static string Truncate(string text) => text.Length <= 300 ? text : text[..300];

    /// <summary>A single line text field holds up to 255 characters (Microsoft Learn, query field
    /// data types: String). A longer name is cut here so the write is not refused; the run
    /// record and the comment keep it whole.</summary>
    public const int ShortTextLimit = 255;

    private static string Short(string text) => text.Length <= ShortTextLimit ? text : text[..ShortTextLimit];

    /// <summary>A field as plain text: tags stripped and entities decoded, because
    /// System.Description is an HTML field and the judge must see the registration's own
    /// words, not its markup. An absent field is empty, and the scope parser or the
    /// readiness of the entry decides what that means.</summary>
    private static string Text(JsonElement fields, string name)
    {
        if (!fields.TryGetProperty(name, out var field) || field.ValueKind != JsonValueKind.String)
        {
            return "";
        }

        var plain = System.Net.WebUtility.HtmlDecode(Tags.Replace(field.GetString()!, " "));
        return Regex.Replace(plain, @"\s+", " ").Trim();
    }

    /// <summary>Who made a revision: the id and the display name of System.ChangedBy, never the
    /// email, and the kind of identity from its descriptor. The same two shapes as any identity
    /// field: an object, or the older "Display Name &lt;email&gt;" string, which has no id.</summary>
    private static (RequestedByDoc? By, string Kind) Changer(JsonElement fields) =>
        fields.TryGetProperty("System.ChangedBy", out var field) ? Who(field) : (null, "");

    /// <summary>One identity as Azure DevOps gives it: an object with an id, a display name and a
    /// descriptor, or the older "Display Name &lt;email&gt;" text, which an object may also carry
    /// as its "name". The id and the display name are kept, never the email, and the kind is the
    /// part of the descriptor before its first dot. A display name can itself end in angle
    /// brackets: the board gave the hub's own identity as its name and then an id in brackets
    /// (12 Nov 2026). What stands in brackets is cut off there too.</summary>
    private static (RequestedByDoc? By, string Kind) Who(JsonElement field)
    {
        var name = "";
        string? id = null;
        var kind = "";
        if (field.ValueKind == JsonValueKind.Object)
        {
            if (field.TryGetProperty("displayName", out var displayName) && displayName.ValueKind == JsonValueKind.String)
            {
                name = BeforeTheEmail(displayName.GetString()!);
            }
            else if (field.TryGetProperty("name", out var legacy) && legacy.ValueKind == JsonValueKind.String)
            {
                name = BeforeTheEmail(legacy.GetString()!);
            }

            if (field.TryGetProperty("id", out var idField) && idField.ValueKind == JsonValueKind.String)
            {
                id = idField.GetString();
            }

            if (field.TryGetProperty("descriptor", out var descriptor) && descriptor.ValueKind == JsonValueKind.String)
            {
                var text = descriptor.GetString()!;
                var dot = text.IndexOf('.');
                kind = dot > 0 ? text[..dot] : "";
            }
        }
        else if (field.ValueKind == JsonValueKind.String)
        {
            name = BeforeTheEmail(field.GetString()!);
        }

        return (string.IsNullOrWhiteSpace(id) && name.Length == 0
            ? null
            : new RequestedByDoc(string.IsNullOrWhiteSpace(id) ? null : id, name.Length == 0 ? null : name), kind);
    }

    /// <summary>A name without what stands in angle brackets after it: an email, or an id.</summary>
    private static string BeforeTheEmail(string text)
    {
        var bracket = text.IndexOf('<');
        return (bracket < 0 ? text : text[..bracket]).Trim();
    }

    private static DateTimeOffset? Date(JsonElement fields, string name) =>
        fields.TryGetProperty(name, out var field)
        && field.ValueKind == JsonValueKind.String
        && DateTimeOffset.TryParse(
            field.GetString(),
            System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.AssumeUniversal | System.Globalization.DateTimeStyles.AdjustToUniversal,
            out var parsed)
            ? parsed
            : null;

    /// <summary>An identity field arrives as an object with a displayName, or as the older
    /// "Display Name &lt;email&gt;" string. Only the name is kept; never the email.</summary>
    private static string Identity(JsonElement fields, string name)
    {
        if (!fields.TryGetProperty(name, out var field))
        {
            return "";
        }

        if (field.ValueKind == JsonValueKind.Object
            && field.TryGetProperty("displayName", out var displayName)
            && displayName.ValueKind == JsonValueKind.String)
        {
            return BeforeTheEmail(displayName.GetString()!);
        }

        if (field.ValueKind == JsonValueKind.String)
        {
            return BeforeTheEmail(field.GetString()!);
        }

        return "";
    }
}

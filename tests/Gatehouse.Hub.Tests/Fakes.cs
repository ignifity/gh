using System.Collections.Concurrent;
using Gatehouse.Core;
using Gatehouse.Standards;

namespace Gatehouse.Hub.Tests;

/// <summary>The run store in memory, the same contract the Cosmos store keeps.</summary>
public sealed class FakeRunStore : IRunStore
{
    public ConcurrentDictionary<string, RunRecord> Records { get; } = new();

    public Task<CreateOutcome> TryCreateAsync(RunRecord record, CancellationToken cancellationToken) =>
        Task.FromResult(Records.TryAdd(record.id, record) ? CreateOutcome.Created : CreateOutcome.AlreadyExists);

    /// <summary>The ids of the runs that were read whole, in order.</summary>
    public List<string> Gets { get; } = [];

    /// <summary>One run, whole. Like the store, it is found only under the work item it belongs
    /// to: the work item is the partition the record lives in.</summary>
    public Task<RunRecord?> GetAsync(string runId, long workItemId, CancellationToken cancellationToken)
    {
        Gets.Add(runId);
        return Task.FromResult(Records.TryGetValue(runId, out var record) && record.workItemId == workItemId ? record : null);
    }

    public Task<MoveOutcome> TryMoveAsync(string runId, long workItemId, RunState to, CancellationToken cancellationToken)
    {
        if (!Records.TryGetValue(runId, out var record))
        {
            return Task.FromResult(MoveOutcome.NotFound);
        }

        if (!Enum.TryParse<RunState>(record.state, out var from) || !RunStateMachine.CanMove(from, to))
        {
            return Task.FromResult(MoveOutcome.InvalidMove);
        }

        Records[runId] = record with { state = to.ToString() };
        return Task.FromResult(MoveOutcome.Moved);
    }

    public Task<UpdateOutcome> TryUpdateAsync(
        string runId, long workItemId, Func<RunRecord, RunRecord?> change, CancellationToken cancellationToken)
    {
        if (!Records.TryGetValue(runId, out var record))
        {
            return Task.FromResult(UpdateOutcome.NotFound);
        }

        var changed = change(record);
        if (changed is null)
        {
            return Task.FromResult(UpdateOutcome.NoChange);
        }

        Records[runId] = changed with { updatedAt = DateTimeOffset.UtcNow };
        return Task.FromResult(UpdateOutcome.Updated);
    }

    /// <summary>The ids of the records that were deleted, in order.</summary>
    public List<string> Deletes { get; } = [];

    /// <summary>Something that happens right before the store looks at a record to delete it,
    /// and right after a record is gone: a test lets another writer in, or cuts the work.</summary>
    public Action<string>? BeforeDelete { get; set; }

    public Action<string>? AfterDelete { get; set; }

    /// <summary>Deletes a record only under the work item it belongs to, and only while it is
    /// still what the caller read, like the store.</summary>
    public Task<DeleteOutcome> TryDeleteAsync(
        string runId, long workItemId, string state, DateTimeOffset updatedAt, CancellationToken cancellationToken)
    {
        BeforeDelete?.Invoke(runId);
        if (!Records.TryGetValue(runId, out var record) || record.workItemId != workItemId)
        {
            return Task.FromResult(DeleteOutcome.NotFound);
        }

        if (record.state != state || record.updatedAt != updatedAt)
        {
            return Task.FromResult(DeleteOutcome.Changed);
        }

        Records.TryRemove(runId, out _);
        Deletes.Add(runId);
        AfterDelete?.Invoke(runId);
        return Task.FromResult(DeleteOutcome.Deleted);
    }

    /// <summary>Something that happens to the records right after they were read, so a test can
    /// let another writer in between a read and a write.</summary>
    public Action? AfterRunsOf { get; set; }

    /// <summary>The runs of one card as the Cosmos query gives them: each record holds the parts
    /// the query of the store names and nothing else, so a test sees what the hub sees.</summary>
    public Task<IReadOnlyList<RunRecord>> RunsOfAsync(long workItemId, CancellationToken cancellationToken)
    {
        IReadOnlyList<RunRecord> found = [.. Records.Values.Where(record => record.workItemId == workItemId).Select(AsListed)];
        AfterRunsOf?.Invoke();
        return Task.FromResult(found);
    }

    /// <summary>The parts of a run record that the query for the runs of a card selects, read
    /// from the query itself (11 Nov 2026). Until then this fake left out a list written by
    /// hand, and a part that was added to the record and not to the query was there in a test
    /// and missing live.</summary>
    public static IReadOnlySet<string> Listed { get; } = PartsOf(CosmosRunStore.RunsOfQuery);

    private static HashSet<string> PartsOf(string query)
    {
        const string select = "SELECT ";
        var from = query.IndexOf(" FROM ", StringComparison.Ordinal);
        if (!query.StartsWith(select, StringComparison.Ordinal) || from < 0)
        {
            throw new InvalidOperationException("The query for the runs of a card is not of the form this fake reads: SELECT c.a, c.b FROM ...");
        }

        return [.. query[select.Length..from].Split(',').Select(part => part.Trim()).Select(part =>
            part.StartsWith("c.", StringComparison.Ordinal) && part.Length > 2
                ? part[2..]
                : throw new InvalidOperationException($"The query for the runs of a card selects \"{part}\", which this fake cannot read."))];
    }

    /// <summary>A record with the parts the query selects, and every other part as a record
    /// that never had it.</summary>
    public static RunRecord AsListed(RunRecord record)
    {
        var constructor = typeof(RunRecord).GetConstructors().Single();
        var parts = constructor.GetParameters().Select(parameter =>
            Listed.Contains(parameter.Name!) ? typeof(RunRecord).GetProperty(parameter.Name!)!.GetValue(record)
            : parameter.HasDefaultValue ? parameter.DefaultValue
            : throw new InvalidOperationException($"The query for the runs of a card does not select {parameter.Name}, and a run record cannot be without it."));
        return (RunRecord)constructor.Invoke([.. parts]);
    }
}

/// <summary>The Azure DevOps gate in memory: the registration it serves, the comments it
/// received, what it saw when the card moved, and, for the tests of a decision, the revisions
/// of the card as a test wrote them.</summary>
public sealed class FakeWorkItemGate(Registration registration) : IWorkItemGate
{
    public static readonly RequestedByDoc Hub = new("id-hub", HubAudit.Actor);

    public List<string> Comments { get; } = [];
    public List<int> RevisionsAsked { get; } = [];
    public int Moves { get; private set; }
    public Action? OnMove { get; set; }

    /// <summary>The registration the card holds; a test changes it to edit the card.</summary>
    public Registration Card { get; set; } = registration;

    /// <summary>The id the card has on the board, for a list of the systems.</summary>
    public long Id { get; init; } = 5;

    public Task<IReadOnlyList<long>> ListSystemsAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<long>>([Id]);

    /// <summary>One revision of the card: its state and who made it. Registration is set only
    /// when that revision held another text than <see cref="Card"/>.</summary>
    public sealed record Revision(
        string State, RequestedByDoc? By, string Kind = "aad", DateTimeOffset? On = null, Registration? Registration = null);

    /// <summary>The revisions a test wrote, and the ones the gate added by writing. A revision
    /// nobody wrote reads as the nearest earlier one.</summary>
    public SortedDictionary<int, Revision> Revisions { get; } = [];

    /// <summary>The state of the card as it stands, and every time the hub took it back.</summary>
    public string State => Revisions.Count == 0 ? "" : Revisions[Latest].State;
    public List<(string From, string To)> TakenBack { get; } = [];

    /// <summary>The approval fields the hub wrote, each time it wrote them.</summary>
    public List<ApprovalFields> Approvals { get; } = [];

    private int Latest => Revisions.Count == 0 ? 0 : Revisions.Keys.Max();

    /// <summary>A person, or anyone, saves the card: one more revision.</summary>
    public int Save(string state, RequestedByDoc? by, int? revision = null, string kind = "aad", DateTimeOffset? on = null, Registration? registration = null)
    {
        var number = revision ?? Latest + 1;
        Revisions[number] = new Revision(state, by, kind, on, registration);
        return number;
    }

    public Task<Registration> GetRegistrationAsync(long workItemId, int revision, CancellationToken cancellationToken)
    {
        RevisionsAsked.Add(revision);
        return Task.FromResult(Card);
    }

    /// <summary>How often the card was read with its state.</summary>
    public int CardsRead { get; private set; }

    /// <summary>The files attached to the card, for each revision a test names. A revision
    /// without a list of its own has the files of the newest one before it.</summary>
    public SortedDictionary<int, IReadOnlyList<CardAttachment>> Attachments { get; } = [];

    public List<int> AttachmentsAsked { get; } = [];

    public Task<IReadOnlyList<CardAttachment>> AttachmentsOfAsync(long workItemId, int revision, CancellationToken cancellationToken)
    {
        AttachmentsAsked.Add(revision);
        var number = revision == 0 ? Latest : revision;
        return Task.FromResult(Attachments.Where(pair => pair.Key <= number).Select(pair => pair.Value).LastOrDefault() ?? []);
    }

    /// <summary>The bytes of each attachment, by its id. An id without bytes cannot be downloaded.</summary>
    public Dictionary<string, byte[]> Files { get; } = [];

    /// <summary>Every file the hub attached, in order: the name, the comment beside it and the id.</summary>
    public List<(string Name, string Comment, string Id)> Attached { get; } = [];

    /// <summary>When set, the next attach fails once, like a write the board refuses.</summary>
    public bool AttachFails { get; set; }

    /// <summary>The hub attaches a file: the board keeps the bytes under a new id, and the card
    /// gets one more revision, made by the hub, with the files it had and this one, in the order
    /// of their names.</summary>
    public Task<string> AttachFileAsync(long workItemId, string name, byte[] content, string comment, CancellationToken cancellationToken)
    {
        if (AttachFails)
        {
            AttachFails = false;
            throw new InvalidOperationException($"Azure DevOps refused to attach the file {name} to work item {workItemId}: 503");
        }

        var id = $"00000000-0000-4000-8000-{Attached.Count + 1:000000000000}";
        Files[id] = content;
        Attached.Add((name, comment, id));
        var revision = Save(State, Hub, kind: "", on: Now);
        var before = Attachments.Where(pair => pair.Key <= revision).Select(pair => pair.Value).LastOrDefault() ?? [];
        Attachments[revision] =
        [
            .. before.Append(new CardAttachment(id, name, content.LongLength, comment, Hub, "", Now, revision))
                .OrderBy(file => file.Name, StringComparer.Ordinal).ThenBy(file => file.Id, StringComparer.Ordinal),
        ];
        return Task.FromResult(id);
    }

    public List<(string Id, long MaxBytes)> Downloads { get; } = [];

    public Task<byte[]?> DownloadAttachmentAsync(string attachmentId, long maxBytes, CancellationToken cancellationToken)
    {
        Downloads.Add((attachmentId, maxBytes));
        if (!Files.TryGetValue(attachmentId, out var bytes))
        {
            throw new InvalidOperationException($"Azure DevOps refused to download attachment {attachmentId}: 404");
        }

        return Task.FromResult(bytes.LongLength > maxBytes ? null : bytes);
    }

    /// <summary>The revisions the card was read at with its state, in order. 0 is "as it stands now".</summary>
    public List<int> CardRevisionsAsked { get; } = [];

    public Task<CardRevision> GetCardAsync(long workItemId, int revision, CancellationToken cancellationToken)
    {
        CardsRead++;
        CardRevisionsAsked.Add(revision);
        var number = revision == 0 ? Latest : revision;
        var known = Revisions.Where(pair => pair.Key <= number).Select(pair => pair.Value).LastOrDefault();
        return Task.FromResult(new CardRevision(
            (known?.Registration ?? Card) with { Revision = number },
            known?.State ?? "",
            known?.By,
            known is null ? "" : known.Kind,
            known?.On));
    }

    public Task<bool> TakeBackAsync(
        long workItemId, int movedAtRevision, string from, string to, string html, CancellationToken cancellationToken)
    {
        // The same rule as the live gate: still in the state the move left it, at every revision since.
        if (State != from || Revisions.Any(pair => pair.Key > movedAtRevision && pair.Value.State != from))
        {
            return Task.FromResult(false);
        }

        Save(to, Hub, kind: "");
        TakenBack.Add((from, to));
        Comments.Add(html);
        return Task.FromResult(true);
    }

    public Task RecordApprovalAsync(long workItemId, ApprovalFields fields, string html, CancellationToken cancellationToken)
    {
        Approvals.Add(fields);
        Comments.Add(html);
        Wrote();
        return Task.CompletedTask;
    }

    public Task AddCommentAsync(long workItemId, string html, CancellationToken cancellationToken)
    {
        // A comment on a Finding work item goes on that work item, not on the card.
        if (Findings.FirstOrDefault(finding => finding.Id == workItemId) is { } finding)
        {
            finding.Comments.Add(html);
            finding.Save(Hub, Now);
            return Task.CompletedTask;
        }

        Comments.Add(html);
        Wrote();
        OnComment?.Invoke();
        return Task.CompletedTask;
    }

    /// <summary>What happens on the board right after the hub wrote a comment on the card, for a
    /// test of an order.</summary>
    public Action? OnComment { get; set; }

    // ---- The Finding work items under the card ----

    /// <summary>One Finding work item of the fake board, with what the hub wrote and what a
    /// reviewer wrote on it.</summary>
    public sealed class FakeFinding(long id, FindingItemDraft draft, DateTimeOffset? made)
    {
        public static readonly RequestedByDoc Owner = new("id-owner", "O. Owner");

        public long Id { get; } = id;
        public FindingItemDraft Draft { get; set; } = draft;
        public string Type { get; set; } = AzureDevOpsWorkItemGate.FindingType;
        public List<string> Comments { get; } = [];

        /// <summary>One revision of the work item: what it held, who made it and when.</summary>
        public sealed record Rev(string State, string ReviewedResult, string OverrideReason, RequestedByDoc? By, DateTimeOffset? On);

        /// <summary>Every revision of the work item, the first one first. The hub made the first.</summary>
        public List<Rev> History { get; } = [new Rev("New", "", "", Hub, made)];

        public int Revision => History.Count;
        public string ReviewedResult => History[^1].ReviewedResult;
        public string OverrideReason => History[^1].OverrideReason;

        /// <summary>The state as it stands. Setting it is a save by the owner: one more revision.</summary>
        public string State
        {
            get => History[^1].State;
            set => Save(Owner, History[^1].On, state: value);
        }

        /// <summary>Anyone saves the work item: one more revision. What is not named stays as it was.</summary>
        public FakeFinding Save(RequestedByDoc? by, DateTimeOffset? on, string? state = null, string? reviewed = null, string? reason = null)
        {
            History.Add(new Rev(state ?? State, reviewed ?? ReviewedResult, reason ?? OverrideReason, by, on));
            return this;
        }

        /// <summary>The work item as the board answers it at one of its revisions.</summary>
        public FindingItem At(int revision)
        {
            var held = History[revision - 1];
            return new FindingItem(Id, revision, held.State, Draft.RunId, Draft.FindingId, held.ReviewedResult, held.OverrideReason, held.On);
        }
    }

    /// <summary>The clock of the fake board for what the hub writes on a Finding work item, and
    /// for a review a test gives no time. Before the approvals of the tests.</summary>
    public DateTimeOffset Now { get; set; } = new(2026, 11, 10, 13, 0, 0, TimeSpan.Zero);

    /// <summary>False: the project has no Finding work item type, as before the process block is run.</summary>
    public bool HasFindingType { get; set; } = true;

    /// <summary>The owner the card names, as Azure DevOps takes an identity in a write.</summary>
    public string? OwnerAccount { get; set; } = "owner@tamarack.example";

    /// <summary>The area the card is in.</summary>
    public string? AreaPath { get; set; } = "Gatehouse\\Tamarack Public Library";

    public List<FakeFinding> Findings { get; } = [];
    public long NextFindingId { get; set; } = 500;
    public int TypeChecks { get; private set; }
    public int PlacementReads { get; private set; }
    public int FindingLists { get; private set; }
    public List<long> ClosedFindings { get; } = [];

    /// <summary>When set, the create with this number (1 is the first) fails once, as a write
    /// that Azure DevOps refuses or a pass that is cut.</summary>
    public int? FailCreate { get; set; }
    private int _creates;

    /// <summary>What the hub does after it made a finding, for a test of an order.</summary>
    public Action<FakeFinding>? OnFindingCreated { get; set; }

    public Task<bool> HasFindingTypeAsync(CancellationToken cancellationToken)
    {
        TypeChecks++;
        return Task.FromResult(HasFindingType);
    }

    public Task<IReadOnlyList<FindingItem>> FindingItemsOfAsync(long cardId, CancellationToken cancellationToken)
    {
        FindingLists++;
        return Task.FromResult<IReadOnlyList<FindingItem>>(
        [
            .. Findings
                .Where(finding => finding.Type == AzureDevOpsWorkItemGate.FindingType)
                .OrderBy(finding => finding.Id)
                .Select(finding => finding.At(finding.Revision)),
        ]);
    }

    public Task<CardPlacement> CardPlacementAsync(long cardId, CancellationToken cancellationToken)
    {
        PlacementReads++;
        return Task.FromResult(new CardPlacement(OwnerAccount, AreaPath));
    }

    public Task<long> CreateFindingItemAsync(long cardId, FindingItemDraft draft, CancellationToken cancellationToken)
    {
        _creates++;
        if (FailCreate == _creates)
        {
            FailCreate = null;
            throw new InvalidOperationException("Azure DevOps refused to create a Finding work item under work item " + cardId + ": 503");
        }

        var finding = new FakeFinding(NextFindingId++, draft, Now);
        Findings.Add(finding);
        OnFindingCreated?.Invoke(finding);
        return Task.FromResult(finding.Id);
    }

    public Task CloseFindingItemAsync(long itemId, string html, CancellationToken cancellationToken)
    {
        var finding = Findings.Single(found => found.Id == itemId);
        finding.Save(Hub, Now, state: AzureDevOpsWorkItemGate.FindingClosed);
        finding.Comments.Add(html);
        ClosedFindings.Add(itemId);
        return Task.CompletedTask;
    }

    /// <summary>How often the hub read back how a Finding work item stood at a moment.</summary>
    public int AsOfReads { get; private set; }

    /// <summary>The same rule as the live gate: the newest revision, at or before the one named,
    /// that is not later than the moment. A revision without a time cannot be placed.</summary>
    public Task<FindingItem?> FindingItemAsOfAsync(long itemId, int revision, DateTimeOffset asOf, CancellationToken cancellationToken)
    {
        AsOfReads++;
        var finding = Findings.Single(found => found.Id == itemId);
        for (var number = Math.Min(revision, finding.Revision); number >= 1; number--)
        {
            if (finding.History[number - 1].On is { } on && on <= asOf)
            {
                return Task.FromResult<FindingItem?>(finding.At(number));
            }
        }

        return Task.FromResult<FindingItem?>(null);
    }

    /// <summary>The same rule as the live gate: for the result and for the reason, the revision
    /// where the field took the value it holds at the revision named.</summary>
    public Task<FindingReview?> ReviewOfAsync(
        long itemId, int revision, string reviewedResult, string overrideReason, CancellationToken cancellationToken)
    {
        var history = Findings.Single(found => found.Id == itemId).History;
        if (revision < 1 || revision > history.Count
            || history[revision - 1].ReviewedResult != reviewedResult || history[revision - 1].OverrideReason != overrideReason)
        {
            return Task.FromResult<FindingReview?>(null);
        }

        var result = revision;
        while (result > 1 && history[result - 2].ReviewedResult == reviewedResult)
        {
            result--;
        }

        var reason = revision;
        while (reason > 1 && history[reason - 2].OverrideReason == overrideReason)
        {
            reason--;
        }

        var gave = history[result - 1];
        return Task.FromResult<FindingReview?>(new FindingReview(gave.By, "aad", gave.On, result, history[reason - 1].By));
    }

    /// <summary>A reviewer gives a finding another result on its work item: one more revision of it.</summary>
    public FakeFinding Review(long itemId, string result, string reason, RequestedByDoc? by, DateTimeOffset? on = null) =>
        Findings.Single(found => found.Id == itemId).Save(by, on ?? Now, reviewed: result, reason: reason);

    /// <summary>The state the hub finds the card in when it comes to move it, when a test says a
    /// person moved it while it was assessed. Null: the card is in Drafting, and it is moved.</summary>
    public string? FoundIn { get; set; }

    /// <summary>The revisions the hub named when it came to move the card, in order.</summary>
    public List<int> MovesAskedFor { get; } = [];

    /// <summary>The same order as the live gate: a card that was sent again is not moved,
    /// whatever state it is in, then a card in another state than Drafting is not moved.</summary>
    public Task<Handover> MoveToAwaitingApprovalAsync(long workItemId, int startedAtRevision, CancellationToken cancellationToken)
    {
        MovesAskedFor.Add(startedAtRevision);
        if (SentAgainAfter(startedAtRevision) is { } sentAgainAt)
        {
            return Task.FromResult(new Handover(SentAgainAt: sentAgainAt));
        }

        if (FoundIn is not null)
        {
            return Task.FromResult(new Handover(FoundIn: FoundIn));
        }

        Moves++;
        OnMove?.Invoke();
        return Task.FromResult(new Handover());
    }

    /// <summary>The revisions the hub asked the history of the card about, in order.</summary>
    public List<int> HistoryAsked { get; } = [];

    public Task<int?> SentAgainAfterAsync(long workItemId, int revision, CancellationToken cancellationToken)
    {
        HistoryAsked.Add(revision);
        return Task.FromResult(SentAgainAfter(revision));
    }

    /// <summary>The same rule as the live gate, on the revisions a test wrote: the newest
    /// revision after the one named at which the card came into Drafting from another state.
    /// A revision nobody wrote holds the state of the nearest earlier one, and before the first
    /// one a test wrote the card has no state.</summary>
    private int? SentAgainAfter(int revision)
    {
        if (revision <= 0)
        {
            return null;
        }

        int? found = null;
        var before = "";
        foreach (var (number, held) in Revisions)
        {
            if (number > revision && held.State == AzureDevOpsWorkItemGate.Drafting && before != AzureDevOpsWorkItemGate.Drafting)
            {
                found = number;
            }

            before = held.State;
        }

        return found;
    }

    /// <summary>A write of the hub that leaves the state alone is still one more revision.</summary>
    private void Wrote()
    {
        if (Revisions.Count > 0)
        {
            Save(State, Hub, kind: "");
        }
    }
}

/// <summary>A board with several cards: each call goes to the card it names, and the list of the
/// systems is the cards in the order of their ids.</summary>
public sealed class FakeBoard(params FakeWorkItemGate[] cards) : IWorkItemGate
{
    public IReadOnlyDictionary<long, FakeWorkItemGate> Cards { get; } = cards.ToDictionary(card => card.Id);

    /// <summary>Ids the list names that are not cards of this board, for a test of a list that is wrong.</summary>
    public List<long> Listed { get; } = [.. cards.Select(card => card.Id).Order()];

    public int Lists { get; private set; }

    public Task<IReadOnlyList<long>> ListSystemsAsync(CancellationToken cancellationToken)
    {
        Lists++;
        return Task.FromResult<IReadOnlyList<long>>([.. Listed]);
    }

    public Task<Registration> GetRegistrationAsync(long workItemId, int revision, CancellationToken cancellationToken) =>
        Cards[workItemId].GetRegistrationAsync(workItemId, revision, cancellationToken);

    /// <summary>A work item the board does not have is answered the way the live gate answers it.</summary>
    public Task<CardRevision> GetCardAsync(long workItemId, int revision, CancellationToken cancellationToken) =>
        Cards.TryGetValue(workItemId, out var card)
            ? card.GetCardAsync(workItemId, revision, cancellationToken)
            : throw new WorkItemNotFoundException(workItemId, revision);

    public Task<string> AttachFileAsync(long workItemId, string name, byte[] content, string comment, CancellationToken cancellationToken) =>
        Cards[workItemId].AttachFileAsync(workItemId, name, content, comment, cancellationToken);

    public Task<IReadOnlyList<CardAttachment>> AttachmentsOfAsync(long workItemId, int revision, CancellationToken cancellationToken) =>
        Cards[workItemId].AttachmentsOfAsync(workItemId, revision, cancellationToken);

    public Task<byte[]?> DownloadAttachmentAsync(string attachmentId, long maxBytes, CancellationToken cancellationToken) =>
        Cards.Values.First(card => card.Files.ContainsKey(attachmentId)).DownloadAttachmentAsync(attachmentId, maxBytes, cancellationToken);

    public Task AddCommentAsync(long workItemId, string html, CancellationToken cancellationToken) =>
        Cards[workItemId].AddCommentAsync(workItemId, html, cancellationToken);

    public Task<Handover> MoveToAwaitingApprovalAsync(long workItemId, int startedAtRevision, CancellationToken cancellationToken) =>
        Cards[workItemId].MoveToAwaitingApprovalAsync(workItemId, startedAtRevision, cancellationToken);

    public Task<int?> SentAgainAfterAsync(long workItemId, int revision, CancellationToken cancellationToken) =>
        Cards[workItemId].SentAgainAfterAsync(workItemId, revision, cancellationToken);

    public Task<bool> TakeBackAsync(long workItemId, int movedAtRevision, string from, string to, string html, CancellationToken cancellationToken) =>
        Cards[workItemId].TakeBackAsync(workItemId, movedAtRevision, from, to, html, cancellationToken);

    public Task RecordApprovalAsync(long workItemId, ApprovalFields fields, string html, CancellationToken cancellationToken) =>
        Cards[workItemId].RecordApprovalAsync(workItemId, fields, html, cancellationToken);

    public Task<bool> HasFindingTypeAsync(CancellationToken cancellationToken) =>
        Cards.Values.First().HasFindingTypeAsync(cancellationToken);

    public Task<IReadOnlyList<FindingItem>> FindingItemsOfAsync(long cardId, CancellationToken cancellationToken) =>
        Cards[cardId].FindingItemsOfAsync(cardId, cancellationToken);

    public Task<CardPlacement> CardPlacementAsync(long cardId, CancellationToken cancellationToken) =>
        Cards[cardId].CardPlacementAsync(cardId, cancellationToken);

    public Task<long> CreateFindingItemAsync(long cardId, FindingItemDraft draft, CancellationToken cancellationToken) =>
        Cards[cardId].CreateFindingItemAsync(cardId, draft, cancellationToken);

    public Task CloseFindingItemAsync(long itemId, string html, CancellationToken cancellationToken) =>
        Cards.Values.Single(card => card.Findings.Any(finding => finding.Id == itemId)).CloseFindingItemAsync(itemId, html, cancellationToken);

    public Task<FindingItem?> FindingItemAsOfAsync(long itemId, int revision, DateTimeOffset asOf, CancellationToken cancellationToken) =>
        Cards.Values.Single(card => card.Findings.Any(finding => finding.Id == itemId)).FindingItemAsOfAsync(itemId, revision, asOf, cancellationToken);

    public Task<FindingReview?> ReviewOfAsync(
        long itemId, int revision, string reviewedResult, string overrideReason, CancellationToken cancellationToken) =>
        Cards.Values.Single(card => card.Findings.Any(finding => finding.Id == itemId))
            .ReviewOfAsync(itemId, revision, reviewedResult, overrideReason, cancellationToken);
}

/// <summary>The standards database in memory: each snapshot is a list of chunks, and a read
/// answers the chunks of the instruments asked for. A snapshot it does not hold throws, as the
/// live store does. It counts its reads.</summary>
public sealed class FakeSnapshots : IAssessmentStore
{
    public Dictionary<string, IReadOnlyList<RequirementChunk>> Snapshots { get; } = new(StringComparer.Ordinal);

    public List<(string Snapshot, string Instruments)> Reads { get; } = [];

    public Task<IReadOnlyList<RequirementChunk>> PublishedChunksAsync(
        string snapshotId, IReadOnlyList<string> frameworks, CancellationToken cancellationToken)
    {
        Reads.Add((snapshotId, string.Join("; ", frameworks)));
        if (!Snapshots.TryGetValue(snapshotId, out var chunks))
        {
            throw new SnapshotNotFoundException(snapshotId);
        }

        return Task.FromResult<IReadOnlyList<RequirementChunk>>([.. chunks.Where(chunk => frameworks.Contains(chunk.Document))]);
    }

    public List<string> InstrumentReads { get; } = [];

    /// <summary>As the query of the live store: every document with a chunk in the snapshot.</summary>
    public Task<IReadOnlyList<string>> InstrumentsAsync(string snapshotId, CancellationToken cancellationToken)
    {
        InstrumentReads.Add(snapshotId);
        if (!Snapshots.TryGetValue(snapshotId, out var chunks))
        {
            throw new SnapshotNotFoundException(snapshotId);
        }

        return Task.FromResult<IReadOnlyList<string>>([.. chunks.Select(chunk => chunk.Document).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)]);
    }
}

/// <summary>A scripted judge: one answer function per call, keyed by what the user message
/// contains, with every call counted per requirement.</summary>
public sealed class FakeJudge(Func<string, JudgeAnswer> answers) : IJudge
{
    public ConcurrentBag<string> UserMessages { get; } = new();
    public ConcurrentBag<string> DeveloperMessages { get; } = new();

    /// <summary>The user messages of the scope decisions, kept apart from the judged requirements.</summary>
    public ConcurrentBag<string> ScopeMessages { get; } = new();

    /// <summary>The answer contract each scope question was asked with.</summary>
    public ConcurrentBag<string> ScopeSchemas { get; } = new();

    /// <summary>Every answer contract the fake was asked with, findings and scope questions.</summary>
    public ConcurrentBag<AnswerSchema> Contracts { get; } = new();

    public ConcurrentBag<string> ScopeDeveloperMessages { get; } = new();

    public int Calls => UserMessages.Count;

    public int ScopeCalls => ScopeMessages.Count;

    public int CallsFor(string part) => UserMessages.Count(message => message.Contains(part));

    public Task<JudgeAnswer> AskAsync(
        AnswerSchema schema, string developerMessage, string userMessage, CancellationToken cancellationToken)
    {
        Contracts.Add(schema);
        if (schema.ForScope)
        {
            ScopeSchemas.Add(schema.Name);
            ScopeDeveloperMessages.Add(developerMessage);
            ScopeMessages.Add(userMessage);
            ScopeAsked.Add((developerMessage, userMessage));
            if (schema.Name == ScopeClauseSchema.Name && ClauseAnswers is not null)
            {
                return Task.FromResult(ClauseAnswers(developerMessage, userMessage));
            }

            return Task.FromResult((ScopeAnswers ?? throw new InvalidOperationException("This fake was not told how to answer a scope decision."))(userMessage));
        }

        UserMessages.Add(userMessage);
        DeveloperMessages.Add(developerMessage);
        return Task.FromResult(answers(userMessage));
    }

    /// <summary>How the fake answers a scope decision, by what the user message contains.</summary>
    public Func<string, JudgeAnswer>? ScopeAnswers { get; init; }

    /// <summary>How the fake answers about one scope clause asked alone, by the developer
    /// message, which says whether it is a condition or an exclusion, and the user message.</summary>
    public Func<string, string, JudgeAnswer>? ClauseAnswers { get; init; }

    /// <summary>Every scope question as it was asked: the developer message and the user message.</summary>
    public ConcurrentBag<(string Developer, string User)> ScopeAsked { get; } = new();

    /// <summary>An answer about one scope clause asked alone.</summary>
    public static JudgeAnswer Clause(string answer, string evidence = "", string confidence = "medium", string explanation = "Read from the registration.") =>
        new(System.Text.Json.JsonSerializer.Serialize(new
        {
            evidence,
            explanation,
            answer,
            confidence,
        }), null, 300, 60);

    public static JudgeAnswer Scope(string applies, int decidedBy, string evidence, string confidence, string explanation) =>
        new(System.Text.Json.JsonSerializer.Serialize(new
        {
            applies,
            decidedBy,
            evidence,
            confidence,
            explanation,
        }), null, 300, 60);

    /// <summary>An answer to the two scope questions: covered, and inside an exclusion.</summary>
    public static JudgeAnswer Parts(
        string covered, int coveredBy, string excluded, int excludedBy, string evidence, string confidence, string explanation) =>
        new(System.Text.Json.JsonSerializer.Serialize(new
        {
            covered,
            coveredBy,
            excluded,
            excludedBy,
            evidence,
            confidence,
            explanation,
        }), null, 320, 70);

    public static JudgeAnswer Answer(string result, string evidence, string confidence, string explanation) =>
        new(System.Text.Json.JsonSerializer.Serialize(new
        {
            result,
            evidence,
            confidence,
            explanation,
        }), null, 100, 40);
}

public sealed class FakeAssessmentStore(IReadOnlyList<RequirementChunk> chunks) : IAssessmentStore
{
    public ConcurrentBag<string> SnapshotsAsked { get; } = new();

    /// <summary>A snapshot id the store does not hold: asking for it throws, as the live store does.</summary>
    public string? MissingSnapshot { get; init; }

    public Task<IReadOnlyList<RequirementChunk>> PublishedChunksAsync(
        string snapshotId, IReadOnlyList<string> frameworks, CancellationToken cancellationToken)
    {
        SnapshotsAsked.Add(snapshotId);
        if (snapshotId == MissingSnapshot)
        {
            throw new SnapshotNotFoundException(snapshotId);
        }

        return Task.FromResult<IReadOnlyList<RequirementChunk>>([.. chunks.Where(chunk => frameworks.Contains(chunk.Document))]);
    }

    /// <summary>As the query of the live store: every document with a chunk in the snapshot.</summary>
    public Task<IReadOnlyList<string>> InstrumentsAsync(string snapshotId, CancellationToken cancellationToken)
    {
        if (snapshotId == MissingSnapshot)
        {
            throw new SnapshotNotFoundException(snapshotId);
        }

        return Task.FromResult<IReadOnlyList<string>>([.. chunks.Select(chunk => chunk.Document).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)]);
    }
}

public sealed class FakeEvidenceStore : IEvidenceStore
{
    public Dictionary<string, string> Saved { get; } = [];

    /// <summary>What the store puts before the name when it says where a file is. The live
    /// store answers with the blob URI, which is not the name it was given.</summary>
    public string At { get; init; } = "";

    public Task<string> SaveAsync(string blobName, string json, CancellationToken cancellationToken)
    {
        Saved[blobName] = json;
        return Task.FromResult(At + blobName);
    }

    /// <summary>The files that were saved as bytes, by name, and how many times each was asked for.</summary>
    public Dictionary<string, byte[]> Bytes { get; } = [];

    public List<string> BytesSaves { get; } = [];

    public Task<string> SaveBytesAsync(string blobName, byte[] content, CancellationToken cancellationToken)
    {
        BytesSaves.Add(blobName);
        if (Bytes.TryGetValue(blobName, out var stored) && !stored.AsSpan().SequenceEqual(content))
        {
            throw new InvalidOperationException($"Evidence {blobName} already exists with different content.");
        }

        Bytes[blobName] = content;
        return Task.FromResult(At + blobName);
    }

    /// <summary>The names that were read back, in order.</summary>
    public List<string> BytesReads { get; } = [];

    public Task<byte[]> ReadBytesAsync(string blobName, CancellationToken cancellationToken)
    {
        BytesReads.Add(blobName);
        return Bytes.TryGetValue(blobName, out var stored)
            ? Task.FromResult(stored)
            : throw new InvalidOperationException($"The evidence store holds no file named {blobName}.");
    }
}

/// <summary>A spoke that records the runs handed to it and applies a scripted effect.</summary>
public sealed class FakeAssessmentSpoke : IAssessmentSpoke
{
    public List<RunRecord> Runs { get; } = [];
    public Func<RunRecord, Task>? Effect { get; set; }

    public async Task<HubResult> AssessAsync(RunRecord run, CancellationToken cancellationToken)
    {
        Runs.Add(run);
        if (Effect is not null)
        {
            await Effect(run);
        }

        return new HubResult(HubOutcome.Assessed, $"Run {run.id} assessed.", run.id);
    }
}

/// <summary>The timeline in memory, the same create if not exists contract the Cosmos store keeps.</summary>
public sealed class FakeTraceabilityStore : ITraceabilityStore
{
    public ConcurrentDictionary<string, TimelineDoc> Docs { get; } = new();

    public Task<CreateOutcome> TryCreateAsync(TimelineDoc doc, CancellationToken cancellationToken) =>
        Task.FromResult(Docs.TryAdd(doc.id, doc) ? CreateOutcome.Created : CreateOutcome.AlreadyExists);

    /// <summary>The hub's own action entries, in the order they were written is not kept, so by type.</summary>
    public IReadOnlyList<TimelineDoc> Actions(string type) =>
        Docs.Values.Where(d => d.kind == TimelineDoc.KindAction && d.type == type).ToArray();
}

/// <summary>A scripted Prompt Shields: clean by default, or flags the named fields, or fails.
/// Records what it was asked to scan.</summary>
public sealed class FakePromptShield(params string[] flagFields) : IPromptShield
{
    public List<IReadOnlyList<UntrustedText>> Scans { get; } = [];

    public Exception? Failure { get; init; }

    public Task<ShieldVerdict> CheckAsync(IReadOnlyList<UntrustedText> texts, CancellationToken cancellationToken)
    {
        Scans.Add(texts);
        if (Failure is not null)
        {
            throw Failure;
        }

        var flagged = texts.Select(text => text.Field).Where(field => Array.IndexOf(flagFields, field) >= 0).ToArray();
        return Task.FromResult(new ShieldVerdict(flagged, texts.Count, 1, PromptShieldGuard.Sha256(texts)));
    }
}

/// <summary>Stands in for the container of deliveries as the results door and the hub use it:
/// the door puts one document for one delivery, and the hub reads it by its id. A test takes
/// a document away to stand for the time to live of the container.</summary>
public sealed class FakeResultsInbox : Gatehouse.Intake.IResultsInbox, IStagedResultsReader
{
    public Dictionary<string, StagedResults> Kept { get; } = [];

    /// <summary>The ids the hub asked for, in order.</summary>
    public List<string> Asked { get; } = [];

    public Task PutAsync(StagedResults file, CancellationToken cancellationToken)
    {
        Kept[file.id] = file;
        return Task.CompletedTask;
    }

    public Task<StagedResults?> FindAsync(string id, CancellationToken cancellationToken)
    {
        Asked.Add(id);
        return Task.FromResult(Kept.GetValueOrDefault(id));
    }
}

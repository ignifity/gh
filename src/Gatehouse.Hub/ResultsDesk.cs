using System.Text;
using Gatehouse.Core;

namespace Gatehouse.Hub;

/// <summary>
/// The results a system sends through the results door (essential outcomes 2A and 6C; 12 Nov
/// 2026; docs/evidence-and-measures-design.md, section 4.10). A pipeline that measures a system
/// sends a results file to a door of the Intake. The door keeps the file in its own store and
/// publishes an event about the work item of the system that names it: content never rides in
/// an event. This desk fetches the file, and attaches it to the card of the system, where the
/// next assessment finds it like a file a person attached: it is collected, kept under its
/// hash, and held against the measures of the organization.
///
/// The hub attaches, because only the hub writes on the board. It never trusts the door: it
/// holds what it fetched against what the event names, the content against the hash, reads it
/// as a results file again, and works out the name itself. The same content has the same name,
/// so it is attached once, whatever came twice. A card holds at most
/// <see cref="DoorFilesAtMost"/> files from the door.
///
/// A delivery is named by the system, the file and the label its sender gave it. The same
/// delivery twice is one record: the second arrival adds nothing. The same file under a new
/// label is a new delivery. Its record says that the file was on the card already. Or, when an
/// earlier delivery was refused for how the board stood then, it is held against the board as
/// it stands now.
///
/// What the card then says is true and plain: the hub's own identity attached the file, and
/// the comment beside it says that it came through the door, what the sender calls itself and
/// the label of the delivery. The sender held the key of the door. It is a system, not a
/// signed in person, and no record says otherwise.
///
/// A file on a card is part of what an approval is bound to. So results that arrive after an
/// approval void it at the next check of the register, as a file a person adds does: new
/// numbers mean a new assessment. The desk moves no card and starts no assessment.
///
/// The record of a delivery lives under work item id 0 and holds no number of the file. The
/// request waits in the queue session of the work item, behind an assessment that is at work.
/// </summary>
public sealed class ResultsDesk(IRunStore runs, IWorkItemGate gate, HubOptions options, HubAudit audit, IStagedResultsReader? inbox)
{
    public const string NoInbox = "This hub was started without the store the door keeps its files in. Nothing was attached.";

    public static readonly string NotHeld =
        $"Gatehouse does not hold the file of this delivery. A file waits {StagedResults.DaysKept} days for the hub, and then it is gone. " +
        "Send it again, under a new label. Nothing was attached.";

    public const string NotTheFile =
        "The file Gatehouse holds for this delivery is not the one the event names: another system, label, name, hash or size. Nothing was attached.";

    /// <summary>What the record of a delivery holds where a run holds its prompt version.</summary>
    public const string Kind = "results";

    /// <summary>The work item id the record of a delivery is kept under.</summary>
    public const long Register = 0;

    /// <summary>The most files from the door one card holds. A sender that keeps sending is
    /// told to take old ones away, so a card never fills up with them.</summary>
    public const int DoorFilesAtMost = 20;

    /// <summary>How many signs of what the sender calls itself the comment on the card shows.
    /// The record of the delivery and the timeline keep all of it.</summary>
    public const int SenderSignsInComment = 80;

    /// <summary>The longest comment this desk writes beside a file. Whether Azure DevOps limits
    /// the comment of an attachment is not in its reference (to check on the first live
    /// delivery), so the comment is kept short whatever the sender wrote.</summary>
    public const int CommentSignsAtMost = 255;

    /// <summary>What the card says beside the file: that it came through the door, what the
    /// sender calls itself, and the label of the delivery.</summary>
    public static string Comment(string? sender, string label)
    {
        var shown = string.IsNullOrWhiteSpace(sender) ? "not said" : sender.Trim();
        if (shown.Length > SenderSignsInComment)
        {
            shown = shown[..SenderSignsInComment];
        }

        return $"From the results door of Gatehouse, not from a signed in person. Sender: {shown}. Delivery: {label}.";
    }

    public async Task<HubResult> HandleAsync(GatehouseEvent asked, CancellationToken cancellationToken)
    {
        var sent = asked.Results!;
        var system = asked.WorkItemId;
        if (system <= Register)
        {
            return new HubResult(HubOutcome.Refused, "Results are for one system: a work item id above 0.");
        }

        var runId = RunIdentity.ComputeResultsRunId(system, sent.Sha256, sent.Label);
        var now = DateTimeOffset.UtcNow;
        var record = new RunRecord(
            runId, Register, 0, 0, Kind, RunState.Preparing.ToString(), asked.Id,
            asked.RequestedById is null && asked.RequestedByName is null ? null : new RequestedByDoc(asked.RequestedById, asked.RequestedByName),
            now, now,
            hubCommit: options.Commit,
            provided: new ProvidedResultsDoc(system, sent.Label, sent.Name, sent.Sha256, sent.Bytes, null, false, null));
        await runs.TryCreateAsync(record, cancellationToken);

        var current = await runs.GetAsync(runId, Register, cancellationToken) ?? record;
        if (current.provided is null)
        {
            return new HubResult(HubOutcome.Refused, $"Record {runId} exists and is not the record of a delivery of results.");
        }

        if (current.state == RunState.Checked.ToString() || current.state == RunState.Failed.ToString())
        {
            await audit.ResultsReplayIgnoredAsync(current, asked.Id, cancellationToken);
            return new HubResult(HubOutcome.Acknowledged, $"The delivery {runId} is {current.state}; the replayed event adds nothing.", runId);
        }

        if (current.state == RunState.Preparing.ToString())
        {
            await runs.TryMoveAsync(runId, Register, RunState.Drafting, cancellationToken);
        }

        // The event names the file. The file itself waits in the store of the door.
        if (inbox is null)
        {
            return await RefuseAsync(current, NoInbox, cancellationToken);
        }

        var staged = await inbox.FindAsync(StagedResults.IdOf(runId), cancellationToken);
        if (staged is not { kind: StagedResults.Results, content: not null })
        {
            return await RefuseAsync(current, NotHeld, cancellationToken);
        }

        // The door checked all of this. The hub checks it again: an event and a document of
        // another store are input from outside.
        var bytes = Encoding.UTF8.GetBytes(staged.content);
        if (staged.workItemId != system || staged.label != sent.Label || staged.name != sent.Name || staged.sha256 != sent.Sha256
            || bytes.LongLength != sent.Bytes)
        {
            return await RefuseAsync(current, NotTheFile, cancellationToken);
        }

        var hash = ResultsFile.Sha256Of(staged.content);
        if (hash != sent.Sha256)
        {
            return await RefuseAsync(current, $"The content does not have the hash the event gives: it has {hash}. Nothing was attached.", cancellationToken);
        }

        var (file, problem) = ResultsFile.Parse(bytes);
        if (file is null)
        {
            return await RefuseAsync(current, $"The content is not a results file: {problem} Nothing was attached.", cancellationToken);
        }

        var name = ResultsFile.DoorName(file.MeasuredOn, hash);
        if (name != sent.Name)
        {
            return await RefuseAsync(current, $"The event names the file {sent.Name}, and this content is {name}. Nothing was attached.", cancellationToken);
        }

        CardRevision card;
        try
        {
            card = await gate.GetCardAsync(system, 0, cancellationToken);
        }
        catch (WorkItemNotFoundException)
        {
            return await RefuseAsync(current, $"The board has no work item {system} that Gatehouse can read. Nothing was attached.", cancellationToken);
        }

        if (card.Registration.WorkItemType != AzureDevOpsWorkItemGate.AiSystemType)
        {
            return await RefuseAsync(
                current,
                $"Work item {system} is not the card of a system: its type is {(card.Registration.WorkItemType.Length == 0 ? "not said" : card.Registration.WorkItemType)}. Nothing was attached.",
                cancellationToken);
        }

        // The files of the card as it stands. The same content has the same name, so a file of
        // this name is this file: an earlier delivery brought it, or this one was cut after it attached.
        var onCard = await gate.AttachmentsOfAsync(system, 0, cancellationToken);
        string? attachmentId = null;
        var already = onCard.Any(attached => attached.Name == name);
        if (!already)
        {
            var fromTheDoor = onCard.Count(attached => ResultsFile.IsDoorName(attached.Name));
            if (fromTheDoor >= DoorFilesAtMost)
            {
                return await RefuseAsync(
                    current,
                    $"The card of work item {system} holds {fromTheDoor} results files from the door, and {DoorFilesAtMost} is the most. " +
                    "A person takes old ones away first. Nothing was attached.",
                    cancellationToken);
            }

            // A write that fails throws: the message is retried, and the next delivery finds the
            // file on the card if this one got that far.
            attachmentId = await gate.AttachFileAsync(system, name, bytes, Comment(asked.RequestedByName, sent.Label), cancellationToken);
        }

        await runs.TryUpdateAsync(
            runId, Register,
            saved => saved.provided is { } doc ? saved with { provided = doc with { attachmentId = attachmentId, onCardAlready = already } } : null,
            cancellationToken);
        var done = await runs.GetAsync(runId, Register, cancellationToken) ?? current;
        await audit.ResultsAttachedAsync(done, cancellationToken);
        await runs.TryMoveAsync(runId, Register, RunState.Checked, cancellationToken);
        return new HubResult(
            HubOutcome.Attached,
            already
                ? $"Delivery {runId}: the file {name} was on the card of work item {system} already. Nothing was attached twice."
                : $"Delivery {runId}: the file {name} is attached to the card of work item {system}. The next assessment of the card holds it.",
            runId);
    }

    /// <summary>The record says why first, then the timeline of the system, then the record
    /// ends as Failed: a refusal the timeline cannot keep is retried, and the record still says
    /// why.</summary>
    private async Task<HubResult> RefuseAsync(RunRecord current, string why, CancellationToken cancellationToken)
    {
        await runs.TryUpdateAsync(
            current.id, Register,
            saved => saved.provided is { refused: null } doc ? saved with { provided = doc with { refused = why } } : null,
            cancellationToken);
        var refused = await runs.GetAsync(current.id, Register, cancellationToken)
            ?? current with { provided = current.provided! with { refused = why } };
        await audit.ResultsRefusedAsync(refused, cancellationToken);
        await runs.TryMoveAsync(current.id, Register, RunState.Failed, cancellationToken);
        return new HubResult(HubOutcome.Blocked, $"Delivery {current.id} of results for work item {current.provided!.workItemId} was refused: {why}", current.id);
    }
}

using Gatehouse.Core;

namespace Gatehouse.Hub;

/// <summary>Who asked, as {id, name} from the event. Never the service itself.</summary>
public sealed record RequestedByDoc(string? id, string? name);

/// <summary>
/// One finding, one requirement, one row in the run record's findings array. The result,
/// evidence, confidence and explanation come from the model (confidence after the code
/// enforcement, with adjustedBecause saying when a claim was downgraded and why); the
/// identity fields come from code: the finding id is the hash of run id and requirement
/// id (spoke-design decision 9), the citation is the chunk's source url (decision 3).
/// </summary>
public sealed record FindingDoc(
    string findingId,
    string requirementId,
    string instrument,
    string title,
    string citation,
    string result,
    string evidence,
    string confidence,
    string explanation,
    string? adjustedBecause,
    // Where the quotes of the finding come from, worked out by the hub: the registration, or a
    // text file of the card with the start of its hash (assessment-v15 on). Null on a finding
    // that was judged without a file, and on every finding from before.
    IReadOnlyList<string>? quotedFrom = null,
    // The quoted passages of the evidence that are the words of no source (finding F32): not of
    // the registration, not of a file that was read, not of the requirement. Worked out by the
    // hub, at every confidence. Empty when every quote is word for word. Null on a scope
    // finding, whose evidence is the scope decision's, and on every finding from before
    // 14 November 2026.
    IReadOnlyList<string>? notWordForWord = null);

/// <summary>
/// Model usage over one run: every judge call that answered, the invalid output retry included,
/// and how many times a call waited out a rate limit. Added to the run record with each finding
/// as it is saved (a call whose answer was never saved is not counted), so a
/// run that spans several deliveries (a crash, a 429 past the retry bound) still reports its
/// true totals; before 6 Nov 2026 it was written once at the end and a resumed run only counted
/// its last pass (card 4 showed 5 calls for 136 findings).
/// </summary>
public sealed record UsageDoc(int calls, int inputTokens, int outputTokens, int rateLimitWaits = 0, int reasoningTokens = 0)
{
    public static readonly UsageDoc None = new(0, 0, 0, 0);

    public static UsageDoc Plus(UsageDoc? total, UsageDoc more) => new(
        (total?.calls ?? 0) + more.calls,
        (total?.inputTokens ?? 0) + more.inputTokens,
        (total?.outputTokens ?? 0) + more.outputTokens,
        (total?.rateLimitWaits ?? 0) + more.rateLimitWaits,
        (total?.reasoningTokens ?? 0) + more.reasoningTokens);

    /// <summary>The usage of one model call.</summary>
    public static UsageDoc Of(JudgeAnswer answer) =>
        new(1, answer.InputTokens, answer.OutputTokens, answer.RateLimitWaits, answer.ReasoningTokens);
}

/// <summary>
/// One run, one document, in the Cosmos "runs" container, partition key /workItemId.
/// Property names are lowercase on purpose: the Cosmos serializer writes them as spelled,
/// and "id" is the document id Cosmos requires. The id is the run id, a hash of work item,
/// revision, phase and prompt version, so the same event twice lands on the same document
/// and the second create is a conflict, not a twin. The assessment fields (model, snapshot,
/// findings, usage, evidence) default to null so records written by earlier builds still
/// read. binding and decision are the approval path (10 Nov 2026).
/// evidenceBlob is the blob URI in the evidence account from 6 Nov 2026; records written
/// before that hold only the name, in gatehousest's evidence container.
/// </summary>
public sealed record RunRecord(
    string id,
    long workItemId,
    int revision,
    int phase,
    string promptVersion,
    string state,
    string eventId,
    RequestedByDoc? requestedBy,
    DateTimeOffset createdAt,
    DateTimeOffset updatedAt,
    string? model = null,
    string? snapshotId = null,
    IReadOnlyList<FindingDoc>? findings = null,
    UsageDoc? usage = null,
    string? evidenceBlob = null,
    EvaluationDoc? evaluation = null,
    IReadOnlyList<ScopeDoc>? scope = null,
    ApprovalBindingDoc? binding = null,
    DecisionDoc? decision = null,
    ReassessmentDoc? reassessment = null,
    FindingItemsDoc? findingItems = null,
    IReadOnlyList<ArtefactDoc>? artefacts = null,
    MeasuresDoc? measures = null,
    // The commit of the repository the hub was built from when it started this run (11 Nov
    // 2026; HubOptions.Commit). Null on a run from before, and outside an image.
    string? hubCommit = null,
    // Only on the record of a deletion of the run records of one system (11 Nov 2026).
    DeletionDoc? deletion = null,
    // The attestations among the files of the card, each with whether it counts (12 Nov 2026).
    // Null on a run from before, and on an evaluation run.
    IReadOnlyList<AttestationDoc>? attestations = null,
    // Only on the record of a delivery of results through the results door (12 Nov 2026).
    ProvidedResultsDoc? provided = null,
    // Why a run of a card stopped short of a reviewer's decision, in one sentence (12 Nov 2026;
    // finding F21): it waits for a person who must change the card, or it ended and nobody has
    // it in front of them. Written in the same write as the state (RunStops). Null on a run
    // that went its whole way and on a run from before. An evaluation run, a check of the
    // register and a deletion say why they stopped in their own part. From 18 Nov 2026 it is
    // also on a run of a card that did not end, in the state Failed: its work message failed
    // on its last delivery (FailureDesk). It then names the kind of the error, never its text.
    string? stopped = null);

/// <summary>
/// Only on the record of a delivery of results (essential outcomes 2A and 6C; 12 Nov 2026;
/// docs/evidence-and-measures-design.md, section 4.10): one results file a system sent through
/// the results door, and what the hub did with it. The record lives under work item id 0, like
/// the record of a check of the register. workItemId is the system. label is what the sender
/// calls the delivery. name is the name of the file on the card, sha256 the hash of its content
/// and bytes its size. attachmentId is the id of the attachment the hub made, null when it made
/// none. onCardAlready is true when a file of that name was on the card before: the same
/// content is attached once. refused says why nothing was attached, and is null otherwise. It
/// holds no number of the file.
/// </summary>
public sealed record ProvidedResultsDoc(
    long workItemId, string label, string name, string sha256, long bytes,
    string? attachmentId, bool onCardAlready, string? refused);

/// <summary>
/// One attestation among the files of the card, as the assessment found it (essential outcome
/// 4D; 12 Nov 2026; docs/evidence-and-measures-design.md, section 4.9): the word of a person
/// about one requirement. attachmentId, name and sha256 are the file, as on the list of the
/// files. requirement, statement and validUntil are what the file says: the id of the
/// requirement with its version, what is attested, and the last day it holds; they are null
/// for a file that could not be read. by, byKind, at and atRevision are who attests, what kind
/// of identity that is, when, and at which revision of the card: the person who attached the
/// file, from the history of the card, and never a name the file gives. findingId is the
/// finding of this run for that requirement, null when the run judged no requirement with
/// that id. notCounted is null for an attestation that counts. Otherwise it says why: the hub
/// holds no copy, the file is not the shape of an attestation, the card names nobody for it
/// or names the hub's own identity, the file names another system, the requirement was not
/// judged or is worded otherwise now, it holds for longer than an attestation may, it ended
/// before the day of the assessment, or the registration was changed after the file was
/// attached. An attestation changes no result: a reviewer who
/// accepts one gives the finding another result with a reason.
/// </summary>
public sealed record AttestationDoc(
    string attachmentId,
    string name,
    string? sha256,
    string? requirement,
    string? statement,
    string? validUntil,
    RequestedByDoc? by,
    string? byKind,
    DateTimeOffset? at,
    int? atRevision,
    string? findingId,
    string? notCounted);

/// <summary>
/// Only on the record of a deletion (essential outcome 3A; 11 Nov 2026;
/// docs/data-control-design.md, section 7): the run records of one system, named, and deleted
/// when the request asked for that. The record is not one of the records of that system, so it
/// lives under work item id 0 and stays. workItemId is the system. mode is preview (nothing is
/// deleted) or delete. fingerprint names the records as this request read them: their ids,
/// their states and the moment each was last written; it is null until the list is read.
/// expected is the fingerprint a delete was asked with, from the preview a person read: a
/// delete is made only when the two are the same. records has one entry for each record, in
/// the order they were made. kept names what the hub holds on the system and does not delete:
/// the evidence files, which are written once, each by where it is. stopped says why nothing
/// was deleted, or why the deletion ended before its list did.
///
/// It holds no content of the system: no title, no finding, no name of a file, nobody who took
/// part in an assessment.
/// </summary>
public sealed record DeletionDoc(
    long workItemId, string mode, string label, string? fingerprint, string? expected,
    IReadOnlyList<DeletedRecordDoc> records, IReadOnlyList<string> kept, string? stopped = null);

/// <summary>
/// One run record of the system as the request read it: its id, its state, when it was made
/// and when it was last written. evaluation is the label of an evaluation run and null for an
/// assessment of the card. decision is approved or rejected when a person decided on the run.
/// deleted turns true when the record is gone, so a second delivery resumes where the first
/// stopped.
/// </summary>
public sealed record DeletedRecordDoc(
    string id, string state, DateTimeOffset createdAt, DateTimeOffset updatedAt,
    string? evaluation = null, string? decision = null, bool deleted = false);

/// <summary>
/// The measures of the organization as one assessment held them against the results on the card
/// (essential outcome 6; 11 Nov 2026; docs/evidence-and-measures-design.md). catalogId is the
/// fingerprint of the measures the hub held when it evaluated: a changed threshold is another
/// catalog. outcomes has one entry for each measure of the catalog, also for a measure that is
/// not for this system, so the record shows that it was looked at. files has one entry for each
/// results file among the files of the card (a name that ends with ".measures.json"), read or
/// not. unreadable names the files of measures/ that are not a measure, when there are any.
/// The evaluation is arithmetic in the hub: no model takes part. Null on a run from before, and
/// on an evaluation run, which collects no file.
/// </summary>
public sealed record MeasuresDoc(
    string catalogId,
    IReadOnlyList<MeasureOutcomeDoc> outcomes,
    IReadOnlyList<ResultsFileDoc> files,
    IReadOnlyList<string>? unreadable);

/// <summary>
/// What the evaluation says of one measure for this system. The measure is written here as it
/// was when the run evaluated it (its title, kind, criterion, unit, threshold, the age a result
/// may have, the change it may show, the requirement it supports), with the fingerprint of its
/// definition, so the record stands on its own when the measure changes later. result is one of
/// met, not met, unable to determine and not applicable, and why says it in a sentence with the
/// numbers. value, sample, measuredOn and producedBy are the result it rests on, and fileName,
/// fileSha256, providedBy and providedAt say which file gave it and who attached that file and
/// when; all of them are null when no result was found. baseline is the value the measure had
/// in the newest assessment of the system that a person approved, baselineRunId is that run,
/// and change is how far the value moved from it (essential outcome 6A); they are null when no
/// approved assessment before holds a value for the measure, when this run found no result that
/// counts, and on a record from before baselines were kept. findingId is the id the outcome has as
/// a finding: a measure that is not met or cannot be determined becomes a Finding work item
/// under it, and a reviewer can give it another result with a reason.
/// </summary>
public sealed record MeasureOutcomeDoc(
    string findingId,
    string measureId,
    string definitionSha256,
    string title,
    string kind,
    string criterion,
    string unit,
    decimal? atLeast,
    decimal? atMost,
    int maxAgeDays,
    decimal? maxChange,
    string? supports,
    string result,
    string why,
    decimal? value,
    long? sample,
    string? measuredOn,
    string? producedBy,
    string? fileName,
    string? fileSha256,
    RequestedByDoc? providedBy,
    DateTimeOffset? providedAt,
    decimal? baseline = null,
    string? baselineRunId = null,
    decimal? change = null)
{
    /// <summary>What a finding that stands for a measure has where a finding of the judge has
    /// the id of its requirement.</summary>
    public static string RequirementId(string measureId) => "measure:" + measureId;

    /// <summary>Where a finding of the judge names its instrument.</summary>
    public const string Instrument = "Measures of the organization";
}

/// <summary>
/// One results file among the files of the card, as the evaluation found it. sha256 is the hash
/// of its content, the same as on the list of the files. When the file was read, measuredOn,
/// producedBy and results say what it holds, and unknown names the measures it reports that the
/// organization has not defined. When it was not read, notRead says why and the rest is null:
/// the hub holds no copy of it, it does not fit the shape of a results file, or it says it was
/// measured on a day that had not come.
/// </summary>
public sealed record ResultsFileDoc(
    string attachmentId,
    string name,
    string? sha256,
    string? measuredOn,
    string? producedBy,
    IReadOnlyList<MeasuredValueDoc>? results,
    IReadOnlyList<string>? unknown,
    string? notRead);

/// <summary>One value a results file reports: the measure, the value, and the size of the
/// sample when the file gives one.</summary>
public sealed record MeasuredValueDoc(string measure, decimal value, long? sample);

/// <summary>
/// One file a person attached to the card of the system, as the assessment found it (essential
/// outcome 4D; 11 Nov 2026; docs/evidence-and-measures-design.md). attachmentId is the id of the
/// attachment in Azure DevOps, empty when the card gave no address for it. size and sha256 are
/// of the bytes the hub read, and copy is where the hub keeps them: in the evidence store, under
/// the hash, written once. attachedBy, attachedByKind, attachedAt and attachedAtRevision say who
/// attached the file, what kind of identity that is, when, and at which revision of the card,
/// from the history of the card; they are null when the history does not show it. comment is
/// what the person wrote beside the file on the card. notCollected is null for a file the hub
/// holds a copy of. Otherwise it says why there is none, and size is what the card said, sha256
/// and copy are null. Null on a run from before, and on an evaluation run.
/// </summary>
public sealed record ArtefactDoc(
    string attachmentId,
    string name,
    long? size,
    string? sha256,
    string? copy,
    RequestedByDoc? attachedBy,
    string? attachedByKind,
    DateTimeOffset? attachedAt,
    int? attachedAtRevision,
    string? comment,
    string? notCollected,
    // Whether the judge was given the text of the file as evidence, and why not when it was
    // not (assessment-v15 on). Both are null on a run whose prompt reads no file.
    bool? read = null,
    string? notRead = null);

/// <summary>
/// The Finding work items of a run (essential outcomes 4D and 5; 11 Nov 2026): one work item
/// under the card for each finding that needs a person. onBoard is false when the project has
/// no Finding work item type, and then nothing was made. items says which work item holds which
/// finding. closed names the Finding work items of earlier assessments of the same card that
/// were still open when this one ended: the hub closes them, because this assessment took their
/// place. Null on a run from before, and on an evaluation run, which never touches the board.
/// </summary>
public sealed record FindingItemsDoc(bool onBoard, IReadOnlyList<FindingItemRef> items, IReadOnlyList<long> closed);

/// <summary>Which work item holds which finding of the run.</summary>
public sealed record FindingItemRef(string findingId, long workItemId);

/// <summary>
/// One finding whose result a reviewer changed, as it stood when the system was approved
/// (essential outcome 5). title is the requirement as the card names it. from is the result
/// the assessment gave and to the one the reviewer gave on the Finding work item. by, byKind
/// and at say who gave it, what kind of identity that is and when, read from that work item's
/// own history. itemRevision is the revision of the work item the approval covers: the newest
/// one that was not later than the approval. The reason stays on the work item: reasonSha256
/// is its fingerprint, never its text, and it is never sent to the model. reasonBy is who
/// saved the reason as it stood, which is the same person unless someone edited it later.
/// </summary>
public sealed record OverrideDoc(
    string findingId, string requirementId, string title, long workItemId, int itemRevision,
    string from, string to, RequestedByDoc? by, DateTimeOffset? at, string reasonSha256,
    string? byKind = null, RequestedByDoc? reasonBy = null)
{
    /// <summary>True when the reason as it stood was saved by someone other than the person
    /// who gave the result. Told by the id when both have one, otherwise by the name.</summary>
    public bool ReasonByAnother() =>
        reasonBy is not null && by is not null
        && (reasonBy.id is not null && by.id is not null
            ? !string.Equals(reasonBy.id, by.id, StringComparison.OrdinalIgnoreCase)
            : !string.Equals(reasonBy.name, by.name, StringComparison.OrdinalIgnoreCase));
}

/// <summary>
/// Only on a check of the register (essential outcome 1; 10 Nov 2026): every AISystem card held
/// against one snapshot of the standards. The record is not about one work item, so it lives
/// under work item id 0. mode is preview (nothing is written on a card) or flag. pinnedSnapshotId
/// is what the hub assesses against when the check runs. stopped says why a check ended without
/// looking at the systems. systems has one entry for each card, added as the check goes, so a
/// second delivery resumes where the first stopped.
/// </summary>
public sealed record ReassessmentDoc(
    string mode, string label, string? pinnedSnapshotId, IReadOnlyList<SystemCheckDoc> systems, string? stopped = null,
    WatchDoc? watch = null);

/// <summary>
/// Only on the check the daily timer asks for (13 Nov 2026): what the timer saw when it held
/// the official pages against what is published, as its request carried it (Gatehouse.Core,
/// PagesWatch). asPublished is true when every page gives what is published. documents names
/// each document that differs, with how many requirements a publish would add, retire and
/// change. notDone says why the pages could not be held: then the record shows a watch that
/// was not done, and nothing is taken as unchanged. Names and counts, and no text of a page.
/// The hub keeps what it was told and does not fetch a page itself.
/// </summary>
public sealed record WatchDoc(
    bool asPublished, string? predictedSnapshotId, int chunks, IReadOnlyList<WatchedDocumentDoc> documents, string? notDone = null)
{
    public static WatchDoc? Of(PagesWatch? watch) => watch is null
        ? null
        : new WatchDoc(
            watch.AsPublished, watch.PredictedSnapshotId, watch.Chunks,
            watch.Documents.Select(document => new WatchedDocumentDoc(document.Name, document.New, document.Retire, document.Changed)).ToArray(),
            watch.NotDone);
}

/// <summary>One document whose pages no longer give what is published. "new" is a word of the
/// language, so the count of requirements to add is named added here.</summary>
public sealed record WatchedDocumentDoc(string name, int added, int retire, int changed);

/// <summary>
/// What a check found for one system. outcome is one of SystemOutcomes. revision is the
/// revision of the card the check read, approvedRunId and lastAssessedSnapshot are the approval
/// it was held against, and changes names what an assessment of the system reads differently
/// in the snapshot of the check. flagged is true when the hub sent the card back to New.
/// </summary>
public sealed record SystemCheckDoc(
    long workItemId, string title, string state, int revision, string outcome, string why,
    string? approvedRunId = null, string? lastAssessedSnapshot = null,
    IReadOnlyList<InstrumentChangeDoc>? changes = null, bool flagged = false);

/// <summary>What changed for one instrument of a system: the three counts, and the first lines.
/// The counts are exact; items holds at most ReassessmentDesk.ItemsKept lines.</summary>
public sealed record InstrumentChangeDoc(
    string document, int added, int changed, int retired, IReadOnlyList<ChangedItemDoc> items);

/// <summary>One line of a change, as StandardsChange names it: the kind (new, changed,
/// retired), the part (requirement, scope clause, scope), the clause, where to read it, the
/// two chunk ids, and what differs in words.</summary>
public sealed record ChangedItemDoc(
    string kind, string part, string name, string title, string citation, string? before, string? after, string what);

public static class SystemOutcomes
{
    /// <summary>Approved against the snapshot of the check. Nothing to do.</summary>
    public const string Current = "current";

    /// <summary>Approved against another snapshot, and nothing its assessment reads differs.</summary>
    public const string NotAffected = "not affected";

    /// <summary>Approved against another snapshot, and its assessment would read something else.</summary>
    public const string Affected = "affected";

    /// <summary>The registration no longer gives the hash the approval was bound to.</summary>
    public const string RegistrationChanged = "registration changed";

    /// <summary>The files attached to the card are no longer the ones the approval was bound to:
    /// one was added, taken away, replaced or renamed after the system was approved (11 Nov 2026).</summary>
    public const string FilesChanged = "files changed";

    /// <summary>The measures of the organization changed since the approval, where they touch this
    /// system: a measure that is for it is new, was changed or is gone (11 Nov 2026).</summary>
    public const string MeasuresChanged = "measures changed";

    /// <summary>An attestation that counted when the system was assessed has reached its last
    /// day since: the word of a person the approval rested on no longer stands (12 Nov 2026).</summary>
    public const string AttestationEnded = "attestation ended";

    /// <summary>The card is in Approved and the hub holds no approval for it.</summary>
    public const string NoApproval = "no approval on record";

    /// <summary>The card is not in Approved: there is no approval to hold against the standards.</summary>
    public const string NotApproved = "not approved";

    /// <summary>The comparison could not be made, and why says why. Nothing is flagged on a guess.</summary>
    public const string CannotCompare = "cannot compare";

    /// <summary>The outcomes that send a card back to New when the check flags.</summary>
    public static readonly IReadOnlySet<string> Flagged = new HashSet<string> { Affected, RegistrationChanged, FilesChanged, MeasuresChanged, AttestationEnded, NoApproval };
}

/// <summary>
/// What an approval of this run binds to, fixed when the assessment ends: the fingerprint of
/// the registration as it was assessed, the hash of the evidence file, and the approval hash
/// made from both with the phase, the prompt version and the snapshot. When a person approves,
/// the hub reads the card again and makes the same hash; a registration that changed gives
/// another one, and the approval does not count. Null on a run from before approvals were
/// bound, and on an evaluation run, which is never approved. artefactsSha256 is the fingerprint
/// of the files attached to the card as they were assessed, and it is part of the approval hash
/// (11 Nov 2026): a file added, changed or taken away gives another one. It is null on a run
/// from before files were collected, whose approval hash holds the registration alone.
/// </summary>
public sealed record ApprovalBindingDoc(
    string registrationSha256, string evidenceSha256, string approvalHash, string? artefactsSha256 = null);

/// <summary>
/// The decision a person made on this run: approved or rejected, who, when, the revision of
/// the card the move was made at, the event that reported it, and for an approval the hash it
/// binds to. Who, when and the revision are read from the card itself, not from the event.
/// The revision is what makes a decision one decision: the same move reported twice is found
/// by it. identityKind is the kind of identity that made the move, as Azure DevOps names it
/// in the identity's descriptor. onCard turns true once the card holds the decision (the
/// approval fields and the comment), so a second delivery finishes a write that was cut and
/// never writes twice. overrides holds the findings whose result a reviewer changed, as they
/// stood when the approval was read: the approval covers the findings with those results.
/// </summary>
public sealed record DecisionDoc(
    string kind, RequestedByDoc? by, DateTimeOffset at, string eventId, int revision,
    string? approvalHash = null, string? identityKind = null, bool onCard = false,
    IReadOnlyList<OverrideDoc>? overrides = null)
{
    public const string Approved = "approved";
    public const string Rejected = "rejected";
}

/// <summary>
/// One scope decision of a run: do these instruments cover this system. It is made once for
/// each group of instruments that share scope clauses, before any of their requirements is
/// judged, and saved before the judging starts, so a resumed run never decides twice. The id
/// is the fingerprint of the run and the gate chunks. decidedBy is the gate chunk the answer
/// named, mapped by code from the number in the answer. votes holds what each of the three
/// askings answered; the instrument is left out only when no vote says yes. adjustedBecause says when code
/// changed what the model said: a confidence the evidence does not carry, or an answer that
/// was not valid twice, which is recorded as yes because a model fault must never hide
/// requirements. When the answer is no or unable to determine, each instrument also gets one
/// finding with that result; when it is yes, this record is where the decision is kept.
///
/// With a prompt that asks each scope clause alone (assessment-v11 on), clauses holds the answer
/// of each clause with its votes, the decision is worked out from them (every condition must
/// hold and no exclusion may), votes is null, and judged says whether the requirements of the
/// instruments were judged: always, unless the decision is no. A decision from before has no
/// judged, and its requirements were judged only when it is yes.
/// </summary>
public sealed record ScopeDoc(
    string id,
    IReadOnlyList<string> instruments,
    IReadOnlyList<string> gateIds,
    string applies,
    string? decidedBy,
    string evidence,
    string confidence,
    string explanation,
    string? adjustedBecause,
    IReadOnlyList<string>? votes = null,
    IReadOnlyList<ScopeClauseDoc>? clauses = null,
    bool? judged = null)
{
    /// <summary>True when the requirements of these instruments are judged after this decision.</summary>
    public bool RequirementsJudged() => judged ?? applies == ScopeAnswers.Yes;
}

/// <summary>
/// The answer of one scope clause, asked alone. kind is "condition" for a clause people marked
/// as a gate and "exclusion" for one they marked as an exclusion. For a condition, answer says
/// whether the registration's facts meet it; for an exclusion, whether a fact places the system
/// inside it. votes holds what each asking answered. The evidence and the reason come from the
/// first vote that gave the answer. adjustedBecause says when code changed what the model said.
/// </summary>
public sealed record ScopeClauseDoc(
    string id,
    string kind,
    string answer,
    IReadOnlyList<string> votes,
    string evidence,
    string confidence,
    string explanation,
    string? adjustedBecause = null,
    string? title = null)
{
    public const string Condition = "condition";
    public const string Exclusion = "exclusion";

    /// <summary>The clause as a person names it, from the last part of its heading path:
    /// "clause 5.1" when that is the instrument's own number, otherwise the heading in quotes.</summary>
    public string Label()
    {
        var path = title ?? id;
        var cut = path.LastIndexOf(" > ", StringComparison.Ordinal);
        var last = (cut < 0 ? path : path[(cut + 3)..]).Trim();
        return last.Length > 0 && last.All(character => char.IsAsciiDigit(character) || character == '.')
            ? "clause " + last.TrimEnd('.')
            : "\"" + last + "\"";
    }
}

/// <summary>Set on an evaluation run only: its label, and why it stopped when it ended without
/// findings. Such a run names its own prompt version and snapshot, writes its record and its
/// evidence, and never touches the card. It ends as Evaluated or as Failed, never waiting for a
/// person: nobody is asked. Entry is the register entry the run judged in place of a card, when
/// it named one: the run then has work item id 0 and read no card. From 18 Nov 2026 stopped also
/// says why a run did not end: its work message failed on its last delivery (FailureDesk).</summary>
public sealed record EvaluationDoc(
    string label, string? stopped = null, string? entry = null,
    // The files of the register entry the judge was given, each with the start of its hash.
    // Null when the entry has none or the prompt reads none.
    IReadOnlyList<string>? files = null,
    // The judge the run was asked of, by the name the configuration of the hub gives it, when
    // the request named one (essential outcome 3A). Null for a run of the judge the hub serves
    // with. The deployment that judged is the model of the record either way.
    string? judge = null);
